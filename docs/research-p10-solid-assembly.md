# P10 assembly evidence

Notebook b9438774-8fa9-4a93-8d0b-99a18ee704db query d1eb7478d418, conversation
10dc5f93-70e6-43b2-bb61-03156fe9ae0a, completed. It has only OCCT7.2 material,
returned no citations, and supplies no7.9.1 API evidence. Its claims of exact
integration, guaranteed unchanged sewing tolerances, topology/differential
invariants establishing full geometric exactness, and automatic Deleted history
for application-generated replacements/caps are not adopted. B004 volume
uncertainty remains open. No re-anchoring or manufacturing compensation is used.

Version-specific official sources in debug_output/environment/official-sources:

- https://github.com/Open-Cascade-SAS/OCCT/blob/V7_9_1/src/BRepBuilderAPI/BRepBuilderAPI_Sewing.cxx
- https://github.com/Open-Cascade-SAS/OCCT/blob/V7_9_1/src/BRepBuilderAPI/BRepBuilderAPI_Sewing.hxx
- https://github.com/Open-Cascade-SAS/OCCT/blob/V7_9_1/src/BRepBuilderAPI/BRepBuilderAPI_MakeSolid.cxx
- https://github.com/Open-Cascade-SAS/OCCT/blob/V7_9_1/src/BRepBuilderAPI/BRepBuilderAPI_MakeSolid.hxx
- https://github.com/Open-Cascade-SAS/OCCT/blob/V7_9_1/src/BRepTools/BRepTools_ReShape.cxx

Sewing defaults include minimum Precision::Confusion, unbounded maximum and
SameParameterShape=true. Configure/read back explicit policy bounds, disable
global SameParameterShape and local tolerance accumulation. Algorithm-created
merged edges still require validation; disabling a mode is not an accuracy proof.
Modified applies to added shapes; ModifiedSubShape applies the internal ReShape.
Do not confuse identity history with occurrence orientation. MakeSolid simply
wraps shells; its IsDone does not establish a connected, closed, valid solid.

Selected refinement: deep-copy all P09 portions, remove only audited internal
caps, sew exterior faces, retain face seams and one-to-one face ownership. No
Boolean fuzzy default, face-domain unification or healing fallback. Numerical
coverage is required but remains provisional, with continuous bound null.

Runtime discovery: building a compound of original P09 solid roots changed the
serialized `Free` flag from `1100000` to `0100000`; the source fingerprint guard
rejected it. Native diagnostic evidence is retained under kernel-checks and
the failed `20261116T071955496-915f4ac8d47f4cf4876c5954e0fd150e` check run.
Assembly now deep-copies each complete solid independently before any container
is built. No source flag is restored/masked and no source tolerance is reset.

Whole deep-copy BREP hashes also differ because shared support/curve tables are
duplicated and generated planar pcurves can be cached. This is not an acceptable
global equivalence oracle. Isolated support containers preserve coefficients and
placement for serialization comparison; actual final support handles must still
match the independently copied supports. Payload walls additionally require
unchanged loop/edge counts, oriented native descendants, bounded 3D curve
signatures and exact supported pcurve coefficients/ranges. Changed or unaudited
payload representations reject instead of falling back to point samples.

The native writer uses finite decimal precision: serialized support/3D-curve
signatures and shape fingerprints are diagnostics, not bit-level coefficient
equality or a continuous geometry certificate. Direct supported pcurve checks
retain coefficient/range equality separately. The remaining uncertainty is
reported rather than converted into a maximum-error claim.

No Boolean fuse or global cylinder-domain unification is used. P09 input and
source-region fingerprints remain mandatory throughout assembly. The supported
one-to-one face correspondence is narrower than a general Boolean provenance
solver. Finite two-way observations remain provisional, including replacement
wall/interface coverage; STEP round-trip and continuous certification are P11/P12.
