# Planar bounded repair implementation plan

> Execute inline with executing-plans, TDD and verification-before-completion.
> User approved AcceptedRepair on 2026-11-18. No agent delegation, Git setup,
> dependency installation or repeated permission step is required.

**Goal:** construct and certify a real repaired native planar face against the
explicit accepted source reference, while preserving unknown original-native
costs and full-job gates.

**Architecture:** a conservative polygon certificate validates full simple
outer/hole loops. A planar native constructor welds endpoint gaps into shared
degree-1 Bezier pcurves/3D edges on a new face. Exact residual cells and independent
material witnesses bound the filled-set change; actual curve and vertex data
are checked separately. Scoped pre-export/full-path budgets retain distinct
reference identities and nullable missing stages.

**Tech stack:** .NET 10 / Macad 4.4.2193 / OCCT 7.9.1; existing exact rational,
interval, winding and slab arithmetic. net481 contract stays unchanged.

## 1. Baseline and accepted contract

- [x] Read primary-source/native-header research, existing design and method-10
  checkpoint. Preserve the 221-file P11H baseline under `p11i-before-source`.
- [x] Record the actual user choice in `docs/DECISIONS.md`; update the design
  with planar-first execution. Native-original cost remains null.
- [x] Freeze the exact source/input inventory before final build and actual
  production/test binaries before verification. Keep every RED/GREEN log.

## 2. Behavioral RED and exact polygon certificate

Files: new `src/Tube.Cad/MaterialRepairBounds.cs`,
`tests/Tube.Checks/NativeAdoptionChecks.cs`; register checks in
`tests/Tube.Checks/Program.cs`.

- [x] Add `Validation.NativeRepairPolygonBounds` first. It constructs an outer
  square with a hole, moves the right boundary by exactly 1/1024 mm, and requires
  a finite material upper between 1/1024 and 0.005 mm. A missing certificate
  returns unavailable before implementation, producing behavioral RED.
- [x] Add rejection fixtures for a lost hole, reversed hole, crossing boundaries,
  cancelling annulus, touching/nonincident loops and exhausted work. Exact
  endpoint and intersection predicates must not use a tolerance epsilon.
- [x] Validate simple oriented closed polygons, disjoint nested holes and
  nonempty material/void witnesses. Use `ExactPolygonResidual.Reduce/Cells` for
  the complete symmetric-difference overcover, then certify each cell against
  independent source/output material witnesses. Retain rational witnesses and
  outward vertex-to-point distances in the report.

Meaningful check:

```csharp
var bound = MaterialRepairBounds.Compare(sourceLoops, candidateLoops, work);
Check.True(bound.Complete && bound.UvUpper >= 1.0 / 1024
    && bound.UvUpper < 0.005, "Full material, including holes, is bounded");
```

Run the selected case with `scripts/Check.ps1 -Suite Validation -Case
Validation.NativeRepairPolygonBounds -Configuration Release`, using the existing
process-level ExecutionPolicy Bypass wrapper. Expected RED: unavailable proof;
expected GREEN: actual analytic interval enclosed and feature guards pass.

## 3. Actual planar native construction and readback

Files: new `src/Tube.Cad/NativeMaterialAdoption.cs`, same test file.

- [x] Add `Validation.NativeRepairPlanarConstruction`: source has an explicit
  dyadic gap on a planar rectangle. Before implementation, reject as unavailable.
  After construction, require a different owning native face, exact endpoint
  closure, full edge/vertex correspondence, a finite repair bound and an unchanged
  source fingerprint. OriginalNativeCost stays null.
- [x] Restrict initial inputs to identity-placed planes and finite affine line
  pcurves/3D curves. Accept generated planar pcurves only with an independent
  continuous lift residual. Read all oriented occurrences with existing
  `TrimReferenceCycles.Read`; preserve outer/hole roles.
- [x] For each shared vertex choose the rounded exact midpoint between the
  previous end and next start in UV. Use identical shared binary64 UV poles in
  adjacent degree-1 Bezier pcurves; map each corner through the original plane
  with outward arithmetic and create shared native vertices and Bezier 3D edges.
  Preserve the support. Create a new face through audited BRep builder APIs.
- [x] Read back actual pcurves, poles, ranges, orientations, vertices, placement
  and surface; prove candidate loops exactly closed/simple with proper holes.
  Validate standard/exact native consistency as a separate gate. Bound complete
  affine 3D traces by endpoint residuals and every stored vertex independently.
  Reject large displacement, unsupported curve kinds or any incomplete lineage.
- [x] Return an immutable report plus independently owned candidate only when
  all local predicates and the explicit repair cap pass. On failure dispose
  the private candidate; retain null cost/reason. Never modify source or tolerances.
- [x] Add `Validation.NativeRepairGuards`: a 0.06 mm displaced native vertex,
  nonlinear/periodic support, reversed/crossed holes, changed bindings and missing
  representation evidence cannot acquire a cost from the policy selection alone.

Audited native calls: `Geom_BezierCurve(Array1OfPnt)`,
`Geom2d_BezierCurve(Array1OfPnt2d)`, `BRep_Builder.MakeFace/UpdateEdge`,
`BRepBuilderAPI_MakeEdge(curve,v1,v2,0,1)`, native wire/vertex builders and
`BRepCheck_Analyzer`. Verify exact signatures in saved release headers before use.

## 4. Scope-separated budget report

Review refinement: native text BRep serialization rounds vertex coordinates and
some scalar fields. The local adoption proof additionally requires a complete
binary64 affine representation binding; one-ULP vertex changes must invalidate
reuse even when the legacy text fingerprint is unchanged. Retain full binding
bytes and native coordinates for independent readback. See the method/review
documents; this does not alter legacy comparator fingerprints or default paths.

Files: new `src/Tube.Cad/RepairBudgetLedger.cs`, same tests.

- [x] Add `Validation.NativeRepairBudgetScopes`. A complete conditional fixture
  pre-export path is finite, its full AP203 path is null without P12; a foreign
  repaired reference, missing adoption report or missing stage stays unavailable.
  Two sequential 0.03 mm stages never pass a 0.05 mm check.
- [x] Construct budget identities from the actual accepted-reference/candidate
  proof object. Keep original raw-native adoption costs null. Reuse the existing
  outward composer; do not rewrite the already verified arithmetic.
- [x] Reports distinguish `AcceptedRepairPreExport`, `AcceptedRepairAP203` and
  `OriginalNativeAP203`. Conditional numeric stage fixtures are labelled as such;
  they do not certify an actual job or assert actual domain/Lipschitz evidence.

## 5. Supplied inputs, review and checkpoint

- [x] Add `Validation.NativeRepairSupplied`: run the conservative local repair
  over both supplied raw and processing imports, save each finite/null result
  with input/candidate hashes and reasons. Record actual successes only. A
  polygon-only slice is expected to leave nonlinear/periodic faces unavailable.
- [x] Build Release, run all new cases, the existing exact residual/winding/
  homotopy analytic cases and affected normalization/pipeline acceptance. Broaden
  to actual IPC/build matrix when an integrated worker path changes; this slice
  remains opt-in and does not alter existing default worker/import behavior.
- [x] Independently read back rational distances and candidate coefficients;
  compare source hashes and legacy metrics. Review material/void correspondence,
  resource guards, failure ownership and report binding inline.
- [x] Update PROJECT_STATUS/readiness, results and verification with actual
  source/binary hashes. Full P11I/P11 remains Partial until nonlinear/periodic
  native construction, shared interfaces, raw STEP/source recognition and complete
  budget prerequisites are proved. P12 and GUI remain unopened.

This is the first native-construction slice of the approved design. It does not
claim to repair the entire 49-face tube or close all five budget stages.

Verified checkpoint: [results](../../planar-repair-fixture-results.json). All checkboxes refer to this planar slice; full P11 stays Partial.
