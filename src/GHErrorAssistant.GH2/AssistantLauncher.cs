using System;
using Eto.Forms;
using Grasshopper2.UI;
using Rhino;

namespace GHErrorAssistant.GH2;

// One plug-in lifetime, one binding per GH2 editor. No solution or canvas callbacks.
public static class AssistantLauncher
{
    private static bool registered, stopping;
    private static Editor editor;
    private static AssistantForm current;
    private static ButtonMenuItem menu;

    public static bool MenuInstalled => menu != null;
    public static bool IsOpen => current is { IsDisposed: false, Visible: true };

    internal static void Register()
    {
        if (registered) return;
        registered = true;
        Rhino.Commands.Command.EndCommand += Completed;
        RhinoApp.Closing += Shutdown;
        QueueBinding();
    }

    private static void Completed(object sender, Rhino.Commands.CommandEventArgs args)
    {
        if (string.Equals(args.CommandEnglishName, "GH2", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(args.CommandEnglishName, "Grasshopper2", StringComparison.OrdinalIgnoreCase))
            QueueBinding();
    }

    private static void QueueBinding()
    {
        if (stopping) return;
        RhinoApp.Idle -= Bind;
        RhinoApp.Idle += Bind;
    }

    private static void Bind(object sender, EventArgs args)
    {
        RhinoApp.Idle -= Bind;
        if (stopping || RhinoApp.IsClosing || RhinoApp.IsExiting) return;
        try
        {
            var window = Editor.Instance;
            if (window == null || window.IsDisposed) return;
            if (!ReferenceEquals(window, editor))
            {
                Unbind();
                editor = window;
                editor.Closed += EditorClosed;

            }
            if (editor.Menu == null || menu != null) return;
            var open = new ButtonMenuItem { Text = "Open Assistant" };
            const Keys shortcut = Keys.Control | Keys.Shift | Keys.F12;
            if (!Uses(editor.Menu.Items, shortcut)) open.Shortcut = shortcut;
            open.Click += (_, _) => Open();
            var item = new ButtonMenuItem { Text = "Error Assistant" };
            item.Items.Add(open);
            editor.Menu.Items.Add(item);
            menu = item;
        }
        catch (Exception ex) { RhinoApp.WriteLine("GH2 assistant menu unavailable. " + ex.Message); }
    }

    private static bool Uses(MenuItemCollection items, Keys shortcut)
    {
        foreach (var item in items)
            if (item.Shortcut == shortcut || item is ButtonMenuItem child && Uses(child.Items, shortcut)) return true;
        return false;
    }

    private static void EditorClosed(object sender, EventArgs e) => Unbind();

    private static void Unbind()
    {
        var old = editor;
        editor = null;
        menu = null;
        if (old != null && !old.IsDisposed)
        {
            old.Closed -= EditorClosed;

        }
        Close();
    }

    private static void Shutdown(object sender, EventArgs e)
    {
        stopping = true;
        RhinoApp.Closing -= Shutdown;
        RhinoApp.Idle -= Bind;
        Rhino.Commands.Command.EndCommand -= Completed;
        Unbind();
    }

    // Called on the Rhino UI thread, from the GH2 editor only.
    public static void Open()
    {
        if (stopping || RhinoApp.IsClosing || RhinoApp.IsExiting || RhinoApp.InvokeRequired) return;
        try
        {
            var owner = Editor.Instance;
            if (owner == null || owner.IsDisposed) return;
            if (current is { IsDisposed: false })
            {
                if (!current.Visible) current.Show();
                current.BringToFront();
                return;
            }
            var form = new AssistantForm();
            current = form;
            form.Closed += (_, _) => { if (ReferenceEquals(current, form)) current = null; };
            form.Owner = owner;
            form.Show();
        }
        catch (Exception ex)
        {
            current?.Stop();
            current = null;
            RhinoApp.WriteLine("GH2 assistant could not open. " + ex.Message);
        }
    }

    public static void Close()
    {
        if (RhinoApp.InvokeRequired) return;
        var form = current;
        current = null;
        if (form == null || form.IsDisposed) return;
        form.Stop();
        form.Close();
    }
}
