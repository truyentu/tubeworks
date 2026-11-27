# P11F closure/reference audit

Date: 2026-11-17. This slice supplies bounded diagnostic data, not a new
material-domain acceptance theorem. Comparator method: p11-representation-7.

## Evidence and decision

NotebookLM notebook `b9438774-8fa9-4a93-8d0b-99a18ee704db`, conversation
`10dc5f93-70e6-43b2-bb61-03156fe9ae0a`, query `9be2eb3f2575` was consulted first.
No indexed theorem establishing the required toleranced trimmed-material
correspondence was supplied. Uncited generated sufficiency claims are excluded.

The existing exact-dyadic survey shows genuinely different stored ranges/bases
in all 26 unresolved cut comparisons: small gaps/overlaps, split line coverage,
or changed line coefficients. A small endpoint gap alone does not establish
two-way material identity. It cannot exclude changed winding, a lost hole,
self-intersection, a different periodic lift, or a different interior region.

Chosen next step: audit stored pcurve endpoints in native topological order and
measure each virtual closure connector and endpoint-to-shared-vertex residual.
Do not insert connectors, rewrite pcurves, change tolerance or promote /trim.
A general repair/common-material proof remains a separate obligation.

## Pinned APIs

The Macad release headers under `debug_output/environment/official-sources/`
and OCCT 7.9.1 headers under `external/occt791-fixture-tool/occt_vc14-64/inc/`
were checked for BRepTools_WireExplorer, TopExp.FirstVertex/LastVertex and
BRep_Tool.CurveOnSurface. Existing PartitionVerifier supplies a working native
wire traversal example. WireExplorer explicitly warns that bad orientation,
branching or INTERNAL/EXTERNAL edges can produce incomplete traversal.

The audit therefore compares every explored edge against exactly one unused
oriented direct child occurrence, verifies full coverage, checks both native
endpoint occurrences, and requires the outgoing/incoming vertices to be the
same TShape/location at every connection. Periodic seam occurrences are retained.
Raw exact-invalid faces can still supply endpoint diagnostics; their invalidity
is recorded separately and the result establishes no native material semantics.

## Mathematics

Each stored binary64 line endpoint is evaluated as an exact dyadic
`origin + direction * parameter` before outward interval conversion. Supported
conics and positive rational spline endpoints use existing outward scalar
evaluators, with wrapper/natural-range guards. Continued/periodic spline
endpoints and unsupported placements/representations remain unavailable.

For endpoint UV enclosures P and Q, let du and dv bound the absolute coordinate
differences without modulo reduction. The affine UV segment joining the actual
endpoints has a continuous lifted length upper bound:

- Plane: `|X| du + |Y| dv`.
- Cylinder: `R (|X| + |Y|) du + |Z| dv`.
- Torus: `(R+r)(|X|+|Y|) du + r(|X|+|Y|+|Z|) dv`.

These follow by differentiating the analytic surface parameterization, using
`|sin|, |cos| <= 1`, then the triangle inequality and integrating over [0,1].
Stored direction coefficients are treated as real inputs; their norms are
bounded instead of assuming perfect orthonormality. All arithmetic is outward.

Endpoint images use independent interval lifts. The maximum of their distances
to the common stored vertex is a separate upper bound. It is not a full-curve
residual, a change in material, or a repair displacement. Native entity tolerance
is never substituted for a measured residual. Parameter units are explicit:
plane mm/mm, cylinder rad/mm, torus rad/rad.

## Diagnostic STEP findings

The native filename BREP reader failed at the Unicode evidence path and succeeded
on a byte-identical, SHA-bound ASCII-path snapshot. The original artifact is
retained. STEP transfer changes the isolated payload serialization: observed
changes are recorded and compared independently; the hash-bound evidence shape
and files remain unchanged. A deep geometry copy isolates transfer from them.

The AP203 diagnostic raw re-import is standard-valid but exact-invalid. No
normalization is silently applied. Matching native volume, bounds, surface counts
or loop counts are observations and do not prove continuous feature preservation
or satisfy P12. See the diagnostic sidecar and verification report for the actual
file hashes, failed face indices and quantitative observations.

## Required next proof

Define the regularized closed material reference for each toleranced wire,
including holes and unreduced periodic chart cuts. Establish a common-material
witness, orientation/winding and non-crossing/collar conditions, then bound its
displacement on both sides and include any repair/reference cost. Closure data
alone supplies none of those implications. After that, close normalization,
source section/carrier/datum and composed error obligations before P12 acceptance.
