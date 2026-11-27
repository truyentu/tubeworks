# Technical findings

2026-11-18 P11I update: the approved AcceptedRepair route constructs bounded,
independently owned planar polygon faces. Cut raw/processing: 2/49 finite local
faces (36, 38); original: 0/30. Fixed shared mutable support and native text
fingerprint precision loss; exact binary64 bindings now reject one-ULP mutations.
Exact material/void witnesses are retained, including identity repairs.
Focused 28/28 pass; no full-All/IPC rerun. Old pipeline/normalization metrics are
unchanged. Full P11 Partial; actual job costs null, no product STEP/0.05mm claim.
See [verification](p11i-planar-repair-verification.md). Older updates are historical.

2026-11-18 P11H update: all 33 cut normalization closed references are bounded,
max 0.039986850619073193 mm (27 nonlinear/6 generated planar). Recorded All: 224 pass,
one stale comparator-version assertion failure; changing only the test's
expected literal to method 10 and rerunning that case passes. Production hashes
are unchanged. Accepted coverage: 225 cases across these runs, not a new
full-All pass. Reference scope implementation verified. Native adoption/material and source/composed
budget remain null; full P11 Partial, no product STEP/0.05mmcertificate.
See [verification](p11h-normalization-verification.md). Older updates below
retain their historical counts and unresolved-reference statements.


## V001 — P11 full-job continuous acceptance remains unresolved

2026-11-17 residual update:26/26cut closed references bounded, including all18
nonidentical pairs. Native adoption and33normalization references remain unbounded;
local/native and whole-job budget uppers stay null. Final All216passes/0failures.
See [verification](p11g-residual-verification.md). Prior entries below are historical.

2026-11-17 P11G update: exact virtual closed-reference cycles prove8/26cut
reference pairs in final native regression and independent probe;0/33normalization
reference pairs match. All26cut/33normalization native-material obligations and native
adoption costs remain unresolved. Final Release/All:210executions pass,0failures;full acceptance stays Partial;
see [current status](PROJECT_STATUS.md) and
[derivation](research-p11g-exact-reference-cycles.md). An explicit trace-to-filled
set condition is necessary for the proposed future perturbed-cycle homotopy
argument; small boundary/closure displacement alone is insufficient.

P11 adds conservative pre-export representation bounds; the five supplied
B-spline cut walls receive matched trimmed-domain/3Dcurve/vertex bounds. This is
not a full-job certificate. Remaining required uncertainties include carrier and
station construction, full section/axis correspondence, CutEnvelope extrema,
transported clocking, raw STEP versus processing normalization, and some final
trim representations after sewing. Their upper bounds remain null and whole jobs
stay Unverified. P12 STEP re-import/publication is not opened by passing supported
wall metrics. See [method](geometry-validation-method.md) and
[execution slice](superpowers/plans/2026-11-16-step-tube-unbend-bounded-verification.md).

P11B now bounds station/transported-frame arithmetic relative to stored carrier
and terminal values. CarrierReference still has no bound relative to the source
B-rep. An explicit ErrorBudget also remains mandatory: max of local stage errors
does not bound their sequential composition. See [P11B](p11b-verification.md).

The supplied face47 reaches slightly beyond its natural U domain; P11 encloses
the original continuation using signed polynomial basis intervals and a positive
rational denominator bound. It never clamps source trim. Native face validity
also allows a vertex displaced0.002mm within its0.003mm vertex tolerance, despite
unchanged edge curves. Endpoint vertices therefore participate in the continuous
representation metric separately from3Dcurves. These are supported method
refinements, not upstream OCCT bug fixes or tolerance changes.

## B001 — Raw cut exact validation fails; explicit processing mitigation verified

Latest: [verification](pcurve-normalization-verification.md), [root cause](research-b001-pcurve-roundtrip.md). Raw import remains exact-invalid and raw export is blocked. Explicit `ImportForProcessing` now reconstructs pcurves on a deep copy only when required, calibrates exact-derived metadata within0.005mm and records raw/normalized facts. Writer greatest-tolerance uncertainty preserves reconstructed pcurves through STEP; processing re-import requires only metadata correction and passes exact validity. No3D curve/support replacement, no target relaxation, no geometry certificate. Four new checks pass and full53 executions pass. Underlying approximate OCCT importer behavior remains; processing path is an explicit mitigation, not a claim that raw input/kernel issue vanished.

Historical investigation follows:

2026-11-15, Macad4.4.2193/OCCT7.9.1, net10.0.15 x64. `3dtube_ori.STEP` passes default and exact BRepCheck. `3dtube_cut.STEP` passes default but fails exact. Detailed source: `debug_output/environment/native-probe-status.txt`, `native-probe-deviation.txt`. Exact edge/context statuses include InvalidCurveOnSurface and InvalidSameParameterFlag; dependent faces show UnorientableShape.

Independent diagnostic `BRepLib_CheckCurveOnSurface(edge,face).Perform/IsDone/MaxDistance` over276 edge/face occurrences completed with0 algorithm failures. Largest computed curve/pcurve-on-surface discrepancy **0.0080449038352796mm**; largest recorded edge tolerance **0.000941911518231412mm**. These native numerical estimates are not certified global error bounds. Exact checking reveals actual importer consistency issues the default checker missed. Source preserved; no automatic healing/tolerance inflation performed.

Smoke import records `Valid` (default) and `ExactValid` separately. A cut source can be inspected as **Unverified** with ExactBRepValidationFailed. Export refuses any shape failing exact validity. Tests reproducing this known diagnostic are regression tests, **not acceptance of this input for unbending**. Original-file AP203 roundtrip is checked separately. Full GateA cut roundtrip remains blocked.

Next investigation: source-vs-import curve/pcurve correspondence, importer tolerance controls or explicitly bounded repair on a copy, with before/after metrics and revalidation. A repair requiring >0.005mm working tolerance needs documented numerical-policy calibration before applying it; do not silently increase the0.05mm acceptance target. Do not open geometry slice or claim feature preservation until resolved.

One diagnostic repair attempt was tested separately: `BRepBuilderAPI_Copy(shape,true,false)` followed by `BRepLib.SameParameter(copy,1e-7,true)`. Exact validity remained false; max edge tolerance became0.0009892834584679425mm. Evidence: `debug_output/environment/native-probe-repair.txt`. This operation is **not** used by application import/export. A default-valid or forced-SameParameter shape is insufficient to close this issue.

Post-restart diagnostics: native AP203 write/reimport of the bent cut shape still fails exact validity (49 faces/one solid); artifact retained only under debug_output, not a product output. Source contains no PCURVE entity records. Imported pcurve failure alone therefore does not prove the supplied STEP's3D geometry is malformed.

At parameters flagged by BRepLib_CheckCurveOnSurface, evaluate `BRepAdaptor_Curve.Value(parameter)` and project it using `GeomAPI_ProjectPointOnSurf(point,BRep_Tool.Surface(face),1e-10)`. The probe checked276 edge/face occurrences; all calculations completed, and maximum nearest-underlying-surface distance at flagged parameters was0.0006563660318560317mm. This is pointwise numerical evidence, not a maximum bound over curves/trimmed faces. It distinguishes same-parameter curve/pcurve discrepancy from physical distance to a support surface. No repair or tolerance inflation is justified by these observations alone. Release-tag API signatures were checked before use. Evidence: `debug_output/environment/b001-projection.txt` and its referenced projection-diagnostics.json; diagnostic source: `debug_output/b001-roundtrip/Program.cs`. Next: isolate parameter correspondence and assess pcurve reconstruction on a copy with bounded trim-domain preservation. Product exact-invalid export remains blocked.

## B002 — Classic associated-document references bypassed preflight (resolved)

OCCT's genuine AP203 external-reference mapping uses PRODUCT_DEFINITION_WITH_ASSOCIATED_DOCUMENTS + DOCUMENT/DOCUMENT_TYPE('cad_filename'), without requiring EXTERNAL-named records. Synthetic adversarial graph based on the source was incorrectly accepted before the fix. Preflight now rejects the associated-document entity before native import. RED/GREEN evidence: `debug_output/environment/external-preflight-{red,green}.txt`. Current full suite includes the passing regression. Genuine independent fixture acceptance remains separate and outstanding; this test is not mislabeled as genuine CAD export.

## E001 — net481 runtime restart (resolved)

Signed Developer Pack initially returned3010 with registry528372. After the user restarted the PC, both registry views report Release533325/version4.8.09037. Actual net481 clients passed4 tests each for x86 and x64, talking to the x64/net10 worker. Evidence: `debug_output/environment/post-reboot-runtime.json` and `debug_output/checks/20261115T145114169-44d79d59141f4a4d8962f261f9d9f93e/summary.json`. No reboot initiated by the agent. This closes the runtime prerequisite/matrix gap; geometry/fixture gaps remain.

## E002 — Native source build unsupported on this OS

VS2026 explicitly excludes IoT/LTSC. Official prebuilt release pair works for exercised APIs on net10; source-build and clean deployment remain unverified. Details: environment-compatibility.md and native-build-probe.md.

## B003 — AddOptimal can under-bound a spline interior extremum (workaround verified)

In the locked OCCT7.9.1 runtime, a quadratic Bezier surface with center polez40
and all other polesz0 has analytical/native peakz10, while AddOptimal(false,false)
returns9.600000099999999. It must not define CutEnvelope or an accuracy bound.
P07 uses complete trimmed face/plane minimum distances with independent analytic/
positive-control-net and3Dboundary-edge enclosures. Spline continuation is enclosed
on independent Bezier patch copies, without clamping source trim or inflating
tolerances. Native surface, trimmed peak, continuation and rounded terminal
regressions pass. This is an application workaround, not an upstream kernel fix
or a proof of global extrema accuracy. See research-p07-directional-extrema.md.

## B004 — Scalar volume diagnostics depend on integration/reference (observed)

P08 retains every source face, support, 3D curve and bounded trim through native
copy lineage, and its internal caps occur in opposite pairs. Nevertheless the
supplied cut's default OCCT per-shell volume sum differs from source by about
-0.614339mm3; ordinary adaptive integration at1e-8 still differs by-0.137817mm3
and does not achieve the requested error. The official implementation uses a
per-shell roughBaryCenter integration origin. Common-plane Gauss–Kronrod signed
face accounting reduces source/sum difference to about-2.91e-11mm3, but absolute
volume values/errors still depend on the method/settings. This does not establish
absolute volume accuracy or separate numerical quadrature from approximate trim
closure effects. Volume remains diagnostic; do not use its agreement as a material
coverage/geometry certificate or increase tolerances to suppress a discrepancy.
See [P08 research](research-p08-local-partition.md). No kernel/healing change made.

## B005 — Assembly containers changed original solid flags (resolved)

P10 initially added original P09 solid roots to a compound before copying them.
`BRep_Builder.Add` changed the shared native TShape Free flag; the serialized flag
changed from `1100000` to `0100000`. P09 fingerprint verification correctly rejected
the modified input even though geometry was unchanged. Diagnostic checkpoints
isolated the change before sewing. The fix copies each complete solid separately
before constructing any container; it does not restore/mask flags or weaken
fingerprint guards. Source and P09 byte snapshots are compared in the acceptance
tests. See [P10 research](research-p10-solid-assembly.md).
