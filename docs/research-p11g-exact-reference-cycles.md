# P11G: exact equality of virtual closed winding references

Date: 2026-11-17. This is a sufficient reference-domain proof, not a native
material, repair, STEP round-trip or whole-job error certificate.

## Sources and provenance

- Alexandre Freire, *Winding Number and Applications*, University of Tennessee:
  https://web.math.utk.edu/~freire/teaching/m462s20/WindingNumber.pdf . Its winding
  integral and local constancy provide the mathematical premises. Indexed text:
  [winding-number-indexed.txt](research-p11g-sources/winding-number-indexed.txt).
- OCCT, *Modeling Data*:
  https://dev.opencascade.org/doc/overview/html/occt_user_guides__modeling_data.html .
  This describes curves/surfaces, pcurves, topology, orientation and tolerance.
  Indexed text: [occt-modeling-data-indexed.txt](research-p11g-sources/occt-modeling-data-indexed.txt).
  The live manual reports8.0.1; runtime is pinned7.9.1/Macad4.4.2193. Native API
  use is checked against installed headers and executable fixtures, not inferred
  to be version-identical from that web page.
- NotebookLM notebook `b9438774-8fa9-4a93-8d0b-99a18ee704db`, conversation
  `10dc5f93-70e6-43b2-bb61-03156fe9ae0a`; queries `7db2b28355c3`, `c3d6c858c7b4`.
  Research task `72769f12-45e0-455c-a50b-ba86af04459b`. Imported source IDs:
  Freire `cb3ad97c-ad0e-4d42-abc7-687e87283010`, OCCT
  `9f1513ed-f22f-46e6-b88a-e57e4bd6d1be`.

The following cycle proof is a project derivation from these premises. No
primary source found in this research proves that OCCT's toleranced classifier
adopts this virtual reference, or provides a quantitative native adoption cost.
NotebookLM's generated reasoning is not treated as such a theorem.

## Why boundary nearness alone is insufficient

Consider an annulus with outer radius1 and inner radius1-e, traversed in opposite
directions. Moving the inner loop out by e makes both loops coincide. Their
winding contributions cancel and the nonzero-winding material disappears.
Both boundary traces moved by at most e. Adding the same remote disk to both
models gives a nonempty counterexample: the annulus-to-disk distance can be
arbitrarily larger than e. A boundary-nearness estimate or a homotopy confined
to a narrow strip therefore does not by itself prove a filled-set Hausdorff
bound. An earlier NotebookLM generated answer omitted this cancellation case
and was rejected. We make no general perturbation theorem claim here.

## Explicit reference contract

For every actual oriented native wire, traverse all edge occurrences with the
face-aware WireExplorer. Require a unique complete occurrence inventory, an
unambiguous stored pcurve for each occurrence, finite positive parameter ranges,
and identical shared topological vertices between successive occurrences.
Degenerate/ambiguous/incomplete occurrences fail closed. Support placements
must be identity; source-to-straight pose is handled separately in the3Dbound.

Each pcurve restriction is traversed according to the effective edge orientation.
Append an **exact virtual straight segment** from its outgoing UV endpoint to
the next incoming endpoint, including last-to-first. Native geometry is neither
connected nor repaired. The reference material is the closure of the set off
the finite curve traces where the sum of the oriented loops' winding numbers is
nonzero. This is an explicit mathematical convention. In particular it is not
asserted to be OCCT's material classification for a toleranced or invalid BREP.

## Exact arithmetic and endpoints

Finite binary64 coefficients are converted to reduced rational numbers without
rounding. Lines use origin+direction*t. Positive-weight clamped rational
Bezier/B-splines use homogeneous deBoor with exact rational knot differences.
Bezier knots are the exact clamped0/1 sequence. Endpoint evaluation rejects
periodicity, unsupported curves, nonclamped/discontinuous knots, out-of-domain
parameters and wrappers, nonfinite poles anywhere on the complete curve, and
nonpositive/nonfinite weights. Degree<=25, poles<=4096, recursion<=16 and
pre-reduction integer size<=16384bits bound work; exceeding a guard is unavailable.

Outward binary64 conversion uses only an initial floating estimate; each final
endpoint is certified by exact rational comparison. Unenclosable values reject.
No native curve Value(), sampling, coefficient epsilon, decimal rounding or
modulo reduction establishes any equality.

## Equality criterion and proof

Match loops by outer/inner role and loop orientation, requiring exactly one
counterpart and full coverage. For each pair form the signed difference cycle.

1. Group nonlinear restrictions only when their entire stored parameter bases
   are identical. Sort their exact stored interval endpoints. On every interval
   cell require the sum of traversal direction times difference sign to be zero.
   This makes every corresponding nonlinear path integral cancel, including
   split restrictions and retraces.
2. Put all line restrictions and virtual connectors into exact collinear-support
   groups, using rational cross products. Choose U as coordinate unless vertical,
   then V. Sort exact rational endpoint coordinates. Require zero signed coverage
   on every positive interval cell. This cancels every linear path integral;
   endpoint extensions followed by reverse connectors are handled without a gap
   tolerance. Different supports/slivers/uncancelled traversals do not pass.

For a point z outside the finite union of both curve traces, the winding integral
is the integral of the usual winding1-form, divided by2pi. Additivity of path
integration and the two cancellations above give winding(Ca,z)=winding(Cb,z).
Supported paths are finite, continuous and piecewise smooth: positive rational
splines have no denominator poles on the guarded natural domain. Their finite
traces have empty interior. Winding is locally constant off each trace, so equality
off their union implies equality of the closures of the nonzero-winding sets.
Per-loop equality implies equality after summing outer and inner contributions.
Matching loops separately prevents an accidental cross-hole correspondence.

This is sufficient, not complete: two differently represented nonlinear curves
may enclose the same domain and still be reported unavailable. An identical
nonlinear basis is never replaced with a sampled or approximate correspondence.
The comparison has an additional1048576charged-work limit. An empty nonlinear
self-identity group rejects immediately rather than retrying to the work limit.

## Mapping the reference to3D

After exact common UV-domain identity, bound

`sup(q in box) |T(Sa(q))-Sb(q)|`

using the existing outward analytic/control-net support bound on the hull of
both UV enclosures. That hull also contains every straight virtual connector
and every bounded filled reference region. Continuous pointwise pairing on the
common reference domain proves a two-way image-set distance bound. A translated
support therefore retains its displacement even with identical UV cycles.
Unsupported support/pose arithmetic leaves this separate3Dbound unavailable.

`TrimReferenceDomain/reference-uv` reports only exact identity (upper0); it is not
a numerical distance between different UV charts. `reference-surface` reports
the mapped bound in millimeters. `TrimReferenceCost/reference-native-cost`
remains null for every pair. Mandatory native `/trim`, `/surface`, `/3d-trims`,
source-reference obligations and the composed whole-job gate are unchanged.

## Observed supplied-file scope

The initial read-only probe proves8/26cut reference pairs: six all-line assembly
pairs and the assembly/source pair for piece6/final39. The other18fail nonzero
exact linear cycle coverage. No33normalization reference pairs pass:27have
unmatched nonlinear bases/coverage and6lack the required stored pcurves. Failure
of this sufficient matcher does not prove that filled reference sets differ. Final
verification must reproduce these counts, bind fingerprints/hashes, and preserve
all26cut/33normalization **native** obligations. The final evidence collector,
not this preliminary observation, is authoritative for the tested checkpoint.

Interim full-run native report readback also shows14/26reference proofs for cut
B/90 and8/28for original A/0, with identical prior mandatory and closure metrics.
These configurations are not additive. Exact cycle equality is sufficient and
representation dependent: rounded/native reconstruction can produce unequal
stored cycles in one configuration and exactly equal ones in another. Final
collector checks retain each configuration's own counts and native obligations.

Next theoretical work is a bounded comparison for nonidentical closed reference
cycles with essential-boundary/cancellation guards, followed by explicit native
reference adoption and source/section/carrier/datum/composed error budgets.

## Follow-up: a conditional perturbed-cycle lemma (not implemented)

NotebookLM query `505755ab8b51`, same conversation and two sources, was queried
while final tests ran. Its raw generated answer/cited excerpts are preserved in
[conditional-homotopy-query.json](research-p11g-sources/conditional-homotopy-query.json).
The argument below is a project deduction; Freire supplies homotopy invariance,
not an OCCT material theorem or this executable certificate.

Let Ca,Cb be finite piecewise-smooth closed cycles on the same finite disjoint
union T of parameter circles. Let A,B be closures of their off-trace nonzero
winding sets. Suppose a continuous complete matching parameterization proves
`sup(t in T) ||Ca(t)-Cb(t)|| <= d`, and explicitly certify both
`trace(Ca) subset A` and `trace(Cb) subset B`. Then `Hausdorff(A,B) <= d`:

- If x in A outside B lies on trace(Ca), its matched Cb point is in B and is
  within d by the pointwise bound.
- Otherwise x is off both traces: trace(Cb) is contained in B. Local constancy
  implies winding(Ca,x) is nonzero, while winding(Cb,x)=0. Straight homotopy
  `(1-u)Ca(t)+uCb(t)` must hit x by homotopy invariance about x. Its matched Cb
  endpoint is in B and within d of x. Reverse A,B for the other directed distance.
- This also covers closure points: off a compact trace local constancy applies,
  and on a trace the direct argument applies. Multi-loop winding sums behave
  identically. Nonempty T and the two trace hypotheses exclude empty A or B;
  empty T permits A=B=empty with zero distance by explicit convention.

This conditional lemma removes the earlier annulus counterexample because its
collapsed trace is not contained in the empty filled set. It requires **pointwise
continuous matching of entire cycles**, not just boundary Hausdorff nearness.
The trace condition is also not supplied by native validity, vertex tolerance,
small gap connectors, midpoint classification or sparse winding samples.

A possible sufficient executable trace certificate is a complete certified
planar arrangement: split all intersections/overlaps, determine winding in every
adjacent cell, and show that every surviving arc and vertex is in the closure of
at least one nonzero-winding cell. Exact zero-current retraces may be removed
only with a proved winding-preserving reduction first. Nonlinear intersections,
overlap, tangencies, vertex neighborhoods and finite coverage/work guards remain
implementation obligations; no such arrangement certificate exists in this slice.

Use a fixed unreduced Euclidean chart, or a fixed invertible linear metric
scaling with certified coefficients. A short periodic geodesic distance does
not prove a short straight homotopy in the stored UV chart. The generated
answer's cylindrical example violates the planar pointwise hypothesis; it is
not a counterexample to the conditional lemma. No rounded2pi shift is authorized.
Its citation[5] attached to an interval is an irrelevant citation artifact, and
its suggested nonzero winding jump is a stronger sufficient check in appropriate
regular arrangement cells, not a necessary reformulation of trace-subset-material.

Mapping a future UV Hausdorff bound to3D would additionally require a certified
Lipschitz bound on the relevant support chart and a separate support-displacement
term. Native-reference adoption remains separate even if those reference bounds
eventually pass. None of this follow-up changes method8metrics or proof counts.
