# P24 Streamlined Dual-Viewport HMI & In-Session Auto-Convert Cache — Design Specification

**Date:** 2026-11-29  
**Milestone:** P24  
**Base Commit / Tag:** `19b45e4` (`v1.3-p23`)  
**Scope:** Streamlined industrial CAM/HMI layout (`Tube.Wpf` & `Tube.Standalone`), in-session on-demand auto-convert & `Convert All` RAM/staging cache, BOM `×Qty` twin X-Ray highlighting, progressive-disclosure `YBC` drawer with integrated datum controls, non-overlapping staggered rack badges, and decoupled instant package export.

---

## 1. Problem Statement & Approved UX Vision

Across milestones P01–P23, the left sidebar accumulated 5 stacked engineering cards (`1`, `1B`, `2`, `3`, `4`), duplicate green `Unbend` buttons, three separate `Export` triggers, internal C#/math diagnostic strings (`P11H Homotopy`, `StepParserEntityTransferConditional...`), and a `Batch Unbend` button that hijacked 3D preview behind a mandatory `SaveFileDialog`.

Based on the approved interactive prototype (`p24_hmi_mockup.html`) and user requirements:
1. **Single Clean Left Sidebar (`BOM ×Qty` Explorer):**
   - Top file bar (`Open STEP...` + filename + loaded count) + **`⚡ Convert All & Cache`** button (computes & caches all BOM groups in the current session **without** opening `SaveFileDialog`) + `↺ Reset Cache` button.
   - Compact inline **`ID = 0` Default Wall `t`** bar right above the list (visible only when solid-core `ID = 0` parts exist) so unassigned solid-core rods convert seamlessly using default `t` (e.g. `2.0 mm`) on click or during `Convert All`.
   - Full-height (`*`) scrollable `BOM ×Qty` list showing per-group **in-session cache status** (`⚪ Uncached` / `🟢 Cached`), `BOM-xx • PartName`, `×Qty` badge, and dimensions.
2. **Left 3D Assembly Viewport (`Original STEP Assembly`):**
   - Renders all tubes AND `ID = 0` solid-core rods clearly from initial load; clicking any hollow tube or `ID = 0` rod in 3D selects & auto-converts it.
   - Selecting any part activates **X-Ray Context**: unrelated parts soften to translucent ghost context while the selected part renders in crisp Satin Steel Blue **and any `SE(3)` twin instances sharing the same `BomGroupId` (`×Qty > 1`) glow in matching Cobalt-Sky** so all instances in the frame are immediately visible.
   - Clicking **"View Full Frame" (`DeselectAssemblySelection`)** clears active single-tube focus so the entire assembly renders at high visibility while hiding the bottom YBC drawer.
3. **On-Demand Click-to-Convert + In-Session Cache (`Session Only`):**
   - Clicking any `BOM` row in the list or clicking any tube/rod in either 3D viewport invokes `SelectAndAutoConvertSolidAsync(solidIndex)`:
     - **Session Cache Hit (`0 ms`):** Restores cached `SourcePreview` (when matching `SolidIndex`), `+Z` `StraightPreview`, `YbcRows`, and `LatestPackage` instantaneously with **zero worker round-trips**.
     - **Session Cache Miss:** Auto-assigns default `Wall t` if `IsSolidCoreOrigin` is unassigned, runs `UnbendExport` into a per-session temp staging folder (`<Temp>/TubeWorks/session-cache-<guid>`), and stores the result in both `_sessionUnbendCache` and `_batchStraightBySolid` / `_batchStraightByBomGroup`.
   - Session cache lives strictly in memory + per-session temp staging for the active session and is cleaned up on `ResetSessionCache()`, new file load, or `Dispose()`.
4. **Progressive-Disclosure Bottom `YBC BENDING TABLE` + Bi-Directional Segment Highlight:**
   - The bottom `YBC` drawer stays collapsed (`Visibility.Collapsed`) until the active part (or batch rack) is converted (`ShowYbcDrawer == true`), maximizing 3D viewport area on file open and sliding open automatically once conversion completes.
   - Houses compact **`Start End: [End A | End B]`** and **`Clocking: [0° | +90° | 180° | -90°]`** controls directly in the `YBC` header bar (replacing old Card 2); interactive datum clicks invoke `SetDatumAndAutoConvertAsync` so the converted `+Z` tube & `YBC` schedule update seamlessly in place.
   - Clicking `Y — Feed`, `B — Bend`, or `Step #` in the `YBC` table (or clicking segments in 3D) cross-highlights exact `Feed Y` (`#0EA5E9` Cyan-Blue) and `Bend B` (`#F97316` Orange) geometry on **both** viewports simultaneously.
5. **Decoupled Export & Non-Overlapping Parallel Rack Pills:**
   - Dedicated **`⬇ Export...`** controls in the top toolbar (`Export BOM Package...`, `Save Straight STEP...`, `Export YBC...`) open `SaveFileDialog` **only** when the user wants to write deliverables to disk. When all target BOM items are already cached in session, `ExportCachedAssemblyPackageTo(folder)` exports `.step` + `.CalYBC.json` + `.csv` + `Assembly_CutList_BOM.csv` instantaneously by copying verified staged `.step` files without re-running OCCT.
   - Analytical 5-stage error budget details move out of the main sidebar into a clean status badge + on-demand **`Diagnostics ▾`** popup panel.
   - Parallel `+Z` Rack (`MeshPresenter.UpdateOverlayLabels`) uses compact `#01 (×Qty)` tags and 2-row staggered vertical offsets when `RackSlotCount >= 5` so labels never overlap in `Front` or `Isometric` views.

---

## 2. Backward-Compatibility Guarantees for Existing 345 Checks

- Programmatic methods (`SelectInputAsync`, `SelectAssemblySolidAsync`, `RunUnbendAsync`, `RunBatchUnbendAsync`, `ApplyAssumedWallToSelectedAsync`, `ApplyAssumedWallToAllWarningsAsync`, `ResetAssumedWallOverridesAsync`, `StartEndId` / `AngularOffsetDegrees` setters) preserve 100% of their deterministic contracts and 5-tuple invalidation rules.
- Existing XAML `x:Name` anchors (`YbcDataGrid`, `AssemblyExplorerCard`, `FitAssemblyButton`, `GhostContextCheckBox`, `SolidCoreWallPanel`, `StraightRackTogglePill`) remain bound with identical single-part vs assembly `Visibility` semantics.
- `GhostSelectableTubeTriangleCount` and `GhostNonTubeTriangleCount` in `MeshPresenter` preserve exact counts while adding BOM twin highlighting (`_ghostBomTwinModel`) and clickable solid-core rod picking (`_ghostSolidCoreRodsModel`).
