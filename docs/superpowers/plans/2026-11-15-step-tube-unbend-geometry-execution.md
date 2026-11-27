# Geometry execution plan — S05a support inventory

> Historical inventory slice. Bounded carrier ordering is now implemented in
> [P06 carrier chain](2026-11-16-step-tube-unbend-carrier-chain.md); see
> [verification](../../carrier-chain-verification.md). Statements below about an
> unopened Carrier suite describe this earlier slice, not current status.

> **For agentic workers:** Execute inline with executing-plans and TDD. No agents.

**Goal:** Extract every bounded face's support and group equivalent analytic
cylinder/torus supports without discarding B-spline/cut payload.

**Architecture:** Immutable managed snapshots in Tube.Domain; worker-only OCCT
extraction and explicit-policy grouping in Tube.Cad. This is the first discovery
subslice of P06, not an ordered carrier recognizer. GateA prerequisite passed in
`docs/gate-a-final-verification.md`. The existing approved design/implementation
authorization covers this refinement; no new product behavior or scope is added.

**Tech Stack:** Existing netstandard2.0 domain and net10 x64 CAD runtime;
Macad4.4.2193/OCCT7.9.1 only.

## Boundaries and dependency decisions

S05a opens support extraction/grouping only. Infinite support equivalence does
not imply bounded adjacency or one physical segment. Disconnected patches may
share one support. No line/arc ordering, OD/ID selection, datum, split, join or
accuracy certificate is emitted by these APIs. `Carrier` remains an unopened
acceptance suite; a separate `Support` suite reports this narrower milestone.

The remaining P06 graph slice must distinguish support identity from bounded
regions, derive interfaces from shared bounded edges/connectivity, require unique
inner/outer section pairing and two terminal ends, then order a single G1 chain.
Ambiguous branch/order/pairing must fail rather than choose the first candidate.
It must cover disconnected cut patches, close legs,180-degree bends and two ends
on the same support. Only after that slice and P07 scope/datum checks may P07A
comparator feasibility run. P08/P10 remain closed until P07A coverage is available;
bounded local splitting tools must be audited and specified before those APIs
are implemented. This staged refinement replaces treating all S05 geometry work
as one large coding authorization; it does not remove any downstream gate.

## API audit

See `docs/geometry-support-api-map.md`; headers are from release tag v4.4.2193,
not main. Existing wrappers dispose each explorer/current/cast/adaptor and each
gp_Cylinder/gp_Torus returned object. Snapshot contains copied values only.

## G01 — Immutable data model and extraction

Files: `src/Tube.Domain/SurfaceSupports.cs`,
`src/Tube.Cad/SurfaceSupportInventory.cs`, `tests/Tube.Checks/SupportChecks.cs`.

- [x] Add tests and wire `SupportChecks.Add(cases)` / `Support` in Program and
  Check.ps1. `Support` is included in All while Carrier remains NotRun.
- [x] Build once before implementation; save RED for missing snapshot/extractor.
- [x] Implement `AnalyticSurfaceSupport(kind,location,axis,radiusMm,majorRadiusMm=0)`;
  positive finite radius, unit unsigned axis with largest-magnitude component
  positive (XYZ tie order). Cylinder location becomes its closest axis point to
  world origin: `p - d * p.Dot(d)`. Torus keeps its actual center. MajorRadius is0
  for cylinder and positive for torus. No inference of physical carrier membership.
- [x] Implement `SurfacePatch(faceIndex,nativeType,support,uMin,uMax,vMin,vMax)`;
  preserve every face, including null analytic descriptor for planes, splines and
  other supports. Validate finite ordered parameter bounds; indices are scoped to
  this exact traversal/shape, not STEP entities or persistent IDs.
- [x] `Extract(TopoDS_Shape)` traverses FACE once and returns a read-only snapshot.
  Use restricted BRepAdaptor_Surface; Cylinder/Torus returned geometry includes
  placement. No shape edit, mesh, surface conversion or repair is performed.

## G02 — Grouping with explicit NumericalPolicy

- [x] Implement `Group(IReadOnlyList<SurfacePatch>,NumericalPolicy)` returning
  read-only `AnalyticSupportGroup` rows (representative plus face indices).
  Require unique face indices, non-null policy/patches and at most4096 patches,
  else `UnsupportedComplexity` for the size guard. Nonanalytic patches remain
  available in the original snapshot and do not enter analytic groups.
- [x] Pair equivalence requires same kind, radius difference within
  `RecognizeLinearMm`, unsigned axis angle
  `atan2(|a×b|,abs(a·b)) <= RecognizeAngularRad`. For cylinder, both symmetric
  perpendicular axis offsets must be within linear tolerance. For torus, center
  distance and major-radius difference must also satisfy linear tolerance.
- [x] Build the undirected pair-equivalence graph. Find connected components and
  require each component to be a clique. A-B/B-C within tolerance but A-C outside
  produces `AmbiguousSupportGrouping`, independent of input order. Do not let
  representative-only/first-match clustering accumulate tolerance drift.
- [x] Sort member indices and rows by the first local face index for reproducible
  serialization. Keep exact native descriptor values; grouping never averages
  geometry, alters radii or connects bounded regions.

Core matching computation (after kind/radius/angle checks):

```csharp
var delta = a.Location - b.Location;
bool positionMatches = a.Kind == AnalyticSupportKind.Cylinder
    ? delta.Cross(a.Axis).Length <= policy.RecognizeLinearMm &&
      delta.Cross(b.Axis).Length <= policy.RecognizeLinearMm
    : delta.Length <= policy.RecognizeLinearMm &&
      Math.Abs(a.MajorRadiusMm - b.MajorRadiusMm) <= policy.RecognizeLinearMm;
```

## G03 — Required oracles and commands

- [x] `Support.CutInventoryRetainsEveryFace`: processing-import cut alone;
 49 patches,12 torus patches,5 B-spline patches. All49 local indices unique.
  Grouped analytic supports include8 cylinder supports R16/17 and6 torus
  supports (CLR100,150,150, each with minor R16/17); cut cylinders R7.75893/R25
  remain independently represented. Snapshot is not a carrier graph.
- [x] `Support.OriginalPeriodicPatchesShareSupport`: original only;30 patches,
  8 cylinder groups and6 torus groups,2 face patches in each analytic group.
- [x] `Support.LocatedTrimmedSurfacesUseWorldCoordinates`: native MakeFace from
  cylinder/torus at (10,20,30), axis +Y; cylinder foot (10,0,30), torus center
  (10,20,30), radii17/100 and specified restricted UV ranges checked directly.
- [x] `Support.AxisSignAndOriginEquivalent`: same cylinder axis with origins
  separated along that axis and reversed direction groups once; torus reversed
  axis also groups once. Input rows remain unchanged.
- [x] `Support.NearbyDistinctSupportsRemainSeparate`: equal-radius parallel
  cylinders offset0.01mm and torus major radii100/150 remain separate under
  policy Create(0.0001,1e-7,1000,34).
- [x] `Support.ToleranceChainsAreAmbiguous`: radii17,
  `17+0.75*RecognizeLinearMm`, `17+1.5*RecognizeLinearMm`; all six input
  permutations must return `AmbiguousSupportGrouping`.
- [x] `Support.GroupingResourceAndIdentityGuards`: duplicate face index and
  >4096 patches rejected; no shape operations run for metadata-only grouping.

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Build.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Check.ps1 -Suite Support
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Check.ps1 -Suite All
```

Expected: build0 errors (existing bridge facade warnings recorded), Support7
cases pass; All remains exit2/Incomplete because Carrier through Recovery are
unopened. Verify original source hashes. Review numerical/ownership/coverage
inline and update readiness/checkpoint from actual reports. Do not mark P06 or
GateB complete from this slice.
