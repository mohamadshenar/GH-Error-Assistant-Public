using System;

namespace GHErrorAssistant.Core
{
    // Shared by both adapters. Test distance to the longest side so the result
    // does not depend on input order or on the point coordinates' origin.
    internal static class GeometryRules
    {
        internal enum Configuration { Unknown, Coincident, Collinear, NearLimit, Distinct }
        internal static Configuration Classify(double ax,double ay,double az,double bx,double by,double bz,
            double cx,double cy,double cz,double tolerance)
        {
            if (!double.IsFinite(tolerance) || tolerance <= 0) return Configuration.Unknown;
            double x = bx-ax, y = by-ay, z = bz-az, u = cx-ax, v = cy-ay, w = cz-az;
            double ab = Length(x,y,z), ac = Length(u,v,w), bc = Length(cx-bx,cy-by,cz-bz);
            double longest = Math.Max(ab,Math.Max(ac,bc));
            if (!double.IsFinite(longest)) return Configuration.Unknown;
            if (Math.Min(ab,Math.Min(ac,bc)) == 0) return Configuration.Coincident;
            double height = Length(y*w-z*v,z*u-x*w,x*v-y*u)/longest;
            if (!double.IsFinite(height)) return Configuration.Unknown;
            if (height == 0) return Configuration.Collinear;
            return height <= tolerance ? Configuration.NearLimit : Configuration.Distinct;
        }

        private static double Length(double x,double y,double z) => Math.Sqrt(x*x+y*y+z*z);

        internal static string ThreePoints(double ax,double ay,double az,double bx,double by,double bz,
            double cx,double cy,double cz,double tolerance) =>
            Classify(ax,ay,az,bx,by,bz,cx,cy,cz,tolerance) switch
            {
                Configuration.Coincident => "Two points coincide. Choose three distinct points to define a plane.",
                Configuration.Collinear => "The points lie on a line. Choose a third point off that line to define a plane.",
                Configuration.NearLimit => "The points are nearly aligned at this tolerance. Check the point spacing and model units.",
                Configuration.Distinct => "The points span a plane at this tolerance. Verify the intended orientation separately.",
                _ => "The point configuration could not be checked."
            };
    }
}
