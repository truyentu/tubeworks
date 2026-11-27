# P11G residual reference bounds implementation plan

Execute inline with executing-plans/TDD/verification. User authorized continuation
through bounded references, native-reference cost and error budget. No agents,
Git initialization, GUI, installs, machine actions, tolerance changes or publication.

**Goal:** bound nonidentical closed winding references without assuming every
curve trace bounds material; carry proved reference error separately from native
adoption and the complete source-to-STEP budget.

**Design decision:** general nonlinear arrangements are expensive; essential-trace
homotopy needs an additional unimplemented certificate. The18remaining cut A/0
pairs cancel their nonlinear currents exactly. Start with their rational polygonal
difference: normalize collinear multiplicities, require zero vertex divergence,
split at all endpoint/intersection U events, and sweep exact winding trapezoids.
Their closed union covers the symmetric difference of the filled references.
Certify an independent source/output material witness segment near each trapezoid
by exact nonzero winding and complete trace avoidance. Convex distance-to-segment
is bounded by its maximum on the trapezoid vertices. Outward support/pose Lipschitz
and displacement bounds then give a two-way3Dreference bound. No material witness
means unavailable, including cancelling/empty domains. No sampled acceptance.

**Architecture:** reuse the audited cycle reader/nonlinear identity logic with
unchanged exact-cycle behavior. Add ExactPolygonResidual (arrangement),
ReferenceWinding (certified chord homotopy), and TrimReferenceBounds (witnesses,
support bounds/report). Add only separate TrimReferenceBound metrics, preserving
all existing metric objects and native costs. Method9. Exact rational arithmetic,
scalar spline interval enclosures and plane/cylinder coefficients use existing
pinned Macad4.4.2193/OCCT7.9.1 APIs.

## Task1: archive/research/RED
- [x] Archive all previous tested files/binaries and current evidence, preserving
  their hashes before mutations. Write derivation and review source limitations.
- [x] Add Validation.ReferenceResidualSliver through BoundedFaceComparer. A small
  perpendicular pcurve shift cannot pass exact-cycle equality; require a separate
  finite bounded-reference metric while native /trim and cost stay null. Run RED.

## Task2: exact residual/witness implementation
- [x] Extract shared cycle inventory and nonlinear-current guard without changing
  method8results. Normalize rational line supports and verify a closed1-current.
- [x] Exact vertical slabs: include all endpoint and intersection abscissas,
  signed multiplicity, vertical boundaries, collinear overlaps, crossing nodes,
  zero-winding exclusion, closed trapezoid coverage and explicit work limits.
- [x] Certify winding along an entire witness segment: exact line intersection
  tests; cached spline interval boxes and chord substitution only when a convex
  box avoids the segment; recursively subdivide or fail closed. Count winding
  with exact half-open ray crossings, including all loops/connectors.
- [x] Bound distance from each convex residual cell to an actually certified
  source/output material segment. Candidate offsets are search only. Every
  accepted segment has a full no-intersection/nonzero-winding certificate.
- [x] Independently bound support displacement and source-pose/output Lipschitz
  constants. Sum directed reference errors outward. Preserve native costs/null
  full-job upper. Unsupported nonlinear residuals/supports remain unavailable.

## Task3: adversarial/native verification
- [x] Test analytic polygon areas/winding, intersections/verticals/retraces,
  holes, reversed/duplicate loops, cancellation to empty, wrong support, off-chart
  placement, ambiguous/unsupported endpoint forms and resource guards.
- [x] Run supplied A0/B90 and all33normalization references; save coverage/reasons
  and bind fingerprints. Add supplied regression from observed counts, without
  treating failure of a sufficient test as proof that filled sets differ.
- [x] Review whether remaining normalization/unstored projection references need
  a generalized nonlinear certificate. Establish native adoption obligations
  independently; do not substitute tolerances or references for native cost.

## Task4: budget/checkpoint
- [x] Compose only proved reference stages; retain explicit missing native/input/
  carrier/section/datum/STEP stages. Complete a stage only with the necessary proof.
- [x] Final Release/All + actual net10/net481x86/x64 IPC; freeze changed sources,
  collect independent rational checks and compare every prior metric/fingerprint.
- [x] Update status/readiness/verification with actual coverage, budget limits
  and remaining work. P12 acceptance remains dependent on these proofs.

Research: notebook b9438774-8fa9-4a93-8d0b-99a18ee704db, query5d28c8a1ff4b,
prior Freire/OCCT sources in docs/research-p11g-sources. The new query returned
generated reasoning without citations; its extra claims are not authoritative.
The slab/witness argument is a project derivation from winding additivity and
local constancy. Witnesses need not lie inside residual cells. No finite stopping
rate or native-classifier adoption theorem is assumed.

## Verified scoped outcome

The rebuilt supplied A0 regression proves26/26closed reference pairs (the8exact
cycle pairs plus18nonidentical polygonal residual pairs), with maximum reference
upper1.7600995474886056e-8mm. All native trim/cost obligations stay unchanged.
Search now includes diagonal degenerate material segments for small corner cells;
every returned witness requires exact trace separation and nonzero winding.
Per-cell rational vertices/witnesses support independent distance readback.

The33normalization references remain unsupported:27fail the exact nonlinear
current cancellation test;6lack stored pcurves. Failure of a sufficient matching
test is not a proof that filled domains differ. Resolving them needs generalized
nonlinear corridor/domain certificates and independently defined/audited generated
projection references. This implementation does not silently extend stored-only
reference semantics.

Native adoption and the full error budget are **not completed** by this slice.
The source excerpt in research-p11g-residual-reference-bounds.md explicitly leaves
gap-connecting trajectories unspecified; classifier tolerances do not supply the
missing distance theorem. A canonical material/repair reference contract plus
bounded correspondence is a prerequisite, in addition to source/carrier/section/
datum and translator obligations. Final Release/All/IPC/probe verification and independent readback pass. All216
executions pass,0failures. This is scoped implementation verification; no full
P11/P12 acceptance or product STEP claim follows.
