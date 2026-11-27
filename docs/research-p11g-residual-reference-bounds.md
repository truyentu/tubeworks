# P11G residual reference bounds and native adoption limits

Date: 2026-11-17. Runtime: Macad 4.4.2193 / OCCT 7.9.1. This is a
reference-domain derivation, not a native material or STEP accuracy certificate.

## Exact residual cover

For each face, read every native oriented wire occurrence, retain its finite
stored pcurve restriction, and connect consecutive exact rational endpoints by
straight segments. The reference is the closure of the nonzero-winding set of
the sum of these closed loops, in the unreduced UV chart. It is not the curve
trace itself. Missing stored pcurves, unsupported endpoint forms, changed
placement, or incomplete traversal fail closed.

Let C_a and C_b be these cycles. Identical nonlinear bases and complete signed
parameter coverage must cancel in C_a-C_b. The remaining straight segments are
reduced by exact collinearity and signed interval multiplicities. Exact vertex
divergence must be zero. No epsilon, rounded intersection, conversion, periodic
modulo, or native point classifier is used as evidence.

All endpoint and pairwise segment-intersection U coordinates are slab events.
Inside an open slab the active nonvertical lines have fixed vertical order.
Crossing each group from bottom to top changes winding by its signed U
direction times multiplicity. Keep the closed trapezoids between consecutive
groups precisely when the cumulative winding is nonzero. Require exterior
winding zero above the last group. Vertical edges belong to event lines; the
closure of adjacent nonzero slabs covers their relevant limiting points.
Overlaps are reduced first; intersections, retraces, holes, negative winding
and crossing vertices need no general-position assumption.

For a point off both traces, different membership in the two nonzero-winding
sets implies different winding numbers. Hence its residual winding is nonzero.
Taking closures shows that the symmetric material difference is contained in
the finite closed trapezoid cover. This is an overcover: residual winding may
also be nonzero where both references contain material. Overcoverage is safe.
Pure retraced traces with no nonzero neighboring winding create no material.

## Material witnesses and cancellation guard

For each residual cell K, independently certify a segment S_a in source
reference material and S_b in output reference material. The entire segment
must avoid every original line and every nonlinear subarc. For a spline subarc,
outward scalar coefficient bounds enclose its image in a convex rational box.
Only if this complete box avoids the query segment may the subarc be replaced
by its exact endpoint chord. The straight homotopy lies in that box and avoids
every point of the segment. Otherwise subdivide the parameter interval and
repeat, or report unavailable at the explicit work/depth guard.

The resulting exact polygon has the same winding at every point of S. Its
integer winding is evaluated with exact half-open ray crossings at the segment
midpoint. Trace avoidance makes it constant along S. Require nonzero winding;
a nonzero boundary multiplicity alone is insufficient. A point is an allowed
degenerate segment. Candidate normal offsets and diagonal point searches only
find possible witnesses; they are never proof without this certificate.

Distance to a closed convex segment is convex. Thus

    sup_{x in K} dist(x,S) <= max_{v a vertex of K} dist(v,S).

Each vertex-to-segment distance is computed using exact rational projection
and clamping, followed by outward square root. Taking the maximum for all
cells and both witnesses gives a two-way reference UV distance upper h. Cells
without witnesses remain unavailable. In particular an annihilated annulus or
an empty material set cannot be accepted solely from small boundary motion.
The finite search is sufficient only; failure does not prove different sets.

## Lift to three dimensions

Use the independently audited support displacement delta over both UV boxes.
Compute source-with-nominal-pose and output Lipschitz uppers L_a,L_b from
stored plane/cylinder derivative coefficients with outward arithmetic. The
Frobenius norm bounds the derivative operator norm; no perfect orthogonality
of rounded stored axes or pose coefficients is assumed.

    d_H(T(S_a(A)), S_b(B)) <= delta + max(L_a,L_b) * h.

Here h is in the mathematical Euclidean UV chart (cylinder U is radians and V
is millimeters); it is not a millimeter error. L converts this mixed chart
distance to millimeters. The final sum and product round outward. The bound
excludes native adoption, 3D trim/vertex representations, source recognition,
raw STEP translation and export/reimport.

## Native-reference cost: evidence and limitation

NotebookLM query `b37b8f8391bf` was followed by direct retrieval of the indexed
OCCT 7.2 manual source. The saved [source excerpt](research-p11g-sources/native-gap-indexed-excerpt.json)
describes a valid toleranced face with endpoint gaps and explicitly states:

> The vertices ... do not contain any information about the trajectories
> connecting the corresponding ends of the edges. Thus, the trajectories are
> undefined.

This supports keeping the virtual closure separate from native semantics. It
does not prove a quantitative Hausdorff theorem for our OCCT 7.9.1 faces. Pinned
7.9.1 headers BRepClass_FaceClassifier.hxx and BRepTopAdaptor_FClass2d.hxx expose
classification tolerance, gap-check tolerance and periodic recadrage options;
they provide no global material-distance enclosure.

The [generated query](research-p11g-sources/native-reference-cost-query.json)
overstates some implementation conclusions: its citation 7 is generic polygon
classification, not OCCT classifier implementation. Ray-direction-dependent
behavior and exact native ill-posedness on every toleranced face are therefore
not claimed as independently verified facts here. No retrieved source proves
native cost equals zero or a multiple of entity tolerance. No finite native
adoption cost is assigned without a precise material reference and proof.

The missing native link is substantive. The reference bound alone must not
replace /trim, /surface, /3d-trims, normalization material, or the whole-job
upper. Finishing this link requires an explicit canonical material/repair
contract and bounded construction/correspondence; it cannot be obtained by
renaming kernel tolerances or accepting sparse native classifications.

## Provenance

Winding additivity, local constancy and homotopy invariance come from Freire,
*Winding Number and Applications*, already indexed under
[prior research](research-p11g-exact-reference-cycles.md). The residual slab,
convex witness and lifted bound arguments above are project derivations.
The approved [execution slice](superpowers/plans/2026-11-17-step-tube-unbend-residual-reference-bounds.md)
retains all prior native metric objects, source geometry and tolerance policy.
Native API calls reuse compiled project examples and pinned installed headers.

## Next sufficient certificate for changed nonlinear normalization references

This is a proposed follow-on derivation, **not implemented or verified by method9**.
The27normalization failures need not be solved by a full nonlinear arrangement.
Complete copy lineage already gives candidate edge occurrences; first verify
their ordered orientations, ranges, all endpoint/connector restrictions and loop
coverage. If both curves share a complete parameter interval, the affine homotopy
between their exact UV evaluations joins them. Homotopies of the virtual closure
segments must also be included; omitting them would leave an open homotopy chain.

Outside the compact image of this complete closed-cycle homotopy, winding is
unchanged. Hence the symmetric difference of the two closed filled references is
contained in its closed image. A finite convex cover of that image can replace
the polygonal residual cells. Reuse independent source/output nonzero-winding
material witnesses for every cover cell and outward image Lipschitz arithmetic.
The same cancellation counterexample remains guarded by those actual witnesses.

Axis-aligned UV boxes over long oblique arcs can be much too loose. An oriented
parallelogram from bounded tangent/normal scalar projections of both restricted
positive rational splines could give a tighter convex cover. Subdivide complete
parameter intervals, including every knot and connector range, until the cover
has an adequate certified witness or reaches an explicit work limit. Candidate
directions and subdivisions remain search heuristics only; no finite convergence
rate or0.05mmacceptance is assumed. Ranges/bases that cannot be paired completely
must remain unavailable.

The6unstored cases require a separately labelled generated/exact-projection
reference and an independent full-curve lift residual. Do not weaken the existing
stored-only reader or reinterpret generated projections as stored source data.
Even a successful nonlinear/projection reference certificate would leave the
native adoption and raw STEP/source-recognition budget stages open.
