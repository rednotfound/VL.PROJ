# CLAUDE.md

Guidance for Claude Code working in this repository.

## Project overview

**VL.PROJ** puts [PROJ](https://proj.org) behind vvvv gamma nodes: it moves NetTopologySuite
geometry from one coordinate reference system to another and says how well that went. Nothing
about drawing, maps or file formats. It is a member of the VL.NetTopologySuite family
(`D:\2026_Projects\vl-nettopologysuite` is the centre; the family's memory lives there).

**Read first:**
- [docs/DESIGN.md](docs/DESIGN.md): the engine, the packaging, the model and the proposed nodes.
- [docs/CRS-RESEARCH.md](docs/CRS-RESEARCH.md): the concepts, libraries and measurements behind it
  (written in VL.NetTopologySuite on 2026-11-11, moved here the same day; it is maintained here).
- VL.NetTopologySuite's `docs/RULES.md`: the family's packaging and runtime rules, each with its
  cost. Rule 1 (`[assembly: ImportAsIs]`) and rule 2 (an upstream library must be a package in a
  package repository) apply here exactly as there.

**State (2026-11-14): `0.0.1-alpha` is on nuget.org, the first release** (browser upload by the
maintainer, which created the package ID; installed back from nuget.org alone, all four packages
signed, 3 of 3 patches compile; GitHub release made with `gh`). **The working version is
`0.0.2-alpha`**, always one ahead of the published one. Version one was built and seen
working in vvvv 7.4 on 2026-11-11. The remote is https://github.com/rednotfound/VL.PROJ (public,
created by the maintainer). Commit, do not push: the maintainer decides each push.
- **Since 2026-12-23 (branch `chore/vvvv8`, issue #8): vvvv gamma 8.0** (.NET 10, VL 2026.8.0, net10.0),
  with VL.NetTopologySuite 0.0.11-alpha; 0.0.2-alpha on nuget.org is the last for vvvv 7.4. SharpProj
  9.5001.295 loads on .NET 10 with the .NET 10 `ijwhost.dll` (NOTES.md, 2026-12-23).
- Two nodes, `Reproject` and `CRS`, in category `PROJ`. **Since 2026-12-23 (branch `feature/geodesic`,
  unpublished): four more, `Distance`, `Length`, `Area` and `Densify (Geodesic)`, on GeographicLib.NET**
  (a plain nuspec dependency, not bundled; docs/DESIGN.md "Geodesic measurement"), help
  `HowTo Measure on the earth`, 48 tests. Failures on the way: NOTES.md.
- 30 tests (the 7 since 11-11 are `CatalogTests`).
- `README.md` (packed as the nuget.org readme) and `THIRD-PARTY-NOTICES.md` with the full licence
  texts, both written for the release on 2026-11-14. The notices cover what `SharpProj.dll` links
  in statically, found in the binary by its strings: SQLite, libtiff, zlib 1.3.1, liblzma,
  nlohmann/json. The EPSG terms of use require telling recipients the terms and crediting IOGP.
- Packaged: `VL.PROJ.vl`, nuspec, `build.ps1` / `pack.ps1`, and a 4.7 MB nupkg.
- Three help patches: the Explanation, `HowTo Move a geometry to another CRS` and `HowTo Look up a CRS`.

The maintainer confirmed on 2026-11-11: the names `Reproject` and `CRS`; version one is those
two; `SetSRID` goes into VL.NetTopologySuite.

| check | state |
|---|---|
| `dotnet test` | ✅ 30 |
| `tools\Test-VLPackage.ps1`, `tools\Test-VLPatch.ps1` | ✅ |
| `tools\Compile-HelpPatches.ps1` (`vvvvc`, generated C# read) | ✅ 3 of 3; `Reproject`, `CRS` and the VL.NetTopologySuite nodes resolve; `To SRID` is wired; no NU1101 |
| vvvv GUI | ✅ both HowTos computed, captured on 2026-11-11: RD square to lon/lat with accuracy 1 m; SRID 0 refused; CRS 28992 = Amersfoort / RD New, metre, area 4.3° × 3.0° |
| `tools\Test-HelpFlags.ps1` | ✅ 2 of 2 nodes carry a High flag. Nodes are read from the BUILT assembly's public types. Negative-tested: lowering `CRS`'s flag fails exactly `CRS`. F1 itself not pressed yet |
| **acceptance** | ✅ 2026-11-11. 44 3D BAG footprints from vl-cityjson's Delft tile (EPSG:7415, horizontal 28992) were moved by `Reproject` to 4326 and drawn by VL.Mapsui over OpenStreetMap. They sit exactly on OSM's buildings at TU Delft; OSM NL imported the same BAG, so a wrong transform would show as an offset. See [docs/acceptance-delft-2026-11-11.png](docs/acceptance-delft-2026-11-11.png); to rebuild it, `tools\acceptance\` |
| `tools\Test-Install.ps1` | ✅ installs from `dist\feed` with NetTopologySuite and VL.NetTopologySuite, and 3 of 3 help patches compile from the install. The nupkg was listed: all four bundled PROJ files are in `lib/net8.0`, SharpProj.dll at 7.0 MB |

## What is different from the siblings: SharpProj is bundled, not a dependency

PROJ comes through SharpProj (C++/CLI). The siblings take their libraries as NuGet dependencies;
this one cannot (measured 2026-11-11, inside vvvv 7.4):

- **`ijwhost.dll` must sit beside `SharpProj.dll`.** Neither SharpProj's packages nor vvvv ship it.
  Without it: `FileNotFoundException … SharpProj.dll. 找不到指定的模块` (negative-tested in vvvv).
  The csproj takes it from Microsoft's apphost pack by `PackageDownload` (MIT).
- **Build with `RuntimeIdentifier win-x64`**, src and tests both. Without it the output holds
  SharpProj's 5.7 MB reference stub, which cannot run, instead of the 7 MB real build.
- **`proj.db`** (EPSG database, from the `SharpProj` package) sits beside the assembly. PROJ
  finds it there with no `PROJ_DATA`.
- So all of them go into *our* `lib\net10.0` (`lib\net8.0` up to 0.0.2-alpha), and **no SharpProj type may appear on a pin.** Pins
  carry NTS `Geometry`, `int`, `double`, `string` and `bool`.

## The CRS catalogue for VL.NetTopologySuite (2026-11-12)

This package compiles against VL.NetTopologySuite. It is the first sibling with a C# reference to
it; the others reference only the upstream NTS. The reference serves one interface:
**ICrsCatalog**. ProjCrsCatalog implements it with Engine.Describe and strips PROJ's
" (with axis order normalized for visualization)" from names.

Initializer.cs registers the catalogue into **AppHost.Global's services**. It follows the
VL.IO.Redis pattern: [assembly: AssemblyInitializer(typeof(_VL_.PROJ.Initializer))], and the
_VL_ namespace keeps the class out of the NodeBrowser. The registry is the GLOBAL one because
GeometryEditor's window and the Geometry IOBox run in NTS's HDE app host, which never loads
VL.PROJ.

**Seen working in vvvv 7.4, 2026-11-12:**
- One tab ran HowTo Look up a CRS, a second ran a GeometryEditor probe with SRID 2263.
- The window's status bar said EPSG:2263 NAD83 / New York Long Island (ftUS) · US survey foot.
  2263 is not in NTS's own table, so that name can only have come from here.

Consequences:
- **The release depended on NTS 0.0.7-alpha being on nuget.org first.** It is, since 2026-11-14,
  and the local feed ..\vl-nettopologysuite\dist\feed is gone from NuGet.config; the restore was
  checked to come from nuget.org (signed).
  - VL.PROJ.vl and the nuspec both declare VL.NetTopologySuite 0.0.7-alpha.
- **VL.NetTopologySuite is referenced with ExcludeAssets="runtime".** vvvv loads it from that
  package, and dist must never contain VL.NetTopologySuite.dll.
- **The initializer is guarded.** A failure to register logs a warning and never takes the nodes down.
## Rules carried from the family that bite here

- **A static node runs 60 times a second.** PROJ objects are built once and cached (`Engine`),
  failures too, under one lock (PROJ is not thread-safe).
- **Coordinates are copied.** `Reproject` transforms a copy made by the target factory and never
  touches its input. That also makes the result's SRID survive later NTS operations.
- **x = east, always.** Every CRS is axis-normalised, so EPSG:4326 is lon/lat here.
- **The CRS travels on the geometry** (its SRID). It is never a node setting and never global.
  SRID 0 or -1 is refused, not guessed.
- **Never silent.** PROJ returns finite nonsense outside a CRS's area of use: latitude 89 to Web
  Mercator gives y = 30 million metres. So the message warns. Only infinity or NaN fails.
- **Tooltips are short** (`NodeDocsTests`, copied verbatim from the siblings); reasoning goes in
  `//` comments.
- **Commit, do not push.** The maintainer decides when anything reaches a remote.

## Commands

The tools are vl-geojson's, carried with their package names changed. `HelpPatchGen.ps1` is
VL.NetTopologySuite's. The launcher adds vl-nettopologysuite's `dist` and `deps`, because the help
patches use its nodes and drawn IOBoxes.

```powershell
# vvvv must be CLOSED for build/pack/compile - they refuse otherwise
dotnet test test\VL.PROJ.Tests\VL.PROJ.Tests.csproj
.\build.ps1                       # build + stage dist\ (our dll + the four bundled PROJ files + help)
.\tools\Test-VLPackage.ps1        # static package checks
.\tools\Test-VLPatch.ps1          # structural checks on every .vl and Help.xml
.\tools\Test-HelpFlags.ps1        # every node opens a help patch on F1 (read from the built dll)
.\pack.ps1                        # dist\feed\VL.PROJ.<version>.nupkg
.\tools\Compile-HelpPatches.ps1   # vvvvc on every help patch, then READS the generated C#
.\tools\Test-Install.ps1          # nuget install from dist\feed, then compile the INSTALLED help patches
.\tools\Open-HelpPatch.ps1 "Move" # open one in vvvv; pid in %TEMP%\vl-proj-vvvv.pid, close only that pid
```

Help patches are scaffolded once with `tools\HelpPatchGen.ps1`. After the GUI check the `.vl` is
the truth. The family's help style applies: a 20pt heading, short `<` notes, cells and not hubs
(VL.NetTopologySuite's `docs/HELP-PATCH-STYLE.md`).

## Layout

```
vl-proj/
├── VL.PROJ.vl / .nuspec   # the package; the nuspec ships the four bundled PROJ files
├── README.md              # also the nuget.org readme (packed to docs\)
├── THIRD-PARTY-NOTICES.md # SharpProj, PROJ and what it links in, EPSG, ijwhost: full texts
├── build.ps1, pack.ps1, Open-HelpPatch.cmd, tools/
├── help/VL.PROJ/          # 3 help patches + Help.xml
├── docs/DESIGN.md, docs/CRS-RESEARCH.md
├── src/VL.PROJ/
│   ├── ProjNodes.cs     # PROJ - Reproject, CRS (the public nodes)
│   ├── Engine.cs        # everything that touches PROJ: context, caches, lock, messages
│   ├── NtsBridge.cs     # TransformFilter: a PROJ transform over an NTS geometry's coordinates
│   ├── Wgs84.cs         # the SRID 4326 factory for Area Of Use
│   ├── ProjCrsCatalog.cs # VL.NetTopologySuite's ICrsCatalog, answered by Engine.Describe
│   ├── Initializer.cs   # [assembly: AssemblyInitializer]: registers the catalogue in AppHost.Global
│   └── AssemblyInfo.cs  # ImportAsIs
└── test/VL.PROJ.Tests/  # ReprojectTests, CrsTests, CatalogTests, NodeDocsTests
```
