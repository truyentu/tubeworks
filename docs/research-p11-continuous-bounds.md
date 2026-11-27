# P11 research: representation bounds, 2026-11-16

Stack: Macad4.4.2193 / OCCT7.9.1. No dependency change.

NotebookLM `b9438774-8fa9-4a93-8d0b-99a18ee704db`, conversation
`10dc5f93-70e6-43b2-bb61-03156fe9ae0a`, was queried first. It reports only
OCCT7.2 references, no source-backed continuous trimmed-surface bound. Its answer
has no citations. Its assertion that equal rational weights require an additional
denominator factor is unnecessarily weak: normalized positive rational basis
functions already sum to one. Its implementation claims about extrema are not
used as evidence.

Official V7_9_1 files retrieved into `debug_output/environment/official-sources/`:

- [Geom_BezierSurface.cxx](https://github.com/Open-Cascade-SAS/OCCT/blob/V7_9_1/src/Geom/Geom_BezierSurface.cxx)
- [Geom_CylindricalSurface.cxx](https://github.com/Open-Cascade-SAS/OCCT/blob/V7_9_1/src/Geom/Geom_CylindricalSurface.cxx)
- [BRepExtrema_DistShapeShape.hxx](https://github.com/Open-Cascade-SAS/OCCT/blob/V7_9_1/src/BRepExtrema/BRepExtrema_DistShapeShape.hxx)
- Existing `Geom_BSplineSurface.cxx`, `Geom_BSplineSurface_1.cxx` and release
  `Macad-release-Geom.h`, `Macad-release-Geom2d.h`, `Macad-release-BRep.h`.

The official extrema header describes **minimum** distance, with deflection
selecting extreme solutions near the minimum. It does not provide an outward
rounded Hausdorff interval. Its results remain observations. An attempted external
university URL returned404 and is not cited as research evidence.

## Derived method (proof, not a claim of an OCCT certificate)

Treat finite stored binary64 coefficients as exact reals. All subsequent bound
arithmetic rounds outward using adjacent binary64 values, including sqrt. Fail
closed on nonfinite arithmetic, zero denominators and unsupported representations.
The source-to-straight affine map is evaluated with intervals from the stored
frame coefficients; no native inverse/copy numerical result is declared exact.

For identical degrees, knot vectors/multiplicities, positive weights and bounded
parameter domain inside the nonperiodic natural spline domain, write
`S = sum R_ij P_ij`, where `R_ij >= 0` and `sum R_ij = 1`. If the second surface
has those same basis functions, then

`|T(S)-Q| <= max_ij |T(P_ij)-Q_ij|`.

This is a bound on **parameter-matched displacement**; it bounds Hausdorff distance
in both directions only when both faces have the same UV trim domain. Equal face
counts, surface coefficients or UV boxes alone do not establish this. Require
one-to-one oriented loops and pcurves, exact coefficient/range equality, matching
outer-wire identity and actual face validity. Ambiguous, split, reparameterized,
periodic or differently weighted representations remain Unverified.

For analytic planes/cylinders use their explicit origin/axis coefficients. A
triangle inequality bounds coefficient differences over a conservative finite UV
box enclosed from all pcurves. Cylinder sin/cos magnitudes are at most1; no call
to a floating-point trig function is needed for that upper bound. Bezier and
positive nonperiodic spline curves use the same control-net theorem. Enclose
line pcurves over their full finite parameter interval, conics over their entire
bounded locus, splines over their positive control net. Do not use AddOptimal,
native UV sample extrema or BREP decimal signatures as proofs.

A lower bound can come from a proven source point and separation from the
target's entire infinite plane, since the trimmed target is a subset of it.
Interval de Casteljau evaluation at dyadic parameters of a rectangular Bezier face
provides such points without a native distance solver. This catches the degree8
0.06mm bump at(1/8,1/8), even when the provisional probes miss it. A parameter
displacement lower bound alone would **not** be a Hausdorff lower bound.

No general trim reparameterization/subdivision solver is claimed. A finite bound
may be loose; intervals straddling0.05mm stay Unverified. The representation
metrics do not prove centerline recognition, CutEnvelope extrema, arc-length or
frame transport error. Those mandatory uncertainties must remain visible in the
job report, and prevent a job/STEP accuracy certificate until resolved.

## Continuation refinement after native fixture evidence

The supplied exact-valid processing face47 has a pcurve/control enclosure reaching
U=-7.305265516005051e-13 although its natural domain starts at0. Rejecting every
such continuation leaves three supplied wall bounds unresolved. No trim clamp or
native conversion is used. Additional official V7_9_1 sources were retrieved:
`BSplCLib.cxx`, `BSplCLib_1.cxx`, `BSplSLib.cxx`, `BSplSLib_Cache.cxx` (same
upstream `/src/<package>/<file>` URL pattern). `LocateParameter` selects the first
or last valid span without clamping NewU for nonperiodic data. `PrepareEval` /
`HomogeneousD0` evaluate that span polynomial and its rational denominator.

For clamped nonperiodic end knots, evaluate the first/last span's B-spline basis
using outward interval Cox/de Boor basis recurrence over the **entire exterior
parameter interval**. Inside the natural domain, sum|N|=1. Let A_U,A_V bound each
axis's absolute basis sum, and A=A_U*A_V. Tensor basis sums to1, so its total
negative mass is at most(A-1)/2. With minimum/maximum positive equal weights m,M:

`W >= m - (M-m)*(A-1)/2 = W_lower`.

If W_lower>0, the full matched displacement is at most
`delta * M * A / W_lower`, where delta bounds every transformed pole difference.
Otherwise return Unverified. This also bounds the nonrational polynomial case.
Degree is limited to1..25, explicit flat knots are checked against pole count and
natural domain, and unclamped/periodic continuation remains unsupported. There is
no adaptive termination claim: finite-degree interval evaluation either supplies
a finite conservative bound or returns an explicit uncertainty.

Independent oracles include quadratic Bernstein at u=2: basis(1,-4,4), A=9; the
polynomial with only last coefficient0.02 reaches0.08 (outside its control hull).
For linear rational weights(1,2) at u=-1 the denominator1+u vanishes; no finite
bound is issued. The supplied continuation case has its own RED/GREEN fixture.

Generated planar pcurves are not assumed exact. Simple planar line projections
are checked by exact dyadic BigInteger coefficient arithmetic against the stored
3Dcurve and plane coefficients. Other unaudited generated projections remain
Unverified. Stored endpoint vertices are compared separately from their3Dcurves:
native topology tolerances may allow a vertex point displaced0.002mm even when
the corresponding curves and support are unchanged.
