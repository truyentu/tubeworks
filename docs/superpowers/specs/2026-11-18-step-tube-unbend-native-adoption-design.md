# Native material adoption and scoped error-budget design

Date: 2026-11-18, Asia/Bangkok.
Status: **AcceptedRepair contract approved by user on 2026-11-18.**
This is a concrete design for the next P11 work, not an implemented certificate.
Existing method 10, source files and verified evidence remain unchanged.

## Objective and acceptance boundary

Supply finite native/reference adoption costs only where a complete material
definition, geometric construction and quantitative correspondence justify them.
Then compose the costs with normalization, source recognition, datum, unbend and
assembly in a pre-export path. P12 supplies the separate AP203 transfer cost.

The supplied cut has 21 raw and 26 processing sides with exact endpoint gaps
among 27 readable stored-reference pairs, plus 6 generated-reference cases.
Consequently a zero native-adoption cost cannot be inferred from the successful
33/33 reference audit. Discovery evidence is linked in
`../../research-p11i-native-adoption.md`.

## Material contracts under consideration

### NativeExact: preserve the original native reference

Use the current raw-native source identity. A sufficient direct adoption route
requires complete stored oriented pcurves, exact endpoint closure, simple
nonintersecting loops with proved orientation/nesting, unambiguous periodic
charts and complete face/edge/vertex incidence. A mathematically closed native
face and its identical explicit winding reference then have material cost zero
under the audited oriented-region interpretation. Bound 3D trace/vertex
representation discrepancies independently; zero UV material cost cannot erase
them. Any unproved prerequisite keeps the adoption cost null.

Neither `BRepCheck` exact mode nor zero measured connector distance proves all
these predicates. Native point classification may reject a candidate but never
supplies the global adoption certificate. This route is always permitted by the
existing conservative behavior; the cut input may remain unsupported for a
certified output.

### AcceptedRepair: opt-in source-derived reference

If the user accepts this input contract, the guarantee explicitly names a
source-derived, repaired material reference rather than an unspecified raw-native
material. Retain the source STEP and raw import without edits. Record the policy,
source hash, complete reference construction, generated-pcurve provenance,
parameter charts, gap trajectories and repaired-copy fingerprints.

The initially proposed accepted source reference is the existing raw-side
nonzero-winding reference: complete stored pcurve restrictions with exact straight
endpoint connectors, and separately labelled generated planar references where
the stored representation is absent. Existing full-curve lift residuals remain
explicit. Material/void topology must be independently checked before accepting
that reference; the P11H bound by itself does not establish feature persistence.

Construct an actual processing candidate with complete curve/vertex ownership,
consistent shared interfaces and a specified closed-domain interpretation.
Bound candidate material against the accepted source through the reference-change
and output-adoption links. If a required repair changes loop/component topology,
touches a nonincident feature, loses a hole, lacks an exact construction or exceeds
the composed budget, return unavailable or reject it. No generic ShapeFix
`Perform()` result is a proof, and no small edge or hole is silently removed.

An identity cost between an explicitly accepted reference and itself is a
contract identity, **not evidence that original raw native adoption costs zero**.
Keep `raw-native -> closed-reference` null wherever unproved. Use a different
source identity and a different labelled path for the accepted-repair guarantee.
Raw STEP entity-to-reference transfer still needs its own correspondence audit;
the new policy does not make import translator errors disappear.

## Proof and construction stages

1. **Inventory and bind.** Enumerate every face, loop, oriented edge occurrence,
   native vertex, stored/generated pcurve and support placement. Bind every
   predicate to source and target fingerprints. Treat region labels as local
   job identifiers, never as persistent STEP feature IDs.
2. **Validate material definitions.** Require the complete region, loop roles,
   orientation, containment, nonintersection and nonempty material. A proof for
   one chart cannot silently recadre a hole across a periodic seam. Prove the
   exact chart transition or reject it.
3. **Choose the route per face.** Try direct NativeExact adoption. If that fails,
   use AcceptedRepair only when its policy is explicitly selected and its
   construction/proof is complete. Otherwise retain an explicit null cost.
4. **Enclose the actual construction.** Cover all changed curve restrictions and
   all closure connectors by complete homotopy cells. Reuse P11H enclosure and
   winding code only when its geometric hypotheses have independently been met.
   In a completion-family proof, every witness must also avoid the full union
   of uncertainty cells. This family argument is optional; no automatic inference
   from vertex tolerance to an admissible family is allowed.
5. **Preserve features.** Verify loop/component correspondence, robust material
   witnesses and void witnesses for each hole/cutout. A disappeared hole or
   cancelling thin annulus cannot pass on a distance bound alone.
6. **Map and compose.** Use outward support displacement, derivative and affine
   pose bounds on their full domains. Track the 3D curve/vertex residuals as
   separate obligations. A finite per-face material distance cannot replace
   incidence, section or carrier-recognition proofs.

A nonclosed face with unspecified gap trajectories does not have a finite
adoption certificate merely because all its gaps are short. Even when
AcceptedRepair is selected, success is conditional on every construction and
feature predicate above passing on the actual candidate.

## Reports and integration boundaries

Keep reports immutable after serialization. A proposed adoption report includes:

- Contract kind and version, material-reference identity and source SHA-256.
- Source/candidate fingerprints and complete required region/occurrence sets.
- Stored versus generated reference provenance and chart identities.
- Per-predicate status/reason; construction identity; repair-applied flag.
- Nullable material upper and separate curve/vertex/lift residual uppers.
- Explicit certificate scope and resource-exhaustion reason.

Caller-provided strings or numeric costs cannot act as a certificate. Internal
constructors/factories must bind proof objects to actual fingerprints and checked
coverage. A changed pose, mutated shape, foreign reference or incomplete region
set invalidates the corresponding path.

Proposed implementation boundaries, after the contract choice is settled:

| Component | Responsibility |
| --- | --- |
| `src/Tube.Cad/NativeMaterialAdoption.cs` | Route selection, fingerprint-bound proof prerequisites and per-face report |
| `src/Tube.Cad/MaterialRepairBounds.cs` | Complete actual repair enclosures, material/void witnesses and 3D lifting |
| `src/Tube.Cad/NormalizationReferenceVerifier.cs` | Separate direct/repaired adoption links; preserve legacy raw-native metrics |
| `src/Tube.Cad/ErrorBudgetLedger.cs` | Explicit native versus accepted-reference paths, pre-export versus AP203 scope |
| `src/Tube.Cad/ErrorBudgetComposer.cs` | Existing outward composition; extend only for a demonstrated missing guard |
| `tests/Tube.Checks/NativeAdoptionChecks.cs` | Meaningful analytic, rejection, mutation and supplied-input fixtures |

Do not modify the net481 transport contract or enable worker/GUI behavior as an
incidental part of this proof work. A later explicit integration step can expose
an accepted policy and its report through the existing worker boundary.

## Error-budget scope and obligations

For a sequence of actual maps, retain the existing rule:

    e[0] = 0
    e[i+1] = L[i] * e[i] + delta[i]

All operations round outward. Each stage must carry the actual domain and source/
target reference identities. The Lipschitz upper must apply on a proved domain
containing the propagated uncertainty; a nominal derivative alone is insufficient.
Complete alternative-region coverage is required before taking a maximum.

| Stage | Evidence needed before it may be finite |
| --- | --- |
| raw-step-transfer | Exact STEP entity/representation correspondence, units and bounded reader-to-declared-reference construction |
| normalization-material | Accepted input identity, complete adoption/reference-change/adoption path and 3D incidence guards |
| source-carrier-datum | Bounded section/axis/CLR/sweep/tangent/terminal recognition, branch stability, pose-ball membership and map sensitivity |
| unbend-assembly-material | Complete retained-feature/replacement material correspondence, support/boundary consistency and compatible reference uncertainty |
| p12-step-transfer | Actual AP203 bytes, raw re-import, exact consistency and continuous translator/material correspondence |

Before P12, a separate `pre-export` path may combine only the first four stages
and must say so. The full AP203 path includes the fifth stage and remains null
while that stage is unavailable. A remaining budget of `0.05 - preExportUpper`
is a limit for P12 verification, not an assumed translator error. Reject exhausted
budgets; do not silently allocate the full 0.05 mm to every stage.

Maintain independent outcomes for native-original and accepted-repair scopes.
The existing whole-job `GeometryCertified` flag stays false unless the complete
product contract and actual P12 gate permit a specifically labelled certificate.

## Verification requirements

Each implementation increment requires a failing behavioral check, a minimal
change and a passing rerun. Required cases include:

- A simple exact polygon and a polygon with an independently constructed hole.
- Same topology with one-ULP endpoint gap: direct native identity must reject.
- A toleranced gap with no repair trajectory: short gap never yields a cost.
- A fully specified small repair whose analytic material displacement is known.
- A thin cancelling annulus and a disappearing small hole: correspondence rejects.
- Crossed loops, wrong orientation, overlapping repair cells and a repair touching
  a nonincident edge: no guessed material membership.
- Periodic seam/pcurve branch ambiguity and missing generated-projection evidence.
- Changed 3D curves or a moved vertex despite unchanged pcurves.
- Foreign/mutated fingerprints, missing regions, incompatible stage references
  and a missing Lipschitz-domain certificate.
- Sequential 0.03 + 0.03 mm remains above the 0.05 mm budget; a missing P12 stage
  keeps the full path null even if the pre-export path is finite.
- Both supplied STEP files: report actual finite/null coverage and compare source,
  processing and final fingerprints. Never generalize one fixture's success.

Existing P11H source, metrics, diagnostic STEP and tests form a preserved baseline.
Actual runtime tests must bind production DLL hashes. No repair, new finite cost
or completed whole-job budget has been implemented by this design document.

## Recorded decision and execution order

The user selected "Cho phép bounded repair có báo cáo (khuyến nghị)" in response
to the material-reference question. The source remains read-only, the guarantee
names the repaired reference and complete feature correspondence/composed error
must still pass. Native-original costs remain independent and null where unproved.

Execute the first construction on identity-placed planar polygon faces. Weld
neighboring exact pcurve endpoints at explicit shared corners, construct degree-1
Bezier edges/pcurves on an independent face, and prove its simple closed material
and complete source/candidate correspondence. This gives a real bounded native
construction before attempting nonlinear/periodic repairs. Unsupported cases
retain null costs; the two supplied all-line planar cases are observations, not
promised successes. This first slice does not reconstruct the entire tube solid.

After that verified slice, nonlinear/periodic construction and compatible shared
interfaces are still required before whole-solid adoption and the full pre-export
path can be finite. See
`../plans/2026-11-18-step-tube-unbend-planar-bounded-repair.md`.
