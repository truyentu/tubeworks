# STEP Tube Unbend Master Implementation Plan v0.2

> P10 checkpoint 2026-11-16: supported cut-only assembly produces one exact-valid closed straight solid; 139 implemented test executions pass. Geometry remains Unverified, no straight STEP or 0.05 mm certificate. See `docs/p10-verification.md` and `docs/PROJECT_STATUS.md`; older execution notes below are historical.

> Latest execution checkpoint2026-11-16: full GateA Passed (37executions),
> S05a support inventory and S05b bounded native topology inventory Verified.
> P06 bounded carrier chain is implemented; Carrier16cases pass/0failures.
> P07scope/CutEnvelope core and P07Aprovisional comparator are implemented.
> P08topology-local partition/correspondence is implemented;13Partition cases pass.
> Full implemented regression113executions pass/0failures; All remains Incomplete
> for unopened downstream suites. See
> `docs/PROJECT_STATUS.md`, `docs/gate-a-final-verification.md` and
> `docs/p08-verification.md`. Historical partial-GateA statements
> below are superseded by these execution documents; downstream checkboxes stay
> open. The S05 plan was refined into small audited inventory subslices; full
> full-scope fixture breadth and unbend/accuracy acceptance remain gated separately.

> **For agentic workers:** REQUIRED SUB-SKILL: Use `superpowers:executing-plans` to execute task-by-task in this session. Không spawn/delegate agent nếu người dùng chưa yêu cầu. Dùng `test-driven-development` khi viết code, `verification-before-completion` khi nghiệm thu. Các bước dùng checkbox để ghi tiến độ thực tế.

**Goal:** Xây dựng ứng dụng duỗi circular tube STEP, bảo toàn cut geometry trên straight portions/hai đầu, xuất một valid solid STEP AP203; dùng chung engine cho standalone và module controller WPF .NET Framework 4.8.1.

**Architecture:** UI/client net481 gọi geometry worker Windows x64 qua local Named Pipes. Contracts và wire codec dùng `netstandard2.0` để cả net481 và worker hiện đại tham chiếu được. Worker dùng OCCT/Macad.Occt; phát triển và kiểm chứng geometry trước khi tích hợp panel WPF.

**Tech Stack:** .NET Framework 4.8.1, `netstandard2.0`, worker/geometry `net10.0-windows` theo compatibility gate, C#, C++/CLI, OCCT, Macad.Occt, WPF managed mesh preview, local Named Pipes.

---

Ngày: 2026-11-15. Trạng thái: **đang thực thi theo ủy quyền của người dùng; runtime/native GateA PoC đã có code và bằng chứng, full GateA chưa đạt**. Master plan mô tả toàn bộ gates; chỉ execution slice đã đủ evidence mới được mở coding. Không xem các task roadmap là code instructions hoàn chỉnh. Việc sửa plan không đánh dấu gate kỹ thuật đã đạt.

Checkpoint thực thi: [báo cáo](../../runtime-execution-report.md), [status](../../PROJECT_STATUS.md), [native coding slice](2026-11-15-step-tube-unbend-native-gatea.md). P01 complete; P00/P02/P03/P04 partial (prebuilt native adaptation, strict cut roundtrip/runtime/fixture blockers); P03A initial policy và P05 managed math pass độc lập; P06–P17 chưa mở. Các checkbox nghiệm thu đầy đủ vẫn mở khi task còn thiếu điều kiện. Build0 errors,40 available cases pass không đồng nghĩa full GateA/B/C/D pass.

Nguồn yêu cầu: [design spec](../specs/2026-11-15-step-tube-unbend-design.md). Setup chi tiết: [environment bootstrap](../../plan-environment-bootstrap.md). Máy hiện tại: [baseline](../../environment-baseline.md). API evidence: [Macad/.NET assessment](../../research-dotnet-wpf-base.md). Hai mẫu: [STEP inspection](../../research-user-step-inspection.md).

## 1. Cách thực hiện và giới hạn của bản kế hoạch

- Thứ tự phụ thuộc: `P00 → P01 → P02 → P03 → P03A → P04 → P05 → P06 → P07 → P07A → P08 → P09 → P10 → P11 → P12 → P13 → P14 → P15 → P16 → P17`.
- `P00–P04`: môi trường, adapter và Gate A. `P05–P10`: geometry PoC/Gate B. `P11–P13`: phép đo và Gate C. `P14–P17`: WPF, phục hồi lỗi và Gate D.
- Execution slice đầu tiên: [runtime/bootstrap slice](2026-11-15-step-tube-unbend-runtime-slice.md). S00/S01 là inventory/compatibility discovery; S02 là foundation runner có code/project/scripts; S03 audit native API; S04 phải ghi native coding plan có signatures/commands/tests cụ thể **trước** khi mở P02/P03/P04 coding. Agent tự hoàn thiện slice theo evidence khi triển khai, không hỏi lại các quyết định thông thường đã được ủy quyền.
- Bước viết code trong mỗi task tuân theo red → green: viết case có expected result bên dưới, chạy thấy fail đúng nguyên nhân, thêm implementation tối thiểu, chạy lại. Không đánh dấu task đạt chỉ từ source review.
- Native signatures/runtime support là discovery trong P00/P02; numerical policy phải có ở P03A; comparator feasibility phải có ở P07A **trước partition/join**. P11 hoàn thiện certifier cuối, không phải lần đầu khám phá khả năng đo. Các bước coding phụ thuộc kết quả discovery đã lưu, không dùng tên API suy đoán như thể đã build.
- Khối thuật toán dưới đây là hợp đồng triển khai, không phải toàn bộ source ứng dụng đã kiểm thử. Trước khi code native ở mỗi gate, cập nhật signature/build invocation từ checkout đã pin vào `docs/implementation-api-map.md`; nếu khác plan thì sửa plan trước khi tiếp tục phần bị ảnh hưởng.
- Chưa có Git repository ở root: không tự init, worktree hoặc commit trong công việc tài liệu này. Khi triển khai, nếu đã có repo thì kiểm tra local changes và tuân theo quy tắc workspace; chỉ commit file của task, không commit STEP/PDF hoặc source dependency ngoài ý muốn.
- Không đổi/decode lại STEP/PDF gốc để làm fixture. Native build/cache đặt trong workspace; installer system được xử lý theo bootstrap plan.
- Không đặt mốc thời gian cố định trước khi biết thời gian restore/build/Boolean và kết quả PoC. Mỗi execution slice phải có file contents/signatures đã chốt, test body/oracle, lệnh chạy và expected exit/output cho bước đang mở. Chưa có các thành phần đó thì trạng thái slice là `DiscoveryOnly`, không được tự ghi `ExecutionReady` từ số checkbox.

### Quyết định kỹ thuật để triển khai

| Chủ đề | Lựa chọn của plan | Điều kiện phải kiểm chứng |
|---|---|---|
| Bridge đầu tiên | Macad.Occt commit `7fb1f28535433d990cfbba1debc382acda8c59f8` | Build/load và API coverage ở P00/P02 |
| Worker runtime | `net10.0-windows`, x64 cho commit trên | Đúng OS edition hiện tại và OS deployment; nếu không hỗ trợ thì dừng nhánh này, review bridge/runtime khác trước khi cài |
| Shared DTO/codec | `netstandard2.0`; không chứa native/WPF types | Build và chạy net481 client ↔ worker ở P04 |
| UI và client | `net481`; cùng một panel cho hai host | Standalone + host stub ở P14/P15 |
| Test harness PoC | Console self-check, không cần test-framework package | Mỗi suite có exit code, case name, actual/expected và report JSON; task P01 định nghĩa runner |
| JSON | `DataContractJsonSerializer` cho DTO có version; UTF-8 | Shared API compile trên netstandard2.0, chạy được hai runtime, invariant numbers và unknown fields ở P04 |
| Geometry math | Managed double; không phụ thuộc OCCT | P05, analytical fixtures và rigid invariants |
| Input/product output | AP203 classic, một solid, mm | Không dùng exporter default; P03/P12 |
| Sai số | Maximum absolute deviation ≤0,05 mm end-to-end | P11/P12 chứng minh upper bound; sampling đơn thuần cho `Unverified` |
| Numerical policy | P03A, truyền explicit vào recognition/datum/scope/split/join | Threshold tests trước P06, không tự chọn epsilon ở từng module |
| Comparator sơ bộ | P07A trước P08; có coverage + giới hạn rõ | Gate B provisional, không đồng nghĩa maximum-error certification |

Không build full Macad app làm điều kiện cho sản phẩm. Reuse wrapper và dependencies cần thiết; không kéo document/workspace/viewport của Macad vào HMI.

## 2. File map dự kiến

Các đường dẫn trong mục này là file **sẽ tạo khi thực thi**, không phải file đã tồn tại. Chỉ tạo file khi task sở hữu bắt đầu.

| Đường dẫn | Trách nhiệm | Task |
|---|---|---|
| `TubeWorks.sln`, `Directory.Build.props`, `global.json` | Solution, compiler settings, SDK pin | P01 |
| `scripts/Build.ps1`, `scripts/Check.ps1` | Build và chạy suite theo manifest | P01 |
| `src/Tube.Contracts/Tube.Contracts.csproj`, `Protocol.cs` | Versioned envelopes, requests, replies, errors | P01/P04 |
| `src/Tube.Contracts/JobContracts.cs`, `PreviewContracts.cs` | Datum/job/report summary, mesh DTO | P04/P13 |
| `src/Tube.Transport/Tube.Transport.csproj`, `JsonCodec.cs`, `FrameCodec.cs` | Shared serializer, bounded message framing | P04 |
| `src/Tube.Client/Tube.Client.csproj`, `TubeClient.cs`, `WorkerProcess.cs` | net481 SDK, IPC và lifecycle worker do host sở hữu | P04/P16 |
| `src/Tube.Domain/Tube.Domain.csproj`, `GeometryMath.cs`, `TubeModel.cs` | Vector/frame/station, carrier model độc lập kernel | P05/P06 |
| `src/Tube.Cad/Tube.Cad.csproj`, `CadSession.cs` | Worker-only Macad reference, native ownership và job serialization | P02 |
| `src/Tube.Cad/StepGateway.cs`, `SolidInspector.cs` | STEP I/O, units, schema, solid validity | P03 |
| `src/Tube.Cad/CarrierRecognizer.cs`, `ScopeValidator.cs` | Carrier graph và điều kiện được hỗ trợ | P06/P07 |
| `src/Tube.Cad/DatumResolver.cs`, `RegionPartitioner.cs` | Terminal extrema và phân vùng B-rep cục bộ | P07/P08 |
| `src/Tube.Cad/TubeUnbender.cs`, `SolidAssembler.cs` | Chuyển straight portions, thay bend và ghép solid | P09/P10 |
| `src/Tube.Cad/GeometryVerifier.cs`, `StepRoundTripVerifier.cs` | Bounded comparison và acceptance sau re-import | P11/P12 |
| `src/Tube.Cad/PreviewMesher.cs` | Tessellation chỉ để preview | P13 |
| `src/Tube.Worker/Tube.Worker.csproj`, `Program.cs`, `PipeServer.cs` | Executable x64, capabilities và IPC server | P02/P04 |
| `src/Tube.Worker/JobCoordinator.cs`, `JobArtifacts.cs` | State machine, một CAD job, output publication | P10/P12/P16 |
| `src/Tube.Wpf/Tube.Wpf.csproj`, `TubePanel.xaml`, `TubePanel.xaml.cs` | Shared UserControl net481 | P14 |
| `src/Tube.Wpf/TubePanelViewModel.cs`, `MeshPresenter.cs` | UI state, preview và datum overlays | P14 |
| `src/Tube.Standalone/Tube.Standalone.csproj`, `App.xaml`, `App.xaml.cs`, `MainWindow.xaml`, `MainWindow.xaml.cs` | Standalone host net481 | P15 |
| `tests/Tube.RunnerChecks/Tube.RunnerChecks.csproj`, `Program.cs` | Runner self-tests độc lập CAD/client | P01 |
| `tests/Support/Check.cs`, `ConsoleRunner.cs` | Shared assertion/runner source, không phụ thuộc native | P01 |
| `tests/Tube.Checks/Tube.Checks.csproj`, `Program.cs` | Kernel suites x64/net10, linked support source | P02/P03 |
| `src/Tube.Domain/NumericalPolicy.cs`, `tests/Tube.Checks/PolicyChecks.cs` | Units, thresholds và quality rejection | P03A |
| `src/Tube.Cad/RegionComparator.cs`, `tests/Tube.Checks/ComparatorChecks.cs` | Provisional comparison/coverage trước partition | P07A |
| `tests/Tube.Checks/MathChecks.cs`, `CarrierChecks.cs`, `PartitionChecks.cs`, `UnbendChecks.cs` | Geometry regression suites | P05–P10 |
| `tests/Tube.Checks/KernelChecks.cs`, `RoundTripChecks.cs`, `ValidationChecks.cs`, `FixtureBuilder.cs` | Kernel/acceptance suites và synthetic fixtures | P03/P07/P11/P12 |
| `tests/Tube.Checks/ProtocolChecks.cs`, `RecoveryChecks.cs` | Protocol và worker fault tests | P04/P16 |
| `tests/Tube.HostStub/Tube.HostStub.csproj`, `App.xaml`, `App.xaml.cs`, `MainWindow.xaml`, `MainWindow.xaml.cs` | Host WPF net481 độc lập controller thật | P15 |
| `tests/Tube.ClientChecks/Tube.ClientChecks.csproj`, `Program.cs` | net481 console chạy IPC thật, exit nonzero khi fail | P04/P16 |
| `tests/fixtures/catalog.json` | Expected values, source hash, generated fixture recipes | P01/P07 |
| `docs/implementation-api-map.md` | Exact native types/signatures/ownership/source refs | P02 |
| `docs/geometry-validation-method.md`, `docs/geometry-fixture-results.json` | Phương pháp bound và kết quả Gate C | P11/P12 |
| `docs/integration-guide.md`, `docs/release-checklist.md` | API host, deployment và release acceptance | P15/P17 |

`Tube.Contracts`, `Tube.Transport`, `Tube.Domain`: netstandard2.0. `Tube.Client`, `Tube.Wpf`, `Tube.Standalone`, `Tube.HostStub`, `Tube.ClientChecks`: net481. `Tube.Cad`, `Tube.Worker`, `Tube.Checks`, `Tube.RunnerChecks`: net10.0-windows x64. RunnerChecks không có reference CAD/worker/client và không cần native DLL; Tube.Checks được thêm ở P02. Test harness net10 không load net481 UI; `Tube.ClientChecks`/host stub là phép thử runtime net481 thực.

## 3. Hợp đồng dữ liệu và kiểm thử chung

### Test runner và lệnh chuẩn

P01 tạo runner và scripts; từ đó các task dùng:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Build.ps1 -Configuration Release
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Check.ps1 -Suite Runner -Configuration Release
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Check.ps1 -Suite Policy -Configuration Release
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Check.ps1 -Suite GateA -Configuration Release
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Check.ps1 -Suite Math -Configuration Release
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Check.ps1 -Suite Carrier -Configuration Release
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Check.ps1 -Suite Partition -Configuration Release
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Check.ps1 -Suite Comparator -Configuration Release
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Check.ps1 -Suite Unbend -Configuration Release
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Check.ps1 -Suite Validation -Configuration Release
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Check.ps1 -Suite RoundTrip -Configuration Release
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Check.ps1 -Suite Recovery -Configuration Release
```

`Build.ps1`: root từ `$PSScriptRoot/..`; chọn SDK/MSBuild bằng actual paths từ `docs/environment-lock.json`; chạy từng process, kiểm `$LASTEXITCODE` ngay sau lệnh. Native và net481 build bằng instance MSBuild đã kiểm chứng; không dùng `dotnet build` để giả định C++/CLI được hỗ trợ. Pin SDK trong `global.json`; version packages khóa bằng lock files. Build log ở `debug_output/build/`.

`Check.ps1`: contract toàn sản phẩm là `Runner,GateA,Policy,Math,Carrier,Comparator,Partition,Unbend,Validation,RoundTrip,Recovery,All`. Tại foundation P01 chỉ `Runner` được mở và có lệnh `-Case Runner.UnknownSuiteFails`; suite khác phải trả NotReady/exit2, không skip-pass. Runner chạy `Tube.RunnerChecks.exe`, độc lập P02–P04. GateA chạy cả `Tube.Checks` x64 và `Tube.ClientChecks.exe` net481. `All` chỉ được dùng khi toàn bộ mandatory suites có implementation/cases, không biến suite vắng thành pass. Gọi executable bằng path đã lock, không suy từ PATH; report ở `debug_output/checks/<run-id>/<suite>.json`, gồm từng case/expected/actual/exception và input hashes. Không dùng log console của OCCT như JSON protocol.

`Tube.Checks` dùng `Check.True(bool,string)`, `Check.Equal<T>(T,T,string)` chỉ cho discrete values và `Check.Near(double,double,double,string)` cho số thực; bất kỳ assertion fail làm exit code 1. Giá trị NaN/Infinity luôn fail trong `Near`; không làm tròn trước assertion. `Check.Equal` không dùng cho geometry doubles. Mỗi test name ở các task dưới là case riêng được đăng ký trong runner, không là tên hàm OCCT.

### DTO cố định trước khi wiring

| Type | Fields/semantics |
|---|---|
| `ProtocolEnvelope` | `Major=1`, `Minor=0`, `RequestId`, `Operation`, `JobId`, `PayloadJson`; strings UTF-8; correlation required |
| `JobRequest` | `InputPath`, `InputSha256`, `OutputDirectory`, `Profile=AP203Classic`, `GeometryAcceptanceMm=0.05`, `StartEndId`, `AngularOffsetDegrees`, `ReferenceMode=CutEnvelope` |
| `DatumResult` | Markers A/B, source reference vector, initial frame, start assignment, terminal envelope planes, resolved input hash |
| `CarrierSegment` | Region/job ID, `Line/Arc`, axis/arc plane/center/CLR/signed angle, station interval, frame endpoints |
| `JobState` | Queued, Importing, Recognizing, AwaitingDatum, Processing, Validating, Exporting, RoundTripValidating, Verified, Unsupported, Failed, Unverified, Cancelled |
| `GeometryMetric` | Name, region, lower/upper bound mm, resolution/error bound, method ID, acceptance mm, Verified/Failed/Unverified |
| `JobResult` | Job/input identity, state, artifact paths+hashes, schema/units, versions, datum, carrier, transforms, metric/report paths |
| `JobError` | Stable code, message, job/request IDs, region IDs, diagnostic path, retryability; no native pointer |
| `PreviewArtifact` | Job ID, input hash, units=mm, positions/normals/triangle indices, datum and centerline overlays; mesh approximation metadata |

DTOs không chứa `TopoDS`, `gp_*`, `System.Windows.*` hoặc process handles. Source/mesh có hệ tọa độ ghi rõ. `GetCapabilities` trả protocol versions, actual kernel/bridge/runtime, schema/profile và feature scope; không trả `accuracyVerified=true` chỉ vì worker chạy.

### Source fixtures bất biến

| Fixture | Expected facts dùng làm oracle |
|---|---|
| `docs/3dtube_ori.STEP` | SHA-256 `21f34cd663cef0e549a0cbe5e5fdb57c7c0fb53e2099a14d5eb87b0d09df14d8`; OD34/ID32; 4 lines/3 arcs; CLR100/150/150; original ideal reference length1505.309593 mm |
| `docs/3dtube_cut.STEP` | SHA-256 `eb2ceb68caf7431c8e9fd22c66e2d80263338dc832749446cf4a5f1a850ad882`; same carrier; B-spline cut geometry; only cut input needed by product |

Angles tham chiếu: 48.432466°,70°,89.259448°. So sánh chuỗi theo đầu đã chọn; reference đảo thứ tự khi start end đảo, không bắt buộc hai chiều có cùng index. Numeric assertions đối với số research đã làm tròn: radii/length tolerance `1e-5 mm`, angle tolerance `1e-5 degree`; so sánh topology chỉ dùng làm diagnostic, không ép output có cùng face/edge count. Tolerance này chỉ phục vụ so sánh oracle đã làm tròn; kernel policy được đo riêng, không lấy 0,05 mm làm Boolean epsilon.

## P00 — Hoàn tất prerequisites và xác nhận stack khả dụng

**Files:** bootstrap plan E00–E05, `docs/environment-compatibility.md`, `docs/environment-install-manifest.json`, `docs/environment-lock.json`, `docs/third-party-notices.md`, `debug_output/environment/`.

- [ ] Recheck baseline, ghi inventory actual paths. Tách rõ đã cài/chưa có/chưa kiểm tra; không cài lại chỉ vì command không trong PATH.
- [ ] Thực hiện E01: kiểm tra Microsoft support matrix cho đúng Windows10 IoT Enterprise LTSC2021/build19044, net481 và .NET10; xác minh upstream commit/compiler. Lưu nguồn và kết luận build/run riêng cho development machine và deployment OS nếu đã biết.
- [ ] Thực hiện E02/E03: tự cài phần thiếu bằng official installer đã xác minh. Ghi checksums, exit code/restart-required; không reboot hoặc tự nâng Windows.
- [ ] Thực hiện E04: checkout pinned Macad, inspect restore scripts, restore đúng OCCT/native packages. Ghi licenses/ABI/native dependencies và package checksums.
- [ ] Thực hiện phần build của E05. Chạy MSBuild bridge Release/x64, giữ binlog. Loader smoke của E05 hoàn tất ở P02; E06 hoàn tất ở P04. Không chờ smoke harness chưa được tạo trước khi bắt đầu P01.

**Đạt khi:** có stack đủ điều kiện OS, source/dependencies pinned và bridge compile thành công. Nếu không, ghi compatibility/build failure và sửa nhánh runtime/bridge có căn cứ trước P02; không đổi framework controller đã chốt. **Gate 0 chưa hoàn tất chỉ từ việc download.**

## P01 — Tạo solution, runner và fixture manifest

**Files:** root build files/scripts; foundation projects theo file map; `tests/Tube.RunnerChecks/Program.cs`, `tests/Support/Check.cs`, `tests/Support/ConsoleRunner.cs`; `tests/fixtures/catalog.json`. Source/project/script đầy đủ của foundation ở runtime slice S02.

- [ ] Tạo `catalog.json` từ hai source hashes và expected facts ở mục3; paths tương đối root. Hash source ở đầu/cuối mỗi suite kernel. Không copy/modify nguồn làm working output.
- [ ] Tạo foundation projects Contracts/Transport/Domain và RunnerChecks theo runtime slice S02; solution chỉ chứa project có thể build ở bước này. Worker/Cad/Tube.Checks thêm ở P02, client ở P04, UI/host ở P14/P15 cùng entry points thực. RunnerChecks luôn độc lập native/client. Pin SDK actual version từ P00; không tạo stub executable trả success cho functionality chưa có.
- [ ] Chạy `Runner.UnknownSuiteFails`, `Runner.EmptySuiteFails`, `Runner.AssertionFailsExitNonzero`, `Runner.NonFiniteNearFails`, `Runner.SourceHashMismatchFails` bằng `Check.ps1 -Suite Runner`; có filter `-Case`. Intentional-failure chạy child process của runner với exit1; unknown/empty suite exit2; suite self-test thành công exit0. Không cần client P04 để chạy P01.
- [ ] Implement `Check` theo đoạn code bên dưới; runner ghi kết quả từng case và tiếp tục các case độc lập, luôn trả tổng fail count/exit code. Dùng run directory mới, không overwrite artifact cũ.
- [ ] Implement Build/Check scripts theo contract mục3. Build solution ở trạng thái scaffold; chỉ chạy các case runner đã đăng ký, không gọi `All` như thể geometry suite đã có đủ.

Code đầy đủ cho assertion helper ban đầu, đặt trong `tests/Support/Check.cs` và link source vào từng test executable:

```csharp
using System;
using System.Collections.Generic;

namespace Tube.Testing
{
    internal static class Check
    {
        public static void True(bool value, string message)
        {
            if (!value) throw new InvalidOperationException(message);
        }

        public static void Equal<T>(T expected, T actual, string message)
        {
            if (!EqualityComparer<T>.Default.Equals(expected, actual))
                throw new InvalidOperationException(message + ": expected=" + expected + ", actual=" + actual);
        }

        public static void Near(double expected, double actual, double tolerance, string message)
        {
            if (double.IsNaN(expected) || double.IsInfinity(expected) ||
                double.IsNaN(actual) || double.IsInfinity(actual) ||
                double.IsNaN(tolerance) || double.IsInfinity(tolerance) ||
                tolerance < 0 || Math.Abs(expected - actual) > tolerance)
                throw new InvalidOperationException(message + ": expected=" + expected + ", actual=" + actual + ", tolerance=" + tolerance);
        }
    }
}
```

**Đạt khi:** build scaffold đúng target; runner tự phát hiện fail/empty suite; `catalog.json` xác nhận hai source không đổi. GateA chưa đạt ở task này.

## P02 — Native API audit, ownership và loader smoke

**Files:** `docs/implementation-api-map.md`, `Tube.Cad/CadSession.cs`, `Tube.Worker/Program.cs`, `Tube.Checks/KernelChecks.cs`; nếu thiếu wrapper, adapter nhỏ riêng trong `src/Tube.Native/` có project và source list ghi trong API map trước khi tạo.

- [ ] Từ checkout P00, ghi exact signatures cho: STEP reader/writer/schema/units, solid checker, surface adaptor, topology traversal, bounded extrema, split/fuse/transform, cylinder construction, tolerance inspection, tessellation, B-rep persistence. Với mỗi API ghi source path+commit, return/status semantics, managed/native ownership và dispose policy.
- [ ] Kiểm tra STEP có được bọc đầy đủ hay phải làm helper nhỏ tương tự upstream `StepExchange.cpp`. Helper upstream không tự bảo đảm AP203. Không nạp toàn `Macad.Managed`/UI chỉ để tránh viết helper có phạm vi nhỏ.
- [ ] Viết `GateA.WrongArchitectureRejected`, `GateA.MissingNativeDllDiagnostic`, `GateA.BridgeLoadsInWorkerRuntime`; lần đầu chạy với dependency path thiếu phải fail có diagnostic thay vì crash client.
- [ ] Implement worker `--probe`: chạy đúng x64 runtime, nạp bridge và thực hiện một primitive kernel đã xác minh trong API map; trả version/type/solid-check diagnostics, exit nonzero khi load/operation fail. Probe chạy trong process riêng, không chạy trên thread UI/net481.
- [ ] Implement `CadSession`: một active CAD job, scope sở hữu shape/session, giải phóng theo wrapper actual semantics; lặp probe trong worker mới và nhiều lần trong cùng worker để bắt stale native references. Ghi load paths thực tế, không sửa global PATH.

**Đạt khi:** kernel operation qua bridge chạy trong worker x64 và fault cases có diagnostic. Hoàn tất loader portion E05. Không chấp nhận chỉ `Assembly.Load` thành công mà chưa gọi kernel.

## P03 — STEP AP203 import/export và solid round-trip smoke

**Files:** `Tube.Cad/StepGateway.cs`, `SolidInspector.cs`, `Tube.Checks/KernelChecks.cs`, `RoundTripChecks.cs`, `debug_output/environment/`.

- [ ] Viết các case GateA: `OriginalImportsAsOneValidSolid`, `CutImportsAsOneValidSolid`, `LegacyImplementationLevelAccepted`, `UnitsNormalizedToMm`, `WriterProducesClassicAp203`, `RoundTripPreservesValidSolid`, `InvalidStepHasDiagnostic`, `SourceNotOverwritten`.
- [ ] Preflight input **trước recognition và trước external-reference resolution**: chỉ AP203 classic part/solid trong MVP. Thêm `Ap203e2Rejected`, `Ap214Rejected`, `Ap242Rejected`, `AssemblyOneSolidRejected`, `ExternalReferenceRejected`, `WireframeRejected`. Parse schema/header và product/representation structure bằng API/parser đã audit; không chỉ kiểm số solid hoặc label “STEP”. External ref bị từ chối, không tải file/network phụ thuộc.
- [ ] Implement import bằng signatures P02; thu transfer diagnostics, unit source/scale, root/body counts, valid-solid result và min/max entity tolerances. Không coi `ReadFile` success là solid hợp lệ.
- [ ] Implement writer: đặt AP203 classic/mm trước transfer đúng API version; kiểm transfer/write status. Writer working path riêng; không sửa text header để giả AP203.
- [ ] Re-import smoke STEP; kiểm actual schema `CONFIG_CONTROL_DESIGN`, mm, một connected valid solid. Smoke giữ bent shape; chưa chạy unbend và chưa công bố độ chính xác 0,05 mm.
- [ ] So sánh source hashes trước/sau; report gồm actual kernel/bridge/version, unit scale và native diagnostics.

**Đạt khi:** hai mẫu đi qua kernel và AP203 round-trip. Bất kỳ healing tự động phải ghi trước/sau và reason; không dùng silent healing để biến invalid input thành pass.

## P03A — Numerical policy trước recognition, datum và Boolean

**Files:** `src/Tube.Domain/NumericalPolicy.cs`, `tests/Tube.Checks/PolicyChecks.cs`, `docs/numerical-policy.md`; cập nhật API map với native resolution/operation-tolerance semantics đã audit.

- [ ] Thu từ P03: normalized entity tolerance min/max mm, native linear resolution, bounding/coordinate scale mm và nominal OD. Từ chối NaN/Infinity, negative tolerance, invalid OD; source uncertainty không thay actual entity tolerances.
- [ ] Chốt initial classification policy: `roundoffMm=32*2.220446049250313e-16*max(1,coordinateMagnitudeMm)`; `baseMm=max(inputMaxToleranceMm,nativeLinearResolutionMm,roundoffMm)`; `RecognizeLinearMm=4*baseMm`; `InterfaceClearanceMm=8*baseMm`; `RecognizeAngularRad=atan2(RecognizeLinearMm,ODmm)`; dimensionless relative floor `64*2.220446049250313e-16`. Đây là ngưỡng phân loại ban đầu cần calibration, không là proof sai số hình học. Không dùng `.NET double.Epsilon` thay machine epsilon.
- [ ] Đặt guard ban đầu `MaxWorkingLinearMm=0.005` (10% của acceptance0.05mm); nếu RecognizeLinearMm/required operation tolerance vượt guard thì QualityFailure, không tự tăng acceptance. Boolean fuzzy additive ban đầu0, sewing tolerance không lớn hơn RecognizeLinearMm; xác minh ý nghĩa thực tế của tham số với API version trước gọi. Nếu kernel đòi ngưỡng khác, ghi calibration/metric và sửa policy trước operation.
- [ ] Viết threshold cases cho distance/angular nằm dưới/trên ngưỡng, coordinate scale lớn làm vượt guard, mm/inch physical equivalence, invalid floating values. Policy được serialize vào report và truyền explicit vào recognition/scope/datum/partition/join; không có module tự chọn epsilon khác.
- [ ] Chạy Policy suite trước P06. Calibration sau đó có version và chạy lại các fixture bị ảnh hưởng. Acceptance/end-to-end certifier vẫn độc lập working tolerances; các hệ số4/8 và guard0.005 chưa được gọi là production policy trước Gate C.

**Đạt khi:** policy có units/provenance/threshold tests, các module sau nhận cùng policy. Import/runtime smoke P03 có thể chạy trước policy vì chưa recognition/split/join; mọi geometry decision từ P05 trở đi dùng P03A.

## P04 — IPC net481 ↔ worker và hoàn tất Gate A

**Files:** `Protocol.cs`, `JobContracts.cs`, `Tube.Transport/*`, `Tube.Client/*`, `Tube.Worker/PipeServer.cs`, `Tube.Checks/ProtocolChecks.cs`, `Tube.ClientChecks/Program.cs`.

- [ ] Tạo DTOs theo bảng mục3. `Operation` hỗ trợ đúng `GetCapabilities`, `SubmitJob`, `GetStatus`, `CancelJob`, `GetResult`; payload/status phải gắn request/job/input identity. Khi chưa có geometry, SubmitJob chỉ chạy pipeline import-inspect smoke và capability ghi rõ operation mode.
- [ ] Chốt semantics datum: `AwaitingDatum` công bố resolved defaults/preview và job có thể tiếp tục với defaults, không đợi một RPC chưa định nghĩa. UI đổi start/offset thì cancel job cũ và SubmitJob với datum mới; output cũ bị invalidate. Không reuse cùng JobId cho hai datum khác nhau.
- [ ] Viết protocol cases: fragmented header/body reads, EOF giữa frame, zero/oversize frame, invalid UTF-8/JSON, unsupported major, compatible unknown minor fields, wrong correlation ID, Unicode path, invariant decimal khi culture `vi-VN`.
- [ ] Implement framing `uint32` little-endian byte count + UTF-8 body, tối đa 4 MiB/message; `ReadExactly` loop tới đủ byte hoặc EOF. Reject trước allocate khi quá giới hạn; preview qua artifact riêng. Pipe byte mode, một connection/request stream có serialization rõ ràng.
- [ ] Implement local pipe/server: unique session pipe name, local current-user access, handshake version; xác minh API security descriptor phù hợp hai runtime từ official docs trước coding. Client khởi worker bằng path cố định, argument quoting an toàn, hidden window; native stdout/stderr vào log riêng. Host sở hữu worker của mình, không kill worker/process không thuộc session.
- [ ] Chạy `Tube.ClientChecks.exe` net481 thật: handshake → submit hai source → poll status → nhận report → shutdown; worker x64 báo versions. Lặp với net481 client x86 và x64 để xác minh IPC không phụ thuộc HMI bitness. Chạy GateA suite bằng script chuẩn.

**Đạt khi:** GateA và bootstrap E06 pass; lưu environment verification. Nếu actual controller OS/bitness chưa biết, chỉ đánh dấu development/runtime PoC đã đạt, không đánh dấu deployment controller đã kiểm chứng.

## P05 — Geometry math và datum frames độc lập kernel

**Files:** `Tube.Domain/GeometryMath.cs`, `TubeModel.cs`, `Tube.Checks/MathChecks.cs`.

- [ ] Định nghĩa `Vec3` với X/Y/Z doubles và Add/Subtract/Scale/Dot/Cross/Length/Normalize; `Frame` với Origin/R/S/T; `StationedTransform` với SourceFrame và StationMm. Normalize từ chối vector quá nhỏ theo numerical policy có đơn vị phù hợp; mọi input số phải finite.
- [ ] Viết test frame thuận tay phải, inverse round-trip, determinant+1, distance preservation; dùng case xác định bên dưới. Viết trường hợp tangent song song +Z dùng +X fallback và bend180° dùng arc axis.
- [ ] Implement initial frame bằng source +Z projection, fallback +X khi projection norm<1e-6. Angular offset nghĩa là quay reference R/S quanh T theo right-hand convention; vì tọa độ dùng basis transpose, feature có angle `phi` sẽ thành `phi-offset`. Line frame không đổi, arc dùng signed Rodrigues rotation quanh arc-plane binormal. Dùng normalization/dimensionless thresholds đã ghi trong P03A, không dùng linear mm cho vector đơn vị.
- [ ] Implement station `sum(lineLength + CLR*abs(signedAngleRad))`. Không dùng chord length cho bend, không suy arc angle từ acos không dấu; frame rotation dùng signed angle còn developed length luôn không âm.
- [ ] Chạy Math suite: đổi A/B, nonplanar bends, zero-angle/invalid-radius rejection, 180° arc và clocking equivalents. Double tolerances của algebra tests định nghĩa riêng; không dùng 0,05 mm che lỗi frame.

Hợp đồng phép biến đổi, đủ để implement bằng Dot/Cross/Rodrigues:

```text
q = p - frame.Origin
ToStraight(p) = (Dot(q,R), Dot(q,S), Dot(q,T) + station)
ToSource(u)   = Origin + R*u.X + S*u.Y + T*(u.Z-station)
Rotate(v,k,a)= v*cos(a) + Cross(k,v)*sin(a) + k*Dot(k,v)*(1-cos(a))
Require: |R|=|S|=|T|=1; Dot(R,S)=Dot(S,T)=Dot(T,R)=0; Dot(Cross(R,S),T)>0
```

Oracle test độc lập:

```text
Frame: Origin=(10,20,30), R=(0,1,0), S=(0,0,1), T=(1,0,0), station=100
p=(12,23,34)  → ToStraight=(3,4,102); ToSource returns p (1e-10 mm algebra check)
Bend CLR100, angle90deg → developed length=157.07963267948966 mm (1e-10 mm)
Rotate((1,0,0), axis(0,0,1), angle90deg) → (0,1,0) (1e-12 components)
R17 and clocking chord0.05mm → angle≈0.168517deg (rounded oracle tolerance5e-7deg)
```

**Đạt khi:** Math suite pass không cần native kernel; frames proper rotation, không phản chiếu bevel/cut orientation.

## P06 — Carrier recognition từ chỉ một cut STEP

**Files:** `Tube.Cad/CarrierRecognizer.cs`, `Tube.Domain/TubeModel.cs`, `Tube.Checks/CarrierChecks.cs`.

Checkpoint 2026-11-16: bounded carrier core verified by16Carrier cases; see
[slice](2026-11-16-step-tube-unbend-carrier-chain.md) and
[evidence](../../carrier-chain-verification.md). Cut-only recognition and
original/cut interface correspondence pass. Terminal endpoints/lengths and total
developed length remain unresolved until P07 CutEnvelope; the full-length part of
the last checkbox is intentionally open. No GateB/C or unbend claim follows.

- [x] Viết `Carrier.CutOnlyRecognizesFourLinesThreeArcs`, `Carrier.MatchesRoundedReferenceRadiiAngles`, `Carrier.SplitPeriodicFacesEquivalent`, `Carrier.CutCylinderNotCarrier`, `Carrier.BSplineCutAllowed` trước implementation.
- [x] Trích support geometry cylinder/torus bằng verified adaptor và P03A policy; nhóm theo trục/center/radii và connectivity. Canonicalize axis sign để cylinder cùng trục không bị tách vì direction ngược. Phải phân biệt support-group equivalence với face adjacency: cut có thể chia cylinder thành các bounded patches không trực tiếp kề nhau. Execution slice geometry phải chốt graph merge/order/ambiguity rules trước coding; không nhóm chỉ theo face count hoặc radius.
- [x] Tìm annular carrier OD/ID consistency16/17mm của mẫu; cut cylinders R7.75893/R25 không thuộc carrier. Xây graph line/arc interfaces từ geometry+trimming+connectivity; mỗi node/end có reference tới bounded B-rep region, không dùng STEP entity number làm persistent ID.
- [x] Order open chain; kiểm G1, degree/end count, consistent section và arc plane/center/CLR. Nếu có nhiều lời giải đạt tolerance thì diagnostic `AmbiguousCarrier`; không chọn ngẫu nhiên. Analytic carrier đủ, B-spline cut faces được giữ là payload.
- [ ] Chạy trên cut **mà không truyền original vào recognizer**. Trong test riêng mới dùng original để so carrier. So sánh radii/angles theo catalog; original ideal length chỉ assert trên original với cùng reference.

**Đạt khi:** recognition chỉ cần cut input và không loại 5 B-spline cut faces. Không kết luận cut output length bằng1505.309593mm.

## P07 — Scope checks, synthetic fixtures và CutEnvelope datum

**Files:** `ScopeValidator.cs`, `DatumResolver.cs`, `FixtureBuilder.cs`, `tests/fixtures/catalog.json`, `CarrierChecks.cs`.

Checkpoint2026-11-16: core ScopeValidator and CutEnvelope/stationed frames now
implemented in [P07/P07A slice](2026-11-16-step-tube-unbend-scope-datum-comparator.md).
Scope6cases and Datum8cases cover supplied input, straight/bend feature scope,
numerical interface clearance, full-face interior/trim/continuation extrema,
rounded terminal beyond vertices, actual source identity/reload and reverse end.
Full manufacturing-marker, NURBS-carrier, branch and other master fixture breadth
is still partial. Scope ownership does not prove that a future Boolean partition
preserves the same regions; P08must verify that separately. Full-scope checkboxes
below stay open where they include unimplemented broader acceptance.

- [ ] Tạo fixtures theo mục6, gồm `NonPlanarMarked` có one-sided markers và spline/bevel cuts sau các bend. Input-scope fixtures P03 gồm AP203e2/AP214/AP242, assembly một solid, external ref và wireframe; provenance/schema facts lưu catalog. Generated STEP/artifacts ở run directory, không sửa nguồn.
- [ ] Với positive synthetic: dùng recipes cố định ở mục6. Expected length tính trực tiếp từ constants của recipe, không gọi station/recognition code đang được test. Cuts có positions/axis/radii/planes cố định trong catalog; spline fixture lưu explicit control data và trimming bounds. Kiểm properties của từng fixture bằng kernel trước khi dùng, tránh converter đã đổi NURBS về analytic mà test vẫn gọi đó là negative NURBS case.
- [ ] Negative cases assert stable reasons: `MultipleBodies`, `BranchCarrier`, `SurfaceOnly`, `NonAnalyticCarrier`, `FeatureInBend`, `DamagedAnnularInterface`, `InvalidStep`; không dùng generic import failure cho mọi trường hợp. `NearInterfaceClear` phải có khoảng cách đo được lớn hơn numerical budget; `TouchesInterface` không được pass bằng tăng tolerance.
- [ ] Implement scope validation trước partition: bends feature-free, annular interfaces đầy đủ và topology có thể phân chia; feature chạm interface trong numerical tolerance trả diagnostic. Không tuyên bố chỉ match torus parameters là đã chứng minh bend không có cut.
- [x] Implement CutEnvelope bằng extrema trên **toàn bộ bounded terminal B-rep**, gồm interior extrema của spline/circle; chọn A/B lexicographic markers rounded0.001mm chỉ để gán nhãn, phát hiện tie để dùng deterministic secondary full-precision order và ghi diagnostic nếu indistinguishable. Chọn start end, +Z output và angular datum theo spec; save source hash/config.
- [ ] Chạy cases terminal spline extremum không nằm ở vertex, oblique ends, reverse A/B, reloaded same-input datum. Nếu pose/re-export làm hash khác, không tự dùng lại datum cũ khi chưa kiểm geometry correspondence.

**Đạt khi:** terminal stations có oracle, unsupported geometry bị từ chối trước biến đổi; cut envelope không giả dựng phần stock đã bị cắt mất.

## P07A — Comparator feasibility và baseline trước split/join

**Files:** `src/Tube.Cad/RegionComparator.cs`, `tests/Tube.Checks/ComparatorChecks.cs`, `docs/geometry-validation-method.md`, `docs/geometry-fixture-results.json`.

Checkpoint2026-11-16:5case provisional comparator implementation verifies inverse
output pose, two-way trim/hole checks,0.02/0.06shifts, localized between-grid peak,
and the supplied spline-cut AP203bent round-trip.49/49faces obtain interior probes
in both directions after narrow-face refinement. Its global maximum-error upper
bound remains null; every nonrejected result is Unverified. Source/output region
and trim-loop correspondence after Boolean operations remains a P08acceptance
prerequisite. See [method](../../geometry-validation-method.md); no GateB/C pass.

- [ ] Chạy spike trên StraightPlain/SplineCutOnStraight: identity, known rigid transform, then AP203 round-trip; ghi bounded-region correspondence, support geometry, trim loops và cut-wall coverage. Tách metric lower/upper-bound đã chứng minh với diagnostic sampling/volume; unknown bound dùng nullable value và trạng thái Unverified.
- [x] Comparator contract: `Compare(P_i,Inverse(T_i)(Q_i),policy)` trả region coverage, topology/correspondence diagnostics, observed distances, conservative bounds nếu có và method ID. Không trả bool “geometry equal” từ face count/volume/nearest-point minimum. T_i luôn source→straight.
- [ ] Gate B baseline: mọi source region được accounted, correspondence không mơ hồ, topology checks pass, không có measured lower bound vượt acceptance; sampling/volume chỉ diagnostic. Để đánh dấu các metric Verified phải có upper bound, nếu thiếu thì toàn kết quả provisional/Unverified. Gate C vẫn bắt buộc mọi metric có proof/bound.
- [x] Viết perturbation cases: rigid identity, trim/hole deletion, normal shift0.02/0.06mm, localized spline error giữa samples. Provisional comparator phải phát hiện known errors hoặc trả Unverified có lý do; không được trả Verified cho case thiếu bound. Sửa coordinate-frame mistake bằng nonidentity pose test ở mục7.
- [x] Ghi feasibility: phương pháp nào đã đủ trên spline mẫu, phương pháp nào cần P11; nếu không có correspondence/coverage đáng tin để đánh giá split thì dừng mở P08, hoàn thiện phương pháp hoặc sửa execution slice. Không âm thầm thay acceptance bằng volume.

**Đạt khi:** P08/P10 có comparator implementation/coverage baseline để gọi và biết rõ giới hạn. Feasibility không chứng nhận toàn bộ accuracy; full bounded certification tiếp tục P11/P12.

## P08 — Phân vùng B-rep cục bộ tại straight/bend interfaces

**Files:** `RegionPartitioner.cs`, `TubeModel.cs`, `Tube.Checks/PartitionChecks.cs`.

Checkpoint2026-11-16: supported P08partition passes13cases in full113execution
regression. Existing source rings already form every splitting boundary; the
reviewed slice therefore extracts full source faces and adds native-ring caps
instead of performing unnecessary Boolean intersections. Copy history plus
original occurrence orientations, geometry/trim identity and actual output
inspection establish correspondence. All source faces are accounted; paired caps
cancel to reconstruct the exterior. Missing ring topology rejects instead of
using an unreviewed fallback. Volume is diagnostic; B004and missing continuous
error bounds remain explicit. No GateB/C or straight STEP acceptance. See
[P08 slice](2026-11-16-step-tube-unbend-partition.md) and
[verification](../../p08-verification.md).

- [x] Viết cases `Partition.AllMaterialAccountedFor`, `Partition.StraightCutFacesPreserved`, `Partition.CloseLegNotCaptured`, `Partition.Bend180`, `Partition.CutAtInterfaceRejected`.
- [x] Xây bounded splitting tools theo từng interface/connected neighborhood từ carrier. Không dùng plane vô hạn để chọn theo half-space khi ống gập sát. Candidate assignment dựa vào connectivity/analytic support và station neighborhood, không chỉ bounding box.
- [x] Split cục bộ bằng API map; thu history/mapping nếu API cung cấp, lưu region/job IDs và original face references còn hợp lệ trong scope. Không serialize native handles trong report.
- [x] Kiểm partition coverage bằng comparator P07A và policy P03A: reconstruct union và accounted region/cut-wall coverage, topology/correspondence không mơ hồ. Volume/samples là diagnostic; so hai chiều bằng method đã ghi và ghi Unverified nếu thiếu bound. Không dùng provisional Gate B pass làm maximum-error proof.
- [x] Chạy cut sample và `CloseParallelLegs`; xác minh mỗi straight portion mang cả outer/inner/cut/trimmed spline faces, bend portions chỉ feature-free material. Ghi pre-fuse diagnostic B-rep/preview ở run directory.

**Đạt khi:** every bounded source region được giải thích; không có cut face bị bỏ vì không analytic. Partition fail thì dừng job trước transform.

## P09 — Duỗi các straight portions và tạo bend replacements

**Files:** `TubeUnbender.cs`, `Tube.Checks/UnbendChecks.cs`.

- [x] Viết `Unbend.RigidStraightPreservesFullWallCut`, `Unbend.NonPlanarFrameClocking`, `Unbend.ReverseStartEnd`, `Unbend.OffsetClocking`, `Unbend.CLRNotOuterRadiusLength`, `Unbend.CutOnlyInput` theo downstream oracles mục7. Thêm mutation: cố tình reset frame ở mỗi straight hoặc đổi dấu second-arc rotation; NonPlanarMarked phải fail. Không chỉ so lại với inverse transform của chính engine.
- [x] Dùng StationedTransform từ P05/P07 lên **toàn bộ shape** của từng straight portion. Convert managed rotation/translation sang native transform đúng matrix convention trong API map; kiểm trên asymmetric marker fixture để phát hiện transpose/sign error.
- [x] Mỗi bend thành straight annular solid OD/ID tương ứng, length=CLR*angleRad; centerline +Z và station interval chính xác. Verify cylinder ends trùng annular interface planes sau transform trước fuse.
- [x] Giữ pre-fuse transformed pieces và inverse transforms để validator đối chiếu nguồn; không tính lại cut bằng radial extrusion/outer contour projection. Không áp K-factor hoặc bend compensation.
- [x] Chạy Unbend suite tới pre-fuse pieces; kiểm centerline length synthetic, sample stations, normals/right-handed clocking. Dùng source cut input duy nhất cho product path; original chỉ là test oracle riêng.

**Đạt khi:** cut local geometry được mang bằng proper rigid transforms và bend length đúng CLR. Chưa gọi assembled output là valid solid trước P10.

## P10 — Join solid, calibration và Gate B provisional

**Files:** `SolidAssembler.cs`, `Tube.Worker/JobCoordinator.cs`, `JobArtifacts.cs`, `UnbendChecks.cs`, `docs/geometry-fixture-results.json`.

- [x] Viết `Join.OneConnectedValidSolid`, `Join.NoOpenBoundary`, `Join.NoCutWallLoss`, `Join.FailureDoesNotPublish`, `Join.HealingOutsideBudgetFails`. Expected sample: straight solid có cùng cut-bearing bounded regions sau inverse transform.
- [x] Dùng NumericalPolicy P03A, log giá trị actual mỗi operation; nếu cần calibration thì version policy và chạy lại threshold/scope/partition cases trước tiếp tục. Không định nghĩa epsilon mới tại join hoặc uniform-reset entity tolerance;0.05mm không phải fuzzy setting.
- [x] Fuse/sew theo API đã audit; kiểm một connected valid solid/closed shell, checker diagnostics và OD/ID. Healing before/after dùng comparator P07A: measured failure thì Failed, thiếu coverage thì dừng sửa, thiếu bound nhưng coverage đủ thì provisional/Unverified. Không gọi healing “trong budget” chỉ từ sampling. Final bound do P11/P12 quyết định.
- [x] Implement coordinator pipeline/state transitions tới provisional validation. Mỗi native job tuần tự; report chứa source/partition/transform/join diagnostics. Giữ intermediate result trong job directory, chưa publish AP203 như output Verified.
- [x] Chạy Carrier+Partition+Unbend trên cặp mẫu và positives synthetic; lưu case metrics/visual artifacts, xác nhận source hashes. GateB đạt khi sample cut-only cho một valid straight solid; record chất lượng chứng minh ở mức nào, không gộp GateC chưa chạy.

**Đạt khi:** GateB có bằng chứng kernel thật. Nếu topology tốt nhưng chưa có maximum-error bound thì trạng thái vẫn `Unverified` khi yêu cầu publish kết quả.

## P11 — Hoàn thiện bounded geometry certification từ baseline P07A

> P11 checkpoint2026-11-16: supported bounds and15 Validation cases pass; 171 test executions pass (153 full baseline + 18 final targeted). Full-job station/section/envelope/clocking/InputReference and some trim bounds remain unresolved, so P11/GateC are not complete. STEP round-trip remains P12. See `docs/p11-verification.md` and the active bounded-verification slice.

**Files:** `docs/geometry-validation-method.md`, `Tube.Cad/GeometryVerifier.cs`, `Tube.Checks/ValidationChecks.cs`.

- [ ] Required regions: cut walls/inner+outer boundaries, replacement cylinders/interfaces, station, OD/ID, terminal envelope, clocking. Với T_i source→straight, so `Compare(P_i,Inverse(T_i)(Q_i))`, P_i là original bounded source region, Q_i là corresponding final/re-imported output region. Hoặc so `Compare(T_i(P_i),Q_i)`; không áp inverse lên source. Bổ sung independent station/clocking oracle mục7 để tránh constructor và validator cùng sai.
- [x] Lập method proof cho hai chiều. Ưu tiên analytic equivalence/parameter bounds khi đủ điều kiện; với B-spline/rational cut cần bound support surface **và** trimmed domains/curves. Kiểm exact representation correspondence chỉ được dùng khi knot/control/weight/domain correspondence đã xác minh; trùng face count không đủ. Lưu references của native distance/extrema APIs thực sự dùng và giới hạn của chúng.
- [ ] Nâng từng metric provisional P07A thành bounded hoặc giữ Unverified; không loại metric khó để ép GateC pass. Nonidentity pose regression phải so cùng coordinate frame theo mục7, cả trước/sau fuse và STEP round-trip.
- [x] Nếu dùng subdivision, mỗi cell phải có conservative distance/enclosure bound cho toàn cell và covered trimmed domain; chứng minh termination/remaining uncertainty. Mesh deflection/vertex samples chỉ là dữ liệu hỗ trợ nếu chưa có bound tương ứng. Ghi rõ mọi numeric rounding allowance vào upper bound.
- [x] Viết tests có known perturbation: rigid copy0mm; translate normal0.02mm/0.06mm; tiny local spline bump0.06mm giữa sampling nodes; reversed/shifted trim loop; hole bị mất nhưng face count gần giống; shell invalid dù distance nhỏ. Oracle0.02 pass khi upper≤0.05;0.06 fail khi lower>0.05; interval straddles limit → Unverified.
- [x] Implement verdict theo hợp đồng dưới. Toàn job Verified chỉ khi topology pass và mọi required metric Verified. Unsupported/unbounded comparison trả Unverified kèm region/reason; không tự chuyển thành pass dựa vào RMS.
- [x] Chạy Validation suite và chốt method document có inputs/assumptions/coverage/max bounds, including post-fuse face reparameterization. Nếu chưa chứng minh bound cho spline cut mẫu thì GateC chưa đạt; tiếp tục method work trước khi gọi geometry engine đạt mục tiêu0.05mm.

```text
Metric interval [L,U] bounds true maximum deviation D: 0 <= L <= D <= U
If invalid topology or independent mandatory check fails: Failed
Else if proven U <= 0.05mm: Verified
Else if proven L > 0.05mm: Failed
Else: Unverified
No bound / heuristic samples only: Unverified
Whole job Verified = topology checks pass AND every mandatory metric is Verified
```

**Đạt khi:** method có căn cứ bảo thủ và test bắt được localized error, trim mismatch và invalid topology. Đây là discovery có khả năng ảnh hưởng release scope; không hứa trước mọi STEP spline đều được chứng nhận.

## P12 — Export/re-import acceptance và publication

**Files:** `StepRoundTripVerifier.cs`, `StepGateway.cs`, `JobArtifacts.cs`, `RoundTripChecks.cs`, `docs/geometry-fixture-results.json`.

- [ ] Viết `RoundTrip.SampleCutsSurvive`, `RoundTrip.SchemaClassic203`, `RoundTrip.MmOneValidSolid`, `RoundTrip.EndToEndBudget`, `RoundTrip.OutputPathCollision`, `RoundTrip.ExportFailureKeepsSource`, `RoundTrip.UnverifiedNotPublishedAsVerified`.
- [ ] Export assembled shape vào job working directory bằng writer P03; kiểm status. Re-import bằng clean session; đo bằng P11 lại so original input reference/ideal regions, **không** cộng thêm0.05mm tolerance cho translator.
- [ ] Tìm correspondence sau fuse/export theo geometry+region/station, không theo STEP entity/face order. Nếu correspondence mơ hồ thì diagnostic/Unverified. Ghi method/bounds và artifact hashes của bản đọc lại.
- [ ] Publish chỉ sau tất cả checks: unique basename/output directory được request cho phép, không overwrite, stage tại filesystem output rồi rename/move atomic khi khả thi, report/hash gắn đúng file cuối. Khi cross-volume, copy-to-new staging rồi verify hash trước rename. Failure/cancel không để partial file có tên final Verified.
- [ ] Chạy RoundTrip suite gồm original, cut và fixtures; source hashes không đổi. Thử import SOLIDWORKS và reader độc lập khi có, ghi app version/result; nếu unavailable ghi `NotRun`, không thay bằng ảnh preview. GateC numerical và external-interoperability acceptance báo riêng, không giấu missing check.

**Đạt khi:** final file AP203 đọc lại là một valid straight solid và thỏa total budget với method P11. Sản phẩm có thể giữ diagnostics của failed/unverified jobs nhưng UI không trình chúng như output đã đạt.

## P13 — Mesh preview và artifact contracts

**Files:** `PreviewMesher.cs`, `PreviewContracts.cs`, `JobArtifacts.cs`, `ProtocolChecks.cs`.

- [ ] Định nghĩa artifact schema gồm job/input identity, source/straight coordinate frame, units mm, vertices/normals/indices và triad/end/centerline overlays. Mesh tolerance là preview setting riêng, không là geometry acceptance.
- [ ] Viết cases index bounds, finite coordinates, triangle winding/normals, stale job/hash rejection, mismatched units, artifact missing/truncated và preview quá lớn không vào pipe message.
- [ ] Generate preview từ source và result B-rep bằng tessellation API P02. Reflection/translation của UI chỉ phục vụ camera; dữ liệu +Z/datum giữ nhất quán. Có mapping region ID cho diagnostics nhưng không dùng triangle IDs làm B-rep identity.
- [ ] Lưu artifact dưới job directory, hash/report và path containment check trước client load; không cho payload path tùy ý thay worker executable hoặc overwrite source. Kiểm controlled local path theo actual implementation, không tự mở network share từ job result.
- [ ] Chạy protocol/artifact tests; xác nhận meshing fail không làm bỏ qua solid validation hoặc thay B-rep export bằng mesh.

**Đạt khi:** preview có contract chạy được giữa runtimes và bị ràng buộc với đúng job; precision của preview không được hiện như độ chính xác đã kiểm chứng.

## P14 — Shared WPF panel net481

**Files:** `Tube.Wpf/*`, `Tube.Client/TubeClient.cs`, `docs/integration-guide.md`.

- [ ] Tạo panel có input selector, bent/straight preview, start A/B, clocking offset, carrier/station table, progress/cancel, report và export action. Mặc định CutEnvelope/+Z/source-reference theo spec; không yêu cầu dialog xác nhận cho từng job dùng defaults.
- [ ] ViewModel nhận `TubeClient` và host-owned worker configuration; không lấy native handle hoặc controller motion service. Bind busy/terminal states; native tasks không trên Dispatcher thread.
- [ ] MeshPresenter dùng WPF managed Viewport3D/MeshGeometry3D, camera fit, triad A/B/clocking overlays; kiểm camera transform không làm đảo handedness của marker. UI hiển thị unsupported/fail/unverified cùng lý do/region.
- [ ] Verification với stub client: job cũ kết thúc sau job mới bị bỏ, cancel không freeze UI, sửa datum invalidate result cũ, export chỉ enabled với current-input/current-datum Verified job. Không unit-test XAML setter đơn giản; dùng scenario checks cho state/correlation có rủi ro.
- [ ] Hoàn thiện checklist manual UI để P15 thực hiện bằng host stub/standalone: load sample, reverse end, change angle, preview/report, resize, cancel và reopen. P14 chỉ nghiệm thu panel compile/stub state scenarios, không chờ executable P15 chưa được tạo.

**Đạt khi:** shared net481 panel compile và pass state/correlation checks không phụ thuộc Macad workspace; manual runtime acceptance thuộc P15. UI hoàn thành không thay việc GateC đạt.

## P15 — Standalone và host stub tích hợp

**Files:** `Tube.Standalone/*`, `tests/Tube.HostStub/*`, `docs/integration-guide.md`.

- [ ] Standalone MainWindow chỉ host `TubePanel` và cấu hình worker/client lifecycle. Shared geometry nằm trong worker, không copy algorithm vào UI app.
- [ ] HostStub net481 tích hợp cùng panel trong một window mô phỏng controller; chạy x86 và x64. Stub chỉ có job-preparation interface, không tham chiếu driver máy thật.
- [ ] Document host API: khởi/tắt worker thuộc session, panel creation/dispose, subscribe status/result, paths/log location và artifact lifetime. Host giữ quyền import result vào job của controller; module không tự gửi lệnh máy.
- [ ] Chạy cùng sample và datum trong hai host; đối chiếu normalized result metrics/transforms/schema, không ép byte-identical STEP khi timestamp/product metadata khác. UI vẫn responsive khi worker làm Boolean.
- [ ] Thực hiện manual UI checklist P14 trên hai host: load/reverse/clock offset/preview/report/resize/cancel/reopen; lưu evidence ở debug_output/ui. Thiếu GUI tool hoặc runtime check ghi NotRun, không đánh dấu GateD pass.
- [ ] Ghi deployment OS/runtime/bitness matrix đã thử; controller source/integration thật chưa được cung cấp thì không đánh dấu đã tích hợp controller sản xuất.

**Đạt khi:** một panel/SDK và một worker chạy trong hai host thử nghiệm, có hướng dẫn cắm module net481.

## P16 — Cancellation, worker failure và phục hồi client

**Files:** `JobCoordinator.cs`, `WorkerProcess.cs`, `TubeClient.cs`, `RecoveryChecks.cs`, `Tube.ClientChecks/Program.cs`.

- [ ] Viết fault cases: worker exit giữa import/Boolean/export, EOF, protocol-major mismatch, hung kernel, timeout, late result sau cancel, stale preview, output path denied, disk-write failure. Fault injection chỉ dùng worker/test artifacts của session.
- [ ] Implement cooperative cancel tại safe checkpoints; nếu native call không đáp ứng thì host có thể terminate **worker do session này sở hữu**, chờ exit rồi tạo worker mới. Không dùng process-name kill/global cleanup.
- [ ] Coordinator xử lý terminal state một lần, persist reason, không publish partial result. Client correlate job/request/input hash, invalidate stale result và cho retry bằng job ID mới.
- [ ] Test cancel/timeout trong cả net481 console client và UI stub; client event được marshal đúng context, không deadlock Dispatcher. Worker restart không reuse shape handles/job state cũ.
- [ ] Chạy Recovery suite và các gate bị ảnh hưởng. Log resource trends qua repeat jobs; giới hạn timeout/memory dựa trên measured fixture behavior được cấu hình qua host, không đoán một giá trị universal.

**Đạt khi:** lỗi native không khóa host hoặc phát hành output sai trạng thái. Không coi worker process isolation là bảo đảm toàn bộ controller sẽ an toàn trên máy thật.

## P17 — Packaging, clean-machine acceptance và Gate D

**Files:** `docs/release-checklist.md`, `docs/integration-guide.md`, `docs/environment-lock.json`, `docs/third-party-notices.md`, `docs/PROJECT_STATUS.md`; release artifacts dưới `artifacts/` khi triển khai.

- [ ] Khóa SDK/bridge/OCCT/native package versions, CPU architecture, license notices và runtime prerequisites theo bản build thật. Managed client package không mang Macad native dependency vào net481 process.
- [ ] Package worker/native DLLs theo local layout đã test; không dựa vào developer global PATH hoặc DLL từ một OCCT khác trên máy. Tách SDK/UI package và worker package nhưng version compatibility được kiểm bằng handshake.
- [ ] Trên environment sạch phù hợp supported OS, chạy installer/prerequisite validation, GateA, positive/negative round-trip fixtures, standalone và host stub. Nếu chưa có environment sạch thì ghi release check NotRun; không gọi production-ready.
- [ ] Chạy `Check.ps1 -Suite All`, manual SOLIDWORKS/independent reader nếu có, verify original hashes, scan output/report references và version manifest. Kiểm chéo lower/upper bounds thay vì chỉ tổng số tests pass.
- [ ] Cập nhật status với từng Gate0/A/B/C/D Pass/Fail/Unverified/NotRun, evidence paths và các ràng buộc còn lại. Chỉ đánh dấu app hoàn thành khi gates bắt buộc đã đạt; machine compensation/toolpath/motion vẫn ngoài scope sản phẩm này.

**Đạt khi:** release candidate có provenance, supported deployment và evidence; không có phát lệnh máy trong acceptance của plan.

## 4. Coverage và các điểm quyết định

| Yêu cầu/spec | Task triển khai | Bằng chứng nghiệm thu |
|---|---|---|
| R01 constant circular tube, features ngoài bend | P06–P10 | Cut-only recognition, positives/negatives, region coverage |
| R02 SOLIDWORKS STEP | P03/P06/P12 | Hai source hashes, import và round-trip reader |
| R03 AP203 + cut geometry/station/clocking | P03/P05/P08–P12 | Actual schema, full-wall cut comparison, bounded metrics |
| R04 hai host WPF | P14/P15 | Standalone + net481 host stub dùng cùng panel/client |
| R05 .NET Framework4.8.1 | P00/P01/P04/P15 | Target/reference audit, runtime IPC x86/x64 |
| R06 maximum0.05mm end-to-end | P03A/P07A/P11/P12 | Early policy/comparator baseline, final lower/upper bounds, post-reimport checks |
| R07 end/datum recommendation | P05/P07/P09/P14 | CutEnvelope spline extrema, reverse start, angular offset |
| Spec input/errors/units/unsupported | P03/P04/P07/P16 | AP203e2/AP214/AP242/assembly/external-ref/wireframe rejected, stable codes and units |
| Spec cancel/native failure/publication | P04/P12/P16 | Fault injection, retry and no partial/stale final result |
| User yêu cầu tự cài dependency | P00/P02/P04 | Bootstrap E00–E06 và actual build/loader evidence |

Ba điểm chưa được coi là kết luận kỹ thuật: stack chạy được (P00/P02), split/join giữ geometry mẫu (P07A–P10), maximum deviation có bound (P11/P12). Các execution slices mở theo evidence, không triển khai toàn bộ master plan như một script. Numerical policy trước geometry decisions, comparator baseline trước partition, certification cuối trước publish Verified.

## 5. Handoff

Task đầu tiên là runtime slice S00/S01 tương ứng P00/E01 compatibility + manifest, sau đó agent tự cài prerequisites trong phạm vi đã yêu cầu. Native coding sau audit S03 và coding-slice gate S04; geometry coding chỉ mở khi có execution slice cụ thể cùng P03A/P07A dependencies. Thực hiện inline; technical approval/admin prompts đi qua cơ chế môi trường khi phát sinh.

Bản kế hoạch này chưa chạy build/test ứng dụng. Verification tại thời điểm viết plan chỉ kiểm scope, đường dẫn tài liệu, consistency, source hashes và coverage; các checkbox implementation vẫn để trống.

## 6. Synthetic fixture recipes để tránh oracle vòng tròn

Mọi tọa độ dưới tính mm, OD34/ID32, right-handed XYZ. Tube material là outer carrier trừ inner carrier; generator dùng native construction primitives từ API map, không gọi recognizer/unbender để sinh expected results. Tại các line/arc interfaces phải tạo closed annular material và kiểm một connected solid trước khi ghi STEP. Local cuts tham chiếu frame của straight recipe, không tham chiếu output do app tính.

| Fixture | Construction và expected result |
|---|---|
| `StraightPlain` | Annular cylinder +Z từ z0 đến200; CutEnvelope length200; no bends |
| `Planar90` | Line `(0,0,0)→(0,0,100)`; arc center `(100,0,100)`, axis +Y, radius100, angle+90° đến `(100,0,200)`; line +X dài200 đến `(300,0,200)`; length `300+50π =457.07963267948966` |
| `NonPlanarTwoBends` | Theo Planar90 đến `(300,0,200)`; arc center `(300,100,200)`, axis +Z, radius100, angle+90° đến `(400,100,200)`; line +Y dài100; length `400+100π =714.1592653589793` |
| `Bend180` | Line +Z dài100; arc center `(100,0,100)`, axis +Y, radius100, angle+180° đến `(200,0,100)`; line -Z dài100; length `200+100π =514.1592653589793` |
| `CloseParallelLegs` | Line +Z dài100; arc center `(20,0,100)`, axis +Y, radius20, angle+180° đến `(40,0,100)`; line -Z dài100; parallel-leg outer gap6; length `200+20π =262.8318530717959` |
| `ObliqueEnds` | Start với StraightPlain dài220; retain `z >= 5+0.2x` và `z <= 200+0.1y`. Terminal outer extrema z1.6 và201.7, CutEnvelope length200.1; không dùng end-plane axis intercept5 và200 như envelope |
| `SplineTerminalExtremum` | Straight +Z dài240; giữ phần `z <= g(x)`, với g là graph cubic Bezier XZ poles `(-40,200),(-40,220),(40,220),(40,200)`, weights1, knots0/1 multiplicities4; sweep graph theo Y[-40,40]. Derivative của z(t) cho max215 tại t0.5/x0, nằm trong face/edge parameter domain; start envelope0, length215. Đặt seam cylinder ở +X và xác minh extrema x0/y±17 không bị converter biến thành boundary vertices |
| `SplineCutOnStraight` | Trên straight +Z dài100, cutter sweep theo X từ-40 tới40 của closed YZ profile: rational cubic top edge poles `(y,z)=(-5,30),(-5,40),(5,40),(5,30)`, weights `[1,2,2,1]`, knots `[0,1]`, multiplicities `[4,4]`; close bằng lines `(5,30)→(5,20)→(-5,20)→(-5,30)`. Xác nhận resulting cut face giữ rational/spline representation; cần controlled B-spline construction nếu sweep exporter chọn representation khác |
| `NearInterfaceClear` | Planar90; hole axis +X qua `(0,0,95)`, radius2, cutter x[-40,40]; closest axial cut extent z97, cách interface3. Chỉ coi clear khi actual numerical budget nhỏ hơn khoảng cách này |
| `TouchesInterface` | Hole như trên, center z98, radius2; touches interface z100; expected DamagedAnnularInterface hoặc FeatureInBend theo measured topology, tuyệt đối không Verified |
| `CutIntoBend` | Hole center z99, radius2 trên Planar90; phần cutter vượt z100 vào bend; expected FeatureInBend, kiểm fixture thật sự cắt torus trước assertion |
| `TwoSolids` | Hai StraightPlain disjoint; bản thứ hai translate +X100; expected MultipleBodies |
| `Branch` | Union outer cylinders: main +Z dài200 và branch +X dài100 bắt đầu tại `(0,0,100)`; subtract union tương ứng inner cylinders để thông bore; kiểm một branched connected solid; expected BranchCarrier |
| `SurfaceOnly` | Lấy outer lateral shell của StraightPlain, không cap/inner solid; expected SurfaceOnly |
| `NonAnalyticCarrier` | Convert carrier của StraightPlain thành NURBS surface representation trước STEP write; re-import xác nhận native support vẫn NURBS; expected NonAnalyticCarrier. Nếu translator tái nhận diện analytic thì fixture không hợp lệ cho case này, ghi fixture-generation failure |
| `InchEquivalent` | Physical geometry StraightPlain200mm; ghi input inch với coordinates/radii chia25.4 và khai báo inch. Expected normalized dimensions34/32/200mm, output AP203 mm |
| `BrokenStep` | File generated riêng từ fixture, cố ý bỏ/truncate DATA reference closure; expected InvalidStep, không tác động source người dùng |
| `NonPlanarMarked` | NonPlanarTwoBends + downstream one-sided holes, rational spline slots và bevel cuts theo mục7; expected length714.1592653589793 không đổi vì cuts không ở ends/interfaces |

Markers trên first straight vẫn giữ làm baseline: radial hole radius2 phía+X tại z30, cutter local x[15,40]; hole radius1.5 phía+Y tại z60, cutter local y[15,40]. Clocking-through-bend acceptance bắt buộc thêm các downstream features mục7; upstream-only markers không đủ.

Trường hợp terminal spline extrema dùng oracle215mm của recipe trên; giải derivative từ poles độc lập output app. Nếu converter làm extremum thành vertex, fixture phải được điều chỉnh seam/representation có căn cứ và kiểm lại trước khi dùng cho test interior-extremum. Nếu fixture/certifier không đáp ứng case, fail fixture setup hoặc ghi NotRun; không hạ yêu cầu thành vertex check.

### Input-scope fixtures bắt buộc trước Gate A input acceptance

| Fixture ID | Independent facts phải có trong catalog | Expected preflight |
|---|---|---|
| `InputAp203ClassicSolid` | Actual CONFIG_CONTROL_DESIGN + single part advanced solid | Continue tới solid checks |
| `InputAp203e2Solid` | Actual AP203e2 schema, valid geometry để tránh nhầm lỗi syntax | UnsupportedInputSchema |
| `InputAp214Solid` | Actual AP214 schema, valid solid | UnsupportedInputSchema |
| `InputAp242Solid` | Actual AP242 schema, valid solid | UnsupportedInputSchema |
| `InputAssemblyOneSolid` | AP203 assembly occurrence/product structure, tổng chỉ1 solid | UnsupportedAssembly |
| `InputExternalReference` | External reference thật, referenced filename riêng trong fixture sandbox | UnsupportedExternalReference; assert không mở/tải reference |
| `InputWireframe` | AP203 wireframe representation hợp lệ, không có solid | UnsupportedRepresentation |

Catalog ghi source URL/exporter+version hoặc generator recipe, SHA-256, actual schema/product graph và facts đã kiểm độc lập recognizer. Lấy published official samples hoặc exporter/kernel writer đã audit hỗ trợ profile tương ứng; không sửa header của AP203 để giả AP214/AP242. Chưa có một fixture bắt buộc thì case là NotRun và GateA scope acceptance chưa đạt, không skip-pass. Header parser phải xử lý whitespace/comments/string quoting đúng Part21; schema output và schema input là hai check riêng.

## 7. Coordinate-frame và downstream clocking oracles

### Inverse convention regression

`T_i : source→straight`; validator so `P_i` với `Inverse(T_i)(Q_i)` trên cùng bounded region. Test pose không identity dùng oracle P05: p=(12,23,34), T(p)=(3,4,102), inverse(output)=p; inverse(source)=(-56,32,53) phải bị test phát hiện. Test cả forward và inverse alternatives có cùng distance verdict. Region correspondence được lưu theo job, không suy từ STEP face IDs.

### NonPlanarMarked frame table độc lập engine

| Straight | Source origin O; R/S/T | Start station mm |
|---|---|---|
| 1 | O=(0,0,0); R=+X,S=+Y,T=+Z | 0 |
| 2, sau bend1 | O=(100,0,200); R=-Z,S=+Y,T=+X | `100+50π =257.07963267948966` |
| 3, sau bend2 | O=(400,100,200); R=-Z,S=-X,T=+Y | `300+100π =614.1592653589793` |

Generator dùng constants của bảng để map local→source, không gọi FrameTransport của engine. Mỗi straight2/3 có hole radius2 phía+R tại local axial30 và hole radius1.5 phía+S tại axial60; finite cutter radial[15,40] để chỉ cắt một thành.

| Marker | Source outer-axis point | Forward offset0 output | Reverse offset0 output |
|---|---|---|---|
| 2R | (130,0,183) | (17,0,287.07963267948966) | (-17,0,427.07963267948966) |
| 2S | (160,17,200) | (0,17,317.07963267948966) | (0,17,397.07963267948966) |
| 3R | (400,130,183) | (17,0,644.1592653589793) | (-17,0,70) |
| 3S | (383,160,200) | (0,17,674.1592653589793) | (0,17,40) |

Reverse start là source end(400,200,200), tangent-Y, source+Z angular reference; vì vậy reverse values không được lấy bằng một global sign flip tự đoán. Positive angular offset alpha quay reference frame: `(x',y')=(cos(alpha)*x+sin(alpha)*y,-sin(alpha)*x+cos(alpha)*y)`. Ví dụ forward offset+90°: 3R→(0,-17,644.1592653589793); reverse+90°:3R→(0,+17,70). Station không đổi khi chỉ đổi offset.

Thêm downstream cut payloads độc lập marker: copy rational slot recipe SplineCutOnStraight vào straight2 với local axial offset90 (extent110..130), vào straight3 offset55 (extent75..95). Trên mỗi straight2/3 thêm bevel notch cutter box: local center(R=17,S=0,axial=50), axes v=(cos30°,0,sin30°), w=(0,1,0), n=(-sin30°,0,cos30°), half-extents(5,3,2). Cuts cách ends/interfaces và marker zones; fixture generator phải verify không cắt bend. Giữ control nets/weights/trim domains trước/after transform trong oracle data để verifier kiểm cả cut walls, không chỉ polar center.

Mutation tests: reset angular basis theo source+Z tại mỗi straight, đổi dấu second bend rotation, transpose native rotation matrix. Mỗi mutation phải fail ít nhất một downstream one-sided marker/cut test; exact signed transport pass. Pure analytic center assertions dùng tolerance1e-9mm; kernel geometry assertions dùng policy/method bounds, không nhầm hai loại tolerance.

## 8. Readiness và resolution map

| Review finding | Sửa trong v0.2 | Check trước khi mở dependent coding |
|---|---|---|
| R01 | P07A comparator baseline trước P08/P10; GateB provisional vs GateC certified | Comparator coverage/method output có file, không gọi volume/sampling là upper bound |
| R02 | P03A trước P05/P06; explicit units/policy thresholds và calibration | Policy suite + report values; no per-module epsilon |
| R03 | P11 và mục7 dùng inverse(output), regression nonidentity pose | Forward/inverse alternatives cùng verdict |
| R04 | NonPlanarMarked có features sau cả hai bend, reverse/offset numeric oracles | Frame-reset mutation fail |
| R05 | Runner suite riêng, child exit0/1/2, -Case command trong runtime slice | P01 không cần client/CAD |
| R06 | P03 preflight scope gate +7 fixture rows | Từng unsupported input reason có case/provenance |
| R07 | Đây là master plan; runtime execution slice có source/scripts và native coding lock | S04 evidence/coding-plan output trước native code; geometry execution slice trước P06/P08 |

`DocumentReviewResolved` chỉ nghĩa findings đã được xử lý trong kế hoạch. `ExecutionReady` phải gắn với slice đã có nguồn API/build/runtime evidence; `GatePass` chỉ sau chạy checks thật. Ba trạng thái không thay thế nhau.
