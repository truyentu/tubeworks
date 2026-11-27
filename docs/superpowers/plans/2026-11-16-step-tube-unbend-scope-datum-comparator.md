# P07 scope/CutEnvelope and P07A provisional comparator plan

> Execute inline with executing-plans and TDD; no agents or Git root. This is an
> execution refinement of the approved spec §§2,5,6,7 and master P07/P07A under the
> user's continuation authorization. Do not partition, unbend or operate hardware.

**Goal:** Validate supported face ownership and bend/interface clearance, resolve
CutEnvelope endpoints/stations/frames, then measure bounded-region correspondence
without mistaking sampling for maximum-error certification.

**Architecture:** A fresh scope run binds native topology to recognition; payload
components attach to exactly one line. Full face compounds are projected in local
frames using minimum distances to enclosing planes, including curve/surface interiors.
Analytic/control-net enclosures also include every3Dboundary curve. Datum retains kernel resolution, source hash and
Unverified geometry status. Comparator inverse-transforms output into source
coordinates, measures bidirectional probes against face compounds and reports
coverage gaps with a null maximum-error upper bound.

**Tech stack:** Locked Macad4.4.2193/OCCT7.9.1; existing netstandard2Domain/net10Cad.

## Research and API lock

NotebookLM b9438774-8fa9-4a93-8d0b-99a18ee704db query conversation
10dc5f93-70e6-43b2-bb61-03156fe9ae0a has OCCT7.2 material, not7.9.1 or AddOptimal.
Its claim that directional extrema have normal perpendicular to projection is
incorrect: interior extrema satisfy Su·D=Sv·D=0, so regular normal is parallel D.
Do not use its wire-count heuristics as proof for periodic split faces.

Release wrapper headers read from local git object f67b25223fe9f35219e1d1f43d8eb19284f79be9:
Trsf.SetValues, BRepBuilderAPI_Transform(shape,trsf,true), MakeFace(Pln,...),
MakeVertex(Pnt), BRepExtrema_DistShapeShape(shape1,shape2,deflection), IsDone,
Value, BRepAdaptor_Surface.Value, native face/edge explorers and BRep_Builder.
Sources: debug_output/environment/official-sources/Macad-release-*.h.
Official OCCT V7_9_1 BRepBndLib.cxx was fetched read-only: AddOptimal uses geometric
edge extrema, surface UV bounds and face-interior extrema/trim classification.
Runtime regression found AddOptimal under-bounds a quadratic Bezier peak by0.4mm.
It is therefore not used for CutEnvelope. The replacement enclosing-plane method
and continuation/control-net API audit are in
[research-p07-directional-extrema.md](../../research-p07-directional-extrema.md).
Neither method is claimed to give a formal global0.05mm certificate.

## Task1: RED regression contract

Files: tests/Tube.Checks/{ScopeChecks,DatumChecks,ComparatorChecks}.cs;
modify Program.cs and scripts/Check.ps1 to register Scope/Datum/Comparator suites.

- [x] Add test bodies before production; Build.ps1 failed on missing APIs.
- [x] Scope: supplied ori/cut account all faces once, retain5splines; native holes
  on straight pass; torus-only hole fails FeatureInBend; near-interface clear hole
  passes, touching/damaging interface fails. Reject disconnected/multiple solids
  and face-only shapes with explicit reasons. Check no source mutation.
- [x] Datum: straight length200, native quarter-bend length200+50pi; nonplanar and
  reverse A/B keep total length/proper frames. Source hash mismatch fails.
  Bezier surface with all boundary vertices at z0 and interior maximum z10 must
  return max10; circle extrema between vertices and trimmed spline tests exercise
  full bounded geometry. Original reference length1505.309593mm is an independent
  rounded oracle; cut endpoints remain observations, not reconstructed stock.
- [x] Comparator: identity and nonidentity rigid-pose roundtrip near zero;
  normal shifts0.02/0.06mm report expected measured deviations and reject known
  over-limit displacement. Deleted through-hole and localized spline perturbation
  cannot be Verified. Every result has explicit face/edge/probe coverage and null
  global maximum-error upper bound until a certifying algorithm exists.

## Task2: geometry access and scope

Files: src/Tube.Cad/{BoundedGeometry,ScopeValidator}.cs;
src/Tube.Domain/ScopeModel.cs.

- [x] Select complete native faces by snapshot index into owned compounds; never
  mutate input. Rigidly project into a local frame before enclosing-plane distances.
  Finite bounded results required; expose method/native resolution, no proof bound.
  Enclose full surface control nets and3Dedge geometry. For nonperiodic continuation,
  extend independent Bezier knot patches and require positive weights; never clamp
  source UV. Retain explicit bounds/plane-witness diagnostics on inconsistent results.
- [x] Require one exact-valid connected solid boundary and a unique carrier.
  Check every torus edge is same-skin seam/split or an evidenced annular ring.
  Payload connected components must attach only to one straight segment. Reject
  bend attachment, multiple-line ambiguity and unowned/disconnected components.
- [x] Evaluate whole payload-component axial bounds in that straight's frame;
  require strict InterfaceClearanceMm from each existing adjacent interface.
  Save all line face sets and source face ownership. Scope result is immutable.

## Task3: CutEnvelope and stationed frames

Files: src/Tube.Cad/DatumResolver.cs; src/Tube.Domain/DatumModel.cs.

- [x] Resolve fresh scope internally. Bent terminal envelopes use outward tangents
  from actual interfaces; straight-only uses both extrema of its full face set.
  A/B marker order uses rounded0.001mm XYZ, full precision secondary order,
  unresolved ties fail. Source SHA256 is required and stored; reload mismatch fails.
- [x] Select A/B, initialize source+Z/+X frame with angular offset, iterate line/arc
  in chosen orientation and transport proper frames. Save start/end stations,
  source segment IDs, terminal lengths and total CLR*abs(angle) developed length.
  DatumResolved is kernel-computed; GeometryCertified remains false.

## Task4: provisional comparator

Files: src/Tube.Cad/RegionComparator.cs; src/Tube.Domain/ComparisonModel.cs.

- [x] Inverse transform output with source->straight T; compare surface compounds,
  never distance to solid interiors. Sample bounded edges and face UV grid points;
  accept a face point only after native point-to-trimmed-face distance check.
- [x] Measure both directions using native point-to-surface minimum distances.
  Report observed max, numerical distance precision, face/edge counts, sampled
  face/edge counts, rejected grid candidates, coverage gaps, topology diagnostics.
  Return Rejected for observed over-limit deviations; otherwise Unverified.
  Global upper bound stays null; probe/volume/count agreement never yields Verified.

Additional regressions: native rounded terminal crown atz100.5 versus all vertices
<=100; spline continuation U[-0.1,1.1] with independent extrema[-1,11]; actual cut
re-imported/reversed with the same real source hash; interface clearance0.02mm pass
and0.002mm reject under an explicit0.008mm numerical clearance policy.

## Task5: verification and handoff

- [x] Run build and individual Scope/Datum/Comparator suites; fix actual causes.
- [x] Review inline, run All once after relevant passes; exit2 persists for unopened
  Partition/Unbend/Validation/RoundTrip/Recovery. Recheck immutable source hashes.
- [x] Save native fixtures/results, API map/limitations, verification report;
  update PROJECT_STATUS/readiness/master checkboxes according to actual coverage.
  Remaining master P07 fixture/catalog breadth and formal certification stay explicit.

Commands: powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Build.ps1;
scripts/Check.ps1 -Suite Scope / Datum / Comparator / All.
