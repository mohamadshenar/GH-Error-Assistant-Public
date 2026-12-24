using System;
using System.Linq;
using Eto.Drawing;
using Eto.Forms;

namespace GHErrorAssistant.GH2;

internal sealed record AssistantPage(string Status, string Title, string Why, string Action,
    string Details, string[] Sources, int SourceIndex, bool CanLocateError, bool CanLocateSource,
    bool CanCheck, bool CanBack, string[] Warnings, int WarningIndex, string CopyReport)
{
    internal string[] Reporters { get; init; } = [];
    internal bool CanLocateRhino { get; init; }
    internal bool RhinoSource { get; init; }
    internal int ReporterIndex { get; init; } = -1;
}

internal sealed class AssistantForm : Form
{
    private readonly AssistantSession session = new();
    private readonly UITimer timer = new() { Interval = 0.5 };
    private readonly Label status = new() { Wrap = WrapMode.Word };
    private readonly DropDown reporters = new() { Width = 180, ToolTip = "Inspect a selected object. Up to 32 are shown." };
    private readonly Label heading = new() { Text = "GH Error Assistant", Font = new Font(SystemFont.Bold, 12) };
    private readonly DropDown warnings = new() { Width = 180, ToolTip = "Select a warning to investigate" };
    private readonly DropDown sources = new() { Width = 180, ToolTip = "Connected observations do not establish causality" };
    private readonly TextArea body = new() { ReadOnly = true, Wrap = true, Size = new Size(220, 100) };
    private readonly CheckBox details = new() { Text = "Advanced details" };
    private readonly Button locate = new() { Text = "Locate Error" };
    private readonly Button upstream = new() { Text = "Locate Source" };
    private readonly Button rhino = new() { Text = "Locate in Rhino", Enabled = false };
    private readonly Button check = new() { Text = "Check Again" };
    private readonly Button back = new() { Text = "Back to Diagnosis" };
    private readonly Button end = new() { Text = "End session" };
    private readonly Button copy = new() { Text = "Copy report" };
    private bool busy, stopped;
    private AssistantPage page;

    internal AssistantForm()
    {
        Title = "GH Error Assistant · Grasshopper 2";
        ClientSize = new Size(415, 520);
        MinimumSize = new Size(370, 450);
        Padding = new Padding(12);
        static TableLayout Pair(Control a, Control b) => new()
        {
            Spacing = new Size(6, 0),
            Rows = { new TableRow(new TableCell(a, true), new TableCell(b, true)) }
        };
        Content = new TableLayout
        {
            Spacing = new Size(0, 6),
            Rows = {
                new TableRow(heading),
                new TableRow(reporters),
                new TableRow(status),
                new TableRow(warnings),
                new TableRow(body) { ScaleHeight = true },
                new TableRow(new Label { Text = "Possible sources" }),
                new TableRow(sources),
                new TableRow(Pair(locate, upstream)),
                new TableRow(Pair(check, back)),
                new TableRow(Pair(details, copy)),
                new TableRow(Pair(rhino, end))
            }
        };
        locate.Click += (_, _) => UpdatePage(session.LocateError);
        upstream.Click += (_, _) => UpdatePage(session.LocateSource);
        rhino.Click += (_, _) => UpdatePage(session.LocateRhino);
        check.Click += (_, _) => UpdatePage(session.CheckAgain);
        back.Click += (_, _) => UpdatePage(session.Back);
        end.Click += (_, _) => UpdatePage(session.End);
        details.CheckedChanged += (_, _) => UpdatePage();
        reporters.SelectedIndexChanged += (_, _) =>
        {
            int index = reporters.SelectedIndex;
            if (!busy && index >= 0) UpdatePage(() => session.ChooseReporter(index));
        };
        warnings.SelectedIndexChanged += (_, _) =>
        {
            int index = warnings.SelectedIndex;
            if (!busy && index >= 0) UpdatePage(() => session.ChooseWarning(index));
        };
        sources.SelectedIndexChanged += (_, _) =>
        {
            int index = sources.SelectedIndex;
            if (!busy && index >= 0) UpdatePage(() => session.Choose(index));
        };
        copy.Click += (_, _) =>
        {
            if (stopped || page == null) return;
            try
            {
                using var clipboard = new Clipboard();
                clipboard.Text = page.CopyReport;
                status.Text = "Report copied.";
            }
            catch (Exception) { status.Text = "Clipboard unavailable. Try again."; }
        };
        Shown += (_, _) =>
        {
            if (stopped) return;
            UpdatePage();
            if (!stopped) timer.Start();
        };
        timer.Elapsed += Tick;
        Closed += (_, _) => Stop();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) Stop();
        base.Dispose(disposing);
    }

    private void Tick(object sender, EventArgs e)
    {
        if (!stopped && !IsDisposed && Visible) UpdatePage();
    }

    internal void Stop()
    {
        if (stopped) return;
        stopped = true;
        timer.Elapsed -= Tick;
        timer.Stop();
        timer.Dispose();
        session.Dispose();
    }

    private static void SetOptions(DropDown list, string[] labels, string[] old, int index, string empty)
    {
        labels ??= Array.Empty<string>();
        if (old == null || !labels.SequenceEqual(old))
        {
            list.Items.Clear();
            if (labels.Length == 0) list.Items.Add(empty);
            foreach (var label in labels) list.Items.Add(label);
        }
        list.Enabled = labels.Length > 0;
        var selected = labels.Length == 0 ? 0 : index >= 0 && index < labels.Length ? index : -1;
        if (list.SelectedIndex != selected) list.SelectedIndex = selected;
    }

    private void UpdatePage(Action action = null)
    {
        if (stopped || busy || IsDisposed) return;
        busy = true;
        try
        {
            action?.Invoke();
            var next = session.Read();
            if (stopped || IsDisposed) return;
            reporters.Visible = next.Reporters.Length > 1;
            heading.Visible = !reporters.Visible;
            SetOptions(reporters, next.Reporters, page?.Reporters, next.ReporterIndex, "Selected object");
            SetOptions(warnings, next.Warnings, page?.Warnings, next.WarningIndex, "No warning selected");
            SetOptions(sources, next.Sources, page?.Sources, next.SourceIndex, "No verified upstream candidate");
            page = next;
            var text = next.Title ?? "";
            if (!string.IsNullOrWhiteSpace(next.Why)) text += "\n\nWhy\n" + next.Why;
            if (!string.IsNullOrWhiteSpace(next.Action)) text += "\n\nTry this\n" + next.Action;
            details.Enabled = !string.IsNullOrWhiteSpace(next.Details);
            if (details.Enabled && details.Checked == true) text += "\n\nTechnical details\n" + next.Details;
            if (body.Text.Replace("\r\n", "\n") != text.Replace("\r\n", "\n")) body.Text = text;
            var caption = next.Status ?? "";
            if (caption.Length > 66) caption = caption.Substring(0, 63) + "…";
            if (status.Text != caption) status.Text = caption;
            if (status.ToolTip != next.Status) status.ToolTip = next.Status;
            locate.Enabled = next.CanLocateError;
            upstream.Enabled = next.CanLocateSource;
            rhino.Enabled = next.CanLocateRhino;
            var tooltip = !rhino.Enabled ? "Requires one verified Rhino reference in the active model." :
                next.RhinoSource ? "Select and frame the possible source’s referenced Rhino object." :
                "Select and frame the reporting component’s referenced Rhino object.";
            if (rhino.ToolTip != tooltip) rhino.ToolTip = tooltip;
            check.Enabled = next.CanCheck;
            back.Enabled = next.CanBack;
            copy.Enabled = !string.IsNullOrEmpty(next.CopyReport);
        }
        catch (Exception)
        {
            if (stopped || IsDisposed) return;
            page = null;
            status.Text = "Inspection unavailable";
            body.Text = "Check the active GH2 document and selection.";
            locate.Enabled = upstream.Enabled = rhino.Enabled = check.Enabled = back.Enabled = copy.Enabled = false;
            reporters.Enabled = warnings.Enabled = sources.Enabled = false;
        }
        finally { busy = false; }
    }
}
