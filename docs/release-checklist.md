# Release Readiness & Clean-Machine Verification Checklist (`P17`)

Tài liệu này quy định các cổng nghiệm thu kỹ thuật (Gate 0 → Gate D) và danh mục kiểm tra đóng gói trước khi bàn giao gói `Standalone-net481-x64` hoặc tích hợp `ControllerSdk-net481` vào phần mềm điều khiển máy.

---

## 1. Trạng thái Nghiệm thu các Cổng (Quality Gates)

| Gate | Hạng mục | Yêu cầu Nghiệm thu | Trạng thái |
|---|---|---|---|
| **Gate 0** | Khóa môi trường & nhị phân native | `docs/environment-lock.json` + 35 thư viện trong `docs/native-dependencies.json` khớp byte/SHA-256, kiến trúc PE `0x8664` | ✅ Passed |
| **Gate A** | Preflight STEP AP203, đơn vị & IPC Named Pipes | Chấp nhận đúng classic `CONFIG_CONTROL_DESIGN` (`AP203`), chuẩn hóa đơn vị về `mm`, từ chối AP214/AP242/AP203e2/assembly/wireframe/external-ref; IPC chạy trên `net10`, `net481-x86`, `net481-x64` (`37/37` pass) | ✅ Passed |
| **Gate B** | Nhận diện Carrier, Datum, Partition, Unbend, Join | Tự động suy luận chuỗi `Line`/`Arc` (OD/ID/CLR) chỉ từ file ống cắt, phân vùng cục bộ, duỗi thẳng bảo toàn B-spline cut walls, khâu 1 solid kín `exact-valid` (`43` mặt trên mẫu cắt) | ✅ Passed |
| **Gate C** | Nhận diện mặt cong/phẳng & Ngân sách sai số 5 giai đoạn | `79/79` (`100%`) mặt trên STEP gốc và `43/43` (`100%`) mặt trên ống cắt duỗi thẳng được adopt; cả 5 giai đoạn trong `ErrorBudgetLedger` tính bằng cận giải tích khoảng (`0.043841 mm <= 0.05 mm` trên mẫu cắt có kiểm toán homotopy); xuất & đọc lại AP203 `exact-valid` | ✅ Passed (`ConditionalStepTransfer`) |
| **Gate D** | Chịu lỗi IPC (`Recovery`), SOLIDWORKS Light Dual-Viewport UI `net481` & Đóng gói phát hành | Bộ `Wpf` (`33/33`) + `Recovery` (`22/22`, gồm cả hủy song song P20 giữa chừng và kiểm tra chống rò rỉ worker) pass trên mọi runtime (`net10`, `net481-x86`, `net481-x64`); `scripts/Package.ps1` đóng gói tách biệt hoàn toàn managed `net481` và `worker/` + `dotnet/`; `Check.ps1 -Suite All -Configuration Release` trả mã thoát `0` (**317/317** pass) | ✅ Passed |

---

## 2. Yêu cầu Hệ thống trên Máy Đích (Clean-Machine Prerequisites)

1. **Hệ điều hành:** Windows 10 / Windows 11 **64-bit (`x64`)** (bắt buộc 64-bit để chạy tiến trình con `worker/Tube.Worker.exe`; bản thân ứng dụng HMI controller chủ có thể chạy ở chế độ `x86` 32-bit hoặc `x64` 64-bit).
2. **.NET Framework 4.8.1:** Đã kích hoạt trên Windows (`HKLM\SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full\Release >= 533320`).
3. **Microsoft Visual C++ 2015–2022 Redistributable (`x64`):** Cần thiết cho các thư viện C++/CLI và OCCT (`Ijwhost.dll`, `msvcp140.dll`, `vcruntime140.dll`).
4. **.NET 10 Runtime:** **Không cần cài toàn cục** nếu giữ nguyên thư mục con `dotnet/` đi kèm trong gói `artifacts/release/`.

---

## 3. Quy trình Đóng gói & Kiểm chứng Phát hành

Chạy lần lượt từ thư mục gốc dự án:

```powershell
# 1. Biên dịch Release toàn bộ solution + các đích net481 (x86 & x64)
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Build.ps1 -Configuration Release

# 2. Chạy toàn bộ ma trận kiểm thử sản phẩm (yêu cầu exit code = 0, complete = true)
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Check.ps1 -Suite All -Configuration Release

# 3. Đóng gói và tự động kiểm tra chữ ký PE + SHA-256 + --probe cô lập
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Package.ps1 -Configuration Release
```

---

## 4. Ràng buộc An toàn & Minh bạch Công nghiệp Khi Bàn giao

- **Không điều khiển phần cứng trực tiếp:** Gói phần mềm chỉ xuất file hình học thẳng **STEP AP203 classic (`mm`)** đã qua kiểm tra `exact-valid`/SHA-256 và bảng dữ liệu uốn tĩnh **`CalYBC.json` / `.csv`**; tuyệt đối không tự phát lệnh PLC, CNC, servo hay nguồn laser.
- **Không ghi đè dữ liệu gốc:** Cả `ExportVerifiedStepTo` và `ExportYbcTo` đều kiểm tra chống trùng và từ chối ghi đè lên file STEP đầu vào hoặc file STEP staging.
- ** Minh bạch trạng thái chứng nhận:** `CertificationStatus` trả `"AnalyticalBudgetWithinTarget_ConditionalStepTransfer"` (khi bật kiểm toán homotopy và toàn bộ 5 giai đoạn `<= 0.05 mm`) hoặc `"FastMode_HomotopyAuditSkipped_Unverified"` (chế độ nhanh mặc định), đồng thời giữ `GeometryCertified = false` do bước đọc/ghi cú pháp STEP của OCCT C++ vẫn phụ thuộc điều kiện tiền kiểm AP203.
