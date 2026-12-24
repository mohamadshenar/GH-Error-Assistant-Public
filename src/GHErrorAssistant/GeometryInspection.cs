using System;
using System.Collections.Generic;
using System.Linq;

namespace GHErrorAssistant.Core
{
    internal sealed class GeometryFact
    {
        public int Input;
        public string Name, Kind, Path, Reference, NonFinite;
        public bool Upstream, Single, MissingId;
        public bool? Valid, Planar, Closed, Solid;
        public double X = double.NaN, Y = double.NaN, Z = double.NaN;
    }

    internal sealed class GeometrySnapshot
    {
        public double Tolerance = double.NaN;
        public string Units;
        public bool Partial;
        public readonly List<GeometryFact> Facts = new();
        public readonly List<PortFact> Inputs = new(), Outputs = new();
        public readonly Dictionary<int,Guid> OutputIds = new();
        public readonly Dictionary<int,string> Expected = new();
        public readonly Dictionary<int,Guid> PortIds = new();
        public string Operation;
        public string Comparison = "";
        public readonly List<string> TreeRows = new();
        public readonly List<(Guid Id, string Location, string Finding)> TreeIssues = new();

        internal string Describe()
        {
            if (Facts.Count == 0 && Inputs.Count == 0 && Outputs.Count == 0) return "";
            string Row(GeometryFact f)
            {
                string status = f.Valid == true ? "valid" : f.Valid == false ? "invalid" : "validity unknown";
                if (f.NonFinite != null) status = "non-finite " + f.NonFinite;
                if (f.Closed.HasValue) status += f.Closed.Value ? ", closed" : ", open";
                if (f.Planar.HasValue) status += f.Planar.Value ? ", planar" : ", non-planar";
                if (f.Solid.HasValue) status += f.Solid.Value ? ", solid" : ", not solid";
                string input = Expected.TryGetValue(f.Input, out var type) && type.Length > 0 ? " expects " + type : "";
                return f.Name + input + " · " + (f.Upstream ? "source " : "received ") + f.Kind + " " + f.Path +
                    " (" + status + "). " + f.Reference;
            }
            string Port(PortFact p) => p.Name + " " + p.Count + (p.Valid == false ? " (invalid)" : "");
            return string.Join("\n", TreeRows.Concat(Facts.Select(Row))
                .Concat(Inputs.Count > 0 ? new[] { "Cached inputs: " + string.Join(", ", Inputs.Select(Port)) } : Array.Empty<string>())
                .Concat(Outputs.Count > 0 ? new[] { "Cached outputs: " + string.Join(", ", Outputs.Select(Port)) } : Array.Empty<string>())) +
                (Tolerance > 0 && double.IsFinite(Tolerance) ? $"\nTolerance {Tolerance:G6} {Units}." : "") +
                (Partial ? " Incomplete sample." : "") + " These checks do not establish the cause.";
        }
    }

    internal static class GeometryInspection
    {
        internal static string NonFiniteLabel(double value) =>
            double.IsNaN(value) ? "NaN" : double.IsPositiveInfinity(value) ? "+Infinity" :
            double.IsNegativeInfinity(value) ? "-Infinity" : null;

        // Built-in identities, never nickname or canvas position.
        internal static string Identify(Guid id, string assembly) => (assembly, id.ToString("D")) switch
        {
            ("CurveComponents", "4c4e56eb-2f04-43f9-95a3-cc46a14f495a") => "Line",
            ("CurveComponents", "47886835-e3ff-4516-a3ed-1b419f055464") => "Circle 3Pt",
            ("VectorComponents", "c98a6015-7a2f-423c-bc66-bdc505249b45") => "Plane 3Pt",
            ("SurfaceComponents", "962034e9-cc27-4394-afc4-5c16e3447cf9") => "Extrude",
            ("SurfaceComponents", "a7a41d0a-2188-4f7a-82cc-1a2c4e4ec850") => "Loft",
            ("SurfaceComponents", "7c0523e8-79c9-45a2-8777-cf0d46bc5432") => "Volume",
            ("SurfaceComponents", "86b28a7e-94d9-4791-8306-e13e10d5f8d5") => "Area",
            ("SurfaceComponents", "bb6666e7-d0f4-41ec-a257-df2371619f13") => "Sweep 1",
            ("SurfaceComponents", "75164624-395a-4d24-b60b-6bf91cab0194") => "Sweep 2",
            ("SurfaceComponents", "57b2184c-8931-4e70-9220-612ec5b3809a") => "Patch",
            ("SurfaceComponents", "fab11c30-2d9c-4d15-ab3c-2289f1ae5c21") => "Boolean Difference",
            ("SurfaceComponents", "7db14002-c09c-4d7b-9f80-e4e2b00dfa1d") => "Surface Split",
            ("SurfaceComponents", "adeadd58-4e28-46ed-853a-b590507d892e") => "Pipe",
            ("SurfaceComponents", "353b206e-bde5-4f02-a913-b3b8a977d4b9") => "Evaluate Surface",
            ("SurfaceComponents", "88060a82-0bf7-46bb-9af8-bdc860cf7e1d" or "4f3147f4-9fcd-4a7e-be0e-b1841caa5f97"
                or "95aef4f6-66fc-477e-b8f8-32395a837831") => "Mesh Boolean",
            ("CurveComponents", "c92cdfc8-3df8-4c4e-abc1-ede092a0aa8a" or "2f407944-81c3-4062-a485-276454ec4b8c") => "Fillet",
            ("CurveComponents", "1a38d325-98de-455c-93f1-bca431bc1243") => "Offset",
            ("VectorComponents", "2162e72e-72fc-4bf8-9459-d4d82fa8aa14") => "Divide Curve",
            ("TriangulationComponents", "1eb4f6ff-3547-4184-bead-1b01e7cfd668") => "Delaunay Mesh",
            _ => null
        };

        // A node with no known contract can still show what actually reached its
        // ports. Never infer a failed cast or a design goal from a wire alone.
        internal static GeometryAdvice Present(TutorContext c, string message)
        {
            if (Diagnostics.TechnicalException.Category(message) != Diagnostics.RuntimeCategory.Unknown) return null;
            var specific = For(c, message);
            if (specific != null || c?.Geometry == null || string.IsNullOrWhiteSpace(message) ||
                TutorEngine.ExplainBase(message, c).Kind != "unknown") return specific;
            var issue = c.Geometry.TreeIssues.FirstOrDefault(x => c.ParameterId == Guid.Empty || x.Id == c.ParameterId);
            if (issue.Finding != null)
                return new GeometryAdvice {
                    Category = "geometry-observation", Location = c.Component + " → " + issue.Location,
                    Finding = issue.Finding, Why = "This is a sampled observation. It may not explain the warning.",
                    Action = "Inspect the indicated branch and trace its values to their source before changing the data.",
                    Expected = "Recompute and verify the affected branch and output.", Detail = c.Geometry.Describe()
                };
            var operation = OperationAdvice(c);
            if (operation != null || c.Direction == "output") return operation;
            var items = c.Geometry.Facts.Where(f => !f.Upstream &&
                (c.ParameterId == Guid.Empty || c.Geometry.PortIds.TryGetValue(f.Input,out var id) && c.ParameterId == id)).ToList();
            if (items.Count == 0) return null;
            var selected = items.FirstOrDefault(f => f.Valid == false || f.MissingId)
                ?? items.FirstOrDefault(f => f.NonFinite != null) ?? items[0];
            if (selected.NonFinite != null) return NumericObservation(c,selected);
            var state = new List<string>();
            if (selected.Valid.HasValue) state.Add(selected.Valid.Value ? "valid" : "invalid");
            if (selected.Planar.HasValue) state.Add(selected.Planar.Value ? "planar" : "non-planar");
            if (selected.Closed.HasValue) state.Add(selected.Closed.Value ? "closed" : "open");
            if (selected.Solid.HasValue) state.Add(selected.Solid.Value ? "solid" : "not solid");
            var expected = c.Geometry.Expected.TryGetValue(selected.Input, out var type) && !string.IsNullOrWhiteSpace(type)
                ? "This input expects " + type + ". " : "";
            return new GeometryAdvice {
                Location = c.Component + " → " + selected.Name,
                Finding = selected.Name + " received " + selected.Kind + (state.Count == 0 ? "." : " (" + string.Join(", ",state) + ")."),
                Why = expected + "The warning does not establish which input or geometry condition failed.",
                Action = selected.MissingId ? "Check the active Rhino model. The sampled reference ID was not found there." :
                    "Compare item " + selected.Path + " with its source. Test the item on its own in a copy of the definition before changing your geometry.",
                Expected = "Check the intended output after recomputing, then use Check Again.",
                Detail = c.Geometry.Describe(), Category = "geometry-observation"
            };
        }

        private static GeometryAdvice OperationAdvice(TutorContext c)
        {
            var s = c.Geometry;
            bool output = c.Direction == "output";
            int focus = -1;
            if (c.ParameterId != Guid.Empty)
            {
                var ids = output ? s.OutputIds : s.PortIds;
                foreach (var pair in ids)
                    if (pair.Value == c.ParameterId) { focus = pair.Key; break; }
                if (focus < 0) return null;
            }
            var result = output
                ? OperationChecks.Evaluate(s.Operation, Array.Empty<PortFact>(), s.Outputs.Where(p => p.Index == focus).ToList(), true)
                : OperationChecks.Evaluate(s.Operation, s.Inputs, s.Outputs, true, focus);
            if (result == null) return null;
            var port = result.Output >= 0 ? s.Outputs.Find(p => p.Index == result.Output)
                : s.Inputs.Find(p => p.Index == result.Input);
            return new GeometryAdvice {
                Location = c.Component + (port == null ? "" : " → " + port.Name + (result.Output >= 0 ? " output" : " input")),
                Category = "geometry-observation", Finding = result.Finding, Why = result.Why, Action = result.Action,
                Expected = "Recompute and inspect the result before using Check Again.", Detail = s.Describe()
            };
        }

        private static GeometryAdvice NumericObservation(TutorContext context, GeometryFact number) => new()
        {
            Category = "geometry-observation", Location = context.Component + " → " + number.Name,
            Finding = number.Name + " received " + number.NonFinite + " at " + number.Path + ".",
            Why = "This is not a finite number. The sample alone does not establish why the operation failed.",
            Action = "Trace this item to its source. Check the operands and the allowed range of the calculation before changing the geometry.",
            Expected = "Recompute and check that the item is finite and the output matches your intent.",
            Detail = context.Geometry.Describe()
        };

        internal static GeometryAdvice For(TutorContext context, string message)
        {
            if (context == null || string.IsNullOrWhiteSpace(message)) return null;
            if (context.Boundary != null && BoundaryAdvice.Matches(message)) return context.Boundary;
            var s = context.Geometry;
            if (s == null || s.Facts.Count == 0 || context.Direction == "output") return null;
            bool Mentions(params string[] parts) => parts.Any(p => message.Contains(p, StringComparison.OrdinalIgnoreCase));
            bool Relevant(GeometryFact f) => context.ParameterId == Guid.Empty ||
                (s.PortIds.TryGetValue(f.Input, out var id) && id == context.ParameterId);
            var scoped = s.Facts.Where(Relevant).ToList();
            if (scoped.Count == 0) return null;
            GeometryAdvice Advice(string port, string finding, string why, string action) => new GeometryAdvice {
                Location = context.Component + " → " + port, Finding = finding, Why = why, Action = action,
                Expected = "Recompute, check the intended result and use Check Again.",
                Detail = s.Describe()
            };
            // Only connect a cast failure to its named source and destination.
            if (Mentions("conversion failed", "failed to convert", "cannot convert"))
            {
                foreach (var f in scoped.Where(f => f.Upstream))
                {
                    if (!s.Expected.TryGetValue(f.Input, out var expected) || string.IsNullOrEmpty(expected) ||
                        expected == f.Kind || !Mentions(f.Kind + " to " + expected)) continue;
                    string action = (f.Kind, expected) switch {
                        ("Curve","Point") => "Use End Points for a start or end point, or Evaluate Curve for a point along the curve.",
                        ("Point","Curve") => "For a path, supply ordered points to Polyline. For a straight segment, connect two distinct points to Line.",
                        ("Surface","Curve") or ("Brep","Curve") => "If you need an outline, extract the intended edges and inspect the resulting curves.",
                        _ => "Supply a " + expected + " at this input. Check the source output and the item named in the warning."
                    };
                    return Advice(f.Name, "The wire supplies a " + f.Kind + ". This input expects a " + expected + ".",
                        "Grasshopper reported a failed conversion. The source sample was not verified at the receiving input.", action);
                }
                return null;
            }
            if (Mentions("exception", "index out of range", "failed to collect", "missing data", "null")) return null;
            var missing = scoped.FirstOrDefault(f => f.MissingId);
            if (missing != null && Mentions("reference", "rhino object"))
                return Advice(missing.Name, "A referenced " + missing.Kind + " was not found in the active Rhino file.",
                    "The reference may belong to a different model.", "Check the open Rhino model before reselecting any geometry.");
            var received = scoped.Where(f => !f.Upstream).ToList();
            var number = received.FirstOrDefault(f => f.Kind == "Number" && f.NonFinite != null);
            if (number != null && Mentions("invalid number", "invalid numeric", "not a number",
                "non-finite", "infinity", "finite number", "nan value"))
                return NumericObservation(context,number);
            var invalid = received.FirstOrDefault(f => f.Valid == false);
            if (invalid != null && Mentions("invalid", "not valid"))
                return Advice(invalid.Name, "A received " + invalid.Kind + " failed its validity check.",
                    "Inspect this item before changing the operation.", "Compare the source and received item at " + invalid.Path + ". Check referenced geometry in Rhino.");
            var inputs = received.Where(f => f.Valid == true).ToList();
            if (!Mentions("failed", "cannot", "could not", "unable", "invalid", "not valid", "collinear", "co-linear",
                "coincident", "identical", "zero", "closed", "planar", "insufficient", "at least", "not enough", "non-solid")) return null;
            GeometryFact One(int port, string kind) => s.Facts.FirstOrDefault(f =>
                f.Input == port && !f.Upstream && f.Single && f.Valid == true && f.Kind == kind);
            switch (s.Operation)
            {
                case "Line":
                case "Plane 3Pt":
                case "Circle 3Pt":
                    var a = One(0,"Point"); var b = One(1,"Point");
                    if (a == null || b == null || !inputs.Any(f => f.Kind == "Point")) break;
                    if (s.Operation == "Line")
                    {
                        if (a.X == b.X && a.Y == b.Y && a.Z == b.Z && double.IsFinite(a.X+a.Y+a.Z))
                            return Advice("A and B", "Both points occupy the same location.",
                                "A line needs two distinct endpoints.", "Check both wires. Choose another endpoint, or use Line SDL if you know a start, direction and length.");
                        break;
                    }
                    var c = One(2,"Point");
                    if (c == null) break;
                    var shape = GeometryRules.Classify(a.X,a.Y,a.Z,b.X,b.Y,b.Z,c.X,c.Y,c.Z,s.Tolerance);
                    if (shape == GeometryRules.Configuration.Unknown || shape == GeometryRules.Configuration.Distinct) break;
                    string finding = shape == GeometryRules.Configuration.Coincident ? "Two input points coincide." :
                        shape == GeometryRules.Configuration.Collinear ? "The three points lie on one line." :
                        "The points are nearly aligned at the model tolerance. This may affect construction.";
                    return Advice("A, B and C", finding, "Three distinct, non-collinear points are needed to define a unique " +
                        (s.Operation == "Circle 3Pt" ? "circle." : "plane."),
                        "Check the point order and spacing. Choose a third point off the line through two distinct points.");
                case "Extrude":
                    var v = inputs.FirstOrDefault(f => f.Input == 1 && f.Kind == "Vector" && f.X == 0 && f.Y == 0 && f.Z == 0);
                    if (v != null) return Advice(v.Name, "A direction vector has zero length.",
                        "Extrude needs a displacement.", "Check the direction wire and any length slider. Set a nonzero length in model units.");
                    break;
                case "Loft":
                    if (Mentions("all curves are open, or all curves are closed"))
                    {
                        // An open and a closed profile in *different* branches
                        // need not participate in the same loft.
                        var mixed = inputs.Where(f => f.Input == 0 && f.Kind == "Curve" &&
                                f.Path?.LastIndexOf('[') > 0)
                            .GroupBy(f => f.Path.Substring(0, f.Path.LastIndexOf('[')))
                            .FirstOrDefault(g => g.Any(f => f.Closed == true) && g.Any(f => f.Closed == false));
                        if (mixed == null) break;
                        return Advice("Sections " + mixed.Key, "One branch contains both open and closed sections.",
                            "Loft needs consistently open or consistently closed sections.",
                            "Inspect the section endpoints. Separate the profiles into compatible groups or repair unintended gaps.");
                    }
                    if (One(0,"Curve") != null && inputs.Any(f => f.Input == 0))
                        return Advice("Sections", "Only one section curve reached Loft.", "Loft needs multiple sections.",
                            "Connect another section in the same branch. For a straight sweep of one profile, use Extrude with a direction vector.");
                    break;
                case "Volume":
                    var open = inputs.FirstOrDefault(f => f.Input == 0 && (f.Solid == false || f.Kind == "Mesh" && f.Closed == false));
                    if (open != null) return Advice(open.Name, "A sampled object does not enclose a verified solid.",
                        "An open shell cannot define a reliable enclosed volume.",
                        "Inspect naked edges and gaps. If you need the size of the skin, use Area instead.");
                    break;
                case "Area":
                    bool needsClosure = Mentions("must be closed");
                    bool needsPlane = Mentions("must be planar");
                    var curve = inputs.FirstOrDefault(f => f.Input == 0 && f.Kind == "Curve" &&
                        ((!needsClosure && f.Planar == false) || (!needsPlane && f.Closed == false)));
                    if (curve != null) return Advice(curve.Name + " " + curve.Path,
                        !needsClosure && curve.Planar == false ? "A curve is not planar." : "A curve is open.",
                        "Curve area needs a closed planar loop.", "For terrain area, measure the actual trimmed surface. For a footprint, use a closed planar outline.");
                    break;
            }
            return null;
        }
    }
}
