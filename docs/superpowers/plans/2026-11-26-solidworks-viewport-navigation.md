# SOLIDWORKS Viewport Navigation Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use brand-dev-kit:subagent-driven-development (recommended) or brand-dev-kit:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Bring authentic SOLIDWORKS 3D Part/Assembly mouse navigation, cursor icons, dynamic 3D rotation pivot, zoom-to-cursor, pixel-exact pan, standard views, and LMB marker selection to `Tube.Wpf` while keeping strict `.NET Framework 4.8.1` (`x86`/`x64`) pure-managed isolation.

**Architecture:** Extract pure-managed quaternion camera and projection math into `ViewportCameraController`, generate custom 32×32 ARGB Windows `.cur` cursors in memory via `SolidWorksCursors`, integrate 3D raycasting (`VisualTreeHelper.HitTest`) and temporary magenta pivot visualization in `MeshPresenter`, and expose standard view shortcuts + `Rev Wheel` toggle in `TubePanel`.

**Tech Stack:** C# 10, WPF `Viewport3D` (`System.Windows.Media.Media3D`), `.NET Framework 4.8.1` (`x86`/`x64`) & `.NET 10.0-windows`, `Tube.ClientChecks` custom runner.

---

### Task 1: RED Verification Tests for SOLIDWORKS Camera Math, Cursors & Presenter

**Files:**
- Modify: `tests/Tube.ClientChecks/WpfPanelChecks.cs`

- [x] **Step 1: Add failing tests covering SOLIDWORKS navigation invariants**
  - `Wpf.SolidWorksCameraWheelDirectionAndZoomToCursorInvariance`: verifies `ResolveMiddleDragMode` (`None -> Orbit`, `Control -> Pan`, `Shift -> Zoom`, `Alt -> Roll`), SOLIDWORKS factory wheel direction (`Delta > 0` increases `Distance` / zooms out, `Delta < 0` decreases `Distance` / zooms in), `ReverseWheelZoom = true` inversion, and sub-pixel screen-coordinate invariance of an off-center 3D point under `ZoomAtScreenPoint`.
  - `Wpf.SolidWorksDynamicPivotOrbitPanRollAndStandardViews`: verifies `BeginPivot` + `Orbit` keeps an off-center tube-end 3D point at identical screen pixel coordinates without `±88.5°` gimbal lock, `PanByPixels` shifts screen projection by exact `(dx, dy)` pixels, and `Roll` + all 7 `StandardViewKind` orientations preserve `det([Right, Up, -Forward]) == +1`.
  - `Wpf.SolidWorksCursorsAndPresenterMarkerSelection`: verifies `SolidWorksCursors` provides valid `Cursor` instances for all active modes, `TubePanel` exposes `ReverseWheelZoom` binding/toggle, and `MeshPresenter.SelectMarkerById` / LMB hit logic raises `StartEndSelected` without altering camera pose.

- [x] **Step 2: Run build/test to confirm RED failure**
  - Run: `powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Build.ps1 -Configuration Release`
  - Expected: FAIL compilation because `ViewportCameraController`, `ViewportNavigationMode`, `StandardViewKind`, `SolidWorksCursors`, and new `MeshPresenter` members do not exist yet.

---

### Task 2: Implement `ViewportCameraController` & `SolidWorksCursors`

**Files:**
- Create: `src/Tube.Wpf/ViewportCameraController.cs`
- Create: `src/Tube.Wpf/SolidWorksCursors.cs`

- [x] **Step 1: Implement `ViewportCameraController.cs`**
  - Right-handed orthonormal basis (`Forward`, `Up`, `Right = Cross(Forward, Up)`) re-orthonormalized after every transform.
  - Exact horizontal-FOV `ProjectToScreen` and `UnprojectAtDepth` matching WPF `PerspectiveCamera`.
  - Homothety `ZoomAtScreenPoint` (`ReverseWheelZoom` default `false` = SOLIDWORKS native direction) and `ZoomContinuous` (`Shift + MMB`).
  - `BeginPivot`, quaternion free-trackball `Orbit`, `Roll` (`Alt + MMB`), 1:1 `PanByPixels` (`Ctrl + MMB`), `ZoomToFit` (retaining current orientation), `FitToBounds`, `SetOrbitDegrees`, and `SetStandardView` (`Front`, `Back`, `Left`, `Right`, `Top`, `Bottom`, `Isometric`).

- [x] **Step 2: Implement `SolidWorksCursors.cs`**
  - Build 32×32 BGRA Windows `.cur` streams in memory (hotspot `(16, 16)`) for `Orbit`, `Pan`, `Zoom`, and `Roll` with safe fallback to system `Cursors`.

---

### Task 3: Integrate SOLIDWORKS Input, Pivot Indicator, Cursors & Toolbar in `MeshPresenter` & `TubePanel`

**Files:**
- Modify: `src/Tube.Wpf/MeshPresenter.cs`
- Modify: `src/Tube.Wpf/TubePanel.xaml`
- Modify: `src/Tube.Wpf/TubePanel.xaml.cs`

- [x] **Step 1: Refactor `MeshPresenter.cs` onto `ViewportCameraController`**
  - Pure SOLIDWORKS mouse bindings: `MMB` (`Orbit`), `Ctrl+MMB` (`Pan`), `Shift+MMB` (`Zoom`), `Alt+MMB` (`Roll`), `Double-click MMB` (`ZoomToFit`), `MouseWheel` (`ZoomAtScreenPoint` with 3D raycast hit point), `LMB` click on terminal marker `A`/`B` -> `StartEndSelected` event (`Cursors.Hand` on hover).
  - Live modifier key transitions (`PreviewKeyDown` / `PreviewKeyUp`) updating mode and cursor mid-drag; `F` (`ZoomToFit`) and `Ctrl+1..7` (`StandardViewKind`).
  - Temporary magenta pivot indicator rendered at `ActivePivot` while `MMB` drag is active.

- [x] **Step 2: Enhance `TubePanel.xaml` & `TubePanel.xaml.cs` Viewport Toolbar**
  - Add compact standard view buttons (`Iso`, `Front`, `Top`, `Right`), `Fit (F)`, `Rev Wheel` CheckBox, SOLIDWORKS mouse hint legend, and hook `Presenter.StartEndSelected` to `ViewModel.StartEndId`.

---

### Task 4: Full Multi-Runtime Build, Verification & Release Re-Packaging

**Files:**
- Verify: `TubeWorks.sln`, `artifacts/release/`

- [x] **Step 1: Build and run `Wpf` verification across all 3 runtimes**
  - Run: `powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Build.ps1 -Configuration Release`
  - Run: `powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Check.ps1 -Suite Wpf -Configuration Release`
  - Expected: `0` build errors, `0` net481 warnings, all `Wpf` cases (`net10`, `net481-x86`, `net481-x64`) PASS.

- [ ] **Step 2: Re-stage distributable GUI bundles**
  - Run: `powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Package.ps1 -Configuration Release`
  - Expected: `Standalone-net481-x64` and `ControllerSdk-net481` updated with verified SHA-256 and passing `--probe`.
