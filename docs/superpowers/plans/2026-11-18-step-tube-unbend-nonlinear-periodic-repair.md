# Nonlinear/periodic bounded repair implementation plan

> Execute inline with executing-plans, TDD and verification-before-completion.
> Extends the approved AcceptedRepair contract (DECISIONS.md 2026-11-18) from
> planar faces to cylindrical, torus and B-spline surfaces. No agent delegation,
> Git setup, dependency installation or repeated permission step is required.

**Goal:** extend native bounded repair to nonlinear/periodic faces, increasing
finite face coverage beyond the current 2/49 while preserving the exact
certificate contract and all existing planar results.

**Architecture:** 
- Cylindrical faces: periodic angular domain, bound seam handling and 
  angular gap closure with exact rational arc-length arithmetic
- Torus faces: doubly-periodic (U,V) domain, handle both periodic directions
  with exact chart transitions
- B-spline faces: bounded control-net perturbation with outward rational 
  derivative bounds, preserve knot vector and weights
- Common: extend MaterialRepairBounds.Compare to handle non-polygon domains,
  add periodic chart validation, maintain exact material/void witnesses

**Tech stack:** .NET 10 / Macad 4.4.2193 / OCCT 7.9.1; existing exact rational,
interval, winding, slab, homotopy and support-derivative arithmetic. net481
contract unchanged.

**Baseline:** P11I planar repair (2/49 faces) verified 2026-11-18. All 28 tests
pass, 1378 independent readback checks, 561 source/binary audit checks. Method
version: p11-representation-11 after this slice.

---

## 1. Baseline and discovery

- [ ] Archive P11I sources/binaries/documents under `p11i-before-nonlinear`.
      Bind p11i-baseline.json hashes.
- [ ] Read native headers for cylinder/torus/BSpline surface and curve APIs:
      `Geom_CylindricalSurface`, `Geom_ToroidalSurface`, `Geom_BSplineSurface`,
      `Geom2d_Curve` variants, `Geom_Curve` variants.
- [ ] Inventory supplied cut input faces by surface type: count cylinders,
      tori, B-splines, planes. Record periodic flags and chart domains.
      Save to `debug_output/p11j-inventory/`.
- [ ] Update DECISIONS.md with nonlinear extension scope confirmation.

Files: new `src/Tube.Cad/NonlinearRepairInventory.cs`,
`tests/Tube.Checks/NonlinearAdoptionChecks.cs`; register in Program.cs.

---

## 2. Behavioral RED: cylindrical periodic repair

Files: new `src/Tube.Cad/CylindricalRepairBounds.cs`, same test file.

- [ ] Add `Validation.NonlinearCylindricalRepair` first. Construct a 
      synthetic cylindrical face with an explicit angular gap (e.g., 0.001 
      rad at R=17mm ≈ 0.017mm arc). Before implementation, reject as 
      unavailable. After construction, require:
      - Different owning native face
      - Exact angular endpoint closure (rational π fractions)
      - Finite repair bound in [gap/2, 0.005] mm
      - Source fingerprint unchanged
- [ ] Add rejection fixtures:
      - Non-periodic cylinder rejection
      - Angular gap > 0.005mm arc rejection
      - Missing seam curve rejection
      - Reversed angular orientation rejection
      - Non-circular cross-section rejection (ellipse → unavailable)
- [ ] Design cylindrical repair method:
      - Map UV domain: U ∈ [0, 2π) periodic, V ∈ [vmin, vmax]
      - Represent seam as exact rational arc: (cos θ, sin θ) with dyadic θ
      - Weld endpoint gaps at shared rational angular midpoints
      - Construct Geom2d_Line pcurves in unwrapped angular chart
      - Create shared native vertices at welded positions
      - Build candidate face with `BRep_Builder.MakeFace` + seam edge
      - Read back: verify periodic seam, orientation, pcurve ranges
- [ ] Extend `MaterialRepairBounds` with periodic domain support:
      - Add `PeriodicDomain` wrapper for cylindrical UV
      - Implement angular winding for seam-crossing loops
      - Add chart-transition validation (U=0 ↔ U=2π continuity)
      - Maintain exact rational arithmetic for arc-length bounds
- [ ] Meaningful check:

```csharp
var report = CylindricalRepairBounds.Compare(
    sourceLoops, candidateLoops, cylinderRadius, work);
Check.True(report.Complete && report.UvUpper >= gapArc/2 
    && report.UvUpper < 0.005, 
    "Cylindrical angular gap is bounded with seam continuity");
```

Run with `scripts/Check.ps1 -Suite Validation -Case 
Validation.NonlinearCylindricalRepair -Configuration Release`.
Expected RED: unavailable proof; expected GREEN: actual analytic interval
enclosed and feature guards pass.

---

## 3. Behavioral RED: torus doubly-periodic repair

Files: new `src/Tube.Cad/TorusRepairBounds.cs`, same test file.

- [ ] Add `Validation.NonlinearTorusRepair`. Construct synthetic torus face
      with gap in U or V direction. Before implementation, reject as 
      unavailable. After construction, require:
      - Exact periodic closure in both U and V (if applicable)
      - Finite repair bound
      - Source fingerprint unchanged
- [ ] Add rejection fixtures:
      - Single-periodic torus (V not periodic) rejection
      - Gap at U=0 seam without chart transition proof
      - Non-planar cross-section rejection
      - Self-intersecting minor radius rejection (R1 ≤ R2)
- [ ] Design torus repair method:
      - Map UV: U ∈ [0, 2π) major, V ∈ [0, 2π) minor (both periodic)
      - Handle doubly-periodic corners: (0,0), (0,2π), (2π,0), (2π,2π)
      - Represent seam curves as rational torus parametrization
      - Weld gaps at shared rational (U,V) midpoints
      - Construct pcurves with periodic chart transitions
      - Build candidate with two seam edges if needed
- [ ] Extend `MaterialRepairBounds` for doubly-periodic:
      - Implement 2D periodic winding (U and V directions)
      - Validate corner chart consistency
      - Add torus-specific rational distance bounds
- [ ] Meaningful check:

```csharp
var report = TorusRepairBounds.Compare(
    sourceLoops, candidateLoops, majorR, minorR, work);
Check.True(report.Complete && report.UvUpper < 0.005,
    "Torus periodic gap is bounded with chart transitions");
```

---

## 4. Behavioral RED: B-spline surface bounded perturbation

Files: new `src/Tube.Cad/SplineRepairBounds.cs`, same test file.

- [ ] Add `Validation.NonlinearSplineRepair`. Construct synthetic B-spline
      face with small control-net perturbation. Before implementation, 
      reject as unavailable. After construction, require:
      - Same knot vector and weights (or explicitly bounded changes)
      - Finite repair bound from control-net displacement
      - Source fingerprint unchanged
- [ ] Add rejection fixtures:
      - Knot vector change rejection
      - Weight change without rational bound rejection
      - Degree elevation rejection
      - Non-rational → rational conversion rejection
      - Control-net displacement > 0.005mm rejection
- [ ] Design B-spline repair method:
      - Accept only degree-equal control-net perturbations
      - Require identical knot vectors (exact rational knot comparison)
      - Bound surface displacement via outward convex hull of Δcontrol nets
      - Use existing `ExactSplineHull` for rational B-spline enclosures
      - Compute two-way Hausdorff bound via slab arrangement on perturbed 
        control nets
      - Validate material/void witnesses survive perturbation
- [ ] Extend `MaterialRepairBounds` for spline domains:
      - Add `SplineDomain` wrapper for B-spline UV
      - Implement control-net based winding (conservative overcover)
      - Add derivative bounds via `SupportLipschitzBounds`
- [ ] Meaningful check:

```csharp
var report = SplineRepairBounds.Compare(
    sourceSurface, candidateSurface, work);
Check.True(report.Complete && report.UvUpper < 0.005,
    "B-spline control-net perturbation is bounded");
```

---

## 5. Integrate with NativeMaterialAdoption

Files: modify `src/Tube.Cad/NativeMaterialAdoption.cs`, same tests.

- [ ] Add surface-type dispatch:
      - `Plane` → existing planar path (unchanged)
      - `Cylinder` → `CylindricalRepairBounds`
      - `Torus` → `TorusRepairBounds`
      - `BSplineSurface` → `SplineRepairBounds`
      - Other → null cost + reason (sphere, cone, surface of revolution)
- [ ] Extend `PlanarRepairReport` → `NativeRepairReport`:
      - Add `SurfaceKind` field (Plane/Cylinder/Torus/BSpline)
      - Add `PeriodicFlags` (UPeriodic, VPeriodic)
      - Add `ChartDomains` (rational U/V ranges)
      - Preserve all existing fields
- [ ] Update fingerprint capture to include surface parameters:
      - Cylinder: radius, axis placement, U/V periodicity
      - Torus: major/minor radius, axis placement, periodicity
      - B-spline: degree, knots, weights, control nets
- [ ] Update binding snapshot to include nonlinear datum:
      - Surface coefficients (exact rational where possible)
      - Periodic chart transitions
      - Seam curve identities
- [ ] Run existing 9 planar repair tests → must still pass unchanged.

---

## 6. Supplied-input coverage and verification

- [ ] Run `Validation.NonlinearSupplied` on both supplied inputs:
      - Cut raw: count finite faces by type (expect > 2/49)
      - Cut processing: same
      - Original raw: same (expect > 0/30 if any nonlinear gaps)
      - Original processing: same
- [ ] Record actual successes per surface type with reasons for failures.
- [ ] Build Release, run all new + existing cases:
      - Full `Validation` suite
      - Affected normalization/pipeline acceptance
      - net481 x86/x64 IPC if worker path changed (opt-in only)
- [ ] Independent Python readback:
      - Decode binding bytes for nonlinear faces
      - Cross-check cylinder/torus/spline coefficients
      - Verify rational arc-length and control-net bounds
      - Target: 500+ new checks
- [ ] Source/binary audit:
      - Freeze new sources, compare against P11I baseline
      - Target: 200+ new audit checks
- [ ] Update PROJECT_STATUS.md with:
      - New coverage numbers (e.g., 15/49 finite faces)
      - Method version: p11-representation-11
      - Verification counts
      - Remaining gap: full P11 still Partial

---

## 7. Checkpoint and handoff

- [ ] Update BUG_TRACKER.md with any new findings.
- [ ] Update p11j-nonlinear-repair-verification.md with actual results.
- [ ] Update p11j-nonlinear-repair-method.md with mathematical derivations.
- [ ] Save fixture results to nonlinear-repair-fixture-results.json.
- [ ] Note remaining obligations:
      - Full tube material/feature coverage
      - Source/carrier/datum recognition bounds
      - Assembly-domain evidence
      - P12 AP203 transfer
- [ ] Record next steps: likely source/carrier recognition or P12, 
      depending on coverage achieved.

---

## Success criteria

- [ ] Cylindrical, torus and B-spline repair implemented with exact certificates
- [ ] At least 10 additional faces have finite bounds (target: 12+/49)
- [ ] All existing tests pass (28+ planar + new nonlinear)
- [ ] Independent readback 500+ checks pass
- [ ] Source/binary audit 200+ checks pass
- [ ] No regression in planar results (2/49 unchanged)
- [ ] Full P11 remains Partial (expected until whole-job bound)

## Risk mitigation

- **Complexity risk:** Each surface type has independent tests; failure in
  one does not block others. Cylindrical first (simplest periodic), then 
  torus, then B-spline.
- **Precision risk:** Exact rational arithmetic for cylinder/torus; outward
  convex hull for B-spline. No floating-point shortcuts.
- **Regression risk:** Planar path unchanged; all 28 existing tests must 
  pass before nonlinear integration.
- **Scope creep:** Reject non-circular cylinders, non-torus surfaces, knot
  changes. Explicit null cost + reason for unsupported types.

## Estimated effort

- Section 1-2 (cylindrical): 2-3 days
- Section 3 (torus): 1-2 days  
- Section 4 (B-spline): 2-3 days
- Section 5-7 (integration + verification): 1-2 days
- **Total: 6-10 days** for complete nonlinear slice
