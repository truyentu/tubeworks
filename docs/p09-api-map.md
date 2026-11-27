# P09 API map

Selected stack: Macad4.4.2193 release f67b25223fe9f35219e1d1f43d8eb19284f79be9,
OCCT7.9.1, worker-only net10. Existing DLLs and numerical policy remain pinned.

| API | Use and checked convention |
| --- | --- |
| `Trsf.SetValues(12 coefficients)` | 3x4 row-major affine matrix; rows R,S,T and translations -R.O,-S.O,station-T.O |
| `Trsf.Value(row,col)`, `Inverted()`, `ScaleFactor()`, `IsNegative()` | Persist actual native forward/inverse matrices; require proper unit scale |
| `BRepBuilderAPI_Transform(shape,trsf,true,false)` | Copy-producing transform of complete straight solid, no mesh copy; retain builder/history |
| `ModifiedShape(subshape)` | Native identity history; reapply original occurrence orientation for faces/wires/edges/vertices |
| `Geom_Circle(Ax2,radius)`, `MakeEdge(curve)`, `MakeWire(edge)` | Create complete circular outer and reversed inner annulus wires |
| `MakeFace(Pln,outer,true)` / `Add(inner)` | Finite annular domain at developed start station |
| `BRepPrimAPI_MakePrism(face,Vec,true,true)` | Extrude annulus by ideal CLR arc length; canonical cylindrical walls; no Boolean/fuzzy/healing operation |
| `BRep_Tool.Surface/Curve/CurveOnSurface`, BRep adaptors | Validate independent surface/3D curve copies, parameter ranges, occurrence metadata and bounded trims |
| `Geom_RectangularTrimmedSurface`, `GeomConvert.SurfaceToBSplineSurface` | Enclose finite line/BSpline/Bezier-basis extrusion on an independent conversion; exact control-net formula in GeomConvert_1.cxx |

Release wrapper does **not** expose `BRepAlgoAPI_Cut.SetFuzzyValue`; do not guess a
setter or claim its native default is zero. P09 therefore uses annular prism
construction, which needs no Boolean operation. Join/fuzzy policy is still P10.

`BRepTools_TrsfModification::NewCurve2d` unwraps Geom2d_TrimmedCurve before
SameRange. P09 checks edge interval independently, normalizes only enclosing
trim wrappers and compares the full nonplanar basis representation. Planar
pcurves can be regenerated; no bit-identical planar coefficients are claimed.
No sampling fallback is used to approve a changed stored nonplanar basis.
Extrusion U continuation outside a nonperiodic basis domain rejects before
constructing a trimmed surface or running conversion. GeomConvert can clamp
such bounds, and the native rectangular-trim constructor can throw. General
extrusion bases with an approximation fallback are also rejected.

Public entry point:

```csharp
using (var tube = TubeUnbender.Unbend(processingShape, policy, sourceSha256,
                                     startEndId: "A", angularOffsetRad: 0))
{
    var report = tube.Report; // managed immutable pre-fuse observations
    var pieces = tube.Pieces; // selected datum traversal order, not source order
    tube.Verify();           // recheck actual source and pre-fuse pieces
}
```

Call under `CadSession`. Result owns partition, output solids and transform
histories; piece Shape/SourceRegion handles are borrowed and read-only. Use
copy-producing operations downstream. Source region IDs map through
`DatumSegment.SourceSegmentIndex`. Line FaceMap identifies local region and
output face indices plus original source face or partition cap ID. Arc faces
are replacements, with empty rigid face maps and no rigid pose for the whole arc.
Reports retain forward/inverse matrices and shape fingerprints. A modified
source/region/output is rejected instead of validating against a mutable cache.

Scope: proper rigid straight copies and ideal straight bend replacements only.
Comparator is provisional (face and edge observations, null continuous bound),
report status Unverified, Joined=false, GeometryCertified=false. No assembled
solid, STEP publication, stock recovery or manufacturing compensation.
