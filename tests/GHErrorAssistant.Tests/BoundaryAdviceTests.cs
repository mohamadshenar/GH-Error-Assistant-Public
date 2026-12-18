using System;
using GHErrorAssistant;
using GHErrorAssistant.Core;
using GHErrorAssistant.Diagnostics;
using Xunit;

public class BoundaryAdviceTests
{
    private static Report Example()
    {
        var id = Guid.NewGuid();
        return new Report { OwnerId = id, Name = "Boundary Surfaces", Severity = "Warning",
            Message = "Planar surface routine returned no results.",
            Context = new TutorContext { OwnerId = id, Component = "Boundary Surfaces",
                Graph = new GraphEvidence { RootId = id }, Boundary = BoundaryAdvice.For(false,true,true) } };
    }
    [Fact] public void TerrainExplainsBothDesignChoicesAndKeepsOriginal()
    {
        var report = Example();
        var check = Assert.Single(report.Tutor.Guidance.Checks);
        var card = CompactDiagnosis.Create(check, report);
        Assert.Contains("one plane", card.Finding);
        Assert.Contains("project a copy", card.Action);
        Assert.Contains("split", card.Action);
        Assert.Contains(report.Message, report.Text());
        Assert.DoesNotContain("right-click Help", report.Text());
    }
    [Fact] public void TiltDoesNotImplyWarp()
    {
        var a = BoundaryAdvice.For(true,true,true);
        Assert.Contains("tilted plane is valid", a.Why);
        Assert.DoesNotContain("project", a.Action);
    }
    [Fact] public void OpenSegmentsMayFormLoopTogether() =>
        Assert.Contains("work together", BoundaryAdvice.For(true,false,true).Why);
    [Fact] public void InvalidGeometryTakesPriority() =>
        Assert.Contains("validity", BoundaryAdvice.For(false,false,false).Finding);
    [Fact] public void UnknownNeverAssertsWarp() =>
        Assert.StartsWith("Check whether", BoundaryAdvice.For(null,null,null).Finding);
    [Fact] public void ReplacementWarningDoesNotReuseGeometryAdvice()
    {
        var report = Example();
        report.Message = "Data conversion failed from Text to Curve";
        Assert.DoesNotContain("terrain", report.Text());
    }
    [Fact] public void SameMessageWithoutVerifiedComponentDoesNotInventGeometry()
    {
        var report = Example();
        report.Context.Boundary = null;
        Assert.NotEqual("planar-boundary", report.Tutor.Kind);
    }
    [Fact] public void HistoryKeepsEvidenceLabel()
    {
        var report = Example();
        report.Context.Boundary.Detail = "Curve 2";
        var evidence = CompactEvidence.Create(report, true, false);
        Assert.Contains("saved", evidence.Summary);
        Assert.Contains("Curve 2", evidence.Main);
    }
}
