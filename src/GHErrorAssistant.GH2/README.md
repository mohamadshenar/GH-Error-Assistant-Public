# GH Error Assistant for Grasshopper 2

Experimental GH2 extension for Rhino 9 on Windows. This project builds a separate extension included in the combined preview.

## Using the assistant

1. Run GH2 and choose **Error Assistant → Open Assistant** on the GH2 menu. Use **Ctrl+Shift+F12** when shown on the menu. The modeless window stays alongside the editor.
2. Select one component or parameter. Choose the message to inspect in the first list. Read the finding and try the suggested manual check. Expand **Advanced details** for original messages, inspected data and identifiers. **Copy report** puts the report on the clipboard. Review names and messages before sharing.
3. **Locate Error** frames and selects the reporter. For **Locate Source**, choose a possible source in the second list first. A connection establishes a path, not proof that the selected source caused the error. Locate can change the view and selection. It does not rewire the graph.
4. **Check Again** pins the diagnosis. Make the repair yourself, let GH2 finish a new solution, then inspect the result. A cleared warning does not confirm the intended output. **Back to Diagnosis** leaves verification. **End session** releases the pin after locating or checking. Select just one object to resume following selection.
5. Return to the original document if a pinned object becomes unavailable. If the object was deleted, end the session and inspect the replacement separately.

The window polls on the UI thread every half second while visible and stops its timer on close. It requests no solution. The upstream search is limited to 12 wires in depth, 48 nodes, 96 edges, 12 ports per side and 32 messages per inspected object, with additional time limits. A partial result can miss problems. Check original messages and output on the canvas. Node-specific geometry checks cover a subset of GH2 operations. Unsupported or stale data cannot establish a cause.

## Build

Build from the repository root using the .NET 10 SDK and installed Rhino 9 GH2 SDK.

    dotnet build src/GHErrorAssistant.GH2 -c Release

Override Rhino9Path if necessary. Host assemblies are references only. Keep this project out of the GH1 Yak package. Build output is GHErrorAssistant.GH2.rhp. Keep a single installation. Use the Rhino package manager to remove a local package before using another distribution.

## Native checks

On a disposable GH2 document with this build loaded, find **Inspect Boundary** under Error Assistant / Geometry. Feed the actual joined curve to Boundary and send Diagnosis to a text viewer. No geometry is changed. Try these inputs.

- A tilted closed rectangle should be reported as planar.
- A closed loop with four noncoplanar vertices should give both a flat-footprint and a terrain-preserving option.
- A single open planar curve should prompt an endpoint check. Multiple segments may form a valid loop together.
- Run a list of mixed curves. Check that each result describes its own item and follows changes to the input.
- Switch to a second in-memory document, verify pinned navigation is blocked, then return and close the assistant normally. Discard the test documents without saving.

Record exact Rhino and GH2 builds, tolerance, messages, screenshots and any exceptions. Both geometry inspectors show the GH2 tolerance. If GH2 supplies a positive fallback, the check is explicitly provisional. A fallback does not establish the actual model tolerance. This check does not resolve original Rhino references, establish common planes across loops or prove that the surface operation will succeed.

## Inspect Plane Points

Supply three individual points to check for repeated locations, collinearity or spacing close to the working tolerance. The check does not select objects or create a plane. Validate with distinct, repeated and nearly aligned points before relying on the result.

## Inspect Node

Wire a node output to **Inspect Node** under Error Assistant / Diagnostics. Read Report with a text viewer. This component reads cached solution phases, item counts and short warning/error excerpts from the directly connected node and up to three upstream levels. It does not edit the inspected nodes, request another solution or retain document references. Placing and wiring the inspector itself is a normal definition edit.

Use disposable in-memory documents for validation. Check an unconnected input, an output with data, an empty or failed result, multiple sources and a repaired graph. Check the original component for complete messages. The report is bounded to eight nodes, eight ports per side per node and three messages per inspected object. Unavailable cached data does not prove an empty output. Grasshopper may suppress the inspector itself on failed upstream processing. Cached data can predate the failure.
