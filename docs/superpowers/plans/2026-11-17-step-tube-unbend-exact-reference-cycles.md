# P11G exact closed-reference cycles implementation plan

Execute inline using executing-plans, TDD, research-methodology and verification.
User approved P11G continuation. No agents, Git initialization, GUI, installs,
machine actions, tolerance relaxation, source repair or product STEP publication.

**Goal:** prove exact equality of explicitly closed reference winding domains
where directed-cycle algebra is sufficient; expose remaining native-reference
and perturbed-cycle obligations without changing the strict native material gate.

**Architecture:** evaluate supported line/positive clamped rational spline
endpoints with exact rational arithmetic. Traverse complete oriented native wires,
then form virtual directed segments from each outgoing endpoint to the next
incoming endpoint. Compare matched loop cycles by exact signed coverage on
collinear line supports and identical nonlinear parameter bases. Equality implies
identical winding functions off the finite traces, hence identical closures of
nonzero-winding sets. Add separate TrimReferenceDomain / TrimReferenceCost rows;
native /trim, /surface and /3d-trims stay unchanged until native-reference cost is
proved. Support displacement on the identical UV domain is bounded independently.
Method becomes p11-representation-8. No shape is mutated.

**Scope decision:** the general small-boundary-perturbation Hausdorff claim is
false without essential-boundary/cancellation assumptions. An annulus whose outer
and inner loops coincide after a tiny perturbation disappears. Exact cycle equality
avoids that inference and handles split/retraced collinear connectors rigorously.
It is the first P11G slice; it does not promise all26cut/all33normalization domains
will close. Unequal exact cycles, unsupported endpoint representations or unclear
native semantics remain Unverified. Original diagnostic20face exact failures are
kept for P12; this slice does not modify STEP import/export.

Research: notebook b9438774-8fa9-4a93-8d0b-99a18ee704db, queries7db2b28355c3
and c3d6c858c7b4; research task72769f12-45e0-455c-a50b-ba86af04459b. Primary
Freire winding-number notes and OCCT modeling-data indexed text are saved under
docs/research-p11g-sources. OCCT web text currently describes8.0.1; API behavior
must be checked against pinned7.9.1/Macad headers and existing code.

## Task 1: baseline and RED

- [x] Archive prior shared status/method/readiness and preserve frozen P11F hashes.
- [x] Add Validation.ReferenceCycleCollinearClosure: modify a rectangle's bottom
  pcurve origin by an exact dyadic horizontal amount. Native material /trim stays
  null, while directed endpoint connectors cancel the changed line restriction.
  Expect separate finite reference-domain metrics and a null native-reference
  cost. Run RED before adding production cycle code.

## Task 2: exact arithmetic and cycle proof

Create src/Tube.Cad/ExactRational.cs, ExactUvEndpoint.cs, TrimReferenceCycles.cs;
modify BoundedFaceComparer.cs and Domain/ValidationModel.cs. Add focused tests in
tests/Tube.Checks/ReferenceCycleChecks.cs and register in Program.cs.

- [x] Exact reduced rationals from finite binary64; +,-,*,/,comparison and outward
  conversion, denominator/sign/bit-work guards. Test1/3, subnormal low bits,
  overflow/zero denominator and cross-check independent Fraction anchors.
- [x] Exact line and positive clamped rational Bezier/B-spline endpoint evaluation
  using homogeneous deBoor/deCasteljau; natural-domain/wrapper/periodic/degree/
  pole/bit-work guards. Test interior rational endpoints with known fractions.
- [x] Require identity support placement and actual complete face-aware oriented
  wire occurrence coverage/shared endpoints (existing closure audit). Read stored
  pcurves only. No native Value, approximate conversion, epsilon or modulo proof.
- [x] Each loop records exact virtual connectors. Compare candidate loops with
  matching role/orientation; require exactly one counterpart and full coverage.
  Per geometric line group, sort exact coordinate endpoints and require zero
  difference of signed coverage on every positive interval. For nonlinear groups,
  require exact base identity and zero oriented parameter-coverage difference.
  Keep explicit work limits and unavailable reasons.
- [x] Reference-domain upper is independently bounded support displacement over
  the common UV enclosure only after all loops match. NativeReferenceCostUpperMm
  remains null; no native trim promotion or whole-job certificate.
- [x] Tests: collinear gap/spur/split equality; one-ULP perpendicular sliver rejects;
  reversed loop/missing hole/duplicate traversal rejects; unreduced seam rejects;
  independently displaced support appears in reference upper; unsupported native
  placement/periodic/nonclamped endpoints fail closed; fingerprints unchanged.

## Task 3: supplied cut and normalization survey

- [x] Run a hash-bound read-only probe over all26unresolved cut pairs and all33
  normalization faces. Save exact loop results, zero/nonzero connector counts,
  unavailable reasons, reference upper and null native cost. Bind processing/raw/
  final fingerprints and confirm original fixtures/prior diagnostic unchanged.
- [x] Add a native supplied-file regression with the observed deterministic proof
  count and explicit unresolved remainder; no point-sampling acceptance.

## Task 4: verify and checkpoint

- [x] Inline review and research derivation with counterexample and reference
  contract. Freeze source/build/assets; final Release + All incl actual net10 and
  net481x86/x64 IPC. Preserve unopened RoundTrip/Recovery status separately.
- [x] New P11G evidence collector verifies all cases, prior mandatory rows and
  fingerprints, all IPC artifact hashes, reference-only rows/null native costs,
  exact arithmetic oracle and prior P11F/source/diagnostic hashes.
- [x] Update PROJECT_STATUS/readiness/method/review/verification and plan with
  actual scope, remaining26/33native obligations and next perturbed-cycle proof.

Commands:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Build.ps1 -Configuration Release
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Check.ps1 -Suite Validation -Case Validation.ReferenceCycleCollinearClosure
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Check.ps1 -Suite All -Configuration Release
```

## Verified scoped outcome

All tasks in this exact-reference-cycle slice are verified. Six new cases pass.
Two observed RED/GREEN regressions include the complete-control-net finite-pole
guard. The supplied independent probe and native regression agree on8/26exact
cut reference pairs and0/33normalization reference pairs. This closes no native
adoption cost:26cut/33normalization native material obligations remain, as do
source/reference/section/carrier/datum/composed budgets. Full P11G/P11 is Partial.
See p11g-cycle-verification.md for final Release/All/IPC and frozen evidence.
