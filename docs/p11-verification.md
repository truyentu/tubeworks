# P11 bounded verification checkpoint — 2026-11-16

Supported continuous representation bounds are implemented and verified. **171
test executions pass, 0 failures**: 153 in the full All baseline, followed by 18 targeted
checks after the final reference-identity guard (15 Validation + 3 client matrix).
There are 154 distinct test/runtime cases. P11 report
delivery on net10/net481x86/net481x64. **P11 full-job certification remains open**:
both supplied jobs are Unverified with null whole-job upper bound. No straight
STEP or0.05mm certificate exists.

Evidence: [All summary](../debug_output/environment/p11-final-summary.json), [build](../debug_output/environment/p11-release-build.txt),
[console](../debug_output/environment/p11-all-verification.txt),
[fixtures/hashes](bounded-fixture-results.json), [method](geometry-validation-method.md),
[API](p11-api-map.md), [research](research-p11-continuous-bounds.md),
[inline review](p11-inline-review.md), [plan](superpowers/plans/2026-11-16-step-tube-unbend-bounded-verification.md).

The full All baseline exits 2/Incomplete only for unopened RoundTrip/Recovery;
the final targeted Validation/client runs exit 0. The combined summary retains
all constituent report paths/hashes. This is the **test-run
status**, not GateC acceptance. Build: 0 errors/6 known facade warnings; net481 x86/x64
builds 0 warnings/errors. Source STEP/PDF hashes remain unchanged.

The degree8localized bump receives lower bound about0.06mm and fails despite
P07A missing its peak. Plane0/0.02/0.06mm, nonidentity rigid pose, changed weights,
shifted/reversed trims, missing hole, invalid shell, uncertain intervals, subnormal/
overflow arithmetic, rational continuation, displaced vertex and changed native
reference cases are covered. The last guard was added after full regression:
its dedicated RED fixture reproduced the gap, and the 15-case Validation suite plus
actual diagnostic IPC on all three client runtimes were rerun on the final build.
The full All matrix also preserves independent P09/P10 nonplanar marked A/B and
angular-offset regression checks.

Five actual supplied source-to-final spline walls have continuous matched trimmed
surface/3Dcurve/vertex bounds, conditional on the stored frame/reference:

| Source face | Combined upper (mm) | Verdict |
| --- | ---: | --- |
| 34 | 5.98625007e-13 | Verified |
| 47 | 5.56294726e-13 | Verified |
| 48 | 2.97771667e-13 | Verified |
| 6 | 2.93846149e-13 | Verified |
| 7 | 2.81472748e-13 | Verified |

These are pre-export representation bounds, **not manufacturing accuracy or total
input-to-STEP bounds**. Cut report has253metrics,
119Verified and
134Unverified; none Failed.
All required kinds remain visible. Native shape/ownership checks pass, but
station/section/envelope/clocking/InputReference and some trim comparisons remain
unbounded. Unsupported data never falls back to unbounded samples as proof.

AssembleDiagnostic now includes a source-bound geometry-verification.json hash
in its terminal manifest. Proven failure rejects before completion artifacts.
Capabilities remain AssemblyDiagnosticAvailable=true, UnbendAvailable=false,
AccuracyVerified=false. No new protocol mode, STEP publication or hardware path.

Next work stays in **P11**: quantitative recognition/station/frame and section/
envelope bounds, remaining post-sewing trims/location chains and raw-import
reference uncertainty. P12 will then verify total deviation after AP203 re-import.
See [delivery audit](../debug_output/environment/p11-delivery-audit.json).
