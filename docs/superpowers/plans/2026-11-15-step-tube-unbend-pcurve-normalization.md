# Explicit pcurve normalization execution slice

> Execute inline with executing-plans, TDD and verification-before-completion. No agents, Git initialization, original-file edits or change to the0.05mm target. This refines authorized P03 bounded healing, not S05 geometry/unbending.

**Goal:** provide an explicit processing import for the cut sample with reported raw/normalized facts and AP203 round-trip, while retaining raw inspection and strict export guards.

**Architecture:** `StepGateway.Import` stays raw. New `ImportForProcessing` invokes a copy-only `PcurveNormalizer` when exact validity fails. It never claims feature-preservation certification. STEP writer explicitly uses greatest entity tolerance for file uncertainty; clean re-import uses bounded metadata correction if necessary. Worker IPC remains raw ImportInspectSmoke.

**Tech stack:** selected Macad4.4.2193/OCCT7.9.1, C# net10 Windows x64. Evidence: [root cause](../../research-b001-pcurve-roundtrip.md). Spec permits reported before/after healing at P03 and withholds certification until P11/P12.

## Audited calls and ownership

- `BRepBuilderAPI_Copy(shape,true,false)`, `Shape()`; result is an independent TShape/geometry copy and individually IDisposable.
- `BRepLib_CheckCurveOnSurface(edge,face)`, `Perform/IsDone/MaxDistance`; measure all edge/face occurrences, including both oriented seam occurrences. Failure is a quality error.
- `BRepAdaptor_Surface(face).GetSurfaceType()`; release wrapper renames native GetType. BSplineSurface gets initial projection request `workingGuard/5`; analytic faces get native linear resolution. No type inference from face count/radius.
- `BRep_Tool.Curve(edge,ref first,ref last)`, `Surface(face)`; `GeomProjLib.Curve2d(curve,first,last,surface,ref tolerance)`. Null or reached approximation above requested budget is rejected.
- `BRep_Builder.UpdateEdge(edge,Geom2d_Curve,face,tolerance)` changes pcurve only; no3D curve or support-surface replacement. Rebuilds skip/reject seam edges (IsClosed(edge,face)); no invented periodic-branch repair.
- `BRep_Builder.UpdateEdge(edge,double)` / `UpdateVertex(vertex,double)` only change tolerance metadata. Measure all requirements before metadata mutation; reject requests above guard; propagate to endpoint vertices. After the operation require default+exact validity, same face count, one solid and positive volume.
- Existing audited SetIVal/IVal exports configure/query `write.precision.mode=1` before transfer. Native7.9.1 CheckPCurve may replace pcurves above `min(1,2*fileUncertainty)`. Greatest precision prevents the default1e-4 uncertainty from driving that replacement in the supplied case. Export/re-import facts must be tested; setting a parameter is not proof.

Headers: `debug_output/environment/official-sources/Macad-release-{BRep,BRepAdaptor,BRepLib,BRepCheck}.h`, release tagv4.4.2193. Sources at OCCT V7_9_1, as linked in research. All returned wrappers/builders/explorers are disposed independently; caller owns the normalized shape. Failed candidates are disposed without touching input.

## Contract and algorithm

Files: `src/Tube.Cad/PcurveNormalizer.cs`, `StepGateway.cs`, `NativeProfile.cs`, `src/Tube.Domain/NumericalPolicy.cs`, `tests/Tube.Checks/KernelChecks.cs`.

Expose `PcurveNormalizer.Normalize(TopoDS_Shape input,double maximumToleranceMm=NumericalPolicy.InitialMaxWorkingLinearMm)` -> disposable `NormalizedSolid { Shape,Report }`. Only positive finite guards<=initial0.005 are accepted. Move existing0.005 literal into the Domain constant without changing policy behavior.

Report has source/normalized SolidFacts, version, chosen guard, pcurve rebuild count, tolerance update occurrence count, maximum curve/pcurve discrepancy before/after, action rows with pair index/requested/reached approximation, and `GeometryCertified=false`. Diagnostic pair indexes are not persistent feature IDs. Report never substitutes for the P11 comparator.

1. Reject non-valid/non-one-solid/nonpositive input or source tolerance already above guard. Copy input.
2. Measure all occurrences; collect failures relative to stored tolerance and largest discrepancy.
3. If all required exact-derived tolerances fit guard, keep existing pcurves and correct metadata only. Otherwise rebuild every failing nonseam pcurve on the copy. Request native resolution for analytic supports, guard/5 for B-splines. Reject unsupported support/projection/seam, null, nonfinite or excessive reached approximation.
4. Re-measure every occurrence. For failing pairs use `max(currentTolerance,1.05*measuredDeviation+nativeResolution)`. Validate all required tolerances<=guard before applying metadata. Update edges/vertices, never reduce existing tolerances.
5. Require default/exact validity, unchanged face count, one solid, positive volume, max tolerance<=guard. Return candidate+before/after report; on failure dispose candidate and retain input. No tolerance/target escalation.
6. `ImportForProcessing(path)` first calls raw Import. If raw exact-valid return unchanged. Otherwise normalize, replace only the owned in-memory shape, retain `SourceFacts` and `Normalization`, append `ExplicitPcurveNormalizationApplied` and `NormalizedGeometryBoundUnverified`. Existing limitations (including raw exact failure) remain visible.
7. Normal product Export keeps the strict precheck and uses explicit greatest precision; no header rewrite. Test clean raw re-import plus processing import, record both. Raw imported metadata may still be exact-invalid; acceptance states normalized processing scope explicitly.

## TDD and verification

- [x] Add `GateA.ExplicitCutNormalizationRoundTrip`: raw cut exact=false; processing normalized exact=true/one solid/49 faces; raw facts preserved; report geometry certificate=false and rebuild count>0; max tolerance<=0.005. Export bent shape to unique artifact path, assert classic/mm, processing re-import exact=true and metadata-only normalization (no pcurve rebuild), volume drift<=1e-4mm3 as a smoke metric. Save both reports and raw re-import facts. Hash source before/after.
- [x] Add `GateA.NormalizationPreservesThreeDimensionalCurves`: normalized cut versus raw cut, same ordered edge/face occurrence count, compare BRepAdaptor_Curve bounded3D values at17 parameters within1e-9mm. This checks unintended3D changes; it is explicitly not a trimmed-domain/feature error certificate.
- [x] Add `GateA.NormalizationGuardRejectsWithoutMutation`: strict guard0.0001 rejects source already above guard, raw facts remain unchanged/exact=false; nonfinite/relaxed guard>0.005 rejected.
- [x] Add `GateA.ExactOriginalNeedsNoNormalization`: processing import original remains exact=true, normalization null, equal raw/source facts.
- [x] Run new cases before implementation: build fails for missing API (RED), preserve log. Implement minimum and rerun all four; fix only observed failures. Existing StrictCutValidityRemainsBlocked/raw client expectations remain unchanged.
- [x] Run Build.ps1 and Check.ps1 -Suite All. Expected implemented cases pass on net10 and net481 x86/x64; full GateA remains Incomplete until the genuine external fixture and explicit normalized cut acceptance review are recorded. Update status/bug/readiness with raw versus processing distinction. Do not open S05 or claim0.05mm certification.

Commands: existing pinned scripts from project root. Logs under `debug_output/environment/pcurve-normalization-*.txt`, artifacts in Runner's unique directory. No Git commit/worktree: project root has no repository.
