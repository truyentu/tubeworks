# Release Readiness & Clean-Machine Verification Checklist (`P00–P24` / `v1.4-p24`)

Tài liệu này quy định các cổng nghiệm thu kỹ thuật (Gate 0 → Gate D) và danh mục kiểm tra đóng gói trước khi bàn giao gói `Standalone-net481-x64` hoặc tích hợp `ControllerSdk-net481` vào phần mềm điều khiển máy.

---

## 1. Trạng thái Nghiệm thu các Cổng (Quality Gates)

| Gate | Hạng mục | Yêu cầu Nghiệm thu | Trạng thái |
|---|---|---|---|
| **Gate 0** | Khóa môi trường & nhị phân native | `docs/environment-lock.json` + 35 thư viện trong `docs/native-dependencies.json` khớp byte/SHA-256, kiến trúc PE `0x8664` | ✅ Passed |
| **Gate A** | Preflight STEP đơn/lắp ghép & IPC Named Pipes | Chế độ 1-part `CheckInputProfile` khóa chặt `CONFIG_CONTROL_DESIGN` (`AP203`); chế độ lắp ghép `InspectAssemblyProfile` hỗ trợ SOLIDWORKS multi-body & `.SLDASM` (`AP203`/`AP203e2`/`AP214`/`AP242`, `MAPPED_ITEM`, `NAUO/CDSR`, chặn tham chiếu ngoài & chu trình); IPC chạy trên `net10`, `net481-x86`, `net481-x64` (`Runner 5/5` + `GateA 38/38` pass) | ✅ Passed |
| **Gate B** | Nhận diện Carrier (Ống rỗng & Thanh đặc `ID=0`), `SE(3)` BOM, Unbend & Join | Tự động suy luận chuỗi `Line`/`Arc` (OD/ID/CLR), nhận diện vỏ ngoài `SolidCoreCarrierRecognizer` (kể cả vòng kín 360°), phân loại nhanh 3 tầng, gom nhóm BOM đồng dạng `SE(3)` thuận tay phải (`det(R) = +1`), duỗi thẳng `+Z` bảo toàn vết cắt laser (`Carrier 20/20`, `Join 18/18` pass) | ✅ Passed |
| **Gate C** | Nhận diện 100% mặt cong/phẳng & Ngân sách sai số 5 giai đoạn | `79/79` (`100%`) mặt trên STEP gốc và `100%` mặt trên toàn bộ ống rỗng của `3dtube_cut.STEP`, `tube_only.STEP` (`13/13`), `mix_type.STEP` (`25/25`) đạt cận giải tích 5 giai đoạn `<= 0.05 mm`; xuất & đọc lại AP203 `exact-valid` (`Validation 108/108`, `P12 4/4`, `RoundTrip 12/12` pass) | ✅ Passed (`ConditionalStepTransfer`) |
| **Gate D** | Chịu lỗi IPC (`Recovery`), Giao diện Dual-Viewport `net481` P24 & Đóng gói phát hành | Bộ `Wpf` (`57/57` — gồm BOM `×Qty` Explorer, in-session auto-convert & `Convert All` cache `0 ms`, khóa camera Viewport trái `0` jump, highlight song song `SE(3)` BOM twin & giá ống thẳng `+Z` Rack) + `Recovery` (`22/22`) pass trên cả 3 runtime (`net10`, `net481-x86`, `net481-x64`); `scripts/Package.ps1` đóng gói tách biệt hoàn toàn managed `net481` (`0` OCCT refs) và `worker/`; `Check.ps1 -Suite All -Configuration Release` trả mã thoát `0` (**351/351** pass) | ✅ Passed |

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

# 2. Chạy toàn bộ ma trận kiểm thử sản phẩm 351 kịch bản (yêu cầu exit code = 0, complete = true)
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Check.ps1 -Suite All -Configuration Release

# 3. Đóng gói và tự động kiểm tra chữ ký PE + SHA-256 + --probe cô lập
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Package.ps1 -Configuration Release
```

---

## 4. Ràng buộc An toàn & Minh bạch Công nghiệp Khi Bàn giao

- **Không điều khiển phần cứng trực tiếp:** Gói phần mềm chỉ xuất file hình học thẳng **STEP AP203 classic (`mm`)** đã qua kiểm tra `exact-valid`/SHA-256, bảng dữ liệu uốn tĩnh **`CalYBC.json` / `.csv`**, và danh mục tổng hợp **`Assembly_CutList_BOM.csv`**; tuyệt đối không tự phát lệnh PLC, CNC, servo hay nguồn laser.
- **Tách biệt bộ nhớ đệm phiên (In-Session Cache) và Xuất tệp (Explicit Export):** Khi người dùng click chi tiết hoặc chạy `⚡ Convert All & Cache`, dữ liệu chỉ lưu tạm trong phiên làm việc và tự dọn sạch khi đóng phiên hoặc bấm `↺ Cache`; thư mục xuất của người dùng chỉ được ghi khi chủ động bấm `⬇ Export BOM Package...`, `Save STEP...`, hoặc `Export YBC...` (luôn kiểm tra chống ghi đè file STEP nguồn).
- **Minh bạch trạng thái chứng nhận & chiều dày giả định (`ID = 0`):** Các ống rỗng trả `"AnalyticalBudgetWithinTarget_ConditionalStepTransfer"` (khi bật kiểm toán homotopy đầy đủ `<= 0.05 mm`) hoặc `"FastMode_HomotopyAuditSkipped_Unverified"`, giữ `GeometryCertified = false`. Các chi tiết đặc CAD (`ID = 0`) không bao giờ tự bịa chiều dày khi nhập; khi người dùng gán `Wall t` (hoặc chế độ `Solid Rod t = 0`), kết quả ghi rõ dấu vết `[Assumed Wall t=...]` và trạng thái `AssumedWallSolidCore_Unverified` / `SolidRodUnbend_Unverified`.
