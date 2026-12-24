using System;
using Rhino;
using Rhino.Display;
using Rhino.DocObjects;
using Rhino.Geometry;

namespace GHErrorAssistant.Core
{
    // Never retain the model, a RhinoObject or geometry in a diagnosis.
    internal sealed class RhinoTarget
    {
        private readonly uint model, serial, crc;
        internal Guid Id { get; }

        private RhinoTarget(RhinoDoc doc, RhinoObject item, GeometryBase shape)
        {
            model = doc.RuntimeSerialNumber;
            serial = item.RuntimeSerialNumber;
            Id = item.Id;
            crc = shape.DataCRC(0);
        }

        internal bool SameAs(RhinoTarget other) => other != null && other.model == model &&
            other.serial == serial && other.Id == Id && other.crc == crc;

        private static bool Supported(GeometryBase shape) =>
            shape is Point or Curve or Surface or Brep or Mesh or Extrusion &&
            shape.GetType().Assembly == typeof(GeometryBase).Assembly &&
            shape.MemoryEstimate() <= 262144 && shape.IsValid;

        private static RhinoObject Resolve(RhinoDoc doc, Guid id, out RhinoView view)
        {
            view = doc?.Views.ActiveView;
            if (doc == null || doc.IsHeadless || id == Guid.Empty || view == null ||
                view is RhinoPageView || view.ActiveViewport.LockedProjection) return null;
            var item = doc.Objects.FindId(id);
            if (item == null || item.IsDeleted || !item.IsNormal || item.IsReference ||
                !item.IsSelectable(true, false, false, false) || !item.IsActiveInViewport(view.ActiveViewport))
                return null;
            var layer = doc.Layers[item.Attributes.LayerIndex];
            return layer != null && layer.IsVisible && !layer.IsLocked &&
                layer.PerViewportIsVisible(view.ActiveViewport.Id) ? item : null;
        }

        internal static RhinoTarget Capture(Guid id, object cached)
        {
            try
            {
                if (RhinoApp.InvokeRequired || id == Guid.Empty || cached == null) return null;
                var doc = RhinoDoc.ActiveDoc;
                var item = Resolve(doc, id, out _);
                var shape = item?.Geometry;
                if (!Supported(shape)) return null;
                bool exact = cached is Point3d p && shape is Point point
                    ? p.IsValid && p.Equals(point.Location)
                    : cached is GeometryBase geometry && geometry.GetType() == shape.GetType() &&
                      Supported(geometry) && GeometryBase.GeometryEquals(shape, geometry);
                return exact ? new RhinoTarget(doc, item, shape) : null;
            }
            catch (Exception) { return null; }
        }

        private RhinoObject Current(out RhinoView view)
        {
            view = null;
            if (RhinoApp.InvokeRequired) return null;
            var doc = RhinoDoc.ActiveDoc;
            if (doc?.RuntimeSerialNumber != model) return null;
            var item = Resolve(doc, Id, out view);
            if (item?.RuntimeSerialNumber != serial) return null;
            var shape = item.Geometry;
            return Supported(shape) && shape.DataCRC(0) == crc ? item : null;
        }

        internal bool IsLive()
        {
            try { return Current(out _) != null; }
            catch (Exception) { return false; }
        }

        // Called only from a user action after the GH adapter also rechecked its connection.
        internal string Locate()
        {
            const string unavailable = "Rhino target unavailable. Check the model and reference again.";
            try
            {
                var item = Current(out var view);
                if (item == null) return unavailable;
                var box = item.Geometry.GetBoundingBox(false);
                if (!box.IsValid) return unavailable;
                double padding = Math.Max(box.Diagonal.Length * 0.12, RhinoDoc.ActiveDoc.ModelAbsoluteTolerance * 20);
                if (box.Diagonal.Length == 0)
                    padding = Math.Max(padding, RhinoMath.UnitScale(UnitSystem.Millimeters, RhinoDoc.ActiveDoc.ModelUnitSystem) * 10);
                if (!double.IsFinite(padding) || padding <= 0) return unavailable;
                box.Inflate(padding);
                if (!box.IsValid) return unavailable;
                var viewportId = view.ActiveViewport.Id;
                if (item.IsSelected(false) == 0 && item.Select(true, true) == 0) return unavailable;
                // Selection callbacks in other plugins may have switched the active model or view.
                var check = Current(out var active);
                if (check == null || active.ActiveViewport.Id != viewportId || check.IsSelected(false) == 0)
                    return "Rhino selection or view changed. Check the target again.";
                bool framed = active.ActiveViewport.ZoomBoundingBox(box);
                active.Redraw();
                return framed ? "Selected and framed the referenced Rhino object." :
                    "Selected in Rhino. The view could not be framed.";
            }
            catch (Exception) { return unavailable; }
        }
    }
}
