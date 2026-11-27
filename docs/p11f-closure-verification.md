# P11F closure audit and diagnostic STEP verification

Date: 2026-11-17 (Asia/Bangkok). The scoped audit/export experiment is verified.
Full P11 remains **Partial**; whole-job upper=null, GeometryCertified=false.

## Delivered diagnostic

[Straight AP203 diagnostic STEP](../debug_output/p11f-closure-probe/3dtube_cut_STRAIGHT_v2_UNVERIFIED_DIAGNOSTIC.step)
([hash-bound sidecar](../debug_output/p11f-closure-probe/DIAGNOSTIC_SIDECAR.json)).

The prior cut candidate, made with end B and 90-degree clocking, was loaded from
a SHA-bound native BREP snapshot. It is one exact-valid closed solid. Developed
station length is approximately1474.6297119322462mm, nominal OD34mm/ID32mm.
This station length uses the current stored carrier reference and is not an
end-to-end accuracy certificate. The original bent STEP and candidate are intact.

The output was read through raw StepGateway.Import in a fresh process, with no
normalization. Actual profile: CONFIG_CONTROL_DESIGN (classic AP203), millimetres.

| Native observation | Before export | Raw re-import |
|---|---:|---:|
| Solid count | 1 | 1 |
| Faces | 43 | 43 |
| Cylinder / B-spline / plane faces | 30 / 5 / 8 | 30 / 5 / 8 |
| Wires / inner loops | 48 / 5 | 48 / 5 |
| Oriented edge occurrences | 288 | 288 |
| Standard BREP validation | pass | pass |
| Exact BREP validation | pass | **fail:20faces** |
| Volume (mm3), observed | 142576.74683923682 | 142576.74683603994 |

The5inner loops and surface inventory are retained observations, not a continuous
notch/hole/material correspondence proof. Volume and bounding-coordinate deltas
are recorded in the sidecar and supply no maximum-error upper bound. This file
is for CAD inspection; no product STEP or0.05mm acceptance is claimed. SolidWorks
GUI import and laser/controller execution were not performed.

[Native exact diagnostics](../debug_output/p11f-closure-raw-diagnostics/result.json)
report InvalidCurveOnSurface and InvalidSameParameterFlag at30edge-face occurrences
covering28unique edges. The20affected face results also report UnorientableShape.
These are native diagnostic codes; the underlying STEP translation/pcurve cause
still requires investigation. No repair or tolerance change is applied.

Native filename BREP reading failed at the Unicode evidence path and succeeded
on a byte-identical ASCII snapshot. STEP transfer changed21serialized status-bit
rows (`0111000` to `0101000`) in its isolated payload; all other serialized lines
are identical. The evidence shape remains unchanged. Both serializations are
retained. Independent file/metadata readback passed31checks.

## Closure audit

Method **p11-representation-7** adds separate TrimClosure metrics only after all
three exact material matchers reject. /trim, /surface and /3d-trims are unchanged.
The audit checks complete oriented wire occurrence coverage, identical shared
vertices, bounded pcurve endpoints, continuous lifted virtual connectors and
independent endpoint-to-stored-vertex residuals. No geometry repair is applied.

| Survey | Audits complete | Unavailable | Max connector upper (mm) | Max vertex residual upper (mm) |
|---|---:|---:|---:|---:|
|26cut pairs, both sides |52/52|0|3.9228953419013e-11|2.3810428345894925e-11|
|33normalization faces, both sides|52/66|14|3.927880243281867e-11|3.390658017201313e-11|

Normalization availability: raw23/33, processing29/33. Eight audits are unavailable
on four B-spline supports; six raw plane audits lack stored pcurves. Raw face
invalidity is recorded separately. Partial rows never supply aggregate bounds.
All audit MaterialUpperBoundMm and ReferenceCostUpperBoundMm remain null;
RepairApplied=false. Small connector bounds establish no material-domain theorem.

Cut exact trim coverage remains54/80 in A/0 and B/90; original remains14/42.
All16planar comparisons and the four prior B/90 full comparison triplets retain
their Verified metrics. All prior mandatory metric values and native source/final
fingerprints are unchanged. Normalization is still16/49matched,33unresolved,
with45pcurve rebuilds. Source/carrier/section/reference and composed budget remain.

## Verification

- Final Release succeeds with0errors/6known facade warnings; separate net481
  x86/x64 builds each have0warnings/errors.
- **204executions pass,0failures**, including65Validation cases and4new closure
  cases. All is Incomplete/exit2 only for unopened RoundTrip/Recovery.
- Actual diagnostic IPC passes in net10/net481 x86/x64; all3manifests/artifacts
  are independently hashed and retain publication/certification guards.
- 126source/build/fixture files and25binaries are
  frozen; all sources predate the final build and hashes remain unchanged.
- Independent torus fixture passes9assertions for analytic lift/derivative,
  reversed traversal, units and independent support displacement. It is separate
  from the204All executions and uses the same production binary.
- Evidence collector passes9029checks; 64
  prior records are preserved, with shared status/method/readiness byte-archived.

[All summary](../debug_output/checks/20261117T033420819-fc11918b3b3e47738626ffd4543ebc8b/summary.json),
[collected evidence](../debug_output/environment/p11f-closure-final-summary.json),
[source/binary freeze](../debug_output/environment/p11f-closure-final-tested-source.json),
[actual closure survey](../debug_output/p11f-closure-probe/actual-closure-survey.json),
[RED](../debug_output/checks/20261117T031932131-b0a916b209d846a3a1cdb56db8b48b3d/summary.json), [research](research-p11f-closure-reference.md),
[inline review](p11f-closure-inline-review.md).

## Remaining work

Prove the regularized material reference, loop winding/holes/seam correspondence,
non-crossing/common-material witness and both-way displacement including explicit
repair/reference cost for26cut and33normalization domains. Then close source
recognition/section/carrier/datum and sequential error composition. Before product
publication, investigate the20raw exact-invalid diagnostic faces and establish
continuous STEP round-trip feature/geometry coverage. P12 acceptance and GUI remain
unopened; the diagnostic experiment is not a passing product round-trip suite.
