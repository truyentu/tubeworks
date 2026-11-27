# S05a support API audit

Product pair remains Macad4.4.2193/OCCT7.9.1. Release source tag v4.4.2193 at
f67b25223fe9f35219e1d1f43d8eb19284f79be9 was read with exact per-command safe.directory.
Missing promisor Git blobs were downloaded read-only; no native compiler was run.

| Operation | Exact release signature / value |
|---|---|
| Face traversal/cast | Existing audited TopExp_Explorer and ToFace(), both disposable |
| Restricted support | `BRepAdaptor_Surface(TopoDS_Face,bool)` with true |
| Native support type | `GeomAbs_SurfaceType GetSurfaceType()`; Cylinder/Torus/BSplineSurface/Plane values |
| Cylinder copy | `gp_Cylinder Cylinder()`; `Ax1 Axis()`, `Pnt Location()`, `double Radius()` |
| Torus copy | `gp_Torus Torus()`; `Ax1 Axis()`, `Pnt Location()`, `MajorRadius()/MinorRadius()` |
| Parameter rectangle | `FirstUParameter()/LastUParameter()/FirstVParameter()/LastVParameter()`; diagnostics of face restriction, not certified trim coverage/extrema |
| Axis value types | `Ax1.Location`, `Ax1.Direction`; Dir/Pnt.X/Y/Z, copied values |
| Synthetic placement | `Ax3(Pnt,Dir)` and `gp_Cylinder(Ax3,double)`, `gp_Torus(Ax3,double,double)` |
| Bounded analytic faces | `BRepBuilderAPI_MakeFace(gp_Cylinder,double,double,double,double)` and same overload for gp_Torus; inherited IsDone()/Shape() |
| Placed shape test | `Trsf(Vec)`, `TopLoc_Location(Trsf)`, `TopoDS_Shape.Moved(TopLoc_Location)`; returned wrappers disposable |

Header evidence in `debug_output/environment/official-sources/`:
`Macad-release-BRepAdaptor.h`, `Macad-release-gp.h`,
`Macad-release-Ax1.h`, `Macad-release-Ax2.h`, `Macad-release-Ax3.h`,
`Macad-release-BRepBuilderAPI.h`, `Macad-release-BRepPrimAPI.h`.
Placement extension: `Macad-release-TopoDS.h`, `Macad-release-TopLoc.h`,
`Macad-release-Trsf.h`, also read from the release tag.

Every returned gp/support/topology/adaptor wrapper is disposed. No OCCT object is
stored in the managed snapshot. Tests must exercise nonidentity placement and
restricted ranges, not infer semantics from the signature alone. Runtime evidence
is added after G03 passes; this audit does not authorize split/join APIs.
