# Build the preview on Windows

Use the .NET 10 SDK selected by global.json. Run these commands at the repository root.

    dotnet restore GHErrorAssistant.sln -p:RhinoSdkPath=
    dotnet build GHErrorAssistant.sln -c Release --no-restore -p:RhinoSdkPath=
    dotnet test tests/GHErrorAssistant.Tests -c Release --no-build

This builds GH1 with pinned NuGet API references. The Windows workflow also checks the GH1 archive locally. It does not publish packages or test native behavior.

For GH2 use a workstation with Rhino 9.1 and its Grasshopper2 SDK installed.

    dotnet build src/GHErrorAssistant.GH2 -c Release

Override Rhino9Path if Rhino is installed elsewhere. Hosted CI does not include those vendor assemblies. The GH2 project references them without redistributing them. For the combined preview run **pwsh -File tools/build-combined-preview.ps1** after both builds with the Rhino 9 Yak tool available. The separate build-package.ps1 and build-yak.ps1 scripts are GH1-only checks. Do not distribute those as the combined preview.
