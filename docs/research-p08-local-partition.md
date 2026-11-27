# P08 local partition research — 2026-11-16

Selected runtime: Macad4.4.2193/OCCT7.9.1. NotebookLM notebook
`b9438774-8fa9-4a93-8d0b-99a18ee704db`, query `66bb82c3d844`, conversation
`10dc5f93-70e6-43b2-bb61-03156fe9ae0a` supports general B-rep graph/face/ring
construction but contains OCCT7.2 material, no 7.9.1 API evidence or citations in
this response. It is background, not an implementation authority.

Do not adopt its unsupported complexity/zero-tolerance-growth guarantees. Its
Euler/sphere statement for a capped hollow tube is incorrect (a simple annular
solid has genus-one boundary), and arbitrary extrude/bevel cuts need not align
radially between inner and outer skins. Outer/hole wire-orientation heuristics
also do not establish periodic face trim. Preserve the actual full B-rep instead.

## Official implementation evidence

Read-only release snapshots are in `debug_output/environment/official-sources/`:

- [BRepTools_CopyModification.cxx](https://github.com/Open-Cascade-SAS/OCCT/blob/V7_9_1/src/BRepTools/BRepTools_CopyModification.cxx):
  NewSurface/NewCurve/NewCurve2d share geometry when copyGeom=false and preserve
  placement, tolerances, parameters and continuity; new topology is independent.
- [BRepBuilderAPI_Copy.cxx](https://github.com/Open-Cascade-SAS/OCCT/blob/V7_9_1/src/BRepBuilderAPI/BRepBuilderAPI_Copy.cxx):
  copy framework and ModifiedShape history from BRepBuilderAPI_ModifyShape.
- [BRepLib_MakeFace.cxx](https://github.com/Open-Cascade-SAS/OCCT/blob/V7_9_1/src/BRepLib/BRepLib_MakeFace.cxx):
  explicit plane/wire overload initializes a new plane face and adds the wire.
  Inside=false avoids CheckInside reversing a wire. Adding a wire does not mutate
  its original edges. In contrast the wire-only overload updates tolerances and
  calls SameParameter; avoid that overload here.
- Macad release f67b25223fe9f35219e1d1f43d8eb19284f79be9 BaseClass.h:
  Equals compares native pointers, permitting geometry-handle identity checks.
  Current-main BaseClass differs; use the downloaded release snapshot.
- `BRepTools_Modifier.lxx` returns the stored identity-map entry; it does **not**
  restore a query occurrence's orientation. `BRepTools_Modifier.cxx` canonicalizes
  copied vertices to FORWARD and rebuilds occurrence orientations explicitly.
  A native Bend180 regression exposed the initial verifier's incorrect assumption.
  Reapply each original occurrence's orientation after ModifiedShape for faces,
  wires, edges and vertices; never infer an occurrence orientation from the map.
- Native copy can turn an unstored generated planar pcurve into a stored pcurve:
  the original sample exposes generated/stored circles with identical bounded
  parameters. This is cache metadata, not a changed cut. Compare complete exact
  2D representations (analytic axes/radii, spline/Bezier coefficients, nested trim)
  for originally generated plane pcurves and report caching counts. Existing stored
  pcurves must retain native handle identity. Unknown generated representations
  fail; finite probes are not a replacement. A mutation changes a cached circle's
  radius without touching the original source and must fail correspondence.
- `TopoDS_Builder.cxx` confirms Add requires a free parent. Adversarial fixtures
  explicitly unlock only copied output shells before adding foreign/reversed faces.
- `BRepGProp.cxx` uses a per-shell roughBaryCenter integration origin; default
  VolumeProperties selects nonadaptive integration. On the supplied cut the
  default source volume142572.85578546498 versus sum142572.24144645125mm3 differed
  by about0.61434mm3 despite complete unchanged boundary lineage and cancelled caps.
  Investigate with the official adaptive overload at1e-6/1e-8 and retain both
  observations. Estimated quadrature error and volume are diagnostics, not a
  material-correspondence or0.05mm certificate; do not increase geometric tolerances.

The adaptive run did not resolve absolute volume: at Eps1e-8 the cut source/sum
difference remained about-0.13781652mm3, and OCCT reported source relative error
4.42e-7 (greater than requested). Do not present that as a converged oracle.
The official common-plane `VolumePropertiesGK` overload evaluates the same signed
face fluxes against a fixed plane; use Z=0, IsUseSpan=true, CGFlag/IFlag=false,
OnlyClosed=true, SkipShared=false. At Eps1e-8, source142572.33234103836 and
sum142572.33234103833mm3 differed by-2.91e-11mm3. Original difference was-8.73e-11mm3.
This shows face/cap flux accounting with a common reference, not absolute-volume
accuracy: the cut source value itself changes about0.022mm3 between Eps1e-6/1e-8,
and reported error remains above requested. Approximate trimmed boundaries and
integration/reference effects are not separated by this experiment. Preserve all
methods' values/errors; do not equate numerical cancellation with a proof bound.

Detailed diagnostic evidence:
`debug_output/kernel-checks/20261116T055919784-ddb05c803ff04a94818d568b869487e2/3dtube_cut.STEP.volume-diagnostic.json`.

## Boundary argument and limits

Let F be the oriented source boundary faces and F_i their disjoint topology-owned
sets. Each paired interface cap C_k is added once with each orientation. Then
the reconstructed exterior boundary is obtained by cancelling C_k and -C_k:

```text
sum oriented boundary(region_i) = sum F_i + sum(C_k - C_k) = F.
```

This argument requires **actual face/wire/edge correspondence**, exact native
ring boundaries, correct cap domains and manifold valid region solids. Counts,
similar volume or spatial proximity do not establish those premises. Verification
must inspect the original source through copy history, rather than comparing a
candidate only against another reference to its own mutated topology.

Native ring extraction avoids intersecting a nearby leg: no global cutting plane
is used. It is scoped to the P07-supported topology; it is not a general B-rep
splitter. Geometry handles are shared read-only, so downstream code must continue
using copy-producing operations and respect CadSession lifetime/locking.

P07A numerical observations supplement structural correspondence. They still lack
continuous maximum-error bounds. P08 does not certify copied geometry, new caps,
unbend/joins or STEP export to 0.05mm; those remain later gates.
