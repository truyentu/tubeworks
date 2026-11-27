# P07 directional extrema and provisional comparison — 2026-11-16

Version lock: Macad4.4.2193 release f67b25223fe9f35219e1d1f43d8eb19284f79be9,
OCCT7.9.1. Runtime DLLs are unchanged. Source STEP files remain read-only.

## Authoritative evidence

The project NotebookLM query (conversation10dc5f93-70e6-43b2-bb61-03156fe9ae0a)
contains OCCT7.2 material, not the required7.9.1 APIs. Its directional-extremum
normal statement is incorrect: for regular S(u,v), Su·D=Sv·D=0 means normal
parallel D, rather than perpendicular D. Its single-wire heuristic cannot prove
feature-free bends with split periodic faces. Version-specific source was used.

Official source snapshots under debug_output/environment/official-sources:

- [BRepBndLib.cxx](https://github.com/Open-Cascade-SAS/OCCT/blob/V7_9_1/src/BRepBndLib/BRepBndLib.cxx)
- [BndLib_AddSurface.cxx](https://github.com/Open-Cascade-SAS/OCCT/blob/V7_9_1/src/BndLib/BndLib_AddSurface.cxx)
- [BRepAdaptor_Surface.cxx](https://github.com/Open-Cascade-SAS/OCCT/blob/V7_9_1/src/BRepAdaptor/BRepAdaptor_Surface.cxx)
- [Geom_BSplineSurface.cxx](https://github.com/Open-Cascade-SAS/OCCT/blob/V7_9_1/src/Geom/Geom_BSplineSurface.cxx)
- Release-tag wrappers Macad-release-{BRepBndLib,BRepExtrema,Geom,GeomConvert,
  TColgp,TColStd,BRepBuilderAPI,BRepAdaptor,Trsf}.h, inspected from the local git
  object matching the deployed release rather than current main.

## AddOptimal counterexample

The positive quadratic Bezier patch has pole grid x=5i,y=5j for i,j=0..2;
all pole heights are0 except center pole z40. Thus

```text
z(u,v) = 160*u*(1-u)*v*(1-v), u,v in[0,1]
max z =10 at(0.5,0.5); every boundary vertex and edge has z0.
```

Native BRepAdaptor_Surface.Value(0.5,0.5) returns10. In the locked runtime,
AddOptimal(false,false) returned9.600000099999999. This is an under-bound of
approximately0.4mm, not an acceptable datum even though the API is called optimal.
Reproduction: Datum.SurfaceInteriorAndTrimmedExtrema; failed summaries
20261115T182528947-133b7150d44a4198abf98bf921de8861 and
20261115T182831004-386e3e4727944b2a83b7c216b2f1c757.

The official AddGenSurf algorithm samples a degree-dependent grid plus separate
U/V half-grid lines, then refines near-extreme original grid points with PSO/Powell.
For this3x3patch the6x6grid misses the joint half/half peak. The near-extreme seed
condition need not refine that peak. The source establishes a numerical search,
not a certified bound. Do not reuse AddOptimal as a precise extrema oracle.
Existing SolidInspector bounding boxes remain inspection metadata; they are not
used as CutEnvelope extrema or0.05mm proof.

## Enclosing-plane formulation

Rigidly transform full terminal face compounds into a frame with tube axis along
localZ. Build an independent enclosure:

- Analytic plane/cylinder/cone/sphere/torus: audited BRepBndLib.Add(false).
- Positive-weight Bezier/B-spline: full world-space control-net convex hull.
- If a nonperiodic spline face UV rectangle extends beyond its knot domain,
  decompose a separate spline copy into Bezier knot patches, extend affected edge
  patches using Bezier.Segment and check every resulting weight remains positive.
  Never clamp face trim or change input geometry. Bound subdivision/control-net
  complexity and fail when a valid convex enclosure cannot be obtained.
- Include every3Dboundary edge separately. Exact-valid curve/surface parameter
  agreement still has entity tolerances; the source-cut plane maximum occurs on
  an edge about7.19e-6mm outside a surface-only enclosure. Native witness evidence
  reports IsOnEdge atz141.0045825731491, versus surface-box maximum141.00457538090492.
  Extending the actual edge geometry enclosure fixes this without changing source
  tolerances or acceptance limits. Diagnostic summary:
  debug_output/checks/20261116T050036569-b567a954dcd54ecdadf3107b07c8787f/summary.json.

The actual supplied cut has a UV lower bound about-7.305265516005051e-13 while
the spline domain begins at0. The continuation test also uses a nontrivial
linear B-spline rectangle U[-0.1,1.1] with z=10u, expected extrema[-1,11].

For a planeZ=L strictly below the enclosure and planeZ=H strictly above it,
covering the entire XYfootprint, minimum distances over a nonempty face union F
satisfy

```text
minZ(F) = L + dist(F,planeZ=L)
maxZ(F) = H - dist(F,planeZ=H).
```

The finite plane patch covers the complete footprint; use face compounds, since
solid-distance routines may report containment as zero. Distances are computed by
BRepExtrema_DistShapeShape on trimmed geometry, including face interiors/edges.
Native success and numerical resolution remain observations; no formal global
extremum error bound is asserted. Failure/inconsistent enclosure returns an error.

## Scope and comparison consequences

Payload components are assigned through actual shared topology, not proximity or
infinite support coincidence. Every carrier bend boundary must be its own skin
seam/split or an evidenced complete annular interface. Payload must belong to one
line and its entire axial range must be clear of adjacent interfaces by the
explicit NumericalPolicy.InterfaceClearanceMm. Scope validation does not certify
partition results; those require later native split and correspondence checks.

The provisional comparator measures source against inverse(output) in both
directions, using edge probes and UV probes filtered against the trimmed source
face. It compares surface unions rather than solid interiors. A deleted hole can
be detected by reverse coverage. A localized error between the fixed grid probes
can remain undetected, so every result lacks a global upper bound and is either
Rejected for observed over-limit displacement or Unverified. Sampling agreement,
topology counts and STEP schema/validity never establish maximum0.05mm accuracy.
