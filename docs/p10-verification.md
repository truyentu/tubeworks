# P10 solid assembly verification — 2026-11-16

P10 is implemented for the supported one-to-one face sewing slice. **139 test
executions pass, 0 fail**, including 9 native Join cases and 3 Join client cases on
each of .NET 10, .NET Framework 4.8.1 x86 and x64. The result is a diagnostic
straight solid BREP. **No straight STEP or 0.05 mm certificate exists.**

Evidence: [All summary](../debug_output/checks/20261116T095620919-b2d5a1a4c25240a1b47cdc8018ac660c/summary.json), [build](../debug_output/environment/p10-release-build.txt),
[full console log](../debug_output/environment/p10-all-verification.txt),
[results and hashes](join-fixture-results.json), [API map](p10-api-map.md),
[research](research-p10-solid-assembly.md), [inline review](p10-inline-review.md),
[execution plan](superpowers/plans/2026-11-16-step-tube-unbend-join.md).
All exits 2/Incomplete only for Validation, RoundTrip and Recovery. Build: 0 errors,
6 known MSB3277 facade warnings; separate net481 x86/x64 builds: 0 warnings/errors.

| Input | Final solids | Retained straight faces | Payload faces | Final faces | Internal caps removed | Developed length mm |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Cut input alone | 1 | 37 | 21 | 43 | 12 | 1474.6297119322 |
| Original, separate oracle | 1 | 18 | 2 | 24 | 12 | 1505.3095928015 |

Both actual outputs pass default and exact BREP validity, one-shell connected-face
graph checks, positive diagnostic volume and two opposite uses of every edge.
Sewing reports zero free edges, multiple edges and deleted faces. Each exterior
face has a unique source-piece/final-face owner. All five real B-spline cut walls
retain their control nets and weights, with unchanged supported trim/pcurve
representation; full source wall lineage continues through the P09 maps. Payload
loop and edge counts remain intact. Interface edge subdivision is accounted by
native sewing history; faces are not unified or merged.

The actual cut boundary contains 48 wire occurrences and
284 edge occurrences after joining. These counts need not
equal the pre-fuse/source totals: artificial caps are removed and annular seams
may be subdivided. Coverage follows native descendants and actual final owners.
The source STEP is never modified; raw cut strict-invalid facts and explicit
processing normalization remain recorded separately.

The maximum final cut entity tolerance is 0.0010226242991678712 mm,
below the unchanged 0.005 mm working guard. Sewing tolerance is
0.004090497196671485 mm; minimum is native resolution, maximum the working
guard; global SameParameter, additive local tolerance and non-manifold modes
remain disabled. No tolerance reset, fuzzy Boolean, healing retry, stock recovery
or manufacturing compensation was added.

The independent synthetic bends 90/180/225 degrees pass the analytic length and
annular-volume oracle. Nonplanar marked fixtures retain one-sided physical holes,
rational full-wall slots and bevels under both A/B starts with 90-degree offset.
Deliberate P09/final-face removal, source mutation, tolerance 0.006 mm and disposed
parent lifetime reject. Failure/hash mismatch and cooperative diagnostic
cancellation expose no completed assembly/product paths.

Every final region has two-way face and edge observations. Straight regions are
also compared with original bounded source regions after inverse transformation;
replacement walls and the whole joined exterior are observed separately. The
largest observed cut inverse-source distance is 1.9583578202163558e-11 mm,
at requested native distance precision 1e-7 mm.
Values below that resolution do not demonstrate sub-resolution accuracy.
Serialized support/3D-curve signatures use native writer precision, not bit-level
double equality. Finite probes do not bound continuous geometry or trimmed domains.
Status stays Unverified, GeometryCertified=false, MaximumErrorUpperBoundMm=null.

Worker mode AssembleDiagnostic is opt-in; missing/Inspect preserves raw import
inspection. Actual cut-only jobs run through import, recognition, unbend, assembly
and provisional validation on all three client runtimes. UUID-contained candidate
BREP, import/datum/partition/unbend/assembly JSON and content-hash manifest are
create-new. The manifest is staged and committed after the terminal report.
UnbendAvailable/AccuracyVerified stay false; AssemblyDiagnosticAvailable=true.
No WPF/controller or machine integration is included.

This establishes the supported sample **kernel Gate B provisional** milestone,
not full master fixture breadth, Gate C or product acceptance. B004 absolute-volume
uncertainty remains open. Next: **P11 continuous/bounded geometry verification**,
then P12 AP203 export/re-import acceptance. [Delivery audit](../debug_output/environment/p10-delivery-audit.json)
checks the recorded hashes, source assets, reports, coverage and links.
