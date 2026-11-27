# P11E planar trim transport evidence

The actual cut has 80 face comparisons: 39 strict trim matches and 41 unresolved
at P11D. The discovery survey divides the unresolved pairs into 15 planar and
26 cylindrical. Eight planar assembly pairs had generated, unaudited pcurves;
seven other planar pairs had changed coefficients. Some change by one ULP.
That observation is diagnostic, not permission to use an epsilon identity.

## Locked native cause

`debug_output/environment/official-sources/OCCT791-BRepTools_TrsfModification.cxx`
lines334--336 returns false from NewCurve2d for planes. For nonplanes it reads
the source pcurve, can unwrap TrimmedCurve and invokes GeomLib::SameRange.
P09 therefore copied planar 3D geometry while leaving planar UV reconstruction
to later native access. The generated plane projection can differ after finite
arithmetic transformation, although the declared material should retain the
source UV domain under a proper unit rigid map.

`PartitionVerifier` already checks exact generated planar coefficients between
the processing source and its partition copy. P11E preserves that representation
at the next boundary: source partition face -> rigid output face. It does not
modify the source, supports, 3D curves, vertices or tolerances. Each pcurve is an
independent native clone attached to its history-mapped output edge and face.
The bounded range is explicitly retained. Existing exact-valid checks and
source/output lineage remain mandatory.

Pinned Macad-release-BRep.h documents UpdateEdge(edge,pcurve,face,tolerance)
(lines278--282) and Range(edge,face,first,last) (lines362--365). Native copy
ModifiedShape history describes identity; restore source occurrence orientation.
Foreign native history can throw SEHException. P11E translates only that history
lookup failure into UnbendCorrespondenceFailure and refuses inferred matches.

## Why preserving representation is sufficient within this slice

For a plane P(u,v)=O+Xu+Yv and proper unit rigid T, the intended output support is
T(O)+T(X)u+T(Y)v. UV trim coordinates do not change. Storing an independent exact
source pcurve on the transformed output explicitly defines that same bounded
UV material representation. BoundedFaceComparer still proves exact oriented
loop identity and continuous support/3Dcurve/vertex displacement with interval
arithmetic. No approximate boundary matching is added. The actual numeric native
support transform is compared to the declared T separately by the existing bound.

A stored pcurve may differ from the transformed 3D curve within native tolerance;
the existing bounded source/output 3D comparison and exact-valid output tests
remain. A tolerance is not substituted for a geometric displacement bound.
This slice does not establish raw STEP/normalization material equivalence.

## Evidence and limitations

RED PlanarRigidTrimIdentity finds 36 payload planar edge occurrences without the
required independent stored source representation. RED SuppliedPlanarCorrespondence
finds all 15 unresolved planar comparisons. After transport, targeted results are
54/80 trim pairs Verified, all 16 planar pairs Verified, zero Failed metrics,
26 cylindrical pairs still Unverified for start A / zero clock offset. Final
All confirms these native counts. Actual diagnostic IPC deliberately uses start
B / 90-degree clock offset: 50/80 trim matches (up from34/80 in frozen P11D IPC),
with all16planar comparisons Verified and30cylindrical pairs still unresolved.
Do not compare face indices or assume equal trim counts between those settings.

The first evidence collector incorrectly required54matches for both settings and
failed before writing its final summary. Native DLL hashes were identical in
tests and worker. Actual datum/assembly settings and source-index/planar ownership
identified the cause; the collector now verifies each setting separately and
requires all16actual planar comparisons through the persisted source face map.
No product/test source or geometry acceptance was changed for this correction.

The generated assembly residual rows disappear because those source assembly
pcurves are now stored explicitly. The prior integration test asserting exactly
36 generated rows and a particular planar trim remaining Unverified encodes the
old diagnostic representation. It must now check stored identity and its finite
complete-domain bound. Independent projection residual/one-ULP conic audit tests,
unaudited projection rejection and lost-hole/changed-domain negatives remain.

NotebookLM query5144d87934c2 in notebook
b9438774-8fa9-4a93-8d0b-99a18ee704db reports no indexed primary proof of a general
homotopy/winding material bound; its result has no citations/references. Generated
tolerance-glue claims are not adopted as proof. No general domain homotopy is
implemented. Cylindrical splits/reparameterizations, the 33 unresolved native
normalization trims, source section/reference and full job budget remain open.
