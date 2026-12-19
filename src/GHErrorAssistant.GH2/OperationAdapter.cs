using System;
using System.Collections.Generic;
using System.Diagnostics;
using GHErrorAssistant.Core;
using Grasshopper2.Components;
using Grasshopper2.Doc;
using Grasshopper2.Parameters;
using Rhino.Geometry;

namespace GHErrorAssistant.GH2;

// Match the installed built-in node types. Names displayed on the canvas are editable.
internal static class OperationAdapter
{
    internal static string Identify(Component node) =>
        (node.GetType().Assembly.GetName().Name, node.GetType().Name) switch
        {
            ("G2SurfaceComponents", "SurfaceFromBoundaries") => "Boundary Surfaces",
            ("G2SurfaceComponents", "LoftFromCurves") => "Loft",
            ("G2SurfaceComponents", "SweepFromRail") => "Sweep 1",
            ("G2SurfaceComponents", "SweepFromRails") => "Sweep 2",
            ("G2SurfaceComponents", "Patch") => "Patch",
            ("G2SurfaceComponents", "ExtrudeLinear") => "Extrusion",
            ("G2CurveComponents", "EvaluateCurve") => "Evaluate Curve",
            ("G2MeshComponents", "Delaunay3d") => "Delaunay 3D",
            ("G2SurfaceComponents", "OffsetSurface") => "Offset",
            ("G2SurfaceComponents", "EvaluateSurface") => "Evaluate Surface",
            ("G2SurfaceComponents", "PipeSurface" or "PipeSurfaceVariable") => "Pipe",
            ("G2SurfaceComponents", "FilletEdges") => "Fillet",
            ("G2CurveComponents", "FilletCurve" or "FilletCurves" or "FilletEntireCurve") => "Fillet",
            ("G2CurveComponents", "OffsetCurve" or "OffsetCurve_WithoutLoose" or "OffsetOnSurface") => "Offset",
            ("G2CurveComponents", "DivideByCount") => "Divide Curve",
            ("G2IntersectComponents", "SurfaceSplit") => "Surface Split",
            ("G2IntersectComponents", "SolidDifference") => "Boolean Difference",
            ("G2IntersectComponents", "MeshSolidDifference" or "MeshSolidIntersection" or
                "MeshSolidIntersectionList" or "MeshSolidUnion" or "MeshSolidUnionList") => "Mesh Boolean",
            ("G2AnnotationComponents", "MeasureArea" or "AreaCentroid") => "Area",
            ("G2AnnotationComponents", "MeasureVolume" or "VolumeCentroid") => "Volume",
            _ => ""
        };

    internal static bool Oversize(GeometryBase geometry) => geometry switch
    {
        Mesh mesh => mesh.Vertices.Count > 20000 || mesh.Faces.Count > 20000,
        Brep brep => brep.Faces.Count > 128 || brep.Edges.Count > 512 || brep.Trims.Count > 1024,
        PolyCurve poly => poly.SegmentCount > 512,
        PolylineCurve line => line.PointCount > 4096,
        NurbsCurve spline => spline.Points.Count > 4096,
        NurbsSurface surface => (long)surface.Points.CountU * surface.Points.CountV > 4096,
        _ => false
    };

    // Read completed caches only. Never pair inputs across branches or evaluate the node.
    internal static OperationFinding Evaluate(Component node, double tolerance, bool warning, int focus, ref bool partial, IParameter via = null)
    {
        if (node.State.Phase != Phase.Completed) return null;
        var clock = Stopwatch.StartNew();
        var operation = Identify(node);
        var ports = node.Parameters;
        var inputs = new List<PortFact>();
        var outputs = new List<PortFact>();
        for (int side=0; side<2; side++)
        {
            bool output = side == 1;
            int count = output ? ports.OutputCount : ports.InputCount;
            if (count > 12) partial = true;
            for (int i=0; i<Math.Min(12,count); i++)
            {
                if (focus != -1 && focus != (output ? -2-i : i)) continue;
                if (clock.ElapsedMilliseconds >= 15) { partial=true; break; }
                try
                {
                    var port = output ? ports.Output(i) : ports.Input(i);
                    if (output && via != null && !ReferenceEquals(port,via)) continue;
                    if (port.State.Phase != Phase.Completed || port.State.FaultException != null)
                    { partial=true; continue; }
                    var tree = port.State.Data?.Tree();
                    if (tree == null) { partial=true; continue; }
                    var fact = new PortFact
                    {
                        Index = i, Name = port.Nomen.Name, // Null slots preserve addresses but are not usable operation results.
                        Count = tree.ItemCount,
                        SingleBranch = tree.PathCount == 1,
                        Required = !output && port.Access == Access.Item && port.Requirement == Requirement.MustExist
                    };
                    if (!output && i==0 && operation=="Delaunay 3D") fact.Kind="Point";
                    if (fact.Count == 1 && tree.LeafCount == 1)
                        ReadValue(fact, InspectNode.Singleton(port), output ? "" : operation, tolerance, ref partial);
                    (output ? outputs : inputs).Add(fact);
                }
                catch (Exception) { partial=true; }
            }
        }
        return OperationChecks.Evaluate(operation, inputs, outputs, warning, focus);
    }

    static void ReadValue(PortFact fact, object value, string op, double tolerance, ref bool partial)
    {
        switch (value)
        {
            case double d: fact.Number=d; return;
            case float f: fact.Number=f; return;
            case int i: fact.Number=i; return;
            case long l: fact.Number=l; return;
            case Point3d point: fact.Kind="Point"; fact.Valid=point.IsValid; return;
            case Vector3d vector:
                fact.Kind="Vector"; fact.Valid=vector.IsValid;
                if (vector.IsValid) fact.Length=vector.Length;
                return;
            case Plane plane: fact.Kind="Plane"; fact.Valid=plane.IsValid; return;
            case Line line: fact.Kind="Line"; fact.Valid=line.IsValid; return;
        }
        if (value is not GeometryBase geometry) return;
        if (geometry.GetType().Assembly != typeof(Curve).Assembly || Oversize(geometry))
        { partial=true; return; }
        fact.Kind = geometry switch { Curve => "Curve", Brep => "Brep", Surface => "Surface", Mesh => "Mesh", _ => "geometry" };
        fact.Valid = geometry.IsValid;
        if (fact.Valid != true) return;
        if (geometry is Curve curve)
        {
            if (op is "Area" or "Boundary Surfaces")
            {
                fact.Closed=curve.IsClosed;
                if (double.IsFinite(tolerance) && tolerance>0) fact.Planar=curve.IsPlanar(tolerance);
            }
            if (op is "Sweep 1" or "Sweep 2" or "Pipe" or "Divide Curve" or "Offset")
                fact.Length=curve.GetLength();
        }
        if (geometry is Brep brep && op is "Boolean Difference" or "Volume") fact.Solid=brep.IsSolid;
        if (geometry is Mesh mesh && op is "Mesh Boolean" or "Volume")
        {
            fact.Closed=mesh.IsClosed;
            if (op=="Mesh Boolean") fact.Manifold=mesh.IsManifold(true,out _,out _);
        }
    }
}
