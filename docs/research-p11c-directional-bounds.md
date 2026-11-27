# P11C directional enclosure derivations

These are narrow independently derived inequalities, not the unsupported
NotebookLM homotopy claims. They apply to the represented pre-export B-rep and
stored source-axis coefficients; source translation/recognition remain separate.

## Scalar curves

For f(t)=o+a*cos(t)+b*sin(t), |f''(t)| <= |a|+|b|. An interval Taylor expansion
at a stored midpoint c encloses a whole parameter interval using f(c), f'(c) and
(|a|+|b|)*(t-c)^2/2. The existing outward trig Taylor series encloses point values.
Intersect with the global [-1,1] sine/cosine bound. Subdivide at shared stored
midpoints; every leaf is retained. Finite work budgets can make the union loose
but cannot remove an unsupported part of the parameter range.

For a clamped C0 positive rational B-spline, evaluate the Cox-de Boor span basis
with outward arithmetic. On each natural span intersect basis bounds with [0,1]
and the denominator with [minWeight,maxWeight]. Signed continuation uses the
existing denominator/factor proof. Interval numerator/denominator evaluation
encloses every parameter, while evaluation at a point gives an actual curve
witness. Split at every intersecting knot and then at stored midpoints. A budget
exhaustion returns the complete remaining hull, never a sample maximum.

For one clamped span, restrict the homogeneous Bernstein control net by interval
de Casteljau/blossoming: restricted pole j uses degree-j copies of the first
normalized parameter and j copies of the last. Its positive restricted weights
give a rational control hull over exactly that subinterval. This avoids global
parameter dependency without native reparameterization. For multiple spans,
center the numerator on an active pole of each span; partition of unity makes
this algebraically exact. Inactive distant poles do not inflate the interval.

Nested UV/surface enclosures use one complete interval pass. Repeatedly refining
an interval-valued coefficient family cannot remove the coefficient uncertainty.
The outer boundary priority queue refines the largest remaining extremum gap
across every edge, while retaining every pending cell on budget exhaustion.
The 0.001mm refinement goal controls work/tightness; acceptance remains 0.05mm.

## Tensor support enclosure

For fixed transverse parameter, enclose every row rational curve. On the other
natural axis their values are combined with positive weights, so their hull is a
surface enclosure. If corresponding row weights share exactly the same pattern,
the row denominator cancels: the transverse expression is a polynomial spline
of interval-valued row functions. Its artificial point witnesses are discarded;
those values do not establish membership in an arbitrary trimmed face.

Nonseparable continued weights require a uniform positive row-denominator bound.
If A bounds the absolute basis mass, row weights lie within
[wMin-(wMax-wMin)*(A-1)/2, wMax+(wMax-wMin)*(A-1)/2]. Apply the existing signed
continuation inequality on the other axis only after proving positivity.

## Directional extrema on planar and single-span ruled faces

A linear functional on a compact planar material domain attains its extrema on
the boundary (if constant, the same value is attained there). This does not
require the trimmed domain to equal a rectangle or to lack holes.

Likewise, restrict a tensor rational surface to a fixed u when its v basis is
one clamped degree-1 span with two poles. A scalar projection has form
(a(u)+b(u)*v)/(c(u)+d(u)*v). With a strictly positive denominator its derivative
in v has constant sign or is zero. On every nonempty cross-section of the
bounded trimmed material, its extrema therefore occur at boundary endpoints, or
the same value is attained there. The transposed case follows identically.
Multiple piecewise-linear spans are excluded: an internal crease can be an
interior extremum. Natural UV containment and positive weights are required.

For an audited stored pcurve, enclose its entire parameter subinterval in UV and
then evaluate the surface over that box. Subdivision covers the entire trim
boundary. An interval evaluation at a pcurve parameter point gives an actual
surface-boundary witness. No unfiltered surface-grid witness is used. All loops
are covered, including holes; a loose bound remains Unverified.

## Generated planar projections: extrema versus material correspondence

The pinned wrapper documentation for BRep_Tool.CurveOnPlane states that it builds
the planar pcurve by projecting the 3D edge on the plane:
debug_output/environment/official-sources/Macad-release-BRep.h, CurveOnPlane.
CurveOnSurface can generate rather than store planar pcurves.

If the returned plane lift L(t) and the 3D curve C(t) have a proven residual e,
then the distance of C(t) to the affine plane is at most e. Its exact orthogonal
projection also differs from C(t) by at most e. Thus both the returned lift and
the exact projection have scalar values within ||direction||*e of C(t)'s scalar
enclosure. Taking their hull covers either interpretation of a generated planar
boundary. The planar extremum-on-boundary result then supplies a conservative
directional enclosure. This is insufficient to match two material interiors,
preserve holes or prove domain equivalence: FaceTrims.Match must still require
an exact projection audit. A finite residual never sets ProjectionAudited.

The theorem bounds extrema of the actual bounded planar face under these stated
boundary representations. It does not certify raw STEP translation, source
topology semantics, normal/axis recognition or a composed manufacturing error.
