# Environment baseline — 2026-11-15

Latest2026-11-15 after user restart: Framework4.8.1 Release533325/version4.8.09037 active in both registry views; actual net481 x86/x64 client tests passed4 each. This supersedes the pending-restart statements below. See post-reboot-verification.md.

Historical pre-install baseline below. Current execution: local SDK10.0.404/Core+WindowsDesktop10.0.15 installed and verified; signed net481 Developer Pack returned3010, reference assemblies installed and x86/x64 builds passed, runtime registry still528372 pending user-controlled restart. Macad4.4.2193/OCCT7.9.1 prebuilt pair extracted and exercised in net10 worker. VS2026 IoT/LTSC exclusion prevents supported native-source build. No global PATH change/reboot. Current evidence: environment-lock.json, environment-compatibility.md and runtime-execution-report.md.

Read-only inventory cho [environment bootstrap plan](plan-environment-bootstrap.md). Không có installer/restore/build nào được chạy khi lập baseline này.

| Hạng mục | Quan sát trực tiếp |
|---|---|
| OS | Windows10 IoT Enterprise LTSC2021, edition `IoTEnterpriseS`, 21H2, build19044, x64 |
| Build Tools2022 | `C:/Program Files (x86)/Microsoft Visual Studio/2022/BuildTools`, version17.14.37906.3, MSBuild có sẵn, MSVC folder14.44.35207 |
| Build Tools2026 | `C:/Program Files (x86)/Microsoft Visual Studio/18/BuildTools`, version18.12.12405.243, MSBuild có sẵn, MSVC folder14.52.37025 |
| C++/CLI/Windows SDK component completeness | Chưa kiểm tra component catalogue; compiler folder không đủ chứng minh |
| .NET SDK | `dotnet` không trong PATH; không thấy dotnet.exe tại Program Files x64/x86 và user `.dotnet`. Chưa quét mọi thư mục tùy chỉnh |
| .NET Framework runtime | Registry Release528372; cần đối chiếu exact runtime mapping khi setup |
| net481 targeting pack | Không thấy `Reference Assemblies/Microsoft/Framework/.NETFramework/v4.8.1` tại Program Files(x86) |
| Git | Không trong PATH; Portable Git hiện có tại `C:/Users/Kamira/.agents/tools/git/cmd/git.exe` |
| winget/CMake/NuGet CLI | Không trong PATH; không kết luận chưa tồn tại trong toolchain/private directory |
| OCCT/OCP/pythonocc/CadQuery | Chưa có runtime được project build/load kiểm chứng; hai Python runtimes khảo sát trước không có OCP/OCC/CadQuery |

Baseline này là máy phát triển hiện tại, không suy OS/bitness của controller triển khai cuối. Phải xác minh compatibility matrix trước khi cài worker SDK/runtime và Developer Pack.
