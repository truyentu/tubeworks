# Hướng dẫn Tích hợp Module `Tube.Wpf` vào Máy Controller (.NET Framework 4.8.1 — `v1.4-p24`)

Tài liệu này mô tả hợp đồng tích hợp thư viện giao diện dùng chung `Tube.Wpf` và bộ SDK `Tube.Client` vào phần mềm điều khiển máy uốn ống / cắt laser dùng **C# WPF .NET Framework 4.8.1** (hỗ trợ cả tiến trình host `x86` và `x64`).

## 1. Kiến trúc Cách ly Tiến trình (Process Isolation)

```text
Controller WPF Host (.NET Framework 4.8.1 — x86 hoặc x64)
  ├─ Tube.Wpf.dll          (Pure managed WPF UserControl + Dual Viewport3D + In-Session Cache)
  ├─ Tube.Client.dll       (Named Pipes client + Worker lifecycle & auto-rollover)
  ├─ Tube.Transport.dll    (DataContract JSON + 64 MiB PreviewArtifactLoader)
  └─ Tube.Contracts.dll    (Versioned DTOs, 0 kiểu OCCT/native)
          │
          ▼  Local Named Pipes (CurrentUserOnly, framing <= 4 MiB)
Tube.Worker.exe (.NET 10.0-windows — win-x64 cố định)
  ├─ Tube.Cad.dll + Tube.Domain.dll
  └─ Macad.Occt.dll + Macad.Managed.dll + OCCT 7.9.1 native DLLs (TK*.dll)
```

- **Tuyệt đối không nạp `Macad.Occt.dll` hay các thư viện `TK*.dll` vào tiến trình HMI `net481`.**
- Toàn bộ hiển thị 3D trên `Tube.Wpf` dùng 2 khung `System.Windows.Controls.Viewport3D` song song (`SourcePresenter` cụm khung/ống cong gốc & `StraightPresenter` ống duỗi thẳng `+Z` hoặc giá song song `BOM Rack`) thuần managed trên giao diện **SOLIDWORKS Light Theme**:
  - Hỗ trợ cả tệp **STEP đơn (`AP203`)** lẫn **cụm lắp ghép / multi-body SOLIDWORKS (`AP203 / AP203e2 / AP214 / AP242`)** với danh sách gom nhóm `BOM ×Qty` thuận tay phải (`SE(3)`, `det(R) = +1`).
  - Click vào bất kỳ dòng BOM hoặc ống/thanh đặc `ID = 0` trên 3D sẽ tự động duỗi thẳng & lưu vào bộ nhớ đệm trong phiên (`SelectAndAutoConvertSolidAsync`, truy xuất lại tức thì `0 ms`), giữ nguyên tuyệt đối góc nhìn camera của cụm lắp ghép ở Viewport trái (`0` jump), đồng bộ highlight các ống trùng nhau (`SE(3)` BOM twin) và từng bước `Feed Y` / `Bend B` trên bảng `YBC BENDING TABLE`.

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
// Khuyến nghị truyền --max-jobs 512 cho máy trạm chạy cụm lắp ghép nhiều chi tiết
var workerOptions = new WorkerOptions
{
    WorkerPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "worker", "Tube.Worker.exe"),
    DotnetRoot = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "dotnet"),
    SessionDirectory = Path.Combine(Path.GetTempPath(), "ControllerTubeSessions"),
    AdditionalArguments = new[] { "--max-jobs", "512" },
    RequestTimeoutMs = 120000
};

var sessionFactory = new TubeClientSessionFactory(workerOptions);
var viewModel = new TubePanelViewModel(
    sessionFactory,
    defaultOutputDirectory: @"C:\ControllerJobs\PreparedStep");

// 2. Đăng ký nhận gói chuẩn bị hình học khi ống hiện hành được duỗi thẳng & kiểm tra SHA-256
viewModel.OutputReady += (sender, package) =>
{
    // Host kiểm tra SHA-256 trước khi đưa vào hàng đợi CAM/toolpath của máy.
    // Module Tube.Wpf KHÔNG tự phát bất kỳ lệnh chuyển động hay laser nào.
    string preparedStepPath = package.OutputStepPath;
    string expectedSha256   = package.OutputStepSha256;
};

// 3. Gắn vào UserControl TubePanel trên giao diện XAML
myTubePanel.AttachViewModel(viewModel);

// Tùy chọn API lập trình trên TubePanelViewModel:
// - Chuyển đổi & lưu cache toàn bộ nhóm BOM trong phiên hiện tại (không mở hộp thoại lưu file):
//   await viewModel.ConvertAllAndCacheAsync();
// - Xuất trọn gói cụm BOM ra thư mục đích (copy tức thì 0 worker job nếu đã cache trong phiên):
//   string cutListCsv = await viewModel.ExportAssemblyPackageAsync(@"C:\ControllerJobs\BatchExport");
// - Xuất riêng file STEP thẳng hoặc bảng YBC (.CalYBC.json / .csv) của chi tiết đang chọn:
//   viewModel.ExportVerifiedStepTo(@"C:\ControllerJobs\Part01_straight.step");
//   viewModel.ExportYbcTo(@"C:\ControllerJobs\Part01.CalYBC.json");

// 4. Khi đóng màn hình hoặc tắt phần mềm controller:
// Giải phóng session để xóa thư mục staging tạm của phiên, đóng Named Pipe và dừng Tube.Worker.exe.
viewModel.Dispose();
```

## 4. Ràng buộc An toàn Công nghiệp (Safety & Data Integrity Boundaries)

1. **Chỉ chuẩn bị hình học (Job Preparation Only):** Module chỉ tạo file solid thẳng **STEP AP203 classic (`mm`)**, bảng uốn `YBC` và danh mục cắt phôi `Assembly_CutList_BOM.csv`; tuyệt đối không can thiệp vòng lặp PLC/CNC, motion hay nguồn cắt laser.
2. **Đồng bộ khóa 5 thành phần (5-Tuple Alignment):** Kết quả xuất luôn gắn chặt với bộ 5 khóa `(InputSha256, SolidIndex, AssumedWallThicknessMm, StartEndId, AngularOffsetDegrees)`; mọi thay đổi về chiều dày `Wall t`, đầu kẹp `A ↔ B` hoặc góc xoay đều tự động chuyển sang bản ghi tương ứng hoặc yêu cầu tính lại, không bao giờ xuất nhầm file cũ.
3. **Không ghi đè file gốc & cách ly cache theo phiên:** Bộ nhớ đệm auto-convert chỉ tồn tại trong phiên làm việc (`Dispose()` hoặc `ResetSessionCache()` tự dọn sạch); các hàm `ExportVerifiedStepTo`, `ExportYbcTo`, `ExportAssemblyPackageAsync` đều kiểm tra chống ghi đè lên file STEP đầu vào.
4. **Nhãn chứng nhận minh bạch:** Giữ `JobState.Unverified` (`CertificationStatus = "AnalyticalBudgetWithinTarget_ConditionalStepTransfer"` khi kiểm toán homotopy đầy đủ `<= 0.05 mm`, `"FastMode_HomotopyAuditSkipped_Unverified"` ở chế độ nhanh, hoặc `"AssumedWallSolidCore_Unverified"` / `"SolidRodUnbend_Unverified"` đối với chi tiết CAD đặc `ID = 0` được gán chiều dày).
