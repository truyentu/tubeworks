# P06 carrier chain implementation plan

> Execute inline with executing-plans/TDD. No agents. Existing approved spec and
> implementation authorization cover this geometry refinement. No Git repository
> exists at the root; do not initialize one or create a worktree.

**Goal:** Recognize a unique paired inner/outer open line/arc chain from one
processing-imported cut solid, retaining bounded face ownership and payload.

**Architecture:** Native range reader + immutable managed observations;
circle-interval math; bounded support regions; shared-edge rings; paired skin
chains. Return provisional ordering with unresolved terminal datum. Native shape
is unchanged. P07scope/CutEnvelope and P07Acomparator remain separate prerequisites
for partition/unbend. This slice does not export straight STEP or certify0.05mm.

**Tech stack:** Existing Macad4.4.2193/OCCT7.9.1, net10x64 Cad and netstandard2Domain.

**Verified checkpoint:** Carrier16/16; full implemented regression81passed,
0failed. All exits2/Incomplete for unopened downstream suites. Build0errors,
6known bridge warnings; net481x86/x64 builds0warnings. See
[verification](../../carrier-chain-verification.md). Checkboxes below record this
slice only; P07/P07A and downstream gates remain open.

## Audited additional APIs

Release `Macad-release-BRepAdaptor.h`: `Value(double,double)` and
`D1(double,double,ref Pnt,ref Vec,ref Vec)`; outputs include face placement.
Existing topology snapshot stores circles/curve ranges/startpoints in world space.
Release `Macad-release-BRepAlgoAPI.h`: two-shape Fuse/Cut constructors;
release `Macad-release-BRepPrimAPI.h`: Ax2 cylinder and Ax2 torus(R1,R2,sweep).
Fixtures use these only in isolated CAD tests. No source/compiler/toolchain change.

## Structures and bounded-region rules

Files: `src/Tube.Domain/{AngularCoverage,TubeModel}.cs`,
`src/Tube.Cad/{CarrierObservationReader,CarrierRegions,CarrierInterfaces,CarrierRecognizer}.cs`,
`tests/Tube.Checks/{CarrierChecks,CarrierFixtureBuilder}.cs`;
modify Program/Check.ps1 to open Carrier suite.

- [x] Add test bodies below before production implementation; build RED missing APIs.
- [x] `AngularSpan(start,sweep)` supports signed spans through2pi. Normalize/split
  at0; compute union components on S1 and gap/overlap lengths using a sweep of
  endpoints. Ring coverage requires total gap AND total overlap <=explicit angular
  recognition tolerance. Summed length alone is insufficient. Face interval union
  allows overlaps because split periodic faces may cover the same centerline range.
- [x] `CarrierObservationReader.Read(shape,policy)` returns topology + per-face
  bounded support intervals. Cylinder bounds come from projection of native
  `Value(umin,vmin/vmax)` onto canonical axis. Torus start radial vector is native
  Value(umin,vmid), projected into its plane; sign comes from
  `sign(k dot (radial cross D1U))`, width is umax-umin. Use common Frame.Initial
  coordinates for each support; require ring-torus CLR>minor radius and finite
  resolved ranges. These UV projections are conservative range observations, not
  terminal CutEnvelope extrema or certified full face coverage.
- [x] Group equivalent supports using existing explicit-policy clique rule, then
  split each into connected bounded interval components. Cylinders use axial
  intervals; tori use angular union components. Distinct coaxial portions with a
  resolved axial gap remain distinct regions. Merge touching/overlapping patch
  ranges so disconnected cut patches on one support can belong to one region.
  Keep all contributing face indices; reject unresolved component ownership.
- [x] For each actual shared cylinder/torus edge require: analytic circle; section
  radius agrees with both supports; circle normal agrees with cylinder axis;
  center is on cylinder axis and torus CLR circle; circle normal agrees with torus
  tangent. Use explicit linear/angular policy. Reject damaged interface geometry
  rather than synthesizing a link. Group edge pieces by bounded-region pair and
  matching circle center/axis (pairwise-clique clustering, no tolerance drift).
- [x] Assemble each ring in a common circle frame using StartPoint and signed
  `(LastParameter-FirstParameter)` from its native Circle.Axis. Check endpoint
  consistency. Require one gap-free/overlap-free ring within working tolerance.
  Emit physical ring plus bounded cylinder/torus IDs and original edge IDs.
- [x] Build skin connected components from rings. A bent skin chain has2terminal
  line regions degree1; other lines/arcs degree2, arcs exactly2distinct endpoints;
  no cycle/branch. Singleton line skin is allowed for straight tubes. Every node's
  section radius must agree pairwise within policy. No first-candidate selection.
- [x] Pair two skin chains only when ordered centerline region geometry and shared
  interface centers correspond, with distinct consistent inner/outer radii.
  Match both traversal orientations and require exactly one candidate pair.
  Additional cut cylinders lacking a paired chain remain payload. More than one
  pair =>AmbiguousCarrier; no pair=>CarrierNotFound (branch=>BranchCarrier).
- [x] Order from lexicographically smaller terminal interface center as a
  provisional graph convention, with `reverse=true` option. This is not A/B
  CutEnvelope datum. For arcs use the actual bounded angular component width,
  including180deg and >180deg; signed traversal is selected by endpoint ownership.
  Derive oriented tangents and require G1 with adjacent lines. Internal line
  endpoints are shared interface centers. Terminal line external endpoints and
  lengths are null, never source vertices or reconstructed missing stock.
- [x] Return `CarrierChain` with OD/ID, ordered segments, inner/outer face IDs,
  source patches and payload IDs. All source faces are accounted for exactly once
  as carrier or payload; keep5spline faces. `ScopeValidated`, `GeometryCertified`,
  `TerminalDatumResolved` remain false. No total developed length is returned.

Core arc traversal, after matching which bounded endpoint is entered:

```csharp
var sweep = entersAtComponentStart ? region.SweepRad : -region.SweepRad;
var tangent = region.Support.Axis.Cross((start - region.Support.Location).Normalize(policy.BaseMm))
    * Math.Sign(sweep);
var length = region.Support.MajorRadiusMm * Math.Abs(sweep);
```

## Mandatory tests and independent oracles

- [x] `Carrier.CutOnlyRecognizesFourLinesThreeArcs`: only cut shape passed into
  recognizer; OD34/ID32; seven alternating segments;6paired interfaces; all49faces
  accounted;5spline payload faces; terminal length/endpoints unresolved.
- [x] `Carrier.MatchesRoundedReferenceRadiiAngles`: CLR100,150,150 and angles
 48.4324660806,70,89.259448degrees within1e-5degree (geometry tolerance comparisons
  remain policy-driven in production). Check rigidly known source interface data
  only as a test oracle, never recognizer input.
- [x] `Carrier.SplitPeriodicFacesEquivalent`: ori/cut centerline graph agrees for
  bends and internal lines despite different cut/payload topology; no assertion
  that cut total length equals original1505.309593mm.
- [x] `Carrier.CutCylinderNotCarrier` and `Carrier.BSplineCutAllowed`: selected
  carrier radii only16/17; R7.75893/R25 and all splines retained as payload.
- [x] `Carrier.RingUnionDetectsGapAndDuplicate`: two half-circles=>full;
  duplicate first half +missing second=>gap and overlap despite same total length;
  seam wrapping/reversed axis spans produce correct union.
- [x] `Carrier.BoundedCoaxialRegionsRemainSeparate`: native independent cylinder
  face patches on same support at axial[0,100] and[200,300] stay separate; matching
  split U patches on each region merge. No topology proximity merge across gap.
- [x] `Carrier.NativeQuarterHalfAndLargeBends`: native hollow 3portion fixtures,
  R100, angles90/180/225deg, line lengths100 on each end, OD34/ID32. Independent
  analytical volume =pi*(17²-16²)*(200+R*angle); require exact-valid one solid before
  recognition. Native fuse/cut recipe uses torus axes center(R,0,0), normal+Y,
  Xdir-X; first line start(0,0,-100),axis+Z; end point
  (R-R*cos(angle),0,R*sin(angle)), tangent(sin(angle),0,cos(angle)).
- [x] `Carrier.ReverseTraversalKeepsGeometry`: reversed chain flips tangents and
  signed sweeps, same bounded face ownership/physical radii and internal lengths.
- [x] `Carrier.NativeCloseLegAndNonplanar`: CLR20half-turn with6mmleg clearance;
  plus two perpendicular quarter bends with independently defined recipe. Check
 3/5segments respectively and known angles; no bounding-box adjacency selection.
- [x] `Carrier.DamagedInterfaceRejected`: native cross-hole at a bend/straight
  interface removes ring coverage, must fail before building a chain.
- [x] Review cases: `Carrier.StraightTubeAndAmbiguousSteppedBore` checks a plain
  straight hollow tube, rejects solid rod and rejects a native stepped-bore solid
  with multiple eligible inner/outer pairs. `Carrier.TangentsAndInputGeometryRemainUnchanged`
  checks unit tangents, unchanged volume/face count/tolerances/exact validity.
  `Carrier.OppositeSemicirclesDoNotCorrespond` checks native bounded torus faces
  with equal CLR/endpoints/sweep but opposite occupied halves; compare occupied
  centerline interval as well as length. Carrier suite has16cases including the added bounded-region oracles below.

- [x] `Carrier.SplitTorusUIntervalsMergeAndSeparate`: native patches on one torus
  at U[0,pi/4], [pi/4,pi/2], [pi,3pi/2]. The first two form one quarter-arc region;
  the last remains separate. Exactly one region owns2faces, one owns1face, and
  all3face IDs occur exactly once.
- [x] `Carrier.NativeSameAxisTerminalRegionsStayDistinct`: native one-solid tube
  with5lines/4quarter bends, CLR100, OD34/ID32. The terminal lines share one infinite
  axis but occupy separated ranges. Require9segments/8interfaces and independent
  analytical volume pi*33*(700+200*pi), with0.01mm3 volume comparison tolerance.

Commands from workspace root:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Build.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Check.ps1 -Suite Carrier
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Check.ps1 -Suite All
```

Save RED/GREEN/native fixture facts and chain JSON in unique run/debug directories.
Review inline (no delegation), verify source hashes, update API evidence/readiness
and PROJECT_STATUS. All remains Incomplete for downstream suites, even if Carrier
cases pass. P07 complex-scope/terminal extrema and P07Acomparison are next.
