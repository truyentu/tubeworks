# Native adoption and the remaining error budget

Date: 2026-11-18, Asia/Bangkok. Read-only discovery; method 10 remains the last
verified implementation. No adoption cost or product accuracy is established
by this research.

## What the supplied input actually needs

The existing method-10 evidence contains 33 unresolved native normalization
pairs, although their separate closed-reference differences are now bounded.
An independent readback of `reference-cycle-supplied.json` gives:

| Stored-cycle observation | Count |
| --- | ---: |
| Both stored cycles readable | 27 pairs |
| Raw side with nonzero exact endpoint connectors | 21 of those 27 |
| Processing side with nonzero exact endpoint connectors | 26 of those 27 |
| Nonzero raw connectors / processing connectors | 83 / 107 |
| Pairs without the required stored reference | 6 |

Raw zero-connector face indices are 8, 9, 33, 42, 43, 45; processing has only
33. Zero connectors are necessary for a direct closed-cycle identity argument,
but do not prove simplicity, nesting, seam handling, 3D consistency or material
adoption. These counts concern this 33-pair subset, not all 49 input faces.

The cut input is default-valid but exact-invalid. Its processing copy is
exact-valid after 45 pcurve rebuilds. Maximum entity tolerance changes from
0.000941911518231412 mm to 0.0010226242991678712 mm. The existing 0.005 mm
working guard constrains normalization operations; it is not a measured
two-way material displacement. The independently bounded reference-change
upper is about 0.039987 mm and must still be combined with other costs.

Machine-readable evidence and file hashes:
`../debug_output/environment/p11i-native-adoption-inventory.json`.

## Primary-source findings

Notebook: `b9438774-8fa9-4a93-8d0b-99a18ee704db`.
New query: `88caf2ce1ebe`, saved in
[query provenance](research-p11i-native-adoption-query.json).

1. Indexed OCCT modeling data, source
   `6984c971-0bad-4f08-a84b-beaa6012c76e`, states that the default material side
   of an oriented edge is its left side in the surface chart. This supports a
   consistently oriented Jordan-domain interpretation after its geometric
   prerequisites have been proved. It does not prove them for an imported face.
2. Indexed OCCT 7.2 manual, source
   `92f26c71-38b9-4728-96f8-421d494fae69`, explicitly describes a valid toleranced
   face whose vertices contain no information about the gap trajectories:
   "Thus, the trajectories are undefined." The directly retrieved excerpt is
   preserved in `research-p11g-sources/native-gap-indexed-excerpt.json`.
3. Freire, *Winding Number and Applications*, source
   `cb3ad97c-ad0e-4d42-abc7-687e87283010`, gives invariance under a continuous
   closed homotopy avoiding the query point. It requires closed curves and
   supplies no theorem connecting tolerance values to an implicit native set.
4. Installed OCCT 7.9.1 `BRepCheck_Analyzer.hxx` explicitly describes validity
   relative to vertex/edge tolerances. Its exact mode changes the curve-on-surface
   checking method; it is not a claim of mathematically zero tolerance or an
   exact material-to-reference Hausdorff certificate.
5. Installed `BRepClass_FaceClassifier.hxx` exposes tolerance and gap-check
   parameters. `BRepTopAdaptor_FClass2d.hxx` exposes periodic recadrage and an
   offset classification test. Neither API provides a whole-face material
   enclosure or a certified error for our reference construction.

The old manual is semantic background, not evidence about every implementation
detail of 7.9.1. The generated NotebookLM response again includes stronger
statements about ray dependence and classifier behavior than its cited passages
establish. Those statements are not adopted here. No claim is made that a
specific classifier is wrong, or that every toleranced face is ill-defined.

## Approaches and the contract decision

**Strict native semantics.** Add finite costs only when complete native material
semantics can be established. Reject certification for the remaining ambiguous
input. This preserves the original reference but cannot currently close the cut
sample's normalization path.

**Explicit accepted-repair reference, recommended for this input if authorized.**
Declare which source-derived closed material set is accepted, construct a
processing copy, and prove its material correspondence to that declared set.
Record the reference identity and measured repair cost separately from the
still-unknown distance to an unspecified raw native material. This can support
a useful, honest guarantee against the accepted reference. It cannot be called
an unconditional guarantee against the original ambiguous native classifier.

**Classifier sampling or tolerance-as-cost.** Neither supplies the missing
theorem. A denser sample, a valid flag, a tiny endpoint gap or a tolerance update
cannot justify setting adoption cost to zero. This approach is excluded.

The input-reference decision is a product requirement, not a numerical tuning
choice. The user has been asked whether an explicitly labelled bounded-repair
reference is acceptable. Production semantics remain unchanged pending that
answer. See the [concrete proposed design](superpowers/specs/2026-11-18-step-tube-unbend-native-adoption-design.md).

## A useful sufficient repair argument, not yet implemented

Suppose a closed reference cycle C and every allowed repaired cycle C' have a
continuous homotopy supported inside a finite union K of explicitly bounded
convex chart cells. Winding membership outside K is then unchanged. To convert
this to a two-way distance bound, each cell needs a material witness common to
both sets; for a family of possible repairs, the witness must be certified
outside the entire uncertainty union, where membership is common to the family.
Membership in only the canonical reference is insufficient.

For a convex cell Q and a closed witness segment W contained in both materials:

    sup(x in Q) dist(x, W) <= max(v a vertex of Q) dist(v, W).

Map through a support Lipschitz bound on a convex domain containing the actual
material points and witness segments, with a separate support-displacement cost.
Require the full paired curve/connector homotopy, not only endpoint distances.
For feature preservation also prove loop/component correspondence and persistent
void witnesses for holes; a Hausdorff material bound alone allows small holes
to disappear. Missing correspondence or cancellation witnesses means unavailable.

This argument is conditional on a specified repair trajectory or an explicitly
allowed completion family. Entity tolerance does not, by itself, establish that
family or prove native material belongs to it. No universal native-adoption
theorem is inferred from this proposed sufficient certificate.

## Budget consequence

The five-stage ledger already composes outward using
`eNext <= LipschitzUpper * ePrevious + stageUpper`. The arithmetic is not the
main blocker. Raw STEP transfer, normalization material, source/carrier/datum,
complete unbend material and output transfer are still separate missing proofs.

There should be two scopes: a pre-export path through the first four stages and
a full AP203 path with the fifth translator stage. The latter must stay null
before P12. An accepted-repair path needs its own source-reference identity;
it must never be spliced into the old raw-native path under a different name.
No arbitrary 0.005 mm or 0.05 mm cost allocation creates evidence for a stage.

No code, geometry, tolerance, output STEP or legacy metric has been changed in
this discovery. No new finite adoption or whole-job bound is claimed.
