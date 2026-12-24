using GHErrorAssistant.Core;
using Xunit;

namespace GHErrorAssistant.Tests
{
    public sealed class TreeComparisonTests
    {
        private static TreeDiagnostics Port(string name, bool output, params (string path, int count)[] layout)
        {
            int slots = 0;
            foreach (var row in layout) slots += row.count;
            var scan = new TreeDiagnostics(name, output, layout.Length, slots);
            foreach (var row in layout)
            {
                Assert.True(scan.Branch(row.path, row.count));
                for (int i = 0; i < row.count; i++) Assert.True(scan.Item(i, TreeItemState.Valid));
            }
            return scan;
        }

        [Fact]
        public void RepeatedNamesRemainDistinctEvenWhenEarlierPortsAreMissing()
        {
            var trees = new TreeComparison();
            trees.Add(Port(TreeDiagnostics.PortName(0, "A"), false, ("{0}", 2)), true);
            trees.Add(Port(TreeDiagnostics.PortName(2, "A"), false, ("{0}", 3)), true);
            var text = trees.Describe();
            Assert.Contains("Input 1 · A vs Input 3 · A", text);
            Assert.Contains("2 vs 3 slots", text);
            Assert.Equal("4", TreeDiagnostics.PortName(3, "  "));
        }

        [Fact]
        public void ExactlyAtItemLimitStillAllowsACompleteComparison()
        {
            var trees = new TreeComparison();
            trees.Add(Port("A", false, ("{1}", 255), ("{5}", 1)), true);
            trees.Add(Port("B", false, ("{1}", 255), ("{5}", 0)), true);
            Assert.Contains("branch {5}: 1 vs 0 slots", trees.Describe());
        }

        [Fact]
        public void IncompleteOutputCannotImplyDroppedItems()
        {
            var trees = new TreeComparison();
            trees.Add(Port("A", false, ("{2}", 4)), true);
            var output = new TreeDiagnostics("Q", true, 2, 4);
            Assert.True(output.Branch("{2}", 1));
            Assert.True(output.Item(0, TreeItemState.Valid));
            output.Limit();
            trees.Add(output, true);
            Assert.Empty(trees.Describe());
        }

        [Fact]
        public void UnequalInputAndOutputBranchesRemainNeutral()
        {
            var trees = new TreeComparison();
            trees.Add(Port("A", false, ("{0}", 2), ("{7;1}", 3)), true);
            trees.Add(Port("Q", true, ("{0}", 2)), true);
            trees.Add(Port("B", false, ("{0}", 2), ("{7;1}", 2)), true);
            var text = trees.Describe();
            Assert.Contains("Input A vs Input B, branch {7;1}: 3 vs 2 slots", text);
            Assert.Contains("Input A vs Output Q have 2 vs 1 branches", text);
            Assert.Contains("pairing is unverified", text);
            Assert.DoesNotContain("error", text);
            Assert.DoesNotContain("Flatten", text);
        }

        [Fact]
        public void DifferentPathsWithEqualCountsAreNotJoinedByName()
        {
            var trees = new TreeComparison();
            trees.Add(Port("A", false, ("{0}", 1), ("{4}", 2)), true);
            trees.Add(Port("B", false, ("{0}", 1), ("{5}", 2)), true);
            Assert.Contains("branch index 1: paths {4} vs {5}", trees.Describe());
        }

        [Fact]
        public void SkipScalarBroadcastListAccessAndPartialOrUnknownInputs()
        {
            var trees = new TreeComparison();
            var partial = Port("Unfinished", false, ("{0}", 15));
            partial.Limit();
            var opaque = new TreeDiagnostics("Opaque", false, 1, 2);
            opaque.Branch("{0}", 2);
            opaque.Item(0, TreeItemState.Unknown);
            opaque.Item(1, TreeItemState.Valid);
            trees.Add(partial, true);
            trees.Add(opaque, true);
            trees.Add(Port("Scalar", false, ("{1}", 1)), true);
            trees.Add(Port("List", false, ("{1}", 5)), false);
            trees.Add(Port("Optional", false), true);
            trees.Add(Port("B", false, ("{0}", 3)), true);
            trees.Add(Port("Result", true, ("{0}", 3)), true);
            Assert.Empty(trees.Describe());
        }

        [Fact]
        public void PreserveNullSlotsAndEmptyBranches()
        {
            var trees = new TreeComparison();
            var scan = new TreeDiagnostics("A", false, 2, 2);
            scan.Branch("{0}", 0);
            scan.Branch("{1}", 2);
            scan.Item(0, TreeItemState.Null);
            scan.Item(1, TreeItemState.Valid);
            trees.Add(scan, true);
            trees.Add(Port("B", false, ("{0}", 0), ("{1}", 2)), true);
            Assert.Empty(trees.Describe());
            trees.Add(Port("R", true, ("{0}", 1), ("{1}", 1)), true);
            Assert.Contains("branch {0}: 0 vs 1 slots", trees.Describe());
        }

        [Fact]
        public void LongPathsDoNotCreateMisleadingLabelsOrUnboundedText()
        {
            var trees = new TreeComparison();
            string longPath = new string('9', 200);
            for (int i = 0; i < 12; i++)
            {
                trees.Add(Port(i + new string('a', 60), false, (longPath + i, 2)), true);
                trees.Add(Port(i + new string('b', 60), true, (longPath + (i+1), 2)), true);
            }
            var text = trees.Describe();
            Assert.Contains("branch index 0: different paths", text);
            Assert.DoesNotContain("99999", text);
            Assert.True(text.Length < 420);
        }
    }
}
