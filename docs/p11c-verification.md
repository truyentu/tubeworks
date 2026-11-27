# P11C projection residual and terminal bounds verification

Status: the implemented P11C slice passed regression; full P11/P11C acceptance
remains **Partial**. Both whole jobs remain Unverified with a null maximum-error
upper bound and GeometryCertified=false. No straight STEP is published and no
0.05 mm end-to-end certificate is issued.

## Implemented scope

Method `p11-representation-3` adds continuous generated planar projection residuals
for supported lines, conics and equal-positive-basis splines. Exact dyadic conic
identity also checks radius-scaled axes, ranges and placement. A finite residual
does not set ProjectionAudited or prove correspondence of material interiors.

Independent directional extrema enclose all selected source faces, bounded 3D
curves and stored vertices. Restricted conic/spline bounds, positive tensor
support hulls and a single-span rational ruled boundary theorem provide upper
bounds; actual bounded curve/vertex/audited trim points provide witnesses.
All pending parameter cells remain enclosed when a finite work budget expires.
Unsupported representations or loose bounds stay Unverified. Acceptance remains
0.05 mm; the 0.001 mm refinement goal only controls work and tightness.

CutEnvelope rows compare the nominal stored terminal value against these
independent scalar-extremum intervals. They are **conditional on the selected
source portion, stored axis and processing-imported representation**. They do
not bound source recognition, raw STEP translation, straight output or a composed
sequence of operations.

## Fresh verification

The Release build ran at 2026-11-16 14:23:14--14:23:39 UTC and returned 0.
The solution had 0 errors and 6 known facade warnings. Separate net481 x86/x64
builds each had 0 errors and 0 warnings.

The final All run, 14:24:59--14:43:17 UTC, passed **180 executions, 0 failures**:
Runner 5; Kernel 25; GateA clients 12; Policy 5; Math 7; Support 11; Carrier 16;
Scope 6; Datum 8; Comparator 5; Partition 13; Unbend 8; Join 9; Join clients 9;
Validation 41. Both client groups exercised net10, net481 x86 and net481 x64.
Validation includes all 16 new P11C cases. RoundTrip and Recovery alone are
NotRun, so All correctly remains Incomplete and the captured outer process exit
is 2. Passing implemented cases does not close Gate C.

- [Build log](../debug_output/environment/p11c-release-build.txt)
- [Build exit capture](../debug_output/environment/p11c-build-exit.json)
- [All log](../debug_output/environment/p11c-all-verification.txt)
- [All exit capture](../debug_output/environment/p11c-all-exit.json)
- [All case summary](../debug_output/checks/20261116T142500002-d0ddf1b041de4e46859115fd46fce583/summary.json)
- [Collected fixture results](trim-envelope-bound-fixture-results.json)
- [Frozen source and binary hashes](../debug_output/environment/p11c-tested-source.json)
- [Initial evidence audit: 195 checks](../debug_output/environment/p11c-delivery-audit.json)
- [Final checkpoint audit](../debug_output/environment/p11c-checkpoint-audit.json)
- [Inline technical review](p11c-inline-review.md)

The collector checked actual case records, all six IPC runtime labels, fresh
native report identities, mandatory uncertainty rows and unchanged source hashes.
Production/test/build source timestamps precede the full build; source and binary
SHA-256 snapshots bind this checkpoint to the tested implementation. RED evidence
for hidden peaks, conic radius changes, restricted spline bounds, trim exclusion,
interior creases and span-local centering is retained in debug_output/checks.

## Supplied input results

These are local conditional EndEnvelope error upper bounds in millimetres,
rounded upward for this table; the JSON retains full binary64 values.

| Input | Terminal A upper | Terminal B upper | Verified / Unverified / Failed metrics |
|---|---:|---:|---:|
| 3dtube_cut.STEP | 0.002776377 | 0.001001332 | 213 / 133 / 0 |
| 3dtube_ori.STEP | 1.990e-13 | 4.264e-13 | 112 / 100 / 0 |

Cut terminal B has an error lower bound of 1.6188826634788709e-6 mm; its nominal
value lies just outside the independently enclosed scalar maximum. Its finite
upper remains below 0.05 mm within the conditional scope above.

All 36 generated cut assembly edge occurrences have finite projection residual
bounds, maximum 3.5581274423088036e-13 mm. This includes the 8 previously exact
lines and 28 initially unaudited occurrences. Strict trim-domain coverage remains
**39 Verified / 41 Unverified of 80 pairs**. Small projection residuals do not
close those material-domain obligations. The original input has 12 / 30 of 42
trim pairs and 8 generated assembly projection occurrences.

The cut report contains 346 metrics; the original has 212. No mandatory kind is
missing. Section, CarrierReference, InputReference and ErrorBudget are explicitly
Unverified in both. Both job upper bounds remain null and GeometryCertified is
false. Existing straight BREP/assembly evidence remains diagnostic only.

Input SHA-256 identities are unchanged:

- cut: `eb2ceb68caf7431c8e9fd22c66e2d80263338dc832749446cf4a5f1a850ad882`
- original: `21f34cd663cef0e549a0cbe5e5fdb57c7c0fb53e2099a14d5eb87b0d09df14d8`

## Remaining acceptance work

Resolve complete material-domain correspondence for the 41 cut trim pairs,
including generated projection uncertainty and nonidentical parameterizations.
The 33 nonidentical coefficient/range/domain pairs require a method covering the
full domains; coefficient closeness or a finite probe set cannot replace it.
Also bound source carrier/section/marker recognition, raw-import/normalization
reference uncertainty and complete-path error composition. Conditional terminal
and datum arithmetic bounds alone do not discharge those obligations.

P12 must then verify correspondence after AP203 export/re-import. RoundTrip,
Recovery, wider P07 fixtures/B004 and product/UI/controller integration remain
open. This checkpoint adds no dependency change, tolerance increase, source
healing, machine operation or STEP publication.

See [derivations](research-p11c-directional-bounds.md),
[method](geometry-validation-method.md) and
[execution plan](superpowers/plans/2026-11-16-step-tube-unbend-trim-envelope-bounds.md).
