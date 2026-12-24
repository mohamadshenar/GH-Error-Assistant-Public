using System;
using System.Collections.Generic;

namespace GHErrorAssistant.Core
{
    // Port snapshots from one component, one completed solution only. A path
    // is a label, not a join key. Never infer the host's item matching mode.
    internal sealed class TreeComparison
    {
        private const int MaxPortsPerSide = 12;
        private readonly List<TreeDiagnostics> inputs = new(), outputs = new();

        internal void Add(TreeDiagnostics scan, bool itemAccess)
        {
            if (!itemAccess || scan == null || scan.Partial) return;
            // A lone value can be broadcast. A completely absent input can be optional.
            if (!scan.Output && (scan.Layout.Count == 0 ||
                scan.Layout.Count == 1 && scan.Layout[0].Count == 1)) return;
            var side = scan.Output ? outputs : inputs;
            if (side.Count < MaxPortsPerSide) side.Add(scan);
        }

        internal string Describe()
        {
            if (inputs.Count == 0) return "";
            var first = inputs[0];
            string across = "", result = "";
            foreach (var other in inputs)
            {
                if (other == first || first.Label == other.Label) continue;
                across = Difference(first, other);
                if (across.Length > 0) break;
            }
            foreach (var output in outputs)
            {
                result = Difference(first, output);
                if (result.Length > 0) break;
            }
            if (across.Length == 0 && result.Length == 0) return "";
            return "Tree comparison (complete samples only). " + across + result +
                "Different layouts can be intentional. Actual item pairing is unverified.";
        }

        private static string Difference(TreeDiagnostics a, TreeDiagnostics b)
        {
            static string Short(string label) => label.Length <= 36 ? label : label.Substring(0, 35) + "…";
            string Ports() => Short(a.Label) + " vs " + Short(b.Label);
            var left = a.Layout;
            var right = b.Layout;
            if (left.Count != right.Count)
                return $"{Ports()} have {left.Count} vs {right.Count} branches. ";
            for (int i = 0; i < left.Count; i++)
            {
                var x = left[i];
                var y = right[i];
                if (x == y) continue;
                // Avoid printing truncated paths that could resemble other real paths.
                if (x.Path != y.Path)
                {
                    var paths = x.Path.Length <= 32 && y.Path.Length <= 32
                        ? $"paths {x.Path} vs {y.Path}" : "different paths";
                    return $"{Ports()}, branch index {i}: {paths} ({x.Count} vs {y.Count} slots). ";
                }
                var branch = x.Path.Length <= 32 ? x.Path : $"index {i}";
                return $"{Ports()}, branch {branch}: {x.Count} vs {y.Count} slots. ";
            }
            return "";
        }
    }
}
