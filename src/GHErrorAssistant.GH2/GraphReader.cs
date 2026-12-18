using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using Grasshopper2.Components;
using Grasshopper2.Doc;
using Grasshopper2.Parameters;
using Grasshopper2.UI;

namespace GHErrorAssistant.GH2;

// No SDK objects, geometry, or documents escape in these snapshots.
internal sealed record GraphCandidate(Guid Id, string Name, string Finding, string Path, int Depth);
internal sealed record GraphReport(Guid Id, string Name, string Severity, string Finding, string Why,
    string Action, string Original, string Details, bool Partial, bool HasIssue, GraphCandidate[] Candidates, bool Fresh,
    string SelectedKey = "");

internal static class GraphReader
{
    const int MaxPorts = 12, MaxNodes = 48, MaxDepth = 12, MaxEdges = 96, MaxMessages = 32;

    internal static Document Active
    {
        get
        {
            try
            {
                var doc = Editor.Instance?.Canvas?.Document;
                return doc?.State == DocumentState.Active ? doc : null;
            }
            catch (Exception) { return null; }
        }
    }

    internal static IDocumentObject[] Selected(Document doc)
    {
        try
        {
            if (doc == null || !ReferenceEquals(doc, Active)) return Array.Empty<IDocumentObject>();
            return doc.Objects.SelectedObjects.Take(32)
                .Where(o => (o is Component || o is IParameter) && Live(doc,o)).ToArray();
        }
        catch (Exception) { return Array.Empty<IDocumentObject>(); }
    }

    static bool Live(Document doc, IDocumentObject obj) =>
        doc?.State == DocumentState.Active && obj != null && ReferenceEquals(obj.Document,doc) &&
        obj.InstanceId != Guid.Empty && ReferenceEquals(doc.Objects.Find(obj.InstanceId), obj);

    static string Label(IDocumentObject obj)
    {
        var name = string.IsNullOrWhiteSpace(obj.DisplayName) ? obj.Nomen.Name : obj.DisplayName;
        return string.IsNullOrWhiteSpace(name) ? obj.GetType().Name : name;
    }

    // Input indices are zero based, -1 is the reporter, -2 and below identify outputs.
    sealed record Notice(string Severity, string Port, string Text, int Input)
    {
        internal string Key => Port + " · " + Severity + " · " + Text;
    }
    sealed class Facts
    {
        internal readonly List<Notice> Notices = new();
        internal bool Partial, Fresh = true;
        internal string Hint, ValueObservation;
        internal readonly Dictionary<int,string> Observations = new();
        internal readonly StringBuilder Details = new();

        internal void Read(IDocumentObject obj, string label, int index, bool messagesOnly)
        {
            var state = obj.State;
            var phase = state.Phase;
            bool current = phase == Phase.Completed || phase == Phase.Faulted;
            if (!messagesOnly) Details.Append(label).Append(" · ").Append(phase);
            if (!current)
            {
                if (!messagesOnly) Details.AppendLine(" · skipped");
                if (index == -1) Fresh = false;
                else Partial = true;
                return;
            }
            void Add(string severity,string text)
            {
                if (Notices.Count >= MaxMessages) { Partial = true; return; }
                Notices.Add(new Notice(severity,label,text ?? "",index));
                if (!messagesOnly) Details.AppendLine().Append(severity).Append(" · ").Append(text);
            }
            if (phase == Phase.Faulted)
            {
                // Failed solves may retain data from older solutions.
                Add("Error", state.FaultException?.Message ?? "");
                if (!messagesOnly) Details.AppendLine(" · faulted, cached values skipped");
                return;
            }
            var data = state.Data;
            if (data == null)
            {
                if (!messagesOnly) Details.AppendLine(" · no cache");
                Partial = true;
                return;
            }
            if (!messagesOnly && obj is IParameter port)
            {
                var tree = data.Tree();
                if (tree == null) Partial = true;
                Details.Append(tree == null ? " · unavailable" : $" · {tree.ItemCount} items");
                if (tree?.ItemCount == 0 && index >= 0 && port.Access == Access.Item &&
                    port.Requirement == Requirement.MustExist)
                {
                    Observations[index] = label + " needs an item but received none.";
                    ValueObservation ??= Observations[index];
                    Details.Append(" · required item absent");
                }
                if (tree?.ItemCount == 1)
                {
                    string observation = InspectNode.Singleton(port) switch
                    {
                        double value when !double.IsFinite(value) => "a non-finite number",
                        Rhino.Geometry.Point3d point when !point.IsValid => "an invalid point",
                        Rhino.Geometry.Vector3d vector when !vector.IsValid => "an invalid vector",
                        _ => null
                    };
                    if (observation != null)
                    {
                        Observations[index] = label + " contains " + observation + ".";
                        ValueObservation ??= Observations[index];
                        Details.Append(" · ").Append(observation);
                    }
                }
            }
            var msgs = data.Messages;
            if (msgs != null)
            {
                if (msgs.WarningCount + msgs.ErrorCount > MaxMessages - Notices.Count) Partial = true;
                foreach (var m in msgs.Errors.Take(MaxMessages - Notices.Count)) Add("Error",m.Text);
                foreach (var m in msgs.Warnings.Take(MaxMessages - Notices.Count)) Add("Warning",m.Text);
            }
            if (!messagesOnly) Details.AppendLine();
        }
    }

    static Facts Inspect(IDocumentObject obj, bool messagesOnly, double tolerance)
    {
        var facts = new Facts();
        facts.Read(obj,"Node · " + Label(obj),-1,messagesOnly);
        if (obj is Component c)
        {
            var p = c.Parameters;
            facts.Partial |= p.InputCount > MaxPorts || p.OutputCount > MaxPorts;
            for (int i=0; i<Math.Min(MaxPorts,p.InputCount); i++)
                facts.Read(p.Input(i),$"Input {i+1} · " + Label(p.Input(i)),i,messagesOnly);
            for (int i=0; i<Math.Min(MaxPorts,p.OutputCount); i++)
                facts.Read(p.Output(i),$"Output {i+1} · " + Label(p.Output(i)),-2-i,messagesOnly);
            if (!messagesOnly && facts.Fresh && p.Inputs.Take(MaxPorts).All(input => input.State.Phase == Phase.Completed))
                facts.Hint = InspectNode.CheckInputs(c,tolerance,false);
        }
        return facts;
    }

    internal static string[] Warnings(Document doc, IDocumentObject obj)
    {
        try
        {
            if (Live(doc,obj) && doc.Solution.State.Phase == SolutionPhase.Completed)
                return Inspect(obj,true,double.NaN).Notices.OrderByDescending(m=>m.Severity=="Error")
                    .Select(m=>m.Key).Distinct().ToArray();
        }
        catch (Exception) { }
        return Array.Empty<string>();
    }

    internal static GraphReport Capture(Document doc, IDocumentObject root, string key = null)
    {
        try
        {
            if (!Live(doc,root)) return null;
            var name = Label(root);
            var initial = doc.Solution.State;
            if (initial.Phase != SolutionPhase.Completed)
                return new GraphReport(root.InstanceId,name,"Pending","Current inspection unavailable.",
                    "Grasshopper has no completed solution to inspect.","Finish a solution and use Check Again.",
                    "",initial.Phase.ToString(),true,false,Array.Empty<GraphCandidate>(),false);
            double tolerance = Rhino.RhinoDoc.ActiveDoc?.ModelAbsoluteTolerance ?? double.NaN;
            var first = Inspect(root,false,tolerance);
            var notice = first.Notices.FirstOrDefault(m=>m.Key==key) ??
                first.Notices.OrderByDescending(m=>m.Severity=="Error").FirstOrDefault();
            bool partial = first.Partial;
            var details = new StringBuilder().Append(name).Append(" · ").AppendLine(root.InstanceId.ToString()).Append(first.Details);
            var candidates = new List<GraphCandidate>();
            var queue = new Queue<(IDocumentObject Obj,int Depth,string Path)>();
            var seen = new HashSet<Guid> {root.InstanceId};
            var clock = Stopwatch.StartNew();
            int edges = 0;
            void Enqueue(IParameter input,int depth,string path)
            {
                if (input.Inputs.Count > 0 && depth > MaxDepth) { partial=true; return; }
                for (int i=0; i<input.Inputs.Count; i++)
                {
                    if (++edges > MaxEdges || seen.Count >= MaxNodes || clock.ElapsedMilliseconds >= 40) { partial=true; return; }
                    var source = doc.Objects.FindParameter(input.Inputs[i]);
                    var owner = source?.FoundingObject ?? source;
                    if (source == null || !ReferenceEquals(source.Document,doc) || !Live(doc,owner))
                    { partial=true; continue; }
                    if (!seen.Add(owner.InstanceId)) continue;
                    queue.Enqueue((owner,depth,Label(owner)+" ["+Label(source)+"] → "+Label(input)+" on "+path));
                }
            }
            void Follow(IDocumentObject node,int depth,string path,int focus)
            {
                if (node is Component component)
                {
                    var p = component.Parameters;
                    if (focus >= 0) Enqueue(p.Input(focus),depth,path);
                    else for (int i=0; i<Math.Min(MaxPorts,p.InputCount); i++) Enqueue(p.Input(i),depth,path);
                }
                else if (node is IParameter port) Enqueue(port,depth,path);
            }
            Follow(root,1,name,notice?.Input ?? -1);
            while (queue.Count>0)
            {
                if (clock.ElapsedMilliseconds >= 40 || details.Length >= 24000) { partial=true; break; }
                var (obj,depth,path) = queue.Dequeue();
                try
                {
                    var facts = Inspect(obj,false,tolerance);
                    partial |= facts.Partial || !facts.Fresh;
                    details.AppendLine(path).Append(facts.Details);
                    if (!facts.Fresh) continue;
                    var m = facts.Notices.OrderByDescending(n=>n.Severity=="Error").FirstOrDefault();
                    var issue = facts.Hint ?? facts.ValueObservation ?? (m == null ? null : m.Port+" · "+m.Severity+" "+m.Text);
                    if (!string.IsNullOrWhiteSpace(issue))
                        candidates.Add(new GraphCandidate(obj.InstanceId,Label(obj),issue,path,depth));
                    Follow(obj,depth+1,path,-1);
                }
                catch (Exception) { partial=true; }
            }
            var after = doc.Solution.State;
            if (!Live(doc,root) || after.Phase != SolutionPhase.Completed || !Equals(initial.RelevantId,after.RelevantId)) return null;
            // A port warning must not inherit a different input's first observation.
            // Preserve the node-wide inspection in the report for independent review.
            var scoped = notice != null && notice.Input != -1;
            if (first.Hint != null) details.Append("Node input check · ").AppendLine(first.Hint);
            var hint = scoped ? null : first.Hint;
            var value = scoped ? first.Observations.GetValueOrDefault(notice.Input) : first.ValueObservation;
            bool issueHere = notice != null || hint != null || value != null;
            string finding = hint ?? value ??
                (notice != null ? notice.Port+" reported "+(notice.Severity=="Error"?"an error.":"a warning.") :
                candidates.Count>0 ? "A connected source needs checking." :
                partial ? "No issue confirmed in this sample." : "No current warning or error found.");
            string why = candidates.Count>0 ? "Connected findings are leads. Wiring does not establish cause." :
                issueHere ? "Check the incoming data and the operation requirements." : "The intended output has not been verified.";
            string action = hint != null ? "Check the indicated inputs, then recompute and inspect the output." :
                candidates.Count>0 ? "Inspect " + candidates[0].Name + " and its inputs before changing this node." :
                issueHere ? "Inspect the input values and the first empty or invalid result. Then use Check Again." :
                "Compare the output with your expected result.";
            if (!first.Fresh)
            {
                finding = "The selected data is not current.";
                why = "A selected object or input is not in a completed state.";
                action = "Recompute and use Check Again.";
                candidates.Clear();
            }
            if (partial) details.AppendLine("Partial sample. Check skipped or unavailable ports, missing caches and traversal limits before drawing conclusions.");
            return new GraphReport(root.InstanceId,name,first.Fresh ? notice?.Severity ?? (issueHere || candidates.Count>0 ? "Check" : partial ? "Incomplete" : "Clear") : "Pending",
                finding,why,action,first.Fresh ? notice?.Text ?? "" : "",details.ToString(),partial,
                first.Fresh && (issueHere || candidates.Count>0),candidates.ToArray(),first.Fresh,
                first.Fresh ? notice?.Key ?? "" : "");
        }
        catch (Exception) { return null; }
    }
}
