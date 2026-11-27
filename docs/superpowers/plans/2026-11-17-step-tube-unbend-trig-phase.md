# P11E bounded circle phase implementation plan

Execute inline with executing-plans, systematic-debugging, TDD and verification.
The user has authorized continuing P11E fixes. No agents, Git initialization,
dependency install, GUI, product STEP or hardware/controller action.

**Goal:** bound the four B/90 matched cylindrical 3D boundaries that currently
reject a circle coefficient phase outside [-8,8]. Full P11 remains Partial.

**Architecture:** keep the existing audited IntervalTrig.SinCos contract.
Add SinCosPhase for bounded circle phases only. For phases outside [-8,8],
scale outward by 1/2 until the interval lies in [-1,1], evaluate the existing
Taylor enclosure, then lift by (2*S*C, C^2-S^2), intersecting [-1,1] each step.
Use at most 21 halvings and reject original abs endpoints above 2^20 radians.
The extra halving accommodates outward expansion at the exact power-of-two
guard. No pi approximation, modulo, epsilon or UV domain rewrite is involved.
Integrate into AffineTrimBounds circle coefficients only; inspect endpoint
evaluation before expanding scope. Change the geometry method to version6.

**Tech stack:** existing .NET10/native Macad4.4.2193/OCCT7.9.1;
netstandard2.0 shared and net481 x86/x64 IPC clients.

## Derivation and alternatives

If x/2^k belongs to the outward scaled interval Y, the audited Taylor bound
contains sin(x/2^k), cos(x/2^k). Interval inclusion and the real double-angle
identities inductively contain sin(x/2^(k-i)), cos(x/2^(k-i)). Both next values
must use the previous S,C. Intersection with [-1,1] is valid independently.
Dependency can widen a bound but cannot invalidate inclusion. A broad result
is never replaced by an optimistic point/sample result. Oversized phases fail
closed. Finite intervals are already enforced by BoundInterval.

Alternatives: floating modulo by 2*pi loses exact phase information; expanding
the Taylor domain directly increases cancellation; a new MPFR dependency is
unnecessary for these moderate phases. Power-of-two scaling reuses the audited
arithmetic and does not rely on kernel trig or tolerance for proof.

Notebook b9438774-8fa9-4a93-8d0b-99a18ee704db was queried (async571ed1e3b831,
conversation10dc5f93-70e6-43b2-bb61-03156fe9ae0a). It supplies no indexed
interval theorem. Its numeric assertion for sin(9.42477796076938) is incorrect
and will not be used. The elementary inclusion argument above is independent;
test anchors must be derived separately with rational arithmetic.

## Task 1: reproduce and freeze baseline

- [x] Preserve hashes of source inputs and prior frozen evidence under new
  debug_output/environment/p11e-phase-* paths. Never rerun old finalizers.
- [x] Add Validation.CylinderPhaseSuppliedB90 in TrigPhaseChecks.cs and register
  it in Program.cs. Run the actual cut through B/90 unbend/join and verify all
  three metrics trim/surface/3d-trims of piece6/final35 assembly/source15 and
  piece6/final1 assembly/source16. Preserve source/final fingerprints and
  whole-job null/uncertified guards. Save report before assertions.
- [x] Build Release, run the case RED. Expected: four 3d-trims are Unverified
  because the audited [-8,8] range rejects their coefficient phases.

## Task 2: outward phase bounds

- [x] Add arithmetic tests with independent rational-series anchors at positive,
  negative, exact/adjacent limit and former guard values; extrema-containing
  intervals, broad intervals, subnormals, guard rejection and existing base
  [-8,8] rejection. Math.Sin samples may be sanity checks only.
- [x] Implement SinCosPhase in IntervalTrig.cs and use it in AffineTrimBounds.cs.
  Code skeleton: while(abs>1){x*=Exact(.5);k++;}; (s,c)=SinCos(x);
  repeat k times {nextS=2*s*c;nextC=c.Square()-s.Square();clamp both;};
  reject abs>1048576 or k>21. Preserve old SinCos for all old callers.
- [x] Run focused GREEN. Inspect the actual endpoint bounds; modify no generic
  conic path unless the actual failure demonstrates a necessary change.
- [x] Update ValidationModel method6 and CheckSupplied version assertion.
- [x] Inline review scaling/inclusion/old-value use, clamp, guards and tests.

## Task 3: final verification and checkpoint

- [x] Freeze final source/build files and binaries; run Release and All using
  a new p11e-phase-final-verify.ps1. Existing Check.ps1 covers actual net10 and
  net481 x86/x64 diagnostic IPC. Report RoundTrip/Recovery as unopened.
- [x] New evidence collector checks every case, real input hashes, all four
  B/90 triplets in each IPC job, unchanged processing/final fingerprints,
  existing A/0 counts, planar and normalization guards, null whole-job upper,
  no certification/publication, and immutable prior evidence.
- [x] Save phase verification, results, inline review/derivation and update
  PROJECT_STATUS, current readiness and geometry method. Preserve historical
  method5 records. Record exactly which local bounds improved; do not imply
  that 26 cut trim domains,33 normalization domains or P11 acceptance closed.

Commands (per-process execution-policy override only):

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Build.ps1 -Configuration Release
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Check.ps1 -Suite Validation -Case Validation.CylinderPhaseSuppliedB90
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Check.ps1 -Suite All -Configuration Release
```

Final evidence:200executions/61Validation pass,0failures; All Incomplete only
for RoundTrip/Recovery. All4 B/90 triplets now Verified in native and all3 IPC
runtimes; full P11E/P11 remains Partial. See p11e-phase-verification.md.
