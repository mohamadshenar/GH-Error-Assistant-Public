using System;
using GHErrorAssistant;
using GHErrorAssistant.Core;
using GHErrorAssistant.Diagnostics;
using Xunit;

public class GeometryInspectionTests
{
    [Theory]
    [InlineData(double.PositiveInfinity, "+Infinity")]
    [InlineData(double.NegativeInfinity, "-Infinity")]
    [InlineData(double.NaN, "NaN")]
    public void NonFiniteSamplesRetainItemIdentityWithoutInferringCause(double value, string expected)
    {
        var n = Item(1, "Number");
        n.NonFinite = GeometryInspection.NonFiniteLabel(value);
        n.Valid = null;
        n.Path = "{2;5}[4]";
        n.Single = false;
        var c = Input(null, n);
        c.ParameterId = c.Geometry.PortIds[1] = Guid.NewGuid();
        var a = GeometryInspection.Present(c,"Invalid number");
        Assert.Contains(expected + " at {2;5}[4]",a.Finding);
        Assert.Contains("does not establish",a.Why);
        Assert.Contains("non-finite " + expected,a.Detail);
        Assert.DoesNotContain("division",a.Action.ToLowerInvariant());
        Assert.Null(GeometryInspection.Present(c,"Object reference not set to an instance of an object."));
        c.ParameterId = Guid.NewGuid();
        Assert.Null(GeometryInspection.Present(c,"Invalid number"));
        c.ParameterId = c.Geometry.PortIds[1];
        n.Upstream = true;
        Assert.Null(GeometryInspection.Present(c,"Invalid number"));
        n.Upstream = false;
        c.Direction = "output";
        Assert.Null(GeometryInspection.Present(c,"Invalid number"));
    }

    [Fact] public void FiniteNumberDoesNotTriggerSpecialAdvice()
    {
        Assert.Null(GeometryInspection.NonFiniteLabel(0));
        Assert.Null(GeometryInspection.NonFiniteLabel(double.MaxValue));
        Assert.Null(GeometryInspection.NonFiniteLabel(double.MinValue));
    }

    [Fact] public void NumericFallbackDoesNotDisplaceSpecificGeometryAdvice()
    {
        var n = Item(2,"Number");
        n.NonFinite = "NaN";
        var c = Input("Line",Item(0,"Point"),Item(1,"Point"),n);
        Assert.Contains("same location", GeometryInspection.Present(c,"Line failed").Finding);
        Assert.Contains("NaN", GeometryInspection.Present(c,"Unexpected shape result").Finding);
    }

    [Fact] public void UnrecognizedOperationReportsFactsWithoutInventingAnAlternative()
    {
        var f=Item(0,"Curve"); f.Planar=false; f.Reference="Reference comparison unavailable.";
        var c=Input(null,f);
        c.Geometry.Partial=true;
        c.Geometry.Expected[0]="Curve";
        var r=new Report { OwnerId=c.OwnerId, Context=c, Name=c.Component, Severity="Warning", Message="Unexpected shape result" };
        Assert.Contains("non-planar",r.Tutor.WhatsWrong);
        Assert.Contains("Reference comparison unavailable.",r.Text());
        Assert.Contains("Incomplete sample",r.Text());
        Assert.DoesNotContain("Patch",r.Text());
        Assert.DoesNotContain("right-click Help",r.Text());
        Assert.Contains("saved",CompactEvidence.Create(r,true,false).Summary);
        Assert.Null(GeometryInspection.Present(c,"Object reference not set to an instance of an object."));
    }
    private static GeometryFact Item(int index, string kind, double x=0, double y=0) =>
        new() { Input=index, Kind=kind, Name="Port " + index, Single=true, Valid=true, X=x,Y=y,Z=0, Path="{0}[0]" };
    private static TutorContext Input(string operation, params GeometryFact[] facts)
    {
        var id = Guid.NewGuid();
        var snapshot = new GeometrySnapshot { Operation=operation, Tolerance=0.001, Units="mm" };
        snapshot.Facts.AddRange(facts);
        return new TutorContext { Component=operation ?? "Other", Geometry=snapshot, OwnerId=id, Graph=new GraphEvidence { RootId=id } };
    }

    [Theory]
    [InlineData("Plane 3Pt")]
    [InlineData("Circle 3Pt")]
    public void OnlyUnambiguousPointSetsAreCompared(string operation)
    {
        var c = Input(operation,Item(0,"Point"),Item(1,"Point",1),Item(2,"Point",2));
        Assert.Contains("one line",GeometryInspection.For(c,"Construction failed").Finding);
        var third = c.Geometry.Facts[2];
        third.Single=false;
        Assert.Null(GeometryInspection.For(c,"Construction failed"));
        third.Single=true;
        third.Upstream=true;
        Assert.Null(GeometryInspection.For(c,"Construction failed"));
        third.Upstream=false;
        third.Y=3;
        Assert.Null(GeometryInspection.For(c,"Construction failed"));
    }

    [Fact] public void VerifiedIdentityIsRequiredEvenWithIdenticalName()
    {
        var id = new Guid("4c4e56eb-2f04-43f9-95a3-cc46a14f495a");
        Assert.Null(GeometryInspection.Identify(id,"Other"));
        var c = Input(null,Item(0,"Point"),Item(1,"Point"));
        c.Component="Line";
        Assert.Null(GeometryInspection.For(c,"Line failed"));
        c.Geometry.Operation=GeometryInspection.Identify(id,"CurveComponents");
        Assert.Contains("same location",GeometryInspection.For(c,"Line failed").Finding);
        c.Geometry.Facts[1].Z=1;
        Assert.Null(GeometryInspection.For(c,"Line failed"));
    }

    [Fact] public void ReporterCardAndCopyUseTheReceivedDirection()
    {
        var c=Input("Extrude",Item(1,"Vector"));
        var r=new Report { OwnerId=c.OwnerId, Context=c, Name=c.Component, Severity="Warning",Message="Extrusion failed" };
        var check=Assert.Single(r.Tutor.Guidance.Checks);
        Assert.Contains("zero length",CompactDiagnosis.Create(check,r).Finding);
        Assert.Contains("received Vector",r.Text());
        Assert.Contains(r.Message,r.Text());
        r.Message="Data conversion failed from Text to Curve";
        Assert.DoesNotContain("zero length",r.Text());
        c.ParameterId=Guid.NewGuid();
        Assert.Null(GeometryInspection.For(c,"Extrusion failed"));
    }

    [Fact] public void SingleLoftSectionHasAnAlternativeOnlyForAnAppropriateGoal()
    {
        var c=Input("Loft",Item(0,"Curve"));
        Assert.Contains("Extrude",GeometryInspection.For(c,"Loft failed").Action);
        c.Geometry.Facts[0].Single=false;
        Assert.Null(GeometryInspection.For(c,"Loft failed"));
    }

    [Theory]
    [InlineData("Brep")]
    [InlineData("Mesh")]
    public void ShellsAreDifferentFromSolids(string kind)
    {
        var f=Item(0,kind);
        var c=Input("Volume",f);
        Assert.Null(GeometryInspection.For(c,"Volume failed"));
        if(kind=="Mesh") f.Closed=false; else f.Solid=false;
        Assert.Contains("naked edges",GeometryInspection.For(c,"Volume failed").Action);
        f.Upstream=true;
        Assert.Null(GeometryInspection.For(c,"Volume failed"));
    }

    [Fact] public void TheSameCurveIsEvaluatedAgainstTheOperation()
    {
        var f=Item(0,"Curve"); f.Planar=false; f.Closed=true;
        Assert.Contains("trimmed surface",GeometryInspection.For(Input("Area",f),"Area failed").Action);
        Assert.Null(GeometryInspection.For(Input("Extrude",f),"Extrusion failed"));
        var advice=BoundaryAdvice.For(false,true,true);
        Assert.Contains("Patch",advice.Action);
        Assert.Contains("approximate",advice.Action);
        Assert.True(advice.Action.IndexOf("Patch") < advice.Action.IndexOf("project"));
    }

    [Fact] public void UnknownComponentCanExplainSupportedEvidenceWithoutInventingAContract()
    {
        var source=Item(0,"Curve"); source.Upstream=true;
        var c=Input(null,source);
        c.Geometry.Expected[0]="Point";
        Assert.Null(GeometryInspection.For(c,"Operation failed"));
        Assert.Null(GeometryInspection.For(c,"Data conversion failed from Text to Point"));
        Assert.Contains("Evaluate Curve",GeometryInspection.For(c,"Data conversion failed from Curve to Point").Action);
        source.MissingId=true;
        Assert.Contains("active Rhino file",GeometryInspection.For(c,"Reference missing").Finding);
        source.Upstream=false;
        source.Valid=false;
        Assert.Contains("validity",GeometryInspection.For(c,"Invalid geometry").Finding);
        Assert.Null(GeometryInspection.For(c,"Index out of range"));
    }
}
