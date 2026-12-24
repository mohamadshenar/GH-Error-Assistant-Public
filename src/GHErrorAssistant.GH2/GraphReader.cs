using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using GHErrorAssistant.Core;
using Grasshopper2.Components;
using Grasshopper2.Doc;
using Grasshopper2.Parameters;
using Grasshopper2.UI;
using Grasshopper2.Data.Meta;

namespace GHErrorAssistant.GH2;

// No SDK objects, geometry, or documents escape in these snapshots.
internal sealed record GraphCandidate(Guid Id, string Name, string Finding, string Path, int Depth)
{
    internal int Focus { get; init; } = -1;
}
internal sealed record GraphReport(Guid Id, string Name, string Severity, string Finding, string Why,
    string Action, string Original, string Details, bool Partial, bool HasIssue, GraphCandidate[] Candidates, bool Fresh,
    string SelectedKey = "")
{
    internal int Focus { get; init; } = -1;
}

internal static class GraphReader
{
    internal const int MaxPorts = 12;
    const int MaxNodes = 48, MaxDepth = 12, MaxEdges = 96, MaxMessages = 32;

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
            return doc.Objects.SelectedObjects.Take(33)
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
    // Resolve against the captured document only. Lookup failure is not a missing ID.
    internal static bool ReferenceExists(Rhino.RhinoDoc model, Guid id)
    {
        if (Rhino.RhinoApp.InvokeRequired || model == null || id == Guid.Empty)
            throw new InvalidOperationException("Reference lookup requires a UI-thread model and an ID.");
        var item = model.Objects.FindId(id);
        return item != null && !item.IsDeleted;
    }

    // Exact cached values only. Different representations and large shapes
    // are inconclusive. A transformation is not a broken reference.
    internal static bool? SameShape(Rhino.RhinoDoc model, Guid id, object cached)
    {
        if (!ReferenceExists(model,id)) return null;
        var shape = model.Objects.FindId(id)?.Geometry;
        if (shape == null || shape.MemoryEstimate() > 262144 || !shape.IsValid) return null;
        if (shape is Rhino.Geometry.Point point && cached is Rhino.Geometry.Point3d p && p.IsValid)
            return point.Location.Equals(p);
        if (cached is not Rhino.Geometry.GeometryBase g || shape.GetType() != g.GetType() ||
            g.MemoryEstimate() > 262144 || !g.IsValid) return null;
        return Rhino.Geometry.GeometryBase.GeometryEquals(shape,g);
    }

    sealed class Facts
    {
        internal readonly List<Notice> Notices = new();
        internal bool Partial, Fresh = true;
        internal string Hint, ValueObservation;
        internal readonly HashSet<string> MissingReferences = new();
        internal readonly Dictionary<int,string> Observations = new();
        internal readonly StringBuilder Details = new();

        // A metadata GUID is a reference lead, not proof that the cached shape still
        // equals a Rhino object. Resolve only from the UI thread, never bake/load.
        void Reference(Grasshopper2.Data.ITree tree, string label, int index)
        {
            if (tree == null || index < 0 || tree.MetaCount == 0) return;
            try
            {
                if (Rhino.RhinoApp.InvokeRequired || tree.PathCount > 64)
                { Partial=true; return; }
                var model=Rhino.RhinoDoc.ActiveDoc;
                if (model==null) { Partial=true; return; }
                int sampled=0, found=0, missing=0, equal=0, different=0;
                var clock=Stopwatch.StartNew();
                foreach (var pear in tree.AllPears.Take(6)) {
                    sampled++;
                    if (pear?.Meta == null || !pear.Meta.HasReferenceId(out Guid id) || id==Guid.Empty) continue;
                    if (!ReferenceExists(model,id)) missing++;
                    else {
                        found++;
                        if (clock.ElapsedMilliseconds >= 8) continue;
                        var same = SameShape(model,id,pear.Item);
                        if (same == true) equal++;
                        if (same == false) different++;
                    }
                }
                if (sampled < tree.LeafCount) Partial=true;
                if (found+missing==0) return;
                Details.Append($" · Rhino IDs sampled: {found} found, {missing} absent in the active model. Exact matches: {equal}, different: {different}, not compared: {found-equal-different}.");
                if (different>0)
                    Details.Append(" Processing can change a shape. Compare the input with the Rhino object before reselecting.");
                if (missing>0 && !Observations.ContainsKey(index)) {
                    Observations[index]=$"{label} has {missing} sampled Rhino reference(s) not found in the active model.";
                    MissingReferences.Add(Observations[index]);
                    ValueObservation ??= Observations[index];
                }
            }
            catch (Exception) { Partial=true; }
        }

        private readonly Stopwatch treeBudget = new();

        static TreeItemState Classify(object value)
        {
            bool valid;
            switch (value)
            {
                case null: return TreeItemState.Null;
                case double d: return double.IsFinite(d) ? TreeItemState.Valid : TreeItemState.NonFinite;
                case float f: return float.IsFinite(f) ? TreeItemState.Valid : TreeItemState.NonFinite;
                case int or long or bool or string or Guid: return TreeItemState.Valid;
                case Rhino.Geometry.Point3d p: valid = p.IsValid; break;
                case Rhino.Geometry.Vector3d v: valid = v.IsValid; break;
                case Rhino.Geometry.Plane plane: valid = plane.IsValid; break;
                case Rhino.Geometry.Line line: valid = line.IsValid; break;
                case Rhino.Geometry.GeometryBase g when g.GetType().Assembly == typeof(Rhino.Geometry.GeometryBase).Assembly &&
                    !OperationAdapter.Oversize(g) && g.MemoryEstimate() <= 262144:
                    valid = g.IsValid; break;
                default: return TreeItemState.Unknown;
            }
            return valid ? TreeItemState.Valid : TreeItemState.Invalid;
        }

        internal readonly TreeComparison Trees = new();

        void ScanTree(Grasshopper2.Data.ITree tree, string label, int index, bool itemAccess)
        {
            // LeafCount preserves null slots. ItemCount would shift every index after a null.
            var portName = index == -1 ? label : label.Substring(index < -1 ? "Output ".Length : "Input ".Length);
            var scan = new TreeDiagnostics(portName, index < -1, tree.PathCount, tree.LeafCount);
            treeBudget.Start();
            try
            {
                bool more = true;
                int sampled = 0;
                for (int b = 0; b < tree.PathCount && more; b++)
                {
                    if (b >= TreeDiagnostics.MaxBranches || treeBudget.ElapsedMilliseconds >= 12) { scan.Limit(); break; }
                    var twig = tree.Twigs[b];
                    if (!scan.Branch(tree.Paths[b].ToString(), twig.LeafCount)) break;
                    for (int i = 0; i < twig.LeafCount; i++)
                    {
                        if (sampled >= TreeDiagnostics.MaxItems || treeBudget.ElapsedMilliseconds >= 12)
                        { scan.Limit(); more = false; break; }
                        sampled++;
                        var state = tree.NullAt(b,i) ? TreeItemState.Null : Classify(twig.ItemAt(i));
                        if (!scan.Item(i,state)) { more = false; break; }
                    }
                }
            }
            catch (Exception) { scan.Limit(); }
            finally { treeBudget.Stop(); }
            Partial |= scan.Partial;
            if (index != -1) Trees.Add(scan,itemAccess);
            if (scan.Details.Length > 0) Details.Append(" · ").Append(scan.Details);
            if (scan.HasIssue && !Observations.ContainsKey(index))
            {
                Observations[index] = scan.Finding;
                ValueObservation ??= scan.Finding;
            }
        }

        internal void Read(IDocumentObject obj, string label, int index, bool messagesOnly, bool compareTrees = false)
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
            if (phase == Phase.Faulted || state.FaultException != null)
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
                if (tree?.LeafCount == 0 && index >= 0 && port.Access == Access.Item &&
                    port.Requirement == Requirement.MustExist)
                {
                    Observations[index] = label + " needs an item but received none.";
                    ValueObservation ??= Observations[index];
                    Details.Append(" · required item absent");
                }
                if (tree?.LeafCount == 1)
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
                if (tree != null) ScanTree(tree,label,index,port.Access == Access.Item || (compareTrees && port.Access == Access.Tree));
                Reference(tree,label,index);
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

    static Facts Inspect(IDocumentObject obj, bool messagesOnly, double tolerance, IParameter via = null)
    {
        var facts = new Facts();
        facts.Read(obj,"Node · " + Label(obj),-1,messagesOnly);
        if (obj is Component c)
        {
            var p = c.Parameters;
            // GH2 Division receives whole trees even for element-wise numeric operations.
            // Compare layouts only. Do not infer how the solver paired items.
            var type = c.GetType();
            bool compareTrees = !messagesOnly && type.Name == "Division" &&
                type.Assembly.GetName().Name == "G2MathsComponents" && p.InputCount == 2;
            facts.Partial |= p.InputCount > MaxPorts || p.OutputCount > MaxPorts;
            for (int i=0; i<Math.Min(MaxPorts,p.InputCount); i++)
                facts.Read(p.Input(i),$"Input {i+1} · " + Label(p.Input(i)),i,messagesOnly,compareTrees);
            for (int i=0; i<Math.Min(MaxPorts,p.OutputCount); i++)
                if (via == null || ReferenceEquals(via,p.Output(i)))
                    facts.Read(p.Output(i),$"Output {i+1} · " + Label(p.Output(i)),-2-i,messagesOnly,compareTrees);
            if (!messagesOnly && facts.Fresh)
            {
                var comparison = facts.Trees.Describe();
                if (!string.IsNullOrEmpty(comparison)) facts.Details.AppendLine(comparison);
            }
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
            var check = root is Component reporter && first.Fresh
                ? OperationAdapter.Evaluate(reporter,tolerance,notice != null,notice?.Input ?? -1,ref partial) : null;
            var details = new StringBuilder().Append(name).Append(" · ").AppendLine(root.InstanceId.ToString()).Append(first.Details);
            var candidates = new List<GraphCandidate>();
            var queue = new Queue<(IDocumentObject Obj,int Depth,string Path,IParameter Via)>();
            var seen = new HashSet<Guid> {root.InstanceId};
            var firstPort = new Dictionary<Guid,IParameter>();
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
                    if (!seen.Add(owner.InstanceId))
                    {
                        // The node budget is per owner. Do not imply all its outputs were inspected.
                        if (!ReferenceEquals(firstPort.GetValueOrDefault(owner.InstanceId),source)) partial=true;
                        continue;
                    }
                    firstPort[owner.InstanceId]=source;
                    queue.Enqueue((owner,depth,Label(owner)+" ["+Label(source)+"] → "+Label(input)+" on "+path,source));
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
                var (obj,depth,path,via) = queue.Dequeue();
                try
                {
                    var facts = Inspect(obj,false,tolerance,via);
                    partial |= facts.Partial || !facts.Fresh;
                    details.AppendLine(path).Append(facts.Details);
                    if (!facts.Fresh) continue;
                    var m = facts.Notices.OrderByDescending(n=>n.Severity=="Error").FirstOrDefault();
                    var result = obj is Component upstream
                        ? OperationAdapter.Evaluate(upstream,tolerance,m != null,m?.Input ?? -1,ref partial,via) : null;
                    var issue = (m == null || m.Input == -1 ? facts.Hint : null) ?? result?.Text ??
                        (m == null ? facts.ValueObservation : m.Port+" · "+m.Severity+" "+m.Text);
                    if (!string.IsNullOrWhiteSpace(issue))
                        candidates.Add(new GraphCandidate(obj.InstanceId,Label(obj),issue,path,depth) { Focus = m?.Input ?? -1 });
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
            if (check != null) details.Append("Port check · ").AppendLine(check.Text);
            var hint = scoped ? null : first.Hint;
            if (hint != null) check = null;
            var value = scoped ? first.Observations.GetValueOrDefault(notice.Input) : first.ValueObservation;
            bool issueHere = check != null || notice != null || hint != null || value != null;
            string finding = hint ?? check?.Finding ?? value ??
                (notice != null ? notice.Port+" reported "+(notice.Severity=="Error"?"an error.":"a warning.") :
                candidates.Count>0 ? "A connected source needs checking." :
                partial ? "No issue confirmed in this sample." : "No current warning or error found.");
            string why = candidates.Count>0 ? "Connected findings are leads. Wiring does not establish cause." :
                issueHere ? "Check the incoming data and the operation requirements." : "The intended output has not been verified.";
            string action = hint != null ? "Check the indicated inputs, then recompute and inspect the output." :
                candidates.Count>0 ? "Inspect " + candidates[0].Name + " and its inputs before changing this node." :
                issueHere ? "Inspect the input values and the first empty or invalid result. Then use Check Again." :
                "Compare the output with your expected result.";
            if (check != null)
            {
                why = check.Why;
                action = check.Action;
            }
            if (value != null && finding == value && first.MissingReferences.Contains(value)) {
                why = "Cached geometry may still produce a result. An ID alone cannot verify the source shape.";
                action = "Check the active Rhino model and the referenced object before selecting a replacement.";
            }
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
                first.Fresh ? notice?.Key ?? "" : "") { Focus = notice?.Input ?? -1 };
        }
        catch (Exception) { return null; }
    }
}
