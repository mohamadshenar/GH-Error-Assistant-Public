using System;
using System.Linq;
using Grasshopper;
using Grasshopper.Kernel;
using Grasshopper.Kernel.Types;
using GHErrorAssistant.Core;

namespace GHErrorAssistant
{
    // Keep no GH geometry or strong document references between the preview and the click.
    internal sealed class GrasshopperRhinoTarget
    {
        private readonly WeakReference<GH_Document> document;
        private readonly WeakReference<IGH_DocumentObject> owner;
        private readonly WeakReference<IGH_Param> port;
        private readonly Guid documentId, ownerId, focusId, portId;
        private readonly RhinoTarget target;

        private GrasshopperRhinoTarget(GH_Document doc, IGH_DocumentObject root, IGH_Param param, Guid focus, RhinoTarget target)
        {
            document = new(doc);
            owner = new(root);
            port = new(param);
            documentId = doc.DocumentID;
            ownerId = root.InstanceGuid;
            portId = param.InstanceGuid;
            focusId = focus;
            this.target = target;
        }

        internal static GrasshopperRhinoTarget Capture(GH_Document doc, Guid ownerId, Guid parameterId)
        {
            try
            {
                if (Rhino.RhinoApp.InvokeRequired || doc == null || ownerId == Guid.Empty ||
                    doc.SolutionState == GH_ProcessStep.Process) return null;
                var root = doc.FindObject(ownerId, false);
                if (root is not IGH_ActiveObject active || active.Locked ||
                    active.Phase != GH_SolutionPhase.Computed) return null;

                IGH_Param param = null;
                if (root is IGH_Param standalone)
                {
                    if (parameterId != Guid.Empty && parameterId != ownerId) return null;
                    param = standalone;
                }
                else if (root is IGH_Component component)
                {
                    var inputs = component.Params.Input;
                    var outputs = component.Params.Output;
                    if (inputs.Count + outputs.Count > 64) return null;
                    if (parameterId != Guid.Empty)
                        param = inputs.Concat(outputs).SingleOrDefault(p => p.InstanceGuid == parameterId);
                    else
                    {
                        // Never guess between several inputs or inspect just a prefix of them.
                        foreach (var input in inputs)
                        {
                            if (!Native(input)) return null;
                            if (input.VolatileDataCount == 0) continue;
                            if (param != null) return null;
                            param = input;
                        }
                    }
                }
                if (!Native(param)) return null;
                var tree = param.VolatileData;
                if (tree.PathCount != 1 || tree.DataCount != 1) return null;
                var branch = tree.get_Branch(0);
                if (branch.Count != 1 || branch[0] is not IGH_GeometricGoo goo ||
                    goo.GetType().Assembly != typeof(GH_Point).Assembly ||
                    !goo.IsReferencedGeometry || goo.ReferenceID == Guid.Empty || !goo.IsGeometryLoaded)
                    return null;
                object cached = goo switch
                {
                    GH_Point p => p.Value,
                    GH_Curve c => c.Value,
                    GH_Brep b => b.Value,
                    GH_Surface s => s.Value,
                    GH_Mesh m => m.Value,
                    _ => null
                };
                if (cached == null) return null;
                var target = RhinoTarget.Capture(goo.ReferenceID, cached);
                return target == null ? null : new GrasshopperRhinoTarget(doc, root, param, parameterId, target);
            }
            catch (Exception) { return null; }
        }

        private static bool Native(IGH_Param param) => param != null &&
            param.GetType().Assembly == typeof(GH_Point).Assembly &&
            !param.Locked && param.Phase == GH_SolutionPhase.Computed;

        internal bool Matches(GH_Document doc, Guid reporter, Guid focus)
        {
            try
            {
                if (!document.TryGetTarget(out var original) || !ReferenceEquals(doc, original) ||
                    doc.DocumentID != documentId || reporter != ownerId || focus != focusId ||
                    !owner.TryGetTarget(out var root) || !port.TryGetTarget(out var parameter) ||
                    !target.IsLive()) return false;
                var current = Capture(doc, reporter, focus);
                return current != null && current.portId == portId &&
                    current.owner.TryGetTarget(out var currentRoot) && ReferenceEquals(currentRoot, root) &&
                    current.port.TryGetTarget(out var currentPort) && ReferenceEquals(currentPort, parameter) &&
                    target.SameAs(current.target);
            }
            catch (Exception) { return false; }
        }

        internal const string Unavailable = "This Rhino reference is unavailable or changed. Inspect the selection again.";

        internal string Locate(GH_Document doc, Guid reporter, Guid focus)
        {
            try
            {
                if (Rhino.RhinoApp.InvokeRequired || Instances.DocumentEditor?.Visible != true ||
                    Instances.ActiveCanvas?.IsDisposed != false || !ReferenceEquals(Instances.ActiveCanvas.Document, doc) ||
                    !Matches(doc, reporter, focus)) return Unavailable;
                return target.Locate();
            }
            catch (Exception) { return Unavailable; }
        }
    }
}
