# Normalization homotopy reference bounds

Started: 2026-11-17. Scoped verification checkpoint: 2026-11-18,
method `p11-representation-10`. Execution refinements below retain their history;
the final status and limits are recorded at the end of this note.
Notebook b9438774-8fa9-4a93-8d0b-99a18ee704db, query 924b75c0c8e8.
The generated answer has no source citations and is not implementation authority.
The existing Freire winding/homotopy source and pinned scalar-spline examples
remain the basis. The corridor/witness and derivative bounds are project
derivations, not claims about native OCCT classifier semantics.

For completely paired closed loops, include all curve restrictions and virtual
endpoint connectors in a piecewise continuous affine homotopy. Outside its
compact image, winding is unchanged. The symmetric difference of closures of
nonzero-winding domains is therefore contained in that image. A convex cover of
the two restricted curve images also covers their straight homotopy. Arbitrary
complete monotone interval pairing is sufficient; pairing quality only changes
tightness. There is no need to assume that every boundary trace is essential.

Use scalar projections along an exact chord and its exact perpendicular to
produce an outward rational parallelogram. Each cell needs independent full
nonzero-winding material-segment witnesses on both sides. Bound the complete
cell-to-witness distance by its exact projected vertex distances. Cancellation
to an empty domain cannot pass because it has no nonzero-winding witness.
Independent candidates may lie outside the cell, as in method 9.

Subdivide geometrically wide curve enclosures before running expensive winding
queries. Zero-width connector cells need independent absolute point offsets:
offsets proportional to a degenerate cell width cannot leave its boundary trace.
These are search improvements only; all returned distances and membership
certificates still use exact rational and outward interval arithmetic.

For S=N/W, use centered weighted control coefficients. On a rectangle with
absolute tensor basis mass A and min/max weights m/M, the existing continuation
argument gives W >= m-(M-m)(A-1)/2. Require a positive lower bound. Standard
homogeneous derivative control coefficients p*(H[i+1]-H[i])/(k[i+p+1]-k[i+1])
bound N' and W', multiplied by absolute derivative/tensor basis masses where
continuation is required. Then ||S'|| <= (||N'||+||S-centered||*|W'|)/W.
The Frobenius norm of the two derivative bounds gives a support Lipschitz upper.
All knot differences, weights, norms, products and divisions round outward.

Generated planar pcurves define separately labelled explicit references. Their
continuous full-curve lift residuals are reported separately. They are never
relabeled as pcurves stored by SOLIDWORKS, or as a native material adoption proof.

No new native adoption theorem is assumed. Undefined gap trajectories, raw STEP
transfer, source section/carrier/datum recognition and P12 remain separate cost
obligations; neither a finite reference bound nor default/exact validity fills
those missing links.

## Implementation refinements under verification

Uniform UV Lipschitz bounds unnecessarily amplify cylinder axial displacement
by the radius. Instead independently bound each derivative column on both
supports. Choose positive binary64 chart scales kU/kV at least those derivative
norm uppers; in x=kU*u,y=kV*v both columns have norm <=1. The Frobenius upper is
then sqrt(2). All corridor vertices, witness distances and search offsets use
this declared scaled chart; winding certificates use the original UV chart.
Stored witness coordinates remain UV and independent readback must scale them
before recomputing the reported distances. No acceptance threshold is changed.

Candidate offsets proportional only to a very thin cell width can fail to reach
material away from adjacent curved spans. Independently scaled offsets and
endpoint contraction improve search. Reject candidates whose complete distance
upper already exceeds the search target. An exterior midpoint/endpoint can
reject a candidate early; acceptance still requires whole-segment trace
avoidance and nonzero winding. None of these searches is a material proof.

The accelerated winding path splits at actual internal knot values. On a single
span, outward homogeneous de Boor blossoms produce interval enclosures of the
restricted rational Bezier coefficients. All exact alpha values belong to [0,1]
by the selected knot-span arguments; positive original weight extrema enclose
all blossom weights. Rational corners of coefficient intervals enclose the
whole subarc. Exact half-plane separation of this convex hull from a complete
query segment gives a valid winding-preserving chord substitution.

High-degree exact evaluation of every interior split point is costly. Internal
chord vertices may instead use shared rational surrogate points from an outward
endpoint enclosure. Include each surrogate in both adjacent convex node hulls.
The straight homotopy moves the actual shared curve point to the same surrogate
on both sides, so the homotopy remains continuous and inside the convex hulls.
Root arc endpoints remain exact and their original virtual connectors are
unchanged. Every accepted node hull must avoid the entire query segment.
This refinement is enabled only for the new homotopy winding path; the method-9
default reader/winding behavior remains unchanged.

The freely chosen enclosing chart needs no exact curve endpoint as its origin
or direction. Dyadic anchors from bounded point evaluations, followed by complete
independent scalar curve enclosures, avoid denominator growth without assuming
the anchors lie on the curve. Connector polygons still use their exact endpoints
before projection into the arbitrary chart. All actual reference geometry stays
unchanged. The solver has its own declared 4,194,304 work-unit limit, 8,192 cell
limit and finite subdivision depth; the method-9 default work limit is retained.
These limits control availability only and do not relax the 0.05 mm verdict.

## Multi-span corridor dependency diagnosis

The checkpointed method-10 survey exposed a separate corridor issue. Face 6
reached only parameter 0.11162814 of its first 0.11022746..0.22095771 edge,
using 310 accepted cells before the time guard. On a restricted interval,
the old multi-span scalar basis enclosure has normal width 0.0052713267766,
while an independently constructed restricted Bezier coefficient hull has
width 4.8084000175e-7 in the same scaled projection. Tangent widths are
0.85675 versus 0.15501, with endpoint length 0.15499. Evidence:
debug_output/p11h-projection-diagnostic/results.json. This establishes interval
dependency in the multi-span basis path, independently of the coarse support
derivative bound. Single-span Bezier already used restricted blossoms.

Regression oracle: C(t)=(t,t^2), represented by an exact insertion at knot 1/2.
Projection about C(1/4) along (-1/2,1) is exactly (t-1/4)^2. The old multi-span
path fails the restricted-coefficient tightness assertion; the equivalent
Bezier control case passes. Keep both RED history and supplied diagnosis.

The candidate corridor path now reuses the previously audited outward
homogeneous blossom hull, splitting at every actual internal knot. Exact
scalar extrema of all rational coefficient-box corners bound the complete
restricted curves and their affine homotopy. Reuse each restricted coefficient
cover for the two chart directions; no sampled position or derivative accepts
a corridor. Resource limits, winding certificates and native cost semantics
are unchanged. This refinement is under verification.

The checkpointed v2 survey completes 32/33 references; face 48 reaches its last
curve then exhausts 4,194,304 units. A dedicated real-input RED reproduces this.
Witness search certifies the midpoint, both endpoints and then the full segment,
or certifies the same point twice for a degenerate witness. Endpoint queries are
only rejection heuristics; the full segment certificate already includes them.
The next candidate retains midpoint rejection and the mandatory full-segment
proof, reuses the midpoint certificate for a point, and removes redundant endpoint
queries. No work/time limit, geometric bound or acceptance condition is relaxed.

That trial did not resolve face 48: removing endpoint rejection caused more full
segment intersection failures (187 versus 203 cells at exhaustion). Restore the
endpoint rejection heuristic; only the duplicate point certificate is reused.

The supplied spline support has weights [1,1/3,1/3,1] in U, identical across V,
and is a ruled extrusion. The generic quotient bound amplifies its V derivative
from about 80.9481 to 242.8443. For weights constant along a differentiated axis,
on the natural tensor domain the exact denominator is independent of that axis.
The derivative is a convex rational combination, along the other axis, of
polynomial derivative control coefficients. Their maximum mapped norm is a
complete tighter derivative upper. Detect equality of stored weights exactly;
do not infer a separable denominator from tolerance or sampled derivatives.
Use the generic bound for continuation or nonconstant axis weights.

Independent RED oracle: S(u,v)=(6u/(1+u),4v) with weights [1,2] in U and constant
in V. The generic quotient V bound is 8 although its exact V derivative norm is
4. Require an outward bound in [4,4+1e-9). The existing full Frobenius and
denominator/continuation guards remain mandatory. This refinement is pending
verification, not an acceptance-limit change.

For example, when w[i,j]=w[i] exactly, write

    W(u) = sum_i B_i(u) w_i
    mu_i(u) = B_i(u) w_i / W(u)
    dS/dv = sum_i mu_i(u) sum_j D_j(v) Q[i,j]
    Q[i,j] = q (P[i,j+1]-P[i,j]) / (k[j+q+1]-k[j+1]).

On the natural domain mu_i and the derivative basis D_j are nonnegative and
each family sums to one. Therefore the norm of the mapped derivative is at most
max_i,j ||T_linear Q[i,j]||, with outward arithmetic. The U-axis statement is
the transposed formula. Clamped knot and positive-weight checks still apply.
No orthogonality of stored pose/surface axes, exact extrusion geometry, or
constant displacement between control rows is assumed. Continuation has signed
basis functions and is deliberately excluded from this shortcut.

The derivative oracle and real face 48 both pass after this refinement. The
coupled-weight oracle S with weights [[1,1],[2,4]] has exact dY/dv=8 at (1,0),
guarding against incorrectly treating V-dependent weights as independent.
Final full regression remains a separate acceptance requirement.

## Scoped verification checkpoint, 2026-11-18

The final opt-in audit bounds all 33 unresolved normalization references of
`3dtube_cut.STEP`: 27 nonlinear and 6 separately labelled generated planar
references. Maximum upper is 0.03998685061907319 mm; maximum work is 4,133,379,
below the unchanged 4,194,304 guard. The observed sum of per-face audit times is
245.5 seconds; this is not a runtime guarantee. All 150 old normalization metric
objects and the source/processing fingerprints are unchanged.

Independent readback passes 8,667 Fraction distance/composition checks and
900 exact rational de Boor anchors on 12 real curves (degrees 3, 8, 9, 10).
These anchors check the enclosure implementation; they do not replace the
complete hull, continuity and winding arguments above.

Recorded Release/All: 224 passes and one stale method-version assertion failure.
After changing only that test's expected version literal from 9 to 10, a fresh
Release build and focused rerun pass. Production sources/DLLs remain byte-identical.
Combined accepted coverage is 225 cases, including 86 Validation cases and actual
net10/net481 x86/x64 IPC. No new full-All pass is claimed; the old exit 1 and
failure are preserved. RoundTrip/Recovery remain unopened.

The closed-reference slice is verified within these limits. Native adoption,
the remaining uncut reference obligations and the full source-to-STEP budget
remain unresolved. Whole-job upper is null and GeometryCertified=false.
See [verification](p11h-normalization-verification.md),
[results](normalization-homotopy-fixture-results.json) and
[native/budget obligations](p11h-follow-on-obligations.md).
