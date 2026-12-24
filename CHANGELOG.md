## 3.4.0

Locate verified Rhino references and compare bounded input and output tree layouts in GH1 and GH2.

# GH Error Assistant 3.3.0

For Rhino 9.1+ on Windows with .NET 10. One PackageManager installation of gh-error-assistant includes GH1 and GH2. Restart Rhino and choose Error Assistant → Open Assistant.

Both editors share branch and item diagnostics. Inspect sampled input and output paths, null slots, non-finite numbers and invalid values. For example, {7;1}, item [1] is the second value in that branch. Inspect upstream before changing anything. A flagged item does not establish causation.

Up to 32 branches and 256 positions per port, with shorter time and host limits. Empty branches can be intentional. Partial results do not validate an entire tree. Coverage varies across editors. Full dark appearance and 150%/200% scaling remain unverified. No Rhino 8 distribution in this release.

# GH Error Assistant 3.2.0
One assistant menu for each editor in Rhino 9.1 on Windows. Select existing components and inspect inputs, outputs and connected sources. GH2 supports up to 32 selected objects and keeps legacy helper components hidden. Diagnostics cover selected operations and sampled values. Matching a Rhino reference does not guarantee identical geometry. GH2 and GH1 differ in interface and supported operations. Full dark appearance and 150% and 200% scaling remain unverified. This distribution does not target Rhino 8.

# Changelog

## 3.1.0 — prepared stable distribution

- Native .NET 10 Windows build for Rhino 9 / Grasshopper 1.
- Compact UI, separate reporter/source navigation and optional technical evidence.
- Explicit historical/current status, replacement-error guidance and preserved original messages.
- Bounded upstream investigation; manual repairs and independent-output checks.
- Exact-binary bounded native acceptance completed. Higher-DPI, dark appearance, clean-profile and exception-monitoring limits are disclosed.

## 3.1.0-rc.1 — published prerelease

Initial public candidate with compact V3.1 interface, offline explanations, navigation and manual repair verification. Its packages and public history remain unchanged.
