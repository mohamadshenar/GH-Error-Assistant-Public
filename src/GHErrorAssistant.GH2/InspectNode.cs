using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Grasshopper2.Components;
using Grasshopper2.Doc;
using Grasshopper2.Parameters;
using Grasshopper2.UI;
using GrasshopperIO;
using GHErrorAssistant.Core;
using Rhino.Geometry;

namespace GHErrorAssistant.GH2;

[IoId("d7698c2b-5e26-4b75-9d71-9ab5203fbe6f")]
public sealed class InspectNode : Component
{
    public InspectNode() : base(new Nomen("Inspect Node", "Connect an output to review its source and nearby upstream messages.", "Error Assistant", "Diagnostics", 0, Rank.Hidden, "Inspect Node")) { }
    public InspectNode(IReader reader) : base(reader) { }

    protected override void AddInputs(InputAdder inputs) =>
        inputs.AddGeneric("Output to inspect", "G", "Connect the output of the node to investigate.", Access.Tree, Requirement.MayBeMissing);

    protected override void AddOutputs(OutputAdder outputs) =>
        outputs.AddText("Report", "R", "Bounded observations from the connected graph.", Access.Item);

    // Never zip lists across paths or assume a wire proves a cause.
    internal static object Singleton(IParameter p)
    {
        if (p.State.Phase != Phase.Completed) return null;
        var tree = p.State.Data?.Tree();
        if (tree?.LeafCount != 1 || tree.ItemCount != 1 || p.State.FaultException != null) return null;
        var item = tree.AllItems.Cast<object>().FirstOrDefault();
        return item is Grasshopper2.Data.IPear pear ? pear.Item : item;
    }

    internal static string CheckInputs(Component node, double tolerance, bool reliable)
    {
        var parameters = node.Parameters;
        var type = node.GetType();
        var operation = (type.Assembly.GetName().Name, type.Name);
        // A planar loop can be inclined. Avoid interpreting an open segment of a group as an open loop.
        if (operation == ("G2SurfaceComponents", "SurfaceFromBoundaries") && parameters.InputCount == 2 &&
            Singleton(parameters.Input(0)) is Curve edge && !OperationAdapter.Oversize(edge))
        {
            bool valid = edge.IsValid;
            bool? closed = valid ? edge.IsClosed : null;
            bool? planar = valid && double.IsFinite(tolerance) && tolerance > 0 ? edge.IsPlanar(tolerance) : null;
            if (!valid || closed == false || planar == false)
            {
                var advice = BoundaryAdvice.For(planar,closed,valid);
                string scope = planar == false && !reliable ? $"At reference tolerance {tolerance:G6}, verify the working tolerance. " : "";
                return scope + advice.Finding + " " + advice.Why.Replace("Boundary Surfaces", "Surface From Boundaries") + " " + advice.Action;
            }
        }
        if (operation == ("G2MathsComponents", "Division") && parameters.InputCount == 2 &&
            Singleton(parameters.Input(1)) is double denominator && denominator == 0)
            return "Division by zero. Check the second input. Choose a nonzero divisor or handle zero separately.";
        if (operation is ("G2CurveComponents", "LineNPoints" or "PolylineNPoints") &&
            parameters.InputCount > 0 && parameters.Input(0).State.Phase == Phase.Completed && parameters.Input(0).State.Data?.Tree()?.LeafCount is 0 or 1)
            return "Too few points. Supply at least two distinct points together in the same branch.";
        if (operation is not (("G2CurveComponents", "Line2Points" or "Circle3Points" or "Triangle3Points")
            or ("G2VectorComponents", "Plane3Points" or "VectorFrom2Points"))) return null;
        if (parameters.InputCount < 2 || Singleton(parameters.Input(0)) is not Point3d a ||
            Singleton(parameters.Input(1)) is not Point3d b || !a.IsValid || !b.IsValid) return null;
        if (type.Name is "Line2Points" or "VectorFrom2Points")
            return a == b ? "The two points coincide. The displacement is zero. Choose distinct points if you need a direction." : null;
        if (parameters.InputCount < 3 || Singleton(parameters.Input(2)) is not Point3d c || !c.IsValid) return null;
        var config = GeometryRules.Classify(a.X,a.Y,a.Z,b.X,b.Y,b.Z,c.X,c.Y,c.Z,tolerance);
        return config switch {
            GeometryRules.Configuration.Coincident => "Two points coincide. Supply three distinct points.",
            GeometryRules.Configuration.Collinear => "The points lie on one line. Choose a third point off that line.",
            GeometryRules.Configuration.NearLimit => ToleranceNote.Prefix(reliable,tolerance) + "The points are nearly aligned. Check spacing and units.",
            _ => null
        };
    }

    protected override void Process(IDataAccess data)
    {
        var text = new StringBuilder();
        try
        {
            bool reliable = data.GetTolerance(out double tolerance);
            var queue = new Queue<(IParameter port, int depth)>();
            var seen = new HashSet<Guid>();
            var doc = Document;
            bool partial = false;
            void Follow(IParameter input, int depth)
            {
                for (int i = 0; i < input.Inputs.Count; i++)
                {
                    if (depth > 3 || queue.Count >= 12 || i >= 12) { partial = true; break; }
                    var source = doc?.Objects.FindParameter(input.Inputs[i]);
                    if (source == null || !ReferenceEquals(doc,source.Document)) { partial = true; continue; }
                    queue.Enqueue((source, depth));
                }
            }
            void Describe(IDocumentObject obj, string label)
            {
                var state = obj.State;
                var name = string.IsNullOrWhiteSpace(obj.DisplayName) ? obj.Nomen.Name : obj.DisplayName;
                text.Append(label).Append(string.IsNullOrWhiteSpace(name) ? obj.GetType().Name : name).Append(" · ").Append(state.Phase);
                var cached = state.Data;
                if (state.FaultException != null) text.Append(" · fault reported");
                if (state.Phase != Phase.Completed) { text.AppendLine(" · cached values skipped"); return; }
                if (cached == null) { text.AppendLine(" · no cached result"); return; }
                if (obj is IParameter port)
                {
                    var tree = cached.Tree();
                    text.Append(tree == null ? " · data unavailable" : $" · {tree.ItemCount} items");
                    if (tree?.ItemCount == 1 && Singleton(port) is double number)
                        text.Append(double.IsFinite(number) ? $" · {number:G8}" :
                            " · Non-finite number. Check the inputs before using this value.");
                }
                text.AppendLine();
                var messages = cached.Messages;
                if (messages == null) return;
                foreach (var message in messages.Errors.Concat(messages.Warnings).Take(3))
                {
                    var line = message.Text ?? "";
                    text.Append("  ").Append(message.Level).Append(" · ").AppendLine(line.Length > 240 ? line.Substring(0,240) + "…" : line);
                }
                if (messages.ErrorCount + messages.WarningCount > 3) partial = true;
            }

            Follow(Parameters.Input(0), 0);
            if (queue.Count == 0) text.AppendLine("Connect an output to inspect its source.");
            while (queue.Count > 0 && seen.Count < 8 && text.Length < 5000)
            {
                var (port, depth) = queue.Dequeue();
                var node = port.FoundingObject ?? port;
                if (doc == null || !ReferenceEquals(node.Document, doc) || ReferenceEquals(node, this))
                { partial = true; continue; }
                if (!seen.Add(node.InstanceId)) continue;
                Describe(node, depth == 0 ? "Connected · " : $"Upstream {depth} · ");
                if (node is Component component)
                {
                    var ports = component.Parameters;
                    var messages = component.State.Phase == Phase.Completed ? component.State.Data?.Messages : null;
                    // A faulted operation can still have completed inputs. Never read failed outputs here.
                    var finding = component.State.Phase is Phase.Completed or Phase.Faulted
                        ? CheckInputs(component, tolerance, reliable) : null;
                    finding ??= OperationAdapter.Evaluate(component,tolerance,
                        messages?.WarningCount > 0 || messages?.ErrorCount > 0,-1,ref partial)?.Text;
                    if (finding != null) text.Append("  Port check · ").AppendLine(finding);
                    if (ports.InputCount > 8 || ports.OutputCount > 8) partial = true;
                    for (int i = 0; i < Math.Min(8, ports.InputCount); i++)
                    {
                        var input = ports.Input(i);
                        Describe(input, "  In · ");
                        Follow(input, depth+1);
                    }
                    for (int i = 0; i < Math.Min(8, ports.OutputCount); i++)
                        Describe(ports.Output(i), "  Out · ");
                }
                else Follow(port, depth+1);
            }
            if (partial || queue.Count > 0) text.AppendLine("Inspection limited. Some items may be omitted.");
            if (seen.Count > 0) text.Append("Cached data can be older than a failed solve. Check upstream warnings first. A wire alone does not establish the cause.");
        }
        catch (Exception) { text.AppendLine("Inspection incomplete. Check the connected node directly."); }
        data.SetItem(0, text.ToString());
    }
}
