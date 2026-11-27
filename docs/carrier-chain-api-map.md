# P06 carrier chain API map — 2026-11-16

Runtime remains the locked Macad4.4.2193/OCCT7.9.1 pair; native signatures were
read from release tag v4.4.2193 before coding. No new dependency was installed.

| Operation | Audited API / evidence |
|---|---|
| Bounded world-space surface values | `BRepAdaptor_Surface.Value(double U,double V)` |
| Parametric direction | `D1(double U,double V,ref Pnt,ref Vec,ref Vec)`; sign from world-space `k dot (radial cross D1U)` |
| Cylinder bounded station interval | Projections of restricted Value(umin,vmin/vmax) on canonical support axis |
| Torus bounded angular interval | Restricted U width plus world radial start and D1U sign, re-expressed in common support frame |
| Shared boundary identity | Existing SurfaceTopologyInventory, OCCT IsSame map and every oriented edge use |
| Native hollow fixtures | Ax2 cylinder, Ax2 torus(R1,R2,angle), two-shape BRepAlgoAPI_Fuse/Cut |

Release header evidence is in `debug_output/environment/official-sources/`:
`Macad-release-BRepAdaptor.h`, `Macad-release-gp.h`,
`Macad-release-BRepAlgoAPI.h`, `Macad-release-BRepPrimAPI.h` and existing topology maps.
Native fixture tests exercise quarter, half,225degree and nonplanar/close-leg cases;
the source cut independently exercises split periodic faces and transformed axes.
Additional native fixtures verify merged/separated torus U intervals and a
9segment chain whose terminal lines share one infinite support but remain distinct
bounded regions. The Carrier suite has16cases; results are in
[verification](carrier-chain-verification.md).

Public production entry point:

```csharp
CarrierChain CarrierRecognizer.Recognize(TopoDS_Shape processingSolid,
    NumericalPolicy policy, bool reverse = false);
```

Call inside `CadSession.Run`. Input must already be one default/exact-valid solid;
use the explicit processing import if required. Policy must cover the inspected
entity tolerance. Its NominalOd scales angular tolerance; the recognizer infers
OD/ID from paired skins and never forces a selected section radius from that value.
The caller retains the unchanged native solid. All returned state is managed.

Observation/region APIs support bounded recognition research:
`CarrierObservationReader.Read(shape,policy)`, `CarrierRegions.Build(observation,policy)`,
and `CarrierRegions.CenterlinesCorrespond(regionA,regionB,policy)`. The latter is
recognition correspondence, not equality of solids, cuts or certified geometry.
Support-range rectangles can conservatively bridge cut patches; final material
scope/trim coverage still belongs to P07/P07A. Resolved axial/angular gaps separate
distinct regions of the same infinite support.

Ring assembly uses common circle coordinates and signed parameter spans, checks
native endpoint consistency, then independently measures missing and duplicate
angular coverage. Working angular tolerance is linear recognition tolerance
divided by circle radius. This working consistency test is not0.05mm certification.

Bounded skin components form alternating line/arc paths. Exactly one paired
inner/outer candidate is required; a stepped bore yields AmbiguousCarrier.
Section radii and interface-circle groups obey pairwise consistency checks;
there is no averaging or first-match candidate selection. Torus correspondence
also checks occupied angular interval, because opposite semicircles share their
endpoints and sweep magnitude. Pair orientation is aligned without mutating other
candidates; proper unit tangents and G1 are checked after ordering.

Stable current diagnostics include InvalidSolid, QualityFailure,
NonAnalyticCarrier, DamagedAnnularInterface, BranchCarrier, CarrierNotFound,
AmbiguousCarrier and existing UnsupportedComplexity/ambiguity grouping errors.
Scope-specific classification of arbitrary bend features remains P07 work.

`CarrierChain` contains ordered segments, paired interface evidence, source patches
and all payload face IDs. Terminal external endpoints/lengths are null. There is
no total developed length. Ordering is provisional and optionally reversible;
CutEnvelope A/B/angular datum are unresolved. ScopeValidated, GeometryCertified
and TerminalDatumResolved remain false. Worker IPC capabilities remain import/
inspect smoke until later pipeline integration; no machine/UI action is added.
