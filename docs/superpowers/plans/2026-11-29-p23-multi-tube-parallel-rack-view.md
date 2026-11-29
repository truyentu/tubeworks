# P23 Multi-Tube Parallel Rack View Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use brand-dev-kit:subagent-driven-development or brand-dev-kit:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Enable simultaneous parallel `+Z` visualization of all batch-unbent BOM tubes in the right 3D viewport (`BOM Rack` mode) with `Z = 0` datum alignment, collision-free X spacing, `BOM-xx • Name (×Qty)` header pills, zero-jump camera preservation on selection changes, `LMB` 3D tube & segment picking, and instant `Single (+Z)` ↔ `BOM Rack (N)` toggling.

**Architecture:** Pure-managed `.NET Framework 4.8.1` / `.NET 10.0-windows` enhancement inside `Tube.Wpf` (`0` native/OCCT or IPC changes), reusing the verified `PreviewArtifact` batch cache from P22. `MeshPresenter` translates `_contentGroup` to the active slot's $X_k$ coordinate (`TranslateTransform3D`) so all existing `Markers A/B`, centerline, and `Feed Y` / `Bend B` clipping & raycasting work unchanged, while merging all neighbor BOM tubes into one opaque `_rackNeighborsModel` (`TriKey -> RepresentativeSolidIndex` `O(1)` lookup).

**Tech Stack:** C#, WPF `Viewport3D` (`System.Windows.Media.Media3D`), `.NET Framework 4.8.1` (`x86` & `x64`) + `.NET 10.0-windows`.

**Approved Design Spec:** [`docs/superpowers/specs/2026-11-29-p23-multi-tube-parallel-rack-view-design.md`](../specs/2026-11-29-p23-multi-tube-parallel-rack-view-design.md)

---

## File Structure & Responsibility Map

- **Modify:**
  - `src/Tube.Wpf/ITubeJobClient.cs` — Add `StraightViewportDisplayMode` enum and `StraightRackItem` immutable descriptor.
  - `src/Tube.Wpf/MeshPresenter.cs` — Add `_rackGroup`, `_rackNeighborsModel`, `_activeContentTransform`, `PresentStraightRack(...)`, `ClearStraightRack()`, rack X-layout engine, `Z = 0` datum baseline rail, rack header pills on `_labelCanvas` (+ `_activeContentOffsetX` world-X shift for bend/feed labels), `FitBoth`/rack bounds fitting, and `_rackNeighborsModel` `LMB` raycast fallback.
  - `src/Tube.Wpf/TubePanelViewModel.cs` — Add `StraightDisplayMode` (`IsStraightSingleMode`, `IsStraightRackMode`, `HasBatchRackAvailable`, `StraightRackTabText`, `StraightViewportTitleText`), `AlignedStraightRackItems`, `ActiveRackRepresentativeSolidIndex`, auto-activation of `BomRack` after `BatchUnbendAssembly` (`>= 2` items -> `BomRack`, `1` item -> `SingleTube` with rack available if `>= 2` or allow `>= 1`), switch to `SingleTube` on single `UnbendExport`, and 5-tuple invalidation.
  - `src/Tube.Wpf/TubePanel.xaml` & `src/Tube.Wpf/TubePanel.xaml.cs` — Add `Single (+Z)` | `Rack (N)` segmented HUD toggle on the Right Viewport header bar, wire `_straightPresenter.AssemblyTubeSelected += OnPresenterAssemblyTubeSelected`, and update `RefreshViewports` / `SyncOverlayStateOnly` to drive `PresentStraightRack` vs `Present`.
- **Test:**
  - `tests/Tube.ClientChecks/WpfPanelChecks.cs` — Add STA test `Wpf.ParallelStraightBomRackViewPickingCameraStabilityAndModeToggle` covering auto-rack after `Batch Unbend`, collision-free X slot layout, header pills, `LMB` raycast picking of neighbor tubes on the rack with bit-exact camera preservation, `Feed Y` / `Bend B` raycast on translated active slot, `Single ↔ Rack` toggle, single `Unbend` transition, and datum-change invalidation.

---

### Task 1 (P23.1): Write Failing STA Rack View Check (RED) & Implement `MeshPresenter` Parallel Rack Engine

**Files:**
- Modify: `src/Tube.Wpf/ITubeJobClient.cs`
- Modify: `src/Tube.Wpf/MeshPresenter.cs`
- Modify: `src/Tube.Wpf/TubePanelViewModel.cs`
- Modify: `src/Tube.Wpf/TubePanel.xaml`
- Modify: `src/Tube.Wpf/TubePanel.xaml.cs`
- Test: `tests/Tube.ClientChecks/WpfPanelChecks.cs`

- [ ] **Step 1: Add `StraightViewportDisplayMode` & `StraightRackItem`, wire `Wpf.ParallelStraightBomRackViewPickingCameraStabilityAndModeToggle`, and verify existing + new STA checks**
  - Ensure existing `Wpf.SolidCoreWallAssignmentAndPostBatchStraightPreviewCache` assertions (`panel.StraightPresenter.CurrentArtifact.BoundsMax.Z`) remain 100% true because `PresentStraightRack` sets `_currentArtifact` to the active slot's `PreviewArtifact`!
  - Verify `RackSlotCount`, `RackNeighborTriangleCount`, `VisibleRackHeaderCount`, `ActiveContentOffsetX`, `TestLmbRaycast` on neighbor rack tubes & translated active segments, camera position invariance across selection changes, and `Single ↔ Rack` switching.

- [ ] **Step 2: Run `Tube.ClientChecks --suite Wpf` to verify GREEN**
  Run: `dotnet build tests/Tube.ClientChecks/Tube.ClientChecks.csproj -c Release -f net10.0-windows --no-restore && .\tests\Tube.ClientChecks\bin\Release\net10.0-windows\Tube.ClientChecks.exe --suite Wpf`
  Expected: All `17/17` `Wpf` cases PASS.

---

### Task 2 (P23.2): Full Release Build, Check (`-Suite All`), Package, `net481` Audit, Status Docs & Live App Launch

**Files:**
- Modify: `PROJECT_STATUS.md`
- Modify: `docs/PROJECT_STATUS.md`

- [ ] **Step 1: Run full Release verification & packaging pipeline**
  - `powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Build.ps1 -Configuration Release`
  - `powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Check.ps1 -Suite All -Configuration Release`
  - `powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Package.ps1 -Configuration Release`
  Expected: `0 Warning(s), 0 Error(s)`, **345/345** pass (`Exit 0`), `0` forbidden native/OCCT references in `net481` `x86` & `x64`.

- [ ] **Step 2: Update `PROJECT_STATUS.md` & `docs/PROJECT_STATUS.md` and relaunch `Tube.Standalone.exe`**
