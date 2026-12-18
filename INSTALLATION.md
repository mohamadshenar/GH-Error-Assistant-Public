# Preview installation and rollback

Use Windows with Rhino 9.1 and the default .NET 10 runtime. Keep the verified stable package and checksum outside all plug-in folders. Close Rhino before changing files.

For a published preview, open Rhino PackageManager, enable **Include pre-releases** and verify the exact package, editor and version before installing. The combined **gh-error-assistant** preview contains a GH1 GHA and a separate GH2 RHP. If the preview is absent, keep the stable version. Avoid duplicate standalone packages.

Restart Rhino and open the target editor. Use a disposable document and check the Error Assistant menu. Avoid combining manual and package installations of the same extension. To revert, remove only the preview through its installation channel, restore the verified prior version and restart Rhino.
