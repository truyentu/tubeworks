# P11C trim residual and terminal enclosure implementation plan

> Execute inline with executing-plans and TDD. User authorized P11C; no agents,
> dependency changes, source-asset changes, Git initialization or STEP publication.

**Goal:** Bound supported generated planar projection residuals and independently
enclose terminal directional extrema, preserving unresolved trimmed-domain and
source-reference obligations.

**Architecture:** Generated-pcurve residuals are separate evidence, never an
automatic trim-domain audit. Directional extrema combine outward support/curve
enclosures with stored-vertex witnesses. Nominal CutEnvelope values are checked
against these intervals, conditional on the actual selected source portion and
stored direction. Unsupported representations return Unverified.

**Stack:** Locked Macad4.4.2193 / OCCT7.9.1, existing C# net10 worker; unchanged
netstandard2.0 and net481 client compatibility.

## Mathematical scope

- Plane lift is O + X*u + Y*v. Compare its line/conic coefficients or positive
  equal-basis rational spline poles against the stored 3D curve using outward
  arithmetic. For lines use ||deltaO|| + max|t|*||deltaD||; for bounded conics use
  ||deltaO|| + ||deltaCos|| + ||deltaSin||. Equal positive spline bases use the
  maximum lifted pole displacement, with the existing audited continuation bound.
- A finite residual does not prove a homeomorphism of trimmed material domains.
  Keep ExactPlanarProjection and FaceTrims.Match fail-closed. Do not introduce an
  epsilon coefficient match or a general winding/homotopy theorem.
- For h(p)=direction dot (p-origin), enclose every selected face support over its
  audited UV box, every bounded 3D edge and every stored vertex. Plane/cylinder,
  line/conic, extrusion and positive nonperiodic spline families are supported.
  Signed continuation must enclose its denominator or fail closed.
- Stored vertices give max lower witnesses and min upper witnesses. The full
  support enclosure gives max upper and min lower bounds, even when its extrema
  are trimmed out. A loose enclosure must remain Unverified, never be called a
  bounded extremum within 0.05 mm.
- Against a nominal extremum q and enclosure [a,b], error upper is
  max(|a-q|,|b-q|); error lower is distance(q,[a,b]). All arithmetic is outward.
  Direction/frame/ownership/source recognition remain explicit separate metrics.

## Task 1: RED projection fixtures

Files: tests/Tube.Checks/TrimEnvelopeBoundChecks.cs; tests/Tube.Checks/Program.cs.

- [x] Register Validation.PlanarProjectionResiduals. Exercise a line offset 0.06,
  a conic offset 0.02 and a positive rational spline offset 0.03 using native
  curves/edges; require full-domain upper bounds to include the analytic offsets.
- [x] Add unsupported basis/range/placement negatives. Confirm RED before adding
  src/Tube.Cad/PlanarProjectionBounds.cs, then GREEN with coefficient bounds.

## Task 2: RED directional extrema fixtures

Files: src/Tube.Cad/DirectionalBounds.cs; tests/Tube.Checks/TrimEnvelopeBoundChecks.cs.

- [x] Register Validation.DirectionalEnclosures. A native finite plane and an
  annular cylinder have independent axial extrema; intervals must contain them.
- [x] Register Validation.EnvelopeHiddenPeak. Use the existing Bezier 0.4 peak;
  require its enclosure to include that peak and refuse a tight zero-peak claim.
- [x] Register Validation.EnvelopeTrimmedMaximum. Trim out the support maximum;
  that excluded full-support maximum must not pass as the material extremum.
- [x] Register Validation.EnvelopeUnsupported. Nonidentity placements and missing
  selected face indices must fail closed; no sampling/OCCT extrema upper fallback.
- [x] Observe intended RED, then implement analytic/control-net projection and
  stored-vertex witnesses. Keep fixed complexity guards and explicit reasons.

## Task 3: integrate and exercise real files

Files: src/Tube.Cad/BoundedFaceComparer.cs; src/Tube.Cad/CutEnvelopeBoundVerifier.cs;
src/Tube.Cad/GeometryVerifier.cs; src/Tube.Domain/ValidationModel.cs;
tests/Tube.Checks/TrimEnvelopeBoundChecks.cs.

- [x] RED real supplied pipeline: retain explicit residual evidence for the 28
  generated planar edge occurrences without setting ProjectionAudited; retain
  unresolved trim correspondence and null whole-job upper.
- [x] RED supplied CutEnvelope rows: compare both actual source terminal portions
  against independent directional enclosures. Save interval endpoints and gaps.
- [x] Integrate per-edge residual rows and terminal metrics; bump method version.
  Preserve all mandatory Section/CarrierReference/InputReference/ErrorBudget rows.
- [x] Run targeted new cases, complete Validation, solution build and actual IPC
  runtime matrix. Broaden to All once final code is stable.

## Task 4: review and checkpoint

- [x] Inline correctness review: domain versus boundary, all selected-face/edge/
  vertex coverage, weight and continuation guards, finite bounds, no silent native
  placement, no tolerance increase, unchanged source hashes and diagnostic flags.
- [x] Save new P11C results/review/verification, source hashes and test paths.
- [x] Update PROJECT_STATUS, method notes and readiness. Mark scope Partial if
  actual trim domains/terminal intervals remain unresolved; do not close P11 or P12.

## Remaining acceptance work

The 33 nonidentical trim pairs require a separate complete-domain method, not
coefficient closeness. Exact generated projection extension alone cannot resolve
the 28 observed rounding residuals. Section/source recognition, normalization and
composed end-to-end ErrorBudget remain required even if terminal bounds tighten.

## Executed refinements

Generated projection reporting includes all36generated assembly edge occurrences,
including the8previously exact lines. The28initially unaudited occurrences remain
explicit; no coefficient epsilon is introduced. Conic identity is an exact dyadic
coefficient proof, independently of its finite residual metric.

Additional RED/GREEN covers quarter-conic witnesses, restricted positive rational
splines, hidden interior peaks, a restricted ruled patch, single-line A/B terminals
and a0.06mm nominal mutation. A multi-span linear-axis interior crease excludes
the ruled boundary shortcut. The real B-terminal surface is a4x2degree3x1patch:
full UV-box refinement alone remained loose, so the proven single-span ruled
boundary method is used. It covers every actual trim parameter interval.

Refinement performance was reviewed on the observed113-pole/111-knot pcurves.
One-pass inner enclosures, restricted homogeneous Bernstein control nets and
active-span centering avoid nested work on interval coefficient uncertainty.
The h(t)=100+t regression was RED before span-local centering and GREEN after it.
All finite remaining cells are kept; only the work/tightness changes.

## Verified scoped checkpoint

Release build returned 0; final All passed 180 executions / 0 failures, including
41 Validation cases and both IPC groups on net10/net481 x86/x64. All remains
Incomplete (exit 2) only for unopened RoundTrip/Recovery. Both supplied terminal
interval pairs are Verified within their stated conditional scope. Cut strict
trim coverage remains 39/80; full P11/P11C acceptance stays Partial. Evidence and
remaining obligations: [P11C verification](../../p11c-verification.md).
