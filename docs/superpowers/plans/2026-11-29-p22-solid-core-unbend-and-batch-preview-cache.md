# P22 Solid-Core (`ID = 0`) YBC & Assumed-Wall Unbend + Post-Batch Straight Preview Cache Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use brand-dev-kit:subagent-driven-development (recommended) or brand-dev-kit:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Enable immediate 3D centerline & analytical YBC extraction plus user-assigned wall-thickness (`Wall t > 0` hollow bore or `t = 0` solid rod) `+Z` unbending, `SE(3)` BOM promotion, and `Batch Unbend` export for solid-core (`ID = 0`) STEP parts/assemblies, while caching `+Z` straight previews during `Batch Unbend` for instant right-viewport rendering.

**Architecture:** Isolate outer-skin carrier extraction (`SolidCoreCarrierRecognizer`) and `+Z` solid straightening + analytical coaxial bore subtraction (`SolidCoreUnbender`) in `Tube.Cad` so all 337 existing hollow-tube verification invariants remain untouched. Propagate `AssumedWallOverrideDto[]` and `SinglePartAssumedWallMm` across Named Pipe IPC (`Tube.Contracts` / `Tube.Worker` / `Tube.Wpf`), preserving zero native/OCCT references in all `.NET Framework 4.8.1` (`x86` & `x64`) binaries, and populate a 5-tuple-aligned client-side batch preview cache in `TubePanelViewModel`.

**Tech Stack:** C#, `.NET 10.0-windows` (`win-x64` CAD worker + `Macad.Occt` / OCCT 7.9.1), `.NET Standard 2.0` (`Tube.Contracts`, `Tube.Domain`, `Tube.Transport`), `.NET Framework 4.8.1` (`x86` & `x64` WPF UI & hosts).

**Approved Design Spec:** [`docs/superpowers/specs/2026-11-29-p22-solid-core-unbend-and-batch-preview-cache-design.md`](../specs/2026-11-29-p22-solid-core-unbend-and-batch-preview-cache-design.md)

---

## File Structure & Responsibility Map

- **Create:**
  - `src/Tube.Cad/SolidCoreCarrierRecognizer.cs` — Recognizes single-skin (`InnerDiameterMm = 0`) `CarrierChain` strictly from convex outward-normal cylindrical/toroidal faces (`nMat · rad > 0`), immune to concave fishmouth saddle cuts and external side notches.
  - `src/Tube.Cad/SolidCoreUnbender.cs` — Partitions solid-core parts with single-wire planar disk caps, rigid-transforms straight segments (preserving end cuts, side notches, and straight-segment tabs) onto `+Z`, replaces bends with straight solid cylinders, sews into a watertight `+Z` solid bar, and when `t > 0` subtracts an analytical coaxial `+Z` bore (`R_in = OD/2 - t`) with coaxial notch-tangency protection (`±0.025 mm` guard).
- **Modify:**
  - `src/Tube.Cad/DatumResolver.cs` — 1-line single-segment (`n == 1`) reference-face fallback when `InnerFaceIndices.Count == 0`.
  - `src/Tube.Cad/CutEnvelopeBoundVerifier.cs` — 1-line single-segment (`n == 1`) reference-face fallback when `InnerFaceIndices.Count == 0`.
  - `src/Tube.Cad/ErrorBudgetLedger.cs` — 1-line single-segment (`n == 1`) reference-face fallback when `InnerFaceIndices.Count == 0`.
  - `src/Tube.Cad/TubeClassifier.cs` — Material-normal (`IsInwardMaterialNormal`) coaxial bore check in Stage 1 (`42.2 960` external notches no longer masquerade as inner bores) + full outer-skin `CarrierChain / Scope / Terminals / CanonicalDatumA` resolution on `SolidCoreTubeWarning` items + `ClassifyWithAssumedWall` promotion helper.
  - `src/Tube.Cad/AssemblyBomGrouper.cs` — Separate `IsSolidCoreOrigin` / `AssumedWallThicknessMm` in `MatchesCoarseInvariants` so promoted `ID = 0` twins (`26.7 1660` `×2`, `42.2 960` `×2`) group cleanly in `SE(3)` without mixing into genuine hollow CAD tubes.
  - `src/Tube.Contracts/AssemblyManifestDto.cs` — Add `AssumedWallOverrideDto`, plus `IsSolidCoreOrigin`, `HasAssumedWall`, `AssumedWallThicknessMm` on `AssemblySolidItemDto` & `AssemblyBomGroupDto`.
  - `src/Tube.Contracts/JobContracts.cs` — Add `AssumedWallOverrides` and `SinglePartAssumedWallMm` + validation on `JobRequest`.
  - `src/Tube.Contracts/BatchUnbendResultDto.cs` — Add `HasAssumedWall`, `AssumedWallThicknessMm`, `StraightPreviewPath`, `StraightPreviewSha256`, `Datum`, `CarrierSegments`, `YbcRows`, `ErrorBudgetStages`, `ReportPath`, `Limitations`.
  - `src/Tube.Cad/AssemblySessionCache.cs` — Add `ApplyAssumedWallOverridesAndRebuildBom` & `ResetAssumedWallOverridesAndRebuildBom` while retaining cold classifications for instant reset.
  - `src/Tube.Cad/CadInputSessionCache.cs` — Support solid-core (`ID = 0`) assembly & single-part entries via fallback from `ResolvePolicyAndCarrier` to `SolidCoreCarrierRecognizer.ResolvePolicyAndOuterCarrier`.
  - `src/Tube.Cad/StepRoundTripVerifier.cs` — Allow `PreviewDatum` on `SolidCoreTubeWarning` (outer-skin YBC + 3D preview), execute `SolidCoreUnbender` in `Execute` when `chain.InnerDiameterMm == 0` and an assumed wall (`t >= 0`) is supplied (throwing `SolidCoreTubeUnsupported` only when unassigned), and add `EnsureAssumedWallOverridesApplied`.
  - `src/Tube.Transport/YbcExportFormatter.cs` — Record `AssumedWallThicknessMm` / `SourceCoreMode` in `.CalYBC.json` and `[Assumed Wall t=...]` / `[Solid Rod ID=0]` note in `Assembly_CutList_BOM.csv`.
  - `src/Tube.Worker/JobCoordinator.cs` — Handle 1-part `ID = 0` STEP inspection/preview/unbend, propagate `AssumedWallOverrides` across `InspectAssembly` / `PreviewDatum` / `UnbendExport` / `BatchUnbendAssembly`, and write `preview-straight-batch-<solidIdx>.json` artifacts into `BatchUnbendItemResultDto`.
  - `src/Tube.Wpf/AssemblyItemViewItem.cs` — Display assumed-wall subtitle/badge cues (`[t=2 mm*]`, `Solid Rod`) and expose `IsSolidCoreOrigin` / `HasAssumedWall`.
  - `src/Tube.Wpf/TubePanelViewModel.cs` — Split `CanPreviewDatum` vs `CanUnbend`, add `AssumedWallText` / `ApplyAssumedWallToSelectedAsync` / `ApplyAssumedWallToAllWarningsAsync` / `ResetAssumedWallOverridesAsync`, enforce 5-tuple export alignment, and implement `_batchPreviewCache` for instant `+Z` right-viewport preview after `Batch Unbend` and across BOM tab switches.
  - `src/Tube.Wpf/TubePanel.xaml` & `src/Tube.Wpf/TubePanel.xaml.cs` — Add compact SOLIDWORKS Light `CAD Solid Core (ID = 0) — Wall t` assignment panel inside Card 2 (`1.5`, `2.0`, `3.0`, `Solid 0`, `Apply`, `Apply All ID=0`, `Reset`).
- **Test:**
  - `tests/Tube.Checks/AssemblyChecks.cs` — Add `P22` kernel & worker round-trip tests covering all 6 `ID = 0` solids of `tube_only.STEP` (`t = 2.0 mm`, `t = 3.0 mm`, `t = 0.0 mm`, notch tangency on `42.2 960`), `mix_type.STEP` `cang truoc` with 2 welded mounting tabs, and 1-part solid-core AP203 STEP.
  - `tests/Tube.ClientChecks/WpfPanelChecks.cs` — Add STA WPF tests for `ID = 0` immediate YBC preview (`CanPreviewDatum == true && CanUnbend == false`), `Apply to Selected`, `Apply to All ID=0`, `Reset`, 5-tuple invalidation, and instant right-viewport `StraightPreview` cache hit after `RunBatchUnbendAsync` and BOM switching.

---

### Task 1 (P22.1): Outer-Skin Solid-Core Carrier Recognition & Material-Normal Triage

**Files:**
- Create: `src/Tube.Cad/SolidCoreCarrierRecognizer.cs`
- Modify: `src/Tube.Cad/DatumResolver.cs`
- Modify: `src/Tube.Cad/CutEnvelopeBoundVerifier.cs`
- Modify: `src/Tube.Cad/ErrorBudgetLedger.cs`
- Modify: `src/Tube.Cad/TubeClassifier.cs`
- Test: `tests/Tube.Checks/AssemblyChecks.cs`

- [ ] **Step 1: Write failing kernel check in `tests/Tube.Checks/AssemblyChecks.cs`**
  Add `Carrier.SolidCoreOuterSkinYbcAndMaterialNormalTriage` asserting:
  1. On `tube_only.STEP`, all 6 non-hollow solids (`[0, 1]` `26.7 1660`, `[2, 3]` `42.2 960`, `[15]` `cang truoc`, `[16]` `can_sau`) classify as `SolidCoreTubeWarning` (`IsSolidCoreOrigin == true`) with resolved `CanonicalDatumA`, `DevelopedLengthMm` (`~1657.4 mm`, `960.0 mm`, etc.), and exact bend counts (`0`, `0`, `4`, `2`).
  2. On `mix_type.STEP`, `mix_type[34]` (`cang truoc` with 2 mounting tabs) resolves outer-skin `4`-bend YBC schedule cleanly, while all `116` `NonTube` parts remain `NonTube` (`0` false positives).

- [ ] **Step 2: Run check to confirm RED failure**
  Run: `dotnet test` / `Tube.Checks.exe --suite Carrier --case Carrier.SolidCoreOuterSkinYbcAndMaterialNormalTriage`
  Expected: FAIL (`42.2 960` was `PartialBoreTubeWarning` without `CanonicalDatumA`, and `SolidCoreCarrierRecognizer` does not exist yet).

- [ ] **Step 3: Implement `SolidCoreCarrierRecognizer` + 3 single-line guards + `TubeClassifier` material-normal check**
  - In `DatumResolver.cs:73`, `CutEnvelopeBoundVerifier.cs:28`, `ErrorBudgetLedger.cs:696`: replace `InnerFaceIndices[0]` with `InnerFaceIndices.Count > 0 ? InnerFaceIndices[0] : OuterFaceIndices[0]`.
  - Implement `SolidCoreCarrierRecognizer` using 3D `D1(uMid, vMid)` material normal `nMat · rad > 0` to select convex outward-normal cylindrical & toroidal patches matching candidate `OD`, build `CarrierRegions` & `CarrierInterfaces`, order the unique `SkinChain`, and return `CarrierChain(0.0, outerRadius, segments, interfaces, patches, payloadFaces)`.
  - Update `TubeClassifier.RunStage1` to record `IsInwardMaterialNormal` per cylindrical/toroidal face, require `(cOuter outward, cInner inward, inwardAreaShare >= 0.05)` for `HasHollowCandidate`, and resolve `SolidCoreCarrierRecognizer` + `ScopeValidator` + `DatumResolver` on `SolidCoreTubeWarning` candidates.

- [ ] **Step 4: Build & run `Carrier` suite to verify GREEN**
  Run: `dotnet build TubeWorks.sln -c Release && .\tests\Tube.Checks\bin\Release\net10.0-windows\win-x64\Tube.Checks.exe --suite Carrier`
  Expected: All `Carrier` cases PASS (`20/20`).

---

### Task 2 (P22.2): `SolidCoreUnbender` (`+Z` Straightening, Analytical Bore Subtraction & Notch Tangency Guard)

**Files:**
- Create: `src/Tube.Cad/SolidCoreUnbender.cs`
- Modify: `src/Tube.Cad/StepRoundTripVerifier.cs`
- Modify: `src/Tube.Cad/CadInputSessionCache.cs`
- Test: `tests/Tube.Checks/AssemblyChecks.cs`

- [ ] **Step 1: Write failing unbend & round-trip test in `tests/Tube.Checks/AssemblyChecks.cs`**
  Add `RoundTrip.SolidCoreAssumedWallAndSolidRodUnbend` testing:
  1. Unbending `tube_only[0]` (`26.7 1660`, fishmouth ends) with `t = 2.0 mm` → hollow `+Z` AP203 STEP (`OD = 26.7, ID = 22.7`, valid single solid, inner cylindrical face present).
  2. Unbending `tube_only[2]` (`42.2 960`, 4 external `2.0 mm`-deep notches at `R = 19.1 mm`) at **exact notch tangency `t = 2.0 mm`** (opens 4 clean through-slots, `SolidCount == 1`, `Valid == true`) AND at `t = 3.0 mm` (`R_in = 18.1 mm`, blind external notches preserved) AND at `t = 0.0 mm` (`SolidRod` mode).
  3. Unbending `tube_only[15]` (`cang truoc`, 4 bends) and `tube_only[16]` (`can_sau`, 2 bends) with `t = 2.0 mm`, plus `mix_type[34]` (`cang truoc` with 2 welded mounting tabs on straight segment) with `t = 2.0 mm`!
  4. Rejecting unassigned `ID = 0` unbend with `SolidCoreTubeUnsupported` and out-of-range `t = 15.0 mm` on `Ø26.7` with `InvalidAssumedWallThickness`.

- [ ] **Step 2: Run check to confirm RED failure**
  Run: `.\tests\Tube.Checks\bin\Release\net10.0-windows\win-x64\Tube.Checks.exe --suite RoundTrip --case RoundTrip.SolidCoreAssumedWallAndSolidRodUnbend`
  Expected: FAIL.

- [ ] **Step 3: Implement `SolidCoreUnbender` and integrate into `CadInputSessionCache` & `StepRoundTripVerifier`**
  - Implement `SolidCoreUnbender.UnbendAndHollow`:
    - Single-segment (`N == 1`): rigid-transform copy onto `+Z` via `RigidMatrix.Forward` + `PlanarTrimTransport.Preserve`.
    - Multi-segment (`N > 1`): build single-wire planar disk caps at `CarrierInterfaces`, assemble closed `Line` / `Arc` solids, transform `Line` solids onto `+Z`, build straight solid cylinders `BRepPrimAPI_MakeCylinder` for `Arc` segments, discard internal disk caps, and sew exterior faces via `BRepBuilderAPI_Sewing` + `BRepBuilderAPI_MakeSolid`.
    - If `assumedWallMm > 0`: validate `0.005 <= t/OD <= 0.45`, check coaxial `+Z` notch floors (`|R_face - R_in| <= 0.025 mm` → `R_cut = R_face + 0.03 mm`), cut coaxial cylinder `[Z_min - 5, Z_max + 5]` via `BRepAlgoAPI_Cut`, run `ShapeFix_Shape` / `PcurveNormalizer` if `!ExactValid`, and verify `Valid && SolidCount == 1 && VolumeMm3 > 0`.
    - Export AP203 STEP, re-import & measure Stage 5 round-trip bound, compute Stage 1 & Stage 3 bounds, and build `StraightPreview`.

- [ ] **Step 4: Build & run `RoundTrip` + `Validation` suites to verify GREEN**
  Run: `dotnet build TubeWorks.sln -c Release && .\tests\Tube.Checks\bin\Release\net10.0-windows\win-x64\Tube.Checks.exe --suite RoundTrip`
  Expected: PASS (`6/6` kernel `RoundTrip`).

---

### Task 3 (P22.3): IPC Contracts, `SE(3)` BOM Promotion, Worker Rollover & Batch Straight Preview Persistence

**Files:**
- Modify: `src/Tube.Contracts/AssemblyManifestDto.cs`
- Modify: `src/Tube.Contracts/JobContracts.cs`
- Modify: `src/Tube.Contracts/BatchUnbendResultDto.cs`
- Modify: `src/Tube.Cad/AssemblyBomGrouper.cs`
- Modify: `src/Tube.Cad/AssemblySessionCache.cs`
- Modify: `src/Tube.Transport/YbcExportFormatter.cs`
- Modify: `src/Tube.Worker/JobCoordinator.cs`
- Test: `tests/Tube.ClientChecks/RoundTripClientChecks.cs` (or `AssemblyChecks.cs` + `WpfPanelChecks.cs`)

- [ ] **Step 1: Add contract fields & write failing worker IPC test**
  Verify end-to-end `JobCoordinator` handling of:
  1. `PreviewDatum` on `SolidCoreTubeWarning` (`tube_only[15]` `cang truoc`) returning `YbcRows` (`4` bends) + `SourcePreview` while `Manifest` keeps `6 Warn` when `AssumedWallOverrides` is empty.
  2. Submitting `AssumedWallOverrides` (`t = 2.0 mm` for `[0, 1, 2, 3, 15, 16]`) promotes all 6 warnings into `BOM` (`19/19` tubes, `12` BOM groups, `0 Warn`), refreshes `preview-assembly-context.json`, and `BatchUnbendAssembly` exports all `12` BOM groups with `StraightPreviewPath` + `StraightPreviewSha256` + `YbcRows` populated on every `BatchUnbendItemResultDto` and `[Assumed Wall t=2.000mm]` in `Assembly_CutList_BOM.csv`!
  3. Opening a 1-solid `ID = 0` AP203 STEP via `InspectAssembly` -> `PreviewDatum` -> `UnbendExport` with `SinglePartAssumedWallMm = 2.0`.

- [ ] **Step 2: Implement IPC contracts, `AssemblySessionCache` wall overrides, `YbcExportFormatter` notes & `JobCoordinator` batch preview artifacts**
  - Persist `preview-straight-batch-<solidIdx>.json` via `job.Artifacts.WriteRawJson` in `JobCoordinator.BatchUnbendAssembly` and populate `BatchUnbendItemResultDto` preview/YBC/budget fields.
  - Handle 1-part `ID = 0` fallback in `JobCoordinator.InspectAssembly` so single-body solid-core STEP files load cleanly with `IsSolidCoreOrigin = true` instead of failing `CarrierNotFound`.

- [ ] **Step 3: Build & run `RoundTrip` client checks across `net10`, `net481-x86`, `net481-x64`**
  Expected: PASS.

---

### Task 4 (P22.4): `.NET Framework 4.8.1` WPF Wall `t` Assignment UI & Post-Batch Straight Preview Cache

**Files:**
- Modify: `src/Tube.Wpf/AssemblyItemViewItem.cs`
- Modify: `src/Tube.Wpf/TubePanelViewModel.cs`
- Modify: `src/Tube.Wpf/TubePanel.xaml`
- Modify: `src/Tube.Wpf/TubePanel.xaml.cs`
- Test: `tests/Tube.ClientChecks/WpfPanelChecks.cs`

- [ ] **Step 1: Write failing STA WPF check in `tests/Tube.ClientChecks/WpfPanelChecks.cs`**
  Add `Wpf.SolidCoreWallAssignmentAndPostBatchStraightPreviewCache` verifying:
  1. Selecting `SolidCoreTubeWarning` (`[3] SolidBumper`) enables `CanPreviewDatum == true`, populates `SourcePreview` & `YbcRows`, keeps `CanUnbend == false` & `CertificationBadgeText` containing `"WARNING"`, and shows the Solid-Core Wall `t` panel.
  2. Calling `ApplyAssumedWallToSelectedAsync(2.0)` promotes `[3]` to `BentTube` (`HasAssumedWall == true`, `WallThicknessMm == 2.0`, `CanUnbend == true`), switches Explorer filter from `⚠ Warn` to `BOM`, and updates badge/subtitle (`t=2 mm*`).
  3. Calling `ResetAssumedWallOverridesAsync()` restores `[3]` back to `⚠ Warn` and invalidates any stale export.
  4. Calling `ApplyAssumedWallToAllWarningsAsync(2.0)` promotes all `ID = 0` warnings and survives cold worker rollover (`SimulateColdWorkerRolloverOnNextSubmit`).
  5. Running `RunBatchUnbendAsync` immediately populates `StraightPreview`, `HasAlignedStraightPreview == true`, and `CanExportStep == true` on the active BOM item **AND** switching `SelectAssemblySolidAsync` between `BOM-01` (`[0]`), its twin member (`[1]`), and `BOM-02` (`[2]`) instantaneously updates `StraightPreview` on the right viewport with `0` extra `UnbendExport` submissions, whereas changing `StartEndId` or `AngularOffsetDegrees` invalidates the cached straight preview cleanly!

- [ ] **Step 2: Implement ViewModel logic, `_batchPreviewCache`, and Card 2 XAML UI**
  - Maintain `0` native/OCCT references in `Tube.Wpf`.
  - Add clean SOLIDWORKS Light `SolidCoreWallCard` inside Card 2 (`Visibility="{Binding ShowSolidCoreWallPanel, Converter={StaticResource BoolToVis}}"`), with `AssumedWallText` box, quick presets (`1.5`, `2.0`, `3.0`, `Solid 0`), `Apply`, `Apply All ID=0`, and `Reset` buttons.

- [ ] **Step 3: Run full Build, Check (`-Suite All`), Package, PEReader `net481` audit & live launch**
  Run:
  - `powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Build.ps1 -Configuration Release`
  - `powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Check.ps1 -Suite All -Configuration Release`
  - `powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Package.ps1 -Configuration Release`
  Expected: `0 Warning(s), 0 Error(s)`, `Exit 0` across all suites, `0` forbidden native/OCCT refs in `net481`, update `PROJECT_STATUS.md` & `docs/PROJECT_STATUS.md`, and relaunch `Tube.Standalone.exe` for user verification.
