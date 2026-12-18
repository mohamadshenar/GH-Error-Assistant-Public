using System;
using GHErrorAssistant.Core;
using Xunit;

// Strings and IDs from the Rhino 9 GH1 built-in assemblies.
public class HostWarningCompatibilityTests
{
    private static TutorContext Context(string operation, params GeometryFact[] facts)
    {
        var data = new GeometrySnapshot { Operation = operation, Tolerance = 0.001 };
        data.Facts.AddRange(facts);
        return new TutorContext { Geometry = data, Component = operation };
    }

    [Theory]
    [InlineData("86b28a7e-94d9-4791-8306-e13e10d5f8d5", "Area")]
    [InlineData("7c0523e8-79c9-45a2-8777-cf0d46bc5432", "Volume")]
    [InlineData("a7a41d0a-2188-4f7a-82cc-1a2c4e4ec850", "Loft")]
    public void UsesSurfaceAssembly(string id, string name)
    {
        Assert.Equal(name, GeometryInspection.Identify(new Guid(id), "SurfaceComponents"));
        Assert.Null(GeometryInspection.Identify(new Guid(id), "CurveComponents"));
    }

    [Fact] public void CircleUsesHyphenatedSpelling()
    {
        GeometryFact Point(int i) => new() { Input=i, Kind="Point", Single=true, Valid=true, X=i, Y=0, Z=0 };
        var c = Context("Circle 3Pt", Point(0), Point(1), Point(2));
        Assert.Contains("one line", GeometryInspection.Present(c, "Points should not be co-linear").Finding);
    }

    private static GeometryFact Curve(string path, bool closed, bool planar) =>
        new() { Input=0, Kind="Curve", Name="Geometry", Valid=true, Path=path, Closed=closed, Planar=planar };

    [Fact] public void LoftNeverPairsProfilesAcrossBranches()
    {
        const string message = "Loft only works if all curves are open, or all curves are closed.";
        var a = Curve("{0}[0]",true,true);
        var b = Curve("{1}[0]",false,true);
        var c = Context("Loft",a,b);
        Assert.Null(GeometryInspection.For(c,message));
        b.Path = "{0}[1]";
        Assert.Contains("{0}", GeometryInspection.For(c,message).Location);
    }

    [Fact] public void AreaReportsTheSelectedViolation()
    {
        var c = Context("Area",Curve("{0}[0]",true,false),Curve("{1}[0]",false,true));
        var open = GeometryInspection.For(c,"Curve must be closed for Area calculation");
        Assert.Contains("open",open.Finding);
        Assert.Contains("{1}[0]",open.Location);
        Assert.Contains("{0}[0]",GeometryInspection.For(c,"Curve must be planar for Area calculation").Location);
        c.Geometry.Facts.RemoveAt(1);
        Assert.Null(GeometryInspection.For(c,"Curve must be closed for Area calculation"));
    }
}
