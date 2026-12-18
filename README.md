# GH Error Assistant · 3.2.0-dev.7

Offline troubleshooting for Grasshopper on Windows. Select a node to inspect its messages, input values and connected sources. A wire shows a connection. It cannot prove why an operation failed.

**Preview for Rhino 9.1 and .NET 10.** Grasshopper 1 and Grasshopper 2 use separate extensions. The GH2 extension is experimental and supports a subset of operations. This branch does not replace the stable release.

## Start here

1. In GH1, open **Error Assistant → Open assistant**, select a warning and choose **Investigate**. In GH2, open **Error Assistant → Open Assistant** and select a single node.
2. Read what was observed and what to try. Expand the details for original messages, sampled values and limits.
3. Use **Locate Error** for the reporter. Choose a possible upstream source and use **Locate Source** to inspect it.
4. Make your own repair and recompute. Use **Check Again** and **Back to Diagnosis**. Verify that the actual output is right even when a warning disappears.

## Why a closed curve can still fail

A boundary following terrain can rise and fall outside a single plane. Joining edges preserves their heights. For a flat footprint, project a copy to the intended plane. To retain terrain shape, split the existing terrain surface with a suitable boundary. A fitted patch is an approximation. A tilted plane can still be planar.

[Build](BUILDING.md) · [Installation](INSTALLATION.md) · [GH2 guide](src/GHErrorAssistant.GH2/README.md) · [Limitations](docs/release/LIMITATIONS.md) · [Privacy](PRIVACY.md) · [License](LICENSE)
