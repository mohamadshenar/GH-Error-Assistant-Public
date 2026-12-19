using GHErrorAssistant.Core;
using Xunit;

namespace GHErrorAssistant.Tests
{
    public sealed class TreeDiagnosticsTests
    {
        [Theory]
        [InlineData(false, 1, "is null")]
        [InlineData(true, 2, "non-finite")]
        [InlineData(true, 3, "invalid")]
        public void FindsExactLocalIndexAfterEmptyBranch(bool output, int state, string description)
        {
            var d = new TreeDiagnostics("X", output, 3, 3);
            Assert.True(d.Branch("{2}", 1));
            Assert.True(d.Item(0, TreeItemState.Valid));
            Assert.True(d.Branch("{5}", 0));
            Assert.True(d.Branch("{8;4}", 2));
            Assert.True(d.Item(0, TreeItemState.Valid));
            Assert.True(d.Item(1, (TreeItemState)state));
            Assert.False(d.Partial);
            Assert.True(d.HasIssue);
            Assert.StartsWith((output ? "Output" : "Input") + " X branch {8;4}, item [1]", d.Finding);
            Assert.Contains(description, d.Finding);
            Assert.Contains("{5}", d.Details);
        }

        [Fact]
        public void EmptyIsAnObservationNotAProvenError()
        {
            var d = new TreeDiagnostics("Optional", false, 1, 0);
            Assert.True(d.Branch("{0}", 0));
            Assert.False(d.Partial);
            Assert.False(d.HasIssue);
            Assert.Empty(d.Finding);
            Assert.Contains("Empty branches", d.Details);
        }

        [Fact]
        public void UnknownDoesNotInventInvalidityOrHideLaterIssue()
        {
            var d = new TreeDiagnostics("A", true, 1, 2);
            d.Branch("{1}", 2);
            d.Item(0, TreeItemState.Unknown);
            Assert.False(d.HasIssue);
            d.Item(1, TreeItemState.Invalid);
            Assert.Contains("[1]", d.Finding);
            Assert.True(d.Partial);
            Assert.Contains("Unverified items: 1", d.Details);
        }

        [Fact]
        public void LimitsAndBoundsExamplesWithoutClaimingFullCoverage()
        {
            int n = TreeDiagnostics.MaxItems;
            var d = new TreeDiagnostics("A", false, 1, n + 1);
            d.Branch("{0}", n + 1);
            for (int i = 0; i < n; i++) Assert.True(d.Item(i, TreeItemState.Null));
            Assert.False(d.Item(n, TreeItemState.Null));
            Assert.True(d.Partial);
            Assert.Contains($"Flagged {n} sampled", d.Details);
            Assert.DoesNotContain("[4]", d.Details);
        }

        [Fact]
        public void BranchCapAppliesEvenWhenEmpty()
        {
            int n = TreeDiagnostics.MaxBranches;
            var d = new TreeDiagnostics("A", false, n + 1, 0);
            for (int i = 0; i < n; i++) Assert.True(d.Branch(i.ToString(), 0));
            Assert.False(d.Branch(n.ToString(), 0));
            Assert.True(d.Partial);
            Assert.False(d.HasIssue);
        }

        [Fact]
        public void RejectSkippedIndexesAndStaleCounts()
        {
            var d = new TreeDiagnostics("A", false, 1, 2);
            d.Branch("{2}", 2);
            Assert.False(d.Item(1, TreeItemState.Invalid));
            Assert.True(d.Partial);
            Assert.False(d.HasIssue);
            Assert.False(new TreeDiagnostics("X", true, 1, 0).Branch("{0}", 1));
        }

        [Fact]
        public void LimitStopsWithoutInventingMissingData()
        {
            var d = new TreeDiagnostics("A", true, 1, 1);
            d.Limit();
            Assert.False(d.Branch("{1}", 1));
            Assert.True(d.Partial);
            Assert.Empty(d.Finding);
        }
    }
}
