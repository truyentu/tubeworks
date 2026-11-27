# P10 solid assembly implementation plan

> Execute inline with executing-plans and TDD. User authorized P10; no agents,
> repository initialization, worktree, source-asset edits or hardware operations.

**Goal:** produce one closed exact-valid straight solid from P09 pieces, retain
source/cut-wall correspondence, and expose a diagnostic worker pipeline.

**Architecture:** copy the complete pre-fuse boundary independently, omit only
identified internal annular caps, sew retained exterior faces and make one solid.
Keep face seams and native sewing history; do not unify cylindrical domains.
Validate against actual final faces, original source regions and immutable input
snapshots. Return Unverified/null bound; no STEP publication in this phase.

**Stack:** existing Macad4.4.2193/OCCT7.9.1, net10 worker, netstandard contracts,
net481 x86/x64 clients. Existing initial-1 numerical policy is unchanged.

## Design review

Approved master allows fuse or sew. Sewing avoids volume intersections and the
bridge's missing Boolean fuzzy setter. Deep geometry/topology copies protect
P09 pieces from native sewing side effects. Sewing can still modify trims and
tolerances: check the actual output and reject missing/ambiguous face lineage,
deleted faces, open/multiple edges, excess tolerance or comparison coverage gaps.
This is a supported one-to-one face assembly slice, not general face split/merge
correspondence or continuous certification. No healing retry or tolerance reset.

Native audit: release BRepBuilderAPI header plus V7_9_1 Sewing/MakeSolid/ReShape
sources. Set sewing tolerance=policy.SewingToleranceMm, minimum=native resolution,
maximum=policy.MaxWorkingLinearMm, local-tolerance accumulation=false,
SameParameterShape=false, non-manifold=false. Read back and report settings.
MakeSolid alone is not validation: require one positive solid, one connected
closed two-use shell and exact validity. Investigate native failure before any
configuration change; do not increase policy tolerances.

## Tasks

- [x] **1. RED native acceptance.** Create `tests/Tube.Checks/JoinChecks.cs` and
  register Join in runner/scripts. Cases: OneConnectedValidSolid, NoOpenBoundary,
  NoCutWallLoss, FailureDoesNotPublish, HealingOutsideBudgetFails, immutable-source
  and final-shape mutations, marked nonplanar forward/reverse/offset. API:
  `using (var joined = SolidAssembler.Join(unbent)) joined.Verify();`.
  A compiling API stub throws NotImplementedException; run
  `powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Check.ps1 -Suite Join`.
- [x] **2. GREEN assembly.** Create `src/Tube.Cad/SolidAssembler.cs`,
  `AssemblyVerifier.cs`, `src/Tube.Domain/AssemblyModel.cs`. Remove line caps only
  through P09 PartitionCapIndex; omit replacement start/end caps only after P09
  verifies their stations/rings. All other faces remain. Retain copy/sew history,
  source face IDs, piece index, final face index and support identity. Require
  all exterior faces map uniquely and every actual final face has an owner.
- [x] **3. Provisional correspondence.** Preserve copied support handles and
  local placements; check source and final wire/edge history, cut-wall loops and
  tolerance guards. Compare P09 exterior to final in both directions, then each
  source straight exterior against inverse(final region). Require observations
  on every face/edge. Retain replacement observations, whole boundary comparison,
  actual tolerances and source/final fingerprints. No volume-based certification.
- [x] **4. Worker RED/GREEN.** Add opt-in `ProcessingMode=AssembleDiagnostic`;
  missing/Inspect remains raw import smoke for backward compatibility. Pipeline
  states Importing/Recognizing/Processing/Validating/Unverified. Add
  `src/Tube.Worker/JobArtifacts.cs` with UUID-contained, create-new diagnostic
  BREP/reports/manifest, never OutputStepPath or verified STEP. Preserve one active
  native job, source hash checks and cooperative cancellation. Add client Join
  cases for actual cut-only assembly and failure/no publication, on net10 and
  both net481 architectures. Keep UnbendAvailable/AccuracyVerified=false and
  add AssemblyDiagnosticAvailable capability.
- [x] **5. Verification/review.** Targeted Join, full Build.ps1 and All. Existing
  121 executions must remain passing; downstream Validation/RoundTrip/Recovery
  remain unopened. Save joined BREP, region face maps, native metrics and marked
  oracle evidence under per-run debug_output. Review inline, source hashes intact.
- [x] **6. Checkpoint.** Write `docs/p10-verification.md`, `p10-api-map.md`,
  `research-p10-solid-assembly.md`, `geometry-fixture-results.json`; update master
  P10, PROJECT_STATUS, fixture catalog and readiness with actual evidence/hashes.
  Delivery audit must distinguish kernel GateB provisional from P11/P12 accuracy.

Failure rule: no published STEP or success artifact; retain controlled diagnostic
files. Dispose output/copy/sewing wrappers on every failure. Joined result borrows
P09 lifetime; dispose it first. Unsupported split/merged correspondence rejects
without attempting a geometric guess.

Execution refinement: copy each complete P09 solid separately before constructing
any container; adding an original root to a compound mutates its Free flag.
Retain serialized support/3D curve signatures at the native writer's precision;
these are diagnostic representation checks, not bit-level floating-point proofs.
Cut-wall supported pcurve coefficients/ranges are compared directly. Worker
diagnostics also retain the P08 partition report. The terminal report is written
before a staged manifest is atomically renamed to its final completion-marker
name. Failure/cancellation results have no product or diagnostic-completion paths;
incomplete candidate files may remain for investigation. Targeted evidence passed 8 native cases and 2 client cases on each runtime. Final full build and All now pass all 139 implemented executions, including 9 native Join cases and 3 client Join cases per runtime. All returns 2 only for the three unopened downstream suites. See docs/p10-verification.md for limits and exact evidence.
