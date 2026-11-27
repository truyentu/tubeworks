# P11F closure reference audit and diagnostic STEP plan

Execute inline with executing-plans, systematic-debugging, research-methodology,
TDD and verification-before-completion under the user's approved continuation.
No agents, Git initialization, GUI, dependency installation or machine commands.

**Goal:** quantify the missing closure/reference obligations on actual trim
domains and provide a clearly unverified straight AP203 diagnostic for CAD review.
The existing material matcher and the 0.05 mm acceptance policy stay strict.

**Design:** a read-only analytic-support closure audit traverses every wire by
native topology, verifies complete oriented edge occurrence coverage and shared
vertices, and evaluates bounded UV endpoints independently. Each virtual closing
segment has a continuous lifted length upper bound and two endpoint-to-stored-
vertex residual bounds. No connector is added to a native shape. Reports retain
unreduced U coordinates and exact dyadic line endpoint gap tests. Nonanalytic
supports, unsupported wrappers/ranges/placements or incomplete traversal remain
explicitly unavailable. A closure bound never supplies a material-domain bound.

Alternatives reviewed: epsilon matching cannot prove material identity;
rewriting sewn pcurves would alter the processing reference and require its own
repair proof; general collar homotopy still lacks closure/common-material witness
obligations. The audit supplies the required concrete data without inventing
those missing proofs. Existing BoundedFaceComparer unresolved domains gain only
separate TrimClosure metrics; the mandatory /trim, /surface and /3d-trims remain
unchanged. Geometry method becomes7 because independent audit mathematics and
report rows change. Normalization stays unresolved and is surveyed separately.

Research: notebook b9438774-8fa9-4a93-8d0b-99a18ee704db, query9be2eb3f2575,
conversation10dc5f93-70e6-43b2-bb61-03156fe9ae0a. It supplies no indexed theorem
for toleranced material correspondence; uncited generated sufficiency claims
are not used. Relevant API signatures were checked against the pinned Macad
BRepTools/TopExp and OCCT7.9.1 WireExplorer headers. Existing native partition
verification already uses the same face-aware wire explorer.

## Task 1: RED and baseline

- [x] Preserve prior phase/cylinder evidence and archive shared status/method/
  readiness documents under debug_output/environment/p11f-closure-*.
- [x] Add Validation.TrimClosureSeparateFromMaterial: independent cylindrical
  patch with a small pcurve gap. Existing comparer must keep trim unresolved,
  while new TrimClosure metrics provide finite endpoint/connector bounds.
  Run RED through the existing comparer before production implementation.

## Task 2: audit implementation and focused checks

Files: src/Tube.Cad/TrimClosureAudit.cs, ExactTrimParameter.cs,
BoundedFaceComparer.cs; Domain/ValidationModel.cs; tests/Tube.Checks/TrimClosureChecks.cs,
Program.cs and CylindricalTrimChecks.cs.

- [x] Add exact dyadic multiplication, with low-bit and scale/sign checks.
- [x] Traverse every face wire in actual topological order. Compare occurrence
  multisets and exact shared endpoint vertices; reject incomplete/branch/open
  or unexplained internal-vertex cases. Preserve seam occurrences.
- [x] Bound pcurve endpoints with supported outward evaluators and wrapper/
  natural-domain guards. Lift plane/cylinder/torus endpoints independently;
  bound whole virtual UV connector length by analytic derivative norm bounds.
- [x] Report exact line endpoint coincidence separately from interval overlap.
  MaterialUpperBoundMm and ReferenceCostUpperBoundMm stay null, RepairApplied
  false. Unsupported arithmetic fails closed. Add source/target TrimClosure rows
  only after all existing exact material matchers have rejected.
- [x] GREEN fixtures: exact rectangle, tiny gap, independently shifted vertex,
  displaced support, wrong traversal/incomplete coverage, unsupported placement,
  lost loop and unreduced seam behavior. No test treats a closure bound as a
  two-way material or end-to-end error bound.
- [x] Survey every unresolved cut pair and all33 normalization faces, record
  full reports and original/source/final immutability. Do not use native tolerance
  as an unmeasured geometric upper bound.

## Task 3: diagnostic AP203

- [x] Read an existing hash-bound joined.candidate.brep with the pinned native
  reader in an isolated console probe under debug_output. Revalidate one closed
  exact-valid solid before writing. Export to a unique *_UNVERIFIED_DIAGNOSTIC.step
  path; never overwrite or modify the source fixture/candidate.
- [x] Re-import using a fresh process and raw StepGateway.Import (no processing
  normalization). Check actual classic AP203/mm, single valid closed straight
  solid, dimensions, payload surface types and observed comparison coverage.
  Observations remain diagnostics; no total0.05mm certificate is inferred.
- [x] Bind file/hash, source identity, pre-export report and re-import findings
  in a diagnostic sidecar with ProductStepPublished=false,GeometryCertified=false.
  Keep P12 product acceptance and GUI unopened.

## Task 4: verification and checkpoint

- [x] Inline review; freeze source/build/fixture files and tested binaries.
  Run Release and All once final code is stable, including actual three-runtime
  diagnostic IPC. Report unopened RoundTrip/Recovery separately.
- [x] Collect fresh evidence, verify input/prior hashes and unchanged pipeline
  fingerprints. Record exact material counts and all unavailable audit reasons.
- [x] Update PROJECT_STATUS/readiness/research/verification with remaining
  material/reference obligations and the actual diagnostic STEP path. Preserve
  historical reports and all previous finalizers.

Commands use per-process execution-policy override only:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Build.ps1 -Configuration Release
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Check.ps1 -Suite Validation -Case Validation.TrimClosureSeparateFromMaterial
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Check.ps1 -Suite All -Configuration Release
```

## Observed completion and acceptance limits

All scoped implementation, survey and diagnostic export/readback tasks are done.
Raw diagnostic re-import is standard-valid but exact-invalid on20faces; the check
was executed and its failed exact condition is retained, not marked as a product
acceptance pass. See p11f-closure-verification.md. Four new regression cases pass;
the independent torus oracle is separate. Full P11/P12 acceptance stays Partial.
