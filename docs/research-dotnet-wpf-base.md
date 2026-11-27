# Chọn base cho TubeWorks standalone và module controller C# WPF

Ngày: 2026-11-15. Trạng thái: **khuyến nghị từ source review, chưa phải thiết kế implementation đã được duyệt**.

Cập nhật sau nghiên cứu: người dùng xác nhận controller dùng **.NET Framework 4.8.1**, mục tiêu sai lệch hình học lý thuyết **0,05 mm**. [Design draft v0.1](superpowers/specs/2026-11-15-step-tube-unbend-design.md) đề xuất panel/SDK net481 và CAD worker tách runtime; preview trong panel là managed mesh. Khuyến nghị không đồng nghĩa đã build/tích hợp hoặc đạt accuracy target.

## 1. Bối cảnh mới và khuyến nghị

User xác nhận module có hai host: app standalone và chương trình controller máy uốn kết hợp laser cutting viết bằng C# WPF. Phạm vi hình học giữ nguyên: STEP circular tube, feature chỉ trên straight segments/hai đầu, xuất straight solid AP203/AP214.

Với bối cảnh này, ưu tiên **OCCT làm geometry kernel; dùng source Macad3D cho lớp OCCT–.NET và tham khảo WPF integration**. Thuật toán tube unbend đặt trong module riêng, không phụ thuộc document/workspace/UI của toàn Macad3D. Khuyến nghị này thay lựa chọn Python/OCP/CadQuery làm nền sản phẩm ở nghiên cứu trước khi biết host WPF.

Nếu phải chọn một repo C#/WPF để bắt đầu khảo sát/tách module, chọn **[Macad3D/Macad3D](https://github.com/Macad3D/Macad3D)**. Nếu phải chọn nền hình học lâu dài, chọn **[Open-Cascade-SAS/OCCT](https://github.com/Open-Cascade-SAS/OCCT)**. Macad3D không có sẵn thuật toán tube-unbend được xác minh trong lần review này.

## 2. Bằng chứng trực tiếp từ Macad3D

Source snapshot: commit `7fb1f28535433d990cfbba1debc382acda8c59f8`.

| Thành phần | Điều đã xác minh từ source | Ý nghĩa |
|---|---|---|
| [Readme.md](https://github.com/Macad3D/Macad3D/blob/7fb1f28535433d990cfbba1debc382acda8c59f8/Readme.md) | .NET, C#, C++/CLI và OCCT; wrapper generated code có sẵn; một số API bị exclude; wrapper regeneration có dependency riêng | Có nền .NET thật; không được mặc định wrapper bao phủ mọi OCCT API |
| [Macad.Occt project](https://github.com/Macad3D/Macad3D/blob/7fb1f28535433d990cfbba1debc382acda8c59f8/Source/Macad.Occt/Macad.Occt.vcxproj) và [Managed props](https://github.com/Macad3D/Macad3D/blob/7fb1f28535433d990cfbba1debc382acda8c59f8/Build/MSBuild/Macad.Managed.props) | Wrapper C++/CLI, CLRSupport=NetCore | Có thể gọi OCCT từ C#; vẫn phải quản lý native DLL và toolchain |
| [BRepAlgoAPI.h](https://github.com/Macad3D/Macad3D/blob/7fb1f28535433d990cfbba1debc382acda8c59f8/Source/Macad.Occt/Generated/BRepAlgoAPI.h) | Có wrapped Cut, Fuse, Splitter, argument/tool setters | Có primitive cần cho tách/ghép đoạn tube |
| [BRepBuilderAPI.h](https://github.com/Macad3D/Macad3D/blob/7fb1f28535433d990cfbba1debc382acda8c59f8/Source/Macad.Occt/Generated/BRepBuilderAPI.h) | Có Transform và Sewing | Có thể chuyển nguyên B-rep bằng rigid transform và làm topology operations |
| [BRepAdaptor.h](https://github.com/Macad3D/Macad3D/blob/7fb1f28535433d990cfbba1debc382acda8c59f8/Source/Macad.Occt/Generated/BRepAdaptor.h) | Surface adaptor có Cylinder/Torus accessors | Hỗ trợ phần nhận dạng analytic carrier tube |
| [StepExchange.cpp](https://github.com/Macad3D/Macad3D/blob/7fb1f28535433d990cfbba1debc382acda8c59f8/Source/Macad.Managed/OcctHelper/StepExchange.cpp) | Helper C++/CLI bọc STEPControl_Reader/Writer, transfer TopoDS shape | Có ví dụ STEP bridge; không cần kéo toàn document model để hiểu native I/O |
| [ViewportPanel.xaml.cs](https://github.com/Macad3D/Macad3D/blob/7fb1f28535433d990cfbba1debc382acda8c59f8/Source/Macad.Interaction/Panels/Viewport/ViewportPanel.xaml.cs) | Viewport host dùng ViewportHwndHost, liên hệ workspace/controller của Macad | Là nguồn tham khảo WPF tốt; không phải drop-in UserControl độc lập khỏi cả app |
| [License.txt](https://github.com/Macad3D/Macad3D/blob/7fb1f28535433d990cfbba1debc382acda8c59f8/License.txt) | MIT | Source Macad có thể tái sử dụng theo license; OCCT/dependencies giữ license riêng |

**Điểm cần khóa trước PoC:** [Macad.Common.props](https://github.com/Macad3D/Macad3D/blob/7fb1f28535433d990cfbba1debc382acda8c59f8/Build/MSBuild/Macad.Common.props) của snapshot main hiện tại đặt `net10.0-windows`, `win-x64`; README yêu cầu Visual Studio 2026 và C++/CLI component. Controller đã được xác nhận dùng .NET Framework 4.8.1: không nạp trực tiếp wrapper net10 này vào host net481. Ưu tiên worker riêng; panel/SDK phải tương thích net481. Vẫn cần xác minh host bitness, OS và build/deployment thực tế.

Tag release do API trả về là v4.4.2193 (2026-01-02); chưa đối chiếu source/runtime của tag đó. Không suy target framework của release từ main hoặc ngược lại.

**STEP schema:** StepExchanger.cs có description “STEP AP209”; helper writer đã xem không có tham số chọn AP203/AP214 tường minh. Label UI không chứng minh schema file thực. App của mình cần bổ sung/kiểm soát schema qua OCCT writer và kiểm tra file header + round-trip, thay vì dùng exporter cấp app nguyên trạng.

## 3. So sánh ba hướng

| Hướng | Ưu điểm cho yêu cầu | Chi phí/ràng buộc | Khuyến nghị |
|---|---|---|---|
| **OCCT + Macad.Occt + service/module .NET riêng** | Giữ workflow C#/WPF; có wrapper geometry thật; dễ chia sẻ thuật toán giữa hai host | C++/CLI/native deployment; phải kiểm tra API coverage, runtime và tách dependencies | **Ưu tiên** |
| OCCT C++ engine + bridge nhỏ riêng | Kiểm soát API/ownership; C ABI + P/Invoke hoặc C++/CLI có thể giới hạn đúng nhu cầu | Tự duy trì bridge và build C++; phải kiểm tra lifetime/error conversion | Phương án nếu wrapper Macad không phù hợp version hoặc dependency |
| Python OCP/CadQuery worker + C# IPC | Tận dụng nghiên cứu Python trước; tách process được | Đóng gói thêm Python và binding; tích hợp viewer/native selection vào WPF vẫn cần công việc riêng | Hữu ích cho thử thuật toán; không ưu tiên làm base sản phẩm với đích đã xác nhận |

Không cần mặc định viết toàn bộ thuật toán bằng C++: có thể điều phối tube recognition, centerline/frame và pipeline ở C# thông qua Macad.Occt; OCCT thực hiện các phép toán kernel native. Chỉ chuyển thêm logic xuống C++ nếu có nhu cầu API/performance được đo. Tránh thực hiện cùng một thuật toán hai lần cho hai host.

## 4. Hai host, một module xử lý

Đề xuất sau là cấu trúc trách nhiệm, không phải API đã triển khai:

```mermaid
flowchart TD
    A[Standalone WPF app] --> U[Tube module UI]
    B[Controller C# WPF] --> U
    U --> S[Tube SDK / contracts]
    S --> W[Geometry worker process]
    W --> E[Tube geometry engine]
    E --> N[OCCT .NET bridge]
    N --> K[OCCT native kernel]
```

- Tube module UI: chọn file, xem bent/straight, chọn datum, xem lỗi và xuất file.
- Tube geometry engine: nhận dạng carrier/centerline, station/frame, bảo toàn cut-bearing B-rep, ghép/kiểm tra solid. Không phụ thuộc WPF hoặc hardware controller APIs.
- Tube SDK/contracts: job request/result, progress, lỗi, units/tolerance, dữ liệu bend và đối chiếu feature. Hạn chế để host phụ thuộc các object OCCT/native handles.
- Geometry worker: chứa native CAD runtime; có thể dùng Named Pipes để giao tiếp local. Đây là phương án ưu tiên cho controller host nhằm giảm ảnh hưởng của CAD job treo hoặc native crash lên HMI. IPC là lựa chọn kiến trúc đề xuất, chưa triển khai.

**Module trong controller không bắt buộc đồng nghĩa geometry DLL chạy chung process với controller.** Cùng một WPF panel có thể gọi cùng worker như standalone. Cách này còn giúp tách runtime .NET của worker khỏi controller, nhưng panel/SDK vẫn phải target framework tương thích với host.

Nếu host sau này cần in-process SDK, có thể cung cấp adapter tương ứng sau khi xác minh deployment/lifetime/threading. Chạy nặng trên background thread chỉ giúp responsiveness; nó không cô lập native crash khỏi process.

Tube geometry thuộc tầng chuẩn bị CAD/CAM/job. Không chạy STEP import, Boolean/healing hoặc unbend trong vòng motion/laser control thời gian thực. Việc module xuất STEP/bend data không tự tạo ra toolpath đã được xác minh, bend compensation thực tế hoặc lệnh máy sẵn sàng chạy.

## 5. Repo khác liên quan .NET

- [OCCT-samples-csharp](https://github.com/Open-Cascade-SAS/OCCT-samples-csharp): source chính thức minh họa C++/CLI proxy, STEP/BREP I/O và WPF/WinForms viewer. README/project files vẫn đề cập VS2010/.NET Framework 4.0; dùng làm ví dụ interop, không coi là SDK hiện đại cắm vào host được ngay. Đây là lựa chọn tham khảo tốt nếu tự làm bridge nhỏ. License sample dạng MIT; kernel license riêng.
- [FriendsOfCADability/CADability](https://github.com/FriendsOfCADability/CADability): một lựa chọn pure .NET thực sự, MIT, core target netstandard2.0 trong source đã đọc; có STEP parser/exporter và kernel riêng. README mô tả UI tùy chọn dựa trên WinForms; ExportStep.cs ghi AP214. Chưa kiểm chứng tube-unbend, tolerance/healing và round-trip trên dataset của user. Không loại vì C#; chưa ưu tiên thay OCCT khi pipeline và các primitive cần thiết đã có cơ sở nguồn trên OCCT.
- [helix-toolkit/helix-toolkit](https://github.com/helix-toolkit/helix-toolkit): metadata mô tả thư viện 3D cho .NET, MIT. Chỉ là ứng viên tầng hiển thị nếu cần khảo sát thêm; không chọn nó thay CAD B-rep kernel và chưa đánh giá source viewer trong lần này.
- FreeCAD/Analysis Situs vẫn hữu ích để học thuật toán và debug, nhưng không chọn nguyên application làm host cho module WPF.

## 6. Các điểm cần xác minh khi bắt đầu triển khai

1. Framework đã xác nhận là .NET Framework 4.8.1; cần kiểm tra bitness/OS và phương án worker trong integration PoC.
2. Build tối thiểu của phần wrapper cần dùng trên Windows x64; khóa OCCT/native runtime và quản lý dispose/lifetime.
3. Thử STEP có nhiều bend khác mặt phẳng và cut xiên/xuyên hai thành, kiểm tra feature sau inverse transform.
4. Chọn schema AP203/AP214 tường minh, round-trip với CAD/kernel khác và kiểm tra valid solid.
5. Thử job lỗi/hủy và việc controller UI nhận kết quả mà không phụ thuộc trạng thái document/viewer của Macad.

Đây là những phép kiểm chứng để quyết định mức tái sử dụng, chưa phải kết quả đã đạt. Không có build/runtime benchmark hoặc liên kết tới controller thật trong khảo sát này.

## 7. Evidence đã lưu

Metadata và source snapshot nằm tại [research-github/dotnet](research-github/dotnet/candidate-metadata.json), với [trees/release](research-github/dotnet/source-trees.json), [source manifest](research-github/dotnet/source-manifest.json), [followup manifest](research-github/dotnet/followup-manifest.json), [wrapper manifest](research-github/dotnet/wrapper-manifest.json). Các manifest lưu URL, ref và SHA-256 của file đã lấy. Một số URL ban đầu trả 404 vì casing/tên file khác; đã đọc tree và lấy đúng các source được dẫn ở trên, giữ nguyên log lỗi lịch sử.

Khảo sát chỉ đọc nguồn công khai. Không install, build, thực thi mã repo, sửa controller hoặc tác động phần cứng. Xem thêm [nghiên cứu open-source trước đó](research-opensource-tube-unbending.md).
