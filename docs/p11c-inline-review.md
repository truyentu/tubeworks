# P11C inline technical review

Reviewed inline against the approved scope and the trim/envelope execution slice.
No subagents, Git initialization, dependency replacement, STEP publication or
controller/laser operation was used. Fresh regression passed 180 executions with
0 failures, including 41 Validation cases. Scope and unresolved acceptance are
recorded in [P11C verification](p11c-verification.md).

| Finding | Resolution |
|---|---|
| A small generated projection residual does not prove equal material domains | Residual rows are separate; FaceTrims.Match still requires ProjectionAudited, exact coefficients/ranges and unique oriented loop pairing. No epsilon match was added. |
| Exact conic audit must include scaled axes, placement and parameterization | Dyadic coefficient equality for center and both radius-scaled axes; nonidentity 3D edge locations reject. One-ULP radius mutation remains inexact. |
| End extrema can lie between stored vertices | Full conic/spline curve enclosures plus bounded point witnesses. Hidden interior surface peaks remain in support bounds. |
| Full support/control hull can include a trimmed-out maximum | Restricted parameter bounds; single-span ruled faces use complete trim-boundary coverage. General trimmed surfaces retain conservative tensor/support hulls without unfiltered interior witnesses. |
| Degree-one surfaces can have an interior crease maximum | The ruled theorem requires exactly two poles and one clamped linear span on one axis, natural UV containment and positive weights. The multi-span interior-crease regression forbids the boundary shortcut. |
| Surface coefficient-family witnesses do not prove trim membership | Discarded. Only stored vertices, actual bounded 3D-curve points and points on audited trim pcurves supply lower extrema witnesses. |
| Generated planar pcurves lack exact projection identity | For directional extrema only, enclose both returned lift and exact projection using the bounded 3D-curve residual. The planar maximum principle needs boundary extrema, not two-face domain equivalence. General material correspondence remains unresolved. |
| DFS can spend the finite budget on one boundary edge | One priority queue covers all trim edges; largest outstanding extremum gap is refined first. Every pending region remains in the final enclosure. |
| Nested refinement became expensive and still left loose bounds | One-pass inner enclosures, restricted homogeneous Bernstein hulls and active-span centering. The independent h(t)=100+t regression verifies removal of inactive-pole dependency. No acceptance/tolerance increase. |
| Conditional terminal bounds could be confused with whole-job accuracy | Metric methods state the stored-axis/source-portion scope. Section, CarrierReference, InputReference and ErrorBudget remain mandatory Unverified. Job upper stays null and all product capability flags remain diagnostic. |

## Mathematical checks

All reported intervals enclose finite real values of stored binary64 coefficients
using the existing outward arithmetic. Rational division needs a strictly positive
lower denominator. Natural B-spline bases are nonnegative and sum to one; signed
continuation uses the existing clamped basis/absolute-mass inequality. Unsupported
degree, periodicity, discontinuity, location, basis or denominator returns an
unresolved bound or a proven full-support fallback, never a native sample bound.

For a bounded planar face, a linear scalar projection attains its extrema on the
boundary. For a one-span rational ruled face, fixed transverse sections are
linear-fractional functions with positive denominator, hence monotone or constant.
Their extrema are also attained on the trim boundary. All loops and all finite
edge parameter intervals are included. The proof excludes a general curved
surface and excludes piecewise-linear internal creases.

Full-boundary coverage is an enclosure proof. The finite vertex/curve/trim-point
sets only provide lower witnesses; their maximum is never returned as a certified
upper. A trimmed UV bounding box includes extra support material, so it can make
an enclosure loose but cannot omit material. Generated planar projection padding
adds uncertainty rather than promoting a pcurve to exact identity.

This is a scoped pre-export geometry verifier on the locked runtime, not a formal
exact-real kernel, raw STEP translator proof, source recognition proof or a
manufacturing certificate. The derivations and pinned API provenance are in
research-p11c-directional-bounds.md.
