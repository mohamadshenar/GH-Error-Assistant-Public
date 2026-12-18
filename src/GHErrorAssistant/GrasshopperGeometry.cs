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
                        bool empty = input.VolatileDataCount == 0;
                        int before = snapshot.Facts.Count;
                        if (!empty) ReadPort(input, i, name, false, doc, snapshot, clock, ref remaining);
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
            }
            catch (Exception) { snapshot.Partial = true; }
            return snapshot;
        }

        private static bool NativeParameter(IGH_Param p) =>
            p != null && p.GetType().Assembly == typeof(GH_Point).Assembly;

        private static void ReadPort(IGH_Param port, int input, string name, bool upstream,
            RhinoDoc doc, GeometrySnapshot snapshot, Stopwatch clock, ref int remaining)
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
                    // Keep only exceptional values. A finite Number alone is not
                    // evidence of a problem or a reason to override other advice.
                    if (type == typeof(GH_Number))
                    {
                        var label = GeometryInspection.NonFiniteLabel(((GH_Number)item).Value);
                        if (label != null && !upstream)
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
                    try { Measure(item, fact, doc, snapshot, clock); }
                    catch (Exception) { snapshot.Partial = true; }
                    snapshot.Facts.Add(fact);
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

        private static void Measure(object item, GeometryFact fact, RhinoDoc doc, GeometrySnapshot snapshot, Stopwatch clock)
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
                    }
                    else if (geometry is Brep b) fact.Solid = b.IsSolid;
                    else if (geometry is Mesh m) fact.Closed = m.IsClosed;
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
