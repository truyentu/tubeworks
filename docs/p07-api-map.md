# P07/P07A API map — 2026-11-16

Version pair remains Macad4.4.2193/OCCT7.9.1. Additional APIs were inspected in
release-tag headers before use; no new runtime/toolchain/library was installed.

| Purpose | Verified API |
|---|---|
| Select full source face sets | Existing TopExp_Explorer, BRep_Builder.MakeCompound/Add |
| Proper rigid projection | Trsf.SetValues(3x4), BRepBuilderAPI_Transform(shape,trsf,true) |
| Analytic and3Dboundary enclosure | BRepBndLib.Add(shape,box,false) |
| World-space spline control nets | BRepAdaptor_Surface.Bezier/BSpline; Pole, Weight, Bounds |
| Enclose continuation without changing source | GeomConvert_BSplineSurfaceToBezierSurface; Patch, UKnots/VKnots; Geom_BezierSurface.Segment |
| Plane covers full projected footprint | BRepBuilderAPI_MakeFace(Pln,umin,umax,vmin,vmax) |
| Trimmed geometry directional extrema | BRepExtrema_DistShapeShape(faceCompound,planeFace,deflection), IsDone/NbSolution/Value |
| Diagnose extrema witness | SupportTypeShape1, PointOnShape1 |
| Native point-to-trimmed-face distance | BRepBuilderAPI_MakeVertex + BRepExtrema_DistShapeShape(vertex,faceCompound,deflection) |
| Surface/edge probes | BRepAdaptor_Surface.Value/FirstUParameter/etc; existing BRepAdaptor_Curve.Value |
| Scope boundary evidence | Existing SurfaceTopologyInventory, CarrierRecognizer, source face and actual edge-use IDs |

Audited headers are `debug_output/environment/official-sources/Macad-release-*.h`.
Official OCCT implementation snapshots and limitations:
[directional extrema research](research-p07-directional-extrema.md).

Call under `CadSession.Run`; native input must remain unchanged throughout.

```csharp
ScopeResult ScopeValidator.Validate(TopoDS_Shape solid, NumericalPolicy policy);
DatumResult DatumResolver.Resolve(TopoDS_Shape solid, NumericalPolicy policy,
    string sourceSha256, string startEndId = "A", double angularOffsetRad = 0);
DirectionalRange BoundedGeometry.Project(TopoDS_Shape fullFaces,
    Frame sourceAxisFrame, NumericalPolicy policy);
RegionComparison RegionComparator.Compare(TopoDS_Shape sourceRegion,
    TopoDS_Shape outputRegion, StationedTransform sourceToStraight,
    NumericalPolicy policy);
```

Scope derives fresh recognition and edge topology, enforces one solid/connected
closed boundary, rejects toroidal payload attachments and ambiguous owners, and
measures full payload clearance from adjacent interface planes. The result maps
every input face to one ordered source segment and groups full straight portions.
This is supported-topology validation, not proof that a future Boolean split is
correct or that every conceivable unsupported feature has a specialized diagnostic.

DatumResult stores real caller-validated source hash, A/B markers, selected end,
angular offset, provisional source segment indices, resolved lengths/stations,
proper transported frames and straight-only rigid transforms. RequireSourceHash
prevents reuse for a different input identity. Its caller is responsible for
binding the supplied hash to the actual imported source; no file path is inferred
from a native handle. DirectionalRange records native resolution, a null formal
maximum-error bound and its method. Native kernel success is not geometric proof.

Comparator always applies inverse(sourceToStraight) to output. Face compounds
avoid solid-interior zero-distance behavior. UV points are checked against the
trimmed source face; small faces get denser local grids when the3x3grid misses them.
Each direction records face coverage, edge-occurrence coverage, rejected UV
candidates, probe counts and observed maximum distance. The caller must supply
the intended region pair; this API does not infer arbitrary source/output region
correspondence or certify trim-loop equivalence.

Results are Rejected when observed displacement exceeds acceptance plus native
distance precision, otherwise Unverified. GeometryCertified is always false;
MaximumErrorUpperBoundMm is null. Counts, probes and observed minima never create
a successful accuracy certificate. Worker IPC remains import/inspect only.

Stable diagnostics added here: MultipleBodies, SurfaceOnly, NonSolidInput,
UnsupportedTopology, FeatureInBend, AmbiguousRegionOwnership,
FeatureTouchesInterface, UnresolvedExtrema, AmbiguousTerminalDatum,
DatumFrameMismatch, SourceHashMismatch, UnresolvedComparison, RegionOwnershipFailure;
recognition/import errors retain their established codes.
