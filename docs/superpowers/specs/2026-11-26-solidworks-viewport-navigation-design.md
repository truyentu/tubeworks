# SOLIDWORKS-Inspired 3D Viewport Navigation Design (`Tube.Wpf`)

**Date:** 2026-11-26  
**Scope:** `src/Tube.Wpf` (`ViewportCameraController`, `SolidWorksCursors`, `MeshPresenter`, `TubePanel`) and `tests/Tube.ClientChecks/WpfPanelChecks.cs`  
**Status:** Approved by user

---

## 1. Objective & Context

Align the `Tube.Wpf` managed 3D viewport (`Viewport3D` over `.NET Framework 4.8.1` and `.NET 10.0-windows`) with authentic **SOLIDWORKS 3D Part/Assembly** mouse, cursor, pivot, zoom, and keyboard orientation behaviors while preserving strict process isolation (zero OCCT/native or external NuGet dependencies in `Tube.Wpf.dll`).

## 2. Approved Behavioral Specification

### 2.1 Mouse & Modifier Bindings (Pure SOLIDWORKS Mode)
- **`MMB` Press + Drag (`ModifierKeys.None`):** Free 3D Trackball Orbit (unconstrained 360° quaternion rotation around camera `Right` and `Up` axes, free of `±88.5°` Euler pole lock).
  - **Dynamic Rotation Pivot:** On `MMB` down, raycast (`VisualTreeHelper.HitTest`) into scene geometry. If a 3D surface/marker/centerline point is hit, anchor `ActivePivot` at that exact 3D hit point and display a temporary magenta pivot indicator (`#EC4899` / `#F472B6`) until `MMB` release. If clicked over empty background, pivot around `BoundsCenter` when inside the camera frustum, or `Target` otherwise.
- **`Ctrl + MMB` Drag:** 1:1 Pixel-Exact Pan parallel to screen (`Right`, `Up`), scaled by exact horizontal `PerspectiveCamera.FieldOfView` and viewport pixel width at the active reference depth.
- **`Shift + MMB` Drag (Vertical):** Continuous smooth Zoom (`dy < 0` drag up zooms in; `dy > 0` drag down zooms out) anchored at the drag-start 3D point.
- **`Alt + MMB` Drag:** In-plane Roll around the camera's `LookDirection` axis passing through `ActivePivot`.
- **Live Modifier Switching:** Pressing or releasing `Ctrl`, `Shift`, or `Alt` while keeping `MMB` depressed transitions smoothly between Orbit, Pan, Zoom, and Roll and updates the active cursor immediately.
- **`Double-Click MMB`:** Instant `ZoomToFit` on active preview bounds (maintaining current camera orientation, or resetting to Isometric if degenerate).
- **`MouseWheel` (Zoom About Cursor):**
  - **Default Direction (SOLIDWORKS Factory Default):** `Delta > 0` (push wheel forward/away) = **Zoom Out** (`factor = 1.15`); `Delta < 0` (pull wheel backward/toward user) = **Zoom In** (`factor = 1.0 / 1.15`).
  - **`ReverseWheelZoom` Toggle:** Optional toolbar checkbox (`Rev Wheel`, default `false`) inverts wheel direction (`Delta > 0` = Zoom In).
  - **Anchor Math:** Homothety `C' = A + k * (C - A)` and `T' = A + k * (T - A)` around 3D raycast hit point `A` (or ray intersection with the target-depth plane when over empty space), guaranteeing zero screen-pixel drift of `A` across zoom steps.
- **`LMB` Click (`Left Mouse Button`):**
  - Does **not** orbit or pan the camera (prevents accidental view drift).
  - Focuses the viewport container for keyboard shortcuts.
  - Single-clicking 3D terminal marker `A` or `B` raises `StartEndSelected("A" | "B")`, updating `TubePanelViewModel.StartEndId`.

### 2.2 Mouse Cursor Visual Feedback (`SolidWorksCursors`)
- Generates crisp 32×32 ARGB Windows `.cur` cursors in memory (`MemoryStream`, hotspot `(16, 16)`, zero native handle leaks, graceful fallback to system `Cursors` if needed):
  - `Rotate` (`MMB`): Dual 3D curved orbit arrows.
  - `Pan` (`Ctrl + MMB`): 4-way pan arrows.
  - `Zoom` (`Shift + MMB`): Magnifying glass with `+/-` vertical cue.
  - `Roll` (`Alt + MMB`): Circular roll arrow parallel to screen.
  - Hovering over clickable 3D End Markers `A`/`B`: `Cursors.Hand`.

### 2.3 Keyboard Shortcuts & Toolbar Controls
- **`F`:** `ZoomToFit` (frame active bounds).
- **`Ctrl + 1..6`:** Standard Orthographic Views (`Front`, `Back`, `Left`, `Right`, `Top`, `Bottom`) preserving right-handedness (`det([Right, Up, -Look]) == +1`).
- **`Ctrl + 7`:** Standard `Isometric` view + fit.
- **Toolbar Additions (`TubePanel.xaml`):**
  - Quick view buttons (`Iso`, `Front`, `Top`, `Right`) and `Fit (F)`.
  - `Rev Wheel` CheckBox bound to `MeshPresenter.ReverseWheelZoom` (default unchecked).
  - Concise SOLIDWORKS mouse hint tooltip / legend.

## 3. Architecture & Component Boundaries

1. **`ViewportCameraController.cs`:** Pure managed 3D camera state & math engine (`Point3D Position`, `Point3D Target`, `Vector3D Forward`, `Vector3D Up`, `Vector3D Right`, `ViewportNavigationMode`, `StandardViewKind`). Zero `UIElement` dependencies so all projection, homothety zoom-to-cursor, pixel-exact pan, free quaternion orbit, roll, and right-handed basis invariants (`det == +1`) are deterministically unit-tested.
2. **`SolidWorksCursors.cs`:** Pure managed in-memory `.cur` binary builder for `Rotate`, `Pan`, `Zoom`, and `Roll` cursors.
3. **`MeshPresenter.cs`:** Scene `Model3DGroup` construction, tagged marker `GeometryModel3D` map for `A`/`B` selection, `VisualTreeHelper.HitTest` 3D raycasting, temporary magenta pivot indicator visual, and WPF mouse/keyboard event routing into `ViewportCameraController`. Preserves existing public surface (`View`, `Viewport`, `Camera`, `ModelCount`, `Present`, `FitToBounds`, `ResetCamera`, `SetOrbitDegrees`).
4. **`TubePanel.xaml` & `TubePanel.xaml.cs`:** Wires toolbar view buttons, `Rev Wheel` toggle, and `Presenter.StartEndSelected` → `ViewModel.StartEndId`.

## 4. Verification Matrix (`tests/Tube.ClientChecks/WpfPanelChecks.cs`)

- Existing 289/289 product checks remain green (`Check.ps1 -Suite All -Configuration Release`).
- New TDD checks in `Wpf` suite (executed on `net10`, `net481-x86`, `net481-x64`):
  1. Right-handedness `det([Right, Up, -Look]) == +1` across Free Orbit, Roll, Pan, and all Standard Views (`Front`, `Back`, `Left`, `Right`, `Top`, `Bottom`, `Isometric`).
  2. SOLIDWORKS default wheel direction (`Delta > 0` zooms out, `Delta < 0` zooms in) and `ReverseWheelZoom = true` inversion, plus exact screen-space pixel invariance of off-center 3D anchor points under `ZoomAtScreenPoint`.
  3. Dynamic 3D pivot invariance under `OrbitAroundPivot` (a distal tube-end cut point remains fixed in 3D space and screen projection while orbiting) and 1:1 pixel-exact `PanByPixels`.
  4. `SolidWorksCursors` non-null cursor generation and `MeshPresenter` LMB marker selection (`StartEndSelected`) without mutating camera pose.
