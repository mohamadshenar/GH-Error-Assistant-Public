using System.Linq;
using GHErrorAssistant.Core;
using Xunit;

namespace GHErrorAssistant.Tests
{
    public sealed class OperationChecksTests
    {
        private static PortFact Port(int index = 0, int count = 1) => new PortFact { Index = index, Count = count };

        [Theory]
        [InlineData("Boundary Surfaces", "plane")]
        [InlineData("Loft", "section")]
        [InlineData("Sweep 1", "rail")]
        [InlineData("Sweep 2", "rail")]
        [InlineData("Patch", "constraint")]
        [InlineData("Boolean Difference", "intersection")]
        [InlineData("Fillet", "radius")]
        [InlineData("Offset", "distance")]
        [InlineData("Extrude", "vector")]
        [InlineData("Extrusion", "vector")]
        [InlineData("Surface Split", "cut")]
        [InlineData("Mesh Boolean", "mesh")]
        [InlineData("Pipe", "radius")]
        [InlineData("Divide Curve", "segment")]
        [InlineData("Evaluate Surface", "domain")]
        [InlineData("Evaluate Curve", "domain")]
        [InlineData("Delaunay 3D", "tetrahedron")]
        [InlineData("Delaunay Mesh", "point")]
        [InlineData("Area", "area")]
        [InlineData("Volume", "volume")]
        public void EmptyResultNeedsBothWarningAndMeasuredPrimaryPort(string operation, string hint)
        {
            var empty = new[] { Port(1, 0), Port(0, 0) };
            var finding = OperationChecks.Evaluate(operation, null, empty, true);
            Assert.Equal(0, finding.Output);
            Assert.Equal(-1, finding.Input);
            Assert.Contains("no output items", finding.Finding);
            Assert.Contains(hint, finding.Text.ToLowerInvariant());
            Assert.Null(OperationChecks.Evaluate(operation, null, empty, false));
            Assert.Null(OperationChecks.Evaluate(operation, null, new[] { Port(1, 0), Port() }, true));
            Assert.Null(OperationChecks.Evaluate(operation, null, new[] { Port(0, -1) }, true));
            Assert.Null(OperationChecks.Evaluate(operation, null, empty, true, 1));
        }

        [Fact]
        public void UnrecognizedNamesAndOptionalPortsDoNotCreateDiagnosis()
        {
            Assert.Null(OperationChecks.Evaluate("My Custom Loft", new[] { Port(0, 0) }, new[] { Port(0, 0) }, true));
            var required = Port(2, 0);
            required.Required = true;
            Assert.Equal(2, OperationChecks.Evaluate("", new[] { required }, null, false).Input);
            Assert.Null(OperationChecks.Evaluate("", new[] { required }, null, true, 0));
        }

        [Fact]
        public void PartialSamplesCannotStandForEntireTree()
        {
            var data = Port(0, 3);
            data.Valid = false;
            data.Kind = "Curve";
            data.Planar = false;
            data.Number = double.PositiveInfinity;
            Assert.Null(OperationChecks.Evaluate("Boundary Surfaces", new[] { data }, new[] { data }, true));
            data.Count = 1;
            Assert.Contains("non-finite", OperationChecks.Evaluate("", null, new[] { data }, false).Text);
            data.Number = null;
            Assert.Contains("invalid Curve", OperationChecks.Evaluate("", null, new[] { data }, false).Finding);
            data.Valid = true;
            Assert.Contains("terrain", OperationChecks.Evaluate("Boundary Surfaces", new[] { data }, null, false).Action);
            data.Planar = true;
            Assert.Null(OperationChecks.Evaluate("Boundary Surfaces", new[] { data }, null, true));
        }

        [Fact]
        public void CapAppliesIndependentlyToEachSideAndToEmptyOutputFallback()
        {
            var ports = Enumerable.Range(1, 12).Select(i => Port(i)).Append(Port(0, 0)).ToArray();
            ports[12].Required = true;
            Assert.Null(OperationChecks.Evaluate("Patch", ports, ports, true));
            Assert.Equal(0, OperationChecks.Evaluate("Patch", ports, new[] { Port(0, 0) }, true).Output);
        }

        [Theory]
        [InlineData("Delaunay Mesh", "Point", 2)]
        [InlineData("Loft", "Curve", 1)]
        [InlineData("Delaunay 3D", "Point", 3)]
        public void MinimumCountsRequireKnownBranchAndKind(string op, string kind, int count)
        {
            var p = Port(0, count);
            p.Kind = kind;
            Assert.Null(OperationChecks.Evaluate(op, new[] { p }, null, true));
            p.SingleBranch = true;
            Assert.Equal(0, OperationChecks.Evaluate(op, new[] { p }, null, true).Input);
            p.Kind = "Unknown";
            Assert.Null(OperationChecks.Evaluate(op, new[] { p }, null, true));
        }

        [Theory]
        [InlineData("Divide Curve", "Count", 0)]
        [InlineData("Pipe", "Radius", -1)]
        [InlineData("Fillet", "Radius", -1)]
        [InlineData("Offset", "Distance", 0)]
        public void NumericHintsDoNotApplyToUnrelatedPorts(string operation, string name, int value)
        {
            var p = Port(1);
            p.Number = value;
            Assert.Null(OperationChecks.Evaluate(operation, new[] { p }, null, true));
            p.Name = name;
            Assert.Equal(1, OperationChecks.Evaluate(operation, new[] { p }, null, true, 1).Input);
            p.Number = 2;
            Assert.Null(OperationChecks.Evaluate(operation, new[] { p }, null, true));
        }

        [Fact]
        public void OutputFocusNeverFallsBackToOtherPorts()
        {
            var inputs = new[] { new PortFact { Index=0, Count=0, Required=true } };
            var outputs = new[] { Port(0, 0), Port(1) };
            Assert.Null(OperationChecks.Evaluate("Pipe", inputs, outputs, true, -3));
            Assert.Equal(0, OperationChecks.Evaluate("Pipe", inputs, outputs, true, -2).Output);
            outputs[1].Valid = false;
            Assert.Equal(1, OperationChecks.Evaluate("Pipe", inputs, outputs, true, -3).Output);
        }

        [Fact]
        public void OptionalLoftPointAndZeroRadiusTipAreNotErrorsByThemselves()
        {
            var curve = new PortFact { Index=0, Count=1, Kind="Curve", SingleBranch=true };
            var tip = new PortFact { Index=1, Count=1, Name="Radius", Number=0 };
            Assert.Null(OperationChecks.Evaluate("Loft", new[] { curve }, null, false));
            Assert.Null(OperationChecks.Evaluate("Pipe", new[] { tip }, null, false));
        }

        [Fact]
        public void GeometryChecksDistinguishLengthFromClosureAndTopology()
        {
            var p = Port();
            p.Kind = "Vector";
            p.Length = 0;
            Assert.Contains("zero vector", OperationChecks.Evaluate("Extrude", new[] { p }, null, false).Finding);
            p.Kind = "Curve";
            Assert.Null(OperationChecks.Evaluate("Extrude", new[] { p }, null, true));
            Assert.Contains("zero-length", OperationChecks.Evaluate("Sweep 1", new[] { p }, null, true).Finding);
            p.Kind = "Mesh";
            p.Solid = false;
            Assert.Null(OperationChecks.Evaluate("Volume", new[] { p }, null, false));
            Assert.Contains("solid", OperationChecks.Evaluate("Volume", new[] { p }, null, true).Finding);
            p.Manifold = false;
            Assert.Contains("non-manifold", OperationChecks.Evaluate("Mesh Boolean", new[] { p }, null, true).Finding);
        }
    }
}
