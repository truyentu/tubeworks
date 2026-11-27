# Approved UI & Feature Baseline — SOLIDWORKS Light + Dual Viewport + YBC Workstation

**Approved Date:** 2026-11-26  
**Approved Interactive Reference:** [`docs/ui-drafts/solidworks-dual-viewport-ybc-draft.html`](solidworks-dual-viewport-ybc-draft.html)  
**Approved Navigation Spec:** [`docs/superpowers/specs/2026-11-26-solidworks-viewport-navigation-design.md`](../superpowers/specs/2026-11-26-solidworks-viewport-navigation-design.md)  
**Approval Status:** Explicitly approved by user (`"ok, đồng ý bản mockup UI"`).

---

## 1. Frozen Visual & Layout Contract (1:1 Reference with `solidworks-dual-viewport-ybc-draft.html`)

### 1.1 SOLIDWORKS Light Theme Palette
- **Top Command Header:** `#E6E9ED`, bottom border `#BFC7D1`, brand badge `#0067B8`, primary text `#1E293B`, secondary text `#64748B`.
- **Left PropertyManager Sidebar (`~348–380 px`, resizable via `GridSplitter`):**
  - Sidebar background `#F2F4F7`, right border `#BFC7D1`.
  - Section cards (`1. Input Bent Tube`, `2. Datum & Clocking`, `3. Process & Export Deliverables`, `4. Analytical 5-Stage Error Budget`): background `#FFFFFF`, border `#C6CED6`, header gradient `#EDF1F6 → #E1E7EF`, header text `#1E293B` bold `11px`.
  - **Custom WPF ControlTemplates / Styles (Mandatory):**
    - Standard `Button`: gradient `#FFFFFF → #EEF2F6`, border `#ADB6C2`, text `#1E293B`; hover `#E3F0FC` border `#0067B8`; pressed `#CCE4F7`; **disabled `#E9ECEF` border `#CBD2D9` text `#8A94A0` (never illegible white-on-gray)**.
    - Primary Blue `Button` (`Browse...`, `Save Straight STEP...`, `Export YBC`): `#0078D4 → #005FA8`, white text; crisp disabled template.
    - Primary Green `Button` (`Unbend & Verify AP203`): `#15803D → #166534`, white text; crisp disabled template.
    - `DataGrid` & `DataGridColumnHeader`: header gradient `#ECEFF3 → #DCE2EA`, border `#B0BAC5`, bold `#1E293B` text; alternating rows `#FFFFFF` / `#F8FAFC`; hover `#E8F3FC`; selected row `#CCE4F7` with `#003966` bold text.

### 1.2 Dual Vertical Side-by-Side 3D Viewports (`50% | 5px GridSplitter | 50%`)
- **Shared Top Heads-Up Bar (`#F3F5F8`):** `Fit Both (F)`, `Wireframe` CheckBox, `Bend Labels (B1..Bn)` CheckBox (checked by default), `Rev Wheel` CheckBox, and color legend (`End A #059669`, `End B #DB2777`, `Selected Feed (Y) #0284C7`, `Selected Bend (B) #EA580C`).
- **Left Viewport (`ORIGINAL BENT TUBE (STEP INPUT)`):**
  - Floating translucent white HUD header pill (`#FFFFFFE0`, border `#B8C4D0`) + quick view pill (`Iso`, `Front`, `Top`, `Right`).
  - Always displays source bent 3D mesh, centerline, `R/S/T` triad, `A`/`B` terminal markers (with `LMB` click to select `StartEndId`), and optional `B1, B2...` bend labels.
- **Right Viewport (`UNBENT STRAIGHT TUBE (+Z OUTPUT)`):**
  - Floating translucent white HUD header pill + quick view pill (`Iso`, `Front`, `Top`, `Side/Right`).
  - Displays unbent straight `+Z` 3D mesh + overlays (shows clean light empty-state overlay message before `Unbend & Verify AP203` has been run for the current input/datum).
- **3D Studio Appearance & Cursors:**
  - Viewport backdrop: SOLIDWORKS Sky Vertical `LinearGradientBrush` (`#FFFFFF` at `0.0` → `#EBF2FA` at `0.48` → `#BFD0E4` at `1.0`).
  - Tube material: Satin Steel Blue-Silver (`#8FB6DC` / `#7AA5D2` outer diffuse + soft white specular, `#334E68` inner/backface diffuse so wall thickness and through-cuts stand out clearly).
  - `SolidWorksCursors`: high-contrast dark-navy/blue + white halo so Orbit/Pan/Zoom/Roll cursors are crisp over the light sky gradient.
  - Independent SOLIDWORKS mouse navigation per viewport (`MMB` Free Orbit with dynamic raycast pivot + magenta pivot marker, `Ctrl+MMB` 1:1 Pan, `Shift+MMB` Zoom, `Alt+MMB` Roll, `Wheel` Zoom-to-Cursor, `2×MMB / F` Fit, `Ctrl+1..7` Standard Views).

### 1.3 Bottom Panel — Single Dedicated `YBC BENDING TABLE` + Cross-Viewport 3D Highlighting
- Replaces the legacy `Carrier & Station Schedule` table with **one unified `YBC BENDING TABLE`**:
  - Header bar (`#E6EBF1`): Title `YBC BENDING TABLE`, live summary pill (`Start End: A/B @ Offset° | OD / ID / Wall | Bends: N | Total Developed Length (Lsum): XXXX.XX mm`), `Clear Highlight` button, and `Export CalYBC.json / .CSV...` button.
  - Columns (matching mockup):
    1. `Step #` (`Bend 1`, `Bend 2`, ..., `N (End)`)
    2. `Y — Feed (mm)`
    3. `B — Bend (°)`
    4. `C — Rotate (°)` (shifted so row `i` holds rotation to bend `i+1`, last bend `C = 0°`)
    5. `Larc (mm)`
    6. `CLR / R (mm)`
    7. `Developed Station (mm)` (`start → end`)
    8. `Segment / Laser Cut Notes`
- **Interactive Cross-Viewport Highlighting:**
  - Clicking a row in `YBC BENDING TABLE` highlights **both** its Straight Feed segment (`Y`) in **Sky/Cyan-Blue (`#0EA5E9`)** and its Bend Arc segment (`B`) in **Vibrant SOLIDWORKS Orange (`#F97316`)** simultaneously on **both** the Left Bent Viewport and the Right Unbent Straight Viewport (plus floating callout badges at the bottom-left of both viewports). Clicking `Clear Highlight` (or clicking the active row again) clears the highlight.
