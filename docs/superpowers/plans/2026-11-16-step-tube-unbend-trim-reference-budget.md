# P11D exact trim restrictions, reference evidence and budget obligations

> Continue the authorized P11 master design inline with executing-plans and TDD.
> No subagents, Git initialization, dependency change, source asset edits, STEP
> publication or hardware/controller action. The user's instruction to continue
> covers normal implementation and verification without repeated approval.

**Goal:** Extend provable trim correspondence to exact restrictions/segmentation,
record bounded source-reference evidence, and expose each missing composition
obligation before P12 without promoting incomplete proofs.

**Architecture:** Preserve strict coefficient matching first. A fallback compares
oriented interval coverage of identical unwrapped pcurve bases within each unique
outer/inner loop. Return span pairs, not whole-edge bijections; compare bounded
3D curves over every matched span. Separately audit normalization support/3D-curve
copy correspondence and emit an explicit budget ledger. No generated projection
epsilon, sampling certificate or guessed raw translator bound is permitted.

**Stack:** Locked Macad4.4.2193/OCCT7.9.1; native net10 x64, shared netstandard2.0,
net481 client compatibility unchanged.

## Design and alternatives

1. Recommended: exact restrictions and interval unions. Equal base coefficients,
   parameter coordinates and oriented coverage imply equal boundary traces even
   after splitting. This is narrow but independently checkable without a general
   perturbation theorem. Each parameter cell must have exactly one occurrence on
   each side; gaps, duplicates, reversed orientations and ambiguous loops reject.
2. General bounded winding/homotopy: potentially handles rounded loops, but needs
   a proof tied to actual B-rep material semantics, closure and periodic seams.
   Existing NotebookLM sources do not prove it; it is excluded from this slice.
3. Denser native probes: useful diagnostics, cannot certify complete domains.

InputReference must distinguish raw STEP transfer, normalization supports/3D
curves, and normalization material domains. The cut input rebuilds 45 pcurves;
unchanged supports/3D curves cannot imply unchanged trimmed material. Source
section/carrier recognition and composed-path uncertainty remain separate.

## Task 1: exact trim span correspondence

- [x] Add `tests/Tube.Checks/TrimReferenceBudgetChecks.cs`, register it in Program.
  RED: a plane rectangle whose edge is split into exact parameter restrictions
  must retain a finite continuous face bound. RED: a wrapped exact pcurve must
  compare to its basis on the actual edge range.
- [x] Implement `TrimSpanCorrespondence` in `src/Tube.Cad/TrimSpanCorrespondence.cs`.
  Unwrap only Geom2d_TrimmedCurve with actual range containment; compare exact
  coefficients via PartitionCurveIdentity. Build shared sorted interval endpoints;
  on each nonempty cell require exactly one active edge per side and equal edge
  orientation. Match loops uniquely with identical outer role and orientation.
- [x] Integrate span bounds in BoundedFaceComparer without weakening FaceTrims.Match
  or ProjectionAudited. 3D curve locations/ranges must cover every returned span;
  compare actual endpoint vertices separately with complete source/target coverage.
- [x] Negative cases: missing interval, duplicate interval, reversed edge/loop,
  changed basis, shifted domain and lost hole. Real input reports retain all rows
  and null whole-job upper if any required domain remains unproved.

## Task 2: source/reference evidence

- [x] Add RED native normalization checks distinguishing unchanged 3D geometry from
  replaced pcurves. Check both supplied inputs and preserve original SHA-256.
- [x] Add a normalization representation audit while native copy history is alive:
  all source faces, wire/edge/vertex occurrences accounted; support and 3D curve
  enclosures retained separately from trim-domain correspondence. Unsupported
  placements/families return null bounds with reasons. Do not certify raw transfer.
- [x] Persist this audit through ImportedStep/normalization diagnostics; expose
  remaining raw-transfer and material-domain uncertainties explicitly.
- [x] Bound each selected native cylinder/torus support against an explicit ideal
  support derived from stored carrier data. Test a 0.06 mm nominal-radius mutation;
  retain the mandatory unresolved complete CarrierReference and Section rows.

## Task 3: budget obligations

- [x] Add RED budget tests: two sequential 0.03 mm bounds must enclose at least
  0.06 mm; a missing stage stays Unverified/null; incompatible reference domains
  cannot compose; alternative covered regions aggregate by max only after path
  composition. No stage upper is inferred from a native tolerance.
- [x] Implement a bounded pre-export composition ledger with explicit domain and
  reference identities. GeometryVerifier retains unresolved complete-path
  InputReference/CarrierReference/Section/ErrorBudget and P12 translation rows.
  Report local evidence without manufacturing an end-to-end bound.

## Task 4: verification and delivery

- [x] Review actual native mismatch attribution, supported mathematics, ownership,
  full interval coverage, unchanged source assets and diagnostic-only flags.
- [x] Run new targeted RED/GREEN cases, full Validation, Release build and All
  including actual net10/net481 x86/x64 diagnostic IPC. Record actual counts.
- [x] Save source/binary hashes, native reports, research limits, verification and
  PROJECT_STATUS/readiness checkpoint. Preserve all frozen P11/P11B/P11C evidence.

Final evidence: 190 passing executions / 51 Validation / 0 failures; All remains
Incomplete solely for unopened RoundTrip/Recovery. Source/binary/input evidence
collection passes 319 checks. See [verification](../../p11d-verification.md) and
[results](../../trim-reference-budget-fixture-results.json). These completed
scoped checks do not close the remaining acceptance obligations below.

## Remaining acceptance

Rounded/generated planar loops, nonidentical pcurve bases, arbitrary periodic
reparameterization, source section/carrier extraction, raw STEP transfer and
normalization material uncertainty need complete-domain evidence. P12 remains
closed until pre-export obligations are resolved; this plan does not authorize
assigning zero to any unavailable bound.
