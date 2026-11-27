# P08 topology-local partition — 2026-11-16

The supported native interface-ring partition is implemented and verified.
**113 implemented test executions pass, 0 failures**, including13Partition cases.
This produces bent local B-rep pieces, not a straight STEP or a0.05mm certificate.

## Verification evidence

- Final build:0errors/6known MSB3277 facade warnings; separate net481x86/x64
  builds each0errors/0warnings. [Build log](../debug_output/environment/p08-gk-diagnostic-build.txt).
- Final All:113passed,0failed; exit2/Incomplete only because Unbend, Validation,
  RoundTrip and Recovery remain unopened.
  [Summary](../debug_output/checks/20261116T060028512-60200fcf81ca49539750833c3499684a/summary.json),
  [Partition13](../debug_output/checks/20261116T060028512-60200fcf81ca49539750833c3499684a/Partition.json),
  [console log](../debug_output/environment/p08-all-verification.txt).
- Existing Runner5, GateA37 (kernel25+three clients4each), Policy5, Math7,
  Support11, Carrier16, Scope6, Datum8 and Comparator5 remain passing.
- TDD RED: missing PartitionedTube APIs fail build in
  `debug_output/environment/p08-red-build.txt`. Native regressions then exposed
  canonical history-map orientations, generated-to-stored planar pcurve caching,
  a frozen adversarial fixture and unsuitable per-shell volume diagnostics.
  Fixes preserve the locked kernel and initial numerical policy.

## Actual partition and correspondence

All interfaces already coincide with complete source cylinder/torus ring edges.
The execution slice refines generic splitting into extraction of entire source
faces and annular capping at those native rings. No Boolean intersection or
spatial half-space selection is required. Missing/ambiguous rings reject input;
this is not a general-purpose splitter for unrecognized topology.

| Input | Local solids | Paired interfaces | Accounted source faces | Source trim wires | Edge occurrences | Payload |
|---|---:|---:|---:|---:|---:|---:|
| Original |7|6|30|32|144|2|
| Cut |7|6|49|54|276|21|

The cut's4straight and3bend portions retain all5B-spline cut faces. Source-face
counts by ordered segment are10,4,8,4,14,4,5. Every region has one exact-valid
positive solid with one connected closed two-use boundary. Internal annular caps
are shared by exactly the two adjacent regions with opposite oriented occurrences.

[Cut ledger](../debug_output/kernel-checks/20261116T060324107-de7e1cf5fa3041158e1800619ba1ceb3/3dtube_cut.STEP.partition.json),
[original ledger](../debug_output/kernel-checks/20261116T060324107-de7e1cf5fa3041158e1800619ba1ceb3/3dtube_ori.STEP.partition.json).
Seven diagnostic `.region-N.brep` files for each input are beside those reports.
These preserve the original bent pose before any transform.

Copy topology is independent. Support surfaces,3Dcurves and pre-existing stored
pcurves are shared read-only and checked against the original through copy history.
All original wire, edge and vertex occurrences retain identity mapping, order,
orientation/location, ranges and tolerances. No source face is missing, duplicated,
or placed in a different region; no unexplained new face is allowed. Payload faces
are carried intact, without projecting/recreating cuts radially.

OCCT ModifiedShape supplies identity, not query occurrence orientation; the engine
explicitly reapplies each source occurrence's orientation. Native Copy caches8
generated planar pcurve occurrences in the original sample and0in the cut. Their
full exact2Drepresentations are compared; existing stored pcurves require handle
identity. Unknown generated representations reject. No sewing, SameParameter,
healing, geometric replacement or tolerance inflation is performed.

Cap cancellation rebuilds the exterior from the **actual retained output faces**.
Its mapping and native validity are checked before numerical comparison. Each
region's external faces and the reconstructed exterior are compared to the original
source in both directions. The cut exterior has49/49interior-face observations,
276/276edge occurrences and1721probes per direction. Maximum observed distance is
about1.96e-11mm, below the requested1e-7mm native distance resolution; it is not
evidence of sub-resolution accuracy or a continuous maximum-error bound.

## Fixtures and adversarial checks

Native fixtures verify a6mmgap between parallel legs,180/225degree bends,
nonplanar paths, separate regions on the same infinite axis, and straight-only
drilled tube topology. Independent analytic volume oracles cover simple synthetic
legs/bends. A cut damaging an interface rejects before construction.

Deliberate output mutations all reject with PartitionCorrespondenceFailure:
missing cut-wall, missing trim loop, missing cap, reversed cap, face from another
region, and a0.02mmradius change to a newly cached planar pcurve. Source-native
serialization remains unchanged, including after the independent output trim and
cached-pcurve mutations. These checks avoid validating a candidate only against
another reference to its own mutated topology.

## Volume limitation

Default source volume and the sum of default region volumes differ by about
-0.614339mm3on the cut. Ordinary adaptive integration at1e-8still differs by
-0.137817mm3and reports failure to reach requested relative error. Source code
uses a per-shell roughBaryCenter integration origin. Common-plane Gauss–Kronrod
signed face accounting gives source142572.33234103836and sum142572.33234103833mm3,
difference-2.91e-11mm3. This is flux cancellation, not an absolute-volume oracle:
absolute values change with settings and reported errors exceed requested values.

All observations remain visible. No tolerance or geometric acceptance target was
relaxed, and agreement is not used to infer material/trim correspondence. The
structural ledger, cap domains/orientations and actual region validity establish
the supported partition correspondence; native volume remains diagnostic.
[Volume observations](../debug_output/kernel-checks/20261116T060324107-de7e1cf5fa3041158e1800619ba1ceb3/3dtube_cut.STEP.volume-diagnostic.json),
[investigation](research-p08-local-partition.md), B004in[BUG_TRACKER](BUG_TRACKER.md).

## Inline review and remaining gates

Review checked fresh scope binding, copied-topology independence, native-vertex
ring cycles, proper cap domain/orientation, original source versus copy lineage,
periodic seam occurrences, full stored/generated pcurve handling, payload/trim
coverage, input fingerprint stability, current actual output inspection and native
wrapper cleanup. Reports serialize indices/partition IDs, never native handles.

Use PartitionedTube and its readonly geometry under CadSession; subsequent work
must use copy-producing transforms. SourceBrepSha256 identifies this processing
B-rep snapshot, not a STEP file hash. Worker IPC still supports import/inspect only.
No controller, WPF, motion/laser operation or dependency replacement was added.

PartitionReport remains Unverified, GeometryCertified=false and
MaximumErrorUpperBoundMm=null. Full master P07fixture breadth remains partial.
P09will rigidly transform entire straight portions and create straight bend
replacements under a concrete reviewed slice; joins and continuous/STEP-roundtrip
certification remain later work. GateB/C and straight output are not complete.

Source STEP hashes remain unchanged:

```text
3dtube_ori.STEP 21f34cd663cef0e549a0cbe5e5fdb57c7c0fb53e2099a14d5eb87b0d09df14d8
3dtube_cut.STEP eb2ceb68caf7431c8e9fd22c66e2d80263338dc832749446cf4a5f1a850ad882
```

[P08 plan](superpowers/plans/2026-11-16-step-tube-unbend-partition.md),
[API map](p08-api-map.md), [machine-readable results](partition-fixture-results.json).
