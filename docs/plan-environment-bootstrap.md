# TubeWorks Environment Bootstrap Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use `superpowers:executing-plans` to execute these tasks inline. Do not spawn/delegate agents unless the user explicitly requests it. Steps use checkbox syntax for tracking.

**Goal:** Tự thiết lập và kiểm chứng môi trường Windows để build net481 client và OCCT/.NET CAD worker cho PoC, theo yêu cầu thêm task tự cài dependency của người dùng ngày 2026-11-15.

**Architecture:** Tái sử dụng Build Tools/Git hiện có; cài các SDK/targeting packs/components còn thiếu. Ưu tiên OCCT prebuilt được upstream Macad restore cho đúng wrapper revision; giữ native CAD dependencies trong workspace/build output của dự án. UI/controller net481 giao tiếp worker x64 qua IPC.

**Tech Stack:** .NET Framework 4.8.1, .NET worker runtime theo compatibility gate, Visual Studio Build Tools/C++/CLI, MSVC, Windows SDK, OCCT và Macad.Occt; Git/NuGet phục vụ lấy source/restore.

---

## Phạm vi và trạng thái

- Đây là **kế hoạch thiết lập môi trường**, không phải kế hoạch hoàn chỉnh cho thuật toán unbend hoặc WPF UI.
- Người dùng yêu cầu đưa việc tự cài môi trường vào các task. Tác vụ này được ghi vào kế hoạch, không đòi người dùng tự cài thư viện trước khi triển khai.
- Đã kiểm kê read-only; **chưa chạy installer, clone dependency, restore hoặc build** trong lượt cập nhật kế hoạch.
- Lệnh cài có network/admin hoặc ghi ngoài workspace phải đi qua cơ chế approval của môi trường khi thực thi. Không hỏi lại lựa chọn cài đặt thông thường đã được yêu cầu; xử lý prompt kỹ thuật thực tế nếu phát sinh.
- Không uninstall toolchain có sẵn, tự đổi OS, tự reboot hoặc thay đổi global PATH. Source STEP/PDF giữ nguyên.
- Workspace chưa có Git repository, nên chưa dùng worktree/commit. Không tự tạo repository chỉ để thêm nhóm task này.

## E00 — Kiểm kê hiện trạng (đã thực hiện)

**Evidence:** [environment-baseline.md](environment-baseline.md). **Files:** cập nhật baseline và `docs/PROJECT_STATUS.md` khi có thay đổi.

- [x] Xác định OS/edition/build: Windows 10 IoT Enterprise LTSC 2021, 21H2, build19044, x64.
- [x] Tìm Visual Studio qua `vswhere`, không chỉ dựa PATH: Build Tools2022 và2026 đã có MSBuild.
- [x] Tìm MSVC directories:14.44.35207 và14.52.37025.
- [x] Xác nhận Portable Git ở `C:/Users/Kamira/.agents/tools/git/cmd/git.exe`.
- [x] Kiểm tra `dotnet`, `winget`, `git`, `cmake`, `msbuild`, `nuget` trong PATH: không tìm thấy qua `Get-Command`; không suy từ đó rằng MSBuild/Git chưa cài.
- [x] Kiểm tra dotnet.exe ở Program Files x64/x86 và user `.dotnet`: không thấy tại ba vị trí đã kiểm.
- [x] Kiểm tra .NET Framework runtime release registry:528372; reference assemblies directoryv4.8.1 chưa có. Cần phân biệt runtime và developer/targeting pack.

Lệnh tái kiểm tra, không cài gì:

```powershell
& 'C:/Program Files (x86)/Microsoft Visual Studio/Installer/vswhere.exe' -all -products '*' -format json -utf8
Get-Command dotnet,winget,git,cmake,msbuild,nuget -ErrorAction SilentlyContinue
Get-ItemProperty -LiteralPath 'HKLM:/SOFTWARE/Microsoft/NET Framework Setup/NDP/v4/Full' | Select-Object Release
Test-Path -LiteralPath 'C:/Program Files (x86)/Reference Assemblies/Microsoft/Framework/.NETFramework/v4.8.1'
& 'C:/Users/Kamira/.agents/tools/git/cmd/git.exe' --version
```

**Điều kiện đạt:** baseline ghi rõ found/missing/unchecked và actual paths; không cài trùng chỉ vì executable chưa có trên PATH.

## E01 — Kiểm tra OS, runtime và chốt nguồn cài

**Files:** tạo `docs/environment-compatibility.md`, `docs/environment-install-manifest.json`. Chỉ ghi tài liệu ở task này.

- [ ] Đối chiếu **đúng edition IoT Enterprise LTSC2021/build19044**, .NET Framework4.8.1, .NET10 và Build Tools2026 với support matrices chính thức; ghi URL/ngày truy cập/kết luận cho từng thành phần.
- [ ] Dùng tài liệu Microsoft: [.NET Framework requirements](https://learn.microsoft.com/en-us/dotnet/framework/get-started/system-requirements), [.NET on Windows](https://learn.microsoft.com/en-us/dotnet/core/install/windows), và [dotnet/core supported OS lists](https://github.com/dotnet/core/tree/main/release-notes). Đây là nguồn cần đối chiếu khi thực thi, không phải tuyên bố mọi version đã tương thích.
- [ ] Đọc yêu cầu từ Macad revision `7fb1f28535433d990cfbba1debc382acda8c59f8`: VS2026, net10.0-windows, win-x64, v145 và C++/CLI. Không gán OCCT7.9.3 từ nghiên cứu riêng thành native dependency của Macad.
- [ ] Ghi exact SDK/compiler/component/package versions sẽ dùng, official download URL, architecture và cách xác minh installer. Kiểm tra Authenticode với installer Microsoft; ghi SHA-256 của downloads được dùng.
- [ ] Nếu một phần không phù hợp OS, ghi rõ nhánh thay thế tương thích để đánh giá và ảnh hưởng tới bridge. Không cài runtime không được hỗ trợ hoặc tự nâng Windows để ép stack chạy.

**Điều kiện đạt:** xác định được một stack build/run có căn cứ cho máy hiện tại; native OCCT và wrapper cùng revision/package ABI. Nếu stack chưa có căn cứ, E02–E05 không được chạy thử installer một cách phỏng đoán.

## E02 — Tự bổ sung .NET SDK và .NET Framework4.8.1

**Files:** cập nhật manifest; lưu setup logs dưới `debug_output/environment/`. Native dependencies đặt trong workspace; system SDK/targeting-pack theo official installer.

- [ ] Cài .NET SDK tương ứng worker đã qua E01, gồm runtime cần cho worker. Kiểm tra installation scope; có thể dùng local SDK trong `.tools/dotnet` nếu phù hợp C++/CLI build integration đã xác minh.
- [ ] Cài .NET Framework4.8.1 Developer Pack/targeting pack để build net481; bổ sung runtime4.8.1 nếu cần và nếu được E01 xác nhận hỗ trợ. Không coi Developer Pack và runtime là cùng một kiểm tra.
- [ ] Tái sử dụng component đã có; ghi rõ package nào vừa cài, exit code và restart-required state. Không tự reboot.
- [ ] Chạy kiểm tra SDK qua executable actual path và registry/reference assemblies. Không yêu cầu đổi system PATH để tooling tìm thấy SDK.

Lệnh kiểm tra SDK cho hai vị trí triển khai được phép, sau khi chọn một vị trí thực tế:

```powershell
if (Test-Path -LiteralPath '.tools/dotnet/dotnet.exe') {
    & '.tools/dotnet/dotnet.exe' --info
    & '.tools/dotnet/dotnet.exe' --list-sdks
    & '.tools/dotnet/dotnet.exe' --list-runtimes
} elseif (Test-Path -LiteralPath 'C:/Program Files/dotnet/dotnet.exe') {
    & 'C:/Program Files/dotnet/dotnet.exe' --info
    & 'C:/Program Files/dotnet/dotnet.exe' --list-sdks
    & 'C:/Program Files/dotnet/dotnet.exe' --list-runtimes
} else {
    throw 'SDK executable not found at selected installation location.'
}
```

**Điều kiện đạt:** SDK/runtime versions khớp manifest, reference assemblies net481 có sẵn, toolchain tìm được SDK. Kết quả chỉ là prerequisites, chưa chứng minh bridge load thành công.

## E03 — Bổ sung C++/CLI và build components còn thiếu

**Files:** cập nhật manifest và `docs/environment-compatibility.md`; installer logs dưới `debug_output/environment/`.

- [ ] Đọc component inventory và Microsoft component catalogue của Build Tools2026 instance đang có. Xác định C++/CLI cho toolset v145, .NET desktop build tools/SDK integration và Windows SDK mà source cần.
- [ ] Dùng installer Microsoft hiện có để thêm **đúng component còn thiếu**. Xác minh component IDs và quiet/no-restart command từ documentation/help của installer trước khi chạy; không đoán ID từ version cũ.
- [ ] Giữ Build Tools2022 nguyên vẹn. Không cài full IDE nếu Build Tools instance đã chứng minh đáp ứng compile/link cho wrapper.
- [ ] Xác minh MSBuild đúng instance2026, compiler x64, Windows SDK và C++/CLI targets. Ghi compiler full version, không chỉ folder name.

Lệnh kiểm tra MSBuild đã biết có trên máy:

```powershell
& 'C:/Program Files (x86)/Microsoft Visual Studio/18/BuildTools/MSBuild/Current/Bin/MSBuild.exe' -version -nologo
Get-ChildItem -LiteralPath 'C:/Program Files (x86)/Microsoft Visual Studio/18/BuildTools/VC/Tools/MSVC' -Directory
```

**Điều kiện đạt:** toolchain compile/link x64 C++/CLI đúng worker target; không suy component C++/CLI đã đủ chỉ vì thấy `cl.exe`.

## E04 — Lấy open-source base và restore OCCT đúng cặp

**Files/directories:** `external/Macad3D/`, upstream dependency cache theo build scripts; manifest, `docs/environment-lock.json` và `docs/third-party-notices.md`.

- [ ] Dùng Portable Git hiện có, kiểm tra `external/Macad3D` chưa chứa công việc người dùng trước khi tạo checkout riêng.
- [ ] Lấy repo từ upstream chính thức và checkout commit khảo sát; ghi actual commit. Nếu đường dẫn đã tồn tại, kiểm tra origin/HEAD/local changes rồi tái sử dụng an toàn; không force checkout hoặc xóa.

Lệnh cho checkout mới, chỉ sau khi xác nhận target chưa tồn tại:

```powershell
& 'C:/Users/Kamira/.agents/tools/git/cmd/git.exe' clone --no-checkout https://github.com/Macad3D/Macad3D.git external/Macad3D
& 'C:/Users/Kamira/.agents/tools/git/cmd/git.exe' -C external/Macad3D checkout --detach 7fb1f28535433d990cfbba1debc382acda8c59f8
& 'C:/Users/Kamira/.agents/tools/git/cmd/git.exe' -C external/Macad3D rev-parse HEAD
```

- [ ] Đọc `Readme.md`, `ScriptConsole.cmd`, `Build/Restore.csx`, `Build/_ThirdParty_Occt.csx` và NuGet config của checkout trước khi chạy restore. Xác minh noninteractive entry point từ scripts thực tế, package IDs, versions và feeds.
- [ ] Tự tải/restore NuGet và **OCCT prebuilt được upstream chọn cho wrapper này**, cùng native DLL dependencies mà package thực sự khai báo. Ghi native OCCT version, package checksum và architecture vào lock file.
- [ ] Nếu restore cần build source, thêm CMake/Ninja hoặc dependency native chỉ theo build instructions đã đối chiếu. Không mặc định cài tất cả CadQuery/OCP/build123d/FreeCAD vì các repo đó có trong research.
- [ ] Lưu license notices cho Macad/OCCT/dependencies; generated wrappers đã có sẵn được dùng trước. Wrapper generator chỉ setup khi có API gap được xác nhận.

**Điều kiện đạt:** source pinned, restore thành công, package/native versions được khóa; không trộn DLL OCCT từ bản cài khác vào worker.

## E05 — Build bridge và kiểm tra loader

**Files:** upstream build output, `debug_output/environment/macad-occt-build.binlog`, `docs/environment-verification.md`.

- [ ] Tạo thư mục log nếu chưa có; chạy restore theo entry point đã xác minh ở E04.
- [ ] Build `Macad.Occt` Release/x64 và dependencies thực sự cần. Không yêu cầu build toàn app/test suite của Macad làm điều kiện cho PoC.

Lệnh compile chính sau khi restore đã tạo dependency settings:

```powershell
& 'C:/Program Files (x86)/Microsoft Visual Studio/18/BuildTools/MSBuild/Current/Bin/MSBuild.exe' external/Macad3D/Source/Macad.Occt/Macad.Occt.vcxproj /restore /t:Build /p:Configuration=Release /p:Platform=x64 /bl:debug_output/environment/macad-occt-build.binlog
```

- [ ] Ghi actual managed/native output paths; kiểm tra loader trong **worker runtime x64 tương ứng**, không thử load net10 C++/CLI assembly trong Windows PowerShell/net481.
- [ ] Nếu build/load thất bại, dùng log để xác định SDK/component/ABI thiếu; sửa tối thiểu và chạy lại checkpoint bị ảnh hưởng. Không kết luận OCCT đã sẵn sàng chỉ từ installer exit code0.

**Điều kiện đạt:** bridge build thành công và native loader smoke check chạy đúng runtime. Smoke harness có code/kernel operations sẽ thuộc implementation plan Gate A, dùng API verified từ checkout này.

## E06 — Nghiệm thu môi trường gắn với Gate A

**Files:** `docs/environment-verification.md`, `docs/environment-lock.json`, `docs/PROJECT_STATUS.md`; smoke artifacts dưới `debug_output/environment/`.

- [ ] Chạy Gate A smoke harness: net481 client kết nối worker x64, worker đọc hai STEP và gọi kiểm tra solid bằng kernel.
- [ ] Worker export AP203 tường minh rồi import lại; xác minh schema classic, units mm, một solid và diagnostics.
- [ ] Đối chiếu SHA-256 của hai STEP gốc với `docs/sample-step-inspection/inspection.json` để xác nhận không đổi.
- [ ] Ghi kết quả Pass/Fail theo từng checkpoint và native dependency provenance. Sau khi đạt, cập nhật các task “chưa có OCCT/runtime” trong project status thành trạng thái đã kiểm chứng thực tế.

**Điều kiện đạt:** có build/loader và STEP smoke evidence. Import/export smoke chỉ chứng minh môi trường/translator hoạt động; mục tiêu unbend giữ cut ≤0,05 mm vẫn cần các Gate B/C của spec.

## Thứ tự và handoff

`E00 → E01 → E02/E03 → E04 → E05 → E06 → geometry PoC → kiểm chứng → WPF integration`.

Kế hoạch này bao gồm phần cài môi trường mà agent tự thực hiện khi triển khai. Installer URLs/component IDs/version patch được xác minh và ghi vào manifest ở E01/E03/E04 trước khi thực thi; không chèn command chưa kiểm tra vào máy người dùng.

Spec tham chiếu: [STEP Tube Unbend v0.1](superpowers/specs/2026-11-15-step-tube-unbend-design.md). Evidence source: [Macad/.NET review](research-dotnet-wpf-base.md). Toàn bộ app ở [master plan v0.2](superpowers/plans/2026-11-15-step-tube-unbend-implementation.md); bước triển khai chi tiết đầu tiên ở [runtime slice](superpowers/plans/2026-11-15-step-tube-unbend-runtime-slice.md). Bootstrap chỉ sở hữu môi trường: P00 thực hiện E01–E04 và phần build E05; P02 hoàn tất loader E05; P03/P04 cung cấp harness để hoàn tất E06. Audit native API/coding-plan gate trong runtime slice phải xong trước coding native; không suy build success từ document review.
