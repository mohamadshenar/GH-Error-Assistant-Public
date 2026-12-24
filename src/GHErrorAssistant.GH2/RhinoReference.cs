using System;
using System.Diagnostics;
using GHErrorAssistant.Core;
using Grasshopper2.Components;
using Grasshopper2.Data.Meta;
using Grasshopper2.Doc;
using Grasshopper2.Parameters;

namespace GHErrorAssistant.GH2;

// Select only an exact, unambiguous reference. A diagnostic sample is not sufficient
// evidence for navigation. Keep IDs and the shared identity pin, never a cached shape.
internal sealed record RhinoReference(RhinoTarget Target, Guid PortId, WeakReference<IParameter> Port)
{
    internal bool Matches(RhinoReference current) =>
        current != null && PortId == current.PortId && Port.TryGetTarget(out var original) &&
        current.Port.TryGetTarget(out var fresh) && ReferenceEquals(original,fresh) && Target.SameAs(current.Target);

    internal static RhinoReference Capture(IDocumentObject node, int focus)
    {
        try
        {
            if (node == null || focus < -1 || node.Phase is not (Phase.Completed or Phase.Faulted))
                return null;
            var component = node as Component;
            int count = component?.Parameters.InputCount ?? 1;
            if (focus >= count || count > GraphReader.MaxPorts) return null;
            var budget = Stopwatch.StartNew();
            int remaining = TreeDiagnostics.MaxItems;
            RhinoReference result = null;
            for (int i = 0; i < count; i++)
            {
                if (focus >= 0 && i != focus) continue;
                var port = component == null ? node as IParameter : component.Parameters.Input(i);
                if (port == null || port.InstanceId == Guid.Empty || port.State.Phase != Phase.Completed ||
                    port.State.FaultException != null) return null;
                var tree = port.State.Data?.Tree();
                if (tree == null) return null;
                if (tree.MetaCount == 0) continue;
                if (tree.PathCount > TreeDiagnostics.MaxBranches || tree.LeafCount > remaining) return null;
                remaining -= tree.LeafCount;
                for (int b = 0; b < tree.PathCount; b++)
                {
                    var twig = tree.Twigs[b];
                    for (int slot = 0; slot < twig.LeafCount; slot++)
                    {
                        if (budget.ElapsedMilliseconds >= 15) return null;
                        var meta = twig.MetaAt(slot);
                        if (meta == null || !meta.HasReferenceId(out Guid id)) continue;
                        if (id == Guid.Empty || tree.NullAt(b,slot) ||
                            (result != null && (result.Target.Id != id || result.PortId != port.InstanceId))) return null;
                        var target = RhinoTarget.Capture(id,twig.ItemAt(slot));
                        if (target == null || (result != null && !target.SameAs(result.Target))) return null;
                        result ??= new RhinoReference(target,port.InstanceId,new(port));
                    }
                }
            }
            return result;
        }
        catch (Exception) { return null; }
    }
}
