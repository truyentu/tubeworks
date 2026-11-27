# S05b bounded topology inventory implementation plan

> Execute inline using executing-plans/TDD; no agents.

**Goal:** Link bounded face patches using native shared-edge identity and retain
every edge occurrence, without inferring connectivity from proximity.

**Architecture:** Add immutable domain snapshot values and a worker-only extractor.
Use the existing support inventory plus an OCCT indexed shape map. S05a verified;
this opens topology discovery only, not full P06 recognition or P08 splitting.

**Tech Stack:** Existing locked Macad4.4.2193/OCCT7.9.1 and project targets.

## API and identity audit

Release headers `Macad-release-{TopTools,TopExp,TopoDS,BRepAdaptor,gp,BRep}.h`
under `debug_output/environment/official-sources/` were inspected. Exact APIs:
`TopTools_IndexedMapOfShape()`, `int Add(TopoDS_Shape)`, `int Size()`;
`BRepAdaptor_Curve(TopoDS_Edge)`, `GetCurveType()`, `Circle()`,
`FirstParameter()/LastParameter()/Value(double)`;
`gp_Circ.Location()/Axis()/Radius()`; `BRep_Tool.Degenerated(edge)`.
All reference wrappers are disposable; point/axis fields are copied values.

Official OCCT7.9.1 `TopTools_ShapeMapHasher.hxx` explicitly compares shapes using
`S1.IsSame(S2)`. IndexedMapOfShape is the corresponding typedef. Identity includes
native TShape plus location, ignoring orientation. Sources were extracted from
the already-hashed official archive into `external/occt791-fixture-tool/OCCT-7_9_1/src/TopTools/`.
Do not use coordinate equality/tolerance to identify topological edges.

## T01 — Snapshot and extraction

Files: `src/Tube.Domain/BoundedTopology.cs`,
`src/Tube.Cad/SurfaceTopologyInventory.cs`, `tests/Tube.Checks/SupportChecks.cs`.

- [x] Add four Support tests below, run build RED for missing extractor/snapshot.
- [x] Implement immutable `CircularEdgeSupport(center,axis,radiusMm)`,
  `SurfaceEdgeUse(faceIndex,orientation)`, `BoundedEdge(index,nativeType,degenerate,
  firstParameter,lastParameter,startPoint,endPoint,circle,uses)` and
  `SurfaceTopologySnapshot(patches,edges)`. The four range/point properties are
  nullable only for degenerate edges. Preserve every oriented edge use; FaceIndices
  is a distinct sorted projection of Uses. IDs are local to this exact snapshot.
- [x] `SurfaceTopologyInventory.Extract(shape)` calls support extraction and then
  traverses faces/edges in the same unmodified shape under CadSession. For each
  edge, `id = map.Add(edge)-1`; first encounter copies curve metadata, all
  encounters append face/edge-orientation use. The map owns native shape keys
  until disposed. No source geometry is changed.
- [x] Preserve degenerate edges without constructing a 3D adaptor. For other
  edges require finite ordered parameter limits and copy endpoint values.
  For circles copy center/axis/radius; other native types stay represented.
  Endpoints/ranges do not imply certified curve or trim coverage.
- [x] Guard4096faces,16384unique edges,65536edge uses with
  `UnsupportedComplexity`. Enforce unique contiguous edge IDs and valid face IDs
  before publishing snapshot; no hidden tolerance-based merging.

## T02 — Oracles and checks

- [x] `Support.CutBoundedTopologyAccountsForAllUses`: cut-only processing import,
 49faces,138unique edges,276oriented uses, all edges used twice;5spline faces
  remain present. Actual shared cylinder/torus boundaries contain36circular
  edges, each with radius equal to the cylinder radius and torus minor radius.
  Serialize snapshot into the unique kernel run directory.
- [x] `Support.OriginalBoundedTopologyAccountsForAllUses`: original input,
 30faces,72unique edges,144uses, all edges used twice,36circular cylinder/torus
  boundaries. These expected counts are independently recorded in immutable
  source STEP inspection, not computed by the extractor under test.
  Correction during execution: the initial24boundary-arc expectation assumed
  two semicircles per ring. Independent source Part21 face/loop/edge traversal
  confirmed36shared boundaries in both originals. The test now cross-checks
  native adjacency against that separate source graph; no production change was
  needed for this oracle correction.
- [x] `Support.CoincidentSolidsKeepDistinctTopologyAndSeams`: compound containing
  two independently constructed identical radius17,height200 cylinders; expect
 6faces,6unique edges,12uses. Each cylinder seam has2uses on the same face,
  demonstrating occurrence preservation and identity-based deduplication. Two
  geometrically coincident independent cylinders must not share an edge ID.
- [x] `Support.DegenerateSphereEdgesRemainAccounted`: audited native
  `BRepPrimAPI_MakeSphere(double)` yields one spherical face and two degenerate
  polar edges. Preserve both with uses and null 3D curve metadata.

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Build.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Check.ps1 -Suite Support
```

Expected11Support cases pass. Review native map ownership and use coverage;
update readiness/checkpoint using actual report. No centerline graph, curve-loop
order, annular fullness, bend feature scope or0.05mm bound is claimed here.
Full P06 will consume this adjacency in a separately specified graph slice.
