# P24 Streamlined Dual-Viewport HMI & In-Session Auto-Convert Cache — Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use brand-dev-kit:test-driven-development and brand-dev-kit:verification-before-completion to implement and verify this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Replace the cluttered 5-card sidebar with a streamlined BOM `×Qty` Explorer + Dual-Viewport HMI featuring in-session on-demand auto-convert & `Convert All` caching, X-Ray BOM twin highlighting, auto-appearing `YBC` drawer with inline datum controls, staggered rack pills, and decoupled instant package export.

**Architecture:** Extend `TubePanelViewModel` with an in-session `SessionUnbendCacheEntry` store + staging folder (`SelectAndAutoConvertSolidAsync`, `ConvertAllAndCacheAsync`, `SetDatumAndAutoConvertAsync`, `ResetSessionCache`, `ExportCachedOrRunBatchAsync`, `DeselectAssemblySelection`), enhance `MeshPresenter` with BOM-twin highlight + clickable `ID = 0` context rods + staggered rack pills, and refactor `TubePanel.xaml` / `TubePanel.xaml.cs` / `MainWindow.xaml` into a clean 3-zone industrial workstation while preserving all existing programmatic contracts.

**Tech Stack:** C#, WPF (`Viewport3D`), `.NET Framework 4.8.1` (`x86`/`x64`) & `.NET 10.0-windows`.

---

### Task 1: Write Failing STA Tests for P24 In-Session Auto-Convert, `Convert All` Cache, Twin Highlight & Progressive YBC Drawer

**Files:**
- Modify: `tests/Tube.ClientChecks/WpfPanelChecks.cs`

- [ ] **Step 1:** Add `Wpf.StreamlinedHmiOnDemandConvertSessionCacheTwinHighlightAndProgressiveYbc` covering:
  1. Initial assembly load keeps `ShowYbcDrawer == false` (`YbcBottomDrawer.Visibility == Collapsed`) and `CachedBomGroupCount == 0`.
  2. Clicking an uncached BOM item (`SelectAndAutoConvertSolidAsync(0)`) runs `UnbendExport` into session staging without `SaveFileDialog`, marks `BOM-01` `IsCachedInSession == true`, sets `ShowYbcDrawer == true` (`YbcBottomDrawer.Visibility == Visible`), and highlights BOM-01's `SE(3)` twin `[1]` in `SourcePresenter` (`GhostBomTwinTriangleCount > 0`).
  3. Clicking an unassigned `ID = 0` solid-core rod (`SelectAndAutoConvertSolidAsync(3)`) seamlessly applies default `Wall t = 2.0 mm`, promotes it into BOM, converts & caches it, and opens its `+Z` preview + `YBC` drawer; clicking `[0]` again hits the in-session cache with **0** new `UnbendExport` jobs!
  4. `ConvertAllAndCacheAsync()` converts all remaining BOM groups into session cache without user folder prompts, activates Parallel Rack (`Rack (3)`), and `ExportAssemblyPackageAsync(exportDir)` exports verified `.step` + `.CalYBC.json` + `.csv` + `Assembly_CutList_BOM.csv` from session cache with **0** extra worker jobs.
  5. Staggered rack labels (`>= 5` slots) avoid identical Y screen coordinates on adjacent slots, and `ResetSessionCache()` clears cached state cleanly.
- [ ] **Step 2:** Run `dotnet build TubeWorks.sln -c Release` to confirm RED compilation failure before implementing P24 members.

---

### Task 2: Implement In-Session Cache, Auto-Convert & Instant Cached Export in ViewModel & Item View

**Files:**
- Modify: `src/Tube.Wpf/AssemblyItemViewItem.cs`
- Modify: `src/Tube.Wpf/TubePanelViewModel.cs`

- [ ] **Step 1:** Add `IsCachedInSession`, `CacheStatusDotBrush`, and `CacheStatusTooltip` to `AssemblyItemViewItem`.
- [ ] **Step 2:** Add per-session staging directory (`_sessionStagingDirectory`, cleaned up on `Dispose` / `ResetSessionCache`), `_sessionSourcePreviewBySolid` + `_batchStraightBySolid` unification on single-item `UnbendExport`, `SelectAndAutoConvertSolidAsync`, `ConvertAllAndCacheAsync`, `SetDatumAndAutoConvertAsync`, `DeselectAssemblySelection`, `ResetSessionCache`, `ExportAssemblyPackageAsync`, `ShowYbcDrawer`, `CachedBomCount`, and `ConvertAllButtonText` in `TubePanelViewModel`.

---

### Task 3: Enhance `MeshPresenter` (BOM Twin X-Ray, Clickable `ID = 0` Rods, Full-Frame Overview & Staggered Rack Pills)

**Files:**
- Modify: `src/Tube.Wpf/MeshPresenter.cs`

- [ ] **Step 1:** Update `RebuildGhostContextGroup` to:
  - Render `SE(3)` BOM twin solids (`owner != activeIdx && items[owner].BomGroupId == activeBomGroupId`) in vivid Cobalt-Sky `_ghostBomTwinModel` (`GhostBomTwinTriangleCount`), still clickable via `_ghostTubeOwnerLookup` and counted in `GhostSelectableTubeTriangleCount`.
  - Render unassigned `IsSolidCoreOrigin` solids in distinct steel-amber `_ghostSolidCoreRodsModel` and register their triangles in `_ghostTubeOwnerLookup` so LMB clicks directly select & auto-convert `ID = 0` rods in 3D while preserving `GhostNonTubeTriangleCount`.
  - Render crisp high-opacity overview when `_activeAssemblySolidIndex == null`.
- [ ] **Step 2:** Update `UpdateOverlayLabels` so racks with `>= 5` slots render compact `#01 (×Qty)` neighbor pills on alternating staggered vertical rows (`i % 2`) with zero text collision.

---

### Task 4: Streamline `TubePanel.xaml`, `TubePanel.xaml.cs` & `MainWindow.xaml`

**Files:**
- Modify: `src/Tube.Wpf/TubePanel.xaml`
- Modify: `src/Tube.Wpf/TubePanel.xaml.cs`
- Modify: `src/Tube.Standalone/MainWindow.xaml`

- [ ] **Step 1:** Replace the 5-card scrolling sidebar in `TubePanel.xaml` with a clean full-height `Grid`:
  - Top File + `⚡ Convert All` + `↺ Reset Cache` bar (and single-part `▶ Convert (+Z)` button when `!IsAssemblyMode`).
  - Inline `SolidCoreWallPanel` banner directly above the Explorer list (only visible when `ID = 0` parts exist).
  - Full-height (`*`) `AssemblyExplorerCard` (`BOM` / `Tubes` / `Warn` / `Ghost` filter tabs + `View Full Frame` button + search box + full-height `AssemblyItemsListBox` with cache status dots + `×Qty` badges).
- [ ] **Step 2:** Move `Export` (`Export Package...` / `Save STEP...` / `Export YBC...`) and collapsible **`Diagnostics ▾`** (`Popup` containing the 5-stage analytical error budget) onto the top workstation toolbar.
- [ ] **Step 3:** Make the bottom `YBC BENDING TABLE` (`YbcBottomDrawer` + `YbcSplitter`) auto-collapse via `ShowYbcDrawer`, and embed `Start End: [End A | End B]` + `Clocking: [0° | +90° | 180° | -90°]` directly into the `YBC` header bar.
- [ ] **Step 4:** Wire interactive list clicks (`OnAssemblyListBoxItemMouseLeftButtonUp` + keyboard selection), 3D tube/rod clicks, and datum clicks in `TubePanel.xaml.cs` to the new `AutoConvert` methods, and declutter `MainWindow.xaml` sample buttons into a subtle secondary group.

---

### Task 5: Full Multi-Runtime Verification, Release Packaging & Live Computer-Use Showcase

**Files:**
- Modify: `PROJECT_STATUS.md`, `docs/PROJECT_STATUS.md`

- [ ] **Step 1:** Run `powershell -ExecutionPolicy Bypass -File scripts/Build.ps1` (`0 Warning(s), 0 Error(s)`).
- [ ] **Step 2:** Run `powershell -ExecutionPolicy Bypass -File scripts/Check.ps1 -Suite All` (`100%` pass across `net10`, `net481-x86`, `net481-x64`).
- [ ] **Step 3:** Run `powershell -ExecutionPolicy Bypass -File scripts/Package.ps1` (`ForbiddenNet481Refs = 0`).
- [ ] **Step 4:** Update `PROJECT_STATUS.md` & `docs/PROJECT_STATUS.md`, launch the newly packaged `Tube.Standalone.exe`, and visually verify the P24 HMI on `tube_only.STEP` via `brand-windows-desktop` `Screenshot`.
