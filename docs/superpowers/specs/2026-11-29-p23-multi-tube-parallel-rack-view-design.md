# P23 Multi-Tube Parallel Rack View (+Z BOM Rack) — Design Specification

**Date:** 2026-11-29  
**Milestone:** P23  
**Base Commit / Tag:** `8d4dc72` (`v1.2-p22`)  
**Scope:** Pure-managed `.NET Framework 4.8.1` / `.NET 10.0-windows` (`Tube.Wpf`) right-viewport parallel rack visualization & 3D cross-picking for batch-unbent STEP assemblies (`0` native/OCCT kernel changes).

---

## 1. Problem Statement & User Goal

After running **`▶ Batch Unbend`** on a multi-body / `.SLDASM` STEP assembly, P22 caches every BOM group's unbent `+Z` `PreviewArtifact` (`preview-straight-batch-<solidIdx>.json`) for instant single-tube switching. However, engineers reviewing a welded frame (`tube_only.STEP` or `mix_type.STEP`) also want to see **all unique unbent BOM tubes side-by-side simultaneously** in the right 3D viewport (**Parallel Rack View**) so they can visually compare developed lengths (`Lsum`), laser end-cuts, side notches, and mounting tabs across the entire cut-list at a glance, and click any unbent tube on the rack to inspect its `YBC` table and 3D source position.

---

## 2. Approved Product & UX Requirements

1. **Unique BOM Parallel Rack (`1` Representative `+Z` Tube per BOM Group):**
   - Display 1 representative `+Z` straight solid per succeeded BOM item in ascending numeric `BOM-01 .. BOM-N` order (matching the Assembly Explorer `BOM` tab).
   - Align every tube's start datum plane at **`Z = 0`** with development along **`+Z`**, accompanied by a crisp `Z = 0` datum baseline rail spanning the rack width so relative `Lsum` differences are immediately legible.
   - Space tubes along **`+X`** using actual bounding-box X widths $W_i = \text{MaxX}_i - \text{MinX}_i$ (centering each tube's X midpoint $-\frac{1}{2}(\text{MinX}_i + \text{MaxX}_i)$ on its slot coordinate $X_i$ with clear gap $\Delta_i = \max(32\text{ mm},\; 0.85 \cdot \max(W_i, W_{i+1}))$), guaranteeing zero overlap even when tubes carry wide welded mounting tabs (`mix_type[34]`).
   - Center the overall rack around $X = 0$ so standard `Isometric`, `Top`, `Front`, and `Right` camera views frame the rack symmetrically.
2. **Visual Hierarchy & Floating Header Pills:**
   - **Active Selected Tube:** Rendered via `_contentGroup` (shifted by `TranslateTransform3D(SlotOffsetX, 0, 0)`) with full `Satin Steel Blue-Silver` (`#8FB6DC` / `#334E68`), RGB initial triad, `Markers A & B`, centerline spine, `Unbent B1..Bn` / `Feed Y` pills, and live `Feed Y` (`#0EA5E9`) / `Bend B` (`#F97316`) cross-highlighting.
   - **Neighbor BOM Tubes on Rack:** Merged into a single opaque `GeometryModel3D` (`_rackNeighborsModel` inside `_rackGroup`, front `#BCCCDC` / back `#52667A`) for `1`-draw-call 60 FPS performance and instant visual contrast against the active tube.
   - **Rack Header Pills:** Floating pill per rack slot anchored slightly ahead of `Z = 0` (`Z = -headerMarginMm`): **`BOM-xx • <CleanPartName> (×<Qty>)`** (or `[#<idx>] <CleanPartName> (×<Qty>)` if ungrouped), highlighted in `#0284C7` white bold for the active slot and crisp slate-bordered white for neighbor slots.
3. **Automatic Activation, HUD Mode Toggle & Camera Stability:**
   - **Auto-Switch After `Batch Unbend`:** Completing `BatchUnbendAssembly` with `>= 1` succeeded items in Assembly mode automatically sets `StraightDisplayMode = StraightViewportDisplayMode.BomRack` (`IsStraightRackMode = true`) when `>= 2` items exist on the rack (or keeps single-slot rack / `Single` cleanly when `1` item exists, while exposing the toggle whenever `RackItemCount >= 2` — and even allowing `Rack` whenever `RackItemCount >= 1`!). Specifically, `HasBatchRackAvailable` is `true` whenever `IsAssemblyMode && AlignedRackItems.Count >= 1`, and `RunBatchUnbend` auto-activates `BomRack` whenever `AlignedRackItems.Count >= 1` so even a 2-tube or N-tube batch immediately frames the labeled rack!
   - **Right Viewport Top HUD Segmented Toggle:** Compact **`Single (+Z)` | `BOM Rack (N)`** segmented radio pills on the Right Viewport's top HUD bar (visible when `HasBatchRackAvailable == true`), plus `Fit Both (F)` / `F` fitting the full rack bounds when in `BomRack` mode or the single tube when in `SingleTube` mode.
   - **Zero-Jump Camera Preservation on Selection Change:** While in `BomRack` mode, selecting another tube (by `LMB`-clicking a neighbor tube on the Right Rack, clicking a tube in the Left 3D Assembly, or clicking an item in the Assembly Explorer) **preserves the Right Viewport's 3D camera position & orientation 100%** — only moving the active highlight, `Markers A/B`, and `YBC` schedule to the newly selected tube!
   - **Clean Transitions & Datum Alignment Guard:**
     - Running single-tube **`▶ Unbend & Verify AP203`** or clicking **`Single (+Z)`** switches `StraightDisplayMode` to `SingleTube` at `X = 0` and fits that single tube.
     - Changing `StartEndId`, `AngularOffsetDegrees`, or an item's `AssumedWallThicknessMm` invalidates mismatched rack entries so out-of-date `+Z` geometry is never displayed.
4. **Right-Viewport `LMB` Raycast Priority:**
   - Strict hit-test priority in `_straightPresenter`:
     1. Active tube `Markers A / B` (`StartEndSelected`)
     2. Active tube `Feed Y` / `Bend B` / `_baseTubeModel` (`SegmentSelected`)
     3. Neighbor rack tube in `_rackNeighborsModel` (`AssemblyTubeSelected` → `SelectAssemblySolidAsync(repSolidIndex)`)

---

## 3. Architecture & Component Boundaries

### 3.1 `StraightRackItem` (`src/Tube.Wpf/ITubeJobClient.cs` or `src/Tube.Wpf/MeshPresenter.cs`)
Immutable descriptor passed from `TubePanelViewModel` to `MeshPresenter`:
- `int RepresentativeSolidIndex`
- `string BomGroupId`
- `string CleanPartName`
- `int Quantity`
- `string HeaderText` (e.g., `"BOM-01 • SideRail_L (×2)"`)
- `PreviewArtifact Artifact`

### 3.2 `MeshPresenter` Extensions (`src/Tube.Wpf/MeshPresenter.cs`)
- Scene graph order in `_sceneGroup`:
  `Lights` → `_contentGroup` (active tube, `Transform = _activeContentTransform`) → `_rackGroup` (opaque neighbor rack tubes + `Z = 0` datum baseline rail) → `_overlayGroup` (`_pivotIndicatorModel`) → `_ghostGroup` (left-viewport translucent assembly ghost context).
- `PresentStraightRack(IReadOnlyList<StraightRackItem> rackItems, int? activeRepresentativeSolidIndex, bool showWireframeOverlay = false)`:
  - Computes deterministic slot X translations `slotShiftX[i]` (centering each tube's `[BoundsMin.X, BoundsMax.X]` at slot center $X_i$, centered overall around $X = 0$) and the union bounding box `[RackBoundsMin, RackBoundsMax]`.
  - Identifies `activeSlotIndex` matching `activeRepresentativeSolidIndex`.
  - If `activeSlotIndex >= 0`: sets `_activeContentOffsetX = slotShiftX[activeSlotIndex]`, applies `TranslateTransform3D(_activeContentOffsetX, 0, 0)` to `_contentGroup`, and builds `_contentGroup` from `rackItems[activeSlotIndex].Artifact` (reusing cached `PrepareSegmentedMesh` when the active artifact hasn't changed). If `activeSlotIndex < 0` (e.g., user temporarily clicked a `NonTube` part in Explorer while keeping Rack open): clears `_contentGroup` while keeping all `N` rack tubes rendered in `_rackNeighborsModel`!
  - Builds `_rackNeighborsModel` merging all slots `i != activeSlotIndex` (with vertex `X + slotShiftX[i]`), populating `_rackTubeOwnerLookup` (`TriKey -> RepresentativeSolidIndex`) and `RackNeighborTriangleCount`, plus a subtle `Z = 0` baseline rod when `rackItems.Count >= 2`.
  - Projects rack header pills in `UpdateOverlayLabels()` alongside active bend/feed pills (offsetting active bend/feed label world X by `_activeContentOffsetX`!).
  - Fits camera to `[RackBoundsMin, RackBoundsMax]` **only** when entering Rack mode or when the rack batch identity (`RackSignature`) changes — never when merely switching `activeRepresentativeSolidIndex`!

### 3.3 `TubePanelViewModel` & `TubePanel` (`src/Tube.Wpf/`)
- `StraightViewportDisplayMode { SingleTube = 0, BomRack = 1 }`.
- `StraightRackItems`: computed in numeric `BOM-01 .. BOM-N` order from aligned `_batchStraightBySolid` entries matching `(InputPath, InputSha256, StartEndId, AngularOffsetDegrees)` and current `AssumedWallThicknessMm`.
- `ActiveRackRepresentativeSolidIndex`: resolves `SelectedAssemblySolidIndex` directly if it is a rack representative, or maps a `BOM` member (`SideRail_R` `[1]`) via its `BomGroupId` (`BOM-01` -> `[0]`) when `AreYbcSchedulesCompatible` holds!
- `TubePanel.xaml` & `TubePanel.xaml.cs`:
  - Adds segmented radio pills `Single (+Z)` & `BOM Rack (N)` in the Right Viewport top HUD DockPanel.
  - Subscribes `_straightPresenter.AssemblyTubeSelected += OnPresenterAssemblyTubeSelected;` (one line!) so clicking any neighbor tube on the Right Rack invokes the exact same `SelectAssemblySolidAsync` + Explorer scroll-into-view workflow as clicking a tube in the Left 3D Assembly!

---

## 4. Verification Plan

1. **Automated STA Unit & Integration Checks (`WpfPanelChecks.cs` across `net10`, `net481-x86`, `net481-x64`):**
   - `Wpf.ParallelStraightBomRackViewPickingCameraStabilityAndModeToggle`:
     - Verifies `RunBatchUnbendAsync` auto-activates `IsStraightRackMode == true` (`Rack (3)`), renders active tube in `_contentGroup` at its slot X offset + `2` neighbor tubes in `_rackNeighborsModel` (`RackNeighborTriangleCount > 0`), and renders `3` rack header pills (`BOM-01`, `BOM-02`, `BOM-03`) in numeric BOM order.
     - Records camera position/orientation, fires real `TestLmbRaycast` onto neighbor slot `BOM-01` (`[0]`) in `StraightPresenter` → verifies `AssemblyTubeSelected` fires, `vm.SelectedAssemblySolidIndex` updates to `0`, `StraightPresenter.Camera.Position` stays bit-for-bit unchanged (zero camera jump!), and `Feed Y` / `Bend B` segment raycast + floating pills work accurately at the shifted `SlotOffsetX`!
     - Toggles `IsStraightSingleMode = true` → verifies `_rackNeighborsModel` clears (`RackNeighborTriangleCount == 0`, `_activeContentOffsetX == 0`) and fits single tube; toggles back to `IsStraightRackMode = true` → restores full 3-tube rack.
     - Verifies single-tube `RunUnbendAsync()` switches cleanly to `SingleTube` mode, and changing `AngularOffsetDegrees` invalidates `HasBatchRackAvailable` so stale rack geometry is hidden.
2. **Full Release Gates:**
   - `scripts/Build.ps1 -Configuration Release` (`0 Warning(s), 0 Error(s)`)
   - `scripts/Check.ps1 -Suite All -Configuration Release` (`345/345` pass, `Exit 0`)
   - `scripts/Package.ps1 -Configuration Release` + `net481` zero-native-ref audit + live launch of `Tube.Standalone.exe`.
