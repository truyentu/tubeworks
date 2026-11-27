# Geometry validation method — P11, 2026-11-16

Current comparator: **p11-representation-10**. Earlier sections retain their
historical methods/counts. P11H now bounds all33 cut-input normalization closed
references, including nonlinear and separately generated planar references.
Complete curve/connector homotopy cells need independent full material-segment
winding certificates. Restricted rational hulls, derivative-scaled chart distances
and outward support bounds give the reference-change upper. Native adoption and
all legacy mandatory/job metrics remain unchanged and unresolved where previously
unproved. The audit is experimental opt-in; default imports/current worker jobs
do not incur its runtime. See [verification](p11h-normalization-verification.md)
and [derivation](research-p11h-normalization-homotopy.md).

P11G residual-reference bounds add a separate `TrimReferenceBound` and local
`TrimReferenceBudget` path for each unmatched native trim pair. Exact cancellation
of nonlinear currents leaves a rational polygonal difference cover. Complete
source/output material-segment winding and trace-separation certificates bound
every cell; outward support/Lipschitz arithmetic maps the bound to 3D. Per-cell
exact vertices and witnesses are retained by the independent survey. This is a
closed-reference material bound only. Native /trim, /surface, /3d-trims and all
mandatory source/normalization/job obligations remain unchanged. Both native
adoption links stay null, and therefore local/full-job budget uppers stay null.
See [derivation](research-p11g-residual-reference-bounds.md) and
[review](p11g-residual-inline-review.md); final verification is recorded separately.

P10 now produces a diagnostic straight joined solid. P11 adds conservative
**pre-export representation metrics**, separately from P07A observations. Whole
jobs remain Unverified when any required metric is unresolved. No product STEP or end-to-end0.05mm certificate is available. A clearly
unverified AP203 diagnostic is available; raw exact validation fails on20faces.

## Reference and verdict contract

For each original straight/payload face P and its actual final face Q, evaluate
`T(P)` against Q directly, where T is the source-to-straight affine map defined by
the stored frame/station coefficients. This avoids claiming that a native inverse
transform is exact. Bounds include interval evaluation of that map. Its **datum
and transported-frame construction error** is a separate mandatory uncertainty.
Replacement walls are also compared before/after assembly; that alone does not
bound their ideal CLR*sweep station construction.

Every distance metric reports proven `[L,U]`, where upper may be null. L=0 is a
valid conservative lower bound when no separation witness is available. An
observed native distance is never inserted into L or U. With D the relevant true
maximum on the declared paired geometry, require `0<=L<=D<=U`:

- Verified: finite U<=0.05mm.
- Failed: L>0.05mm, or an independent mandatory topology/correspondence check fails.
- Unverified: missing bound or interval straddling the target.

All basic arithmetic and sqrt expand to adjacent binary64 values. Bounds assume
IEEE binary64 nearest arithmetic with preserved subnormals on the locked runtime;
the arithmetic oracle test checks the active runtime. Nonfinite arithmetic,
division through zero and unaudited representations return uncertainty. Rounding
allowances are included in each computed interval, not added to the acceptance
threshold. Entity tolerances and sewing tolerances are never a distance proof.

## Continuous face and boundary coverage

`BoundedFaceComparer` reads raw native coefficients, retaining their exact stored
binary64 values as real-number inputs. A currently unsupported nonidentity native
TopLoc placement returns Unverified; it is never flattened with unbounded native
arithmetic. Inputs must be actually exact-valid faces with corresponding occurrence
orientation. Actual wire membership, outer wire, loop orientation, every oriented
pcurve occurrence, coefficient, weight/knot and full parameter range must match.
Loop/edge permutations are allowed only with unique one-to-one matches. P11D also
permits exact restrictions of the same pcurve basis with complete oriented
interval coverage, as described below. Shifted, approximately reparameterized,
ambiguous or unsupported trims do not receive a face bound.
A lost required loop is a mandatory correspondence failure even with the same
face count. Reversing a loop or face cannot produce a false pass.

UV rectangles are **enclosures**, not assertions that all points are material.
They are enclosed from every bounded pcurve: finite line ranges, whole bounded
conics and positive spline control nets. Identical oriented UV loops on valid
paired faces establish the same trimmed domain, including holes. Both sets then
have corresponding points for every parameter in that domain; a uniform
parameter-matched displacement upper bounds both directed Hausdorff distances.
Each bounded3Dtrim curve and its stored endpoint vertices is also compared; face
support agreement cannot hide displaced vertex points or different edge data.

Generated planar pcurves are audited rather than assumed exact: supported line
and bounded-conic projection coefficients must equal the plane image of their
3Dcoefficients (including radius-scaled axes) under exact dyadic arithmetic.
Other unaudited generated pcurves remain unresolved for material correspondence.
BREP serialization/fingerprints have finite decimal precision and are identity
diagnostics only; coefficient comparison uses direct native getters.

## Supported bounds and proof

Planes and cylinders use explicit origin/axis/radius coefficient differences and
the triangle inequality over the conservative UV enclosure. Cylinder sine/cosine
absolute values are bounded by1, so their upper bound needs no numerical trig
evaluation. Supported extrusions use a bounded basis curve plus their axial term.
3Dline/conic bounds use their coefficients over entire finite ranges or complete
bounded conics.

Equal positive rational spline bases require matching degrees, native rational
flags, pole dimensions, nonperiodicity, every knot/multiplicity and every weight.
On the natural domain, normalized basis functions R_i are nonnegative and sum to1.
Thus `|T(S)-Q|=|sum R_i*(T(P_i)-Q_i)|<=max_i|T(P_i)-Q_i|`. This theorem applies
over the whole matched trimmed domain; density of probes is irrelevant.

Small continuation outside clamped nonperiodic natural domains is **not clamped**.
Interval basis recurrence encloses the entire first/last polynomial-span
continuation. For A bounding the sum of absolute tensor basis functions and
m/M the min/max weights, `W_lower=m-(M-m)*(A-1)/2`. When W_lower>0, upper is
`delta*M*A/W_lower`. Otherwise uncertainty remains. Unclamped or periodic
continuation is unsupported. See [derivation and native source audit](research-p11-continuous-bounds.md).
Finite degree/complexity limits make this a bounded computation, without claiming
a general subdivision or trim-reparameterization solver.

For lower bounds, interval de Casteljau supplies points on a proven unit-rectangle
Bezier face, or exact line pcurve endpoints supply points on a plane boundary.
Separation from the target's entire infinite plane is a lower bound on distance
to its trimmed subset. The target plane is established analytically or by constant
Z throughout a positive spline net. A point-to-corresponding-point displacement
is **not** used as a Hausdorff lower bound. Dyadic witness parameters include1/8:
the degree8hidden0.06mm peak is rejected even though P07A probes miss it.

## Job aggregation and current limits

`GeometryVerifier` reads actual final faces through P10 ownership/history, compares
all original straight/payload faces with T(source), and compares all retained
pre-fuse faces with final faces. It independently checks one exact-valid connected
closed solid and the unchanged0.005mm working guard. Every required kind appears:
Topology, Correspondence, CutWalls, Boundary, Replacements, Stations, Section,
EndEnvelope, Clocking, DatumPose, CarrierReference, InputReference and ErrorBudget.
Missing/unresolved kinds prevent a whole-job Verified
verdict; one Failed metric dominates uncertainty. No RMS or volume agreement can
override a missing bound.

P11B independently bounds station and transported-frame **arithmetic relative to
stored carrier/terminal data**, using outward norm/normalization and finite Taylor
trig with analytic remainders. It never calls the datum constructor's frame/length
functions. Nominal-radius clocking has a uniform parameter-corresponded bound;
whole-pose displacement states its source-point ball domain. These conditional
metrics do not prove source carrier/marker recognition or membership in that ball.
CarrierReference remains a separate mandatory null upper. An ambiguous initial
reference branch or angle outside[-8,8]radians stays Unverified.

ErrorBudget must compose the errors along a complete path. The maximum of local
stage bounds is not the sum/composition bound; it cannot supply a job upper.
MaximumErrorUpperBoundMm is reported only from explicit ErrorBudget metrics when
every required metric is present/finite. Actual jobs have no finite total budget.

The supplied five B-spline cut walls have continuous trimmed-surface/3Dtrim/vertex
bounds in the supported pipeline. Other final trims may be unsupported after
sewing or because generated planar projections are unaudited. Carrier recognition,
source uncertainty in developed stations/frames and independent full section/axis
correspondence still have no conservative end-to-end interval. Section,
CarrierReference, InputReference and ErrorBudget retain explicit null uppers.
P11C adds conditional source-terminal scalar bounds as described below; these
do not compose the source/datum uncertainty into a whole-job error. B001 processing normalization
versus the raw STEP is also outside these pre-export metrics. P12 must resolve
post-translator region correspondence and re-run all required metrics against the
original reference; a passing assembly-relative bound cannot replace that work.

Worker AssembleDiagnostic persists `geometry-verification.json` with input SHA,
diagnostic BREP fingerprints, method version, all metrics/reasons and a manifest
hash. Failed P11 metrics reject the job; supported bounds do not promote
UnbendAvailable/AccuracyVerified. Report scope is pre-export processing geometry.

## P11C generated projections and directional extrema

Method version `p11-representation-3` adds separate generated planar projection
residual rows. It reports all generated edge occurrences, including ones already
audited exactly. Line/conic/equal-positive-spline coefficients give complete curve
residual bounds. Exact dyadic conic projection identity is a separate audit;
finite nonzero residuals never bypass trimmed-material correspondence.

CutEnvelope now has independent conditional scalar extrema intervals on the actual
source terminal portions. All selected surfaces, finite 3D curves and stored
vertices are enclosed. Positive splines use interval span bases, signed clamped
continuation and restricted homogeneous Bernstein hulls. Actual vertex/curve
points provide lower witnesses. Single-span ruled surfaces enclose all trim
boundaries and may use audited surface-trim points as witnesses. General surface
support points do not establish trim membership.

Finite refinement leaves every unsupported or pending parameter cell in the
enclosure. A wide hull remains Unverified. The planar/ruled extremum-on-boundary
arguments and generated-plane residual padding are narrow scalar-enclosure
methods; they do not match two material interiors. See the
[derivations](research-p11c-directional-bounds.md) and
[inline review](p11c-inline-review.md). Native placement/source normalization,
carrier/section uncertainty and composed ErrorBudget remain separate obligations.
For EndEnvelope specifically, the bounded error is the absolute difference between
the nominal scalar extremum and the true extremum of the stated source portion;
it is not a Hausdorff error of the complete source/output geometry.

## Historical P07A diagnostic baseline

RegionComparator implements a diagnostic baseline that can reject observed large
errors. It cannot certify a maximum0.05mm deviation. The limitations in this
historical section describe RegionComparator; P11 bounds are separate reports.

Inputs are complete source/output B-rep face regions and the proper rigid
source-to-straight transform T. Bring output back to source coordinates first:

```text
source comparison domain = boundary faces of P
output comparison domain = boundary faces of inverse(T)(Q)
forward observed maximum = max over accepted source probes p of dist(p, output faces)
reverse observed maximum = max over accepted output probes q of dist(q, source faces)
measured maximum = max(forward, reverse)
certified maximum-error upper bound = null
```

Distance targets are face compounds, since a point inside a solid may have zero
solid-to-point distance even when it is far from the solid's boundary. Each
native point-to-trimmed-geometry computation must finish with a finite result.
The numerical distance precision is max(native resolution, coordinate roundoff).
It is reported as requested algorithm resolution, not a certified error bound.

UV rectangles do not represent material automatically. The initial3x3interior grid
is filtered by native distance to that same trimmed face; points in cut holes or
outside trim are excluded. A face without accepted probes gets denser8/16/32grids.
Edges are probed at endpoints and quarter/mid parameters; source3Dedge/surface
discrepancy remains observable. Both directions record face and edge-occurrence
coverage, rejected UV candidates and probe counts. Persistent face correspondence,
trim-loop equivalence, covered area and maximum unsampled patch diameter are not
inferred from these counts.

Status is Rejected for observed displacement>0.05mm+twice the numerical precision;
otherwise Unverified. The acceptance target is not increased for import/export.
No result returns Verified or GeometryCertified=true.

## What the fixtures establish

- Coincident planes and nonidentity proper rigid transforms produce near-zero
  observations with the correct inverse(output) convention.
- Normal displacements0.02/0.06mm produce the expected observed distances;0.06
  is rejected while0.02remains Unverified.
- Deleting a hole is detected by reverse-direction probes into material absent
  from the other trimmed face.
- A degree8Bezier peak at(u,v)=(0.125,0.125) reaches0.06mm while the initial grid
  observes only about0.02773mm. The comparator remains Unverified, explicitly
  demonstrating why finite probes do not certify the maximum.
- Supplied bent cut AP203round-trip exercises49faces, all5B-spline cut faces,
  and every boundary edge occurrence in both directions. Narrow-face refinement
  addresses the initial42/49interior-face sampling gap. This is the original bent
  geometry's STEP consistency test, not a straight-pipe output.

## Prerequisites for later partition/unbend acceptance

The caller must supply independently established corresponding bounded regions.
P07scope provides source face ownership; it does not yet map Boolean split or
fused/exported output regions. Before accepting P08results, its execution slice
must reconstruct source coverage, track lost/added material and cut-wall/trim
ownership, and pair each source portion with its output. Face counts and volume
alone are insufficient. The existing comparator can then provide provisional
observations for those pairs; missing correspondence or coverage remains a stop
condition for accepting partition.

P11/P12must add a justified continuous comparison/bounding method, error budget,
station/clocking and section metrics, and repeat after STEP export/re-import before
certifying0.05mm. A meshed preview or denser unbounded sampling cannot substitute
for a controlled maximum-error method.

See [API map](p07-api-map.md), [extrema research](research-p07-directional-extrema.md),
and [execution plan](superpowers/plans/2026-11-16-step-tube-unbend-scope-datum-comparator.md).

## P11D exact restrictions, source reference and composition

Current method `p11-representation-4` preserves strict trim matching first, then
permits an exact restriction fallback. Both faces must still be exact-valid.
Within each uniquely paired outer/inner loop, Geom2d_TrimmedCurve wrappers may be
removed only when they contain the actual edge range. The remaining basis
coefficients must be exactly identical. All represented parameter endpoints are
sorted; each active open interval cell must have exactly one source and one
target occurrence with equal orientation. Closed endpoints are retained. Gaps,
duplicates, overlaps, unaudited projections and changed periodic charts reject.
This proves equal oriented traces by restrictions; it is not an epsilon match.

For each matched span, bound actual 3D curves over the whole span. Their complete
native ranges must agree with their pcurve ranges. Each original or new split
endpoint is bounded against the opposite full curve at that parameter; an
interior split vertex must not be omitted or treated as an old endpoint.
Unsupported additional internal vertex occurrences reject. Face supports use
the existing matched-domain bound. The supplied cut still has 39/80 proven trim
pairs: this extension currently closes synthetic exact splits/wrappers only.

`NormalizationReferenceVerification` separately retains source-to-processing
support, 3D curve/vertex, and pcurve restriction rows through native copy history.
ModifiedShape is an identity map and must be reoriented to the source occurrence.
The supplied cut rebuilds 45 pcurves: all 49 support and 49 3D groups have finite
bounds, while only 16/49 trim domains have exact identity. Raw exact-invalid
status and the other 33 trim domains prevent a complete normalization material
bound. Raw STEP transfer remains a separate InputReference null upper. An audit
for a different processing fingerprint is rejected before comparisons.

Source carrier rows bound complete cylinder/torus supports against explicit ideal
supports constructed from stored axis/radius/center data with interval frame
normalization. These are conditional coefficient maps; full section, swept trim,
interface/sweep/marker uncertainty and pose-ball membership remain separate.
The mandatory complete CarrierReference row stays Unverified.

`ErrorBudgetComposer` applies eNext <= L*ePrevious + stageUpper along an explicit
reference chain using outward arithmetic. A missing upper or Lipschitz proof,
incompatible references or duplicate stage identity returns Unverified/null.
Covered alternative regions use max after per-path composition and an explicit
complete required-region set. The utility cannot validate the supplied geometric
proofs. The actual job ledger records raw transfer, normalization material,
carrier/datum, unbend/assembly material and P12 transfer obligations, and retains
a null job path. No stage tolerance is substituted for a displacement proof.

See [P11D research](research-p11d-trim-reference-budget.md),
[review](p11d-inline-review.md) and
[plan](superpowers/plans/2026-11-16-step-tube-unbend-trim-reference-budget.md).

## P11E planar representation preservation

P09 now explicitly clones bounded source planar pcurves onto independently
transformed output edges through native history before recording its snapshot.
OCCT7.9.1 NewCurve2d skips planes; leaving these UV curves generated previously
introduced coefficient differences after finite 3D transformation. Proper unit
rigid transport preserves intended planar UV coordinates. Exact stored source
coefficients/ranges and independent native handles are now enforced in P09.
Unsupported placements, seam/degenerate cases, missing history or unequal ranges
reject. The source, 3D curves, supports, vertices and tolerance values are retained.

The mathematical comparator remains method `p11-representation-4`: exact trim
identity plus continuous support/3Dcurve/vertex bounds. No epsilon match or general
homotopy theorem is added. Explicit stored output representation removes generated
assembly-source residual rows; independent generated-projection residual and audit
tests remain. Source/output material geometry still needs its full bound.

Final A/0cut now has54of80verified trims, up from39; all16planar comparisons pass,
26cylindrical pairs remain unresolved. Actual B/90diagnostic IPC has50of80matches,
up from34, with all16planar comparisons proved and30cylindrical pairs unresolved.
Counts depend on datum settings. The33unresolved normalization domains, full source
section/reference and sequential error budget remain separate. Whole-job upper
staysnull and no0.05mmcertificate or straight product STEP is published.

See [P11E research](research-p11e-planar-trim-transport.md),
[review](p11e-inline-review.md), [verification](p11e-verification.md) and
[plan](superpowers/plans/2026-11-16-step-tube-unbend-planar-trim-transport.md).

## P11E cylindrical exact coordinate restrictions (method5)

After both existing exact matchers, axis-line UV restrictions may use the common
coordinate q=o+s*t,s=+/-1. Exact dyadic endpoints, constant coordinate, effective
orientation, unique loop roles and complete single coverage are mandatory. Other
curve bases retain the shared-parameter exact rule. There is no periodic modulo
or epsilon matching; gaps, overlaps, shifted charts and unaudited projections
remain unresolved. Trim wrappers must contain the actual native range.

Mapped3Dlines/circles use outward coefficient bounds after substituting
t=s*(q-o). Both directions of every stored split-endpoint vertex are bounded
against the opposite curve at its mapped parameter. Native ranges/locations and
all vertex occurrences remain mandatory. Unsupported mapped3Dfamilies reject.
An exact UV-domain identity never substitutes for those independent3Dbounds.

Four new native cases pass; final All has197executions/58Validation cases,
0failures, with unopened RoundTrip/Recovery. Actual cut A/0 remains54/80trim
matches; B/90IPC improves50->54/80UV-domain matches. Their4new3Dboundaries remain
Unverified due to trig phases beyond[-8,8], so no new full face pair is proved.
Real nonzero coverage/base defects require a bounded
material-domain proof beyond exact reparameterization. Normalization/source/
reference/error obligations remain open. See [verification](p11e-cylinder-verification.md)
and [derivation/research](research-p11e-cylinder-trims.md).

## P11E stored circle phase enclosures (method6)

The exact UV-domain matcher is unchanged. Affine circle coefficients may use
SinCosPhase: outward power-of-two scaling to [-1,1], audited Taylor bounds,
then interval double-angle lifts intersected with [-1,1]. Original absolute
endpoints above2^20 or more than21halvings reject. No pi/modulo, native trig,
sample maximum or approximate material equivalence is introduced. Existing
SinCos and generic conic/endpoint behavior remain unchanged.

All4 actual B/90 previously matched domains now also have Verified 3D boundary
bounds in native and all3 IPC runtimes. Full regression has200executions,
61Validation cases,0failures; RoundTrip/Recovery remain unopened. Exact domain
counts and shapes are unchanged. Normalization/source/reference/error budget
still block a whole-job bound. See [verification](p11e-phase-verification.md)
and [derivation](research-p11e-trig-phase.md).

## P11F closure/reference audit (method7)

After exact material matchers reject, TrimClosure metrics independently bound
continuous lifted virtual UV connector length and endpoint-to-shared-stored-vertex
residuals. Complete oriented occurrence coverage and same-vertex closure are
required; no connector is inserted. Exact dyadic line endpoint coincidence is
reported separately. Analytic plane/cylinder/torus derivative norms use outward
arithmetic and unreduced parameters. Parameter units are explicit. Unsupported
support, generated unstored pcurve, placement or incomplete traversal fails closed.

All material/reference cost fields stay null and repair=false. The original /trim,
/surface and /3d-trims metrics do not change. Full-job upper remains null;26cut and
33normalization material domains still need reference/correspondence proofs.
The isolated AP203 diagnostic raw re-import is standard-valid but exact-invalid;
inventory/volume/bounds observations supply no continuous round-trip proof.
See [verification](p11f-closure-verification.md) and [derivation](research-p11f-closure-reference.md).

## P11G exact closed winding references (method8)

Only after the three native exact material matchers reject, separate
TrimReferenceDomain rows can prove identity of virtual closed UV winding domains
and bound their support images. Complete face-aware native wire occurrence and
shared-vertex coverage is required. Oriented stored line/positive clamped rational
spline restrictions are closed with exact rational straight endpoint connectors.
Per-loop unique role/orientation matching, zero signed coverage on exact collinear
supports and identical nonlinear bases imply equal winding functions and equal
closures of the nonzero-winding sets. No epsilon, sampling or modulo proves identity.

This definition does not assert that native toleranced BREP material adopts that
reference. TrimReferenceCost stays null. Mandatory native trim/surface/3Dboundary,
source/reference and composed budget rows are unchanged. Complete pole finiteness,
positive weights, natural/wrapper/knot domains and resource guards fail closed.
8/26supplied cut reference pairs pass;0/33normalization pairs pass. All26/33native
obligations remain. The unchanged AP203 diagnostic is exact-invalid on20faces.
See [verification](p11g-cycle-verification.md) and
[derivation](research-p11g-exact-reference-cycles.md).
