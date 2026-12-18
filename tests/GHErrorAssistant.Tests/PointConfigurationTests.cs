using GHErrorAssistant.Core;
using Xunit;
using Configuration = GHErrorAssistant.Core.GeometryRules.Configuration;

namespace GHErrorAssistant.Tests
{
    public class PointConfigurationTests
    {
        [Theory]
        [InlineData(0, 1, 2)]
        [InlineData(0, 2, 1)]
        [InlineData(1, 0, 2)]
        [InlineData(1, 2, 0)]
        [InlineData(2, 0, 1)]
        [InlineData(2, 1, 0)]
        public void LongestSideAltitudeIsIndependentOfOrderAndTranslation(int a, int b, int c)
        {
            // A 3-4-5 triangle in the YZ plane has minimum altitude 2.4.
            foreach (double offset in new[] { 0d, 1_000_000d })
            {
                var points = new[] {
                    (Y: -offset, Z: offset),
                    (Y: 3-offset, Z: offset),
                    (Y: -offset, Z: 4+offset)
                };
                Configuration At(double tolerance) => GeometryRules.Classify(
                    offset, points[a].Y, points[a].Z,
                    offset, points[b].Y, points[b].Z,
                    offset, points[c].Y, points[c].Z, tolerance);
                Assert.Equal(Configuration.Distinct, At(2.399));
                Assert.Equal(Configuration.NearLimit, At(2.4));
                Assert.Equal(Configuration.NearLimit, At(2.401));
            }
        }

        [Fact]
        public void RepeatedPointTakesPriorityOverAlignment()
        {
            Assert.Equal(Configuration.Coincident, GeometryRules.Classify(1,2,3, 4,5,6, 1,2,3, 0.01));
            Assert.Equal(Configuration.Coincident, GeometryRules.Classify(1,2,3, 1,2,3, 1,2,3, 0.01));
            Assert.Contains("distinct points", GeometryRules.ThreePoints(1,2,3, 4,5,6, 1,2,3, 0.01));
        }

        [Fact]
        public void ExactAndNearAlignmentGiveDifferentAdvice()
        {
            Assert.Equal(Configuration.Collinear, GeometryRules.Classify(1,2,3, 2,4,6, 3,6,9, 0.01));
            Assert.Contains("off that line", GeometryRules.ThreePoints(1,2,3, 2,4,6, 3,6,9, 0.01));
            Assert.Contains("nearly aligned", GeometryRules.ThreePoints(0,0,0, 2,0,0, 1,0,0.001, 0.01));
            Assert.Contains("orientation", GeometryRules.ThreePoints(0,0,0, 2,0,0, 1,0,0.001, 0.0001));
        }

        [Theory]
        [InlineData(0)]
        [InlineData(-0.1)]
        [InlineData(double.NaN)]
        [InlineData(double.PositiveInfinity)]
        public void InvalidToleranceCannotConfirmEvenCoincidence(double tolerance)
        {
            Assert.Equal(Configuration.Unknown, GeometryRules.Classify(0,0,0, 0,0,0, 0,1,0, tolerance));
            Assert.Contains("could not be checked", GeometryRules.ThreePoints(0,0,0, 0,0,0, 0,1,0, tolerance));
        }

        [Theory]
        [InlineData(double.NaN)]
        [InlineData(double.NegativeInfinity)]
        public void NonfiniteCoordinatesAreUnknown(double y)
        {
            Assert.Equal(Configuration.Unknown, GeometryRules.Classify(0,0,0, 1,0,0, 0,y,1, 0.01));
            Assert.Contains("could not be checked", GeometryRules.ThreePoints(0,0,0, 1,0,0, 0,y,1, 0.01));
        }
    }
}
