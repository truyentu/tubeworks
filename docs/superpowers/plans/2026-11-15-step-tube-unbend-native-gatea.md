# Native GateA execution slice v0.1

Post-restart verification2026-11-15: N04 actual Framework481 matrix passed for x86/x64 (4 tests each); runtime Release533325/version4.8.09037 active in both views. N02 cut strict roundtrip and genuine external-reference fixture remain incomplete. See ../../post-reboot-verification.md. No geometry slice was opened.

Execute inline, TDD, no subagents. User already authorized implementation and dependency installation. Supersedes S03/S04 source-build details with the documented prebuilt deviation in [API map](../../implementation-api-map.md). No native vcxproj/MSBuild invocation is appropriate on this OS. All new application code is C#, built with pinned local SDK; net481 targets use installed reference assemblies, runtime checks remain separate.

## N01 — Loader and kernel checks

Files: `build/CadDependencies.props`, `src/Tube.Cad/{Tube.Cad.csproj,CadSession.cs,NativeProfile.cs,SolidInspector.cs}`, `tests/Tube.Checks/{Tube.Checks.csproj,Program.cs,KernelChecks.cs}`.

`CadSession.ValidateDependencies(string directory)` checks required files and PE x64; `CadSession.Run<T>(Func<T>)` serializes CAD with process-global lock. `SolidInspector.Inspect(TopoDS_Shape)` returns solid/face count, validity, volume, tolerance extrema and bounds; use the exact APIs in the map. NativeProfile uses the three audited native exports and query-back for schema/units. CAD project net10.0-windows x64, FrameworkReference WindowsDesktop.WPF, explicit references to only Macad.Occt/Managed. Copy exact release native dependencies locally, no global PATH changes.

Before implementation write checks: missing directory => MissingNativeDependency; synthetic x86 PE => WrongArchitecture; real pair builds annular primitive and IsValid/one solid/volume=pi*33*200 within1e-5; repeated scope returns valid independently. Run first without classes/build (RED), then implement and run. Warnings recorded, not suppressed.

## N02 — Part21 input profile and STEP smoke

Files: `StepDocument.cs`, `StepGateway.cs`, `CadException.cs`, `KernelChecks.cs`.

Managed `StepDocument.Parse(string)` returns entity records (simple/complex, nested values, reference/string/enum/number), schema, product/representation facts and source unit scale. Parse strings with doubled quote and comments, validate syntax/reference closure; no IO/reference resolution. `StepGateway.Import(string)` preflights before native read, then validates one solid/closed positive volume; reports helper's unavailable healing/transfer diagnostics explicitly. `StepGateway.Export(shape,newPath)` refuses existing/source paths, sets AP203/MM before writer transfer and parses actual output. Stage and clean partial artifacts only by keeping failed staging names, never delete originals.

Test bodies: original/cut source hashes fixed catalog; import both => valid one solid; legacy header accepted; invalid/truncated record => InvalidStep; attempted write to source/existing path => OutputExists; primitive export+reimport => actual CONFIG_CONTROL_DESIGN/mm/one valid solid; units R17/16/H200 expected volume pi*6600. Generate genuine AP214/AP242 with NativeProfile/StepWriter under test-only scope and assert schema then unsupported-input code. AP203e2 genuine CATIA sample rejected before kernel. Unit parser cases: comments containing entity keywords do not trigger rejection, strings containing semicolons/doubled quotes parse, duplicate/dangling refs fail, assembly/external/wireframe tokens rejected before resolution. Genuine fixture rows without independent generation remain NotRun, blocking full input-scope GateA.

## N03 — Shared protocol, framed transport and worker

N02 fixture extension after API audit: construct one edge via MakeEdge(Pnt0,PntZ100), write AsIs/AP203, assert wireframe representation and actual reader solidCount0; production preflight => UnsupportedRepresentation. Construct a compound containing exactly one valid cylinder, set integer assembly mode1, write AP203, assert NEXT_ASSEMBLY_USAGE_OCCURRENCE/product graph and direct helper reimport solidCount1; production preflight => UnsupportedAssembly. Save emitted fixture SHA256, actual schema, generator/release version and facts beside each generated file. These tests may close two genuine-fixture gaps. The external-reference provenance gap remains open.

Files: `Tube.Contracts/{Protocol.cs,JobContracts.cs}`, `Tube.Transport/{JsonCodec.cs,FrameCodec.cs}`, `Tube.Worker/{Tube.Worker.csproj,Program.cs,PipeServer.cs,JobCoordinator.cs}`.

Envelope1.0 exactly per master section3. Length is uint32 little endian, 1..4194304 bytes; strict UTF8; read loop handles fragmentation, EOF anywhere is failure. DataContract JSON DTOs, invariant double formatting, reject invalid major/operation/correlation. Tests use fragmented MemoryStream and invalid/truncated frames, unknown minor field, vi-VN decimal, Unicode path. `Tube.Checks` GateA cases include these, independently of native calls.

Worker `--probe` validates local dependencies then creates/inspects a primitive, reports JSON/version diagnostics and exits0 or nonzero. `--pipe <session-name> --jobs <absolute-session-directory>` serves byte-mode local current-user pipe, one connection. Document official pipe security API evidence before coding. Separate logs from wire data. Operations GetCapabilities/SubmitJob/GetStatus/CancelJob/GetResult; SubmitJob initially ImportInspectSmoke, capability explicitly says unbend=false. Worker owns one CAD job; job/input identity checked, status monotonic, no Verified geometry output from smoke. Cancellation at safe checkpoints; close connection/owned worker shutdown, no global process kills.

## N04 — net481 SDK and actual runtime checks

Files: `Tube.Client/{Tube.Client.csproj,TubeClient.cs,WorkerProcess.cs}`, `tests/Tube.ClientChecks/{Tube.ClientChecks.csproj,Program.cs}`.

SDK net481 has only Contracts/Transport references. `WorkerProcess` uses exact worker path, process-local DOTNET_ROOT, hidden window, redirected logs, unique pipe/session, never shell-built commands. net481 client uses NamedPipeClientStream. Serialize request/response, require matching RequestId/JobId. Owned worker is disposed/terminated only when needed. Test net481 binaries x86/x64 build separately; runtime guard checks Framework Release >=533320 before launching them. Test handshake, submit each immutable source/hash, poll terminal smoke result, verify one valid solid, Unicode path, cancel and EOF. Runtime below481 => PrerequisiteMissing/NotRun, not pass; no automatic reboot.

## N05 — Policy and verification checkpoint

Implement P03A NumericalPolicy after import tolerance evidence. Managed test cases exact master formulas, below/above thresholds, nonfinite/scale guards; no recognition/split until policy passes and geometry slice is open. P05 math may run independently in managed tests; kernel geometry work waits S05.

Commands from project root (process-only ExecutionPolicy Bypass):

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Build.ps1 -Configuration Release
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Check.ps1 -Suite Runner
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Check.ps1 -Suite GateA
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Check.ps1 -Suite Policy
```

Runner exit0 five cases; available kernel/protocol cases exit0; missing required fixtures/client runtime keep **full GateA incomplete**, with explicit evidence rows. Do not translate partial case pass into GateAReady. Update readiness/environment locks and project status with actual outputs/source hashes. Continue unaffected work while blockers remain; no repeated permission for routine implementation.
