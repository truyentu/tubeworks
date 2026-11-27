# P11I planar AcceptedRepair construction

Date: 2026-11-18, Asia/Bangkok. Contract approved in [DECISIONS](DECISIONS.md).
Implementation scope: an independently owned planar polygon face, not a repaired
tube solid or a complete source-to-STEP certificate.

## Declared reference and construction

The accepted source material is the closed nonzero-winding set of all oriented
affine pcurve restrictions, with an exact straight connector from every end to
the next start. Generated planar pcurves are explicitly counted and require an
independent continuous 3D lift bound. The report retains the exact rational
polygon coordinates, material points and one void point for every hole.

Only identity-placed planes, finite line pcurves/3D curves and complete shared
native vertex cycles are supported. Each neighboring end/start pair is replaced
by their exact rational midpoint, rounded toward the lower binary64 enclosure
endpoint. This rounding is part of the actual bounded construction. Adjacent
degree-1 nonrational Bezier pcurves use identical binary64 corners and independent
3D Bezier curves with shared native vertices. The plane is copied independently;
using a new face with the original mutable plane handle was a real ownership bug
and has a retained RED/GREEN regression.

The candidate is read back before acceptance: support coefficients/placement,
loop roles, occurrence order, Bezier degrees/poles/weights/ranges, edge orientation,
native vertex identity and coordinates, stored pcurves and exact UV closure must
match construction. Native exact consistency is an additional gate. No source
geometry or source tolerance is changed. A failed construction disposes its
private candidate and has no accepted cost.

The candidate's zero closed-material identity is relative to this explicitly
defined simple pcurve/winding region. It does not assert that a native classifier
implements exact winding, nor that its toleranced 3D curves and vertices coincide
exactly with their support lifts. Those representation residuals are bounded
separately. The original raw-native material adoption remains unknown.

## Filled-set and feature bound

Every polygon must have a nonzero signed area, correct outer/hole orientation and
no repeated, folding, crossing or touching nonincident edges. There is exactly
one outer loop. Holes must be strictly contained, disjoint and unnested. Exact
rational predicates establish these conditions without an epsilon. Each domain
has a material witness; each hole has an interior point with full-domain winding
zero and hole winding minus one. An orientation reversal is applied to all loops
together only when normalizing a reversed source outer traversal.

For the two validated polygon domains, subtract their oriented boundary currents
and reduce collinear overlaps exactly. The existing slab arrangement covers the
closure of every region where source and candidate winding differ. Because each
validated domain has winding zero or one, this is a complete cover of their
symmetric difference. Its cells are convex trapezoids, possibly degenerate at an
end. Points in shared material already have distance zero to both domains.

For each difference cell C, find a segment S in source material and T in candidate
material. Acceptance tests the entire segment against every domain boundary and
evaluates exact winding; two material endpoints alone are insufficient. Distance
to a fixed convex segment is a convex function, so its maximum over C is bounded
by the maximum at the cell vertices. Outward square-root arithmetic encloses
each vertex-to-segment distance. Taking the maximum over both sides and every
cell bounds the two-way Hausdorff distance between the filled domains.

Equal loop counts alone could conceal a small hole moving far. Therefore repeat
the filled-set comparison independently for every corresponding hole as a filled
void polygon. Its bound participates in the local maximum. A lost hole, cancelling
annulus, crossing loop or changed occurrence set cannot receive a finite cost.
The native builder/readback retains the corresponding loop and edge occurrences;
this is geometric correspondence under the stated contract, not recovered CAD
feature history or persistent STEP feature IDs.

An outward Frobenius bound for the original plane's two chart axes maps UV
distance to millimetres. Complete affine 3D source/candidate curve residuals are
bounded by their paired endpoint residuals. Every source native vertex is checked
independently, and both candidate endpoints must equal their actual native
vertices. Source and candidate projection-lift residuals remain separate fields.
The local accepted cost is the maximum of these simultaneous representation
obligations. It is capped at 0.005 mm; this cap is not an allocation of the full
0.05 mm job budget to each sequential stage.

Exact work, occurrence, polygon, atom, cell and witness guards return unavailable.
Witness-search heuristics affect tightness/availability only; every accepted
segment still satisfies the complete exact membership predicate.

## Exact native binding

The legacy text BRep fingerprint remains unchanged for comparison with earlier
pipeline evidence. It is insufficient by itself for this local proof: native
vertex coordinates and edge ranges can lose digits in the text writer. A retained
one-ULP regression demonstrates an unchanged text SHA after an actual mutation.

`NativeRepairBinding` additionally writes an explicit binary64 snapshot of every
datum used by the affine planar construction: support frame, face/edge/vertex
tolerances, oriented occurrences, stored/generated projection status, pcurve and
3D line/Bezier coefficients, restriction ranges and actual endpoint coordinates.
The topology dump SHA is part of that snapshot. Both exact hashes are rechecked
on proof reuse and the accepted/candidate reference identities include them.
Full binding bytes and roundtrip-precision native vertices are retained in the
report. The independent Python reader decodes those bytes, checks their SHA and
cross-checks candidate curve coefficients against the separate BRep artifact.
It never treats rounded vertex text as exact native coordinate data.

## Budget and evidence limits

`RepairBudgetLedger` rechecks the actual source-file identity and both current
native fingerprints before using the local repair cost. It composes the existing
outward recurrence `eNext <= L * ePrevious + delta` with explicit reference links
and stage roles. Pre-export has four stages; AP203 has a separate fifth stage.
Missing costs, maps, a foreign reference or a disposed/mutated candidate keep the
relevant path unavailable. Two sequential 0.03 mm costs exceed 0.05 mm.

Caller-supplied numerical STEP/carrier/assembly stages are labelled conditional
fixtures. Even a finite five-stage fixture is not evidence of an actual domain,
Lipschitz certificate, translator operation or complete tube coverage. The report
always retains `ActualWholeJobUpperMm=null`, original-native adoption null and
`GeometryCertified=false`. Actual source/carrier/datum/assembly coverage and P12
remain necessary before any product certificate.

The opt-in slice does not change `ImportForProcessing`, normalization, the default
worker path, net481 IPC contracts, the comparator method or the existing straight
diagnostic STEP. Verification saves actual source/candidate BRep bytes bound to
the reports. A separate Python Fraction readback checks candidate coefficients,
edge/vertex incidence, exact closure, material/void winding witnesses, affine
trace correspondence and outward distance/composition arithmetic. This does not
replace review of the complete residual-cover algorithm.
