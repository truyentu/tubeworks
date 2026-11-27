# P11G residual reference bounds: verification

Date: 2026-11-17. Method **p11-representation-9**. Scoped implementation verified;
**full P11G/P11 remains Partial**.

## Observed result

All **26/26cut A0closed reference pairs** are bounded: the8exact-cycle pairs and
the18previously nonidentical pairs. Exact rational polygonal difference cells
and full material-segment winding/separation certificates supply the new bounds.
This is a two-way bound between explicit closed references, excluding native
material adoption,3Dtrim correspondence and source-to-STEP accuracy.

|Input A0|Native trim proofs|Bounded closed reference pairs|Maximum reference upper mm|
|---|---:|---:|---:|
|3dtube_cut.STEP|54/80|26|1.7600995474886056e-08|
|3dtube_ori.STEP|14/42|26|1.7600995474886056e-08|

Native cut B90: 54/80
trim proofs, 26bounded reference pairs.
All3actual IPC jobs use B90and reproduce the separately bounded reference paths.
Configuration counts are not added together.

All33normalization references remain unavailable:27do not pass exact nonlinear
current cancellation;6lack required stored pcurves. The slice does not assert
unequal filled domains from those sufficient-test failures. Native normalization
remains16/49trim proofs and33unresolved, with null material upper.

The two native adoption links are explicit and null. The finite reference-change
link cannot complete either local reference path or the5-stage job budget.
All prior metric objects, source/final fingerprints, working tolerances and
diagnostic STEP artifacts are unchanged. Whole-job upper=null,
GeometryCertified=false, no product STEP or0.05mmcertificate.

## Verification

- Final Release build:0errors/6known facade warnings; separate net481x86/x64
  builds each0warnings/errors.
- **216executions pass,0failures**, including77Validation and6new residual cases.
  All exits2/Incomplete solely for unopened RoundTrip/Recovery.
- Actual net10/net481x86/net481x64 diagnostic IPC, manifests and every artifact
  hash checked against the requested input/B90datum and certification guards.
- 140source/build/asset files and29binaries frozen
  before All/probe; hashes unchanged. Probe uses actual production CAD/domain DLLs.
- Independent Python Fraction readback:668
  checks of exact per-cell witness distances, outward mapped composition and
  analytic area anchors. No production interval/rational implementation imported.
- Evidence collector:5994checks, including prior mandatory
  metric equality and199byte-identical archived files.
- RED failures retained for missing sliver bounds, missed corner material
  witnesses and incomplete local budget links. Restored timestamp/DLL reuse and
  the concurrent DLL-lock attempt are preserved as failed attempts; only freshly
  compiled passing evidence is counted.

## Next acceptance obligations

1. General nonlinear reference-domain certificates for27normalization pairs and
   independently defined/audited projection references for6unstored cases.
2. Explicit canonical material/repair contract and bounded native adoption.
   The OCCT indexed manual leaves gap trajectories unspecified; tolerances and
   validity alone do not prove the missing material-distance theorem.
3. Source STEP transfer, full source section/carrier/marker/datum sensitivity,
   complete replacement/assembly coverage, then P12 translator/round-trip bounds.

The existing AP203 diagnostic remains exact-invalid on20faces. P12 product
acceptance and GUI remain unopened. These limits are material; passing regression
and reference-only bounds do not close them.

Evidence: [results](residual-reference-bound-fixture-results.json),
[derivation](research-p11g-residual-reference-bounds.md),
[inline review](p11g-residual-inline-review.md),
[full summary](../debug_output/checks/20261117T073046313-ad98c5279768447cba71363356dca230/summary.json),
[fresh-process survey](../debug_output/p11g-residual-probe/final-survey.json).
