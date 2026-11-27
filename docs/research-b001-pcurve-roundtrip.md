# B001: pcurve and STEP round-trip investigation

2026-11-15. Diagnostic work only, Macad4.4.2193 / OCCT7.9.1 / net10.0.15 x64. No changes to the supplied STEP files and no repair in the application import/export path.

## Reproduced observations

- Imported cut: default valid, exact invalid. Of276 edge/face occurrences,45 exceed the stored edge tolerance:37 on cylinders,8 on B-spline cut surfaces. Both source/default read and independent exact checker complete without algorithm failure.
- Source has no PCURVE instances. The previously reported0.0080449mm is same-parameter curve/pcurve discrepancy, not a proven physical deformation of the source. Nearest support-surface distances at the flagged parameters are <=0.0006563661mm; these are point observations, not a global or trimmed-domain bound.
- `BRepLib.SameParameter(copy,1e-7,true)` did not fix exact validity.
- Reprojection requesting1e-7 succeeds for37 cylinder pairs and returns null for8 spline pairs. Exact validity remains false. Volume changes from142573.53415932762 to142572.5755363041mm3. Reject this candidate.
- Isolated spline pair6/0: a0.001mm projection request returns a pcurve; reached approximation0.000988898346374756mm, exact-check estimate0.0005421593266313996mm. The old1e-7 request was below the observed physical curve-to-support distances. This is a source-based refinement of the projection experiment, not justification for increasing acceptance tolerance.
- Combined diagnostic candidate:1e-7 projection for cylinders,0.001 for splines;45/45 pairs reprojected, no residual errors. Deep-copy candidate is default/exact valid, one solid/49 faces, maximum entity tolerance0.0010226242991678712mm (<0.005 working guard). Volume142572.85578546498mm3. Candidate is still exact valid with unchanged facts after export.
- **Re-import of that candidate remains exact invalid.** Volume142574.63748067024mm3, max tolerance0.0009419115158883031mm.37 residual pairs (29 cylinder +8 spline), including same-parameter discrepancy0.008044903830825765mm. Thus an in-memory repair is insufficient; the unresolved boundary is STEP serialization/re-import. No production repair accepted.
- Observed native defaults: `read.surfacecurve.mode=0`, `read.stdsameparameter.mode=0`, `read.precision.mode=0`, `write.precision.mode=0`. The diagnostic written file contains PCURVEs and uncertainty1e-4mm. No assumption that the importer was deliberately configured to ignore pcurves.

## Evidence

- Original residual classification: `debug_output/environment/b001-roundtrip-e203862718664aa3a1bef5c1a2f2c280/original-residuals.json`.
- Failed1e-7 candidate/residuals: `debug_output/environment/b001-roundtrip-d9c2492b9f8e493f903e3e9f576fdef5/reprojection-diagnostics.json`.
- One spline experiment: `debug_output/environment/b001-roundtrip-d7cd89aa86384134a3f9bd3919115682/spline-projection.json`.
- Combined candidate: `debug_output/environment/b001-roundtrip-99438f6af5f34596b5a035f839228ccd/reprojection-diagnostics.json`.
- Export boundary: `debug_output/environment/b001-roundtrip-d4753134c04c43edbd0469bd57579795/diagnostic-reprojected.step.facts.json`.
- Re-import residuals: `debug_output/environment/b001-roundtrip-4c346ea880dd47419445761d17ca791d/original-residuals.json`.
- Defaults: `debug_output/environment/b001-native-parameters.txt`.
- Throwaway diagnostic source: `debug_output/b001-roundtrip/Program.cs`. Not a production API or accepted output generator.

## Source audit and implication

All OCCT sources downloaded at tagV7_9_1 under `debug_output/environment/official-sources/`:

- [BRepLib_ValidateEdge.cxx](https://github.com/Open-Cascade-SAS/OCCT/blob/V7_9_1/src/BRepLib/BRepLib_ValidateEdge.cxx): default `processApprox` checks a finite set; `processExact` uses GeomLib_CheckCurveOnSurface when SameParameter is true.
- [ShapeAnalysis_Edge.cxx](https://github.com/Open-Cascade-SAS/OCCT/blob/V7_9_1/src/ShapeAnalysis/ShapeAnalysis_Edge.cxx): CheckSameParameter uses BRepLib_ValidateEdge without enabling its exact method.
- [ShapeFix_Edge.cxx](https://github.com/Open-Cascade-SAS/OCCT/blob/V7_9_1/src/ShapeFix/ShapeFix_Edge.cxx): FixSameParameter uses that approximate deviation to select pcurves and update tolerances. It is not equivalent to exact BRepCheck.
- [GeomProjLib.cxx](https://github.com/Open-Cascade-SAS/OCCT/blob/V7_9_1/src/GeomProjLib/GeomProjLib.cxx): Curve2d may return null; the tolerance is input/output, not proof that the source curve lies on the support within the requested value.
- [StepToTopoDS_TranslateEdgeLoop.cxx](https://github.com/Open-Cascade-SAS/OCCT/blob/V7_9_1/src/StepToTopoDS/StepToTopoDS_TranslateEdgeLoop.cxx): mode0 can read existing pcurves, then CheckPCurves calls XSAlgo_ShapeProcessor::CheckPCurve. This boundary requires further isolation.
- [STEP guide](https://github.com/Open-Cascade-SAS/OCCT/blob/V7_9_1/dox/user_guides/step/step.md): tolerance/uncertainty and surface-curve parameters affect translation and healing; setting a precision value does not improve source geometry.

Next investigation: isolate the imported pcurve reconstruction/processing stage or evaluate a compatible backend with the same exact checks. Do not adopt global healing, relax exact checking or raise the numerical working guard based only on these diagnostics. B001 and full GateA remain open; geometry implementation remains gated.

### CheckPCurve boundary isolated

`XSAlgo_ShapeProcessor::CheckPCurve` compares the temporary edge's approximate tolerance against `min(1,2*filePrecision)` and can discard the supplied pcurve in favor of a newly projected pcurve. This explains how default export uncertainty1e-4mm can cause the repaired pcurves to be replaced on re-import. `read.surfacecurve.mode=0` by itself does not prevent this processing.

One-variable test: `write.precision.mode=1` (greatest shape tolerance), keeping the same valid candidate. The writer emits uncertainty1e-3mm. After re-import, volume142572.8557839365mm3 versus142572.85578546498mm3 before (drift about1.53e-6mm3). Exact check now finds30 under-toleranced occurrences, maximum discrepancy0.0009738326622590008mm rather than0.0080449mm. Evidence: `debug_output/environment/b001-roundtrip-3d58446a1398447b9b496966eb52d5c5/diagnostic-reprojected.step.facts.json` and `b001-roundtrip-eaeb1cc6e5274d1ab1f14399ebfd8b13/original-residuals.json`.

Metadata-only diagnostic on a deep copy of that re-import: set each edge tolerance to at least `1.05*exactCheckEstimate+1e-7`, propagate required tolerance to its vertices; prevalidate all requested values against0.005mm before mutation. No pcurve,3D curve or support surface updates. Result default/exact valid, one solid/49 faces, max entity tolerance0.0010226242953719508mm. Volume/bounds before and after are identical. Original remains exact-invalid and unmodified. Evidence: `debug_output/environment/b001-roundtrip-c6b94f0a81e34f4390e9dd1861a1ef2f/exact-metadata.json`.

This identifies two distinct importer behaviors: pcurve selection at the file-uncertainty threshold and approximate tolerance estimation in ShapeFix_Edge. An explicit processing import can use bounded pcurve reconstruction, factual output uncertainty and exact-derived tolerance metadata. It must report raw and normalized facts and remain Unverified for feature preservation. Raw inspection must continue to expose the original exact-invalid result. This is a prospective implementation direction, not a closed acceptance gate.

## Related preflight defect found and fixed

OCCT [STEPConstruct_ExternRefs.cxx](https://github.com/Open-Cascade-SAS/OCCT/blob/V7_9_1/src/STEPConstruct/STEPConstruct_ExternRefs.cxx) classic AP203 path uses PRODUCT_DEFINITION_WITH_ASSOCIATED_DOCUMENTS + DOCUMENT + DOCUMENT_TYPE('cad_filename'), without any EXTERNAL-named entity. Existing preflight missed this form.

Added `GateA.ClassicExternalDocumentsRejected` using an explicitly synthetic adversarial graph based on the immutable original, then added the missing entity guard. RED: native import incorrectly accepted it (`debug_output/environment/external-preflight-red.txt`). GREEN: rejected before native reader (`external-preflight-green.txt`). This regression does **not** close the independently sourced genuine external-reference fixture gap.
