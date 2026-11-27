# Normalization reference homotopy implementation plan

Execute inline using executing-plans, TDD and verification-before-completion.
User continuation already authorizes this refinement of the recorded homotopy
design. No additional approval or agent delegation is needed.

**Goal:** bound changed stored/generated normalization references independently
of native material adoption and the full source-to-STEP error budget.

**Architecture:** retain method-9 residual code. Add an ordered-cycle corridor
builder, rational parallelogram/image bounds, certified material witnesses and
support derivative bounds. Normalization adds separate reference/budget rows;
old mandatory objects and all shapes stay unchanged. Method 10 after integration.

**Tech stack:** pinned .NET 10 / Macad 4.4.2193 / OCCT 7.9.1; existing exact
rational/interval/spline/winding arithmetic. C# client contract stays net481.

## 1. Archive, discovery and RED

- [x] Archive method-9 tested sources/binaries and checkpoint documents into
  debug_output/environment/p11h-before-source; bind p11h-baseline.json hashes.
- [x] Read installed API examples and source. Inventory all 33 normalization
  pairs using debug_output/p11h-inventory: 23 cylinders, 6 planes, 4 splines.
- [x] Add tests/Tube.Checks/ReferenceHomotopyChecks.cs and register in Program.cs.
  First RED asserts the supplied normalization exposes all reference obligations:

  ```csharp
  var rows = input.ReferenceVerification.Metrics
      .Where(m => m.Kind == "NormalizationReferenceBound").ToArray();
  Check.Equal(33, rows.Length, "Every unresolved normalization pair needs its own reference proof");
  ```

- [x] Build with scripts/Build.ps1 -Configuration Release; run scripts/Check.ps1
  -Suite Validation -Case Validation.NormalizationHomotopyReferences. Preserve
  the observed missing-metric RED, not a compiler error.

## 2. Complete corridor certificate

- [x] Expose ordered edge occurrences in TrimReferenceCycles.Loop without
  changing existing reader defaults. Add an explicit generated-planar reader
  option only after full lift-residual checks, labelled in the new report.
- [x] Create TrimHomotopyBounds.cs: pair full loops/edges; bound full interval
  images with DirectionalBounds.Pcurve scalar projections; enclose connectors;
  recursively split paired intervals with continuous matching endpoints.
- [x] Reuse ReferenceWinding.Certify and exact vertex-to-segment distances;
  every accepted cell needs independent nonzero source/output winding and full
  trace separation. Store exact vertices/witness endpoints and outward distances.
- [x] Add SupportLipschitzBounds.cs for positive rational spline derivative
  bounds; reuse existing plane/cylinder map bounds. Explicit domain, denominator,
  degree, knot, resource and unsupported guards must return unavailable.
- [x] Synthetic tests cover changed rational curves, holes/cancellation,
  displaced supports, generated projections and resource/placement guards.

## 3. Integrate separate budgets

- [x] Add NormalizationReferenceBound and NormalizationReferenceBudget metrics
  only for old unresolved normalization trims; do not replace native material
  metrics or assign native costs. Reuse ErrorBudgetComposer with native adoption
  links null and only a proved reference-change stage finite.
- [x] Set method 10 in Tube.Domain/ValidationModel.cs. Keep all five job-stage
  obligations and whole-job upper null until each actual prerequisite is proved.
- [x] Re-run all 33 supplied pairs. Record actual completeness, bounds, generated
  residuals, work counts and reasons, without guessing unsupported success.

## 4. Verification, review and checkpoint

- [x] Review homotopy continuity, connector coverage, rational boxes, two-way
  witness distances, spline derivatives, projections and cancellation guards.
- [x] Release/All including actual net10/net481 x86/x64 IPC: 224 passes and
  one stale-version assertion failure. Fresh build/focused rerun passes after
  changing only the expected version literal. Production source/binary hashes
  are identical; no new full All is claimed. Freeze tested source/binary hashes;
  fresh-process probe; independent Fraction distance and analytic anchors;
  compare all prior mandatory metric objects and fingerprints.
- [x] Update PROJECT_STATUS/readiness/results/research/verification with actual
  results. Native/reference/full-budget status must stay independently visible.

## Runtime refinement during execution

The isolated supplied cylinder now has a complete certificate; the full spline
audit remains expensive. Keep the new audit opt-in through
StepGateway.ImportForProcessing(path, auditClosedReferences: true), propagated
to PcurveNormalizer/NormalizationReferenceVerifier. Default imports do not run
the expensive homotopy proof. Add a declared 120-second per-face time guard in
addition to the 4,194,304-unit work and 8,192-cell guards. Report unavailable
proofs explicitly. Do not claim this scoped runtime refinement closes the
original requirement to bound all normalization references or native adoption.

Design: ../specs/2026-11-17-step-tube-unbend-normalization-homotopy.md.

## Corridor refinement checkpoint

The multi-span scalar basis path caused first-order dependency in a stationary
projection. The exact quadratic with knot insertion at 1/2 reproduces RED;
restricted coefficient hull projection passes GREEN. Face 6 now completes with
206 cells and reference upper 0.039770829817725506 mm; independent Fraction
readback passes 1,243 checks. Face 7 also completes. The full checkpointed survey
is in debug_output/p11h-survey-v2 and remains in progress. Do not mark the
33-pair or full-regression requirements complete until their final reports exist.

## Final scoped checkpoint

Verification uses the recorded All with 224 passes and one method-version
assertion failure, followed by a fresh build/focused pass of that one case.
The only source difference is the expected version literal; only Tube.Checks.dll
changes. This explicit verification refinement avoids repeating already passing
checks on identical production code. The failed All keeps exit 1; no new full-All
pass is claimed. Combined accepted coverage is 225 cases, 86 Validation, with
actual three-runtime IPC, 137 frozen source/build/input files and 43 binaries.
All 33 normalization references are bounded, max 0.039986850619073193 mm; 8,667 independent
Fraction checks and 900 real-spline anchors pass. Initial missing-metric RED used
the test-project build; full solution/worker builds followed. RoundTrip/Recovery
remain unopened. Scope acceptance is reference-only and includes these limits.

This completes the reference-only plan scope. It does not complete native adoption,
the full P11/error budget or P12. See ../../p11h-normalization-verification.md.
