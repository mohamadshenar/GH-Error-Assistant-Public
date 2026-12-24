using System;
using System.Diagnostics;
using Grasshopper.Kernel;
using Grasshopper.Kernel.Types;
using GHErrorAssistant.Core;
using Rhino;
using Rhino.Geometry;

namespace GHErrorAssistant
{
    // One UI-thread capture, no retained SDK objects. Limits apply to the entire
    // component, including upstream checks. A native call cannot be preempted.
    internal static class GrasshopperGeometry
    {
        private const int MaxInputs = 12, MaxSources = 3, MaxItems = 24, MaxPerPort = 6, MaxBranches = 4;
        private const long MaxMilliseconds = 35;

        // A silent empty output is not a runtime error. Explain only measured input facts.
        internal static string SilentObservation(IGH_Component component)
        {
            try
            {
                if (component == null || component.Phase != GH_SolutionPhase.Computed) return null;
                var snapshot = new GeometrySnapshot();
                CaptureTrees(component, snapshot, Stopwatch.StartNew());
                if (snapshot.TreeIssues.Count > 0)
                    return snapshot.TreeIssues[0].Finding + " Check this branch before using the result. Item numbering starts at zero.";
                if (GeometryInspection.Identify(component.ComponentGuid, component.GetType().Assembly.GetName().Name) != null &&
                    component.Params.Output.Count > 0 && NativeParameter(component.Params.Output[0]) &&
                    component.Params.Output[0].VolatileDataCount == 0)
                {
                    var evidence = Capture(component);
                    var observation = OperationChecks.Evaluate(evidence.Operation, evidence.Inputs, evidence.Outputs, false);
                    if (observation != null) return "No items on the first output. " + observation.Text;
                }
                if (!string.IsNullOrEmpty(snapshot.Comparison)) return snapshot.Comparison;
                return snapshot.Partial ? "Only part of the data could be checked. Uninspected items remain unknown." : null;
            }
            catch (Exception) { return null; }
        }

        internal static GeometrySnapshot Capture(IGH_Component component)
        {
            var snapshot = new GeometrySnapshot { Tolerance = double.NaN, Units = "" };
            if (component == null) return snapshot;
            var clock = Stopwatch.StartNew();
            int remaining = MaxItems;
            try
            {
                var doc = RhinoDoc.ActiveDoc;
                if (doc != null)
                {
                    snapshot.Tolerance = doc.ModelAbsoluteTolerance;
                    snapshot.Units = doc.ModelUnitSystem.ToString();
                }
                if (!(snapshot.Tolerance > 0) || double.IsInfinity(snapshot.Tolerance)) snapshot.Partial = true;
                snapshot.Operation = GeometryInspection.Identify(component.ComponentGuid, component.GetType().Assembly.GetName().Name);
                var inputs = component.Params.Input;
                if (inputs.Count > MaxInputs) snapshot.Partial = true;
                for (int i = 0; i < Math.Min(inputs.Count, MaxInputs); i++)
                {
                    if (remaining == 0 || clock.ElapsedMilliseconds >= MaxMilliseconds) { snapshot.Partial = true; break; }
                    try
                    {
                        var input = inputs[i];
                        if (!NativeParameter(input)) { snapshot.Partial = true; continue; }
                        snapshot.Expected[i] = ParameterTypeMetadata.Describe(() => input.Type);
                        snapshot.PortIds[i] = input.InstanceGuid;
                        var name = input.Name;
                        var summary = Summary(input, i, false);
                        snapshot.Inputs.Add(summary);
                        bool empty = summary.Count == 0;
                        int before = snapshot.Facts.Count;
                        if (!empty) ReadPort(input, i, name, false, doc, snapshot, clock, ref remaining, summary);
                        // A failed cast can leave the receiver empty or null. Only
                        // inspect directly wired sources. Never attribute those values
                        // to the receiver or use them for singleton point triples.
                        if (!empty && (snapshot.Facts.Count > before ||
                            (input.RuntimeMessageLevel != GH_RuntimeMessageLevel.Error &&
                             input.RuntimeMessageLevel != GH_RuntimeMessageLevel.Warning))) continue;
                        if (input.Sources.Count > MaxSources) snapshot.Partial = true;
                        for (int s = 0; s < Math.Min(input.Sources.Count, MaxSources); s++)
                        {
                            if (remaining == 0 || clock.ElapsedMilliseconds >= MaxMilliseconds) { snapshot.Partial = true; break; }
                            var source = input.Sources[s];
                            if (!NativeParameter(source) || component.OnPingDocument() == null ||
                                !ReferenceEquals(source.OnPingDocument(), component.OnPingDocument()))
                            { snapshot.Partial = true; continue; }
                            ReadPort(source, i, name + " (wired source " + (s + 1) + ": " + source.Name + ")",
                                true, doc, snapshot, clock, ref remaining);
                        }
                    }
                    catch (Exception) { snapshot.Partial = true; }
                }
                // Failed or in-progress solutions may expose an old output cache.
                // Only completed computations can supply output evidence.
                if (component.Phase == GH_SolutionPhase.Computed)
                {
                    var outputs = component.Params.Output;
                    if (outputs.Count > MaxInputs) snapshot.Partial = true;
                    for (int i = 0; i < Math.Min(outputs.Count, MaxInputs); i++)
                    {
                        if (clock.ElapsedMilliseconds >= MaxMilliseconds) { snapshot.Partial = true; break; }
                        try
                        {
                            var output = outputs[i];
                            if (!NativeParameter(output)) { snapshot.Partial = true; continue; }
                            var summary = Summary(output, i, true);
                            snapshot.OutputIds[i] = output.InstanceGuid;
                            snapshot.Outputs.Add(summary);
                            // Count whole trees, measure only singletons on output.
                            if (summary.Count == 1)
                                ReadPort(output, i, summary.Name, false, doc, snapshot, clock, ref remaining, summary, true);
                        }
                        catch (Exception) { snapshot.Partial = true; }
                    }
                }
            }
            catch (Exception) { snapshot.Partial = true; }
            if (snapshot.Inputs.Count + snapshot.Outputs.Count > 0)
                try
                {
                    if (component.Phase == GH_SolutionPhase.Computed)
                        CaptureTrees(component, snapshot, clock);
                }
                catch (Exception) { snapshot.Partial = true; }
            return snapshot;
        }

        // Alternate sides so a large input does not exhaust the entire sample.
        private static void CaptureTrees(IGH_Component component, GeometrySnapshot snapshot, Stopwatch clock)
        {
            var comparison = new TreeComparison();
            int remaining = 1024;
            if (component.Params.Input.Count > MaxInputs || component.Params.Output.Count > MaxInputs)
                snapshot.Partial = true;
            for (int i = 0; i < MaxInputs; i++)
                for (int side = 0; side < 2; side++)
                {
                    bool output = side == 1;
                    var ports = output ? component.Params.Output : component.Params.Input;
                    if (i >= ports.Count) continue;
                    if (remaining == 0 || clock.ElapsedMilliseconds >= MaxMilliseconds)
                    { snapshot.Partial = true; return; }
                    var port = ports[i];
                    if (!NativeParameter(port))
                    {
                        snapshot.Partial = true;
                        snapshot.TreeRows.Add($"{(output ? "Output" : "Input")} {i+1}: custom parameter data not inspected.");
                        continue;
                    }
                    var data = port.VolatileData;
                    var scan = new TreeDiagnostics(TreeDiagnostics.PortName(i, port.Name), output, data.PathCount, data.DataCount);
                    try
                    {
                        int local = TreeDiagnostics.MaxItems;
                        bool stop = false;
                        for (int b = 0; b < data.PathCount && !stop; b++)
                        {
                            if (clock.ElapsedMilliseconds >= MaxMilliseconds || b >= TreeDiagnostics.MaxBranches)
                            { scan.Limit(); break; }
                            var branch = data.get_Branch(b);
                            if (!scan.Branch(data.get_Path(b).ToString(), branch.Count)) break;
                            for (int j = 0; j < branch.Count; j++)
                            {
                                if (remaining == 0 || local == 0 || clock.ElapsedMilliseconds >= MaxMilliseconds)
                                { scan.Limit(); stop = true; break; }
                                remaining--; local--;
                                if (!scan.Item(j, Classify(branch[j]))) { stop = true; break; }
                            }
                        }
                    }
                    catch (Exception) { scan.Limit(); }
                    comparison.Add(scan, port.Access == GH_ParamAccess.item);
                    snapshot.Partial |= scan.Partial;
                    if (scan.HasIssue)
                        snapshot.TreeIssues.Add((port.InstanceGuid, port.Name + (output ? " output" : " input"), scan.Finding));
                    if (!string.IsNullOrEmpty(scan.Details)) snapshot.TreeRows.Add(scan.Details);
                }
            snapshot.Comparison = comparison.Describe();
            if (!string.IsNullOrEmpty(snapshot.Comparison)) snapshot.TreeRows.Insert(0, snapshot.Comparison);
        }

        private static TreeItemState Classify(object item)
        {
            if (item == null) return TreeItemState.Null;
            if (item is not IGH_Goo goo || item.GetType().Assembly != typeof(GH_Point).Assembly)
                return TreeItemState.Unknown;
            if (item is GH_Number n && !double.IsFinite(n.Value)) return TreeItemState.NonFinite;
            if (item is IGH_GeometricGoo g && g.IsReferencedGeometry && !g.IsGeometryLoaded)
                return TreeItemState.Unknown;
            GeometryBase shape = item switch {
                GH_Curve curve => curve.Value, GH_Surface surface => surface.Value,
                GH_Brep brep => brep.Value, GH_Mesh mesh => mesh.Value, _ => null
            };
            if (shape != null && Large(shape)) return TreeItemState.Unknown;
            if (shape == null && item is not (GH_Point or GH_Vector or GH_Plane or GH_Number or GH_Integer or GH_String or GH_Boolean))
                return TreeItemState.Unknown;
            return goo.IsValid ? TreeItemState.Valid : TreeItemState.Invalid;
        }

        private static bool NativeParameter(IGH_Param p) =>
            p != null && p.GetType().Assembly == typeof(GH_Point).Assembly;

        private static PortFact Summary(IGH_Param p, int index, bool output) => new()
        {
            Name = p.Name, Index = index, Count = p.VolatileDataCount, Required = !output && !p.Optional,
            Kind = ParameterTypeMetadata.Describe(() => p.Type), SingleBranch = p.VolatileData.PathCount == 1
        };

        private static void ReadPort(IGH_Param port, int input, string name, bool upstream,
            RhinoDoc doc, GeometrySnapshot snapshot, Stopwatch clock, ref int remaining, PortFact summary = null, bool output = false)
        {
            var tree = port.VolatileData;
            int total = tree.DataCount, read = 0;
            int branches = Math.Min(tree.PathCount, MaxBranches);
            for (int index = 0; index < MaxPerPort && read < total; index++)
            {
                bool found = false;
                for (int b = 0; b < branches && read < MaxPerPort; b++)
                {
                    if (remaining == 0 || clock.ElapsedMilliseconds >= MaxMilliseconds) { snapshot.Partial = true; return; }
                    var branch = tree.get_Branch(b);
                    if (index >= branch.Count) continue;
                    found = true;
                    read++;
                    remaining--;
                    var item = branch[index];
                    if (item == null || item.GetType().Assembly != typeof(GH_Point).Assembly)
                    { snapshot.Partial = true; continue; }
                    var type = item.GetType();
                    var single = total == 1 && summary?.Count == 1 ? summary : null;
                    if (single != null && item is GH_Integer integer) single.Number = integer.Value;
                    // Keep only exceptional values. A finite Number alone is not
                    // evidence of a problem or a reason to override other advice.
                    if (type == typeof(GH_Number))
                    {
                        double value = ((GH_Number)item).Value;
                        if (single != null) single.Number = value;
                        var label = GeometryInspection.NonFiniteLabel(value);
                        if (label != null && !upstream && !output)
                            snapshot.Facts.Add(new GeometryFact {
                                Input = input, Name = name, Kind = "Number", Path = tree.get_Path(b) + "[" + index + "]",
                                NonFinite = label, Reference = "", Single = total == 1
                            });
                        continue;
                    }
                    string kind = type == typeof(GH_Point) ? "Point" : type == typeof(GH_Vector) ? "Vector" :
                        type == typeof(GH_Curve) ? "Curve" : type == typeof(GH_Surface) ? "Surface" :
                        type == typeof(GH_Brep) ? "Brep" : type == typeof(GH_Mesh) ? "Mesh" : null;
                    if (kind == null) continue;
                    var fact = new GeometryFact
                    {
                        Input = input, Name = name, Kind = kind, Path = tree.get_Path(b) + "[" + index + "]",
                        Upstream = upstream, Single = !upstream && total == 1, Reference = "",
                        X = double.NaN, Y = double.NaN, Z = double.NaN
                    };
                    try { Measure(item, fact, doc, snapshot, clock, single); }
                    catch (Exception) { snapshot.Partial = true; }
                    if (single != null)
                    {
                        single.Kind = kind;
                        single.Valid = fact.Valid;
                        single.Closed = fact.Closed;
                        single.Planar = fact.Planar;
                        single.Solid = fact.Solid;
                    }
                    if (!output) snapshot.Facts.Add(fact);
                }
                if (!found || read >= MaxPerPort) break;
            }
            if (read < total) snapshot.Partial = true;
        }

        // Native validity, topology, plane and equality queries can scan the
        // entire object. Check cheap counts on BOTH sides before calling them.
        // A skipped test stays unknown. Counts are heuristics, not a timeout.
        internal static bool Large(GeometryBase geometry)
        {
            if (geometry is Mesh mesh) return mesh.Vertices.Count > 20000 || mesh.Faces.Count > 20000;
            if (geometry is Brep brep) return brep.Faces.Count > 128 || brep.Edges.Count > 512 || brep.Trims.Count > 1024;
            if (geometry is PolyCurve poly) return poly.SegmentCount > 512;
            if (geometry is PolylineCurve line) return line.PointCount > 4096;
            if (geometry is NurbsCurve spline) return spline.Points.Count > 4096;
            return false;
        }

        private static void Measure(object item, GeometryFact fact, RhinoDoc doc, GeometrySnapshot snapshot, Stopwatch clock, PortFact single)
        {
            var goo = item as IGH_GeometricGoo;
            bool loaded = goo == null || goo.IsGeometryLoaded;
            GeometryBase geometry = null;
            if (!loaded) snapshot.Partial = true;
            else if (item is GH_Point point)
            {
                var p = point.Value;
                fact.Valid = p.IsValid;
                if (p.IsValid) { fact.X = p.X; fact.Y = p.Y; fact.Z = p.Z; }
            }
            else if (item is GH_Vector vector)
            {
                var v = vector.Value;
                fact.Valid = v.IsValid;
                if (single != null && v.IsValid) single.Length = v.Length;
                if (v.IsValid) { fact.X = v.X; fact.Y = v.Y; fact.Z = v.Z; }
            }
            else
            {
                if (item is GH_Curve curve) geometry = curve.Value;
                else if (item is GH_Surface surface) geometry = surface.Value;
                else if (item is GH_Brep brep) geometry = brep.Value;
                else if (item is GH_Mesh mesh) geometry = mesh.Value;
                if (geometry == null || Large(geometry) || clock.ElapsedMilliseconds >= MaxMilliseconds) snapshot.Partial = true;
                else fact.Valid = geometry.IsValid;
                if (fact.Valid == true && clock.ElapsedMilliseconds < MaxMilliseconds)
                {
                    if (geometry is Curve c)
                    {
                        fact.Closed = c.IsClosed;
                        if (snapshot.Tolerance > 0 && !double.IsInfinity(snapshot.Tolerance))
                            fact.Planar = c.IsPlanar(snapshot.Tolerance);
                        if (single != null && clock.ElapsedMilliseconds < MaxMilliseconds &&
                            snapshot.Operation is "Sweep 1" or "Sweep 2" or "Divide Curve" or "Pipe" or "Offset")
                        {
                            // GetLength can return 0 on failure. Only confirm zero on a degenerate bounding box.
                            var box = c.GetBoundingBox(false);
                            if (box.IsValid && box.Min == box.Max) single.Length = 0;
                        }
                    }
                    else if (geometry is Brep b) fact.Solid = b.IsSolid;
                    else if (geometry is Mesh m)
                    {
                        fact.Closed = m.IsClosed;
                        if (single != null && snapshot.Operation == "Mesh Boolean" && clock.ElapsedMilliseconds < MaxMilliseconds)
                            single.Manifold = m.IsManifold(true, out _, out _);
                    }
                }
                else if (fact.Valid == true) snapshot.Partial = true;
            }
            if (goo == null || !goo.IsReferencedGeometry) return;
            fact.Reference = "Rhino reference could not be checked.";
            if (goo.ReferenceID == Guid.Empty || doc == null || clock.ElapsedMilliseconds >= MaxMilliseconds)
            { snapshot.Partial = true; return; }
            var obj = doc.Objects.FindId(goo.ReferenceID);
            if (obj == null) { fact.MissingId = true; fact.Reference = "Reference ID not found in the active Rhino file."; return; }
            fact.Reference = "Rhino ID found. Geometry comparison unavailable.";
            if (!loaded || fact.Valid != true || clock.ElapsedMilliseconds >= MaxMilliseconds)
            { snapshot.Partial = true; return; }
            var original = obj.Geometry;
            bool same;
            if (original is Point p0 && item is GH_Point p1) same = p0.Location.Equals(p1.Value);
            else if (geometry != null && original != null && geometry.GetType() == original.GetType() &&
                     !Large(original) && original.IsValid && clock.ElapsedMilliseconds < MaxMilliseconds)
                same = GeometryBase.GeometryEquals(original, geometry);
            else { snapshot.Partial = true; return; }
            fact.Reference = same ? "Cached geometry matches its Rhino reference exactly." :
                "Cached geometry differs from its Rhino reference. Processing can change geometry.";
        }
    }
}
