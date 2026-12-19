using System;
using System.Collections.Generic;

namespace GHErrorAssistant.Core
{
    // Scalar snapshots only. Count is the full port count (-1 = unknown).
    // A property of a sampled item must never be applied to the entire tree.
    internal sealed class PortFact
    {
        public int Index = -1, Count = -1;
        public string Name = "", Kind = "";
        public bool Required = false, SingleBranch = false;
        public bool? Valid = null, Closed = null, Planar = null, Solid = null, Manifold = null;
        public double? Number = null, Length = null;
    }

    internal sealed class OperationFinding
    {
        public readonly string Finding, Why, Action;
        public readonly int Input, Output;
        public string Text => Finding + " " + Why + " " + Action;
        internal OperationFinding(string finding, string why, string action, int input = -1, int output = -1)
        {
            Finding = finding;
            Why = why;
            Action = action;
            Input = input;
            Output = output;
        }
    }

    internal static class OperationChecks
    {
        // The adapter identifies the built-in operation, never the user nickname.
        private static (string Why, string Action) Guide(string op) => op switch
        {
            "Boundary Surfaces" => ("The edges need to form closed loops in one plane.", "Check for gaps, overlaps and loops on different planes."),
            "Loft" => ("A loft connects ordered sections.", "Preview one branch. Check section order, curve direction and closed-curve seams."),
            "Sweep 1" => ("The section curves guide the shape along a rail.", "Check section order and where each section meets the rail."),
            "Sweep 2" => ("Two rails guide the shape between sections.", "Check both rail directions and where the sections meet each rail."),
            "Patch" => ("Patch fits an approximate surface to constraints.", "Preview the constraints. Add interior samples for relief and check the edge fit."),
            "Boolean Difference" => ("The cutter and target may not enclose overlapping volumes.", "Check the solid orientation and intersection curves. Inspect touching or coincident faces."),
            "Fillet" => ("A rounding arc needs space on both sides.", "Check the selected ends or edges and try a smaller positive radius in model units."),
            "Offset" => ("An offset can cross itself around tight bends.", "Inspect direction and distance. Try a smaller magnitude and check the resulting segments."),
            "Extrusion" or "Extrude" => ("The direction and distance determine how far the profile moves.", "Preview the profile and direction. Check the vector length and model units."),
            "Surface Split" => ("A split needs a cut that divides the face.", "Inspect the intersection. On a surface, check for a closed loop or a cut reaching both edges."),
            "Mesh Boolean" => ("Open or non-manifold meshes can make inside and outside ambiguous.", "Check naked edges, face normals and overlap before repeating the mesh operation."),
            "Pipe" => ("The pipe follows a rail with one or more radii.", "Check radius values, their positions along the curve and tight rail bends."),
            "Divide Curve" => ("Division needs a usable curve and segment count.", "Check curve length and the number of segments. Inspect each branch separately."),
            "Evaluate Curve" => ("A curve parameter is a position in the curve domain.", "Compare the parameter with the domain. A fraction of the domain can differ from the same fraction of arc length."),
            "Delaunay 3D" => ("A tetrahedron needs four distinct points outside a single plane.", "Check each branch for duplicate or coplanar points. For flat data, use planar triangulation."),
            "Evaluate Surface" => ("A UV coordinate describes a location in a surface domain.", "Compare U and V with the surface domains. Check trimmed regions before changing parameters."),
            "Delaunay Mesh" => ("Triangulation needs at least three distinct non-collinear projected points.", "Check for duplicate or aligned points in the working plane and inspect each branch."),
            "Area" => ("A curve needs a well-defined planar region for a flat area.", "Check closure and planarity. For terrain area, measure the actual surface instead."),
            "Volume" => ("An open shell may not enclose a volume.", "Check naked edges, orientation and solid validity."),
            _ => (null, null)
        };

        public static OperationFinding Evaluate(string operation, IReadOnlyList<PortFact> inputs,
            IReadOnlyList<PortFact> outputs, bool hasWarning, int focus = -1)
        {
            var guide = Guide(operation);
            static string Label(PortFact p, bool output) => string.IsNullOrWhiteSpace(p.Name)
                ? (output ? "Output " : "Input ") + (p.Index+1) : p.Name;
            static bool Named(PortFact p, string name) =>
                string.Equals(p.Name?.Trim(), name, StringComparison.OrdinalIgnoreCase);
            for (int side=0; side<2; side++)
            {
                bool output = side==1;
                if (output && focus>=0) return null;
                var ports = output ? outputs : inputs;
                if (ports==null) continue;
                for (int i=0; i<Math.Min(ports.Count,12); i++)
                {
                    var p = ports[i];
                    if (p==null || p.Index<0 || (focus>=0 && p.Index!=focus) || p.Count<0) continue;
                    // GH2 encodes a focused output as -2 minus its index.
                    if (focus <= -2 && (!output || p.Index != -2-focus)) continue;
                    var label=Label(p,output);
                    OperationFinding Report(string what, string why, string action) =>
                        new OperationFinding(what,why,action,output ? -1 : p.Index,output ? p.Index : -1);
                    if (p.Count==0)
                    {
                        if (!output && p.Required)
                            return Report(label+" received no items.", "This input needs data.", "Inspect the connected output or supply a value of the expected type.");
                        continue;
                    }
                    if (!output && p.Index==0 && p.SingleBranch && p.Kind=="Point")
                    {
                        if (operation=="Delaunay Mesh" && p.Count<3)
                            return Report(label+" contains fewer than three points.",guide.Why,guide.Action);
                        if (operation=="Delaunay 3D" && p.Count<4)
                            return Report(label+" contains fewer than four points.",guide.Why,guide.Action);
                    }
                    if (p.Count!=1) continue;
                    if (p.Number.HasValue && !double.IsFinite(p.Number.Value))
                        return Report(label+" contains a non-finite number.", "This value cannot represent a finite measurement.",
                            "Inspect the calculation producing the value before passing it to a geometry operation.");
                    if (p.Valid==false)
                        return Report(label+" contains an invalid "+(string.IsNullOrWhiteSpace(p.Kind)?"item":p.Kind)+".",
                            "The checked value failed its validity test.", "Inspect this item and the operation that produced it.");
                    if (output || guide.Why==null) continue;
                    if (operation=="Boundary Surfaces" && p.Kind=="Curve" && (p.Planar==false || p.Closed==false))
                    {
                        var advice=BoundaryAdvice.For(p.Planar,p.Closed,p.Valid);
                        return Report(advice.Finding,advice.Why,advice.Action);
                    }
                    if (hasWarning && operation=="Loft" && p.Kind=="Curve" && p.SingleBranch && p.Index==0)
                        return Report(label+" contains only one section.",guide.Why, "Check whether an end point supplies another section. Otherwise provide at least two compatible curves on the same branch.");
                    if (operation=="Divide Curve" && (Named(p,"Count") || Named(p,"Segments") || Named(p,"Division Count")) && p.Number<=0)
                        return Report(label+" is zero or negative.",guide.Why,"Use a positive whole number for the segment count.");
                    if (hasWarning && operation is "Pipe" or "Fillet" && (Named(p,"Radius") || Named(p,"Radii")) && p.Number<=0)
                        return Report(label+" is zero or negative.", "A regular round section needs a positive radius.", "Check the radius and units. Verify whether a zero-radius tip is intentional.");
                    if (operation is "Extrude" or "Extrusion" && p.Kind=="Vector" && p.Length==0)
                        return Report(label+" is a zero vector.",guide.Why,"Choose a nonzero direction and check the extrusion distance.");
                    if (p.Kind=="Curve" && p.Length==0 && operation is "Sweep 1" or "Sweep 2" or "Divide Curve" or "Pipe" or "Offset")
                        return Report(label+" contains a zero-length curve.",guide.Why,guide.Action);
                    if (operation=="Mesh Boolean" && p.Kind=="Mesh" && p.Manifold==false)
                        return Report(label+" is non-manifold.",guide.Why,guide.Action);
                    // Some hosts accept signed or zero distances, open shapes or
                    // out-of-domain UVs. Never create errors from these alone.
                    if (!hasWarning) continue;
                    if (operation=="Offset" && Named(p,"Distance") && p.Number==0)
                        return Report(label+" is zero.", "A zero offset does not move the shape.", "Check whether a displacement is intended before changing the distance.");
                    if (operation is "Volume" or "Boolean Difference" or "Mesh Boolean" &&
                        p.Kind is "Brep" or "Mesh" && (p.Solid==false || p.Closed==false))
                        return Report(label+" is not a closed solid.",guide.Why,guide.Action);
                    if (operation=="Area" && p.Kind=="Curve" && (p.Planar==false || p.Closed==false))
                        return Report(label+(p.Planar==false?" is non-planar.":" is open."),guide.Why,guide.Action);
                }
            }
            // Only report an observed empty primary result alongside a warning.
            // Secondary ports are often optional. Counts alone cannot prove failure.
            if (hasWarning && focus is -1 or -2 && outputs!=null && guide.Why!=null)
                for (int i=0; i<Math.Min(outputs.Count,12); i++)
                    if (outputs[i] is { Index:0, Count:0 } port)
                        return new OperationFinding(Label(port,true)+" has no output items.",guide.Why,guide.Action,output:0);
            return null;
        }
    }
}
