# GH Error Assistant 3.4.0

For Rhino 9.1 on Windows with .NET 10. Includes Grasshopper 1 and Grasshopper 2 support. Save work before changing packages. Use Rhino Package Manager and select gh-error-assistant 3.4.0. Restart Rhino. Avoid duplicate manual copies or older standalone GH2 test packages.

## Start with a selection

Open Grasshopper or run GH2. Select the component and choose Error Assistant → Open Assistant. For multiple selected objects, choose the reporter before investigating its inputs. Locate Error selects the reporting component. Choose a possible source before Locate Source. A connection alone does not prove causation. Repair inputs manually, recompute and use Check Again. Verify the result yourself even when a warning disappears. Back returns to diagnosis. End the session to follow a different selection.

## Locate in Rhino

When one live reference can be verified, Locate in Rhino selects the referenced object and frames it in the active model view. Existing selections are retained. No geometry is edited. An unavailable action may indicate multiple references, a different document, hidden or locked geometry, a changed shape, or an unsupported type. Select a single referenced parameter and recheck.

## Data trees

Compare the layout of fully sampled item ports and GH2 Division trees. Different counts or paths can be intentional. Check your intended data pairing before changing a tree. The report does not predict how a component pairs values.


Inspect the input or output label, branch path and zero-based item index. Index 0 is the first item in that branch. A null item occupies a position. An empty branch has no items. Partial checks do not establish that the rest of the tree is healthy. Different path counts alone do not prove an error.

## Geometry and evidence

The assistant checks available inputs and outputs against operation-specific requirements, including loft sections, sweep rails, planar boundaries, extrusion directions and mesh topology. A missing result alone does not prove an error. Read the original warning and check the intended output. GH2 numbers possible sources and asks you to choose again if a selected source disappears while alternatives remain.

An inclined planar loop and a warped loop can look alike in plan. A planar surface needs coplanar edges. For terrain, split the existing surface when the boundary lies on it. Patch can approximate a shape from curves and additional constraints. Check the fit. Project a copy only for a flat footprint.

GH1 samples inputs and available Rhino references. GH2 reads completed port data and messages, traces bounded upstream paths and checks selected operations. Select the node directly. No extra component or wire is needed. Where GH2 retains a Rhino reference ID, the assistant samples it against the active model. A matching ID does not prove shape equality. The assistant does not apply repairs or run solutions.

## Limits and rollback

GH2 does not cover every GH1 operation, reference or data tree. Large graphs and incomplete solutions may yield partial results. Higher DPI, full dark appearance and third-party components have limited coverage. Review copied reports for private details before sharing.

If loading fails, close other Rhino sessions, remove 3.4.0 with Package Manager, select the previous stable 3.3.0 package and restart Rhino. No GH2 test component is required to use GH1.
