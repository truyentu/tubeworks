# P11E bounded circle phase verification

Date: 2026-11-17 (Asia/Bangkok). The scoped phase fix is verified; full P11E/P11
acceptance remains **Partial**. No product STEP or 0.05 mm whole-job certificate.

## Result

Four existing B/90 exact UV-domain comparisons now also have independent
continuous 3D boundary bounds. Previously each rejected a circle coefficient
phase outside [-8,8]. All four now have Verified trim, surface and 3d-trims
metrics in the actual native test and every net10/net481 x86/x64 IPC job.

The native 3D-trim upper bounds are:

| Region | Outward upper bound (mm) |
|---|---:|
| piece-6/final-35/assembly | 2.713070702561655e-10 |
| piece-6/final-35/source-15 | 2.8062025324587656e-10 |
| piece-6/final-1/assembly | 5.935825818474825e-11 |
| piece-6/final-1/source-16 | 5.958308386488063e-11 |

These are bounds on four declared face-boundary comparisons, not the entire
unbend pipeline. Source and final B-rep fingerprints are unchanged against the
previous checkpoint. Exact UV-domain counts stay cut54/80 (A/0 and B/90),
original14/42 (A/0); 26 cut domains and 28 original domains remain unresolved.
All16 planar comparisons remain Verified.

## Implementation and scope

Method is **p11-representation-6**. SinCosPhase scales outward by 1/2, evaluates
the existing Taylor enclosure, then lifts by real double-angle identities.
Every lift intersects the independently known [-1,1] range. The absolute2^20
radian and21-halving guards fail closed. Existing SinCos [-8,8] behavior is
unchanged. Only affine circle coefficients use the extension; no generic conic
or endpoint path needed a change. No pi modulo or epsilon matching is added.

No shape, topology, native range, input data, policy or tolerance was changed.
Exact coverage, seam/chart, wrapper, range/placement, loop-role/orientation and
two-way stored vertex guards remain mandatory. Independent rational anchors
cover19 phases; interval tests include interior extrema, broad intervals,
subnormal scaling and adjacent guard values.

## Verification

- Release build: exit0, 0errors /6known facade warnings. Separate net481 x86
  and x64 builds each have0warnings/errors.
- Full All: **200executions pass,0failures**, including61Validation cases
  and3new cases. All reports Incomplete/exit2 only for unopened RoundTrip and
  Recovery; this is not a GateC/full-product acceptance pass.
- Actual import/export and diagnostic Join IPC pass in net10/net481 x86/x64.
  All3 diagnostic manifests and every artifact size/hash were read back.
- 121source/build/test-asset files and25binaries match
  the frozen tested hashes; source timestamps precede the final build.
- Evidence collection passes3296checks, including each executed
  case, all4 B/90 triplets in each job, previous/current metric states, unchanged
  native geometry, input hashes and45historical/input
  records. Prior frozen evidence is retained; mutable previous checkpoint
  documents are archived under p11e-phase-before-*.

RED: [original actual-file failure](../debug_output/checks/20261117T020826527-48efb511f4184df5a8b357c4f4478d20/summary.json).
GREEN/final: [All summary](../debug_output/checks/20261117T021417295-4e56bca4cf64472cb2a3fc23199bc2f5/summary.json),
[native B/90](../debug_output/kernel-checks/20261117T023020136-93e81478205b4c9c9ee14ed8e7900a0b/cut.phase-b90.json),
[collected evidence](../debug_output/environment/p11e-phase-final-summary.json),
[frozen source/binaries](../debug_output/environment/p11e-phase-final-tested-source.json),
[Release log](../debug_output/environment/p11e-phase-final-build.txt),
[All log](../debug_output/environment/p11e-phase-final-all.txt).

## Remaining acceptance work

Normalization still rebuilds45 pcurves, with16/49 proved material trim domains
and33 unresolved; its material upper remains null. The26 cut trim comparisons
need a bounded relation for nonidentical material domains, with regularized
closure, holes and periodic seams. Source section/carrier/reference and complete
sequential error composition remain open. Whole jobs stay Unverified/null upper,
GeometryCertified=false, ProductStepPublished=false. P12 and GUI remain unopened.

See [derivation](research-p11e-trig-phase.md),
[inline review](p11e-phase-inline-review.md),
[plan](superpowers/plans/2026-11-17-step-tube-unbend-trig-phase.md) and
[results](trig-phase-fixture-results.json).
