# Tube Works

**STEP AP203 Bent Circular Tube Unbending, Analytical YBC Schedule & Dual-Viewport SOLIDWORKS Light WPF Workstation**

[![Milestone](https://img.shields.io/badge/Milestone-P00--P20%20Complete-brightgreen)](PROJECT_STATUS.md)
[![Checks](https://img.shields.io/badge/Check.ps1%20All-317%2F317%20Pass-brightgreen)](PROJECT_STATUS.md)
[![Build](https://img.shields.io/badge/Release%20Build-0%20Errors%20%7C%200%20Warnings-blue)](scripts/Build.ps1)

---

## Overview

Tube Works unbends circular bent tubes with laser cuts from classic **STEP AP203 (`CONFIG_CONTROL_DESIGN`, mm)** into an exact-valid closed **+Z straight solid B-rep**, while computing closed-loop **analytical YBC bending schedules** (`CalYBC.json` / `.csv`) and an outward **5-stage analytical error budget** (`<= 0.05 mm`).

### Key Capabilities (`P00–P20`)
- **Strict Process & Native Isolation:** Pure-managed `.NET Framework 4.8.1` (`x86` & `x64`) host & WPF UI (`Tube.Wpf`, `Tube.Standalone`, `Tube.HostStub`) with **zero native/OCCT references**, communicating over local `CurrentUserOnly` Named Pipes with an isolated `.NET 10.0-windows` (`win-x64`) CAD worker (`Tube.Worker.exe` + `Macad.Occt` / OCCT 7.9.1).
- **Geometry & Analytical Verification Pipeline:** Automatic hollow-tube carrier recognition (`Line`/`Arc` OD/ID/CLR), `CutEnvelope` datum resolution, topology-local partition, rigid straight unbend + annular bend replacement, exact-valid solid join (`43/43` faces adopted, preserving B-spline cut walls), and AP203 round-trip verification.
- **Two-Phase Managed Parallel Interval Bounds (`P20`):** Single-threaded OCCT snapshot extraction inside `CadSession.Run` (Phase 1) paired with bit-for-bit deterministic 4-thread managed evaluation (`ParallelIntervalExecutor`) across `DirectionalBounds`, `BoundedFaceComparer`, and `TrimHomotopyBounds` (Phase 2), cutting `3dtube_cut.STEP` Full Audit E2E runtime from `174.1 s` to **`77.4 s`** (`2.25×` faster vs Baseline; `4.38×` faster on P11H homotopy) while preserving exact analytical bounds (`0.043841 mm` at `A@0°` / `0.044728 mm` at `B@45°` with raw source facts, both `<= 0.05 mm`).
- **SOLIDWORKS Light Dual-Viewport UI & YBC Export:** Side-by-side `Source` and `+Z Straight` 3D viewports with SOLIDWORKS-style mouse navigation (`MMB` orbit with raycast pivot, `Ctrl+MMB` pan, `Shift+MMB` zoom, `Alt+MMB` roll, `Ctrl+1..7` views), unified 8-column `YBC BENDING TABLE` with simultaneous cross-viewport `Y`/`B` highlighting, and non-overwriting AP203 STEP / `CalYBC.json` / `.csv` export.
- **Honest Certification & Industrial Safety:** Emits static geometry/YBC outputs only (no direct PLC/CNC/laser motion commands). Reports honest `JobState.Unverified` (`AnalyticalBudgetWithinTarget_ConditionalStepTransfer` in Full Audit mode, `FastMode_HomotopyAuditSkipped_Unverified` in Fast mode) because OCCT C++ Part 21 parsing remains conditional on AP203 preflight.

---

## Repository Layout

| Path | Description |
|---|---|
| `src/Tube.Contracts`, `src/Tube.Domain`, `src/Tube.Transport` | Shared `netstandard2.0` contracts, `NumericalPolicy`, YBC kinematics, and Named Pipe framing |
| `src/Tube.Cad` | `.NET 10` (`win-x64`) OCCT geometry kernel, analytical interval bounds, `ManagedGeometrySnapshots`, `ParallelIntervalExecutor` |
| `src/Tube.Worker` | Isolated `.NET 10` (`win-x64`) Named Pipe CAD worker process |
| `src/Tube.Client`, `src/Tube.Wpf` | Pure-managed `.NET Framework 4.8.1` (`net481;net10.0-windows`) IPC client and dual-viewport WPF control library |
| `src/Tube.Standalone` | Standalone `.NET Framework 4.8.1` WPF workstation application |
| `tests/` | `Tube.Checks`, `Tube.ClientChecks`, `Tube.RunnerChecks`, `Tube.HostStub`, `Tube.Benchmark` |
| `scripts/` | `Build.ps1`, `Check.ps1`, `Benchmark.ps1`, `Package.ps1` |
| `docs/` | Engineering status, design specs/plans, integration guide, release checklist, and reference STEP inputs |

> **Ignored local/runtime directories (not tracked in Git):** `.tools/` (portable `.NET 10` SDK), `external/` (locked `Macad4.4-prebuilt` / OCCT 7.9.1 binaries — see `docs/environment-lock.json` and `docs/native-dependencies.json`), `artifacts/`, `debug_output/`, `**/bin/`, `**/obj/`.

---

## Building, Verifying & Packaging

Run from the repository root (requires locked `.tools/dotnet` and `external/Macad4.4-prebuilt` per `docs/environment-lock.json`):

```powershell
# 1. Build entire solution + net481 (x86/x64) verification targets (0 errors, 0 warnings)
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Build.ps1 -Configuration Release

# 2. Run full 317-case verification matrix (Exit 0)
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Check.ps1 -Suite All -Configuration Release

# 3. Run performance benchmark suite
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Benchmark.ps1 -Configuration Release -Output debug_output/benchmarks/optimized-p20-parallel.json

# 4. Stage & verify isolated release bundles under artifacts/release/
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Package.ps1 -Configuration Release
```

---

## Documentation

- [Project Status & Delivery Checkpoint](PROJECT_STATUS.md)
- [Detailed Engineering History](docs/PROJECT_STATUS.md)
- [Controller / HMI Integration Guide (`net481` `x86` & `x64`)](docs/integration-guide.md)
- [Release Readiness & Clean-Machine Checklist](docs/release-checklist.md)
- [Third-Party Notices](docs/third-party-notices.md)
