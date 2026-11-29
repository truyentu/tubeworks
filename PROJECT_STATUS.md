# Tube Works — Project Status & Delivery Checkpoint

**Updated:** 2026-11-29 (Asia/Bangkok)  
**Active Milestone:** **100% Complete (`P00–P24`, Gates 0/A/B/C/D + SOLIDWORKS STEP Assembly / Multi-Body Import, Solid-Core `ID = 0` Outer-Skin YBC & Assumed Wall `t` Unbend, Right-Handed `SE(3)` BOM, Streamlined Dual-Viewport HMI, In-Session Auto-Convert & `Convert All` Cache, Zero-Jump Assembly Camera Lock, BOM `×Qty` Twin Highlight & Parallel `+Z` BOM Rack View Passed — `Check.ps1 -Suite All` 351/351 Pass, Exit 0)** ✅  
**Detailed Engineering History:** See [`docs/PROJECT_STATUS.md`](docs/PROJECT_STATUS.md), [`docs/superpowers/specs/2026-11-29-p24-streamlined-hmi-on-demand-cache-design.md`](docs/superpowers/specs/2026-11-29-p24-streamlined-hmi-on-demand-cache-design.md), [`docs/superpowers/plans/2026-11-29-p24-streamlined-hmi-on-demand-cache.md`](docs/superpowers/plans/2026-11-29-p24-streamlined-hmi-on-demand-cache.md), [`docs/superpowers/specs/2026-11-29-p23-multi-tube-parallel-rack-view-design.md`](docs/superpowers/specs/2026-11-29-p23-multi-tube-parallel-rack-view-design.md), [`docs/superpowers/specs/2026-11-29-p22-solid-core-unbend-and-batch-preview-cache-design.md`](docs/superpowers/specs/2026-11-29-p22-solid-core-unbend-and-batch-preview-cache-design.md), [`docs/p21-step-assembly-empirical-survey.md`](docs/p21-step-assembly-empirical-survey.md), and [`docs/ui-drafts/APPROVED_UI_BASELINE.md`](docs/ui-drafts/APPROVED_UI_BASELINE.md)

---

## 1. Final Verified Matrix (`Check.ps1 -Suite All -Configuration Release`)

| Subsystem | Phase | Status | Verified Evidence |
|---|---|---|---|
| **Runtime, Dual-Mode STEP Assembly Preflight & Named Pipes IPC** | `P00–P04`, `P21–P22` (Gate A) | ✅ Passed | `Runner` **5/5** + `GateA` **38/38** (`Kernel` **26/26** incl. classic 1-part `GateA.*` + `InspectAssemblyProfile` dual-mode `ABSR.items`, `MAPPED_ITEM / REPRESENTATION_MAP`, ISO 10303-42 / 10303-43 `CARTESIAN_TRANSFORMATION_OPERATOR_3D` & `NAUO/CDSR` across `AP203`/`AP203e2`/`AP214`/`AP242`, `2,500,000` record ceiling & external-ref/cycle block + `net10`/`net481-x86`/`net481-x64` clients **4** each) |
| **Core Unbend, Solid-Core (`ID = 0`) Carrier Recognition, 3-Stage Triage, `SE(3)` BOM & Analytical YBC** | `P05–P10`, `P18`, `P21–P22` (Gate B) | ✅ Passed | `Policy` **5/5**, `Math` **8/8**, `Support` **11/11**, `Carrier` **20/20** (incl. `SolidCoreCarrierRecognizer` material-normal `nMat · rad > 0` outer-skin carrier + canonical butt-weld split for closed 360° hoops `cang truoc` 8 bends / `can_sau` 4 bends + `mix_type[34]` hoop w/ 2 welded tabs; `tube_only.STEP` `19` solids → `13` hollow + `6` `IsSolidCoreOrigin` promotable to `19/19` tubes & `12` `SE(3)` BOM groups; `mix_type.STEP` `147` solids → `25` hollow + `6` `IsSolidCoreOrigin` + `116 NonTube` w/ `0` false positives; `det(R)=-1` mirror separation), `Scope` **6/6**, `Datum` **9/9**, `Comparator` **5/5**, `Partition` **13/13**, `Unbend` **8/8**, `Join` **18/18** |
| **100% Face Adoption, Analytical 5-Stage Budget & Managed-Parallel Interval Bounds** | `P11–P12`, `P20–P21` (Gate C) | ✅ Passed | **`79/79` (`100%`)** `3dtube_cut.STEP` faces & **`100%`** face adoption + analytical 5-stage budget **`<= 0.05 mm`** across all `13/13` hollow tubes of `tube_only.STEP` and `25/25` hollow tubes of `mix_type.STEP`; `Validation` **108/108**, `P12` **4/4** |
| **Worker AP203 Publication, Solid-Core Assumed-Wall Unbender, Ghost Mesh & Batch Straight Cache** | `P12–P13`, `P18–P19`, `P21–P22` | ✅ Passed | `Preview` **2/2**, `RoundTrip` **12/12** (`6` kernel + `2 × 3` clients incl. `SolidCoreUnbender` `+Z` solid straightening + analytical coaxial bore cut `ID = OD - 2t`, `+0.03 mm` coaxial notch-tangency opening on `42.2 960`, `Solid Rod (t = 0)` mode, `AssumedWallOverrides` `SE(3)` BOM promotion & reset, 1-part `ID = 0` AP203 STEP support, and `BatchUnbendAssembly` persisting `preview-straight-batch-<solidIdx>.json` + `[Assumed Wall t=...]` / `SolidCoreAssumedWall` provenance) |
| **Streamlined Dual-Viewport `net481` HMI, In-Session Auto-Convert & `Convert All` Cache, Zero-Jump Camera, Twin X-Ray & `+Z` Rack** | `P14–P15`, `P18–P19`, `P21–P24` | ✅ Passed | `Wpf` **57/57** (`19/19 × 3` runtimes); single full-height `BOM ×Qty` Explorer with session cache indicators (`○ Uncached` / `● Cached 0 ms`), `SelectAndAutoConvertSolidAsync` & `ConvertAllAndCacheAsync` (auto-promoting `ID = 0` rods with default `Wall t` without SaveFileDialog interruption), `SE(3)` BOM twin Cobalt-Sky X-Ray highlight & clickable `ID = 0` 3D rods, strict Left Viewport full-assembly camera & pixel-height preservation across part clicks / `ID = 0` context refreshes / `Full Frame` / `YBC` drawer transitions, inline `End A/B` & `Rotate` controls, collapsible `Diagnostics ▾` popover, zero-worker-submit `ExportAssemblyPackageAsync`, and staggered non-overlapping `#01 ×Qty` rack tags |
| **Fault-Injection, Cache Lifecycle, Parallel Cancel & Release Packaging** | `P16–P17`, `P19–P24` (Gate D) | ✅ Passed | `Recovery` **22/22** (`4` kernel + `6 × 3` client runtimes incl. default `MaxJobsPerSession = 64` rollover & workstation `--max-jobs 512`); `scripts/Package.ps1` stages isolated `Standalone-net481-x64` & `ControllerSdk-net481` (`0` native/OCCT refs verified across all `net481` `x86`/`x64` binaries) with live `--probe` |

- **Latest Unfiltered Full-Suite Summary (`Exit 0`):** `debug_output/checks/20261129T095959486-f683d8fc019a43f188fbd21cb564cb96/summary.json` (**351/351 passed, 0 failures, 0 NotRun**).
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

# 2. Run full 351-case product verification matrix (exits 0)
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Check.ps1 -Suite All -Configuration Release

# 3. Run performance benchmark suite
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Benchmark.ps1 -Configuration Release -Output debug_output/benchmarks/optimized-p20-parallel.json

# 4. Stage & verify distributable release bundles under artifacts/release/
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Package.ps1 -Configuration Release
```

- **Distributable Bundles:** `artifacts/release/Standalone-net481-x64/` and `artifacts/release/ControllerSdk-net481/` (`artifacts/release/package-manifest.json`).
- **Documentation:** [`docs/integration-guide.md`](docs/integration-guide.md), [`docs/release-checklist.md`](docs/release-checklist.md), [`docs/third-party-notices.md`](docs/third-party-notices.md).
