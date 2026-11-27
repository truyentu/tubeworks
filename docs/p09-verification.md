# P09 rigid pieces and straight bend replacements — 2026-11-16

P09 is implemented through **pre-fuse solids**. Full regression: **121 test
executions pass, 0 fail**, including 8 Unbend cases. No assembled straight solid,
STEP publication or 0.05 mm certificate is claimed.

## Evidence

- [Full All summary](../debug_output/checks/20261116T064644595-691fc09425704ff2aba0b8f1af8b68e6/summary.json); exit2/Incomplete solely for Validation,
  RoundTrip and Recovery, which remain unopened.
- [Targeted Unbend summary](../debug_output/checks/20261116T064431045-9763e2a0c3624aa2889d312d155cffb0/summary.json); 8 cases passed, exit 0.
- [Build](../debug_output/environment/p09-release-build.txt): 0 errors / 6 known
  MSB3277 facade warnings; separate net481 x86/x64 builds: 0 errors / 0 warnings.
- [Mutation summary](../debug_output/environment/p09-mutations-20261116T063739145/summary.json): 3 mutations killed, original source
  bytes restored and restored build exit0. Reset-frame fails the independent
  single-wall marker oracle; second-bend sign fails signed tangent consistency;
  matrix transpose fails the independent managed/native vertex comparison.
- [Results and artifact hashes](unbend-fixture-results.json),
  [API map](p09-api-map.md), [research](research-p09-rigid-transform.md),
  [inline review](p09-inline-review.md),
  [execution slice](superpowers/plans/2026-11-16-step-tube-unbend-rigid-pieces.md).
- [Delivery audit](../debug_output/environment/p09-delivery-audit.json) checks
  hashes, source assets, report coverage, matrices, oracles and document links.

## Actual result

| Input | Pre-fuse solids | Rigid straights | Bend replacements | Paired interfaces | Retained original straight faces | Developed length mm |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Cut |7|4|3|6|37|1474.6297119322|
| Original independent oracle |7|4|3|6|18|1505.3095928015|

All actual pieces pass exact validity, positive one-solid/connected closed-shell
checks. Annular cap normals, circular rings, OD34/ID32, centers and station
planes match before fuse. Bend replacement length uses CLR*abs(angle), with
no K-factor or missing-stock reconstruction. The cut input alone drives its
pipeline; the original is only a separate test oracle.

Entire straight solids are independently copied and rigidly transformed.
Ordered face/wire/edge/vertex correspondence, orientations, bounded parameters
and entity tolerances are checked. Face maps link each actual output face to
its original source face or partition cap. Original source, partition regions
and output snapshots are checked against immutable B-rep fingerprints; deliberate
output removal rejects without changing the source. Results own native pieces,
partition and transform histories through IDisposable and retain inverse poses.

All five real B-spline cut walls retain their complete control nets, weights, knots,
degrees and trim intervals. The independent nonplanar fixture retains one-sided
holes after both bends, rational full-wall slots and bevel cut walls. Physical
markers are checked for forward/reverse datum and 90-degree angular offset.
Independent developed length is 714.1592653589793 mm. The fixture uses constant
source/frame tables, not production transport math, to predict marker and spline
pole positions. Source/output BREP and control-net oracle JSON are retained.

Maximum observed inverse-comparison distance on the supplied cut is
1.95835782022e-11 mm, at requested native distance
resolution 1e-07 mm. This is a
numerical observation below that resolution, **not evidence of sub-resolution
accuracy or a continuous error bound**. All comparisons remain Unverified with
MaximumErrorUpperBoundMm=null. Default volume agreement is not used as a feature
or material-coverage certificate (B004 remains open).

## Regressions and limits

Initial seven cases failed at the unimplemented API. Native execution exposed
TrimmedCurve-versus-basis pcurve normalization and missing SurfaceOfExtrusion
enclosure. Official 7.9.1 source evidence governs both fixes. Finite line/BSpline/
Bezier extrusion uses an exact copied control-net conversion with positive
weights; unaudited basis conversion and nonperiodic U continuation outside its
basis domain reject. The analytic rational peak 270/7 mm and trimmed peak 37.2 mm
pass; continuation requires an explicit diagnostic before native trimming can
throw or conversion can clamp. Initial numerical policy and native stack remain
unchanged. Source STEP/PDF files are preserved.

All prior implemented suites remain passing. Full master P07 fixture breadth and
continuous certification remain open. Worker IPC still advertises import/inspect
only; no WPF, controller, machine, motion or laser integration was added.

Next authorized phase boundary: **P10 — join the pre-fuse pieces into one
connected exact-valid solid, then recheck correspondence and cut walls**. No P10
implementation is included in this checkpoint.
