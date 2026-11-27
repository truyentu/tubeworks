# P11G residual reference bounds: inline review

Date: 2026-11-17. Review performed inline; no agents, Git repository, GUI,
dependency changes or machine operations.

## Scope and mathematical review

- Exact nonlinear current cancellation is a sufficient test. A failure does not
  assert unequal material domains. Normalization's changed nonlinear pcurves
  remain unsupported by this slice; stored/generated references stay distinct.
- Rational collinear reduction preserves signed current, including overlap and
  retraces. Every surviving endpoint has zero divergence. Slab events include
  all pairwise segment intersections and endpoint abscissas; midpoint ordering
  is valid only within those exact slabs. Vertical edges contribute event limits,
  and the closure of nonzero-winding trapezoids covers event-line material limits.
- We cover a superset of the symmetric difference; regions with both winding
  numbers nonzero but unequal are allowed in the cover. We do not infer that a
  trace is essential or that a narrow strip necessarily bounds retained material.
- Both sides require their own nonzero-winding witness for every cell. A witness
  is an entire segment, possibly a point. Native classification and sampled
  endpoint classification are not used as certificates.
- Spline subarcs and exact endpoint chords lie in the same convex interval box.
  A box avoiding the whole witness segment gives a valid winding-preserving
  homotopy. Exact line/segment avoidance and all-loop winding retain holes and
  cancellation. Depth/work guards return unavailable, never guessed inside.
- Distance to a convex segment is convex. Exact projected distances at all cell
  vertices therefore bound its entire cell. Rational-to-binary64 conversion,
  sqrt, support displacement, Lipschitz constants and their composition round
  outward. UV angular/linear coordinates are converted through actual support
  derivative bounds, rather than labelled directly as millimetres.
- Plane/cylinder support/placement guard remains explicit. No rounded periodic
  modulo, coefficient epsilon, source reparameterization or native repair is used.

## Implementation review

`TrimReferenceCycles` only exposes its existing reader and nonlinear-current
check internally. Its exact comparison behavior remains unchanged. The new
`ExactPolygonResidual`, `ReferenceWinding` and `TrimReferenceBounds` files isolate
arrangement, full-segment membership and mapped error composition. The comparer
adds reference-only metrics and three explicit local budget links without
replacing prior native /trim, /surface, /3d-trims or normalization objects.

Search step sizes, tiny-cell thresholds and early stopping affect availability
and tightness only. Each returned witness still needs full trace separation and
nonzero winding; the reported numerical bound is computed independently.
Diagonal point candidates are necessary at small corner cells. Searching only
normals to individual residual edges reproduced a failing supplied regression.
Per-cell exact vertices, witness endpoints, nonzero winding and outward distance
bounds are retained for an independent rational distance readback.

The local budget includes source native adoption, proved reference displacement,
and output native adoption. The first/last costs remain unavailable. Their growth
factor 1 refers to comparison in the already declared output coordinate frame;
it does not claim source recognition/pose uncertainty or whole-job sensitivity.
The complete job ledger retains all five mandatory stages and its null upper.

## Verification corrections

- Initial reference-sliver RED reproduced absence of the bounded metric.
- All-corners RED reproduced failure to find certified material witnesses.
- The first attempted corner GREEN reused the RED DLL: Copy-Item preserved the
  restored file timestamp and MSBuild skipped compilation. This run is retained
  as a failed verification attempt, not counted as a proof. Touching the restored
  source and rebuilding produced a genuine passing 26/26 supplied regression.
- A concurrent build also met a DLL file lock held by an owned test process.
  Final verification is sequential: build, binary freeze, All, independent probe,
  then hash/metric checks. No old frozen evidence is overwritten.
- Budget RED reproduced the missing native adoption links. Final GREEN and full
 216-execution regression now pass; independent source/binary/metric readback
 also passes. Full native/source/STEP acceptance remains Partial.

## Remaining acceptance limits

The retrieved OCCT manual example leaves gap-connecting trajectories undefined;
the pinned classifier headers offer no material-distance theorem. The generated
NotebookLM answer is not used to assert unsupported implementation behavior.
Native adoption cannot be assigned entity tolerance or zero by assumption.
Full P11G/P11 and P12/GUI acceptance remain open until native semantics/repair,
normalization and source/carrier/section/datum/translator budgets are proved.
