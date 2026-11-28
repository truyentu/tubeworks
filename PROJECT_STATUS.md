# Tube Works — Project Status & Delivery Checkpoint

**Updated:** 2026-11-29 (Asia/Bangkok)  
**Active Milestone:** **100% Complete (`P00–P21`, Gates 0/A/B/C/D + SOLIDWORKS STEP Assembly / Multi-Body Import, 3-Stage Triage, Right-Handed `SE(3)` BOM, Translucent Ghost Context, Independent `Y`/`B` & 3D Segment Picking, Unified Batch Unbend & Visual Audit Passed — `Check.ps1 -Suite All` 337/337 Pass, Exit 0)** ✅  
**Detailed Engineering History:** See [`docs/PROJECT_STATUS.md`](docs/PROJECT_STATUS.md), [`docs/p21-step-assembly-empirical-survey.md`](docs/p21-step-assembly-empirical-survey.md), [`docs/superpowers/plans/2026-11-28-p21-step-assembly-design-and-plan.md`](docs/superpowers/plans/2026-11-28-p21-step-assembly-design-and-plan.md), [`docs/superpowers/plans/2026-11-27-p20-managed-parallel-interval-bounds.md`](docs/superpowers/plans/2026-11-27-p20-managed-parallel-interval-bounds.md), and [`docs/ui-drafts/APPROVED_UI_BASELINE.md`](docs/ui-drafts/APPROVED_UI_BASELINE.md)

---

## 1. Final Verified Matrix (`Check.ps1 -Suite All -Configuration Release`)

| Subsystem | Phase | Status | Verified Evidence |
|---|---|---|---|
| **Runtime, Dual-Mode STEP Assembly Preflight & Named Pipes IPC** | `P00–P04`, `P21` (Gate A) | ✅ Passed | `Runner` **5/5** + `GateA` **38/38** (`Kernel` **26/26** incl. classic 1-part `GateA.*` + `InspectAssemblyProfile` dual-mode `ABSR.items`, `MAPPED_ITEM / REPRESENTATION_MAP`, ISO 10303-42 / 10303-43 `CARTESIAN_TRANSFORMATION_OPERATOR_3D` (incl. `RRWT` `!rep1IsChild` inversion, mixed-unit `INCH -> MM`, `det = -1` mirror & OCCT `OcctWorldTransform` alignment) & `NAUO/CDSR` across `AP203`/`AP203e2`/`AP214`/`AP242`, `2,500,000` record ceiling & external-ref/cycle block + `net10`/`net481-x86`/`net481-x64` clients **4** each) |
| **Core Unbend, 3-Stage Assembly Triage, `SE(3)` BOM & Analytical YBC** | `P05–P10`, `P18`, `P21` (Gate B) | ✅ Passed | `Policy` **5/5**, `Math` **8/8**, `Support` **11/11**, `Carrier` **19/19** (incl. `tube_only.STEP` `19` solids → `4 Bent + 9 Straight + 6 Warnings + 0 NonTube`, `8` `SE(3)` BOM groups; `mix_type.STEP` `147` solids → `4 Bent + 21 Straight + 6 Warnings + 116 NonTube` with `0` false positives, `10` `SE(3)` BOM groups; 2-level `AP214 NAUO`, `RRWT` `CTO_3D`, partial-transfer spatial centroid matching & `MAPPED_ITEM` `IsPartner` fast-path + world-baked `Identity`; `det(R)=-1` mirror chirality separation; Force-Inspect non-tube trap rejection, twin `SE(3)` BOM merge & cold-worker `ForceOverrideSolidIndices` promotion), `Scope` **6/6**, `Datum` **9/9**, `Comparator` **5/5**, `Partition` **13/13**, `Unbend` **8/8**, `Join` **18/18** |
| **100% Face Adoption, Analytical 5-Stage Budget & Managed-Parallel Interval Bounds** | `P11–P12`, `P20–P21` (Gate C) | ✅ Passed | **`79/79` (`100%`)** `3dtube_cut.STEP` faces & **`100%`** face adoption + analytical 5-stage budget **`<= 0.05 mm`** across all `13/13` hollow tubes of `tube_only.STEP` and `25/25` hollow tubes of `mix_type.STEP` (incl. `U = π` 2-edge fishmouth seam fix, unrebuilt planar `Geom2d_Circle`/`Geom2d_Ellipse` Stage 2 closure, tilted ruled cylinder directional bounds & `MaxToleranceMm > 0.00125 mm` `QualityFailure` guard); `Validation` **108/108**, `P12` **4/4** |
| **Worker AP203 Publication, Composite Session Cache, Adaptive Ghost Mesh & Unified Batch Unbend** | `P12–P13`, `P18–P19`, `P21` | ✅ Passed | `Preview` **2/2**, `RoundTrip` **11/11** (`5` kernel + `2 × 3` `net10`/`net481-x86`/`net481-x64` clients incl. `AssemblySessionCache`, `(InputSha256, SolidIndex)` `CadInputSessionCache` `maxEntries=32` w/ in-RAM `RawSourceShapeForAudit` upgrade, Rossignac–Borrel adaptive Ghost clustering `<= 35,000` `NonTube` tris, refreshed `preview-assembly-context.json` on both `PreviewDatum` & `UnbendExport` promotion, and 1-job `BatchUnbendAssembly` w/ `JobStatus` progress, `<CleanPartName>_Qty<N>_straight_<End>_deg<Offset>.step` + `.CalYBC.json` + `.csv` + `Assembly_CutList_BOM.csv` & clean mid-batch cancel cleanup) |
| **SOLIDWORKS Light Dual-Viewport `net481` WPF, Assembly Explorer, Ghost Raycast & Independent `Y`/`B` Picking** | `P14–P15`, `P18–P19`, `P21` | ✅ Passed | `Wpf` **45/45** (`15/15 × 3` runtimes); 1-part (`AP203` & `AP214`) auto-collapsed Card `1B`; multi-body Assembly Explorer (`BOM` / `Tubes` / `⚠ Warn` / `Ghost` segmented filter tabs + numeric `BOM-01..BOM-N` order + `L={3:0.0} mm` subtitle + `Loading...` import badge + search + `"Force Inspect as Tube"` w/ stale-viewport/YBC split-brain guard, `ID=0` rollback, live E2E Ghost promotion & cold-rollover persistence); MILCore Z-order (`_contentGroup < _overlayGroup < _ghostGroup`, `BackMaterial=null`) + priority `LMB` raycast piercing `_ghostNonTubeContextModel` to hit `Markers A/B`, `Feed Y` / `Bend B` segments & other chassis tubes; independent `FeedOnly` / `BendOnly` / `StepBoth` cell & 3D picking |
| **Fault-Injection, Cache Lifecycle, Parallel Cancel & Release Packaging** | `P16–P17`, `P19–P21` (Gate D) | ✅ Passed | `Recovery` **22/22** (`4` kernel + `6 × 3` client runtimes incl. default `MaxJobsPerSession = 64` rollover & workstation `--max-jobs 512`); `scripts/Package.ps1` stages isolated `Standalone-net481-x64` & `ControllerSdk-net481` (`0` native/OCCT refs verified across all `net481` `x86`/`x64` binaries) with live `--probe` |

- **Latest Unfiltered Full-Suite Summary (`Exit 0`):** `debug_output/checks/20261128T173151098-8b3ecfcf4ced4d71bfc3f0d091ed88aa/summary.json` (**337/337 passed, 0 failures, 0 NotRun**).
- **Performance Profiling & Benchmarks (`scripts/Benchmark.ps1` & Empirical Assembly Probes):**
  - Single-part P20 reports: `debug_output/benchmarks/baseline.json`, `debug_output/benchmarks/optimized-verified.json` (P19a), `debug_output/benchmarks/optimized-post-directional.json` (P19b), `debug_output/benchmarks/optimized-p20-parallel.json` (P20 — `3dtube_cut.STEP` Full Audit E2E **`77,422.0 ms`**, **`2.25×`** vs Baseline).
  - P21 Assembly Triage & Ghost Mesh (`docs/p21-step-assembly-empirical-survey.md`): 3-stage triage classifies `147` solids of `mix_type.STEP` (`30.54 MiB`, `318,681` records) in **`~0.65 s`** after cold OCCT read (eliminating the `~238.9 s` blind normalization bottleneck, `> 350×` faster) while compressing `491,379` `NonTube` triangles down to **`<= 35,000`** Ghost triangles (`< 52 ms`).

---

## 2. Architecture & Honest Certification Policy

- **Strict Process, Native & OCCT Thread Isolation:** `Tube.Wpf`, `Tube.Standalone`, and `Tube.HostStub` target `.NET Framework 4.8.1` (`x86` & `x64`) with **zero native/OCCT references**, communicating over local `CurrentUserOnly` Named Pipes with `Tube.Worker.exe` (`.NET 10.0-windows` `win-x64` + `Macad.Occt` / OCCT 7.9.1). Inside `Tube.Cad`, all native/C++/CLI OCCT topology and geometry access executes strictly single-threaded inside `CadSession.Run` (Phase 1), while pure-managed interval/rational enclosures (`DirectionalBounds`, `BoundedFaceComparer`, `TrimHomotopyBounds`) evaluate deterministically across up to `4` managed threads (`ParallelIntervalExecutor`) on immutable `ManagedGeometrySnapshots` (Phase 2).
- **Industrial STEP Assembly Safety (`SE(3)` Chirality & No Invented Wall `t`):** Classic 1-part `StepDocument.CheckInputProfile()` and `StepGateway.Import()` remain 100% locked to single-body `CONFIG_CONTROL_DESIGN` (`GateA.*` preserved), while `StepDocument.InspectAssemblyProfile()` + `AssemblyStepGateway` handle flattened SOLIDWORKS multi-body (`0 NAUO`, exact `ABSR.items` order) and hierarchical `.SLDASM` (`NAUO/CDSR`, `IsPartner()` fast-path + world-baked `Identity` locations) across `AP203 / AP203e2 / AP214 / AP242` while blocking all external file references. Solid-core swept rods (`ID = 0`) and blind-bore parts are isolated in `⚠ Warnings` (never inventing wall thickness `t`), and `AssemblyBomGrouper` enforces right-handed `det(R) = +1` `SE(3)` congruence so mirror-symmetric Left/Right tubes (`det = -1`) never merge into one BOM cut-list item.
- **Analytical 5-Stage Error Budget:** All proxy tolerances in `ErrorBudgetLedger` have been replaced with outward interval/continuous bounds across all 5 stages (`raw-step-transfer`, `normalization-material`, `source-carrier-datum`, `unbend-assembly-material`, `p12-step-transfer`). Because OCCT C++ Part 21 text-to-entity parsing remains conditional on STEP preflight, jobs honestly report `State = JobState.Unverified` (`CertificationStatus = "AnalyticalBudgetWithinTarget_ConditionalStepTransfer"` when `AuditClosedReferences = true`, or `"FastMode_HomotopyAuditSkipped_Unverified"` in fast mode).
- **Preserved Legacy Folder:** `src/Tube.Gui` is preserved untouched on disk (per file-preservation rules) and excluded from `TubeWorks.sln`; use `Tube.Standalone` and `Tube.Wpf` instead.

---

## 3. Building, Verifying, Benchmarking & Packaging

```powershell
# 1. Build entire solution + net481 (x86/x64) verification targets (0 errors, 0 warnings)
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Build.ps1 -Configuration Release

# 2. Run full 337-case product verification matrix (exits 0)
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Check.ps1 -Suite All -Configuration Release

# 3. Run performance benchmark suite
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Benchmark.ps1 -Configuration Release -Output debug_output/benchmarks/optimized-p20-parallel.json

# 4. Stage & verify distributable release bundles under artifacts/release/
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Package.ps1 -Configuration Release
```

- **Distributable Bundles:** `artifacts/release/Standalone-net481-x64/` and `artifacts/release/ControllerSdk-net481/` (`artifacts/release/package-manifest.json`).
- **Documentation:** [`docs/integration-guide.md`](docs/integration-guide.md), [`docs/release-checklist.md`](docs/release-checklist.md), [`docs/third-party-notices.md`](docs/third-party-notices.md).
