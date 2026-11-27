# STEP Tube Unbend Runtime/Foundation Execution Slice v0.1

Execution checkpoint2026-11-15: S00/S02 completed; S01 partial (net481 runtime restart and unsupported native-source toolchain); S03/S04 completed for the documented prebuilt native GateA subset. See native-gatea slice/API map and runtime-execution-report. S05 remains closed by strict cut validation and full GateA acceptance gaps. Code blocks below remain the original foundation instructions; actual build/check scripts now also cover native/client/policy/math subsets and explicitly report incomplete gates.

> **For agentic workers:** REQUIRED SUB-SKILL: Use `superpowers:executing-plans` inline. Không delegate agent. Dùng TDD cho coding và verification-before-completion trước khi ghi gate pass.

**Goal:** Thiết lập toolchain có căn cứ và tạo foundation runner chạy được độc lập native/client, rồi audit/gate native coding thay vì đoán OCCT APIs.

**Architecture:** S00/S01 là discovery/setup có output rõ. S02 có project/source/scripts cụ thể, chỉ dùng managed BCL. S03/S04 khóa native coding cho tới khi exact APIs/build commands/test bodies được ghi vào execution slice từ checkout thực.

**Tech Stack:** PowerShell5.1, SDK10 sau compatibility check, netstandard2.0 libraries, net10.0-windows x64 console runner. Native/net481 integration thuộc coding slice mở sau S04.

---

Nguồn: [master plan v0.2](2026-11-15-step-tube-unbend-implementation.md), [bootstrap](../../plan-environment-bootstrap.md). Đây là tài liệu, chưa tạo `src/`, cài dependency hoặc build app trong lượt sửa plan. Code blocks dưới là nội dung file sẽ tạo khi task được mở.

## S00 — Inventory có output và không cài trùng

**Files:** tạo `debug_output/environment/inventory.<run-id>.json`, cập nhật `docs/environment-baseline.md`.

- [ ] Chạy read-only commands sau từ root; lưu output thực tế với timestamp. Không coi thiếu PATH là chưa cài.

```powershell
$osFacts = Get-ItemProperty -LiteralPath 'HKLM:/SOFTWARE/Microsoft/Windows NT/CurrentVersion'
$osFacts | Select-Object ProductName,EditionID,DisplayVersion,CurrentBuild,UBR
[Environment]::Is64BitOperatingSystem
& 'C:/Program Files (x86)/Microsoft Visual Studio/Installer/vswhere.exe' -all -products '*' -format json -utf8
Get-Command dotnet,winget,git,cmake,msbuild,nuget -ErrorAction SilentlyContinue
Get-ItemProperty -LiteralPath 'HKLM:/SOFTWARE/Microsoft/NET Framework Setup/NDP/v4/Full' | Select-Object Release
Test-Path -LiteralPath 'C:/Program Files (x86)/Reference Assemblies/Microsoft/Framework/.NETFramework/v4.8.1'
& 'C:/Users/Kamira/.agents/tools/git/cmd/git.exe' --version
```

- [ ] Kiểm tra dotnet.exe ở Program Files x64/x86 và user `.dotnet`; VS component catalogue để phân biệt MSVC với C++/CLI/Windows SDK. Ghi found/missing/unchecked, paths và versions, không điền giả định thành found.
- [ ] Đối chiếu hai source hashes với catalog trong master; không dùng STEP nguồn làm build output.

**Expected:** baseline phản ánh máy thật, nguồn không đổi; executable thiếu được ghi missing/unchecked, chưa có installer nào chạy từ S00.

## S01 — Compatibility, install manifest và toolchain lock

**Files:** `docs/environment-compatibility.md`, `docs/environment-install-manifest.json`, `docs/environment-lock.json`; setup logs trong `debug_output/environment/`.

- [ ] Thực hiện bootstrap E01, đọc official support matrices đúng IoT Enterprise LTSC2021/build19044, net481, .NET10, VS2026. Mỗi kết luận phải có URL/date/edition/version. Không có căn cứ hỗ trợ thì dừng nhánh stack đó và sửa runtime/bridge plan; không tự đổi OS/controller framework.
- [ ] Manifest cài ghi package ID/version/source URL/checksum/architecture/scope/expected restart/verification command. Xác minh component IDs với installer thực trước ghi command. Đây là discovery output có tiêu chí, không phải lý do chạy installer thử.
- [ ] Agent thực hiện bootstrap E02–E04 và phần build E05 bằng commands đã ghi manifest; kiểm exit code ngay sau mỗi process. Dùng prebuilt OCCT đúng upstream Macad revision; logs/binlog/license notices giữ lại. Không reboot hoặc thay global PATH.
- [ ] Sau khi verify toolchain, ghi lock schema bên dưới bằng **actual values**, rồi chạy các guard trước S02. Không tạo lock chứa đường dẫn/version ví dụ chưa có trên máy.

| Lock field | Type và nguồn |
|---|---|
| `schemaVersion` | integer1 |
| `stage` | ToolchainReady, NativeAudited hoặc GateAReady; chỉ nâng sau evidence tương ứng |
| `sdk.path`, `sdk.version` | absolute dotnet.exe path và exact SDK version từ `--list-sdks` |
| `msbuild.path`, `msbuild.version` | actual selected VS2026 MSBuild executable/version |
| `sourceRevision` | `7fb1f28535433d990cfbba1debc382acda8c59f8`, verify bằng Git HEAD |
| `compatibility.developmentOsVerified` | true chỉ sau support matrix và edition check |
| `compatibility.workerRuntimeVerified` | true chỉ sau SDK/runtime support check cho OS hiện tại |
| `compatibility.net481BuildSupported` | true sau targeting-pack/toolchain support check; không đồng nghĩa controller deployment đã test |
| `nativePackages` | actual package IDs/versions/architectures/checksums, no ABI mixing |

Guard và lệnh xác minh:

```powershell
$lock = Get-Content -Raw -Encoding UTF8 docs/environment-lock.json | ConvertFrom-Json
if ($lock.schemaVersion -ne 1) { throw 'Unsupported lock schema.' }
if (-not $lock.compatibility.developmentOsVerified -or -not $lock.compatibility.workerRuntimeVerified) { throw 'Compatibility evidence missing.' }
if ($lock.sourceRevision -ne '7fb1f28535433d990cfbba1debc382acda8c59f8') { throw 'Unexpected source revision.' }
if (-not (Test-Path -LiteralPath $lock.sdk.path -PathType Leaf)) { throw 'SDK path not found.' }
& $lock.sdk.path --info
if ($LASTEXITCODE -ne 0) { throw 'SDK probe failed.' }
& $lock.msbuild.path -version -nologo
if ($LASTEXITCODE -ne 0) { throw 'MSBuild probe failed.' }
```

**Expected:** ToolchainReady lock với evidence; cài thành công chưa phải GateA pass. S02 chỉ cần managed SDK; native loader tiếp tục S03/S04.

## S02 — Foundation slice có thể chạy mà chưa có CAD/client

**Files:** `Directory.Build.props`, `global.json`, `TubeWorks.sln`, `scripts/Build.ps1`, `scripts/Check.ps1`; ba library csproj; `tests/Support/Check.cs`, `ConsoleRunner.cs`; `tests/Tube.RunnerChecks/Tube.RunnerChecks.csproj`, `Program.cs`.

- [ ] Trước tạo file, kiểm paths chưa có user work; nếu đã có thì đọc/diff và merge tối thiểu, không overwrite mù. Tạo `Check.cs` từ code đầy đủ trong master P01, namespace `Tube.Testing`. Tạo các file còn lại đúng blocks dưới.
- [ ] Tạo red check bằng cách chạy `Check.ps1 -Suite Runner` trước khi build executable: phải exit2 vì executable chưa có, không trả pass. Sau đó build foundation rồi chạy lại suite.
- [ ] Chạy các case riêng qua `-Case` và kiểm child exit semantics. Suite Runner success exit0; child assertion-fail exit1; unknown/empty suite exit2; report/case count khác0. Các case cố ý fail là child probes, không làm nhầm tổng verdict của self-test suite.
- [ ] Chạy `Check.ps1 -Suite GateA` ở foundation stage: phải exit2/NotReady vì client/native slice chưa mở. Không chạy All để giả rằng geometry đã được kiểm.

### Project files và SDK pin

`Directory.Build.props`:

```xml
<Project>
  <PropertyGroup>
    <LangVersion>10.0</LangVersion>
    <Nullable>disable</Nullable>
    <ImplicitUsings>disable</ImplicitUsings>
    <Deterministic>true</Deterministic>
  </PropertyGroup>
</Project>
```

Tạo `src/Tube.Contracts/Tube.Contracts.csproj`, `src/Tube.Transport/Tube.Transport.csproj`, `src/Tube.Domain/Tube.Domain.csproj` với cùng nội dung sau. Chưa tạo placeholder native/client classes; empty libraries build được vì chưa có behavior ở foundation.

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup><TargetFramework>netstandard2.0</TargetFramework></PropertyGroup>
</Project>
```

`tests/Tube.RunnerChecks/Tube.RunnerChecks.csproj`:

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <TargetFramework>net10.0-windows</TargetFramework>
    <RuntimeIdentifier>win-x64</RuntimeIdentifier>
    <PlatformTarget>x64</PlatformTarget>
    <SelfContained>false</SelfContained>
    <UseAppHost>true</UseAppHost>
  </PropertyGroup>
  <ItemGroup>
    <Compile Include="../Support/Check.cs" Link="Check.cs" />
    <Compile Include="../Support/ConsoleRunner.cs" Link="ConsoleRunner.cs" />
  </ItemGroup>
</Project>
```

SDK pin/solution creation, chỉ chạy `new sln` nếu file chưa tồn tại:

```powershell
$lock = Get-Content -Raw -Encoding UTF8 docs/environment-lock.json | ConvertFrom-Json
@{ sdk = @{ version = $lock.sdk.version; rollForward = 'disable' } } | ConvertTo-Json -Depth 4 | Set-Content -Encoding UTF8 global.json
& $lock.sdk.path new sln --name TubeWorks --format sln
if ($LASTEXITCODE -ne 0) { throw 'Solution creation failed.' }
& $lock.sdk.path sln TubeWorks.sln add src/Tube.Contracts/Tube.Contracts.csproj src/Tube.Transport/Tube.Transport.csproj src/Tube.Domain/Tube.Domain.csproj tests/Tube.RunnerChecks/Tube.RunnerChecks.csproj
if ($LASTEXITCODE -ne 0) { throw 'Project registration failed.' }
```

### `tests/Support/ConsoleRunner.cs`

CLI contract: `--suite NAME [--case EXACT_NAME] [--report NEW_PATH]`; `--list` liệt kê case names. Exit0 all pass;1 assertion/test failure;2 CLI/unknown/empty suite hoặc report-write failure. Shared runner không tự đăng ký CAD types.

```csharp
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;

namespace Tube.Testing
{
    [DataContract]
    internal sealed class CaseReport
    {
        [DataMember] public string Name;
        [DataMember] public bool Passed;
        [DataMember] public string Detail;
        [DataMember] public long ElapsedMs;
    }

    [DataContract]
    internal sealed class SuiteReport
    {
        [DataMember] public int SchemaVersion = 1;
        [DataMember] public string Suite;
        [DataMember] public string Error;
        [DataMember] public List<CaseReport> Cases = new List<CaseReport>();
    }

    internal static class ConsoleRunner
    {
        public static int Run(string[] arguments, string[] supportedSuites, IDictionary<string, Action> cases)
        {
            var report = new SuiteReport();
            string suite = null, filter = null, reportPath = null;
            try
            {
                if (arguments.Length == 1 && arguments[0] == "--list")
                {
                    foreach (var name in cases.Keys.OrderBy(x => x, StringComparer.Ordinal)) Console.WriteLine(name);
                    return 0;
                }
                for (int i = 0; i < arguments.Length; i += 2)
                {
                    if (i + 1 >= arguments.Length) throw new ArgumentException("Missing CLI value.");
                    switch (arguments[i])
                    {
                        case "--suite": if (suite != null) throw new ArgumentException("Duplicate suite."); suite = arguments[i + 1]; break;
                        case "--case": if (filter != null) throw new ArgumentException("Duplicate case."); filter = arguments[i + 1]; break;
                        case "--report": if (reportPath != null) throw new ArgumentException("Duplicate report."); reportPath = arguments[i + 1]; break;
                        default: throw new ArgumentException("Unknown CLI option.");
                    }
                }
                report.Suite = suite;
                if (!supportedSuites.Contains(suite, StringComparer.Ordinal)) throw new ArgumentException("Unknown suite.");
                var selected = cases.Where(x => x.Key.StartsWith(suite + ".", StringComparison.Ordinal) &&
                    (filter == null || x.Key == filter)).OrderBy(x => x.Key, StringComparer.Ordinal).ToArray();
                if (selected.Length == 0) throw new ArgumentException("Empty suite or unknown case.");
                foreach (var item in selected)
                {
                    var timer = Stopwatch.StartNew();
                    var result = new CaseReport { Name = item.Key };
                    try { item.Value(); result.Passed = true; result.Detail = "PASS"; }
                    catch (Exception error) { result.Passed = false; result.Detail = error.ToString(); }
                    timer.Stop(); result.ElapsedMs = timer.ElapsedMilliseconds; report.Cases.Add(result);
                }
                WriteReport(report, reportPath);
                return report.Cases.All(x => x.Passed) ? 0 : 1;
            }
            catch (Exception error)
            {
                report.Error = error.Message;
                try { WriteReport(report, reportPath); }
                catch (Exception writeError) { Console.Error.WriteLine(writeError.Message); }
                return 2;
            }
        }

        private static void WriteReport(SuiteReport report, string path)
        {
            var serializer = new DataContractJsonSerializer(typeof(SuiteReport));
            using (var buffer = new MemoryStream())
            {
                serializer.WriteObject(buffer, report);
                var bytes = buffer.ToArray();
                if (path != null)
                {
                    var absolute = Path.GetFullPath(path);
                    Directory.CreateDirectory(Path.GetDirectoryName(absolute));
                    using (var file = new FileStream(absolute, FileMode.CreateNew, FileAccess.Write)) file.Write(bytes, 0, bytes.Length);
                }
                var stdout = Console.OpenStandardOutput();
                stdout.Write(bytes, 0, bytes.Length); stdout.Flush(); Console.WriteLine();
            }
        }
    }
}
```

### `tests/Tube.RunnerChecks/Program.cs`

Child probes chỉ spawn executable của runner hiện tại, không kill process ngoài session. Static child arguments không chứa user path. Apphost `.exe` là entry point được scripts dùng; không launch runner bằng `dotnet runner.dll` trong slice này.

```csharp
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using Tube.Testing;

namespace Tube.RunnerChecks
{
    internal static class Program
    {
        private static int Main(string[] arguments)
        {
            if (arguments.Length == 2 && arguments[0] == "--probe")
            {
                if (arguments[1] == "empty") return ConsoleRunner.Run(new[] { "--suite", "Empty" }, new[] { "Empty" }, new Dictionary<string, Action>());
                if (arguments[1] == "assert") return ConsoleRunner.Run(new[] { "--suite", "Probe" }, new[] { "Probe" },
                    new Dictionary<string, Action> { { "Probe.IntentionalFailure", () => Check.True(false, "intentional assertion") } });
                return 2;
            }
            var cases = new Dictionary<string, Action>
            {
                { "Runner.UnknownSuiteFails", () => Child("--suite Unknown", 2, "Unknown suite") },
                { "Runner.EmptySuiteFails", () => Child("--probe empty", 2, "Empty suite") },
                { "Runner.AssertionFailsExitNonzero", () => Child("--probe assert", 1, "intentional assertion") },
                { "Runner.NonFiniteNearFails", () =>
                    {
                        ExpectInvalid(() => Check.Near(0, double.NaN, 0.01, "NaN must fail"));
                        ExpectInvalid(() => Check.Near(0, double.PositiveInfinity, 0.01, "Infinity must fail"));
                        Check.Near(1, 1.001, 0.01, "Finite control");
                    }
                },
                { "Runner.SourceHashMismatchFails", () =>
                    {
                        var bytes = Encoding.UTF8.GetBytes("abc");
                        ExpectInvalid(() => VerifyHash(bytes, new string('0', 64)));
                        VerifyHash(bytes, "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad");
                    }
                }
            };
            return ConsoleRunner.Run(arguments, new[] { "Runner" }, cases);
        }

        private static void VerifyHash(byte[] bytes, string expected)
        {
            using (var sha = SHA256.Create())
            {
                var actual = BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
                Check.Equal(expected, actual, "Hash mismatch");
            }
        }

        private static void ExpectInvalid(Action action)
        {
            try { action(); }
            catch (InvalidOperationException) { return; }
            throw new InvalidOperationException("Expected assertion failure did not occur.");
        }

        private static void Child(string arguments, int expectedExit, string expectedText)
        {
            var executable = Path.ChangeExtension(Assembly.GetExecutingAssembly().Location, ".exe");
            using (var process = new Process())
            {
                process.StartInfo = new ProcessStartInfo(executable, arguments)
                {
                    UseShellExecute = false, CreateNoWindow = true,
                    RedirectStandardOutput = true, RedirectStandardError = true
                };
                process.Start();
                var stdout = process.StandardOutput.ReadToEndAsync();
                var stderr = process.StandardError.ReadToEndAsync();
                if (!process.WaitForExit(10000))
                {
                    process.Kill(); process.WaitForExit(3000);
                    throw new InvalidOperationException("Owned runner child timed out.");
                }
                if (!Task.WaitAll(new Task[] { stdout, stderr }, 3000)) throw new InvalidOperationException("Child output timeout.");
                Check.Equal(expectedExit, process.ExitCode, "Child exit code");
                Check.True(stdout.Result.Contains(expectedText), "Missing child diagnostic: " + stdout.Result + stderr.Result);
            }
        }
    }
}
```

### `scripts/Build.ps1` — foundation only until S04 mở native stage

```powershell
param([ValidateSet('Debug','Release')][string]$Configuration = 'Release')
$ErrorActionPreference = 'Stop'
$taskRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
Push-Location -LiteralPath $taskRoot
try {
    $lock = Get-Content -Raw -Encoding UTF8 docs/environment-lock.json | ConvertFrom-Json
    if ($lock.schemaVersion -ne 1 -or $lock.stage -notin @('ToolchainReady','NativeAudited','GateAReady')) { throw 'Toolchain lock not ready.' }
    if (-not $lock.compatibility.developmentOsVerified -or -not $lock.compatibility.workerRuntimeVerified) { throw 'Compatibility evidence missing.' }
    if (-not (Test-Path -LiteralPath $lock.sdk.path -PathType Leaf)) { throw 'SDK not found.' }
    $activeSdk = (& $lock.sdk.path --version)
    if ($LASTEXITCODE -ne 0 -or $activeSdk.Trim() -ne $lock.sdk.version) { throw 'SDK pin mismatch.' }
    & $lock.sdk.path build TubeWorks.sln --configuration $Configuration
    $buildExit = $LASTEXITCODE
    if ($buildExit -ne 0) { exit $buildExit }
} finally { Pop-Location }
```

Chỉ solution foundation S02 được build bằng script này. Trước khi thêm vcxproj/native/net481 phải mở S04 và thay build pipeline thành MSBuild invocation theo actual instance; không chạy native solution bằng `dotnet build`.

### `scripts/Check.ps1` — Runner mở đầu tiên

```powershell
param(
    [ValidateSet('Runner','GateA','Policy','Math','Carrier','Comparator','Partition','Unbend','Validation','RoundTrip','Recovery','All')]
    [string]$Suite = 'Runner',
    [string]$Case,
    [ValidateSet('Debug','Release')][string]$Configuration = 'Release'
)
$ErrorActionPreference = 'Stop'
$taskRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
if ($Suite -ne 'Runner') { Write-Error 'NotReady: only Runner is enabled in foundation slice.' -ErrorAction Continue; exit 2 }
if ($Case -and $Case -notmatch '^Runner\.[A-Za-z0-9]+$') { Write-Error 'Invalid Runner case filter.' -ErrorAction Continue; exit 2 }
$runner = Join-Path $taskRoot ('tests/Tube.RunnerChecks/bin/' + $Configuration + '/net10.0-windows/win-x64/Tube.RunnerChecks.exe')
if (-not (Test-Path -LiteralPath $runner -PathType Leaf)) { Write-Error 'NotReady: build RunnerChecks first.' -ErrorAction Continue; exit 2 }
$runName = [DateTime]::UtcNow.ToString('yyyyMMddTHHmmssfff') + '-' + [Guid]::NewGuid().ToString('N')
$report = Join-Path $taskRoot ('debug_output/checks/' + $runName + '/Runner.json')
$toolArguments = @('--suite','Runner','--report',$report)
if ($Case) { $toolArguments += @('--case',$Case) }
& $runner @toolArguments
$runnerExit = $LASTEXITCODE
exit $runnerExit
```

Exact verification commands:

Máy hiện tại dùng default execution policy chặn `.ps1`; các lệnh dưới đặt `Bypass` **chỉ cho child PowerShell process chạy script đã review trong workspace**, không đổi registry/user/system policy. Nếu có Group Policy ép policy, không sửa policy để vượt nó; ghi blocker kỹ thuật và dùng cách chạy được quản trị cho phép.

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Build.ps1 -Configuration Release
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Check.ps1 -Suite Runner -Configuration Release
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Check.ps1 -Suite Runner -Case Runner.UnknownSuiteFails -Configuration Release
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Check.ps1 -Suite GateA -Configuration Release
```

Expected exits lần lượt0,0,0,2. Suite Runner phải có5 passed cases; filtered run1 case. GateA exit2 là intentional NotReady check, không là app test fail/pass. Không kiểm geometry với runner self-test.

## S03 — Audit exact native API và bridge scope

**Files:** `docs/implementation-api-map.md`, `docs/environment-lock.json`, `docs/native-build-probe.md`.

- [ ] Từ pinned checkout đọc project/props/targets, include/generated headers, restore config và actual native package headers. Ghi managed signatures, return/status/error semantics, source line/ref, ownership/lifetime và DLL link requirements cho từng P02/P03 operation.
- [ ] Audit schema/profile/units APIs và product/assembly/external-reference preflight trước reader tự resolve references. Nếu wrapper thiếu operation, chốt helper C++/CLI nhỏ; không tự kéo toàn Macad.Managed/GUI vào worker.
- [ ] Xác minh Macad.Managed.props framework references/runtime yêu cầu thật, kể cả WindowsDesktop nếu needed; worker project/packaging phải khai báo framework/runtime tương ứng, không chỉ cài .NET base runtime rồi giả load được.
- [ ] Build bridge bằng MSBuild actual instance/binlog; record exact assembly/native paths. Nếu cần custom helper, audit friend/native handle access và license; không đoán constructor/ownership từ wrapper khác version.

**Expected:** API map có đủ signatures cho slice GateA và explicit missing APIs/bridge decision. `NativeAudited` chỉ khi rows bắt buộc đã có evidence; không dùng source metadata thay native loader smoke.

## S04 — Mở native coding slice từ evidence, không mở từ master checkbox

**Files:** tạo `docs/superpowers/plans/2026-11-15-step-tube-unbend-native-gatea.md`, `docs/execution-readiness.json`; cập nhật master/build/check scripts trước native coding.

- [ ] Viết native GateA execution plan từ S03, chia riêng project/helper/reader/writer/solid-checker/worker/net481-client/IPC. Mỗi step có exact file contents hoặc method signature đã audit, test body/fixture ID, command và expected exit/result. Không chỉ chép tên test từ master.
- [ ] Bao gồm actual vcxproj import/link/include/framework refs và MSBuild invocation lấy từ toolchain lock; client net481 build/runtime test riêng. Defined DTOs và frame-length/JSON checks có source/test code cụ thể trước khi wiring pipe.
- [ ] Thêm preflight negative cases của master P03 cùng provenance/catalog facts. Các case không có fixture là NotRun và block scope-acceptance; không skip-pass.
- [ ] Lập readiness manifest theo từng slice: `sliceId`, `status` DiscoveryOnly/ExecutionReady/Verified, source revision, required evidence paths+hashes, coding-plan path+hash, tests/commands. Chỉ ExecutionReady khi required evidence files tồn tại, signatures/ownership/commands review xong; Verified chỉ sau actual test outputs. Không tạo status Verified để đóng một task planning.
- [ ] Tự review manifest/plan với S03 rows và spec, sửa trước khi chạy native coding. Khi đủ evidence, tiếp tục P02–P04 inline; routine planning/build/test không cần hỏi lại. Nếu SDK/API không phù hợp thì sửa stack/slice có căn cứ, không điền giả định vào missing row.

**Expected:** coding plan đủ chi tiết cho native GateA được tạo **trước** code tương ứng, với build/load/STEP/IPC cases cụ thể. Tại thời điểm hiện tại S00–S04 chưa thực thi; chưa tuyên bố native slice ExecutionReady.

## S05 — Mở geometry execution slice sau Gate A

**Files:** tạo `docs/superpowers/plans/2026-11-15-step-tube-unbend-geometry-execution.md` từ actual APIs, thêm dependencies P03A/P07A vào readiness manifest.

- [ ] Trước P06/P08 coding, ghi structures/graph merge/order/ambiguity rules và bounded local splitting recipe cụ thể, cùng tests cho cut-split support faces, close legs, bend180°, two-end same-straight và downstream marker mutations. Chốt numerical policy P03A trước recognition.
- [ ] Trước split/join, chạy comparator feasibility P07A và ghi provisional-vs-certified criteria. Viết code/test bodies và exact commands cho geometry slice sau khi API map đủ, không giả native API hoặc conservative bounds chưa có.
- [ ] Tách certificate work P11 thành execution slice có method proof/coverage/oracles khi đã biết geometry representations sau fuse/export. Không mở UI/release như cách bỏ qua metrology failure.

**Expected:** master roadmap được cụ thể hóa theo evidence và không còn yêu cầu người thi hành tự thiết kế thuật toán chủ chốt trong một checkbox đang mở.
