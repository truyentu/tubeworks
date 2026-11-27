# Audited API map — native GateA, 2026-11-15

Selected binary pair: official Macad3D4.4.2193, OCCT7.9.1, Windows x64. Release source revision `f67b25223fe9f35219e1d1f43d8eb19284f79be9` (`v4.4.2193`), not the newer main checkout. Source commands use `git -c safe.directory=<exact checkout> show v4.4.2193:<path>`; no global Git trust change.

Evidence: `debug_output/environment/native-probe.txt`, `debug_output/native-probe/Program.cs`, `debug_output/environment/net481-install-result.json`. Probe actually executed on Core/WindowsDesktop10.0.15, created/checked an annular solid, set AP203/MM through real exports, round-tripped STEP, and imported both user sources as one valid solid. This proves the tested binary/runtime combination, not vendor certification of every API on net10.

## Native build decision

VS2026 excludes this IoT/LTSC OS. Replace the native-source-build portion of S03/S04 with audited official prebuilt binaries; no vcxproj is added or built. Source build remains blocked. Main7.9.2 packages must never be restored into this worker.

The release includes STEP helpers only in `Macad.Managed.dll`. For this PoC, explicitly adapt P02's preferred minimal helper: load this library **only in the worker**, using its `Macad.Occt.Helper.StepReader/StepWriter` classes; do not reference Macad.Core/Presentation/Interaction/Resources or start a Macad UI. This avoids unsupported native compilation on the present OS. WindowsDesktop10 is an explicit framework dependency. A minimal supported-source-built helper remains a packaging follow-up. Release helpers return only bool/root shape and do not expose transfer check lists, disabled-healing controls, or root counts; reports must state these limitations and cannot claim a lossless certified import.

## GateA signatures and ownership

All managed names below are in `Macad.Occt`, except Helper. Release files are `Source/Macad.Occt/Generated/<package>.h/.cpp`, `Extensions/TopoDS_Ex.*`, `BaseClass.h`, `Source/Macad.Managed/OcctHelper/StepExchange.cpp`, and `Build/MSBuild/Macad.Managed.props`.

| Operation | Exact signature used | Result / ownership |
|---|---|---|
| STEP read | `Helper.StepReader()`, `bool ReadFromFile(string)`, `TopoDS_Shape GetRootShape()` | IFSelect_RetDone mapped to bool; TransferRoots()==0 => null. Reader IDisposable. Returned shape owns a new TopoDS wrapper whose TShape is reference-counted; dispose separately after reader |
| STEP write | `Helper.StepWriter()`, `bool AddSolid(TopoDS_Shape)`, `bool WriteToFile(string)` | AddSolid uses STEPControl_AsIs; transfer/write status bool. Writer IDisposable. Assert solid before transfer and parse actual written schema; never edit header |
| Schema initialize | `STEPControl_Controller::Init()` | exported TKDESTEP symbol `?Init@STEPControl_Controller@@SA_NXZ`; x64 C ABI, C++ bool returned as I1 |
| String parameter | `Interface_Static::SetCVal(const char*,const char*)`, `const char* CVal(const char*)` | TKXSBase symbols `?SetCVal@Interface_Static@@SA_NQEBD0@Z`, `?CVal@Interface_Static@@SAPEBDQEBD@Z`. UTF8/ASCII keys/values, I1 bool, returned const string borrowed, copy immediately; never free |
| Profile/units | previous setter for `write.step.schema=AP203`, `write.step.unit=MM`, `xstep.cascade.unit=MM` | Call under a single process-wide CAD lock before constructing reader/writer; query back and reject failure. Global parameters are process-wide |
| Cylinder | `BRepPrimAPI_MakeCylinder(double R,double H)`, inherited `TopoDS_Shape Shape()` | Builder IDisposable, result independent wrapper. Ax2 overload exists for later fixtures |
| Boolean primitive | `BRepAlgoAPI_Cut(TopoDS_Shape,TopoDS_Shape)`, inherited `IsDone()`, `Shape()` | Check IsDone; keep inputs alive through builder, dispose builder and returned shape separately |
| Solid validity | `BRepCheck_Analyzer(TopoDS_Shape)`, `(TopoDS_Shape,bool,bool,bool)`, `bool IsValid()` | Report default and exact=true separately. Export requires both. IDisposable; validity is topology/geometry consistency, not deviation certification |
| Traverse | `TopExp_Explorer(TopoDS_Shape,TopAbs_ShapeEnum,TopAbs_ShapeEnum)`, `More/Next/Current()` | Explorer IDisposable; Current() returns new shape wrapper, dispose each. Count solids/shells/faces, no reliance on face IDs |
| Cast topology | `TopoDS_Shape.ToFace()/ToEdge()/ToVertex()` | Extension returns a new owning wrapper around same underlying shared topology; dispose cast wrapper |
| Entity tolerance | `BRep_Tool.Tolerance(TopoDS_Face/Edge/Vertex)` | mm after normalized import; inspect all faces/edges/vertices; reject nonfinite/negative |
| Volume | `BRepGProp.VolumeProperties(TopoDS_Shape,GProp_GProps,bool,bool,bool)`, `GProp_GProps.Mass()` | Use OnlyClosed=true, SkipShared=false, UseTriangulation=false; GProps IDisposable. Diagnostic/solid orientation check only |
| Bounds | `BRepBndLib.AddOptimal(TopoDS_Shape,Bnd_Box,bool,bool)`, `Bnd_Box.Get(ref double x0,...,ref double z1)` | C++/CLI byrefs are ref, not C# out. Analytical surface/curve bounds, no preview triangulation; numerical bounds are not a final certificate. Bnd_Box IDisposable |
| Linear resolution | `Precision.Confusion()` | OCCT length-space tolerance, mm in this worker; record actual value, not acceptance tolerance |

BaseClass destructor/finalizer releases its native instance; returned topology shares the OCCT TShape through native reference counting. Do not access disposed wrappers. Session scope serializes CAD; callers own imported shape. net481 never references these assemblies.

Loader checks PE machine=0x8664 for the exact required local DLL set before calling any C++/CLI method. Actual SDK/runtime, binary SHA256 and bridge assembly version are recorded. Missing/x86 inputs return structured diagnostics before native loading. No global PATH lookup is used as dependency selection.

## Preflight / evidence limitations

Implement a bounded Part21 lexical/record parser before StepReader: skip comments, preserve quoted strings/doubled quotes, read FILE_SCHEMA, parse simple and complex instances, validate reference closure, detect assembly/product and external-reference entities and restrict supported representation. Resolve length context SI/conversion units into mm. Legacy FILE_DESCRIPTION level1 is accepted. No external filename is opened by preflight. This is a restricted input-profile checker, not full EXPRESS conformance validation.

Existing genuine AP203e2 CATIA sample: `docs/research-step203-sources/ap203e2-color-example.txt`, source `https://www.steptools.com/docs/stpfiles/ap203e2/123Block_Color.stp`. Generate AP214/AP242 with the actual OCCT writer schema setter, never by header replacement. Assembly/external-reference/wireframe fixtures need independently verified provenance; until supplied/generated and checked, mark their acceptance NotRun and keep GateA scope acceptance open. Parser unit cases alone do not satisfy that fixture gate.

## Deferred geometry rows

P03 explicit normalization audit: see [execution slice](superpowers/plans/2026-11-15-step-tube-unbend-pcurve-normalization.md) and [native root cause](research-b001-pcurve-roundtrip.md). Release-tag signatures for Copy, CheckCurveOnSurface, BRepAdaptor_Surface.GetSurfaceType, GeomProjLib.Curve2d and pcurve/tolerance-only BRep_Builder.UpdateEdge/UpdateVertex were checked against the release headers and exercised in throwaway native probes. These do not authorize recognition/split/join. Raw Import stays distinct from the explicit processing-import API; normalize only a deep copy, enforce0.005mm guard, record both facts and withhold geometry certification. `write.precision.mode=1` is set/query-checked through the previously audited integer export; runtime round-trip is the acceptance evidence.

Classic AP203 external-reference audit: OCCT7.9.1 `STEPConstruct_ExternRefs::AddExternRef` uses PRODUCT_DEFINITION_WITH_ASSOCIATED_DOCUMENTS + DOCUMENT + DOCUMENT_TYPE('cad_filename'), with no EXTERNAL-named entity required. Preflight explicitly rejects this entity before native import. Synthetic regression RED/GREEN does not replace genuine independently sourced fixture provenance.

## IPC security evidence

Official installed .NET10 reference documentation: `.tools/dotnet/packs/Microsoft.NETCore.App.Ref/10.0.15/ref/net10.0/System.IO.Pipes.xml`, member `F:System.IO.Pipes.PipeOptions.CurrentUserOnly`: server restricts clients to same user and (on Windows) elevation level. Worker uses `PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly`, byte transmission mode, one server instance, unpredictable session name. net481 client uses standard NamedPipeClientStream to connect to this restricted server; no client-side ACL API is needed. Reference: https://learn.microsoft.com/en-us/dotnet/api/system.io.pipes.pipeoptions. There is no controller/device IPC in this module.

## Native fixture audit extension

Release-tag headers verify `BRep_Builder()`, inherited `MakeCompound(TopoDS_Compound)` / `Add(TopoDS_Shape,TopoDS_Shape)`, `TopoDS_Compound()`, `BRepBuilderAPI_MakeEdge(Pnt,Pnt)`. Builders, compounds, edge result wrappers are individually IDisposable; copying into a compound shares reference-counted TShape. Test-only wireframe uses the AsIs STEP helper, whose AddSolid name does not restrict it to solids.

Actual TKXSBase exports also verify `Interface_Static::SetIVal(const char*,int)` => `?SetIVal@Interface_Static@@SA_NQEBDH@Z` (I1 bool), `IVal(const char*)` => `?IVal@Interface_Static@@SAHQEBD@Z` (32-bit int). Set/query `write.step.assembly=1` under CadSession only while generating the one-solid assembly fixture; reset0 for normal profile configuration. Verify actual emitted occurrence graph **and** re-import directly through helper to assert exactly one solid. Fixture export/provenance belongs to tests and cannot bypass production input rejection.

Surface adaptor, split/fuse/transform, bounded axial extrema, tessellation, B-rep persistence and certified comparison remain **not yet audited for a geometry slice**. No P06/P08 code is authorized by this map alone. Add release-specific signatures/ownership and a concrete geometry plan after GateA. The successful primitive probe is not evidence for split/join or0.05mm accuracy.
