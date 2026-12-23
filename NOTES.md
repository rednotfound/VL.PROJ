# NOTES

The failure log: what went wrong here, and what it cost, before touching the same code again.

## 2026-12-23 - the (Geodesic) nodes

- **`tools\Test-HelpFlags.ps1` read method names, not `[Name]`.** The first renamed nodes in this
  package (`Length (Geodesic)` is the method `LengthGeodesic`) were reported as having no F1 help
  although the patch flags them High under their VL name. The script now reads the `[Name]`
  attribute's blob; negative-tested by lowering `Densify (Geodesic)`'s flag (fails exactly that node).
- **`tools\Compile-HelpPatches.ps1` fails a node it does not know.** Every new node of ours, and
  every VL.NetTopologySuite node a help patch uses (`Length`, `Area` this time), goes into its node
  table, or the compile is reported as a failure - by design.
- **GeographicLib.NET's `PolygonArea.Compute` returns a tuple `(points, perimeter, area)`**, lower
  case, not an object with `Area`: the first build failed on it.
- **GeographicLib.NET sets `requireLicenseAcceptance`.** Checked, not a problem: `nuget.exe install`
  does not prompt (Test-Install, 2026-12-23).
