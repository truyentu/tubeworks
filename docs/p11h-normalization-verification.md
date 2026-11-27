# P11H normalization reference homotopy: verification

Date: 2026-11-18 (Asia/Bangkok). Method **p11-representation-10**.
The normalization-reference implementation is verified for the recorded scope;
**full P11/P11H remains Partial**.

## Observed result

All **33/33 unresolved normalization references of 3dtube_cut.STEP** now have
continuous two-way bounds. Maximum upper: **0.039986850619073193 mm**. This covers
27 changed nonlinear references and6 separately labelled generated planar
references, with full independent continuous3Dlift residuals. It does not
establish native material adoption or whole-job source-to-STEP accuracy.

Complete ordered curves and every endpoint connector are paired in a continuous
closed homotopy. Restricted positive rational Bezier hulls cover each knot span;
certified source/output material segments witness every corridor cell. Outward
support displacement/derivative bounds map those distances to3D. Search point
classifications can reject candidates; acceptance requires full trace separation
and nonzero winding. No entity tolerance or0.05mmthreshold was relaxed.

The native source-adoption and output-adoption costs remain null in all33 local
budget paths. The reference-change stage is finite; its composed native path
is not. All150 legacy normalization metric objects, source/processing/final
fingerprints and prior native unbend metric objects remain unchanged.

| Actual configuration | Legacy native trim metrics finite | Separate closed-reference bounds |
| --- | ---: | ---: |
| Cut source/final A0 |54/80|26/26 unchanged |
| Cut source/final B90, native and actual IPC |54/80|26/26 unchanged |
| Original/uncut source/final A0 |14/42|26/28 unchanged |
| Cut raw/processing normalization |16/49|33/33 newly bounded |

Configuration counts are not added together. The normalization audit concerns
the33 unresolved pairs of the cut input, not the two remaining uncut reference
obligations or a general claim about all CAD files.

## Verification evidence

- Final Release solution build:0errors/6known facade warnings. Separate
  net481x86/x64 builds:0warnings/errors.
- The recorded Release/All ran 225 cases: **224 passed, one failed** because
  `Validation.FinalSuppliedBounds` still expected comparator method 9 instead
  of method 10. Its original exit 1, report and failure remain unchanged.
- The only subsequent source change is that literal expectation, `9 -> 10`.
  A fresh Release build and focused rerun of `Validation.FinalSuppliedBounds`
  pass on both supplied inputs. Source/binary hashes prove every production
  file and DLL is byte-identical to the All run; only the test source/DLL changed.
  Together these runs provide accepted passing evidence for 225 case executions
  (86 Validation, 9 new cases). There were 226 raw executions, including the
  retained historical failure. **A new full All was not run.**
  RoundTrip/Recovery remain unopened; no full product gate pass is claimed.
- Actual import/diagnostic IPC on net10, net481x86 and net481x64. Manifests bind
  the input, B90datum, exact artifact bytes and certification guards. Worker/test
  CAD/domain copies match production hashes.
- 8,667 independent Fraction witness-distance/composition checks for
  all33 certificates. Another900 exact rational de Boor anchors cover12 real
  raw/processing spline curves of degree3,8,9,10. Anchor sampling never replaces
  the reviewed complete hull/winding proof.
- 1,246 strict evidence checks;137frozen source/build/input files,
  43frozen binaries and250byte-identical archived baseline files.
- RED/GREEN covers the missing33metrics, multi-span stationary projection,
  axis-independent rational derivative, and the supplied final spline work guard.
  Failed, interrupted and superseded runs are retained. The one All version
  assertion failure is resolved only by its explicitly linked focused rerun;
  it is never relabelled as passing in the original report.
  Full-segment endpoint rejection was restored after its removal
  increased work; only a duplicate point certificate is reused.

## Runtime and API limits

The expensive audit is explicitly opt-in:
`StepGateway.ImportForProcessing(path, auditClosedReferences: true)`, under the
existing CadSession/worker discipline. Default import and current worker jobs
do not run it. Observed sum of33per-face audit timings on this run:
245.5seconds, excluding other import work; this is not a performance guarantee.
Per-face guards remain4,194,304work units,120seconds,8,192cells and finite
subdivision depths. Maximum observed work:4,133,379.
Exhaustion returns unavailable, never an estimated bound.

The optional audit argument extends public CAD method signatures. All in-project
CAD/worker consumers were rebuilt together. The net481client transport contract
is unchanged; external direct CAD binary consumers must rebuild against this
version. No GUI or machine integration was performed.

## Remaining acceptance

Native adoption, the complete source section/carrier/datum budget and translator
costs remain unproved. Whole-job upper=null, GeometryCertified=false. The
historical straight AP203 diagnostic is byte-identical and remains exact-invalid
on20faces; no product STEP or0.05mmcertificate is published. P12 product acceptance
and GUI remain unopened.

See [machine-readable results](normalization-homotopy-fixture-results.json),
[derivation](research-p11h-normalization-homotopy.md),
[inline review](p11h-inline-review.md), and
[next native/budget obligations](p11h-follow-on-obligations.md).
