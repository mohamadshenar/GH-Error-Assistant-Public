using System;
using System.Runtime.InteropServices;
using Grasshopper2.Components;
using Grasshopper2.Parameters;
using Grasshopper2.UI;
using GrasshopperIO;
using GHErrorAssistant.Core;

[assembly: Guid("8734a3de-91cf-4821-91e8-e3431890acb2")]

namespace GHErrorAssistant.GH2;

public sealed class AssistantPlugin : Grasshopper2.Framework.Plugin
{
    public override void OnLoaded()
    {
        base.OnLoaded();
        AssistantLauncher.Register();
    }
}

[IoId("189679a1-1a02-4292-b423-83ed8a827582")]
public sealed class InspectBoundary : Component
{
    public InspectBoundary() : base(new Nomen("Inspect Boundary", "Check one loop for a planar surface.", "Error Assistant", "Geometry", 0, Rank.Hidden, "Inspect Boundary")) { }
    public InspectBoundary(IReader reader) : base(reader) { }

    protected override void AddInputs(InputAdder inputs) =>
        inputs.AddCurve("Boundary", "B", "The curve sent to the planar surface operation.", Access.Item, Requirement.MustExist);

    protected override void AddOutputs(OutputAdder outputs) =>
        outputs.AddText("Diagnosis", "D", "Evidence and a suggested manual check.", Access.Item);

    protected override void Process(IDataAccess data)
    {
        data.GetCurve(0, out var pair);
        bool reliableTolerance = data.GetTolerance(out double tolerance);
        string report;
        try
        {
            var curve = pair.ToRhinoCurve();
            bool? valid = curve?.IsValid;
            bool? closed = valid == true ? curve.IsClosed : null;
            bool? planar = valid == true && double.IsFinite(tolerance) && tolerance > 0
                ? curve.IsPlanar(tolerance) : null;
            var advice = BoundaryAdvice.For(planar, closed, valid);
            if (planar.HasValue) advice.Finding = ToleranceNote.Prefix(reliableTolerance, tolerance) + advice.Finding;
            // GH2 has no GH1 assistant session or Check Again button on this component.
            report = string.Join(Environment.NewLine, advice.Finding, advice.Why, advice.Action,
                "Check the surface result separately. This inspection covers one curve at a time.");
        }
        catch (Exception)
        {
            report = "The curve could not be inspected. Check the connected geometry before drawing conclusions.";
        }
        data.SetItem(0, report);
    }
}
