using System;
using System.Linq;
using Grasshopper2.Doc;
using Grasshopper2.UI;

namespace GHErrorAssistant.GH2;

// All calls originate on the Eto thread. Keep only weak identity pins and scalar snapshots.
internal sealed class AssistantSession : IDisposable
{
    private WeakReference<Document> origin;
    private WeakReference<IDocumentObject> reporter;
    private WeakReference<IDocumentObject>[] targets = [];
    private GraphReport current;
    private RhinoReference rhino;
    private bool explicitSource, rhinoSource;
    private string[] warnings = [];
    private string selected, baseline, baselineKey, notice;
    private Guid id;
    private int source = -1;
    private bool pinned, verifying, disposed, stale;
    private SolutionId last, baselineId;
    private bool hadIssue, saved, requireChoice;

    private static AssistantPage Empty(string title, string action, bool back = false) =>
        new("GH2 · Waiting", title, "", action, "", [], -1, false, false, false, back, [], -1, "");

    private static bool Live(Document doc, IDocumentObject item, Guid key) =>
        doc != null && item != null && key != Guid.Empty && item.InstanceId == key &&
        ReferenceEquals(GraphReader.Active, doc) && ReferenceEquals(item.Document,doc) &&
        ReferenceEquals(doc.Objects.Find(key),item);

    private bool Resolve(out Document doc, out IDocumentObject item)
    {
        doc = null; item = null;
        return !disposed && origin != null && origin.TryGetTarget(out doc) &&
            reporter.TryGetTarget(out item) && Live(doc,item,id);
    }

    private void Refresh(Document doc, IDocumentObject item)
    {
        var previouslySelected = source >= 0 && source < (current?.Candidates.Length ?? 0)
            ? current.Candidates[source].Id : Guid.Empty;
        var oldTarget = source >= 0 && source < targets.Length ? targets[source] : null;
        var next = GraphReader.Capture(doc, item, selected);
        if (next == null || !next.Fresh || !Live(doc,item,id)) { stale = true; return; }
        var available = GraphReader.Warnings(doc,item);
        var refs = next.Candidates.Select(c => new WeakReference<IDocumentObject>(doc.Objects.Find(c.Id))).ToArray();
        last = item.State.RelevantId;
        if (!saved || (next.HasIssue && current != null && !current.HasIssue && !current.Partial))
        {
            baseline = next.Original;
            baselineKey = next.SelectedKey;
            baselineId = last;
            hadIssue = next.HasIssue;
            saved = true;
        }
        current = next;
        warnings = available;
        targets = refs;
        selected = next.SelectedKey;
        source = Array.FindIndex(next.Candidates, c => c.Id == previouslySelected);
        // A vanished source must never silently retarget Locate to a different object.
        if (source >= 0 && (oldTarget == null || !oldTarget.TryGetTarget(out var oldObject) ||
            !Live(doc,oldObject,previouslySelected))) source = -1;
        if (targets.Length > 0 && (previouslySelected == Guid.Empty && !requireChoice)) source = 0;
        requireChoice = source < 0 && targets.Length > 0;
        stale = false;
        if (previouslySelected == Guid.Empty) explicitSource = false;
        CaptureRhino(doc,item);
        notice = "";
    }

    private bool HasSource(Document doc, out IDocumentObject item)
    {
        item = null;
        return source >= 0 && source < targets.Length && targets[source].TryGetTarget(out item)
            && Live(doc,item,current.Candidates[source].Id);
    }

    private void CaptureRhino(Document doc, IDocumentObject root)
    {
        rhino = null;
        rhinoSource = false;
        if (requireChoice || stale || current == null) return;
        if (source >= 0)
        {
            if (!HasSource(doc,out var upstream)) return;
            rhino = RhinoReference.Capture(upstream,current.Candidates[source].Focus);
            rhinoSource = rhino != null;
            // Never silently fall back to another target after an explicit choice.
            if (explicitSource || rhinoSource) return;
        }
        rhino = RhinoReference.Capture(root,current.Focus);
    }

    // Keep a bounded weak selection while Locate changes canvas selection. Switching
    // reporters starts a fresh diagnosis; never transfer source IDs or baselines.
    private sealed record Choice(Guid Id, WeakReference<IDocumentObject> Object);
    private Choice[] batch = [];
    private bool limited;

    private void SetReporter(Document doc, IDocumentObject item)
    {
        ResetDiagnosis();
        origin = new(doc);
        reporter = new(item);
        id = item.InstanceId;
    }

    internal void ChooseReporter(int index)
    {
        if (disposed || index < 0 || index >= batch.Length || origin == null ||
            !origin.TryGetTarget(out var doc)) return;
        var choice = batch[index];
        if (!choice.Object.TryGetTarget(out var item) || !Live(doc,item,choice.Id) ||
            (!pinned && !GraphReader.Selected(doc).Any(o => ReferenceEquals(o,item)))) return;
        if (choice.Id != id) SetReporter(doc,item);
    }

    internal AssistantPage Read()
    {
        try
        {
            if (disposed) return Empty("Session closed", "");
            var doc = GraphReader.Active;
            if (doc == null) return Empty("Open a Grasshopper 2 document.", "Select a component to inspect.");
            if (!pinned)
            {
                var picked = GraphReader.Selected(doc);
                if (picked.Length == 0)
                {
                    End();
                    return Empty("Select a component.", "Choose nodes on the GH2 canvas to see their inputs, outputs and messages.");
                }
                limited = picked.Length > 32;
                batch = picked.Take(32).Select(o => new Choice(o.InstanceId,new(o))).ToArray();
                if (!Resolve(out _,out var old) || !batch.Any(c=>c.Id==old.InstanceId))
                    SetReporter(doc,picked[0]);
            }
            var page = Diagnosis();
            if (batch.Length < 2 || origin == null || !origin.TryGetTarget(out var original) ||
                !ReferenceEquals(doc,original)) return page;
            var labels = batch.Select((choice,i) =>
            {
                var name = choice.Object.TryGetTarget(out var item) && Live(doc,item,choice.Id)
                    ? (string.IsNullOrWhiteSpace(item.DisplayName) ? item.Nomen.Name : item.DisplayName)
                    : "Unavailable";
                return $"{i+1}/{batch.Length}{(limited ? "+" : "")} · {name} · {choice.Id.ToString("N")[..8]}";
            }).ToArray();
            return page with { Reporters = labels, ReporterIndex = Array.FindIndex(batch,c=>c.Id==id) };
        }
        catch (Exception) { stale = true; return Empty("Inspection unavailable.", "Check the active document and recompute manually.", verifying); }
    }

    private AssistantPage Diagnosis()
    {
        if (!Resolve(out var doc,out var root))
            return Empty("The original target is unavailable.", "Return to the original document or end this session and select another node.", verifying);
        if (root.Phase is not (Phase.Completed or Phase.Faulted) || doc.Solution.State.Phase != SolutionPhase.Completed)
            stale = true;
        else if (current == null || stale || root.State.RelevantId != last) Refresh(doc,root);
        if (current == null || stale)
            return Empty("Waiting for a current solution.", "Recompute in Grasshopper. The assistant will refresh automatically.", verifying);
        var c = current;
        string title = c.Finding, why = c.Why, action = c.Action;
        var status = c.Severity + " · " + c.Name + (c.Partial ? " · partial" : "");
        if (verifying)
        {
            status = "Check Again · " + c.Name + (c.Partial ? " · partial" : "");
            if (!last.IsValid || last == baselineId)
            {
                title = "No new result for this component.";
                why = "The last diagnosis is saved. A new solution is required to verify a repair.";
                action = "Recompute in Grasshopper, or go back to inspect the last finding.";
            }
            else if (hadIssue && !c.HasIssue && !c.Partial)
            {
                title = "The previous issue is no longer reported.";
                why = "The intended result is still unverified.";
                action = "Inspect the actual output and compare it to the result you wanted.";
            }
            else if (hadIssue && c.HasIssue && !string.IsNullOrEmpty(baselineKey) && baselineKey != c.SelectedKey)
                title = "A different issue is now reported. " + title;
            else if (c.Partial && !c.HasIssue) title = "The check is incomplete. Verify the output manually.";
        }
        string details = c.Original + "\n" + c.Details + "\nComponent ID " + c.Id;
        if (verifying && hadIssue && !string.IsNullOrEmpty(baseline)) details += "\nSaved baseline only\n" + baseline;
        var candidates = c.Candidates.Select((x,i) => $"Possible source {i+1} · {x.Name} · {x.Depth} wire(s)").ToArray();
        if (source >= 0) details += "\nPossible source · " + c.Candidates[source].Finding + "\n" + c.Candidates[source].Path;
        if (source >= 0 && !verifying)
        {
            var lead = c.Candidates[source];
            why += "\nPossible source · " + lead.Name + " · " + lead.Finding;
            if (source > 0) action = "Inspect the selected source and compare its output with the receiving input.";
        }
        if (requireChoice) action = "The last source changed. Choose a current source to locate.";
        if (!string.IsNullOrEmpty(notice)) status = notice;
        bool available = HasSource(doc,out _);
        bool canLocateRhino = rhino != null && (source < 0 || available) && rhino.Target.IsLive();
        return new(status,title,why,action,details,candidates,source,true,available,true,verifying,
            warnings, Array.IndexOf(warnings,c.SelectedKey), string.Join("\n",status,title,why,action,details))
        {
            CanLocateRhino = canLocateRhino,
            RhinoSource = rhinoSource
        };
    }

    internal void Choose(int index)
    {
        if (index < 0 || index >= targets.Length) return;
        source = index;
        explicitSource = true;
        requireChoice = false;
        rhino = null;
        if (Resolve(out var doc,out var root) && root.State.RelevantId == last &&
            doc.Solution.State.Phase == SolutionPhase.Completed) CaptureRhino(doc,root);
        notice = "";
    }

    internal void ChooseWarning(int index)
    {
        if (index < 0 || index >= warnings.Length || !Resolve(out var d,out var r)) return;
        selected = warnings[index]; verifying = saved = false;
        Refresh(d,r);
    }

    internal void CheckAgain()
    {
        if (current == null || stale || !Resolve(out var doc,out var item)) return;
        verifying = pinned = true;
        Refresh(doc,item);
    }

    internal void Back()
    {
        verifying = false;
        notice = "";
        if (stale || current == null) return;
        // Back starts the next comparison from the displayed, current finding.
        baselineId = last;
        baseline = current.Original;
        baselineKey = current.SelectedKey;
        hadIssue = current.HasIssue;
    }
    internal void LocateRhino()
    {
        notice = "Rhino reference unavailable. Check the model and inputs.";
        if (rhino == null || current == null || stale || !Resolve(out var doc,out var root) ||
            doc.Solution.State.Phase != SolutionPhase.Completed || root.State.RelevantId != last ||
            (!pinned && !GraphReader.Selected(doc).Any(x => ReferenceEquals(root,x)))) return;
        var now = GraphReader.Capture(doc,root,selected);
        if (now == null || !now.Fresh || now.SelectedKey != current.SelectedKey || now.Focus != current.Focus) return;
        var item = root;
        int focus = now.Focus;
        if (source >= 0)
        {
            if (!HasSource(doc,out var upstream)) return;
            var candidate = now.Candidates.FirstOrDefault(x => x.Id == upstream.InstanceId);
            if (candidate == null || candidate.Focus != current.Candidates[source].Focus) return;
            if (rhinoSource) { item = upstream; focus = candidate.Focus; }
        }
        var fresh = RhinoReference.Capture(item,focus);
        if (!rhino.Matches(fresh) ||
            !Live(doc,root,id) || !Live(doc,item,item.InstanceId) || root.State.RelevantId != last ||
            doc.Solution.State.Phase != SolutionPhase.Completed) return;
        notice = rhino.Target.Locate();
    }

    internal void LocateError() => Navigate(false);
    internal void LocateSource() => Navigate(true);
    private void Navigate(bool upstream)
    {
        notice = "Target unavailable. Check the original document.";
        if (!Resolve(out var doc,out var root) || current == null || stale ||
            root.State.RelevantId != last || doc.Solution.State.Phase != SolutionPhase.Completed ||
            root.Phase is not (Phase.Completed or Phase.Faulted)) return;
        var target = root;
        if (upstream)
        {
            if (!HasSource(doc,out target)) return;
            var now = GraphReader.Capture(doc,root,selected);
            if (now == null || !now.Fresh || !now.Candidates.Any(x => x.Id == target.InstanceId)) return;
        }
        var canvas = Editor.Instance?.Canvas;
        if (canvas == null || !ReferenceEquals(canvas.Document,doc) || !Live(doc,target,target.InstanceId)) return;
        var frame = target.Attributes.Bounds;
        if (!float.IsFinite(frame.X+frame.Y+frame.Width+frame.Height) || frame.Width <= 0 || frame.Height <= 0) return;
        pinned = true;
        canvas.Navigate(frame, (0.45f,1.4f), TimeSpan.Zero);
        target.Selection = ObjectSelection.Selected;
        canvas.Invalidate();
        notice = upstream ? "Located possible source" : "Located reporting component";
    }

    internal void End()
    {
        batch = [];
        pinned = limited = false;
        ResetDiagnosis();
    }

    private void ResetDiagnosis()
    {
        origin = null; reporter = null; current = null; id = Guid.Empty;
        rhino = null; rhinoSource = explicitSource = false;
        warnings = []; targets = []; selected = baseline = baselineKey = notice = "";
        requireChoice = verifying = stale = saved = hadIssue = false;
        source = -1;
    }
    public void Dispose() { End(); disposed = true; }
}
