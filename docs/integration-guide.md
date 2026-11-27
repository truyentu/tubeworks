# Hướng dẫn Tích hợp Module `Tube.Wpf` vào Máy Controller (.NET Framework 4.8.1)

Tài liệu này mô tả hợp đồng tích hợp thư viện giao diện dùng chung `Tube.Wpf` và bộ SDK `Tube.Client` vào phần mềm điều khiển máy uốn ống / cắt laser dùng **C# WPF .NET Framework 4.8.1** (hỗ trợ cả tiến trình host `x86` và `x64`).

## 1. Kiến trúc Cách ly Tiến trình (Process Isolation)

```text
Controller WPF Host (.NET Framework 4.8.1 — x86 hoặc x64)
  ├─ Tube.Wpf.dll          (Pure managed WPF UserControl + Viewport3D)
  ├─ Tube.Client.dll       (Named Pipes client + Worker lifecycle)
  ├─ Tube.Transport.dll    (DataContract JSON + PreviewArtifactLoader)
  └─ Tube.Contracts.dll    (Versioned DTOs, không chứa kiểu OCCT/native)
          │
          ▼  Local Named Pipes (CurrentUserOnly, framing <= 4 MiB)
Tube.Worker.exe (.NET 10.0-windows — win-x64 cố định)
  ├─ Tube.Cad.dll + Tube.Domain.dll
  └─ Macad.Occt.dll + Macad.Managed.dll + OCCT 7.9.1 native DLLs (TK*.dll)
```

- **Tuyệt đối không nạp `Macad.Occt.dll` hay các thư viện `TK*.dll` vào tiến trình HMI `net481`.**
- Toàn bộ hiển thị 3D trên `Tube.Wpf` dùng 2 khung `System.Windows.Controls.Viewport3D` song song (`SourcePresenter` ống cong gốc & `StraightPresenter` ống duỗi thẳng `+Z`) thuần managed trên giao diện **SOLIDWORKS Light Theme**, nạp dữ liệu qua tệp `PreviewArtifact` JSON đã kiểm tra SHA-256 và đồng bộ highlight trực tiếp với bảng `YBC BENDING TABLE` (`JobResult.YbcRows`).

## 2. Cấu trúc Thư mục Triển khai (Deployment Layout)

```text
<ControllerAppDir>\
  ├─ YourControllerHmi.exe       (net481, x86 hoặc x64)
  ├─ Tube.Contracts.dll
  ├─ Tube.Transport.dll
  ├─ Tube.Client.dll
  ├─ Tube.Wpf.dll
  └─ worker\                     (thư mục con win-x64 độc lập)
       ├─ Tube.Worker.exe
       ├─ Tube.Cad.dll
       ├─ Tube.Domain.dll
       ├─ Macad.Occt.dll
       ├─ Macad.Managed.dll
       ├─ native-dependencies.json
       └─ TK*.dll, tbb12.dll, tbbmalloc.dll, freetype.dll, Ijwhost.dll
```

> Nếu máy triển khai chưa cài sẵn `.NET 10 WindowsDesktop Runtime x64`, đặt runtime cục bộ tại `<ControllerAppDir>\dotnet\` và truyền vào `WorkerOptions.DotnetRoot`.

## 3. Khởi tạo, Gắn Panel và Nhận Kết quả Chuẩn bị Job

```csharp
using System.IO;
using Tube.Client;
using Tube.Wpf;

// 1. Cấu hình đường dẫn worker thuộc phiên của host
var workerOptions = new WorkerOptions
{
    WorkerPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "worker", "Tube.Worker.exe"),
    DotnetRoot = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "dotnet"),
    SessionDirectory = Path.Combine(Path.GetTempPath(), "ControllerTubeSessions"),
    RequestTimeoutMs = 30000
};

var sessionFactory = new TubeClientSessionFactory(workerOptions);
var viewModel = new TubePanelViewModel(
    sessionFactory,
    defaultOutputDirectory: @"C:\ControllerJobs\PreparedStep");

// 2. Đăng ký nhận gói chuẩn bị hình học khi người dùng chạy Unbend & Verify thành công
viewModel.OutputReady += (sender, package) =>
{
    // Host kiểm tra SHA-256 trước khi đưa vào hàng đợi CAM/toolpath của máy.
    // Module Tube.Wpf KHÔNG tự phát bất kỳ lệnh chuyển động hay laser nào.
    string preparedStepPath = package.OutputStepPath;
    string expectedSha256   = package.OutputStepSha256;
};

// 3. Gắn vào UserControl TubePanel trên giao diện XAML
myTubePanel.AttachViewModel(viewModel);

// Tùy chọn: Xuất bảng lập trình uốn ống YBC (tương thích G60BMT / readstep CalYBC.json hoặc .csv)
// Khả dụng ngay sau PreviewDatum hoặc UnbendExport khi viewModel.CanExportYbc == true:
// viewModel.ExportYbcTo(@"C:\ControllerJobs\PreparedYbc\CalYBC.json");

// 4. Khi đóng màn hình hoặc tắt phần mềm controller:
// Giải phóng session để đóng ống Named Pipe và dừng tiến trình Tube.Worker.exe thuộc phiên này.
viewModel.Dispose();
```

## 4. Ràng buộc An toàn Công nghiệp (Safety & Data Integrity Boundaries)

1. **Chỉ chuẩn bị hình học (Job Preparation Only):** Module chỉ tạo file solid thẳng **STEP AP203 classic (mm)** kèm báo cáo sai số; tuyệt đối không can thiệp vòng lặp PLC/CNC, motion hay nguồn cắt laser.
2. **Tự động vô hiệu hóa kết quả cũ (Datum Correlation):** Khi người dùng đổi file đầu vào, đảo đầu `A ↔ B` hoặc sửa góc xoay `AngularOffsetDegrees`, `CanExportStep` lập tức chuyển về `false` cho đến khi chạy lại `Unbend` với thông số mới.
3. **Không ghi đè file gốc:** Cả `StepRoundTripVerifier` trong worker lẫn `ExportVerifiedStepTo` trên `TubePanelViewModel` đều kiểm tra đường dẫn và từ chối ghi đè lên file STEP nguồn.
4. **Nhãn chứng nhận minh bạch:** Trạng thái hiện tại giữ `JobState.Unverified` (`CertificationStatus = "AnalyticalBudgetWithinTarget_ConditionalStepTransfer"` khi bật kiểm toán homotopy đầy đủ `<= 0.05 mm`, hoặc `"FastMode_HomotopyAuditSkipped_Unverified"` ở chế độ nhanh), phản ánh trung thực phạm vi chứng minh sai số hiện hành.
