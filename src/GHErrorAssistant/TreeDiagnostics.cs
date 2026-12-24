using System;
using System.Collections.Generic;

namespace GHErrorAssistant.Core
{
    internal enum TreeItemState { Valid, Null, NonFinite, Invalid, Unknown }

    // One fresh instance per port. Only scalar observations cross the SDK boundary.
    internal sealed class TreeDiagnostics
    {
        internal const int MaxBranches = 32, MaxItems = 256;
        private const int MaxExamples = 4;
        private readonly string label;
        private readonly List<(string Path, int Count)> layout = new();
        internal IReadOnlyList<(string Path, int Count)> Layout => layout;
        internal string Label => label;
        internal bool Output { get; }
        private readonly int branches, items;
        private readonly HashSet<string> paths = new(StringComparer.Ordinal);
        private readonly List<string> examples = new();
        private readonly List<string> empty = new();
        private string path;
        private int remaining, next, inspected, unknown, issues, emptyCount;
        private bool limited;

        // Port names are not unique. Use the actual one-based socket number,
        // including when a preceding socket was skipped or excluded.
        internal static string PortName(int index, string name) =>
            string.IsNullOrWhiteSpace(name) ? (index + 1).ToString() : $"{index + 1} · {name}";

        internal TreeDiagnostics(string port, bool output, int branchCount, int itemCount)
        {
            Output = output;
            label = (output ? "Output " : "Input ") + port;
            branches = branchCount;
            items = itemCount;
            limited = branches < 0 || items < 0;
        }

        internal bool Partial => limited || unknown != 0 || remaining != 0 ||
            paths.Count != branches || inspected != items;
        internal bool HasIssue => issues != 0;
        internal string Finding => HasIssue ? label + " " + examples[0] : "";
        internal void Limit() => limited = true;

        private bool Stop()
        {
            Limit();
            return false;
        }

        internal bool Branch(string path, int count)
        {
            if (limited || remaining != 0 || paths.Count >= Math.Min(branches, MaxBranches) ||
                count < 0 || count > items - inspected || string.IsNullOrWhiteSpace(path) ||
                path.Length > 256 || !paths.Add(path)) return Stop();
            layout.Add((path, count));
            this.path = path;
            remaining = count;
            next = 0;
            if (count == 0 && ++emptyCount <= MaxExamples) empty.Add(path);
            return true;
        }

        internal bool Item(int zeroBasedIndex, TreeItemState state)
        {
            if (limited || remaining <= 0 || zeroBasedIndex != next || inspected >= MaxItems)
                return Stop();
            remaining--;
            inspected++;
            next++;
            string description;
            switch (state)
            {
                case TreeItemState.Valid: return true;
                case TreeItemState.Null: description = "is null."; break;
                case TreeItemState.NonFinite: description = "contains a non-finite number."; break;
                case TreeItemState.Invalid: description = "is invalid."; break;
                default: unknown++; return true;
            }
            if (++issues <= MaxExamples)
                examples.Add($"branch {path}, item [{zeroBasedIndex}] {description}");
            return true;
        }

        internal string Details
        {
            get
            {
                if (branches < 0 || items < 0) return label + ": tree counts unavailable.";
                var text = $"{label}: sampled {paths.Count}/{branches} branches, {inspected}/{items} items.";
                if (issues > 0)
                    text += $" Flagged {issues} sampled items (zero-based). " + string.Join(" ", examples);
                if (emptyCount > 0)
                    text += $" Empty branches observed: {emptyCount}. " + string.Join(", ", empty) + ".";
                if (unknown > 0) text += $" Unverified items: {unknown}.";
                if (Partial) text += " Inspection incomplete.";
                return text;
            }
        }
    }
}
