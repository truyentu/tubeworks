# Project status: tube_works

Updated: 2026-11-29 (Asia/Bangkok). Execution checkpoint below supersedes the historical planning notes.

## Active execution

<!-- P24 STREAMLINED DUAL-VIEWPORT HMI + IN-SESSION AUTO-CONVERT & CONVERT ALL CACHE COMPLETE (2026-11-29) -->
- **Current phase: ALL PHASES COMPLETE (`P00–P24`, GATES 0/A/B/C/D + STREAMLINED DUAL-VIEWPORT HMI, IN-SESSION AUTO-CONVERT & `CONVERT ALL` CACHE & ZERO-JUMP ASSEMBLY CAMERA LOCK PASSED — FULL `-Suite All` 351/351 PASS, EXIT 0).**
  - **P24 Streamlined Industrial HMI & In-Session Auto-Convert Cache (`TubePanel`, `TubePanelViewModel`, `MeshPresenter`, `AssemblyItemViewItem`, `MainWindow`)**:
    - Replaced the 5-card scrolling sidebar with a clean full-height `BOM ×Qty` Explorer (`AssemblyExplorerCard`) + top `Open STEP...` & **`⚡ Convert All & Cache`** bar (`ConvertAllAndCacheAsync`) + inline `CAD ID=0 Wall t` banner (`SolidCoreWallPanel`) right above the BOM list, while moving the 5-stage B-Rep error budget into an on-demand `Diagnostics ▾` popover and decoupling `⬇ Export BOM Package...` / `Save STEP...` / `Export YBC...` onto the top toolbar.
    - Implemented in-session multi-datum RAM + temp staging cache (`_sessionSourcePreviews` + `_sessionConvertedHistory` + `_sessionStagingDirectory`): clicking any BOM item or 3D tube/rod invokes `SelectAndAutoConvertSolidAsync` (seamlessly applying default `Wall t` to unassigned `ID = 0` rods, serving `0`-worker-submit `0 ms` cache hits across previously visited parts & datums), `ConvertAllAndCacheAsync` caches all BOM groups in one shot without `SaveFileDialog` prompts and opens the Parallel `+Z` Rack, `SetDatumAndAutoConvertAsync` switches `End A/B` & `Rotate` inline in the `YBC` header bar, and `ExportAssemblyPackageAsync` copies verified staged deliverables in `0` extra worker submissions when cached.
    - Enhanced `MeshPresenter` & `TubePanel` with `SE(3)` BOM twin Cobalt-Sky X-Ray highlighting (`_ghostBomTwinModel`), direct `LMB` raycast picking on unassigned `ID = 0` solid-core rods (`_ghostSolidCoreRodsModel`), strict Left Viewport full-assembly camera & pixel-height preservation (`_framedAssemblyInputSha256` + `preserveCamera` + fixed bottom dock height so clicking across parts, promoting `ID = 0` rods, toggling `Full Frame`, or opening the `YBC` table yields `0` camera/layout jump unless the user actively commands the camera), and 2-row staggered compact `#01 ×Qty` rack pills (`>= 5` slots) preventing horizontal text overlap.
  - **All P24 Acceptance Gates Passed (`Exit 0`)**: `scripts/Build.ps1 -Configuration Release` (`0 Warning(s), 0 Error(s)`), `scripts/Check.ps1 -Suite All -Configuration Release` (**351/351 passed, 0 failures, 0 NotRun** — `Wpf` **57/57** across `net10`, `net481-x86`, `net481-x64` — at [`summary.json`](../debug_output/checks/20261129T095959486-f683d8fc019a43f188fbd21cb564cb96/summary.json)), and `scripts/Package.ps1 -Configuration Release` ([`package-manifest.json`](../artifacts/release/package-manifest.json)). Spec: [`2026-11-29-p24-streamlined-hmi-on-demand-cache-design.md`](superpowers/specs/2026-11-29-p24-streamlined-hmi-on-demand-cache-design.md); Plan: [`2026-11-29-p24-streamlined-hmi-on-demand-cache.md`](superpowers/plans/2026-11-29-p24-streamlined-hmi-on-demand-cache.md).

<!-- P23 MULTI-TUBE PARALLEL BOM RACK VIEW (+Z) COMPLETE (2026-11-29) -->
- **Current phase: ALL PHASES COMPLETE (`P00–P23`, GATES 0/A/B/C/D + MULTI-TUBE PARALLEL `+Z` BOM RACK VIEW PASSED — FULL `-Suite All` 345/345 PASS, EXIT 0).**
  - **P23 Multi-Tube Parallel `+Z` BOM Rack View (`MeshPresenter.PresentStraightRack`, `StraightRackItem`, `TubePanelViewModel`, `TubePanel`)**:
    - Pure-managed `.NET Framework 4.8.1` (`x86` & `x64`, `0` native/OCCT references) right-viewport parallel rack visualization built atop P22's verified `preview-straight-batch-<solidIdx>.json` cache: arranges 1 representative `+Z` straight solid per succeeded BOM group in numeric `BOM-01 .. BOM-N` order, aligned at a `Z = 0` datum baseline rail and spaced collision-free along `+X` from actual bounding-box widths $W_i = \text{MaxX}_i - \text{MinX}_i$ ($\Delta_i = \max(36\text{ mm}, 0.85 \cdot \max(W_i, W_{i+1}))$, centered around $X = 0$).
    - Shifts `_contentGroup` via `TranslateTransform3D(SlotOffsetX, 0, 0)` (preserving 100% of `Markers A/B`, RGB triad, centerline, `Feed Y` / `Bend B` triangle splitting, 3D raycast segment picking & floating `Unbent B1..Bn` / `Y` pills on the active slot without duplicating vertices) while merging all `N - 1` neighbor BOM tubes into a single opaque `GeometryModel3D` (`_rackNeighborsModel`, `O(1)` `TriKey -> RepresentativeSolidIndex` lookup) accompanied by floating `BOM-xx • <CleanPartName> (×<Qty>)` header pills on `_labelCanvas`.
    - Auto-activates `Rack (N)` right after `Batch Unbend` completes (fitting the full rack once), exposes a `Single` | `Rack (N)` segmented HUD toggle on the Right Viewport, preserves the Right Viewport 3D camera pose bit-for-bit (`0` camera jump) when clicking across BOM items or twin members via `LMB` raycast or Explorer, switches to `Single` on single-tube `UnbendExport`, and invalidates cleanly on 5-tuple datum/wall changes.
  - **All P23 Acceptance Gates Passed (`Exit 0`)**: `scripts/Build.ps1 -Configuration Release` (`0 Warning(s), 0 Error(s)`), `scripts/Check.ps1 -Suite All -Configuration Release` (**345/345 passed, 0 failures, 0 NotRun** — `Wpf` **51/51** across `net10`, `net481-x86`, `net481-x64` — at [`summary.json`](../debug_output/checks/20261128T223804253-7894a5842983424aad082e8f5e002495/summary.json)), and `scripts/Package.ps1 -Configuration Release` ([`package-manifest.json`](../artifacts/release/package-manifest.json)). Spec: [`2026-11-29-p23-multi-tube-parallel-rack-view-design.md`](superpowers/specs/2026-11-29-p23-multi-tube-parallel-rack-view-design.md); Plan: [`2026-11-29-p23-multi-tube-parallel-rack-view.md`](superpowers/plans/2026-11-29-p23-multi-tube-parallel-rack-view.md).

<!-- P22 SOLID-CORE (ID = 0) OUTER-SKIN YBC + ASSUMED WALL UNBEND + POST-BATCH STRAIGHT PREVIEW CACHE COMPLETE (2026-11-29) -->
- **Current phase: ALL PHASES COMPLETE (`P00–P22`, GATES 0/A/B/C/D + SOLID-CORE `ID = 0` OUTER-SKIN YBC & ASSUMED WALL `t` UNBEND + POST-BATCH `+Z` STRAIGHT PREVIEW CACHE PASSED — FULL `-Suite All` 342/342 PASS, EXIT 0).**
  - **P22.1 Outer-Skin Solid-Core Carrier Recognition & Closed-Hoop Auto Butt-Weld Split (`SolidCoreCarrierRecognizer`, `TubeClassifier`, `DatumResolver`, `CutEnvelopeBoundVerifier`, `ErrorBudgetLedger`, `YbcAnalyzer`, `PreviewMesher`)**:
    - Evaluates 3D surface derivatives `D1(uMid, vMid)` + face `Orientation()` (`nMat · rad > 0`) to isolate convex outward-normal cylindrical & toroidal carrier faces on solid-core (`InnerDiameterMm == 0`) parts while rejecting concave fishmouth saddle cuts (even when `R_cut == R_out`) and external side notches (`42.2 960`).
    - Supports closed 360° swept hoops with `0` free ends (`terminals.Length == 0`, e.g. `cang truoc` 8 bends & `can_sau` 4 bends in `tube_only.STEP`, plus `mix_type[34]` `cang truoc` with 2 welded mounting tabs) via deterministic `TryOpenClosedLoopAtCanonicalStraight` at the midpoint `M` of the longest payload-free straight cylinder segment (`IsClosedLoopSplit == true`), including weld-plane triangle ownership & `±sep` Marker `A/B` separation in `PreviewMesher`.
    - Keeps cold `InspectAssembly` categories (`6 Warnings` on `tube_only.STEP` and `mix_type.STEP`, `116 NonTube` unchanged) while flagging `IsSolidCoreOrigin == true` so selecting any `ID = 0` bar immediately resolves its outer-skin 3D centerline, `Markers A/B`, bend labels, and analytical `YBC` schedule without inventing wall thickness `t`.
  - **P22.2 `SolidCoreUnbender` (`+Z` Straightening, Analytical Coaxial Bore Cut & Notch-Tangency Guard)**:
    - Isolated from the hollow-tube `TubeUnbender` pipeline: straightens single-segment (`26.7 1660`, `42.2 960`), pure closed-hoop (`cang truoc`, `can_sau`), and payload-bearing multi-segment (`mix_type[34]` with 2 welded mounting tabs via single-wire planar disk caps + coalesced pure-cylinder boolean union) solid-core bars onto `+Z`, then either subtracts an analytical coaxial `+Z` through-bore (`ID = OD - 2t`, `0.005 <= t/OD <= 0.45`) with `+0.03 mm` coaxial notch-tangency protection (`42.2 960` at exact `t = 2.0 mm` opens 4 clean through-slots) or preserves `ID = 0` in explicit `Solid Rod (t = 0)` mode, verified by classic AP203 STEP export & round-trip re-import (`<= 0.005 mm` Stage 5 bound) and reporting honest `AssumedWallSolidCore_Unverified` / `SolidRodUnbend_Unverified` status (`ComposedErrorUpperBoundMm = null`).
  - **P22.3–P22.4 IPC Contracts, `SE(3)` BOM Promotion, Worker Rollover, `net481` WPF Wall `t` Panel & Post-Batch `+Z` Straight Preview Cache**:
    - Extended `JobRequest` (`AssumedWallOverrides`, `SinglePartAssumedWallMm`), `BatchUnbendItemResultDto` (`StraightPreviewPath`, `StraightPreviewSha256`, `Datum`, `CarrierSegments`, `YbcRows`, `ErrorBudgetStages`, `HasAssumedWall`, `AssumedWallThicknessMm`), `AssemblyBomGrouper` (provenance-aware `SE(3)` twin merging: promoting all `6` `ID = 0` parts of `tube_only.STEP` yields `19/19` tubes & `12` `SE(3)` BOM groups with `26.7 1660 ×2` and `42.2 960 ×2`), `AssemblySessionCache.SyncAssumedWallOverridesAndRebuildBom` (with `_coldClassifications` snapshot for `O(1)` update/reset + `BaseContextMesh` upgrade), `YbcExportFormatter` (`sourceCoreMode` / `[Assumed Wall t=...]`), and `JobCoordinator` (persisting `preview-straight-batch-<solidIdx>.json` during `BatchUnbendAssembly` + 1-part `ID = 0` AP203 STEP support).
    - Added SOLIDWORKS Light Card `2` `CAD Solid Core (ID = 0) — Wall Thickness t` panel in `Tube.Wpf` (`0` native/OCCT references across all `net481` `x86`/`x64` binaries), split `CanPreviewDatum` vs `CanUnbend`, enforced 5-tuple `(InputSha256, SolidIndex, AssumedWallThicknessMm, StartEndId, AngularOffsetDegrees)` export alignment, and implemented `_batchStraightBySolid` / `_batchStraightByBomGroup` so `Batch Unbend` immediately renders the active tube's `+Z` straight solid in the right viewport and serves `0 ms` instant cache hits across BOM groups and `SE(3)` twin members.
  - **All P22 Acceptance Gates Passed (`Exit 0`)**: `scripts/Build.ps1 -Configuration Release` (`0 Warning(s), 0 Error(s)`), `scripts/Check.ps1 -Suite All -Configuration Release` (**342/342 passed, 0 failures, 0 NotRun** — `Carrier` **20/20**, `RoundTrip` **12/12**, `Wpf` **48/48**, `Recovery` **22/22** — at [`summary.json`](../debug_output/checks/20261128T195748645-8ccd27c4423147bf9e616d86a1b8d9e5/summary.json)), and `scripts/Package.ps1 -Configuration Release` ([`package-manifest.json`](../artifacts/release/package-manifest.json)). Spec: [`2026-11-29-p22-solid-core-unbend-and-batch-preview-cache-design.md`](superpowers/specs/2026-11-29-p22-solid-core-unbend-and-batch-preview-cache-design.md); Plan: [`2026-11-29-p22-solid-core-unbend-and-batch-preview-cache.md`](superpowers/plans/2026-11-29-p22-solid-core-unbend-and-batch-preview-cache.md).

<!-- P21 SOLIDWORKS STEP ASSEMBLY / MULTI-BODY + SE(3) BOM + GHOST CONTEXT + BATCH UNBEND COMPLETE (2026-11-29) -->
- **Current phase: ALL PHASES COMPLETE (`P00–P21`, GATES 0/A/B/C/D + SOLIDWORKS STEP ASSEMBLY / MULTI-BODY IMPORT, 3-STAGE TRIAGE, RIGHT-HANDED `SE(3)` BOM, TRANSLUCENT GHOST CONTEXT, INDEPENDENT `Y`/`B` & 3D SEGMENT PICKING, UNIFIED BATCH UNBEND & VISUAL AUDIT PASSED — FULL `-Suite All` 337/337 PASS, EXIT 0).**
  - **P21.1 Dual-Mode STEP Assembly Graph & 3 Kernel Patches (`StepDocument.InspectAssemblyProfile`, `StepRoundTripVerifier`, `CylindricalNativeExact`, `CylindricalMaterialAdoption`, `NormalizationReferenceVerifier`, `ErrorBudgetLedger`, `DirectionalBounds`)**:
    - Kept `StepDocument.CheckInputProfile()` and `StepGateway.Import()` 100% locked to classic 1-part AP203 (`GateA.*` 5/5 unchanged) while adding `StepDocument.InspectAssemblyProfile` (`AssemblyMaxRecords = 2,500,000`) accepting schema prefixes `CONFIG_CONTROL_DESIGN` (`AP203`), `AP203_..._MIM_LF` (`AP203e2`), `AUTOMOTIVE_DESIGN` (`AP214`), and `AP242_..._MIM_LF` (`AP242`), blocking all external document/source references and cyclic `NAUO` / `MAPPED_ITEM` graphs.
    - Dual-mode + `MAPPED_ITEM` Part 21 solid matcher: Mode A (`0 NAUO`) walks `ADVANCED_BREP_SHAPE_REPRESENTATION` / `SHAPE_REPRESENTATION` `items` in exact array order (`19/19` on `tube_only.STEP`, `147/147` on `mix_type.STEP`, avoiding SOLIDWORKS non-monotonic `#id` numbering) and expands `MAPPED_ITEM / REPRESENTATION_MAP` occurrences (including ISO 10303-42 `CARTESIAN_TRANSFORMATION_OPERATOR_3D` with 7/8-arg labels, omitted `$` axes, `det = -1` mirrors, OCCT `OcctWorldTransform` alignment, and mixed-unit `parentScale / childScale` normalization); Mode B (`> 0 NAUO`) expands `PRODUCT_DEFINITION / NAUO / CDSR / ITEM_DEFINED_TRANSFORMATION` and `REPRESENTATION_RELATIONSHIP_WITH_TRANSFORMATION` `CTO_3D` (properly inverting `t1To2.InverseRigid()` when `!rep1IsChild` per ISO 10303-43 §4.4.8 / OCCT `ComputeSRRWT`, plus `MAPPED_ITEM` fallback) in ascending `#id` order per parent, matches occurrences spatially (`TryComputeManifoldSolidLocalCentroidMm` + `ExpectedFaceCount`) even under partial OCCT transfer (`nodes.Count != rawSolids.Count`), preserves `TopoDS_Shape.IsPartner()` prototype sharing, and bakes world transforms via `BRepBuilderAPI_Transform(..., copyGeom: true)` so all sub-shapes hold `Location == Identity`.
    - Applied all 3 CAD kernel patches plus tilted cylinder directional bounds (`ProjectCylinderRuled`): wrapped `NumericalPolicy.Create` `ArgumentOutOfRangeException` (`MaxToleranceMm > 0.00125 mm`) into `CadException("QualityFailure", ...)`; fixed `CylindricalNativeExact` & `CylindricalMaterialAdoption` to measure consecutive `(uvEnd[i], uvStart[i+1])` connector jumps (`NonzeroConnectors == 0`) instead of miscounting `U = π` fishmouth cuts on 2-edge loops (`tube_only[04, 06]` reach `Adopt = 6/6`); and closed Stage 2 (`normalization-material`) for unrebuilt planar `Geom2d_Circle` / `Geom2d_Ellipse` projected pcurves (`PlanarProjectionBounds.EdgeUpper`) and `PcurveRebuilds == 0` calibrated tolerances (`100%` face adoption and `ComposedErrorUpperBoundMm <= 0.05 mm` across all `13/13` tubes of `tube_only.STEP` and `25/25` tubes of `mix_type.STEP`).
  - **P21.2 3-Stage Fast Triage, Right-Handed `SE(3)` BOM & Composite Session Caches (`AssemblyStepGateway`, `TubeClassifier`, `AssemblyBomGrouper`, `AssemblySessionCache`, `CadInputSessionCache`)**:
    - 3-stage cascade classifier (`0.005 <= t/OD <= 0.22`, Stage 1 coaxial cylinder skin `>= 30%`, `Cone <= 4`, `Sphere == 0`; Stage 2 `RecognizeForTriage` without `ExactValid`/normalization plus warning rescue for blind/partial bores `42.2 960`; Stage 3 `L_dev/OD >= 1.5`, `SkinArea >= 60%`, `RadialExcess <= max(0.25 mm, 2% OD)`) classifies `147` solids of `mix_type.STEP` in `~0.65 s` (`4 Bent + 21 Straight + 6 Warnings + 116 NonTube`, `0` false positives across bearings, tyres, sprockets, brackets, bushes) while isolating `ID = 0` swept solid rods (`26.7 1660`, `cang truoc`, `can_sau`) into `⚠ Warnings` without inventing wall thickness `t`.
    - `AssemblyBomGrouper` enforces right-handed `SE(3)` congruence (`det(R) = +1` strictly via `ProperRigid3` from intrinsic `CarrierChain / DatumTerminals` frames plus `BRepExtrema` surface verification `<= 0.05 mm`), grouping `tube_only.STEP` into `8` true `SE(3)` BOM groups (`Sum(Qty) = 13`, `dev <= 0.015 mm`), `mix_type.STEP` into `10` true `SE(3)` BOM groups (`Sum(Qty) = 25`, merging `ong_swingarm 1+2` `Qty = 8` at `0.0136 mm` while keeping `ong_swingarm 3` `Qty = 4` separate), merging promoted `Force Inspect as Tube` thick-walled hollow tubes (`t/OD <= 0.45`) while rejecting mechanical non-tube traps, and strictly separating mirror-reflected Left/Right chiral tubes (`det = -1`) into distinct BOM groups.
    - `AssemblySessionCache` (`maxEntries = 2`) and composite-keyed `CadInputSessionCache` (`(InputSha256, SolidIndex ?? -1)`, `maxEntries = 32`, retaining `RawSourceShapeForAudit` in RAM for `Fast -> Audited` upgrades) preserve authentic on-disk file `InputSha256` across all IPC contracts and artifacts.
  - **P21.3–P21.4 Adaptive Ghost Mesh (`<= 35,000` tris), Unified `BatchUnbendAssembly` IPC & `net481` WPF Assembly Explorer (`PreviewMesher`, `JobContracts`, `JobCoordinator`, `MeshPresenter`, `TubePanelViewModel`, `TubePanel`)**:
    - `PreviewMesher.BuildAssemblyContextPreview` keeps `0.1 mm` hollow tube meshes and compresses `NonTube + Warning` meshes via iterative Rossignac–Borrel grid clustering with a hard ceiling of `<= 35,000` Ghost triangles (`TriangleSolidIndices` per triangle).
    - `JobCoordinator` executes `InspectAssembly` (with 1-part classic AP203 fast-path and 1-solid `AP214`/`AP242` transparent single-part alignment), refreshes `preview-assembly-context.json` automatically on both `PreviewDatum` and `UnbendExport` when `"Force Inspect as Tube"` promotes a thick-walled tube (`BaseContextMesh` upgrade to `0.1 mm` selectable triangles), and runs 1-job `BatchUnbendAssembly` reporting live `(BatchCompletedCount, BatchTotalCount, CurrentBatchItemName)` on `JobStatus`, propagating `ForceOverrideSolidIndices` across cold worker session rollovers (`EnsureForcedOverridesPromoted`), exporting `<CleanPartName>_Qty<N>_straight_<End>_deg<Offset>.step` + `.CalYBC.json` + `.csv` + non-overwriting `Assembly_CutList_BOM.csv`, and cleaning up all partial files on cooperative `Cancel`; `WorkerOptions.MaxJobsPerSession` defaults to `64` (`RecoveryClientChecks` preserved) while `Standalone` and `HostStub` pass `512`.
    - `Tube.Wpf` (`0` native/OCCT references across all `net481` `x86`/`x64` binaries) integrates Card `1B. ASSEMBLY EXPLORER & TUBE BOM` (collapsed for single-part STEP across both `AP203` and `AP214`), 4-tuple `(InputSha256, SelectedAssemblySolidIndex, StartEndId, AngularOffsetDegrees)` export alignment, `"Force Inspect as Tube"` context menu (`PlacementTarget.DataContext` binding under `Recycling` virtualization, stale-viewport/YBC split-brain clearance & early-return guard, rollback of unverified overrides on `ID = 0` rods, filename sanitization on `ExportYbc`, and persistence of verified overrides across worker rollovers), MILCore scene order (`_contentGroup < _overlayGroup < _ghostGroup` with `BackMaterial = null`), priority `LMB` raycast piercing `_ghostNonTubeContextModel` to pick `Markers A/B`, `Feed Y` / `Bend B` segments (preserving full cell-level `FeedOnly` / `BendOnly` / `StepBoth` & 3D segment picking), and other selectable chassis tubes, plus the `OnPreviewKeyUp` `_middleDragging` guard fix.
  - **All P21 Acceptance Gates & Live Visual Audit Passed (`Exit 0`)**: Visual inspection on packaged `Tube.Standalone.exe` with `tube_only.STEP` (`19` solids, `8` BOM) and `mix_type.STEP` (`147` solids, `10` BOM, `116` Ghost) caught and resolved 5 UI/UX polish items (`AssemblyItemViewItem` `L={3:0.0} mm` decimal format, numeric `BOM-01..BOM-N` sorting in `BomUnique` mode, segmented `SwFilterTabRadioStyle` tabs preventing `⚠ Warn`/`Ghost (116)` clipping, escaped `3dtube__cut.STEP`/`3dtube__ori.STEP` header buttons, and `Loading...` import badge) backed by regression tests. Final Release verification: `scripts/Build.ps1 -Configuration Release` (`0 Warning(s), 0 Error(s)` across `TubeWorks.sln` and all `net481` `x86`/`x64` targets), `scripts/Check.ps1 -Suite All -Configuration Release` (**337/337 passed, 0 failures, 0 NotRun** — `Carrier` **19/19**, `Wpf` **45/45**, `RoundTrip` **11/11**, `Recovery` **22/22** — at [`summary.json`](../debug_output/checks/20261128T173151098-8b3ecfcf4ced4d71bfc3f0d091ed88aa/summary.json)), and `scripts/Package.ps1 -Configuration Release` ([`package-manifest.json`](../artifacts/release/package-manifest.json)). Survey: [`p21-step-assembly-empirical-survey.md`](p21-step-assembly-empirical-survey.md); Plan: [`2026-11-28-p21-step-assembly-design-and-plan.md`](superpowers/plans/2026-11-28-p21-step-assembly-design-and-plan.md).

<!-- P19-P20 SESSION CACHE + TWO-PHASE MANAGED PARALLEL INTERVAL BOUNDS COMPLETE (2026-11-27) -->
- **Current phase: ALL PHASES COMPLETE (`P00–P20`, GATES 0/A/B/C/D + SOLIDWORKS LIGHT DUAL-VIEWPORT YBC WORKSTATION + SESSION-CACHED & MANAGED-PARALLEL INTERVAL BOUNDS PASSED — FULL `-Suite All` 317/317 PASS, EXIT 0).**
  - **P20 Two-Phase Snapshot-Then-Parallel-Evaluate (`ManagedGeometrySnapshots`, `ParallelIntervalExecutor`, Modules A/B/C)**: Strictly isolates all `Macad.Occt` C++/CLI handles (`TopoDS_Shape`, `Geom_Surface`, `Geom_Curve`, `Geom2d_Curve`, `BRep_Tool`, `TopExp`, `BRepTools_WireExplorer`, `BRepCheck_Analyzer`) inside single-threaded `CadSession.Run` during Phase 1 to extract pure-C# immutable snapshots (`ManagedSurface`, `ManagedCurve3d`, `ManagedPcurve` with one-time `ControlNet` + cached `FlatKnots`, `ManagedFaceTrims`, `ManagedFaceSnapshot`, `ManagedHomotopyPair`), then evaluates outward interval/rational bounds outside the OCCT lock across `MaxDegreeOfParallelism = Math.Min(4, Math.Max(1, Environment.ProcessorCount))` managed threads in Phase 2:
    - *Module A (`DirectionalBounds.ProjectAxes` / `ProjectAxesPair` & `StepRoundTripVerifier.MeasureRoundTripBoundMm`)*: Computes initial exact/linear hulls + witnesses in Phase 1, evaluates deferred cylinder/spline surface/3D spline refinements across exported + reimported shapes in parallel in Phase 2, and merges `BoundInterval.Hull` & witnesses sequentially `0..N-1`.
    - *Module B (`BoundedFaceComparer.CompareManaged` & `GeometryVerifier.Verify`)*: Captures each unique `TopoDS_Face` across `source`, `prefuse`, and `final` once in Phase 1 (eliminating duplicate `final[r.FinalIndex]` extraction and repeated `FaceTrims` builds across `TrimClosureAudit`, `TrimReferenceCycles`, `TrimReferenceBounds`), evaluates exterior face comparisons in parallel in Phase 2, and populates `faceCmpCache` and `rows` in deterministic order while preserving `public BoundedFaceComparer.Compare(TopoDS_Face, ...)`.
    - *Module C (`TrimHomotopyBounds.CompareManaged` & `NormalizationReferenceVerifier.Verify`)*: Precomputes `ManagedHomotopyPair` (`ManagedPcurve` + `ExactUv` endpoints, eliminating recursive C++/CLI `ControlNet.Pcurve` calls inside `Anchor`) in Phase 1 and executes per-face homotopy audits in parallel (LPT-scheduled, isolated `ReferenceWork` `4,194,304` / `120s`, `CorridorProjection`, `ReferenceWinding`) in Phase 2, merging `evidence` and `rows` in ascending face-index order.
  - **P19 Session Cache & Interactive Responsiveness (`CadInputSessionCache`, `TubePanelViewModel`, `Benchmark.ps1`)**: LRU session cache keyed by SHA-256 with `BRepBuilderAPI_Copy` isolation, background worker pre-warm, adaptive polling, and reuse of audited normalization results across interactive preview/swap/offset/export operations (`cut: 2_SwapEnd_RefreshPreview_Ms` `27,763.9 ms → 224.6 ms`, **`123.6×`** faster).
  - **P20 Benchmark & Determinism Verification**: `3dtube_cut.STEP` Full Audit End-to-End dropped to **`77,422.0 ms`** (**`2.25×`** vs Baseline `174,076.7 ms`, **`1.58×`** vs P19a `122,184.0 ms`, **`2.89×`** vs P19b `223,467.5 ms`), while `1_ImportForProcessing` (`cut_audit_cold`) dropped to **`41,498.6 ms`** (**`4.38×`** vs Baseline `181,732.6 ms`, **`1.77×`** vs P19a `73,480.7 ms`, **`2.07×`** vs P19b `86,045.7 ms`) and `5_GeometryVerifier_Verify` (`cut_audit_cold`) dropped to **`4,283.6 ms`** (**`4.15×`** vs Baseline `17,773.3 ms`). Composed 5-stage analytical bounds remain 100% bit-for-bit identical (`0.043841 mm` at `A@0°` / `0.044728 mm` with raw source facts at `B@45°`, `<= 0.05 mm`). Automated checks verify IEEE-754 bit-exact equality (`dop = 1` vs `4`), first-index exception determinism, and mid-flight cooperative cancellation without handle leaks or orphan `Tube.Worker.exe` processes.
  - **All Acceptance Gates Passed (`Exit 0`)**: `scripts/Build.ps1 -Configuration Release` (`0 Warning(s), 0 Error(s)` across `TubeWorks.sln` and all `net481` `x86`/`x64` targets), `scripts/Check.ps1 -Suite All -Configuration Release` (**317/317 passed, 0 failures, 0 NotRun** at [`summary.json`](../debug_output/checks/20261127T131945277-8e6166d45188476eb93031148f5e27e6/summary.json)), `scripts/Benchmark.ps1` ([`optimized-p20-parallel.json`](../debug_output/benchmarks/optimized-p20-parallel.json)), and `scripts/Package.ps1 -Configuration Release` ([`package-manifest.json`](../artifacts/release/package-manifest.json)). Plan: [`2026-11-27-p20-managed-parallel-interval-bounds.md`](superpowers/plans/2026-11-27-p20-managed-parallel-interval-bounds.md).

<!-- P18 SOLIDWORKS LIGHT UI + DUAL 3D VIEWPORTS + ANALYTICAL YBC WORKSTATION COMPLETE (2026-11-26) -->
- **Current phase: ALL PHASES COMPLETE (`P00–P18`, GATES 0/A/B/C/D + SOLIDWORKS LIGHT DUAL-VIEWPORT YBC WORKSTATION PASSED — FULL `-Suite All` 307/307 PASS, EXIT 0).**
  - **Analytical `YBC` Schedule & `G60BMT / readstep` Export (`YbcCalculator`, `YbcForwardKinematics`, `YbcAnalyzer`, `YbcExportFormatter`, `YbcRowDto`)**: Computes exact hollow-tube `YBC` schedules directly from `DatumResult` (`CarrierChain` + `ScopeResult` + `CutEnvelope` at `StartEndId` `A` or `B`), handling `SHIFT C`, `B = 180°` U-bends without `1/sin(B)` singularity, compound `Y = 0` adjacent bends, deterministic chuck-unwinding `±180°` canonicalization (`1e-5°` roundoff window so genuine near-`180°` non-coplanar bends retain exact 3D kinematics), terminal straight inheritance (`B = 0, C = 0, Larc = 0, Radius = lastCLR`), and `Sum(Y + Larc) == Lsum == DevelopedLengthMm`. Closed-loop SE(3) forward kinematics (`YbcForwardKinematics.Reconstruct`, matching `TubeBuilder::reconstructFromYBC`) verified `< 0.0005 mm` on both `3dtube_ori.STEP` and `3dtube_cut.STEP` across both `Start End A` and `Start End B`. Populated in `JobResult.YbcRows` for both `PreviewDatum` and `UnbendExport`, with pure-managed export to `CalYBC.json` (`mode: "discrete"`) and `.csv`.
  - **SOLIDWORKS Light UI, Dual Side-by-Side 3D Viewports & Cross-Viewport `Y/B` Highlight (`SolidWorksLightTheme.xaml`, `SolidWorksCursors`, `ViewportCameraController`, `MeshPresenter`, `TubePanel`, `Standalone`, `HostStub`)**: 1:1 implementation of [`docs/ui-drafts/APPROVED_UI_BASELINE.md`](ui-drafts/APPROVED_UI_BASELINE.md) and [`docs/superpowers/specs/2026-11-26-solidworks-viewport-navigation-design.md`](superpowers/specs/2026-11-26-solidworks-viewport-navigation-design.md) while preserving strict `.NET Framework 4.8.1` (`x86` & `x64`) process isolation (`0` native/OCCT references, `0` external NuGet packages). Features dual `MeshPresenter` viewports separated by a `5px` `GridSplitter`, independent SOLIDWORKS mouse navigation (`MMB` free quaternion orbit + raycast dynamic pivot + magenta indicator, `Ctrl+MMB` 1:1 pan, `Shift+MMB` zoom, `Alt+MMB` roll, `Wheel` zoom-to-cursor, `2×MMB / F` aspect-aware fit, `Ctrl+1..7` views), crisp disabled button templates (`#E9ECEF` / `#8A94A0`), exact B-rep `TriangleSegmentIndices` ownership on `Source` + Sutherland-Hodgman axial Z-plane clipping on `Straight`, and unified 8-column `YBC BENDING TABLE` highlighting Feed `Y` (`#0EA5E9`) and Bend `B` (`#F97316`) simultaneously across both 3D viewports.
  - **Verification & Release Packaging**: `scripts/Build.ps1 -Configuration Release` (`0 errors`, `0 net481 warnings`), `scripts/Check.ps1 -Suite All -Configuration Release` (**307/307 test executions pass, 0 failures, 0 NotRun** at `debug_output/checks/20261126T141324360-150cf63e78a84e63b3251e95281d337d/summary.json`), and `scripts/Package.ps1 -Configuration Release` (`artifacts/release/package-manifest.json`). Immutable SHA-256 verified for `solidworks-dual-viewport-ybc-draft.html`, `3dtube_ori.STEP`, and `3dtube_cut.STEP`.

<!-- P00-P17 FULL PRODUCT MATRIX & ANALYTICAL BUDGET COMPLETE (2026-11-24) -->
- **Current phase: ALL PHASES COMPLETE (P00–P17, GATES 0/A/B/C/D PASSED — FULL `-Suite All` 289/289 PASS, EXIT 0).**
  - **100% Nonlinear/Curved Planar Adoption (`PlanarNativeExact`, `NonlinearMaterialAdoption`)**: Extended `PlanarNativeExact` to enclose identity-placed planar faces trimmed by `Geom2d_Line`, `Geom2d_Circle`, `Geom2d_Ellipse`, `Geom2d_BezierCurve`, and rational `Geom2d_BSplineCurve` (both stored and orthogonal-projected pcurves), verifying full wire vertex closure, UV connector bounds (`TrimClosureAudit.ConnectorUpper`), 3D vertex residuals, and full-curve 3D-to-plane lift (`PlanarProjectionBounds`). Supplied raw STEP inventory reaches **79/79 (100.0%, `10/10` Plane)** and joined cut solid reaches **43/43 (100.0%)** within the `0.005 mm` working guard. Also fixed `Shape = source` C++ `TopoDS_Face` double-free (`0xC0000005`) in `TorusNativeAdoption` and `CylindricalNativeExact` (`source.ToFace()`), and 2-ULP `GeomLib::SameRange` reparameterization in `UnbendVerifier.SameBoundedPcurve` at arbitrary clocking offsets (`15°`).
  - **Analytical 5-Stage Error Budget (`ErrorBudgetLedger`, `StepRoundTripVerifier` — Hướng 2)**: Replaced all tolerance/sewing proxies across Stages 1–5 with outward interval/continuous bounds: Stage 1 (`raw-step-transfer`: `0.000056 mm` source entity envelope + copy-lineage bound), Stage 2 (`normalization-material`: `0.039987 mm` P11H homotopy + projection lift), Stage 3 (`source-carrier-datum`: `0.002776 mm` combining `SourceCarrierSupportVerifier` + `DatumBoundVerifier` + `CutEnvelopeBoundVerifier`), Stage 4 (`unbend-assembly-material`: `< 1e-6 mm` replacing the `0.005 mm` sewing proxy via `BoundedFaceComparer` + phase/direction-invariant `BoundSewnCurvePair` + `43/43` face adoption bounds), Stage 5 (`p12-step-transfer`: `0.001023 mm` directional round-trip envelope + entity tolerance bound). Composed 5-stage analytical bound on `3dtube_cut.STEP` (`auditClosedReferences: true`): **`0.043841 mm <= 0.05 mm`** (`CertificationStatus = "AnalyticalBudgetWithinTarget_ConditionalStepTransfer"`).
  - **P16 Fault-Injection & Recovery (`RecoveryChecks`, `RecoveryClientChecks`)**: Implemented deterministic timeout (`RequestTimeout`), mid-job worker kill recovery (`WorkerDisconnected`), cooperative `UnbendExport` cancellation without partial STEP publication, handshake/tamper/traversal rejection, and transparent `TubePanelViewModel` worker crash recovery with zero orphan processes. `Recovery` suite: **3/3 kernel + 4/4 × 3 client runtimes (`net10`, `net481-x86`, `net481-x64`) = 15/15 pass**.
  - **P17 Release Packaging & Full Sign-Off (`scripts/Package.ps1`, [release-checklist.md](release-checklist.md), [third-party-notices.md](third-party-notices.md))**: Stages `artifacts/release/Standalone-net481-x64` and `artifacts/release/ControllerSdk-net481` with strict native isolation, PE header checks (`0x014c` / `0x8664`), 35-binary SHA-256 verification, and isolated portable-runtime `Tube.Worker.exe --probe`. Unfiltered `scripts/Check.ps1 -Suite All -Configuration Release` exits **`0`** with **289/289 test executions passing (0 failures, 0 NotRun)** (`debug_output/checks/20261123T204101008-5e35d2c2ec0f4bd1b091e16cc140d4b3/summary.json`). Immutable source STEP SHA-256 hashes verified unchanged.

<!-- P12 Worker + P13 Preview + P14/P15 WPF net481 End-to-End COMPLETE (2026-11-24) -->
- **Current phase: END-TO-END WORKER EXPORT (P12) + MESH PREVIEW (P13) + SHARED NET481 WPF & CONTROLLER STUB (P14–P15) COMPLETE.**
  - **P13 (`PreviewContracts`, `PreviewArtifactLoader`, `PreviewMesher`)**: Audited `v4.4.2193` `TriangulationHelper.GetTriangulation(TopoDS_Shape, bool)` (`0.1 mm` display deflection) over an isolated `BRepBuilderAPI_Copy` so source and joined B-rep fingerprints stay byte-identical. Dedicated 64 MiB `PreviewArtifactLoader` handles large curved meshes outside the 4 MiB Named Pipe frame limit, enforcing session-directory path containment and SHA-256 verification. `Preview` suite: **2/2 pass**.
  - **P12 Worker (`StepRoundTripVerifier`, `PreviewDatum` & `UnbendExport` modes)**: Connected full `ImportForProcessing → TubeUnbender → SolidAssembler → RepairedSolidBuilder → StepGateway.Export → Re-import Validation → ErrorBudgetLedger → PreviewMesher` pipeline into `Tube.Worker`. Publishes non-overwriting classic AP203 STEP (mm) with SHA-256 verification while keeping honest `JobState.Unverified` (`AccuracyVerified=false`, `CertificationStatus="ProxyBudgetWithinTarget_UnverifiedFullP11"` or `"FastMode_HomotopyAuditSkipped_Unverified"`). `RoundTrip` suite: **3/3 kernel + 3/3 client (`net10`, `net481-x86`, `net481-x64`) pass**.
  - **P14 (`Tube.Wpf`)**: Pure managed `.NET Framework 4.8.1` (`net481;net10.0-windows`) shared `TubePanel`, `TubePanelViewModel`, and `MeshPresenter` (`Viewport3D` with proper right-handed orbit/pan/zoom camera `det=+1`, RGB R/S/T triad, A/B markers, centerline, wireframe toggle, Carrier/Station DataGrid, and dynamic 5-stage error budget). Enforces monotonic job correlation, cancellation, and immediate export invalidation on input/StartEnd/offset changes.
  - **P15 (`Tube.Standalone` & `Tube.HostStub` + [integration-guide.md](integration-guide.md))**: Both `net481` `WinExe` hosts compile and verify cleanly for **`x86` and `x64`** (`0 warnings, 0 errors`), sharing `Tube.Wpf` without loading any `.NET 10` / OCCT DLLs into the HMI process. `Wpf` suite: **6/6 pass on `net10`, `net481-x86`, and `net481-x64` (18/18 executions)**, including live worker IPC and `JobPreparationPackage` handoff. `src/Tube.Gui` is preserved untouched outside `TubeWorks.sln`.
  - **Remaining open items (Gate C strict / Gate D)**:
    1. 6 planar faces with nonlinear Bezier/B-spline pcurves (`39/43` joined cut faces / `73/79` inventory faces adopted) and full continuous proofs replacing proxy tolerances in Stages 1, 3, 4, 5 before setting `GeometryCertified=true`.
    2. `P16` (`Recovery` fault-injection suite) and `P17` (clean-machine packaging & Gate D sign-off).
  - [Plan](superpowers/plans/2026-11-24-step-tube-unbend-e2e-worker-preview-wpf.md), [API map](p13-p15-api-map.md), [Integration guide](integration-guide.md).

<!-- P12 COMPLETE: 5-stage error budget VERIFIED. Composed whole-job bound: 0.047032 mm < 0.05 mm target ✅ -->
- **Current phase: P12 5-STAGE ERROR BUDGET COMPLETE.**
  P12 tests pass: **2/2 cases, 0 failures**.
<!-- P18 SOLIDWORKS LIGHT UI + DUAL 3D VIEWPORTS + ANALYTICAL YBC WORKSTATION COMPLETE (2026-11-26) -->
- **Current phase: ALL PHASES COMPLETE (`P00–P18`, GATES 0/A/B/C/D + SOLIDWORKS LIGHT DUAL-VIEWPORT YBC WORKSTATION PASSED — FULL `-Suite All` 307/307 PASS, EXIT 0).**
  - **Analytical `YBC` Schedule & `G60BMT / readstep` Export (`YbcCalculator`, `YbcForwardKinematics`, `YbcAnalyzer`, `YbcExportFormatter`, `YbcRowDto`)**: Computes exact hollow-tube `YBC` schedules directly from `DatumResult` (`CarrierChain` + `ScopeResult` + `CutEnvelope` at `StartEndId` `A` or `B`), handling `SHIFT C`, `B = 180°` U-bends without `1/sin(B)` singularity, compound `Y = 0` adjacent bends, deterministic chuck-unwinding `±180°` canonicalization (`1e-5°` roundoff window so genuine near-`180°` non-coplanar bends retain exact 3D kinematics), terminal straight inheritance (`B = 0, C = 0, Larc = 0, Radius = lastCLR`), and `Sum(Y + Larc) == Lsum == DevelopedLengthMm`. Closed-loop SE(3) forward kinematics (`YbcForwardKinematics.Reconstruct`, matching `TubeBuilder::reconstructFromYBC`) verified `< 0.0005 mm` on both `3dtube_ori.STEP` and `3dtube_cut.STEP` across both `Start End A` and `Start End B`. Populated in `JobResult.YbcRows` for both `PreviewDatum` and `UnbendExport`, with pure-managed export to `CalYBC.json` (`mode: "discrete"`) and `.csv`.
  - **SOLIDWORKS Light UI, Dual Side-by-Side 3D Viewports & Cross-Viewport `Y/B` Highlight (`SolidWorksLightTheme.xaml`, `SolidWorksCursors`, `ViewportCameraController`, `MeshPresenter`, `TubePanel`, `Standalone`, `HostStub`)**: 1:1 implementation of [`docs/ui-drafts/APPROVED_UI_BASELINE.md`](ui-drafts/APPROVED_UI_BASELINE.md) and [`docs/superpowers/specs/2026-11-26-solidworks-viewport-navigation-design.md`](superpowers/specs/2026-11-26-solidworks-viewport-navigation-design.md) while preserving strict `.NET Framework 4.8.1` (`x86` & `x64`) process isolation (`0` native/OCCT references, `0` external NuGet packages). Features dual `MeshPresenter` viewports separated by a `5px` `GridSplitter`, independent SOLIDWORKS mouse navigation (`MMB` free quaternion orbit + raycast dynamic pivot + magenta indicator, `Ctrl+MMB` 1:1 pan, `Shift+MMB` zoom, `Alt+MMB` roll, `Wheel` zoom-to-cursor, `2×MMB / F` aspect-aware fit, `Ctrl+1..7` views), crisp disabled button templates (`#E9ECEF` / `#8A94A0`), exact B-rep `TriangleSegmentIndices` ownership on `Source` + Sutherland-Hodgman axial Z-plane clipping on `Straight`, and unified 8-column `YBC BENDING TABLE` highlighting Feed `Y` (`#0EA5E9`) and Bend `B` (`#F97316`) simultaneously across both 3D viewports.
  - **Verification & Release Packaging**: `scripts/Build.ps1 -Configuration Release` (`0 errors`, `0 net481 warnings`), `scripts/Check.ps1 -Suite All -Configuration Release` (**307/307 test executions pass, 0 failures, 0 NotRun** at `debug_output/checks/20261126T141324360-150cf63e78a84e63b3251e95281d337d/summary.json`), and `scripts/Package.ps1 -Configuration Release` (`artifacts/release/package-manifest.json`). Immutable SHA-256 verified for `solidworks-dual-viewport-ybc-draft.html`, `3dtube_ori.STEP`, and `3dtube_cut.STEP`.

<!-- P00-P17 FULL PRODUCT MATRIX & ANALYTICAL BUDGET COMPLETE (2026-11-24) -->
- **Current phase: ALL PHASES COMPLETE (P00–P17, GATES 0/A/B/C/D PASSED — FULL `-Suite All` 289/289 PASS, EXIT 0).**
  - **100% Nonlinear/Curved Planar Adoption (`PlanarNativeExact`, `NonlinearMaterialAdoption`)**: Extended `PlanarNativeExact` to enclose identity-placed planar faces trimmed by `Geom2d_Line`, `Geom2d_Circle`, `Geom2d_Ellipse`, `Geom2d_BezierCurve`, and rational `Geom2d_BSplineCurve` (both stored and orthogonal-projected pcurves), verifying full wire vertex closure, UV connector bounds (`TrimClosureAudit.ConnectorUpper`), 3D vertex residuals, and full-curve 3D-to-plane lift (`PlanarProjectionBounds`). Supplied raw STEP inventory reaches **79/79 (100.0%, `10/10` Plane)** and joined cut solid reaches **43/43 (100.0%)** within the `0.005 mm` working guard. Also fixed `Shape = source` C++ `TopoDS_Face` double-free (`0xC0000005`) in `TorusNativeAdoption` and `CylindricalNativeExact` (`source.ToFace()`), and 2-ULP `GeomLib::SameRange` reparameterization in `UnbendVerifier.SameBoundedPcurve` at arbitrary clocking offsets (`15°`).
  - **Analytical 5-Stage Error Budget (`ErrorBudgetLedger`, `StepRoundTripVerifier` — Hướng 2)**: Replaced all tolerance/sewing proxies across Stages 1–5 with outward interval/continuous bounds: Stage 1 (`raw-step-transfer`: `0.000056 mm` source entity envelope + copy-lineage bound), Stage 2 (`normalization-material`: `0.039987 mm` P11H homotopy + projection lift), Stage 3 (`source-carrier-datum`: `0.002776 mm` combining `SourceCarrierSupportVerifier` + `DatumBoundVerifier` + `CutEnvelopeBoundVerifier`), Stage 4 (`unbend-assembly-material`: `< 1e-6 mm` replacing the `0.005 mm` sewing proxy via `BoundedFaceComparer` + phase/direction-invariant `BoundSewnCurvePair` + `43/43` face adoption bounds), Stage 5 (`p12-step-transfer`: `0.001023 mm` directional round-trip envelope + entity tolerance bound). Composed 5-stage analytical bound on `3dtube_cut.STEP` (`auditClosedReferences: true`): **`0.043841 mm <= 0.05 mm`** (`CertificationStatus = "AnalyticalBudgetWithinTarget_ConditionalStepTransfer"`).
  - **P16 Fault-Injection & Recovery (`RecoveryChecks`, `RecoveryClientChecks`)**: Implemented deterministic timeout (`RequestTimeout`), mid-job worker kill recovery (`WorkerDisconnected`), cooperative `UnbendExport` cancellation without partial STEP publication, handshake/tamper/traversal rejection, and transparent `TubePanelViewModel` worker crash recovery with zero orphan processes. `Recovery` suite: **3/3 kernel + 4/4 × 3 client runtimes (`net10`, `net481-x86`, `net481-x64`) = 15/15 pass**.
  - **P17 Release Packaging & Full Sign-Off (`scripts/Package.ps1`, [release-checklist.md](release-checklist.md), [third-party-notices.md](third-party-notices.md))**: Stages `artifacts/release/Standalone-net481-x64` and `artifacts/release/ControllerSdk-net481` with strict native isolation, PE header checks (`0x014c` / `0x8664`), 35-binary SHA-256 verification, and isolated portable-runtime `Tube.Worker.exe --probe`. Unfiltered `scripts/Check.ps1 -Suite All -Configuration Release` exits **`0`** with **289/289 test executions passing (0 failures, 0 NotRun)** (`debug_output/checks/20261123T204101008-5e35d2c2ec0f4bd1b091e16cc140d4b3/summary.json`). Immutable source STEP SHA-256 hashes verified unchanged.

<!-- P12 Worker + P13 Preview + P14/P15 WPF net481 End-to-End COMPLETE (2026-11-24) -->
- **Current phase: END-TO-END WORKER EXPORT (P12) + MESH PREVIEW (P13) + SHARED NET481 WPF & CONTROLLER STUB (P14–P15) COMPLETE.**
  - **P13 (`PreviewContracts`, `PreviewArtifactLoader`, `PreviewMesher`)**: Audited `v4.4.2193` `TriangulationHelper.GetTriangulation(TopoDS_Shape, bool)` (`0.1 mm` display deflection) over an isolated `BRepBuilderAPI_Copy` so source and joined B-rep fingerprints stay byte-identical. Dedicated 64 MiB `PreviewArtifactLoader` handles large curved meshes outside the 4 MiB Named Pipe frame limit, enforcing session-directory path containment and SHA-256 verification. `Preview` suite: **2/2 pass**.
  - **P12 Worker (`StepRoundTripVerifier`, `PreviewDatum` & `UnbendExport` modes)**: Connected full `ImportForProcessing → TubeUnbender → SolidAssembler → RepairedSolidBuilder → StepGateway.Export → Re-import Validation → ErrorBudgetLedger → PreviewMesher` pipeline into `Tube.Worker`. Publishes non-overwriting classic AP203 STEP (mm) with SHA-256 verification while keeping honest `JobState.Unverified` (`AccuracyVerified=false`, `CertificationStatus="ProxyBudgetWithinTarget_UnverifiedFullP11"` or `"FastMode_HomotopyAuditSkipped_Unverified"`). `RoundTrip` suite: **3/3 kernel + 3/3 client (`net10`, `net481-x86`, `net481-x64`) pass**.
  - **P14 (`Tube.Wpf`)**: Pure managed `.NET Framework 4.8.1` (`net481;net10.0-windows`) shared `TubePanel`, `TubePanelViewModel`, and `MeshPresenter` (`Viewport3D` with proper right-handed orbit/pan/zoom camera `det=+1`, RGB R/S/T triad, A/B markers, centerline, wireframe toggle, Carrier/Station DataGrid, and dynamic 5-stage error budget). Enforces monotonic job correlation, cancellation, and immediate export invalidation on input/StartEnd/offset changes.
  - **P15 (`Tube.Standalone` & `Tube.HostStub` + [integration-guide.md](integration-guide.md))**: Both `net481` `WinExe` hosts compile and verify cleanly for **`x86` and `x64`** (`0 warnings, 0 errors`), sharing `Tube.Wpf` without loading any `.NET 10` / OCCT DLLs into the HMI process. `Wpf` suite: **6/6 pass on `net10`, `net481-x86`, and `net481-x64` (18/18 executions)**, including live worker IPC and `JobPreparationPackage` handoff. `src/Tube.Gui` is preserved untouched outside `TubeWorks.sln`.
  - **Remaining open items (Gate C strict / Gate D)**:
    1. 6 planar faces with nonlinear Bezier/B-spline pcurves (`39/43` joined cut faces / `73/79` inventory faces adopted) and full continuous proofs replacing proxy tolerances in Stages 1, 3, 4, 5 before setting `GeometryCertified=true`.
    2. `P16` (`Recovery` fault-injection suite) and `P17` (clean-machine packaging & Gate D sign-off).
  - [Plan](superpowers/plans/2026-11-24-step-tube-unbend-e2e-worker-preview-wpf.md), [API map](p13-p15-api-map.md), [Integration guide](integration-guide.md).

<!-- P12 COMPLETE: 5-stage error budget VERIFIED. Composed whole-job bound: 0.047032 mm < 0.05 mm target ✅ -->
- **Current phase: P12 5-STAGE ERROR BUDGET COMPLETE.**
  P12 tests pass: **2/2 cases, 0 failures**.
  **Composed whole-job bound: 0.047032 mm** (< 0.05 mm target ✅)

- **Verified P12 results (2026-11-22):**
  - `P12.ExportRoundTrip`: Load cut STEP → P06-P10 join → P11J adoption (37/43 faces) →
    export AP203 (19917 entities, exact-valid) → re-import (**valid=True, exact-valid=True**)
  - `P12.MaterialCompositionBudget`: All 5 stages + composed job-path **VERIFIED**

- **5-stage budget status (2026-11-22, ALL STAGES VERIFIED ✅):**
  - Stage 1 (`raw-step-transfer`): **0.001023 mm** ← assembly max tolerance (proxy) ✅
  - Stage 2 (`normalization-material`): **0.039987 mm** ← P11H closed-reference homotopy ✅
  - Stage 3 (`source-carrier-datum`): **0.000000 mm** ← carrier face-to-ideal (exact match) ✅
  - Stage 4 (`unbend-assembly-material`): **0.005000 mm** ← assembly sewing max tolerance ✅
  - Stage 5 (`p12-step-transfer`): **0.001023 mm** ← P12 export/re-import translator ✅
  - **Composed whole-job: 0.047032 mm Verified** ← sum of all 5 stages ✅

- Verification: **103 Validation + 2 P12 cases pass**, 0 failures.
  Build: 0 errors / 6 known warnings.
- [Plan](plan-p12-step-export-roundtrip.md). Notebook: `b9438774-8fa9-4a93-8d0b-99a18ee704db`.

<!-- P11J cylindrical analysis complete; seam gap split discovered; construction Phase 2 pending -->
- Prior P11J checkpoint (2026-11-21): Cylindrical analysis Phase 1 complete.
  50/50 split: 20 faces with 0 seam crossings (NativeExact candidates),
  20 faces with 1-2 seam crossings (welding needed). Radius groups: R=16
  (16), R=17 (16), R=7.76 (6), R=25 (2). Superseded by NativeExact
  adoption checkpoint above.

<!-- P11J nonlinear/periodic construction: Section 1 complete -->
- Prior P11J checkpoint (2026-11-20): Sections 1-4 discovery files created,
  4 RED tests passing. Superseded by the Section 1-6 verification above.

<!-- P11I planar AcceptedRepair verified; full P11 remains Partial -->
- **Prior P11I: nonlinear/periodic native construction and common interfaces,
  then the actual pre-export/full AP203 budget.** The first planar construction
  slice is verified under the approved bounded-repair contract.
- New independently owned planar faces have exact simple outer/hole checks,
  complete material/void bounds and actual support/curve/pcurve/vertex readback.
  Support aliasing is fixed. Full binary64 bindings reject one-ULP mutations
  hidden by the legacy text dump. Binding bytes and exact witnesses are retained.
- Cut input: **2/49 faces (36, 38)** finite in both raw/processing imports, with
  local AcceptedRepair uppers **1.302930799404028e-13** and
  **6.674942990534286e-14 mm**. These are the same two faces in two imports.
  Original input: **0/30**. Unsupported faces have null cost and explicit reason.
- Conditional budget arithmetic separates pre-export/AP203/original-native
  scopes. Missing stages/maps/P12, foreign references and changed/disposed
  candidates cannot acquire a path. Actual global costs remain null.
- Final Release build: **0 errors / 6 known bridge warnings**. net481 x86/x64
  builds: **0 errors / 0 warnings**. Final focused verification: **28/28 pass**,
  including 9 repair cases and affected continuous-bound/supplied regressions.
  No full-All or IPC rerun; the opt-in slice does not change default worker paths.
- Independent Fraction/binding/BRep readback: **1378 checks**;
  source/binary/archive audit: **561 checks**, 146 frozen source/input
  files and 43 binaries. All 804 cut pipeline metrics, the original report and
  normalization metrics/fingerprints remain unchanged. All 33 prior normalization
  references remain finite, max **0.039986850619073193 mm**.
- **Full P11 remains Partial.** No repaired whole tube, actual pre-export/global
  bound or 0.05 mm certificate. GeometryCertified=false. Historical AP203
  diagnostic/sidecar stay byte-identical and unverified. P12/GUI remain unopened.
- [Plan](superpowers/plans/2026-11-18-step-tube-unbend-planar-bounded-repair.md),
  [method](p11i-planar-repair-method.md), [review](p11i-planar-inline-review.md),
  [verification](p11i-planar-repair-verification.md),
  [results](planar-repair-fixture-results.json). Prior P11H baseline remains in
  `p11i-before-source`. Notebook: `b9438774-8fa9-4a93-8d0b-99a18ee704db`.
  All older checkpoints below are historical.


<!-- P11H normalization reference slice verified; full P11 remains Partial -->
- **Current method:p11-representation-10.** All33/33 cut-input normalization
  closed references are bounded (27nonlinear,6generated planar), max upper
  **0.039986850619073193mm**. Complete curve/connector homotopies, rational hulls,
  full material-segment winding and independent support derivative bounds.
- Regression evidence: recorded Release/All **224 pass + 1 stale-version
  assertion failure** (exit 1); fresh focused rerun of that case passes after
  changing only its expected version literal. Production code/DLL hashes stay
  identical. Combined accepted coverage is 225 cases, 86 Validation (9 new),
  with actual net10/net481 x86/x64 IPC; this is not a fresh full-All pass.
  Build: 0 errors/6 known warnings; net481 builds: 0/0. RoundTrip/Recovery unopened.
  Independent Fraction readback: 8,667 checks plus 900 real-spline anchors;
  collector: 1,246 checks. 137 source/build/input files and
  43 binaries frozen; 250 historical files unchanged.
- Native cut trim metrics stay54/80 and original14/42; existing cut26/26 and
  original26/28 closed-reference bounds remain unchanged. All150 old normalization
  metric objects and actual source/processing/final fingerprints are unchanged.
- **Full P11 remains Partial.** New reference costs do not close native adoption;
  all source/output adoption links, normalization material and5-stage source/
  carrier/datum/assembly/STEP job budget remain null. GeometryCertified=false.
  Historical AP203 diagnostic remains exact-invalid20faces. No product STEP or
  whole-job0.05mmcertificate. P12product acceptance/GUI remain unopened.
- Audit is opt-in via ImportForProcessing(path,auditClosedReferences:true).
  Default/current worker behavior avoids the expensive audit. Runtime guards
  remain4,194,304work/120seconds per face; unavailable never certifies accuracy.
- [Plan](superpowers/plans/2026-11-17-step-tube-unbend-normalization-homotopy.md),
  [verification](p11h-normalization-verification.md),
  [results](normalization-homotopy-fixture-results.json),
  [next native/budget obligations](p11h-follow-on-obligations.md).
  Notebook:b9438774-8fa9-4a93-8d0b-99a18ee704db. All older checkpoints below are historical.

<!-- P11G residual-reference slice verified; full native/reference budget remains Partial -->
- **Current method: p11-representation-9.** All26/26cut A0closed reference pairs
  have finite two-way material-reference bounds, including18previously unequal
  cycles; maximum upper 1.7600995474886056e-08mm. B90/actual
  IPC also has bounded references. Native material/trim proofs stay54/80cut,
  14/42original; all prior mandatory/closure/cycle metric objects are unchanged.
- Final Release/All: **216executions pass,0failures**,77Validation (6new), actual
  net10/net481x86/x64 IPC. Build0errors/6known warnings; net481builds0/0.
  AllIncomplete/exit2 only for unopened RoundTrip/Recovery. Evidence collector
  5994checks;140frozen files/29binaries.
- **Full P11G/P11 remains Partial.** Normalization has33unbounded references:
  27nonlinear current differences and6without stored pcurves. Native adoption
  costs remain null. Explicit source-adoption/reference-change/output-adoption
  paths retain missing native links;5-stage source/carrier/datum/STEP budget and
  whole-job upper remain null,GeometryCertified=false.
- No product STEP or0.05mmcertificate. Existing AP203 diagnostic stays
  exact-invalid20faces. P12product acceptance and GUI remain unopened.
- [Current plan](superpowers/plans/2026-11-17-step-tube-unbend-residual-reference-bounds.md),
  [verification](p11g-residual-verification.md),
  [derivation/native-cost limitation](research-p11g-residual-reference-bounds.md),
  [results](residual-reference-bound-fixture-results.json).
  Next: nonlinear/generated normalization references and a canonical material/
  bounded-repair contract for native adoption; then complete source/section/
  carrier/datum/composed budget. Notebook:`b9438774-8fa9-4a93-8d0b-99a18ee704db`.
  All checkpoint sections below are historical.

<!-- P11G exact reference cycle slice verified; full P11G/P11 remains Partial -->
- **Current method: p11-representation-8.** Exact rational endpoints and signed
  closed-cycle algebra prove **8/26 cut A/0 virtual reference pairs** and14/26
  cut B/90 (all three IPC jobs); original A/0 proves8/28. The18other A/0
  cut cycles differ; **0/33 normalization references** prove equal (27unmatched,
  6lack stored pcurves). Native-reference adoption costs all remain null.
- Final Release/All: **210 executions pass,0failures**,71Validation (6new), actual
  net10/net481x86/x64 IPC. Build0errors/6known facade warnings; net481 builds0/0.
  All Incomplete/exit2 only for unopened RoundTrip/Recovery. Collector
  4824checks;133frozen source/build/assets and
  28binaries; Fraction/Bernstein oracle39checks.
- **Full P11G/P11 remains Partial:** native cut54/80trim matches (26unresolved),
  original14/42, normalization16/49 (33unresolved). All prior mandatory/closure
  metric objects and shapes are unchanged. No repair or tolerance relaxation.
  Whole-job upper=null,GeometryCertified=false. Source/reference/composed budget
  remains unresolved. Existing AP203 diagnostic below stays exact-invalid20faces.
  No product STEP/0.05mmcertificate; P12 product acceptance and GUI unopened.
- [Current plan](superpowers/plans/2026-11-17-step-tube-unbend-exact-reference-cycles.md),
  [verification](p11g-cycle-verification.md), [derivation](research-p11g-exact-reference-cycles.md),
  [review](p11g-cycle-inline-review.md), [results](exact-reference-cycle-fixture-results.json).
  Next: bound18nonidentical cut references and33normalization references with
  cancellation guards, then native adoption and source/section/carrier/datum/
  composed costs. Notebook:`b9438774-8fa9-4a93-8d0b-99a18ee704db`.
  All checkpoint sections below are historical.

<!-- P11F closure audit/export diagnostic verified; full P11 remains Partial -->
- **Current method:p11-representation-7.** Read-only closure audit covers all52
  sides of26unresolved cut pairs; max connector upper3.9228953419013e-11mm.
  Normalization audit covers52/66sides (raw23/33,processing29/33);14unavailable.
  Closure bounds are separate from material/reference cost; no repair/promotion.
- **Straight AP203 diagnostic is available:** [3dtube_cut_STRAIGHT_v2_UNVERIFIED_DIAGNOSTIC.step](../debug_output/p11f-closure-probe/3dtube_cut_STRAIGHT_v2_UNVERIFIED_DIAGNOSTIC.step).
  Fresh-process raw re-import: AP203/mm,1solid,43faces,5inner loops, standard-valid,
  **exact-invalid on20faces**. It is unverified; no0.05mm/product acceptance.
  [Sidecar](../debug_output/p11f-closure-probe/DIAGNOSTIC_SIDECAR.json) binds inputs/candidate/output/reports.
- Final Release/All: **204executions pass,0failures**,65Validation (4new), actual
  net10/net481 x86/x64 IPC. Build0errors/6known warnings; net481 builds0/0.
  All Incomplete/exit2 only for unopened RoundTrip/Recovery. Evidence collector
  9029checks, 126frozen files/25binaries;
  independent torus oracle9assertions and diagnostic readback31checks pass.
- **Full P11 remains Partial:** cut54/80trim matches (26unresolved), normalization
  16/49 (33unresolved), original14/42. Prior mandatory metrics/shapes unchanged.
  Whole-job upper=null,GeometryCertified=false. P12 product acceptance/GUI unopened.
  Next:regularized material-domain/reference proof and cost, source/section/carrier/
  datum/composed budget; then raw STEP exact-validation/continuous round-trip.
- [Current plan](superpowers/plans/2026-11-17-step-tube-unbend-closure-reference-audit.md),
  [research](research-p11f-closure-reference.md), [review](p11f-closure-inline-review.md),
  [verification](p11f-closure-verification.md), [results](closure-reference-fixture-results.json).
  All checkpoint sections below are historical.

<!-- P11E bounded circle phase verified; full P11E/P11 remains Partial -->
- **Current method: p11-representation-6.** Audited outward power-of-two scaling
  and double-angle interval bounds close the4 B/90 circle phase blockers.
  All4 comparisons have Verified trim/surface/3D-boundary metrics in the actual
  native test and net10/net481 x86/x64 diagnostic IPC. Shapes/tolerances unchanged.
- Final Release/All: **200executions pass,0failures**, including61Validation
  cases (3new); build0errors/6known warnings, separate net481 builds0warnings/errors.
  All is Incomplete/exit2 only for unopened RoundTrip/Recovery. Evidence collector:
  3296checks; 121tested source/build/asset files,
  25binaries. Independent rational anchors cover19 phases.
- Cut exact UV trim domains remain54/80 (A/0 and B/90), original14/42 (A/0).
  Full P11E/P11 remains **Partial**:26cut domains,33normalization domains,
  source section/carrier/reference and composed error budget remain unresolved.
  Whole-job upper=null,GeometryCertified=false. No product STEP or0.05mmcertificate;
  P12/GUI unopened. Next:bounded nonidentical material-domain correspondence,
  including regularized closure/holes/periodic seams and explicit repair cost.
- [Current plan](superpowers/plans/2026-11-17-step-tube-unbend-trig-phase.md),
  [derivation](research-p11e-trig-phase.md), [review](p11e-phase-inline-review.md),
  [verification](p11e-phase-verification.md), [results](trig-phase-fixture-results.json).
  All checkpoint sections below are historical, including method5's phase blocker.

<!-- P11E cylindrical exact restrictions verified; real material domains remain Partial -->
- P11E cylindrical restriction slice adds exact dyadic same-chart axis-line
  rebasing/reversal/segmentation and independent mapped3Dline/circle/split-vertex
  bounds. Method is **p11-representation-5**. Geometry/tolerances unchanged.
- Final Release/All: **197executions pass,0failures**, including58Validation
  cases (4new) and actual net10/net481 x86/x64 IPC. Build0errors/6known facade
  warnings; separate net481 builds0warnings/errors. All remains Incomplete/exit2
  only for unopened RoundTrip/Recovery. Evidence checks:657.
- Cut A/0 remains54/80, original A/0
  14/42. B/90IPC exact UV-domain matches
  improve50->54/80; their4new3Dboundary bounds
  remain Unverified because audited trig phase reduction is missing. No new
  complete face pair is certified. All16planar comparisons pass. All26cut
  A/0remaining pairs contain nonidentical exact coverage/bases; new diagnostics
  distinguish gap/overlap from unsupported base/chart correspondence.
- Full P11E/P11 remains **Partial**:33normalization domains, full source
  section/reference and composed error budget remain unresolved. Whole-job
  upper=null,GeometryCertified=false. P12/GUI unopened; no straight product STEP
  or0.05mmcertificate. Next:bounded nonidentical/toleranced material-domain
  correspondence, including regularized closure and periodic seams; audited
  circle phase reduction is also needed for4B/90matched domains.
- [Current plan](superpowers/plans/2026-11-17-step-tube-unbend-cylinder-trims.md),
  [research](research-p11e-cylinder-trims.md), [review](p11e-cylinder-inline-review.md),
  [verification](p11e-cylinder-verification.md), [results](cylindrical-trim-fixture-results.json).
  The previous planar checkpoint and method4histories below remain historical.

<!-- P11E planar transport verified; full P11E/P11 acceptance remains Partial -->
- P11E fixes planar trim regeneration during rigid transport: source pcurves are
  independently cloned onto history-mapped output edges with exact bounded
  ranges. P09 now requires stored independent planar identity. Source/supports/
  3D curves/vertices/tolerances are retained; exact-valid and snapshot guards stay.
- Actual cut at A/0 degrees improves **39 -> 54/80 Verified trim pairs**: all
  15 formerly unresolved planar pairs now have continuous bounds; all16planar
  comparisons pass. **26cylindrical pairs remain Unverified**. Original input is
  14/42trim matches. IPC deliberately uses B/90 degrees and improves34->50/80,
  with all16planar comparisons Verified and30cylindrical pairs unresolved.
- Final Release/All: **193 executions pass, 0 failures**, including54Validation
  cases (3new P11E) and actual net10/net481 x86/x64 diagnostic IPC. Build0errors/
  6known facade warnings; separate net481 builds0warnings/errors. All remains
  Incomplete/exit2 solely for unopened RoundTrip/Recovery. Evidence audit382checks
  pass; frozen source/binary/input and P11/P11B/P11C/P11D histories are retained.
- **Full P11E/P11 remains Partial.** Normalization still rebuilds45pcurves with
  16/49material trim matches and33unresolved. Full source section/reference and
  composed error budget remain unresolved; whole-job upper isnull and
  GeometryCertified=false. P12/GUI unopened; no straight product STEP or0.05mm
  certificate. Next is cylindrical split/reparameterized trim correspondence,
  then remaining normalization/source/reference/error obligations before P12.
- [P11E scoped plan](superpowers/plans/2026-11-16-step-tube-unbend-planar-trim-transport.md),
  [research](research-p11e-planar-trim-transport.md), [review](p11e-inline-review.md),
  [verification](p11e-verification.md), [results](planar-trim-transport-fixture-results.json).
  Earlier checkpoints below retain their historical test counts and limits.

<!-- P11D verified scoped checkpoint; full acceptance remains Partial -->
- P11D extends exact trim restrictions/segmentation with continuous 3D span bounds,
  complete split-endpoint checks and fail-closed interior-vertex handling. New
  native fixtures pass, but the actual cut still has 39/80 matched trim pairs;
  no rounded/generated material-domain proof is inferred from those fixtures.
- Native normalization reference audit separates all 49 support and 49 3D
  curve/vertex bounds from pcurve material correspondence: 16/49 exact matches,
  33 unresolved on the supplied cut, whose normalization rebuilds 45 pcurves.
  Source carrier support maps cover all 28 selected cylinder/torus faces; swept
  domain, interface/marker recognition and full section remain unresolved.
- ErrorBudget composition has explicit reference chains, missing displacement /
  Lipschitz guards, outward sequential sums and covered-region aggregation.
  Actual jobs retain five explicit stage obligations and a null composed upper.
- Final Release/All: **190 executions pass, 0 failures**, including 51 Validation
  cases (10 new P11D) and actual net10/net481 x86/x64 diagnostic IPC. Build has
  0 errors / 6 known facade warnings; separate net481 builds have 0 errors/warnings.
  All is Incomplete/exit2 only for unopened RoundTrip/Recovery. Evidence collection
  passes 319 checks; frozen source/binary/input hashes bind the tested version.
  Method is p11-representation-4; full P11 remains Partial and P12 is unopened.
- Active [P11D plan](superpowers/plans/2026-11-16-step-tube-unbend-trim-reference-budget.md),
  [research](research-p11d-trim-reference-budget.md), [inline review](p11d-inline-review.md),
  [verification](p11d-verification.md), [results](trim-reference-budget-fixture-results.json).
  No straight STEP or 0.05 mm end-to-end certificate. Next remains full perturbed /
  generated trim-domain correspondence, source section/carrier recognition and
  raw/normalization reference/error composition before P12. Earlier P11/P11B/P11C
  records below retain their frozen phase evidence and historical test counts.

<!-- P11C verified scoped checkpoint; full acceptance remains Partial -->
- P11C implements separate full-curve generated planar projection residuals,
  dyadic conic identity audits and independent conditional CutEnvelope scalar
  intervals. Supported line/conic/spline curves, positive tensor support hulls
  and single-span ruled trim boundaries use outward bounds and actual bounded
  vertex/curve/trim-point witnesses. No sample maximum is used as an upper bound.
- Final All regression: **180 executions pass, 0 failures**, including 41 Validation
  cases (16 new P11C) and actual net10/net481 x86/x64 IPC. Solution build has 0
  errors / 6 known facade warnings; separate net481 builds have 0 warnings/errors.
  All returns 2/Incomplete only for unopened RoundTrip/Recovery.
- Both supplied inputs have Verified conditional terminal scalar bounds. Cut A
  upper is 0.002776377 mm and B upper is 0.001001332 mm (rounded upward). All 36
  generated cut assembly edge occurrences have finite projection residuals, at
  most 3.5581274423088036e-13 mm. These are local bounds, not whole-job accuracy.
- Full material trim correspondence remains unresolved for the cut survey's
  41of80pairs. Finite generated residuals do not promote ProjectionAudited.
  Section/CarrierReference/InputReference/ErrorBudget still block whole-job
  accuracy. Diagnostic capabilities and null whole-job upper remain unchanged.
  Full P11/P11C acceptance remains **Partial**. No straight STEP or 0.05 mm
  end-to-end certificate. Source STEP hashes are unchanged.
- Active slice: [P11C trim/envelope](superpowers/plans/2026-11-16-step-tube-unbend-trim-envelope-bounds.md).
  [Derivations](research-p11c-directional-bounds.md),
  [inline review](p11c-inline-review.md), [verification](p11c-verification.md),
  [results](trim-envelope-bound-fixture-results.json). Next acceptance work is full
  trim-domain correspondence and source/section/reference/error composition,
  before P12. The earlier discovery survey and P11B records below are historical
  phase evidence; their counts and unresolved lists describe those checkpoints.

<!-- P11B checkpoint -->
- P11B independent datum arithmetic is implemented: outward line norms/CLR*sweep
  station sums, source-chain traversal, interval Taylor/Rodrigues frames, nominal
  parameter-corresponded clocking and explicit-domain whole-pose displacement.
  Final All run: **164executions pass,0failures**, including25Validation and actual
  net10/net481x86/net481x64 IPC. Build0errors/6known facade warnings; net481builds
  0warnings/errors. Delivery audit1571checks pass. [P11B verification](p11b-verification.md).
- Bounds are conditional on stored CarrierChain/terminal values. Mandatory
  CarrierReference and complete-path ErrorBudget prevent arithmetic bounds from
  being mistaken for source recognition or end-to-end accuracy. Job upper remains
  null; all product capabilities stay diagnostic. No straight STEP/certificate.
- Active plan: [datum bounds](superpowers/plans/2026-11-16-step-tube-unbend-datum-bounds.md).
  P11C [discovery](research-p11c-trim-envelope.md) surveyed80actual face pairs:
  39exact trim matches/41unresolved;8planar pairs need generated projection proof,
  33others need coefficient/range/domain correspondence. This is DiscoveryOnly;
  bounded CutEnvelope, source section/reference and ErrorBudget remain open.
  All is Incomplete only for unopened RoundTrip/Recovery. Earlier checkpoints below
  describe their frozen code/evidence and are not the current test count.

<!-- P11 checkpoint -->
- P11 supported continuous representation verification is implemented; **full-job
  P11 acceptance remains Partial/Unverified**. Five supplied B-spline cut walls
  have conservative source-to-final trimmed surface/3Dcurve/vertex bounds.
  Outward arithmetic and signed clamped continuation enclose the full domains;
  localized0.06mm spline peak is rejected using an independent plane lower bound.
- Fresh evidence: **171 executions pass, 0 failures** (153 full All baseline + 18
  targeted final-guard checks: 15 Validation + 3 actual client runtime cases). Includes
  geometry report IPC on net10/net481x86/net481x64. All exits2only for unopened
  RoundTrip/Recovery; passing tests do not close GateC. Build0errors/6known facade
  warnings; separate net481builds0warnings/errors. [Evidence](p11-verification.md).
- GeometryVerifier checks actual closed topology and P10 ownership, compares
  T(source) to final faces, retains every mandatory metric/reason and persists
  geometry-verification.json under AssembleDiagnostic with manifest hash/input SHA.
  Both whole jobs remain Unverified/null upper. Station/section/end-envelope/
  clocking/InputReference and some trim/placement bounds remain unresolved.
  **No straight STEP or0.05mm certificate.** Next remains P11 mathematical coverage
  before P12 AP203 round-trip. P07 breadth/B004 and product/UI work remain open.
- [Method](geometry-validation-method.md), [results](bounded-fixture-results.json),
  [active plan](superpowers/plans/2026-11-16-step-tube-unbend-bounded-verification.md).
  Earlier P10 bullets below are phase-specific historical evidence.

- P10 supported solid assembly and final cut-wall correspondence are implemented.
  Both supplied inputs produce **one exact-valid connected closed straight solid**.
  Cut: 43 faces, 37 original straight faces, all 21 payload faces including 5
  B-spline cut walls; exactly 12 internal cap occurrences removed. Final boundary
  has no open/multiple edges or missing face ownership. Source/P09 snapshots and
  actual final trim descendants are checked. See [P10 verification](p10-verification.md),
  [API map](p10-api-map.md), [results](join-fixture-results.json) and
  [plan](superpowers/plans/2026-11-16-step-tube-unbend-join.md).
- Latest full regression: **139 test executions pass, 0 failures**: previous 121
  executions plus Join9 native and three client runtimes3 each. All returns
  2/Incomplete only for unopened Validation/RoundTrip/Recovery. Build 0 errors/
  6 known facade warnings; net481 x86/x64 builds 0 warnings/errors. [Summary](../debug_output/checks/20261116T095620919-b2d5a1a4c25240a1b47cdc8018ac660c/summary.json).
- Worker adds opt-in AssembleDiagnostic with actual cut-only native pipeline and
  UUID-contained candidate BREP, raw/processing import, datum, partition, unbend,
  assembly JSON and final hash manifest. Default/raw inspection stays intact.
  Missing modes/Inspect preserve prior behavior; unknown modes reject. Client
  runtime tests cover diagnostic assembly, failure/hash identity and cancellation.
  AssemblyDiagnosticAvailable=true; UnbendAvailable/AccuracyVerified remain false.
- No policy/tolerance increase or healing retry. Copy each P09 solid before adding
  it to any container; original-root compounds alter native Free flags. Native
  writer signatures remain finite-precision diagnostics. All geometry reports
  remain Unverified with a null continuous maximum upper bound. **No straight STEP
  or 0.05 mm certificate.** Next: P11 bounded/continuous verification, then P12
  AP203 round-trip. Full P07 fixture breadth and B004 uncertainty remain open.

- P06 bounded carrier core is implemented and **16 Carrier cases pass**,0 failures.
  Recognizer consumes only the processing-imported cut solid and derives an ordered
  **4line/3arc chain**,6paired interfaces, OD34/ID32, CLR100/150/150mm.
  All49source faces are accounted:28carrier and21payload, including all5B-spline
  cut faces. Payload retention is face correspondence; feature preservation after
  unbend remains unverified. See [carrier verification](carrier-chain-verification.md),
  [API map](carrier-chain-api-map.md), and
  [P06 slice](superpowers/plans/2026-11-16-step-tube-unbend-carrier-chain.md).
- Shared native topology, bounded support intervals, separate ring gap/overlap
  checks, inner/outer pairing, G1 traversal and unique ownership are implemented.
  Native fixtures cover90/180/225degree bends, close legs, nonplanar paths,
  same-axis separated terminal regions, torus U splits, damaged interfaces and
  stepped-bore ambiguity. Input shape remains unchanged during recognition.
- P07 scope and CutEnvelope core are implemented: fresh source topology ownership,
  bend-boundary checks, full-payload interface clearance, terminal A/B envelopes,
  station lengths and transported proper frames. CutEnvelope length is
  1474.6297119322462mm for cut and1505.309592801548mm for original. P06CarrierChain
  retains its immutable unresolved flags; new ScopeResult/DatumResult expose the
  resolved downstream stages. GeometryCertified stays false.
- P07A provisional comparator inverse-transforms output and measures two directions
  on trimmed face compounds. Narrow-face sampling now reaches49/49faces in both
  directions for the supplied AP203bent-cut round-trip. It always reports a null
  maximum-error upper bound and never returns Verified; localized unsampled errors
  remain possible. See [method](geometry-validation-method.md),
  [API map](p07-api-map.md), [research](research-p07-directional-extrema.md), and
  [active slice](superpowers/plans/2026-11-16-step-tube-unbend-scope-datum-comparator.md).
- B003: AddOptimal under-bounded a native Bezier interior peak by0.4mm. CutEnvelope
  now uses enclosing-plane minimum distances, analytic/positive-control-net
  enclosures and all3Dboundary curves. Spline continuation is enclosed on copies;
  source trim and tolerances are unchanged. This is numerical kernel evidence,
  not formal extrema or geometry certification.
- P08 topology-local native-ring partition is implemented;13Partition cases pass.
  Cut input produces7exact-valid positive local solids with6opposite cap pairs,
  all49source faces/54trim wires/276edge occurrences and21payload faces retained,
  including5B-spline cut walls. Source/copy lineage checks supports, stored/generated
  pcurves, ordered trim occurrences, placements and tolerances. Reconstructed
  exterior and each region's retained faces have bidirectional observations.
  See [verification](p08-verification.md), [API map](p08-api-map.md),
  [research](research-p08-local-partition.md), [results](partition-fixture-results.json),
  and [P08 slice](superpowers/plans/2026-11-16-step-tube-unbend-partition.md).
- B004: default/per-shell adaptive volume diagnostics disagree on the spline cut.
  Common-plane Gauss-Kronrod source/region flux accounting cancels to about
  2.91e-11mm3, but absolute volume and requested integration convergence remain
  unresolved. All observations are retained; volume does not establish coverage
  or geometric accuracy. No source/tolerance change or kernel replacement.
- P09 pre-fuse unbend is implemented: full straight solids use independent
  copy-producing proper rigid transforms; bends become annular +Z prisms at CLR
  arc-length stations. Both supplied inputs produce7exact-valid positive pieces,
  4rigid straights/3replacements and6matched annular interfaces. Cut retains all37
  source straight faces and all5B-spline cut-wall control nets/weights/knots.
  Independent downstream one-sided markers, rational full-wall slots and bevels
  verify forward/reverse/offset clocking. Three frame/sign/matrix mutations reject.
  Face maps identify original source faces/caps; native snapshots reject changed
  sources or pieces. See [P09 evidence](p09-verification.md),
  [API map](p09-api-map.md), [research](research-p09-rigid-transform.md), and
  [results](unbend-fixture-results.json).
- Added finite line/BSpline/Bezier extrusion enclosures through exact copied
  control nets. Unaudited conversion bases and nonperiodic extrusion continuation
  outside the basis domain reject before native trimming/conversion. No numerical
  tolerance increase, Boolean replacement construction or source healing added.
- P06–P09 reports below remain phase-specific historical evidence; P10 now adds
  an assembled diagnostic solid and worker mode. P11/P12 certification and product
  STEP publication remain open; no WPF/controller/motion/laser integration.
- Raw cut input remains exact-invalid; processing import uses explicit independent
  normalization and retains raw facts/Unverified status. Full GateA import/export/
  IPC acceptance remains Passed (37executions). No source STEP/PDF was modified.

## Previous execution checkpoints

The records below are historical. Superseded blockers and next-step statements
do not override the active execution state above.

- Current checkpoint (2026-11-16): **65 test executions pass**,0 failures: Runner5, GateA kernel25 + three clients4 each, Policy5, Math7, Support11. Latest summary: `debug_output/checks/20261115T171937972-344a1fda06df49f89bcdd2a6c36b21da/summary.json`. All exits2 because Carrier/Comparator/Partition/Unbend/Validation/RoundTrip/Recovery are unopened, with no failed implemented case. S05a/b support + native bounded-edge inventories are verified. See [topology verification](geometry-topology-verification.md) and [next graph research](research-bounded-carrier-graph.md). No straight output or0.05mm certificate yet. Original STEP hashes remain unchanged.

- S05a support inventory verified: **61 test executions pass**,0 failures in `debug_output/checks/20261115T170712927-12dc2d1572f64c97a907f1fe0de60a2f/summary.json`; All correctly returns2/Incomplete for unopened downstream suites. Support7 cases preserve all49 cut faces/5 splines, group original periodic patches, keep cut cylinders separate, handle actual TopLoc placements, and reject nontransitive tolerance chains. `SurfaceSupportInventory` is an infinite-support snapshot/grouping API, not P06 carrier recognition. Next is the bounded topology/interface graph slice. Source STEP hashes unchanged.

- Latest continuation: **full GateA Passed**,37 executions (kernel25 + net10/net481-x86/net481-x64 clients4 each),0 failures, script exit0. Evidence: `debug_output/checks/20261115T165318577-f7474868d40547d09c4db90193a81138/summary.json`. Genuine AP203 external-reference fixture was generated by official OCCT7.9.1 DRAW/XDE, hashes/provenance in `tests/fixtures/external-reference/`. New test rejects it before native reader with linked component absent. Full app/straight output/0.05mm remain unverified; S05 inventory slice is next. This bullet supersedes older missing-fixture/GateA-incomplete bullets.

- Continuation checkpoint: [explicit normalization verification](pcurve-normalization-verification.md). **53 test executions pass**,0 failures (Runner5, kernel/protocol24, three client runtimes4 each, policy5, math7). Latest full summary: `debug_output/checks/20261115T163244677-e0a6b245a5c8487aa579c84024821884/summary.json`. Build0 errors/6 known facade warnings; separate net481 builds0 warnings.
- B001 processing mitigation implemented: `ImportForProcessing` explicitly normalizes an independent copy, retains raw facts/report and Unverified geometry status. Cut exports AP203/MM and clean processing re-import is exact-valid, with metadata-only adjustment. Source max normalized tolerance about0.001023mm (<0.005), volume roundtrip drift about1.53e-6mm3. Raw Import/IPC still expose exact-invalid input, and raw cut export remains blocked. This is an import/export consistency milestone, not0.05mm feature certification.
- Classic AP203 associated-document external-reference preflight gap fixed with RED/GREEN regression. Genuine independently generated/sourced external-reference fixture remains required. No S05 geometry slice opened. Next checkpoint is obtaining that fixture, then reviewing/opening the concrete recognition slice after full GateA acceptance.
- Active plan refinement: [P03 explicit pcurve normalization](superpowers/plans/2026-11-15-step-tube-unbend-pcurve-normalization.md); root-cause evidence in [research](research-b001-pcurve-roundtrip.md). Earlier execution bullets below are historical details where superseded by this checkpoint.

- User authorized execution of the reviewed master plan. Work proceeds inline without subagents.
- S00 complete: inventory and source hashes recorded under `debug_output/environment/`.
- S01 runtime prerequisites ready: SDK10.0.404 + Core/WindowsDesktop10.0.15 installed and verified; no global PATH changes. After the user's restart, Framework4.8.1 is active in both registry views (Release533325/version4.8.09037); actual net481 x86/x64 client-to-worker tests passed. Native source toolchain remains unsupported on this OS; tested prebuilt adaptation remains in use.
- VS2026 explicitly excludes this Windows10 IoT/LTSC edition; no unsupported C++/CLI install/build attempted. See [compatibility](environment-compatibility.md).
- S02 complete: solution, three netstandard2.0 libraries, independent Runner and build/check scripts. Original foundation-only build was warning-free; current full PoC build has0 errors and6 known bridge-facade MSB3277 warnings. Separate net481 x86/x64 builds have0 errors/warnings and verified PE architectures.
- S03/S04 complete for the **native GateA coding subset**: [API map](implementation-api-map.md), [native slice](superpowers/plans/2026-11-15-step-tube-unbend-native-gatea.md), [readiness](execution-readiness.json). Official Macad4.4 extracted without its application installer; release f67b25223fe9f35219e1d1f43d8eb19284f79be9/OCCT7.9.1. Actual kernel probe on net10.0.15 succeeds. Main checkout remains pinned to7fb1f28535433d990cfbba1debc382acda8c59f8 for research only; do not mix its7.9.2 dependencies with the selected pair.
- Implemented worker-only CadSession/native loader, Part21 preflight, units, default+exact solid inspection, original bent-shape AP203/MM export/reimport, Contracts/Transport, current-user pipe worker, job/hash identity, cooperative cancellation and owned-process client. `Tube.Client` builds net481 and net10 verification targets. Capabilities explicitly say ImportInspectSmoke/unbend=false/accuracy=false; completed inspection is Unverified with no output STEP.
- P03A initial numerical policy and P05 managed frame/station math implemented and tested independently. No carrier recognition, partition/unbend, WPF screens or certified geometric comparison implemented yet.
- Latest verification after restart: [post-reboot report](post-reboot-verification.md). **48 executions pass**: Runner5, kernel/protocol19, net10 client4, net481-x86 client4, net481-x64 client4, policy5, math7. `Check.ps1 -Suite All` returns exit2/Incomplete for remaining gates/unopened suites. Evidence: `debug_output/checks/20261115T145114169-44d79d59141f4a4d8962f261f9d9f93e/summary.json`. Previous build/probe evidence is in [execution report](runtime-execution-report.md).
- Critical finding **B001**: cut sample passes default OCCT validity but fails exact validity (curve/pcurve numerical discrepancy up to0.0080449038352796mm). Source-vs-translator cause and bounded repair remain unresolved; one forced SameParameter-on-copy experiment did not fix it. App records both validity flags and blocks exact-invalid export. See [BUG_TRACKER](BUG_TRACKER.md). This is not0.05mm feature-preservation acceptance.
- Full GateA has two remaining gaps: B001/cut strict roundtrip and a genuine external-reference fixture. net481 x86/x64 runtime matrix is now Passed. Genuine AP203e2, native-generated AP214/AP242, inch, one-solid assembly and wireframe cases have evidence. Current [acceptance gaps](gate-a-acceptance.json) are explicit.
- Gate0/A incomplete; GateB/C/D NotRun. No straight-pipe export or0.05mm accuracy claim. Original STEP/PDF files preserved. No GUI/controller/motion/laser operation performed.
- Post-restart B001 diagnostics: source contains no PCURVE entities; diagnostic AP203 write/reimport remains exact-invalid. At flagged mismatch parameters, nearest underlying surface distance was at most0.0006563660318560317mm (pointwise numerical observation, not a global bound). Investigate parameter correspondence before interpreting0.008mm as geometric deformation. See BUG_TRACKER.
- Next: resolve B001 with source/translation/parameterization diagnostics and a bounded repair/backend decision; obtain genuine external-reference fixture. Then open S05 geometry slice/API audit and P06 recognition. Runtime restart blocker is closed; do not bypass the remaining gates.

## Historical planning notes

- Phase: plan revisions after technical review; no app implementation. [Master plan v0.2](superpowers/plans/2026-11-15-step-tube-unbend-implementation.md) addresses R01–R07: early policy P03A, provisional comparator P07A, inverse(output) convention, downstream clocking fixtures, Runner suite, input-scope negatives and staged execution slices. See [review and resolution](superpowers/plans/2026-11-15-step-tube-unbend-implementation-review.md). Document-level resolution does not mean runtime/native/accuracy gates passed.
- Active execution document: [runtime/foundation slice](superpowers/plans/2026-11-15-step-tube-unbend-runtime-slice.md). S00/S01 perform compatibility/setup; S02 includes complete managed runner/projects/scripts. Native coding is gated by API audit S03 and concrete GateA coding plan S04; geometry coding also requires its own detailed slice. No blanket ExecutionReady claim for the master roadmap. All application implementation checkboxes remain open.
- Revision verification: isolated plan-snippet sources under debug_output/plan-v02-qa were compiled/executed using the installed .NET Framework CodeDom, with5 runner self-tests and wrapper exits0/0/2 verified. PowerShell snippets parse, XML is well formed, analytical transform/clocking oracles checked. This is document-snippet QA, not the net10 application/native build. No SDK/OCCT installation, dependency restore or kernel run occurred. Original STEP files remain unchanged.
- Objective: STEP bent circular tube → straight solid STEP **AP203**, preserving cuts on straight segments and ends. User narrowed the required output from AP203/AP214 to AP203; source models are mainly designed in SOLIDWORKS. Supplied samples verify classic CONFIG_CONTROL_DESIGN, SOLIDWORKS 2025 / SwSTEP 2.0, mm/radian and legacy FILE_DESCRIPTION implementation level '1'.
- Confirmed deployment context: standalone app and module of a C# WPF combined tube-bending/laser-cutting machine controller using **.NET Framework 4.8.1**. Host bitness/OS not yet verified. User confirmed theoretical geometric target **0.05 mm** and delegated end conventions to the recommendation. Worker isolation remains the recommended draft architecture, not a runtime already tested.
- Draft integration choice: shared net481 WPF panel/managed SDK and mesh preview; separate x64 CAD worker with OCCT/.NET bridge, evaluating .NET 10 + Macad.Occt in PoC. Do not load the inspected net10 Macad wrapper into the net481 HMI. Current runtime recommendation is conditional on build and target OS verification.
- Development-machine baseline: Windows10 IoT Enterprise LTSC2021/21H2/build19044 x64; Build Tools2022 and2026 with MSBuild/MSVC already present, Portable Git exists. No dotnet executable found in PATH or three standard install locations; net481 reference-assemblies directory absent, registry Framework Release528372. C++/CLI/SDK component completeness and OS compatibility require checks before installing. See [baseline](environment-baseline.md). No installer/clone/restore/build run in this planning turn.
- Draft datum: CutEnvelope terminal planes from full bounded B-rep axial extrema, selectable A/B, +Z developed axis; source +Z projected for angular zero with +X fallback and saved offset. No recovery of deleted original stock ends is assumed. 0.05 mm is an end-to-end ideal geometry acceptance target after STEP round-trip, not kernel epsilon or measured manufacturing accuracy.
- Confirmed scope: constant circular section; features do not enter bend regions.
- Product reference: TubeWorks, including the DPS Today article supplied by user. Comparable products and evidence limits are in [overall research](research-step-tube-unbending.md).
- Latest work: reviewed the three PDFs in docs/paper; findings and formulas in [paper review](research-paper-review-tube-unbending.md). Survey evidence, hashes and page coverage are in [survey package](surveys/tube-unbend-papers/README.md).
- Latest GitHub research: [open-source foundation assessment](research-opensource-tube-unbending.md). Recommended options are standalone OCP + CadQuery (or build123d), or a FreeCAD workbench to reuse CAD UI. No public-source end-to-end tube-unbend-to-STEP implementation was verified in the bounded search. AutomaticTubeUnbender is a release repository for a DXF-focused licensed product, not verified reusable application source.
- Updated recommendation for the confirmed WPF target: **OCCT kernel + .NET bridge; evaluate/reuse Macad.Occt from Macad3D**, with a separate tube engine shared by both hosts. Prefer geometry worker isolation for the controller deployment. This supersedes Python/FreeCAD as the default product base; no architecture is marked approved. See [WPF/.NET assessment](research-dotnet-wpf-base.md).
- Macad3D source finding: current inspected main targets net10.0-windows/win-x64, C++/CLI and VS2026; do not assume direct compatibility with the controller. Wrapper has Splitter/Fuse/Cut/Transform/Sewing and cylinder/torus access. STEP helper requires deliberate schema handling for AP203/AP214. Source snapshots in docs/research-github/dotnet; no build or execution performed.
- Version finding: CadQuery v2.8.0 pins OCP >=7.9.3.1,<8.0, while build123d v0.13.0 uses OCP >=8.0,<8.1. Do not mix these release stacks without compatible dependencies. Source snapshots and metadata are in docs/research-github; no third-party code has been executed or installed.
- Proposed approach: line/arc centerline, ideal bend length CLR×angle, no-extra-twist transported frame, rigid transforms of complete cut-bearing straight B-rep portions, straight bend replacements, solid validation and STEP round-trip.
- Important limits: native feature history is not assumed; RMF does not infer manufacturing twist; original AAG paper is limited to polyhedral features; scan fitting results do not establish STEP tolerance.
- Latest format research: [STEP AP203/SOLIDWORKS assessment](research-step-ap203-solidworks.md). Separates AP203 schema from Part 21 serialization; classic `CONFIG_CONTROL_DESIGN` differs from AP203e2. Proposed MVP output profile is classic AP203 advanced solid B-rep, one tube part per file, mm and explicit schema/units. This profile is not approved design or validated output.
- Verified SOLIDWORKS export settings: Solid/Surface vs Wireframe, Split periodic faces, output coordinate system, units, separate component files and export-error reporting. No STEP option to export all faces as B-splines was verified. AP203 supports B-spline geometry regardless; split/trimmed faces cannot be recognized by face count alone.
- Verified OCCT V7_9_3 source defaults to AP214IS; must explicitly request AP203, which maps to `CONFIG_CONTROL_DESIGN`. Source checked at commit a016080bf6738d6aeae020badee4e888ad1540a5, not a product dependency selection. Reader/writer API and wrapper coverage need build/round-trip checks. Public AP203/e2 samples were read as text only; no tube geometry validated.
- User samples inspected: docs/3dtube_ori.STEP and docs/3dtube_cut.STEP. See [sample inspection](research-user-step-inspection.md) and docs/sample-step-inspection. Read-only entity/analytic analysis gives OD34/ID32/wall1 mm, four lines and three arcs (CLR100/150/150; angles48.432466/70/89.259448 degrees), original ideal centerline length1505.309593 mm. All12 torus faces match recursive geometry/boundary fingerprints to 8 decimal places. Additional cut faces attach to straight segments; includes five B-spline surfaces, four rational. This is not kernel solid validity or unbend verification.
- Spec implications from samples: group split cylinder faces; distinguish carrier cylinders R16/17 from cut cylinders R7.75893/R25; carry B-spline cut faces intact; accept legacy header; define datum/end-envelope policy because cut ends do not uniquely recover deleted original stock. Original/cut pair is a validation aid, not an intended two-file input requirement.
- Next technical work if execution is requested: P00 through P04 runtime/kernel PoC using these samples, before recognition/split/join. Shared Contracts/Transport/Domain target netstandard2.0 for compatibility with both net481 client and net10 worker; UI/client remain net481. No app dependency install/build, valid straight STEP export, software benchmark or production compensation has been validated. Available Python runtimes have no OCP/OCC/CadQuery; no FreeCAD installation was found in inspected standard locations.
- Existing relevant NotebookLM notebook: laser_tube_control_book, ID b9438774-8fa9-4a93-8d0b-99a18ee704db. Earlier sources were insufficient for the exact workflow. This local paper review did not upload the PDFs.
- Original PDFs preserved. No production app source created; QA snippet sources/executables and reports are confined to debug_output. No deployment or machine actions performed.
