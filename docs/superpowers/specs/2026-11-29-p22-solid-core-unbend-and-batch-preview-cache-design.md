# P22 Design Specification — Solid-Core (`ID = 0`) YBC & Assumed-Wall Unbend + Post-Batch Straight Preview Cache

**Date:** 2026-11-29  
**Baseline:** `main` (`4ef6d1d`, tag `v1.1-p21`, `Check.ps1 -Suite All` `337/337` pass, Exit 0)  
**Status:** Approved in Brainstorming — Ready for User Spec Review & Implementation Plan

---

## 1. Problem Statement & Goals

Real-world SOLIDWORKS weldment and chassis STEP assemblies (such as `docs/step_files/tube_only.STEP` and `docs/step_files/mix_type.STEP`) frequently contain tubular members modeled as **solid-core sweeps or extrusions (`ID = 0`, missing inner bore)** because the CAD author omitted *Thin Feature* or extruded a single outer circle:
- `26.7 1660-1` & `-2`: straight `Ø26.7 mm` solid bars with fishmouth end cuts (`5` faces, `0` inner faces).
- `cang truoc-1`: 4-bend `Ø26.7 mm` swept solid rod (`32` faces in `tube_only.STEP`; `52` faces in `mix_type.STEP` with 2 welded mounting tabs on a straight segment).
- `can_sau-1`: 2-bend `Ø27.2 mm` swept solid rod (`16` faces, `0` inner faces).
- `42.2 960-1` & `-2`: straight `Ø42.2 × 960 mm` solid bars (`FACE_OUTER_BOUND` only on both endcaps) with four `2.0 mm`-deep external saddle notches (`R = 19.1 mm`, outward normal `.T.`) milled into the side skin.

In `v1.1-p21`, all 6 parts are quarantined in `⚠ Warn (6)` without YBC preview or unbend support, and running **`▶ Batch Unbend`** exports files to disk without populating the right-hand `+Z` straight viewport preview cache.

### P22 Goals
1. **Immediate Outer-Skin YBC & 3D Datum Preview for `ID = 0` Parts:** Selecting any recognized solid-core tube (`ID = 0`) immediately resolves its outer-skin `CarrierChain`, 3D centerline, `Markers A/B`, bend callouts `B1..Bn`, `Feed Y / Bend B` segment picking, and exact **YBC Bending Table** without requiring wall thickness `t` upfront.
2. **Assumed Wall Thickness `t` (`ID = OD - 2t`) & Solid-Rod (`t = 0`) Unbend:** Allow engineers to assign `Wall t > 0` (`0.005 <= t/OD <= 0.45`) or explicit `Solid Rod (t = 0)` per solid or across all `ID = 0` warnings in one click (`Apply to All ID=0`), unbending onto `+Z` and subtracting an analytical coaxial `+Z` bore (`R_in = OD/2 - t`) when `t > 0`, promoting valid items into right-handed `SE(3)` BOM groups and **`▶ Batch Unbend`** with explicit `[Assumed Wall t=...]` traceability.
3. **Instant Straight Preview Cache After `Batch Unbend`:** Running **`▶ Batch Unbend`** automatically caches the `+Z` `StraightPreview`, `YbcRows`, `ErrorBudgetStages`, and `JobPreparationPackage` metadata per BOM group so the currently selected tube immediately displays in the right viewport and clicking between BOM items renders their straight `+Z` output instantaneously (`0 ms` worker round-trip) while inputs remain aligned.

---

## 2. Architecture & Component Boundaries

To preserve 100% of the existing 337 hollow-tube verification guarantees (`RegionPartitioner`, `PartitionVerifier`, `TubeUnbender`, `UnbendVerifier`, `SolidAssembler`), P22 isolates solid-core geometry operations into two dedicated `Tube.Cad` modules and keeps `.NET Framework 4.8.1` (`x86` & `x64`) hosts at **zero native/OCCT references**.

### 2.1. Material-Normal Coaxial Discrimination in `TubeClassifier` (`src/Tube.Cad/TubeClassifier.cs`)
- **Inward Bore Normal Check:** On a `TopoDS_Face` backed by `Geom_CylindricalSurface`, the parametric normal points radially outward from the cylinder axis; accounting for `TopAbs_Orientation.REVERSED`, a true inner bore face has **inward material normal** (pointing toward the cylinder axis), whereas an external saddle notch floor (like `R = 19.1 mm` on `42.2 960`) has **outward material normal**.
- `RunStage1` records `IsInwardMaterialNormal` on each `CylinderFaceObs` and `TorusFaceObs`. A candidate `(rOut, rIn)` pair in Stage 1 requires `cOuter` to have outward normal, `cInner` to have inward normal, AND the inward `rIn` faces alone to contribute `>= 5%` of `TotalAreaMm2` (preventing tiny cross-holes from faking a coaxial bore).
- Solids with `HasHollowCandidate == false` whose dominant outer cylindrical+toroidal skin (`IsInwardMaterialNormal == false`) satisfies `SolidCoreCarrierRecognizer.TryRecognizeOuterSkin` are classified as `TubeCategories.SolidCoreTubeWarning` with exact `OuterDiameterMm`, `BendCount`, `DevelopedLengthMm`, `TriagePolicy`, `CarrierChain`, `Topology`, `Scope`, `Terminals`, and `CanonicalDatumA` already populated!
- If a solid-core carrier has attached features on a straight segment clear of bend interfaces (such as `mix_type[34]` `cang truoc` with 2 mounting tabs where `RadialExcessMm > max(0.25, 0.02 * OD)`), `TubeClassifier` still retains its valid `Scope` / `Terminals` / `CanonicalDatumA` and classifies it as `SolidCoreTubeWarning` with note indicating attached straight-segment mounting tabs so both YBC preview and `Wall t` unbend work seamlessly (while features touching bend interfaces fail `ScopeValidator` cleanly and remain non-unbendable `PartialBoreTubeWarning` / `NonTube`).

### 2.2. `SolidCoreCarrierRecognizer` (`src/Tube.Cad/SolidCoreCarrierRecognizer.cs`)
- Operates on `PreextractedCarrierData` + `NumericalPolicy` inside `CadSession.Run`.
- Filters `CarrierObservation` patches to outward-normal cylindrical/toroidal faces matching the candidate `outerRadiusMm` (`±policy.RecognizeLinearMm`), builds `CarrierRegions` and `CarrierInterfaces` on that outer skin, and extracts the unique connected `SkinChain` (`Nodes`, `Rings`, `Radius = outerRadiusMm`).
- Constructs a standard `CarrierChain(innerRadius: 0.0, outerRadius: outerRadiusMm, segments, interfaces, patches, payloadFaces)` where `InnerFaceIndices` and `InnerEdgeIndices` are empty (`Array.Empty<int>()`).
- **Single-Segment Origin Fallback:** Updates the 3 single-line (`n == 1`) reference-face lookups in `DatumResolver.cs:73`, `CutEnvelopeBoundVerifier.cs:28`, and `ErrorBudgetLedger.cs:696` from `InnerFaceIndices[0]` to `InnerFaceIndices.Count > 0 ? InnerFaceIndices[0] : OuterFaceIndices[0]`. With this 1-line guard, `ScopeValidator.ValidateCore`, `DatumResolver.ResolveTerminals`, `DatumResolver.ResolveFromTerminals`, `CutEnvelopeBoundVerifier`, and `YbcAnalyzer.BuildRowDtos` work **natively and unmodified** on `InnerDiameterMm == 0` chains!

### 2.3. `SolidCoreUnbender` (`src/Tube.Cad/SolidCoreUnbender.cs`)
Executes inside `CadSession.Run` for inputs with `chain.InnerDiameterMm == 0`:
1. **Solid-Core Partition & Straightening onto `+Z`:**
   - At each `CarrierInterface` `i`, builds a single-wire planar disk cap face (`BRepBuilderAPI_MakeFace(plane, outerWire, true)`) from the exact copied `OuterEdgeIndices`.
   - Assembles each segment `s` into a closed `PartitionRegion` solid (`Line` segments retain all owned exterior + payload faces and end cuts, rigidly transformed onto `+Z` via `RigidMatrix.Forward` + `PlanarTrimTransport.Preserve`; `Arc` segments are replaced by exact straight solid cylinders `BRepPrimAPI_MakeCylinder(Ax2((0,0,z0), +Z), OD/2, Larc)`).
   - Removes paired internal disk caps (`2 * (N - 1)` caps) and sews all exterior faces via `BRepBuilderAPI_Sewing` + `BRepBuilderAPI_MakeSolid` (or direct `BRepBuilderAPI_Transform` when `N == 1` straight bar!) to produce a closed, watertight **unbent solid bar along `+Z` (`Z ∈ [0, L_dev]`)**.
2. **Coaxial `+Z` Bore Subtraction (`AssumedWallThicknessMm = t`):**
   - **Mode `t == 0` (`SolidRod`):** Keeps the unbent solid bar along `+Z` (`EffectiveInnerDiameterMm = 0`).
   - **Mode `t > 0` (`AssumedHollowTube`):** Validates `0.005 <= t / OD <= 0.45` (`R_in = 0.5 * OD - t`).
   - **Coaxial Notch Tangency Guard:** Scans cylindrical faces of the unbent `+Z` solid whose axis is coaxial with `+Z` (`perpDist <= 0.05 mm`, `angle <= 0.5°`). If any external notch floor has `|R_face - R_in| <= 0.025 mm` (such as `42.2 960` with `R_notch = 19.1 mm` at `t = 2.0 mm`), adjusts the bore cut radius by `+0.03 mm` (`R_cut = R_face + 0.03 mm`, still within `0.03 mm` of nominal assumed `R_in` and recorded in `Limitations`) so `BRepAlgoAPI_Cut` cleanly opens the saddle slot instead of leaving a zero-thickness tangent membrane.
   - Constructs an analytical coaxial cylinder along `+Z` spanning `[Z_min - 5.0, Z_max + 5.0]` with radius `R_cut` and executes `BRepAlgoAPI_Cut(unbentSolidBar, boreCylinder)`.
   - Normalizes resulting B-rep pcurves/tolerances (`ShapeFix_Shape` / `PcurveNormalizer` lightweight pass if needed) and verifies `SolidInspector.Inspect` (`Valid == true && SolidCount == 1 && VolumeMm3 > 0`). If `SolidCount != 1` (e.g., an excessively thin `t` severed a notched bar into multiple disconnected pieces), throws `CadException("InvalidAssumedWallThickness", ...)`.
3. **Export, Round-Trip & Honest Certification:**
   - Exports classic AP203 `.step` via `StepGateway.Export`, re-imports to verify `Valid == true && SolidCount == 1` and Stage 5 directional round-trip bound `StepRoundTripVerifier.MeasureRoundTripBoundMm`, and builds `StraightPreview` (with Sutherland–Hodgman/face-owner segment indices so `Feed Y` / `Bend B` highlighting works identically on both viewports!).
   - Sets honest `State = JobState.Unverified` with:
     - `CertificationStatus = t > 0 ? "AssumedWallSolidCore_Unverified" : "SolidRodUnbend_Unverified"`
     - `ComposedErrorUpperBoundMm = null` (since inner wall `ID = OD - 2t` is user-assumed rather than present in source CAD, Stages 1 & 3 report verified outer-skin/datum bounds, Stage 5 reports verified STEP round-trip bound, and Stage 4 records `"SyntheticInnerBoreFromAssumedWall"`).
     - `Limitations` includes `"SolidCoreCadInput_MissingInnerBore"` and `t > 0 ? FormattableString.Invariant($"AssumedWallThicknessMm_{t:0.###}") : "SolidRodZeroBoreMode"`.

---

## 3. IPC Contracts, Session Caching & BOM Promotion

### 3.1. Contract Extensions (`Tube.Contracts`)
All additions are optional `[DataMember]` properties preserving wire compatibility:
- **`AssumedWallOverrideDto`** (new `[DataContract]` in `AssemblyManifestDto.cs`):
  - `int SolidIndex`
  - `double WallThicknessMm` (`0.0` = explicit Solid Rod mode; `> 0.0` = assumed hollow wall thickness in mm)
- **`JobRequest`**:
  - `AssumedWallOverrideDto[] AssumedWallOverrides` (propagated on every assembly request so cold worker rollovers re-apply all user wall overrides deterministically, just like `ForceOverrideSolidIndices`)
  - `double? SinglePartAssumedWallMm` (used when opening a single-body `ID = 0` STEP file)
- **`AssemblySolidItemDto` & `AssemblyBomGroupDto`**:
  - `bool IsSolidCoreOrigin` (`true` if raw CAD solid had `ID = 0`)
  - `bool HasAssumedWall` (`true` once user applied `WallThicknessMm >= 0`)
  - `double? AssumedWallThicknessMm`
- **`BatchUnbendItemResultDto`**:
  - `bool HasAssumedWall`
  - `double? AssumedWallThicknessMm`
  - `string StraightPreviewPath`, `string StraightPreviewSha256`
  - `DatumSummaryDto Datum`
  - `CarrierSegmentSummary[] CarrierSegments`
  - `YbcRowDto[] YbcRows`
  - `ErrorBudgetStageDto[] ErrorBudgetStages`
  - `string CertificationStatus`
  - `string ReportPath`
  - `string[] Limitations`

### 3.2. BOM Promotion & `AssemblySessionCache` Behavior
- Raw `InspectAssembly` (with empty `AssumedWallOverrides`):
  - All 6 `ID = 0` parts in `tube_only.STEP` and `mix_type.STEP` remain in `⚠ Warn (6)` (`Category = "SolidCoreTubeWarning"`, `IsSolidCoreOrigin = true`, `HasAssumedWall = false`) — **preserving 100% of existing P21 default triage tests**!
  - However, clicking any `SolidCoreTubeWarning` item in `⚠ Warn` now **allows `PreviewDatum`** immediately (`CanPreviewDatum == true` for `IsSolidCoreOrigin` items with valid outer-skin carrier!), displaying the tube in crisp blue on the left viewport with `Markers A/B`, `B1..Bn`, and full **YBC** schedule (`OD 26.70 mm • Solid Core (ID=0)`).
- Applying `AssumedWallOverride(solidIndex, wallMm)` (`ApplyAssumedWallOverridesAndRebuildBom` on `CachedAssemblyEntry`):
  - Validates `wallMm == 0.0 || (wallMm / OD >= 0.005 && wallMm / OD <= 0.45)`.
  - Updates `Classifications[solidIndex]`:
    - `Category = bendCount > 0 ? "BentTube" : "StraightTube"`
    - `WallThicknessMm = wallMm`, `InnerDiameterMm = Math.Max(0.0, OD - 2.0 * wallMm)`
    - `HasAssumedWall = true`, `AssumedWallThicknessMm = wallMm`
    - Invalidates `BaseContextMesh` so promoted parts upgrade from pale Ghost mesh to selectable blue tube mesh!
  - Re-runs `AssemblyBomGrouper.GroupHollowTubes` (`MatchesCoarseInvariants` also checks `a.IsSolidCoreOrigin == b.IsSolidCoreOrigin` so assumed-wall bars group with their `SE(3)` twins — e.g. `26.7 1660` `×2` and `42.2 960` `×2` — while never merging with a genuine hollow CAD part).
  - Removing/resetting the override restores the original cold `SolidCoreTubeWarning` classification and rebuilds BOM cleanly.

### 3.3. Traceability in Exported Files (`YbcExportFormatter`)
- When `HasAssumedWall == true`:
  - `.CalYBC.json`: includes `"AssumedWallThicknessMm": <t>` and `"SourceCoreMode": "SolidCoreAssumedWall"` (or `"SolidRod"` when `t == 0`).
  - `Assembly_CutList_BOM.csv`: appends `[Assumed Wall t=<t>mm]` (or `[Solid Rod ID=0]`) in the `Status / Notes` column so shop-floor operators have unmistakable visibility.

---

## 4. WPF UI & Post-Batch Straight Preview Cache (`Tube.Wpf`)

### 4.1. Solid-Core Wall Assignment Bar & `CanPreviewDatum` vs `CanUnbend` Split (`TubePanel.xaml` & `TubePanelViewModel.cs`)
- **Command Enablement Contract:**
  - `CanPreviewDatum`: `true` for hollow tubes AND for `SolidCoreTubeWarning` items (`IsSolidCoreOrigin == true`), enabling immediate 3D centerline, `Start End A/B` swap, clocking offset preview, and YBC table export even before `Wall t` is assigned (`CertificationBadgeText` displays `"SOLID-CORE CAD WARNING (ID = 0) — YBC READY, ASSIGN WALL t TO UNBEND"`).
  - `CanUnbend`: `true` only when the item is a genuine hollow tube, promoted via `ForceInspectAsTube`, OR has an explicit `AssumedWallOverride` applied (`HasAssumedWall == true` in assembly mode or `SinglePartAssumedWallMm.HasValue` in 1-part mode). Right-clicking `"Force Inspect as Tube"` on an unassigned `ID = 0` rod continues to reject with `SolidCoreTubeUnsupported` and guides the user to enter `Wall t`.
- Visible whenever `IsSolidCoreSelected` is true OR (`IsAssemblyMode && SolidCoreCandidateCount > 0` on the `⚠ Warn` tab):
  - Compact SOLIDWORKS Light sub-panel inside Card `2. DATUM & CLOCKING` (right above `Start End A/B`, so it works identically for both 1-part `ID = 0` STEP files and multi-body assemblies!):
    - Header badge: `⚠ CAD Solid Core (ID = 0) — Assign Wall t for Unbend`
    - `Wall t (mm)` `TextBox` (default `"2.0"`) + preset buttons (`1.5`, `2.0`, `3.0`, `Solid (0)`)
    - Action buttons:
      - **`Apply to Selected`** (applies `t` to current solid; enables `▶ Unbend & Verify AP203` and promotes into `BOM`)
      - **`Apply to All ID=0 (N)`** (shown in Assembly mode when `N > 0` unassigned/solid-core items exist; promotes all valid `ID = 0` bars at once)
      - **`Reset ID=0`** (clears assumed-wall overrides back to `⚠ Warn`)

### 4.2. Post-Batch Straight Preview Cache (`TubePanelViewModel.cs` & `JobCoordinator.cs`)
- During `JobCoordinator.BatchUnbendAssembly`:
  - Calls `StepRoundTripVerifier.Execute(..., skipSourcePreview: true)` (already produces `exec.StraightPreview` in memory!).
  - Persists `preview-straight-batch-<solidIdx>.json` into the session `jobDirectory` via `JobArtifacts` and populates `StraightPreviewPath`, `StraightPreviewSha256`, `Datum`, `CarrierSegments`, `YbcRows`, `ErrorBudgetStages`, `CertificationStatus`, `ReportPath`, and `Limitations` on each `BatchUnbendItemResultDto`.
- In `TubePanelViewModel.RunBatchUnbendCoreAsync`:
  - Stores a session dictionary `_batchUnbendCache` keyed by `BatchCacheKey(InputSha256, BomGroupId, SolidIndex, EffectiveWallKey, StartEndId, AngularOffsetDegrees)`.
  - For every succeeded `BatchUnbendItemResultDto`, indexes both its `RepresentativeSolidIndex` and its `BomGroupId` (so clicking **either** the BOM representative in the `BOM` tab **or** any identical member in `Tubes` with the same `StartEndId` & `Offset` resolves the cached straight `+Z` artifact!).
  - Immediately after `Batch Unbend` finishes:
    - If the currently selected assembly item matches a succeeded batch result (and user hasn't changed `StartEndId` / `AngularOffset` mid-run), loads its `StraightPreview`, `BudgetStages`, `CertificationBadgeText`, and `_latestPackage` immediately so the right viewport displays the unbent `+Z` tube right away (`Export Ready`, `Save Straight STEP...` enabled)!
  - In `SelectAssemblySolidAsync(int solidIndex)`:
    - After updating `SourcePreview` & `YbcRows` for the newly selected solid, checks `_batchUnbendCache` for `(InputSha256, solidIndex or BomGroupId, EffectiveWall, StartEndId, AngularOffsetDegrees)`:
      - **Cache Hit:** Loads `StraightPreview` + `_latestPackage` + `ErrorBudgetStages` immediately onto the right viewport without re-running `UnbendExport`!
      - **Cache Miss (or user changed `StartEnd` / `ClockingOffset` / `Wall t`):** Clears `StraightPreview` cleanly under the 5-tuple `(InputSha256, SolidIndex, EffectiveWall, StartEndId, AngularOffsetDegrees)` alignment guard.

---

## 5. Error Handling & Verification Matrix

- **Error Codes:**
  - `SolidCoreTubeUnsupported`: thrown by `UnbendExport` only when an `ID = 0` solid is unbent **without** an explicit `AssumedWallOverride` (`null`), preserving safety against silent wall invention.
  - `InvalidAssumedWallThickness`: thrown when `t < 0`, `0 < t/OD < 0.005`, `t/OD > 0.45`, or when `BRepAlgoAPI_Cut` severs a notched solid into `!= 1` valid solid.
- **Automated Verification (`Tube.Checks` & `Tube.ClientChecks`):**
  1. **All 337 existing checks remain 100% green** (default `InspectAssembly` on `tube_only.STEP` still reports `13 Tubes (8 BOM) + 6 Warn`, `mix_type.STEP` `25 Tubes (10 BOM) + 6 Warn + 116 Ghost`).
  2. **`tube_only.STEP` 6/6 Solid-Core Rescue & Unbend:**
     - `PreviewDatum` without `t` succeeds on all 6 warning solids (`26.7 1660` `×2`, `42.2 960` `×2`, `cang truoc` 4 bends, `can_sau` 2 bends) with exact YBC schedules (`0` / `4` / `2` bends).
     - Applying `t = 2.0 mm` to all 6 promotes `19/19` solids in `tube_only.STEP` (`0 Warn`, `12` `SE(3)` BOM groups: `26.7 1660` merges `Qty = 2`, `42.2 960` merges `Qty = 2`), and **all 4 new BOM groups unbend + bore-cut + AP203 round-trip cleanly** (including `42.2 960` at exact notch tangency `t = 2.0 mm` AND at `t = 3.0 mm`, plus `t = 0.0 mm` Solid Rod mode!).
  3. **`mix_type.STEP` Attached-Tab Solid-Core (`cang truoc` `#111593`):**
     - Verifies `PreviewDatum` YBC extraction and `t = 2.0 mm` `+Z` unbend + bore cut preserving both welded mounting tabs on the straight segment!
  4. **Single-Part `ID = 0` STEP File:**
     - Verifies opening a 1-solid AP203 swept solid rod (`ID = 0`) previews YBC immediately, blocks unbend until `SinglePartAssumedWallMm` is set, and exports hollow `+Z` AP203 STEP once `t = 2.0 mm` is set.
  5. **WPF STA UI & Post-Batch Straight Preview Cache:**
     - Verifies `Apply to Selected`, `Apply to All ID=0`, `Reset ID=0`, 5-tuple export alignment invalidation on `Wall t` change, and instant right-viewport `StraightPreview` population both immediately after `RunBatchUnbendAsync` and when switching across BOM items without extra worker jobs!
