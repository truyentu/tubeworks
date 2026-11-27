# P10 solid assembly API map

Locked stack: Macad4.4.2193 / OCCT7.9.1, worker-only net10 x64. Native signatures
were checked against the installed bridge and official V7_9_1 sources listed in
`research-p10-solid-assembly.md`. No dependency or numerical-policy change.

| API | Use and limit |
| --- | --- |
| `BRepBuilderAPI_Copy(piece,true,false)` | Independent topology/geometry for each complete P09 solid; retain a copier per piece |
| `ModifiedShape(subshape)` | Copy identity history; restore original occurrence orientation explicitly |
| `BRepBuilderAPI_Sewing(tolerance,true,true,true,false)` | Sew exterior faces, analyze and split boundary edges when required; manifold mode |
| `SetMinTolerance`, `SetMaxTolerance` | Explicit native resolution and working guard; read back actual settings |
| `SetSameParameterMode(false)`, `SetLocalTolerancesMode(false)` | Disable global SameParameterShape and additive local tolerance accumulation; not a proof of no native edge changes |
| `Modified(face)` | History for each individually added exterior face; require exactly one oriented final face |
| `ModifiedSubShape(wire/edge)` | Apply sewing's ReShape history, including interface edge descendants; require complete oriented occurrence coverage |
| `NbFreeEdges`, `NbMultipleEdges`, `NbDeletedFaces` | Require zero, then independently inspect actual final topology |
| `MakeSolid(shell)` | Wrap the single sewn shell; IsDone alone is insufficient |
| `BRepCheck_Analyzer`, `SurfaceTopologyInventory` | Exact/default validity, positive diagnostic volume, one shell, connected face graph and two opposite uses of every edge |
| `BRep_Builder.MakeFace/MakeEdge`, `Range(edge,first,last,true)` | Isolated support/3D-curve serialization containers for coefficient/range fingerprints, without source trim mutation |
| `BRep_Tool.Surface/Curve/CurveOnSurface` | Preserve support placement and payload bounded curves/pcurves; reject unsupported changed representations |
| `RegionComparator.Compare` | Provisional before/after, inverse(final region)/source and whole-boundary observations; continuous upper bound stays null |

```csharp
using (var pieces = TubeUnbender.Unbend(processingShape, policy, sourceSha256))
using (var joined = SolidAssembler.Join(pieces))
{
    var boundary = joined.Shape; // borrowed, read-only
    var report = joined.Report;  // immutable managed snapshot; Unverified
    joined.Verify();            // recheck actual final/input native snapshots
}
```

Run under `CadSession`; dispose JoinedTube before UnbentTube. JoinedTube owns
per-piece copy builders, sewing history, the final solid and final-region face
compounds. It borrows the P09 lifetime. Source straight face IDs map through P09
FaceMap; arc walls are generated replacements. Only audited line caps and both
verified annular replacement caps are omitted. Face splitting/merging is rejected;
interface edge splitting may be supported through native oriented history.

Adding an original solid to a compound changes its native TShape Free flag. Copy
each root before constructing assembly containers. Whole-copy BREP byte equality
is also unsuitable: deep Copy duplicates shared geometry tables and can cache
generated planar pcurves. Isolated support/3D curve signatures compare coefficients
and placement at the native writer's finite decimal precision; they are not
bit-level double comparisons. Full serialized snapshots detect source/final
changes visible to that writer. Supported pcurve coefficients and ranges are
compared directly. These are diagnostic representation checks, not a formally
rounded continuous deviation bound.

Worker opt-in: `JobRequest.ProcessingMode="AssembleDiagnostic"`; null, empty or
`Inspect` preserves raw import inspection. Unknown modes reject. Candidate OD
policies come from actual analytic minor/cylinder radii, bounded to 64 candidates;
only a self-consistent recognized OD is accepted, and the full pipeline rechecks
that policy. There is no hard-coded sample OD or fallback tolerance increase.

The diagnostic result is `Unverified`, `AssemblyCompleted=true`, with candidate
BREP, assembly/import/datum/partition/unbend JSON and a hash manifest under the worker's
UUID job directory. Files are create-new; InputSha256 and cancellation are checked
between stages and at the terminal transition. Cancellation/failure clears artifact
references and does not publish a manifest for a successful assembly. Partial
diagnostic candidates may remain for investigation. The terminal report is
create-new and written before a staged manifest is atomically renamed to its
final completion-marker path; a report-write failure cannot leave that marker.
OutputDirectory is reserved
for future product publication; this mode stores artifacts under the owned session.
OutputStepPath is absent. Capabilities keep UnbendAvailable/AccuracyVerified false
and expose AssemblyDiagnosticAvailable. No WPF/controller/hardware integration.
