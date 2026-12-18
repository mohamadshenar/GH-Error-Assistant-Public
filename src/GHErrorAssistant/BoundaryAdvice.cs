using System;

namespace GHErrorAssistant.Core
{
    // Only scalar facts cross the host boundary. Never retain a Rhino object or a curve.
    internal class GeometryAdvice
    {
        internal string Finding, Why, Action, Expected, Detail = "";
        internal string Location, Category = "geometry-input";
    }

    internal sealed class BoundaryAdvice : GeometryAdvice
    {
        internal static bool Matches(string message) =>
            message?.IndexOf("planar surface routine", StringComparison.OrdinalIgnoreCase) >= 0;

        internal static BoundaryAdvice For(bool? planar, bool? closed, bool? valid)
        {
            var a = new BoundaryAdvice {
                Location = "Boundary Surfaces → Edges (E)", Category = "planar-boundary",
                Expected = "Recompute and check the surface shape, then click Check Again.",
                Why = "A flat boundary can be tilted. Its curves must form a closed loop in one plane."
            };
            if (valid == false)
            {
                a.Finding = "An input curve failed Rhino’s geometry validity check.";
                a.Action = "Inspect the curve before and after joining. Check the original in Rhino with Check if it is referenced.";
            }
            else if (planar == false)
            {
                a.Finding = "An input curve does not lie in one plane.";
                a.Why = "Boundary Surfaces creates flat faces. Joining curves connects their ends but keeps their heights.";
                if (closed == false) a.Why += " This curve is also open.";
                a.Action = "To keep the 3D shape, split the existing terrain surface if the loop lies on it. With only a curve, try Patch for an approximate surface. Check the edge fit. Only for a flat footprint, project a copy onto a plane.";
            }
            else if (closed == false)
            {
                a.Finding = "An input curve is open.";
                a.Why = "Open segments can work together if they form a closed loop in one plane.";
                a.Action = "Check for gaps between endpoints and inspect the joined result. Avoid closing across an intentional gap.";
            }
            else if (planar == true && closed == true && valid == true)
            {
                a.Finding = "The checked curve is closed and planar.";
                a.Why = "A tilted plane is valid. These checks alone cannot explain the warning.";
                a.Action = "Test this loop alone. Check for self-intersections, overlapping edges and other loops on different planes.";
            }
            else
            {
                a.Finding = "Check whether the boundary lies in one plane.";
                a.Action = "Check the curve entering E for planarity and gaps. A curve that follows uneven terrain may need a surface split instead.";
            }
            return a;
        }
    }
}
