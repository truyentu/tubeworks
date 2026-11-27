# Audited API & Architecture Map — P12 Worker, P13 Preview, P14–P15 WPF (2026-11-24)

## 1. Native Tessellation API Audit (`v4.4.2193` / OCCT 7.9.1)

Verified against locked checkout tag `v4.4.2193` (`f67b25223fe9f35219e1d1f43d8eb19284f79be9`, `Source/Macad.Managed/OcctHelper/TriangulationHelper.cpp`) and `docs/native-dependencies.json` (`Macad.Managed.dll` SHA-256 `daaa9bdb820c662777e422a9c72aa1ab59e13f18337f017a6b496fa050f37d6c`, `TKMesh.dll` SHA-256 `112a61a60a00126325fd741e96084b1ef8248e10900cb5cf4943808031187da4`):

| Operation | Exact `v4.4.2193` Signature | Ownership & Safety Notes |
|---|---|---|
| Deep copy before meshing | `new BRepBuilderAPI_Copy(TopoDS_Shape S, bool copyGeom, bool copyMesh)` → `IsDone()`, `Shape()` | **Mandatory** (`copyGeom=true, copyMesh=false`). `BRepMesh_IncrementalMesh` mutates `TShape` face/edge triangulation representations, which would alter `PartitionTopology.Fingerprint(shape)`. Always mesh only the disposable copy and assert the input fingerprint is unchanged. |
| Shape tessellation | `Macad.Occt.Helper.TriangulationHelper.GetTriangulation(TopoDS_Shape brepShape, bool getNormals)` | Note: In `v4.4.2193`, **only the 2-argument overload exists** (uses `BRepMesh_IncrementalMesh(shape, 0.1)` = `0.1 mm` linear deflection). Do **not** call the 4-argument overload from newer `main`. Returns `TriangulationData` (`null` on empty/failed mesh). |
| Mesh readout | `TriangulationData.Vertices` (`Pnt[]`), `TriangulationData.Normals` (`Dir[]`), `TriangulationData.Indices` (`int[]`, 0-based), `TriangulationData.TriangleCount` (`int`) | `TriangulationHelper` applies `TopLoc_Location` transforms to both vertices and normals, computes missing normals via `Poly::ComputeNormals`, and reverses both normal vectors and triangle index winding `(i0, i2, i1)` when face orientation is `TopAbs_REVERSED`. |

## 2. Runtime & Process Isolation Contract (`net481` ↔ `net10.0-windows`)

- **`Tube.Contracts` (`netstandard2.0`)**: Defines `PreviewContracts.cs` (`PreviewArtifact`, `PreviewVec3`, `PreviewMarker`, `PreviewTriad`, `PreviewPolyline`) and extended `JobContracts.cs` (`PreviewDatum` and `UnbendExport` processing modes, `DatumSummaryDto`, `CarrierSegmentSummary`, `ErrorBudgetStageDto`). Zero OCCT or WPF types.
- **`Tube.Client` (`net481;net10.0-windows`)**: Adds `PreviewArtifactLoader` with path-containment (`SessionDirectory`), SHA-256 verification, and `PreviewArtifact.Validate(jobId, inputSha256)` checks. Preview artifacts are stored as local JSON files under `<SessionDirectory>/<JobId>/` so large meshes never exceed the 4 MiB Named Pipe frame cap.
- **`Tube.Wpf` (`net481`)**: Pure managed WPF library (`UseWPF=true`). Zero references to `Macad.Occt.dll`, `Macad.Managed.dll`, or `System.Windows.Forms`. Uses `System.Windows.Controls.Viewport3D` and `MeshGeometry3D` so it runs identically in both `x86` and `x64` `.NET Framework 4.8.1` controller hosts.
- **`Tube.Standalone` & `Tube.HostStub` (`net481`)**: Standalone desktop app and simulated industrial controller host (`x86` and `x64` build targets verified). `src/Tube.Gui` is preserved untouched per file-preservation rules and kept outside `TubeWorks.sln`.

## 3. Honest Export & Certification Policy

Per user-approved policy (2026-11-24):
- `ProcessingMode = "PreviewDatum"`: Runs `ImportForProcessing(auditClosedReferences: false)` + `DatumResolver.Resolve` + `PreviewMesher.BuildSourcePreview`, returning bent-tube mesh, markers A/B, RGB initial triad, centerline, OD/ID, developed length, and carrier/station table in `JobState.Unverified` without publishing a STEP file.
- `ProcessingMode = "UnbendExport"`: Runs full `P06–P12` pipeline (`ImportForProcessing` → `TubeUnbender.Unbend` → `SolidAssembler.Join` → `RepairedSolidBuilder.Build` → staged `StepGateway.Export` → clean `StepGateway.ImportForProcessing` round-trip check → `ErrorBudgetLedger.Verify` → `PreviewMesher` for source & straight shapes).
- When the exported solid is `Valid && ExactValid` and the evaluated error budget is `<= 0.05 mm`, the worker atomically publishes a unique non-overwriting AP203 STEP file into `OutputDirectory`, sets `StepExportCompleted = true`, `OutputStepPath`, and `OutputStepSha256`, while keeping `State = JobState.Unverified` (`AccuracyVerified = false`, `CertificationStatus = "ProxyBudgetWithinTarget_UnverifiedFullP11"` or `"FastMode_HomotopyAuditSkipped"`) so proxy bounds and the 6 remaining nonlinear-pcurve planar faces are transparently reported.
