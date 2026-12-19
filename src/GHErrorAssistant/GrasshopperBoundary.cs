using System;
using System.Diagnostics;
using System.Globalization;
using Grasshopper.Kernel;
using Grasshopper.Kernel.Types;
using GHErrorAssistant.Core;
using Rhino;
using Rhino.Geometry;

namespace GHErrorAssistant
{
    // UI-thread snapshot only. Never load unresolved goo or retain Rhino geometry.
    internal static class GrasshopperBoundary
    {
        private static readonly Guid BoundaryId = new Guid("d51e9b65-aa4e-4fd6-976c-cef35d421d05");
        private static readonly Guid JoinId = new Guid("8073a420-6bec-49e3-9b18-367f6fd76ac3");

        internal static BoundaryAdvice Capture(IGH_Component component)
        {
            if (component == null || component.ComponentGuid != BoundaryId ||
                component.GetType().Assembly.GetName().Name != "SurfaceComponents") return null;
            var unknown = BoundaryAdvice.For(null, null, null);
            unknown.Detail = "No usable cached curve or active Rhino model tolerance was available.";
            try
            {
                var doc = RhinoDoc.ActiveDoc;
                if (doc == null || component.Params.Input.Count == 0) return unknown;
                double tolerance = doc.ModelAbsoluteTolerance;
                if (!(tolerance > 0) || double.IsInfinity(tolerance)) return unknown;
                var clock = Stopwatch.StartNew();
                var edge = component.Params.Input[0];
                var tree = edge.VolatileData;
                var result = unknown;
                int rank = 0, examined = 0, checkedCurves = 0;
                // Round robin over a small sample. Never infer that every loop is
                // coplanar from individual curve tests, or identify a failed branch by guess.
                for (int item = 0; item < 8 && examined < 8 && clock.ElapsedMilliseconds < 30; item++)
                {
                    bool found = false;
                    for (int b = 0; b < Math.Min(8, tree.PathCount) && examined < 8 && clock.ElapsedMilliseconds < 30; b++)
                    {
                        var branch = tree.get_Branch(b);
                        if (item >= branch.Count) continue;
                        found = true;
                        examined++;
                        if (!(branch[item] is GH_Curve goo) || goo.GetType() != typeof(GH_Curve) || !goo.IsGeometryLoaded) continue;
                        var curve = goo.Value;
                        if (curve == null || GrasshopperGeometry.Large(curve)) continue;
                        bool valid = curve.IsValid;
                        bool? planar = valid ? curve.IsPlanar(tolerance) : (bool?)null;
                        bool? closed = valid ? curve.IsClosed : (bool?)null;
                        checkedCurves++;
                        int score = !valid ? 4 : planar == false ? 3 : closed == false ? 2 : 1;
                        if (score <= rank) continue;
                        rank = score;
                        result = BoundaryAdvice.For(planar, closed, valid);
                        result.Detail = "Edges " + tree.get_Path(b) + " [" + item + "] (zero-based). " +
                            (valid ? (planar == true ? "Planar" : "Non-planar") + (closed == true ? ", closed." : ", open.") : "Invalid curve.") +
                            " Model tolerance " + tolerance.ToString("G6", CultureInfo.InvariantCulture) + " " + doc.ModelUnitSystem + ".";
                    }
                    if (!found) break;
                }
                result.Detail += " Checked " + checkedCurves + " of " + edge.VolatileDataCount +
                    " cached items. Loop intersections and shared planes were not tested.";
                if (edge.VolatileDataCount > 1)
                    result.Why += " This is one sampled edge. The warning does not identify the failing loop.";
                if (component.Phase == GH_SolutionPhase.Computed && component.Params.Output.Count == 1 &&
                    component.Params.Output[0].GetType().Assembly == typeof(GH_Curve).Assembly)
                    result.Detail += " Cached surface output items: " + component.Params.Output[0].VolatileDataCount + ".";
                try { result.Detail += ReferenceEvidence(edge, doc, tolerance, clock); }
                catch (Exception) { result.Detail += " Rhino source comparison unavailable."; }
                return result;
            }
            catch (Exception)
            {
                unknown.Detail = "Curve inspection could not complete. No geometry was changed.";
                return unknown;
            }
        }

        private static string ReferenceEvidence(IGH_Param edge, RhinoDoc doc, double tolerance, Stopwatch clock)
        {
            // A joined curve can be new geometry. Compare each original source
            // with its own Rhino reference, never with the joined output by index.
            if (clock.ElapsedMilliseconds >= 40) return " Rhino reference check skipped at the inspection limit.";
            var input = edge;
            bool joined = false;
            if (edge.Sources.Count == 1 &&
                edge.Sources[0].Attributes?.GetTopLevel?.DocObject is IGH_Component join &&
                join.ComponentGuid == JoinId && join.GetType().Assembly.GetName().Name == "CurveComponents" &&
                join.Params.Output.Count > 0 && ReferenceEquals(edge.Sources[0], join.Params.Output[0]) &&
                join.Params.Input.Count > 0 && ReferenceEquals(join.OnPingDocument(), edge.OnPingDocument()))
            {
                input = join.Params.Input[0];
                joined = true;
            }
            string route = joined ? " Join Curves feeds Edges. Source checks refer to pre-join curves only." : "";
            int sampled = 0, resolved = 0, missing = 0, equal = 0, compared = 0, nonPlanar = 0;
            var data = input.VolatileData;
            for (int b = 0; b < Math.Min(8, data.PathCount) && sampled < 8 && clock.ElapsedMilliseconds < 40; b++)
            {
                var branch = data.get_Branch(b);
                for (int i = 0; i < branch.Count && sampled < 8 && clock.ElapsedMilliseconds < 40; i++)
                {
                    sampled++;
                    if (!(branch[i] is GH_Curve goo) || goo.GetType() != typeof(GH_Curve) ||
                        !goo.IsReferencedGeometry || goo.ReferenceID == Guid.Empty) continue;
                    var obj = doc.Objects.FindId(goo.ReferenceID);
                    if (obj == null) { missing++; continue; }
                    if (!(obj.Geometry is Curve original) || GrasshopperGeometry.Large(original) || !original.IsValid) continue;
                    resolved++;
                    if (!original.IsPlanar(tolerance)) nonPlanar++;
                    if (!goo.IsGeometryLoaded || goo.Value == null || GrasshopperGeometry.Large(goo.Value) || !goo.Value.IsValid) continue;
                    compared++;
                    if (GeometryBase.GeometryEquals(original, goo.Value)) equal++;
                }
            }
            if (resolved + missing == 0) return route + " No comparable Rhino curve ID in the sample. Source identity unverified.";
            return route + " Sampled references in the active Rhino file: " + resolved + " valid curves, " +
                nonPlanar + " non-planar, " + missing + " IDs not found. Exact geometry matches: " + equal +
                " of " + compared + " cached source curves compared. A difference can reflect processing.";
        }
    }
}
