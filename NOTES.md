# NOTES

The failure log: what went wrong here, and what it cost, before touching the same code again.

## 2026-12-23 - Reproject's Message became Error Message and In Area Of Use

- **Why:** the family's rule since 2026-12-09, `Success` then `Error Message` last, the message empty on success.
  Reproject's Message also warned, on success, of coordinates outside a CRS's area; dropping that would have made
  finite nonsense silent (3857 at latitude 89), so it is a bool output. `NodeShapeTests` now holds the shape.
- **CRS wrote its error into Name.** A patch showing Name showed the error as a name; it is Error Message now.

## 2026-12-23 - the move to vvvv gamma 8.0 (branch `chore/vvvv8`, issue #8)

- **Why:** VL.Globe (8.0) is to depend on VL.PROJ for the (Geodesic) nodes. Done as VL.Globe did on
  2026-12-13 (its 9aa1d3e): net10.0, LangVersion 14, VL.Core 2026.8.0, nuspec `lib\net10.0`, every .vl at
  LanguageVersion 2026.8.0 with VL.CoreLib 2026.8.0, VL.NetTopologySuite 0.0.11-alpha (the first built for 8.0),
  `Find-Vvvv.ps1` the siblings' (8.x only, release before preview), build.ps1 and Compile-HelpPatches refuse
  only a vvvv on this repository. Version stays 0.0.3-alpha; 0.0.2-alpha is the last for 7.4.
- **SharpProj on .NET 10 - the risk, measured, not reasoned:** no newer SharpProj than 9.5001.295 exists on
  nuget.org (2026-12-23); its `runtimes\win-x64\lib\netcoreapp` build is the one copied. On net10.0 all 48
  tests pass (27 of them load SharpProj). With `ijwhost.dll` deleted from the test output, those 27 fail with
  `FileNotFoundException ... SharpProj.dll. 找不到指定的模块` - the 7.4 failure, still needed. The 8.0.34 shim
  also passed all 48 on .NET 10; the shim now comes from the 10.0.13 apphost pack (.NET 10, the line vvvv 8.0 runs on).
  vvvv 8.0's install ships no ijwhost.dll either (searched).
- **The compile check takes the sibling's dist first:** with vl-nettopologysuite's `dist` on the package
  repositories the help compiled against its working 0.0.12-alpha, not the published 0.0.11-alpha. Test-Install
  is the check against 0.0.11-alpha from nuget.org (4 of 4 compiled, every node call in the generated C#).
- **pack.ps1 uses vvvv 7.4's NuGet.exe:** 8.0 ships none; `Find-Vvvv -NuGet` takes any gamma that has one, as
  in the siblings.
- **Test-VLPackage and Test-HelpFlags need PowerShell 7** (`pwsh`): Windows PowerShell 5 has no
  `-AsByteStream` and no System.Reflection.Metadata. Not new; seen while running them for this move.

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
