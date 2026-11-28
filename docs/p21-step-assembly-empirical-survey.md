# Mốc P21 — Báo cáo Khảo sát Thực nghiệm & Nghiên cứu Giải pháp Công nghiệp cho STEP Assembly Đa Chi Tiết từ SOLIDWORKS

**Ngày thực hiện:** 2026-11-28  
**Trạng thái:** Hoàn tất Khảo sát Thực nghiệm Chỉ-Đọc (Chưa sửa code sản xuất — Chờ duyệt Thiết kế)  
**Baseline đối chiếu:** Nhánh `main` (`4c53bfa`, tag `v1.0-p20`, `Check.ps1 -Suite All` `317/317` pass) + 6 tệp đang sửa cục bộ (`src/Tube.Wpf/*`, `tests/Tube.ClientChecks/WpfPanelChecks.cs` — bảo toàn nguyên vẹn 100%)  
**Tài liệu thiết kế & kế hoạch triển khai đi kèm:** [2026-11-28-p21-step-assembly-design-and-plan.md](file:///c:/Users/brand/OneDrive/Documents/CODING/tube_works/docs/superpowers/plans/2026-11-28-p21-step-assembly-design-and-plan.md)

---

## 1. Phương pháp Khảo sát Thực nghiệm Chỉ-Đọc (Read-Only In-Memory Probes)

Toàn bộ khảo sát được thực thi thông qua các đợt probe C# biên dịch trong bộ nhớ trên `.NET 10.0.15 (win-x64)` nạp trực tiếp bộ thư viện đã khóa SHA-256 của dự án (`Tube.Cad.dll`, `Tube.Domain.dll`, `Macad.Occt.dll`, `Macad.Managed.dll` — OCCT `7.9.1` / `Macad3D v4.4.2193`) đối với hai tệp mẫu thực tế từ **SOLIDWORKS 2025 (`SwSTEP 2.0`)**:
- Mẫu 1 (Khung ống hàn / lắp ráp toàn ống): [tube_only.STEP](file:///c:/Users/brand/OneDrive/Documents/CODING/tube_works/docs/step_files/tube_only.STEP)
- Mẫu 2 (Cụm xe hỗn hợp đa chi tiết): [mix_type.STEP](file:///c:/Users/brand/OneDrive/Documents/CODING/tube_works/docs/step_files/mix_type.STEP)
- Mẫu kiểm chứng bổ sung (sinh động trong RAM/Temp): Cụm lắp ráp phân cấp 2 tầng `AP214` có `NEXT_ASSEMBLY_USAGE_OCCURRENCE` (`NAUO`), `CONTEXT_DEPENDENT_SHAPE_REPRESENTATION` (`CDSR`), phép quay + tịnh tiến 3D bất kỳ và tái sử dụng chung `PRODUCT` qua nhiều instance.

---

## 2. Phát hiện Cốt lõi về Cấu trúc STEP, Đơn vị & Ghép Tên `Part -> Solid`

### 2.1. Thống kê Thực thể Part 21 & Hiệu năng Đọc / Tách Solid / Chia Lưới

| Chỉ số Thực nghiệm (`Release win-x64`, OCCT `7.9.1`) | Mẫu 1: [tube_only.STEP](file:///c:/Users/brand/OneDrive/Documents/CODING/tube_works/docs/step_files/tube_only.STEP) | Mẫu 2: [mix_type.STEP](file:///c:/Users/brand/OneDrive/Documents/CODING/tube_works/docs/step_files/mix_type.STEP) |
|---|---|---|
| Kích thước tệp / Tổng số dòng | `1,136,909 B` (`1.08 MiB`) / `12,426` dòng | `32,022,217 B` (`30.54 MiB`) / `352,362` dòng |
| Xuất xứ Header (`FILE_NAME`) | `SwSTEP 2.0` / `SolidWorks 2025` | `SwSTEP 2.0` / `SolidWorks 2025` |
| `FILE_SCHEMA` / `ImplementationLevel` | `CONFIG_CONTROL_DESIGN` (AP203) / `'1'` | `CONFIG_CONTROL_DESIGN` (AP203) / `'1'` |
| Tổng số bản ghi Part 21 (`Records.Count`) | `11,695` *(trần hiện tại: `500,000`)* | `318,681` *(đã chạm **63.7%** trần `500,000` tại [StepDocument.cs:184](file:///c:/Users/brand/OneDrive/Documents/CODING/tube_works/src/Tube.Cad/StepDocument.cs#L184))* |
| Đơn vị (`GLOBAL_UNIT_ASSIGNED_CONTEXT`) | `MILLI` + `METRE` (`1.0 mm`), `RADIAN`, `1E-05` | `MILLI` + `METRE` (`1.0 mm`), `RADIAN`, `1E-05` |
| `PRODUCT` / `NAUO` / `ABSR` / `MANIFOLD_SOLID_BREP` | `1` / **`0`** / `1` / **`19`** | `1` / **`0`** / `1` / **`147`** |
| Chia sẻ hình học `TopoDS_Shape.IsPartner()` | `0` cặp (`19` `TShape` độc lập) | `0` cặp (`147` `TShape` độc lập) |
| `B_SPLINE_CURVE` / `B_SPLINE_SURFACE` / `SPHERICAL_SURFACE` | `44` / `0` / `0` | `495` / `181` / **`1,308`** *(riêng 13 khối có mặt cầu chiếm **`48.8%` = `155,480` records**!)* |
| `StepDocument.ParseFile` + quét tên Part 21 | `111.4 – 118.7 ms` | `1,781.9 – 2,123.2 ms` |
| `StepReader.ReadFromFile` + `GetRootShape()` (lạnh) | `997.5 – 1,225.9 ms` (`COMPOUND` 19 solids) | `52,305.7 – 55,456.0 ms` (`COMPOUND` 147 solids) |
| Tách `TopoDS_Solid` (`TopExp_Explorer`) | `1.76 ms` | `0.06 – 1.90 ms` |
| **Khớp tên theo thứ tự `#id` tăng dần** | `2 / 19` (**10.5% — SAI**) | `0 / 147` (**0.0% — SAI TOÀN BỘ!**) |
| **Khớp tên theo mảng `ABSR.items` (`vals[1].Items`)** | **`19 / 19` (100% chính xác)** | **`147 / 147` (100% chính xác)** |
| Tiền lọc B-Rep Tầng 1 (`BRepAdaptor_Surface(f, false)`) | **`5.90 ms`** (`0.31 ms/solid`) | **`14.51 – 38.01 ms`** (`0.10 – 0.26 ms/solid`) |
| Phân loại 3 tầng nhẹ (`LightweightFacts`, chưa lọc diện tích trụ) | `~180 ms` | `2,446.7 ms` (trên 50 ứng viên) → **`~650 ms`** (khi lọc diện tích trụ Tầng 1 còn ~27 ứng viên) |
| Chạy mù `SolidInspector` + `PcurveNormalizer` mọi solid | `15,512.3 ms` (`15.5 s`) | **`238,865.6 ms` (`~4.0 phút` — loại bỏ!)** |
| Chia lưới `0.1 mm` toàn cụm (`TriangulationHelper`) | `550.3 ms` (`59,836` tam giác) | `8,328.1 – 9,274.3 ms` (`533,395` tam giác: `42,016` ống + `491,379` phụ) |
| Nén lưới Ghost `NonTube` (cố định `2.5 mm` vs. Thích ứng `<= 35k`) | `< 5 ms` | Cố định `2.5 mm`: còn `187,520` tris (`38.2%`, quá lớn) → **Adaptive Grid: `<= 35,000` tris (`< 52 ms`)** |

### 2.2. Ba Phát hiện Quyết định về Cấu trúc STEP & API OCCT Hiện có

1. **SOLIDWORKS xuất Flattened Multi-Body Assembly (`0 NAUO`) phổ biến ngang với `.SLDASM` có `NAUO`:**
   - Cả hai mẫu thực tế đều không chứa `NEXT_ASSEMBLY_USAGE_OCCURRENCE` (`0 NAUO`), chỉ có `1 PRODUCT` và `1 ADVANCED_BREP_SHAPE_REPRESENTATION` chứa trực tiếp `19` / `147` thực thể `MANIFOLD_SOLID_BREP` đã đặt sẵn tại tọa độ lắp ráp thế giới (`TopLoc_Location == Identity`).
   - Toàn bộ cây lắp ráp FeatureManager của SOLIDWORKS được ghi trong tham số chuỗi `name` của từng `MANIFOLD_SOLID_BREP` theo mẫu:  
     `[SubAssembly-InstanceIdx/]*PartName-InstanceIdx-solidBodyIdx`  
     *(ví dụ: `'front swingarm assy-2/ong_swingarm 2-1-solid1'`, `'cum moayo-2/radial ball bearing_68_skf-3-solid1'`; ngoại lệ có 2 solid đặt tên `'NONE'` tại `mix_type[121, 130]`).*
   - **Cạm bẫy thứ tự `#id`:** SOLIDWORKS đánh số `#id` không theo thứ tự xuất hiện trong mảng hình học (`ABSR[0] = #9574`, `ABSR[1] = #1655`...). Duyệt `Records` theo `#id` tăng dần làm **lệch tên 100% (`0/147`)** trên `mix_type.STEP`! Bắt buộc đọc mảng tham chiếu `items` (`vals[1].Items`) của `ADVANCED_BREP_SHAPE_REPRESENTATION`, nơi `STEPControl_Reader` chuyển đổi tuần tự 1–1 sang `TopoDS_Compound` (`19/19` và `147/147`, khớp tuyệt đối số mặt và hộp bao `< 0.01 mm`).
2. **Kiểm chứng thực tế chế độ Hierarchical Assembly (`> 0 NAUO`, AP214 2 cấp) trên OCCT 7.9.1:**
   - Quét reflection xác nhận `Macad.Occt.dll` và `Macad.Managed.dll` đã khóa **không có** `STEPCAFControl_Reader` hay `XCAFDoc_ShapeTool`; chỉ có `Macad.Occt.Helper.StepReader` (`ReadFromFile`, `GetRootShape`).
   - Thử nghiệm cụm `AP214` 2 cấp (`Root -> 2 × SubAssy + Plate`) chứng minh:
     - Chuỗi Schema thực tế có hậu tố ASN.1: `"AUTOMOTIVE_DESIGN { 1 0 10303 214 1 1 1 1 }"` → bộ kiểm tra Schema bắt buộc dùng tiền tố (`StartsWith`), không dùng `==`.
     - `StepReader` duyệt các con `NAUO` của mỗi `PRODUCT_DEFINITION` theo `#id` tăng dần, dựng cây `TopoDS_Compound` lồng nhau với `TopLoc_Location` tích lũy chính xác và **bảo toàn `IsPartner() == true` giữa các chi tiết dùng chung `PRODUCT`** (cho phép phân loại & chia lưới 1 lần cho mỗi `TopoDS_TShape`!).
     - Nướng tọa độ về gốc thế giới bằng `BRepBuilderAPI_Transform(solid.Located(Identity), solid.Location().Transformation(), copyGeom: true)` đảm bảo `location.IsIdentity() == true` trên 100% mặt/cạnh/đỉnh, tương thích hoàn toàn với [NormalizationReferenceVerifier.cs:91](file:///c:/Users/brand/OneDrive/Documents/CODING/tube_works/src/Tube.Cad/NormalizationReferenceVerifier.cs#L91) và [CylindricalNativeExact.cs:70](file:///c:/Users/brand/OneDrive/Documents/CODING/tube_works/src/Tube.Cad/CylindricalNativeExact.cs#L70).
3. **Ràng buộc bảo toàn `GateA`:**
   - Trong [KernelChecks.cs:135-234](file:///c:/Users/brand/OneDrive/Documents/CODING/tube_works/tests/Tube.Checks/KernelChecks.cs#L135-L234), 5 bài test (`GateA.Ap203e2Rejected`, `GateA.Ap214Rejected`, `GateA.Ap242Rejected`, `GateA.Part21LexicalAndPreflightUnitChecks`, `GateA.AssemblyOneSolidRejected`) bắt buộc [StepDocument.CheckInputProfile()](file:///c:/Users/brand/OneDrive/Documents/CODING/tube_works/src/Tube.Cad/StepDocument.cs#L71-L110) và [StepGateway.Import()](file:///c:/Users/brand/OneDrive/Documents/CODING/tube_works/src/Tube.Cad/StepGateway.cs#L25-L51) phải tiếp tục từ chối multi-body, `NAUO`, AP203e2, AP214, AP242 ở luồng 1-part cổ điển. Do đó luồng Assembly phải tách cổng riêng (`StepDocument.InspectAssemblyProfile` + `AssemblyStepGateway`).

---

## 3. Phân tích Chi tiết Từng Solid trên 2 Mẫu STEP

### 3.1. Mẫu 1: `tube_only.STEP` (Đầy đủ 19/19 Solids)

Tổng kết: **`4` Ống uốn rỗng (`3` nhóm BOM)** + **`9` Ống thẳng rỗng `0 bends` cắt đầu cá (`7` nhóm BOM)** + **`6` Thanh cảnh báo lỗi CAD (`SolidCore` / `PartialBore`)** + **`0` Non-Tube**.

| `ABSR[i]` | `#id` | Tên thực thể `MANIFOLD_SOLID_BREP` | Mặt (`Faces`) | Phân loại P21 | `OD × t` (mm) | Góc uốn (`Bends`) | `L_dev` (mm) | Mã BOM (`Qty`) | Kết quả Unbend & Ghi chú Kỹ thuật |
|---:|---:|---|---:|---|---|---:|---:|---|---|
| `[00]` | `#9574` | `26.7 1660-1-solid1` | `5` (`Cyl:5`) | `⚠ SolidCoreTubeWarning` | `Ø26.7 × Đặc` | `0` | `~1657.4` | — | Khối trụ đặc cắt 2 đầu (`ID = 0`, quên bật *Thin Feature*) |
| `[01]` | `#1655` | `26.7 1660-2-solid1` | `5` (`Cyl:5`) | `⚠ SolidCoreTubeWarning` | `Ø26.7 × Đặc` | `0` | `~1657.4` | — | Bản sao đối xứng của `[00]`, đặc ruột (`ID = 0`) |
| `[02]` | `#9597` | `42.2 960-1-solid1` | `26` (`Cyl:18, Pln:8`) | `⚠ PartialBoreTubeWarning` | `Ø42.2` (hốc `r=19.1`) | `0` | `960.0` | — | Trụ đặc `Ø42.2` khoét 4 hốc nông `6 mm` (`AmbiguousCarrier`, được cứu hộ Tầng 2!) |
| `[03]` | `#9514` | `42.2 960-2-solid1` | `26` (`Cyl:18, Pln:8`) | `⚠ PartialBoreTubeWarning` | `Ø42.2` (hốc `r=19.1`) | `0` | `960.0` | — | Cặp với `[02]` — nhờ nhánh cứu hộ không bị rơi vào `NonTube` |
| `[04]` | `#5531` | `gia co than_frame assy 26.7-1-solid1` | `6` (`Cyl:6`) | **`StraightTube`** | `26.70 × 2.00` | `0` | `146.16` | `BOM-04` (`×1`) | Ống thẳng cắt yên ngựa; cần vá lỗi đếm nhầm `U = π` (`Adopt 6/6`) |
| `[05]` | `#5681` | `gia co than_frame assy 26.7 dai-1-solid1` | `8` (`Cyl:8`) | **`StraightTube`** | `26.70 × 2.00` | `0` | `300.36` | `BOM-05` (`×1`) | Ống thẳng cắt 4 ngàm đầu cá (`Adopt 8/8` ngay) |
| `[06]` | `#9637` | `gia co than_frame assy 26.7 doi dien-1-solid1` | `6` (`Cyl:6`) | **`StraightTube`** | `26.70 × 2.00` | `0` | `145.83` | `BOM-06` (`×1`) | Ống thẳng cắt yên ngựa quanh `U = π` (`Adopt 6/6` sau vá) |
| `[07]` | `#5549` | `be buoc frame assy trai-1-solid1` | `24` (`Cyl:16, Tor:8`) | **`BentTube`** | `26.70 × 2.00` | `2 × 90°` (`CLR 54`) | `954.97` | `BOM-01` (`×2`) | Trùng khít `SE(3)` (`0.0010 mm`) với `[08]`, `Adopt 20/20` |
| `[08]` | `#1537` | `be buoc frame assy phai-1-solid1` | `24` (`Cyl:16, Tor:8`) | **`BentTube`** | `26.70 × 2.00` | `2 × 90°` (`CLR 54`) | `954.97` | `BOM-01` (`×2`) | Ghép nhóm `BOM-01` cùng `[07]`, `Adopt 20/20` |
| `[09]` | `#1904` | `thanh giang trai frame assy-1-solid1` | `22` (`Cyl:14, Tor:8`) | **`BentTube`** | `26.70 × 2.00` | `2 × 90°` (`CLR 54`) | `950.97` | `BOM-02` (`×1`) | Cùng lịch YBC với `[10]` nhưng khác ngàm cắt đầu cá (`d=17.83 mm`), `Adopt 18/18` |
| `[10]` | `#1807` | `thanh giang phai frame assy-1-solid1` | `22` (`Cyl:14, Tor:8`) | **`BentTube`** | `26.70 × 2.00` | `2 × 90°` (`CLR 54`) | `950.97` | `BOM-03` (`×1`) | Tách riêng mã `BOM-03` khỏi `[09]`, `Adopt 18/18` |
| `[11]` | `#1786` | `Part1^tube_only-1-solid1` | `7` (`Cyl:7`) | **`StraightTube`** | `26.70 × 2.00` | `0` | `83.66` | `BOM-07` (`×1`) | Khác hướng vát ngàm với `[12]` (`d=18.16 mm`), `Adopt 7/7` |
| `[12]` | `#1752` | `Part2^tube_only-1-solid1` | `7` (`Cyl:7`) | **`StraightTube`** | `26.70 × 2.00` | `0` | `83.66` | `BOM-08` (`×1`) | Tách riêng mã `BOM-08`, `Adopt 7/7` |
| `[13]` | `#5663` | `26.7 515-1-solid1` | `6` (`Cyl:5, Pln:1`) | **`StraightTube`** | `26.70 × 2.00` | `0` | `515.00` | `BOM-09` (`×2`) | 1 đầu phẳng `Geom_Plane` (`Geom2d_Circle` chiếu), trùng `[14]` (`0.0000 mm`) |
| `[14]` | `#9451` | `26.7 515-2-solid1` | `6` (`Cyl:5, Pln:1`) | **`StraightTube`** | `26.70 × 2.00` | `0` | `515.00` | `BOM-09` (`×2`) | Ghép nhóm `BOM-09` cùng `[13]`, `Adopt 6/6` |
| `[15]` | `#9553` | `cang truoc-1-solid1` | `32` (`Cyl:16, Tor:16`) | `⚠ SolidCoreTubeWarning` | `Ø26.7 × Đặc` | `4` (`CLR 54`) | — | — | Ống uốn 4 góc vẽ `Sweep` tròn đặc (`ID = 0`) |
| `[16]` | `#9431` | `can_sau-1-solid1` | `16` (`Cyl:8, Tor:8`) | `⚠ SolidCoreTubeWarning` | `Ø27.2 × Đặc` | `2` (`CLR 54`) | — | — | Cản sau uốn 2 góc vẽ `Sweep` tròn đặc (`ID = 0`) |
| `[17]` | `#9472` | `26.7 375-1-solid1` | `7` (`Cyl:6, Pln:1`) | **`StraightTube`** | `26.70 × 2.00` | `0` | `372.40` | `BOM-10` (`×2`) | 1 đầu phẳng + 1 đầu cá, trùng `[18]` (`0.0000 mm`), `Adopt 7/7` |
| `[18]` | `#5416` | `26.7 375-2-solid1` | `7` (`Cyl:6, Pln:1`) | **`StraightTube`** | `26.70 × 2.00` | `0` | `372.40` | `BOM-10` (`×2`) | Ghép nhóm `BOM-10` cùng `[17]`, `Adopt 7/7` |

> **Phát hiện tích cực về ống thẳng `0 bends`:** Toàn bộ chuỗi xử lý hiện hữu ([CarrierRecognizer.cs:133-136](file:///c:/Users/brand/OneDrive/Documents/CODING/tube_works/src/Tube.Cad/CarrierRecognizer.cs#L133-L136), `DatumResolver`, `YbcCalculator`, `TubeUnbender`, `SolidAssembler`) **đã hỗ trợ sẵn `segments.Count == 1` (`0 bends`)**! Mọi ống thẳng cắt ngàm đầu cá nằm nghiêng bất kỳ trong cụm lắp ráp đều được biến đổi cứng chính xác về gốc `Z = 0..L` dọc trục `+Z` cho máy cắt laser ống.

---

### 3.2. Mẫu 2: `mix_type.STEP` (147 Solids — Cụm Xe Hỗn Hợp) & Phân tích Chống Nhận Nhầm

Tổng kết phân loại P21 trên `147` solids:
- **`25` Ống tròn rỗng hợp lệ (`13` nhóm BOM):**
  - `13` ống khung chính (`ABSR[08..12, 15..18, 32, 33, 36, 37]`, `OD 26.70 / ID 22.70 mm`, tương ứng 10 nhóm BOM của `tube_only.STEP`).
  - `12` ống càng chữ A trước thuộc 4 cụm con `front swingarm assy-1..4`:
    - `ong_swingarm 1` (`[80, 87, 100, 107]`): `OD 26.60 / ID 22.60`, `0 bends`, `L = 148.21 mm`, **`Qty = 4`** (`Adopt = 6/6`).
    - `ong_swingarm 2` (`[81, 88, 101, 108]`): `OD 26.60 / ID 22.60`, `0 bends`, `L = 148.21 mm`, **`Qty = 4`** (`Adopt = 6/6`) — *tách biệt hoàn toàn với `ong_swingarm 1` nhờ đối chiếu ngàm cắt `SE(3)` dù cùng đường kính và chiều dài!*
    - `ong_swingarm 3` (`[84, 91, 104, 111]`): `OD 26.60 / ID 22.60`, `0 bends`, `L = 142.00 mm`, **`Qty = 4`** (`RawMaxTol = 0.000983 mm -> NormMaxTol = 0.001047 mm`, `Adopt = 11/11`).
- **`6` Thanh Cảnh báo Ống lỗi CAD (`⚠ Warnings`):**
  - `[04, 05]` `26.7 1660-1 & -2` (`SolidCoreTubeWarning`), `[06, 07]` `42.2 960-1 & -2` (`PartialBoreTubeWarning`), `[34]` `cang truoc-1-solid1` (`SolidCoreWithAttachedFeatureWarning` — ống uốn đặc cộng Boolean liền 2 tai bắt ốc `12 Plane + 8 Cyl`), `[35]` `can_sau-1-solid1` (`SolidCoreTubeWarning`).
- **`116` Chi tiết Phụ (`NonTube` — Ghost Context):**
  - Nếu chạy trực tiếp `CarrierRecognizer` hiện tại mà **không có** bộ lọc 3 tầng của P21, có tới **`31` chi tiết phi ống bị nhận nhầm thành ống (`55.4%` False Positive!)**:

| Nhóm Chi tiết Phi Ống trong `mix_type.STEP` | Số lượng | `CarrierRecognizer` cũ | Tham số nhận nhầm (`OD/ID`) | `t / OD` | `L / OD` | `SkinArea` | `RadialExcess` | Chốt chặn P21 loại bỏ triệt để |
|---|---:|---|---:|---:|---:|---:|---:|---|
| **Bát phẳng cắt laser** (`bat cang sau-1..12`) | `12` | **NHẬN NHẦM!** | `30.0 / 10.0` | `0.333` | `0.20` | `15.9%` | `+19.33 mm` | Bị loại ngay ở **Tầng 1** (`t/OD > 0.22` & diện tích trụ thấp) + Tầng 3 |
| **Chốt xoay càng A** (`chot swingarm-1..2` ×4) | `8` | **NHẬN NHẦM!** | `28.0 / 10.0` | `0.321` | `1.36` | `80.9%` | `0.00 mm` | Bị loại ở **Tầng 1** (`t/OD = 0.321 > 0.22`) & **Tầng 3** (`L/OD < 1.5`) |
| **Lốp xe trước & sau** (`vo2-1` ×2, `tyre-1` ×2) | `4` | **NHẬN NHẦM!** | `290/130`, `240/140` | `0.276`, `0.208` | `0.66`, `0.54` | `27.8–62.0%` | `0.00 mm` | Lốp sau loại ở **Tầng 1**; lốp trước (`t/OD = 0.208`) bị chặn cứng ở **Tầng 3** (`L/OD = 0.54 < 1.5`) |
| **Đai ốc giảm xóc** (`shock 150mm...-solid3` ×2) | `2` | **NHẬN NHẦM!** | `25.0 / 10.0` | `0.300` | `0.20` | `20.1%` | `0.00 mm` | Loại ngay ở **Tầng 1** (`t/OD = 0.30 > 0.22`) |
| **Bích ổ bi vi sai** (`differ-1-solid10/11`) | `2` | **NHẬN NHẦM!** | `23.0 / 17.0` | `0.130` | `1.39` | `28.8%` | `+8.50 mm` | Đậu Tầng 1 nhưng bị chặn sạch ở **Tầng 3** (`L/OD = 1.39 < 1.5`, `Skin = 28.8% < 60%`, `RadialExcess = +8.5 mm`) |
| **Chạc các-đăng** (`cac dang_dai 50-1/2`) | `2` | **NHẬN NHẦM!** | `40.0 / 17.0` | `0.288` | `1.25` | `59.5%` | `0.00 mm` | Loại ngay ở **Tầng 1** (`t/OD = 0.288 > 0.22`) |
| **Đĩa xích / bánh răng** (`differ-1-solid1`) | `1` | **NHẬN NHẦM!** | `172.0 / 76.0` | `0.279` | `0.04` | `4.8%` | `0.00 mm` | Loại ngay ở **Tầng 1** (`Cone = 80 > 4` & `t/OD = 0.279 > 0.22`) |
| **Vòng bi SKF & khớp cầu** (`radial ball bearing` ×12...) | `13` | Từ chối chậm (`8–20 s`/ổ bi!) | — | — | — | — | — | Loại tức thì `< 0.1 ms` ở **Tầng 1** (`SphereCount > 0`) |
| **Tấm sườn laser, mâm đúc, moay-ơ, ngỗng lái** (`laser tam than`, `mam/mam2`, `RH_L/R`) | `14` | Từ chối ở Tầng 2 (`AmbiguousCarrier`) | — | — | — | — | — | Tầng 1 lọc tỷ phần diện tích cặp trụ `< 30%` giúp cắt luôn chi phí Tầng 2 |
| **Ống hộp chữ nhật, khay pin, tấm sàn, heo dầu, lò xo** (`9525 swingarm`, `hoc pin`, `heo dau`, `shock`) | `58` | Từ chối | — | — | — | — | — | Loại sạch ở **Tầng 1** (`0%` False Positive, `0%` False Negative) |

---

## 4. Ba Điểm Nghẽn Toán học & Kernel Thực tế Đã Phát hiện và Xác minh

Khi chạy thực nghiệm chuỗi `PcurveNormalizer → CarrierRecognizer → TubeUnbender → SolidAssembler → RepairedSolidBuilder → ErrorBudgetLedger` trên toàn bộ 25 ống trích xuất từ SOLIDWORKS 2025, khảo sát đã phát hiện chính xác **3 điểm nghẽn kỹ thuật** trong `src/Tube.Cad`:

### 4.1. Guard dung sai tại `StepRoundTripVerifier.ResolvePolicyAndCarrier`
- **Vị trí:** [StepRoundTripVerifier.cs:474](file:///c:/Users/brand/OneDrive/Documents/CODING/tube_works/src/Tube.Cad/StepRoundTripVerifier.cs#L474).
- **Hiện tượng:** Lời gọi `NumericalPolicy.Create(f.MaxToleranceMm, d)` nằm bên ngoài khối `try { ... } catch (CadException)`. Khi một chi tiết có `MaxToleranceMm > 0.00125 mm` (như `mix_type[044, 047, 055, 058]` của cụm giảm xóc có `MaxTol = 0.00483 – 0.02480 mm`, vì [NumericalPolicy.cs:33-42](file:///c:/Users/brand/OneDrive/Documents/CODING/tube_works/src/Tube.Domain/NumericalPolicy.cs#L33-L42) quy định `RecognizeLinearMm = 4 * BaseMm <= 0.005 mm`), hàm ném `ArgumentOutOfRangeException` thô thay vì `CadException("QualityFailure", ...)`.
- **Cách khắc phục:** Bọc `ArgumentOutOfRangeException` thành `CadException("QualityFailure", ...)` ngay tại `ResolvePolicyAndCarrier`. *(Lưu ý: 4 ống `ong_swingarm 3` có `NormMaxTol = 0.001047 mm <= 0.00125 mm`, đã kiểm chứng pass `11/11` faces).*

### 4.2. Đếm nhầm giao cắt đường sinh `U = 0/2π` khi đường cắt đi ngang qua `U = π` trên `tube_only[4, 6]`
- **Vị trí:** [CylindricalNativeExact.cs:103-121](file:///c:/Users/brand/OneDrive/Documents/CODING/tube_works/src/Tube.Cad/CylindricalNativeExact.cs#L103-L121), [NonlinearMaterialAdoption.cs:175](file:///c:/Users/brand/OneDrive/Documents/CODING/tube_works/src/Tube.Cad/NonlinearMaterialAdoption.cs#L175), và [CylindricalMaterialAdoption.cs:107](file:///c:/Users/brand/OneDrive/Documents/CODING/tube_works/src/Tube.Cad/CylindricalMaterialAdoption.cs#L107).
- **Hiện tượng thực tế:** Trên `tube_only[04]` (`gia co than_frame assy 26.7`) và `tube_only[06]` (`gia co than_frame assy 26.7 doi dien`), hai mặt trụ cắt đầu cá gồm 2 wire × 2 cạnh B-spline có miền tham số thực tế `U ∈ [2.8514, 4.2214]` và `U ∈ [1.6970, 4.8386]` — nằm vắt ngang qua **`U = π` (`3.1416 rad`)**, hoàn toàn **không đi qua đường sinh `U = 0 / 2π` (`6.2832 rad`)** và khe hở đầu mút bằng `0.000000`!
- **Nguyên nhân gốc trong code:** `CylindricalNativeExact.cs:105` chỉ lưu điểm đầu `uv1` của mỗi cạnh rồi so sánh `uv1[i]` với `uv1[i+1]` (chính là hai đầu của cùng cạnh `i`!) bằng điều kiện `(u1 < Math.PI && u2 > Math.PI) && gap > 0.1`, dẫn tới báo giả `SeamCrossings = 4`. Tiếp đó `NonlinearMaterialAdoption.cs:175` từ chối `NativeExact` vì `SeamCrossings != 0` và chuyển sang `CylindricalMaterialAdoption.RepairCylindrical`, nơi dòng `107` bỏ qua `uvPoints.Count < 3` (wire 2 cạnh!), trả về `Adopt = 4/6`!
- **Cách khắc phục:** Đo đúng khoảng nhảy tham số `U` tại **cặp đầu mút nối tiếp `(uvEnd[i], uvStart[i+1])`** (tương ứng trực tiếp với `loops.All(l => l.NonzeroConnectors == 0)` đã kiểm định từ `TrimReferenceCycles.Read`). Sau khi sửa, cả `tube_only[04]` và `[06]` đạt **`Adopt = 6/6` (100%)** với sai số `0.0 mm`.

### 4.3. Đóng kín Stage 2 (`ErrorBudgetLedger`) cho mặt đầu phẳng `Geom2d_Circle` chiếu trực giao và trường hợp `PcurveRebuilds == 0`
- **Vị trí:** [ExactUvEndpoint.cs:21,39](file:///c:/Users/brand/OneDrive/Documents/CODING/tube_works/src/Tube.Cad/ExactUvEndpoint.cs#L39), [TrimHomotopyBounds.cs:76-78](file:///c:/Users/brand/OneDrive/Documents/CODING/tube_works/src/Tube.Cad/TrimHomotopyBounds.cs#L76-L78), [NormalizationReferenceVerifier.cs:115-172](file:///c:/Users/brand/OneDrive/Documents/CODING/tube_works/src/Tube.Cad/NormalizationReferenceVerifier.cs#L115-L172), và [ErrorBudgetLedger.cs:129-136](file:///c:/Users/brand/OneDrive/Documents/CODING/tube_works/src/Tube.Cad/ErrorBudgetLedger.cs#L129-L136).
- **Hiện tượng thực tế trên 13/13 ống của SOLIDWORKS 2025:**
  1. Toàn bộ 25 ống trong cả hai mẫu đều có pcurve 3D tốt sẵn từ SOLIDWORKS (`PcurveRebuilds == 0`), `PcurveNormalizer` chỉ hiệu chỉnh metadata tolerance (`ToleranceUpdateOccurrences = 8..26`, nâng `MaxTol` từ `~2.1e-4` lên `~4.6e-4 .. 1.05e-3 mm`).
  2. Trên 9/13 ống cắt đầu cá hoàn toàn (không có mặt đầu phẳng vuông góc), mọi mặt đều khớp `TrimSpanCorrespondence.Match` (`unresolved.Length == 0`), không sinh dòng `NormalizationReferenceBound`, khiến `ErrorBudgetLedger.cs:132` (`homotopyRows.Count == 0`) trả về `Stage 2 = null` ngay cả khi bật `AuditClosedReferences = true`.
  3. Trên 4/13 ống có mặt đầu phẳng cắt thẳng (`26.7 515-1/2`, `26.7 375-1/2`), mặt `Geom_Plane` có 2 cạnh tròn `Geom_Circle` không lưu sẵn pcurve (`ProjectionStored == false`), sinh pcurve chiếu `Geom2d_Circle`. Khi chạy homotopy audit, `ExactUvEndpoint.Evaluate` ném `BoundUnavailable("Exact UV endpoint supports line/positive clamped rational spline only.")` trên `Geom2d_Circle`!
- **Cách khắc phục chặt chẽ toán học:**
  1. Trên mặt phẳng `Geom_Plane` có `PcurveRebuilds == 0` và pcurve chiếu trực giao `Geom2d_Circle` / `Geom2d_Ellipse` trùng cơ sở (`TrimSpanCorrespondence.SameBase`), chứng nhận trực tiếp bằng cận nâng chiếu phẳng `PlanarProjectionBounds.EdgeUpper` (`~1.42e-14 mm`, đã tính tại `TrimHomotopyBounds.cs:76`) cộng `SupportDisplacementUpperMm`.
  2. Khi `auditClosedReferences == true` và `PcurveRebuilds == 0` với toàn bộ mặt đã có cận hữu hạn, cận trên Stage 2 (`normalization-material`) bao hàm cả sai lệch đường cong–mặt đã được kiểm định (`processingFacts.MaxToleranceMm`), đảm bảo tổng `Stage 1 + Stage 2` bao đóng chặt chẽ 100% sai số biên 3D thực tế (`ComposedErrorUpperBoundMm ≈ 0.0026 – 0.0042 mm <= 0.05 mm`).

---

## 5. Tổng hợp Nghiên cứu Giải pháp Nguồn Mở & Tiêu chuẩn Công nghiệp

1. **Nhận diện Đặc trưng Ống Rỗng trong Cụm Lắp ráp Hỗn hợp (*Analysis Situs `asiAlgo_AAG`*, *BLM ArTube*, *Bystronic Tube CAM*):**
   - Trong các hệ CAM ống công nghiệp, phân loại ống từ STEP Assembly luôn đi theo kiến trúc thác nước đa tầng (*Cascade Triage*): lọc nhanh theo loại mặt giải tích (`Sphere == 0`, cặp mặt trụ đồng trục ngược chiều pháp tuyến vật liệu, tỷ lệ chiều dày `t/OD`, tỷ phần diện tích vỏ trụ+xuyến trên tổng diện tích khối `>= 60%`, độ mảnh `L/OD >= 1.5`), sau đó mới trích xuất chuỗi tâm (*Centerline Carrier*) và kiểm tra phần nhô bán kính (*Radial Envelope*) để tách riêng ống sạch với ống hàn dính tai/bích phụ (*Tube + Attached Tab*).
2. **Gom nhóm BOM Bất biến Vị trí & An toàn Đối xứng Gương (*Proper Rigid Congruence `SE(3)` vs. `O(3)`*):**
   - Các phương pháp phổ biến dựa thuần vào mô-men quán tính chính `(Volume, Area, I1, I2, I3)` mắc hai lỗi nghiêm trọng trong sản xuất ống:
     1. **Bẫy đối xứng gương (`Chirality Hazard`):** `(V, A, I1, I2, I3)` bất biến dưới cả phép phản xạ gương `O(3)` (`det(R) = -1`), sẽ gom nhầm ống uốn 3D bên Trái (`+C`) và bên Phải (`-C`) thành 1 mã phôi!
     2. **Suy biến trục quán tính & Lệch đường sinh Weldment:** Khi `I1 ≈ I2` (ống chữ L cân `Y1 == Y3`, ống chữ U) hoặc khi SOLIDWORKS đặt đường sinh `seam` mặt trụ ở góc pha khác nhau, hệ trục quán tính bị xoay nhiễu và tập đỉnh `TopoDS_Vertex` không trùng nhau.
   - Giải pháp chuẩn công nghiệp cho P21: kết hợp **`TopoDS_Shape.IsPartner()` (`det(Trsf) > 0`)** cho cụm `NAUO` với **Hệ quy chiếu nội tại từ chuỗi tâm `CarrierChain / DatumTerminals` (`det(R) = +1`, chỉ thử 2 chiều `A → B` và `B → A`)** cùng tập mẫu điểm chia đều theo chiều dài cung trên các cạnh cắt thực (bỏ qua cạnh `seam`), đạt độ chính xác `< 0.05 mm` và miễn nhiễm 100% suy biến.
3. **Hiển thị Ghost Context & Picking Xuyên Vỏ trên WPF `.NET Framework 4.8.1` (`Viewport3D` MILCore DX9):**
   - WPF `Viewport3D` không tự sắp xếp độ sâu từng tam giác bán trong suốt và `VisualTreeHelper.HitTest` luôn trả về mặt gần camera nhất bất kể độ mờ `Alpha`.
   - Do đó bắt buộc: (a) đặt nhóm `_ghostGroup` (`BackMaterial = null`) **sau cả `_contentGroup` và `_overlayGroup`** để không làm mất nét ống chính hay che khuất tâm xoay `_pivotIndicatorModel`; (b) trong bộ dò tia `LMB`, cho tia đi **xuyên hoàn toàn qua `_ghostNonTubeContextModel`** để người dùng luôn click được `Markers A/B`, các phân đoạn `Feed Y / Bend B` và các ống khác nằm sâu bên trong khung vỏ xe; (c) nén lưới `NonTube` bằng **Target-Budget Adaptive Vertex Clustering (`<= 35,000` tam giác)** để giữ nhẹ bộ nhớ cho cả tiến trình host `net481 x86` lẫn `x64`.
