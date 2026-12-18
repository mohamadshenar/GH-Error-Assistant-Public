using System;
using Grasshopper2.Components;
using Grasshopper2.Parameters;
using Grasshopper2.UI;
using GrasshopperIO;
using GHErrorAssistant.Core;
using Rhino.Geometry;

namespace GHErrorAssistant.GH2;

[IoId("16ba130b-a645-4fae-98da-8448e3a5d67b")]
public sealed class InspectPlanePoints : Component
{
    public InspectPlanePoints() : base(new Nomen("Inspect Plane Points",
        "Check whether three points define a plane at the current tolerance.",
        "Error Assistant", "Geometry", 0, Rank.Normal, "Inspect Plane Points")) { }
    public InspectPlanePoints(IReader reader) : base(reader) { }

    protected override void AddInputs(InputAdder inputs)
    {
        inputs.AddPoint("First", "A", "First point of the plane.", Access.Item, Requirement.MustExist);
        inputs.AddPoint("Second", "B", "Second point of the plane.", Access.Item, Requirement.MustExist);
        inputs.AddPoint("Third", "C", "Third point of the plane.", Access.Item, Requirement.MustExist);
    }

    protected override void AddOutputs(OutputAdder outputs) =>
        outputs.AddText("Diagnosis", "D", "Geometry check for this set of points.", Access.Item);

    protected override void Process(IDataAccess data)
    {
        if (!data.GetItem(0, out Point3d a) || !data.GetItem(1, out Point3d b) ||
            !data.GetItem(2, out Point3d c) || !a.IsValid || !b.IsValid || !c.IsValid)
        {
            data.SetItem(0, "Check that A, B and C each supply a valid point.");
            return;
        }

        bool reliable = data.GetTolerance(out double tolerance);
        if (!double.IsFinite(tolerance) || tolerance <= 0)
        {
            data.SetItem(0, "The working tolerance could not be confirmed. Check it before comparing the three points.");
            return;
        }

        data.SetItem(0, ToleranceNote.Prefix(reliable, tolerance) + GeometryRules.ThreePoints(a.X, a.Y, a.Z, b.X, b.Y, b.Z, c.X, c.Y, c.Z, tolerance));
    }
}
