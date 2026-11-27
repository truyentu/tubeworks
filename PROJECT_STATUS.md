# Tube Works — Project Status & Delivery Checkpoint

**Updated:** 2026-11-27 (Asia/Bangkok)  
**Active Milestone:** **100% Complete (`P00–P20`, Gates 0/A/B/C/D + SOLIDWORKS Light Dual-Viewport YBC Workstation + Session-Cached & Managed-Parallel Interval Bounds Optimization Passed — `Check.ps1 -Suite All` 317/317 Pass, Exit 0)** ✅  
**Detailed Engineering History:** See [`docs/PROJECT_STATUS.md`](docs/PROJECT_STATUS.md), [`docs/superpowers/plans/2026-11-27-p20-managed-parallel-interval-bounds.md`](docs/superpowers/plans/2026-11-27-p20-managed-parallel-interval-bounds.md), and [`docs/ui-drafts/APPROVED_UI_BASELINE.md`](docs/ui-drafts/APPROVED_UI_BASELINE.md)

---

## 1. Final Verified Matrix (`Check.ps1 -Suite All -Configuration Release`)

| Subsystem | Phase | Status | Verified Evidence |
|---|---|---|---|
| **Runtime, Preflight & Named Pipes IPC** | `P00–P04` (Gate A) | ✅ Passed | `Runner` **5/5** + `GateA` **37/37** (`Kernel` 25 + `net10`/`net481-x86`/`net481-x64` clients 4 each) |
| **Core Unbend, Exact-Valid Join & Analytical YBC** | `P05–P10`, `P18` (Gate B) | ✅ Passed | `Policy` **5/5**, `Math` **8/8**, `Support` **11/11**, `Carrier` **16/16**, `Scope` **6/6**, `Datum` **9/9**, `Comparator` **5/5**, `Partition` **13/13**, `Unbend` **8/8**, `Join` **18/18** |
| **100% Face Adoption, Analytical 5-Stage Budget & Managed-Parallel Interval Bounds** | `P11–P12`, `P20` (Gate C) | ✅ Passed | **`79/79` (`100%`)** raw STEP faces (`10/10` Plane incl. Circle/BSpline trims) & **`43/43` (`100%`)** joined straight cut faces adopted; analytical 5-stage budget **`0.043841 mm`** (`A@0°`) / **`0.044728 mm`** (`B@45°` w/ raw source facts) `<= 0.05 mm`; bit-for-bit deterministic `MaxDegreeOfParallelism = 4` outside OCCT lock (`Validation` **107/107**, `P12` **4/4**) |
| **Worker AP203 Publication, Session Cache, Preview & YBC Export** | `P12–P13`, `P18–P19` | ✅ Passed | `Preview` **2/2**, `RoundTrip` **8/8** (`5` kernel incl. `CadInputSessionCache` `BRepBuilderAPI_Copy` isolation/LRU/mutation/cancel + `CalYBC.json`/`.csv` + `net10`/`net481-x86`/`net481-x64` clients) |
| **SOLIDWORKS Light Dual-Viewport `net481` WPF & YBC Highlight** | `P14–P15`, `P18–P19` | ✅ Passed | `Wpf` **33/33** (`11/11 × 3` runtimes); Dual 3D `MeshPresenter` (`Source` & `+Z Straight`), background worker pre-warm + adaptive polling, 8-column `YBC BENDING TABLE` with simultaneous `Y`/`B` highlight; `Tube.Standalone.exe` & `Tube.HostStub.exe` (`x86` `0x014c` & `x64` `0x8664`) build `0 warnings, 0 errors` |
| **Fault-Injection, Cache Lifecycle, Parallel Cancel & Release Packaging** | `P16–P17`, `P19–P20` (Gate D) | ✅ Passed | `Recovery` **22/22** (`4` kernel incl. mid-flight parallel cooperative cancellation + `6 × 3` client runtimes incl. file-switch, content SHA-256 mutation, mid-flight P11H `Cancel`, supersede storm & 64-job session rollover); `scripts/Package.ps1` stages isolated `Standalone-net481-x64` & `ControllerSdk-net481` bundles with verified SHA-256 & live `--probe` |

- **Latest Unfiltered Full-Suite Summary (`Exit 0`):** `debug_output/checks/20261127T131945277-8e6166d45188476eb93031148f5e27e6/summary.json` (**317/317 passed, 0 failures, 0 NotRun**).
- **Performance Profiling & Benchmarks (`scripts/Benchmark.ps1`):**
  - Reports: `debug_output/benchmarks/baseline.json`, `debug_output/benchmarks/optimized-verified.json` (P19a), `debug_output/benchmarks/optimized-post-directional.json` (P19b), `debug_output/benchmarks/optimized-p20-parallel.json` (P20).
  - Key P20 gains (`MaxDegreeOfParallelism = 4` Two-Phase Snapshot-Then-Parallel-Evaluate): `3dtube_cut.STEP` **Full Audit E2E** reduced to **`77,422.0 ms`** (**`2.25×`** vs Baseline `174,076.7 ms`, **`1.58×`** vs P19a `122,184.0 ms`, **`2.89×`** vs P19b `223,467.5 ms`); `1_ImportForProcessing` (`cut_audit_cold` / `warm` homotopy) reduced to **`41,498.6 ms` / `41,625.2 ms`** (**`4.38×` / `4.16×`** vs Baseline `181,732.6 ms` / `172,960.2 ms`); `5_GeometryVerifier_Verify` (`cut_audit_cold`) reduced to **`4,283.6 ms`** (**`4.15×`** vs Baseline `17,773.3 ms`).

---

## 2. Architecture & Honest Certification Policy

- **Strict Process, Native & OCCT Thread Isolation:** `Tube.Wpf`, `Tube.Standalone`, and `Tube.HostStub` target `.NET Framework 4.8.1` with **zero native/OCCT references**, communicating over local `CurrentUserOnly` Named Pipes with `Tube.Worker.exe` (`.NET 10.0-windows` `win-x64` + `Macad.Occt` / OCCT 7.9.1). Inside `Tube.Cad`, all native/C++/CLI OCCT topology and geometry access executes strictly single-threaded inside `CadSession.Run` (Phase 1), while pure-managed interval/rational enclosures (`DirectionalBounds`, `BoundedFaceComparer`, `TrimHomotopyBounds`) evaluate deterministically across up to `4` managed threads (`ParallelIntervalExecutor`) on immutable `ManagedGeometrySnapshots` (Phase 2).
- **Analytical 5-Stage Error Budget:** All proxy tolerances in `ErrorBudgetLedger` have been replaced with outward interval/continuous bounds across all 5 stages (`raw-step-transfer`, `normalization-material`, `source-carrier-datum`, `unbend-assembly-material`, `p12-step-transfer`). Because OCCT C++ Part 21 text-to-entity parsing remains conditional on AP203 preflight, jobs honestly report `State = JobState.Unverified` (`CertificationStatus = "AnalyticalBudgetWithinTarget_ConditionalStepTransfer"` when `AuditClosedReferences = true`, or `"FastMode_HomotopyAuditSkipped_Unverified"` in fast mode).
- **Preserved Legacy Folder:** `src/Tube.Gui` is preserved untouched on disk (per file-preservation rules) and excluded from `TubeWorks.sln`; use `Tube.Standalone` and `Tube.Wpf` instead.

---

## 3. Building, Verifying, Benchmarking & Packaging

```powershell
# 1. Build entire solution + net481 (x86/x64) verification targets (0 errors, 0 warnings)
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Build.ps1 -Configuration Release

# 2. Run full 317-case product verification matrix (exits 0)
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Check.ps1 -Suite All -Configuration Release

# 3. Run performance benchmark suite
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Benchmark.ps1 -Configuration Release -Output debug_output/benchmarks/optimized-p20-parallel.json

# 4. Stage & verify distributable release bundles under artifacts/release/
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Package.ps1 -Configuration Release
```

- **Distributable Bundles:** `artifacts/release/Standalone-net481-x64/` and `artifacts/release/ControllerSdk-net481/` (`artifacts/release/package-manifest.json`).
- **Documentation:** [`docs/integration-guide.md`](docs/integration-guide.md), [`docs/release-checklist.md`](docs/release-checklist.md), [`docs/third-party-notices.md`](docs/third-party-notices.md).
