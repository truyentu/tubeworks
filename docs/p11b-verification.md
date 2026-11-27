# P11B independent datum bounds

Status: all implemented regression cases passed; full P11 remains Unverified.
This is a continuation of P11, not completion of Gate C or the application.

## What changed

`DatumBoundVerifier` reconstructs traversal from the stored CarrierChain and
terminal markers. It does not call Frame.Initial/AroundArc, GeometryMath.BendLength,
StationedTransform or machine sine/cosine. Outward interval norms, CLR*sweep sums,
normalization, initial reference projection and Rodrigues transport enclose the
independent real-valued reference arithmetic. Both frame endpoints of every
segment participate. Single-line reversal is resolved from tangent direction.

Clocking measures parameter-corresponded displacement at the nominal radius,
over the whole angular domain. It is not circle-to-circle Hausdorff distance.
Whole-pose metrics declare their source-point ball explicitly; membership in that
ball requires separate source section/carrier evidence.

Trig uses finite Taylor polynomials and outward analytic remainders on[-8,8]
radians. Larger input intervals, zero-containing normalization and an ambiguous
reference-projection branch return Unverified. There is no implicit angle reduction,
native tolerance proof, input healing or acceptance-threshold increase.

## Reference and aggregate guards

These are **conditional bounds relative to the exact real values represented by
stored carrier/terminal binary64 data**. Their tiny arithmetic errors do not bound
the extraction/recognition error relative to source STEP geometry.

GeometryVerifier now reports Stations, Clocking and DatumPose arithmetic, with an
explicit mandatory CarrierReference uncertainty. Section, EndEnvelope and
InputReference remain separate. Method version is p11-representation-2.

ErrorBudget is also mandatory. A maximum of separate stage errors cannot certify
their sequential composition. MaximumErrorUpperBoundMm is available only when
all mandatory metrics are finite and a complete-path ErrorBudget is supplied;
it then comes from that budget, not a max of the local stage rows. Actual jobs
currently have an unresolved ErrorBudget and a null job upper.

## Verification

RED evidence is retained under debug_output/checks for the new independent norm,
nonplanar frame, station mutation, frame reset/order, projection ambiguity, A/B
native transport, terminal ownership, integration and composed-budget tests.
The final single All run passed **164executions,0failures**, including25Validation
cases and actual diagnostic IPC on net10/net481x86/net481x64. Build passed with
0errors/6known facade warnings; separate net481builds had0warnings/errors.
Delivery audit passed **1571checks**, including native bounds, explicit mandatory
uncertainty, source/code snapshots and all three worker artifact manifests.

- [Full check summary](../debug_output/checks/20261116T114701572-e6e6b1ef9e244703815865c5770c652f/summary.json)
- [Checkpoint summary](../debug_output/environment/p11b-final-summary.json)
- [Delivery audit](../debug_output/environment/p11b-delivery-audit.json)
- [Fixture results](datum-bound-fixture-results.json)
- [Inline review](p11b-inline-review.md)

All remains Incomplete for unopened RoundTrip/Recovery. The enclosing PowerShell
tool invocation reported exit1; Check.ps1's Incomplete branch returns2. A separate
captured inner NotRun invocation confirms exit2; both observations are retained in
p11b-exit-semantics.json rather than treating the outer status as a failed test.
The164count is one full run; older171figures included repeated guard executions.

Cut has309metrics:175Verified conditional/scoped rows,134Unverified,0Failed.
Original has195:94Verified,101Unverified,0Failed. Cut conditional arithmetic uppers
are about1.59e-12mm for stations,1.17e-12mm for clocking and2.81e-11mm for pose
on its stated balls. **These numbers are not source-to-output accuracy bounds.**
Both source STEP hashes remain unchanged. No native/source dependency was changed.

## Remaining work

P11 still needs quantitative source carrier/CLR/sweep and marker uncertainty,
full section/axis and CutEnvelope bounds, remaining trim/projection/location
coverage, raw-import/normalization reference bounds and complete-path error
composition. P12 adds post-STEP correspondence and round-trip verification.
No straight STEP is published and no0.05mm end-to-end certificate is issued.
Fresh [P11C discovery](research-p11c-trim-envelope.md) identifies the41unresolved
trim pairs and the distinct generated-projection/coefficient obligations. It is
DiscoveryOnly, not a completed production solver.

See [derivation](research-p11b-datum-intervals.md) and
[plan](superpowers/plans/2026-11-16-step-tube-unbend-datum-bounds.md).
