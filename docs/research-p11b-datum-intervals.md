# P11B datum arithmetic research and derivation

NotebookLM was queried first using notebook
`b9438774-8fa9-4a93-8d0b-99a18ee704db`, conversation
`10dc5f93-70e6-43b2-bb61-03156fe9ae0a`. It supplies no citations or indexed-source
references for a rigorous interval station/frame pipeline and reports only older
OCCT documentation. Its unsourced native implementation claims are not used.
The implementation below is an explicit elementary real-arithmetic derivation,
checked by independent numerical/geometry fixtures, rather than an OCCT accuracy
guarantee. No new native API or dependency is required.

## Conditional reference

Given the exact reals represented by stored CarrierChain values and terminal
markers, line length is norm(end-start); arc length is CLR*abs(stored sweep).
Sum these lengths with outward intervals. Compare each stored start/end station
and each per-segment stored length with this independent reconstruction. Do not
take DatumSegment.LengthMm as the reference, since that could repeat the same bug.

Likewise construct the initial frame from selected inward tangent, normalized
using interval norms, and the documented Z-projection/X-fallback reference. Branch
selection is valid only if the interval is wholly on one side of1e-6; otherwise
return Unverified. Propagate the frame through bends with Rodrigues rotation:

`R_k(v)=v*cos(a)+(k cross v)*sin(a)+k*(k dot v)*(1-cos(a))`, normalized axis k.

This reconstruction does not call Frame.Initial/AroundArc, GeometryMath.BendLength,
StationedTransform or Math.Sin/Cos. Native constructor/validator cannot therefore
share those implementation errors. Each calculated source-to-straight pose can
be compared against the independent frame/station intervals.

## Trig bound

For |x|<=8, evaluate sin through degree81 and cos through degree80 using outward
interval arithmetic. Taylor's theorem, extending the polynomials with their zero
coefficient at degree82/81 respectively, gives remainder bounds

`|R_sin| <= B^83/83!`, `|R_cos| <= B^82/82!`, B=max(abs(interval endpoints)).

All real derivatives of sine/cosine have magnitude<=1. Remainder calculation is
also rounded outward. The polynomial is evaluated on the complete input interval;
there is no implicit sample-to-continuum inference or machine trig assumption.
Intersect results with[-1,1], a known mathematical range. Fixed degree and input
limit give finite work; loose enclosures remain Unverified. No rounding allowance
is added to the0.05mm acceptance threshold.

## Turning frame bounds into displacement

For a radial circle of reference radius r and paired angular parameter u,
`delta(u)=r*(deltaR*cos(u)+deltaS*sin(u))` and its uniform norm is bounded above
by `r*(norm(deltaR)+norm(deltaS))`. Testing u=0 and pi/2 gives a lower bound on
the **parameter-corresponded clocking displacement**, not on Hausdorff distance
between circles (a rotated circle can be the same set).

For source points within a separately declared ball |p-o|<=rho, pose displacement
is bounded by origin error + station error + rho times the sum of axis errors.
An OD/length-derived ball is conditional on carrier/section scope, which must
remain an explicit required uncertainty. Do not report it as an unconditional
bound on arbitrary cut features extending outside that scope.

This arithmetic layer does not establish that STEP recognition, arc sweep,
terminal extrema, units/translation or raw-import normalization are exact.
CarrierReference and the other unresolved required metrics continue to prevent
whole-job certification. Independent fixed-coordinate nonplanar A/B markers,
station perturbations and frame-reset mutations check that these limits are not
silently bypassed.
