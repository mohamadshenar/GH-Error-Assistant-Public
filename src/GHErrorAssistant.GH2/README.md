# GH Error Assistant for Grasshopper 2

GH2 extension for Rhino 9 on Windows. This project is separate from the Grasshopper 1 package.

## Using the assistant

1. Run GH2 and choose **Error Assistant → Open Assistant** on the GH2 menu. Use **Ctrl+Shift+F12** when shown on the menu. The modeless window stays alongside the editor.
2. Select one or more components or parameters. For multiple selections, choose an object in the top list (up to 32). Switching objects starts a fresh comparison. End a pinned session to follow a different canvas selection. Choose the message to inspect in the first list. Read the finding and try the suggested manual check. Expand **Advanced details** for original messages, inspected data and identifiers. **Copy report** puts the report on the clipboard. Review names and messages before sharing.
3. **Locate Error** frames and selects the reporter. For **Locate Source**, choose a possible source in the second list first. A connection establishes a path, not proof that the selected source caused the error. Locate can change the view and selection. It does not rewire the graph.
4. **Check Again** pins the diagnosis. Make the repair yourself, let GH2 finish a new solution, then inspect the result. A cleared warning does not confirm the intended output. **Back to Diagnosis** leaves verification. **End session** releases the pin after locating or checking. Select just one object to resume following selection.
5. Return to the original document if a pinned object becomes unavailable. If the object was deleted, end the session and inspect the replacement separately.

The window polls on the UI thread every half second while visible and stops its timer on close. It requests no solution. The upstream search is limited to 12 wires in depth, 48 nodes, 96 edges, 12 ports per side and 32 messages per inspected object, with additional time limits. A partial result can miss problems. Check original messages and output on the canvas. Node-specific geometry checks cover a subset of GH2 operations. Unsupported or stale data cannot establish a cause.

## Build

Build from the repository root using the .NET 10 SDK and installed Rhino 9 GH2 SDK.

    dotnet build src/GHErrorAssistant.GH2 -c Release

Override Rhino9Path if necessary. Host assemblies are references only. Keep this project out of the GH1 Yak package. Build output is GHErrorAssistant.GH2.rhp. Keep a single installation. Use the Rhino package manager to remove a local package before using another distribution.

## Native checks

Select existing components in a disposable, in-memory document and use the menu. Check a tilted planar loop, a warped loop, missing inputs, disconnected sources, arithmetic, overlapping messages, and switching documents. Verify the full original message, available output counts and inspection limits. Confirm that closing the panel stops refreshes.

Legacy package components keep their serialization IDs for existing definitions. Their UI rank is hidden. Do not add a component to launch the assistant.
