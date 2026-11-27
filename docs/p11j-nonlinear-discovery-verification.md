# P11J Nonlinear/periodic bounded repair: discovery verification

Date: 2026-11-21, Asia/Bangkok. **Discovery/dispatch slice verified; nonlinear
native construction remains unimplemented.**

P11J Section 1-6 executed inline. The approved bounded-repair contract now has
an inventory of every supplied face by surface type, a dispatch router that
preserves the verified planar P11I path, and behavioral RED fixtures for all
three nonlinear routes. No nonlinear face receives a finite cost yet.

## Supplied-input inventory (actual, raw imports)

| Surface type | Total faces | Finite repairs | Notes |
| --- | ---: | ---: | --- |
| Cylinder | 40 (50.6%) | 0/40 | dispatch only; constructor not implemented |
| Torus | 24 (30.4%) | 0/24 | dispatch only; constructor not implemented |
| Plane | 10 (12.7%) | 2/10 | P11I planar path unchanged via dispatch |
| B-spline | 5 (6.3%) | 0/5 | dispatch only; constructor not implemented |
| Other/Error | 0 | — | none observed |

Combined cut (49 faces) and original (30 faces): **79 faces, 2 finite**
(2.5%). The two finite planar faces are the same P11I successes, re-obtained
through the new dispatch path. Unsupported faces keep null cost and explicit
reason. Original input: 0/30 finite.

**Discovery implication:** cylindrical and torus surfaces dominate the supplied
inputs (64/79 faces = 81%). Reaching the P11J coverage target (12+/49 on the
cut input) requires at least one of the nonlinear constructors to work on
actual faces; the dispatch layer is ready and the failure reasons are explicit
placeholders, not budget arithmetic gaps.

## Verification

- Final Release solution build: **0 errors / 6 known bridge facade warnings**
  (identical to P11I baseline).
- Focused run: **8/8 pass** across inventory, three nonlinear behavioral RED
  fixtures, surface classification, planar dispatch and unavailable-dispatch
  fixtures. RED fixtures assert unavailability against explicit synthetic
  sources (cylindrical angular gap, torus U-seam gap, B-spline control-net
  perturbation); each must reject until its constructor is implemented.
- Source/binary baseline: P11I planar files archived under
  `debug_output/p11i-before-nonlinear/` with SHA-256 manifest
  `p11i-baseline.json` before any P11J source was written. Planar production
  sources were not modified by this slice.
- Full-All or IPC run not repeated; default worker/import paths unchanged.

## New components (all discovery-layer, opt-in)

- `src/Tube.Cad/NonlinearRepairInventory.cs` - per-face surface classification
  with periodic flags and gap-risk heuristics.
- `src/Tube.Cad/NativeRepairReport.cs` - extended immutable report carrying
  surface kind, periodicity, seam evidence and per-type bound fields;
  `FromPlanar` preserves every P11I planar field.
- `src/Tube.Cad/NonlinearMaterialAdoption.cs` - `ClassifySurface` +
  `RepairFace` dispatch. Plane routes to the verified P11I constructor;
  cylinder/torus/B-spline return unavailable with explicit reason.
- `src/Tube.Cad/CylindricalRepairBounds.cs` - periodic (U,V) loop model, seam
  closure detection, angular-to-arc utilities. `Compare` validates inputs and
  returns unavailable pending construction logic.
- `src/Tube.Cad/TorusRepairBounds.cs` - doubly-periodic loop model, U and V
  seam detection, R>r validity guard. `Compare` returns unavailable pending
  construction logic.
- `src/Tube.Cad/SplineRepairBounds.cs` - degree/knot/weight preservation
  checks, control-net perturbation bound (capped 0.005 mm), derivative
  heuristics. `Compare` returns unavailable pending construction logic.
- `tests/Tube.Checks/NonlinearAdoptionChecks.cs` - 8 registered Validation
  cases including the supplied-input inventory above.

## Remaining acceptance

Full P11J remains **Partial**: no nonlinear native construction, no candidate
readback, no actual nonlinear repair bound on any supplied face. Full P11
remains Partial: no repaired whole tube, no pre-export/global bound, no
0.05 mm certificate, GeometryCertified=false. P12 and GUI remain unopened.

Next implementation obligations, in inventory-weighted order:

1. **Cylindrical construction** (40 faces): extract axis/radius, read loops in
   (U,V), weld angular gaps at shared rational midpoints, build candidate with
   seam edge, full readback. This alone can unlock the coverage target.
2. **Torus construction** (24 faces): doubly-periodic chart transitions at
   both seams, corner handling (0,0)/(0,2π)/(2π,0)/(2π,2π).
3. **B-spline construction** (5 faces): bounded control-net perturbation with
   preserved knots/weights; reuse `SplineRepairBounds` checks.
4. **Planar gap recheck** (8 failing faces): reasons are exact-UV endpoint and
   affine-line limitations already documented in P11I - may be fixable
   separately.
5. Then: shared interfaces, complete tube material coverage, raw STEP
   transfer, source/carrier/datum sensitivity, P12 verification.

Machine-readable results: this discovery slice did not alter any fixture
results file. Supplied-inventory output is retained in the Validation stdout
log under `debug_output/checks/20261120T164843345-7599a74da1324d498d36bdca7aa4fd00/`.
P11I baseline binding: `debug_output/p11i-before-nonlinear/p11i-baseline.json`.
Notebook: `b9438774-8fa9-4a93-8d0b-99a18ee704db`.
