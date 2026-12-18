# GH Error Assistant 3.2.0-dev.7

Preview for Rhino 9.1 on Windows with .NET 10. Includes Grasshopper 1 and experimental Grasshopper 2 support. Save work before changing packages. Use Rhino Package Manager with prereleases enabled. Select gh-error-assistant and the exact preview version. Restart Rhino. Avoid duplicate manual copies or older standalone GH2 test packages.

## Start with a selection

Open Grasshopper or run GH2. Select the component and choose Error Assistant → Open Assistant. In GH2 select one object at a time. Locate Error selects the reporting component. Choose a possible source before Locate Source. A connection alone does not prove causation. Repair inputs manually, recompute and use Check Again. Verify the result yourself even when a warning disappears. Back returns to diagnosis. End the session to follow a different selection.

## Geometry and evidence

An inclined planar loop and a warped loop can look alike in plan. A planar surface needs coplanar edges. For terrain, split the existing surface when the boundary lies on it. Patch can approximate a shape from curves and additional constraints. Check the fit. Project a copy only for a flat footprint.

GH1 samples inputs and available Rhino references. GH2 reads completed port data and messages, traces bounded upstream paths and checks selected operations. It also offers Inspect Node, Inspect Boundary and Inspect Plane Points. Adding an inspector yourself edits the definition. The assistant does not apply repairs or run solutions.

## Limits and rollback

GH2 does not cover every GH1 operation, reference or data tree. Large graphs and incomplete solutions may yield partial results. Higher DPI, full dark appearance and third-party components have limited coverage. Review copied reports for private details before sharing.

If loading fails, close other Rhino sessions, remove the preview with Package Manager, select the previous stable 3.1.0 package and restart Rhino. Stable 3.1.0 supports GH1 only. No GH2 test component is required to use GH1.
