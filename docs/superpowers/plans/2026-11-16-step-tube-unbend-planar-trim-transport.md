# P11E planar trim transport implementation plan

> Execute inline with executing-plans and TDD under the user's authorization to
> fix P11E. No agents, Git initialization, dependency changes, source asset edits,
> GUI, STEP publication or hardware operations. The workspace is not a Git repo.

**Goal:** Prevent planar UV trim coefficients from being regenerated during rigid
straight-piece transformation, and measure the resulting real trim coverage.

**Architecture:** Keep the current conservative comparator. Before recording a
transformed piece snapshot, use native transform history to attach independent
copies of its source planar pcurves to the mapped output edges, preserving exact
bounded ranges. Enforce this correspondence in P09 verification. This explicitly
preserves representation on the independent output; it does not establish a
general perturbation/homotopy theorem or change raw normalization semantics.

**Tech Stack:** Locked Macad4.4.2193/OCCT7.9.1, net10 x64 CAD worker and tests;
netstandard2.0 contracts and net481 clients unchanged.

## Evidence and alternatives

The P11C/P11D supplied cut survey has 39/80 proven trim pairs. Of 41 unresolved,
15 are planar and 26 cylindrical. Some planar coefficients change by one ULP.
Locked `OCCT791-BRepTools_TrsfModification.cxx`, NewCurve2d lines334--336, returns
false for planes: planar pcurves can be regenerated after transformation.
PartitionVerifier already establishes equal generated planar coefficients before
P09, whereas UnbendVerifier currently permits planar coefficient changes.

Preserving those source coefficients is preferred to weakening identity tests.
A bounded winding/homotopy comparison would need actual exactly closed cycles
and a justified relation to toleranced B-rep domains. NotebookLM query
5144d87934c2 supplies no primary proof/citations; its generated tolerance claims
are not accepted as proof. General perturbed/periodic domains remain separate.

## Task 1: reproduce planar transport loss

Files: new `tests/Tube.Checks/PlanarTrimTransportChecks.cs`, registration in
`tests/Tube.Checks/Program.cs`.

- [x] Add `Validation.PlanarRigidTrimIdentity`: import the actual cut, unbend,
  pair each original planar face with its output through existing native maps,
  and require stored independent output pcurves, exact ranges and exact basis
  coefficients. Save mismatch records; verify the source fingerprint is unchanged.
  The RED assertion is `Check.Equal(0, mismatches.Count, ...)` on the current code.
- [x] Add `Validation.SuppliedPlanarCorrespondence`: assemble the actual cut and
  compare all planar pre-fuse/final and original/final pairs using the current
  BoundedFaceComparer and actual poses. Require every planar pair Verified, save
  a complete method4 geometry report including normalization evidence. The test
  must fail on the original implementation, without replacing any null bound.

## Task 2: preserve source planar pcurves

Files: new `src/Tube.Cad/PlanarTrimTransport.cs`, edit
`src/Tube.Cad/TubeUnbender.cs` and `src/Tube.Cad/UnbendVerifier.cs`.

- [x] Implement `PlanarTrimTransport.Preserve(source, output, history)` and call
  it after `history.Shape()` but before taking the output fingerprint. Native
  history must map each source planar face/edge into the independent output.
  Both surface placements must be identity; reject a missing map, shared topology,
  wrong family, degenerate/closed seam, missing pcurve or unequal finite ranges.
- [x] Clone pcurves with `curve.Copy() as Geom2d_Curve`. On the output only:
  `builder.UpdateEdge(edge, copy, face, originalTolerance)` then
  `builder.Range(edge, face, first, last)`. Read back exact coefficients/ranges
  and stored status. No 3D curve, support, vertex, tolerance or source is changed.
- [x] Tighten the planar branch in UnbendVerifier to exact bounded pcurve identity
  and stored output; retain the existing nonplanar bounded-basis check. All
  existing exact-valid solid, tolerance, lineage and source snapshot checks stay.
- [x] Run both new cases GREEN. If native validation or real coverage disagrees,
  investigate the specific stage before changing another variable.

## Task 3: guards, regression and checkpoint

- [x] Add direct transport guard cases for mismatched ranges, foreign history and
  shared output; verify failures cannot alter the source. Exercise reverse/clock
  cases through existing Unbend/Join regression.
- [x] Run Release build, Validation and All with actual net10/net481 x86/x64 IPC.
  Capture source/binary/input hashes after the final edit and before the build.
  All remains Incomplete solely for unopened RoundTrip/Recovery when implemented
  cases pass. Do not convert passing regression into full P11 acceptance.
- [x] Save research/inline review/verification and actual per-input trim counts.
  Update PROJECT_STATUS and readiness while preserving frozen P11/P11B/P11C/P11D
  evidence. Document any source/output representation and report count changes.

Final evidence:193executions/54Validation pass,0failures; All Incomplete only for
RoundTrip/Recovery. Evidence collection382checks. A/0cut improves39->54of80,
B/90IPC improves34->50of80, all16planar comparisons bounded in each. See
[verification](../../p11e-verification.md) and
[results](../../planar-trim-transport-fixture-results.json). Completed scoped
execution does not close full P11E/P11 acceptance.

## Remaining acceptance

Cylindrical split/reparameterized seams, raw cut exact-invalid status, the 33
unresolved normalization domains, complete source section/carrier/reference and
complete-path error budget remain separate obligations unless fresh evidence
actually resolves them. P12 and GUI remain unopened; no 0.05 mm certificate.
