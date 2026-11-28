# P21 — Thiết kế Kiến trúc Chi tiết & Kế hoạch Triển khai Hỗ trợ STEP Assembly Đa Chi Tiết từ SOLIDWORKS

**Date:** 2026-11-28  
**Status:** Proposed — Chờ Phê duyệt Trước Khi Viết Code Sản Xuất  
**Baseline Checkpoint:** Commit `4c53bfa` (`v1.0-p20`, `317/317` pass) + 6 tệp đang sửa cục bộ (`src/Tube.Wpf/*`, `tests/Tube.ClientChecks/WpfPanelChecks.cs` — `36/36` Wpf checks pass)  
**Báo cáo khảo sát thực nghiệm nền tảng:** [p21-step-assembly-empirical-survey.md](file:///c:/Users/brand/OneDrive/Documents/CODING/tube_works/docs/p21-step-assembly-empirical-survey.md)

---

## 1. Mục tiêu Kiến trúc & Bất biến An toàn

Mở rộng Tube Works ở mốc **P21** để nhập, phân loại siêu tốc, gom nhóm BOM chuẩn `SE(3)`, hiển thị ngữ cảnh lắp ráp mờ (*Ghost Context*), chọn xử lý từng ống và xuất hàng loạt (*Batch Unbend*) cho các cụm lắp ráp **STEP Assembly / Multi-Body Weldment** từ SOLIDWORKS, đồng thời bảo toàn tuyệt đối:

1. **Cách ly Native 100% trên `.NET Framework 4.8.1` (`x86` & `x64`):** `Tube.Contracts`, `Tube.Transport`, `Tube.Client`, `Tube.Wpf`, `Tube.Standalone`, `Tube.HostStub` giữ nguyên **`0` tham chiếu native/OCCT**. Mọi thao tác đọc STEP, tách solid, phân loại, gom BOM, duỗi ống và nén lưới Ghost đều chạy trong `Tube.Worker` (`.NET 10.0-windows`, `win-x64`) dưới khóa đơn luồng `CadSession.Run` (kết hợp `ParallelIntervalExecutor` thuần C# của P20).
2. **Tương thích Ngược 100% Luồng Đơn Chi tiết (`P00–P20` & `GateA`):** Giữ nguyên hành vi của [StepDocument.CheckInputProfile()](file:///c:/Users/brand/OneDrive/Documents/CODING/tube_works/src/Tube.Cad/StepDocument.cs#L71-L110) và [StepGateway.Import()](file:///c:/Users/brand/OneDrive/Documents/CODING/tube_works/src/Tube.Cad/StepGateway.cs#L25-L51) (5 bài test `GateA.*` giữ xanh 100%). Khi mở tệp STEP 1-part (`SolidCount == 1`), giao diện tự động ẩn Assembly Explorer và vận hành y hệt P18–P20.
3. **Hòa hợp Tuyệt đối với 6 Tệp Đang Sửa Cục Bộ:** Bảo toàn trọn vẹn tính năng chọn riêng ô `Feed Y` / `Bend B` (`YbcHighlightScope`) và click chọn phân đoạn `Y / B` trực tiếp trên 3D viewport ngay cả khi ống nằm lọt bên trong vỏ xe mờ của cụm lắp ráp.
4. **An toàn Hình học Công nghiệp (`<= 0.05 mm` & Chirality `det = +1`):** Không bao giờ tự bịa chiều dày thành `t` cho thanh vẽ đặc (`ID = 0`); không bao giờ gộp nhầm ống uốn đối xứng gương Trái/Phải (`det(R) = -1`) vào cùng một mã BOM.

---

## 2. Kiến trúc Tổng thể 6 Phân hệ P21

```mermaid
flowchart TD
    UI["Tube.Wpf / TubePanelViewModel (.NET 4.8.1, 0 Native Refs)"]
    IPC["Named Pipe IPC (InspectAssembly / PreviewDatum / UnbendExport / BatchUnbendAssembly)"]
    ASM_GW["AssemblyStepGateway + StepDocument.InspectAssemblyProfile (Dual-Mode: ABSR.items & NAUO/CDSR)"]
    CLASS["TubeClassifier (3-Stage Fast Triage + Warning Rescue + TShape Fast-Path)"]
    BOM["AssemblyBomGrouper (Intrinsic Carrier/Datum SE(3), det = +1)"]
    GHOST["PreviewMesher.BuildAssemblyContext (0.1mm Tubes + Adaptive <=35k Ghost Non-Tube)"]
    ASM_CACHE["AssemblySessionCache (World Solids + Manifest + Context Mesh)"]
    CAD_CACHE["CadInputSessionCache (Key: InputSha256 + SolidIndex, RawSourceShapeForAudit)"]
    UNBEND["Existing P06-P20 Unbend + Analytical YBC + 5-Stage ErrorBudgetLedger (<= 0.05 mm)"]

    UI <--> IPC
    IPC --> ASM_GW
    ASM_GW --> CLASS
    CLASS --> BOM
    ASM_GW --> GHOST
    BOM --> ASM_CACHE
    GHOST --> ASM_CACHE
    ASM_CACHE --> CAD_CACHE
    CAD_CACHE --> UNBEND
```

### 2.1. Phân hệ A — `StepDocument.InspectAssemblyProfile` & `AssemblyStepGateway` (`src/Tube.Cad`)

1. **Mở rộng Kiểm tra Profile cho Luồng Assembly (`InspectAssemblyProfile`):**
   - Hỗ trợ tiền tố Schema (`StartsWith`, không phân biệt hậu tố ASN.1 `{ 1 0 10303 ... }`):
     - `CONFIG_CONTROL_DESIGN` (AP203 Classic)
     - `AP203_CONFIGURATION_CONTROLLED_3D_DESIGN_OF_MECHANICAL_PARTS_AND_ASSEMBLIES_MIM_LF` (AP203e2)
     - `AUTOMOTIVE_DESIGN` (AP214 — mặc định của SOLIDWORKS `.SLDASM`)
     - `AP242_MANAGED_MODEL_BASED_3D_ENGINEERING_MIM_LF` (AP242)
   - Nâng giới hạn bản ghi `StepDocument.ParseFile(path, maxRecords)` cho luồng Assembly lên **`2,500,000` records** (dư tải gấp ~8 lần `mix_type.STEP` `318,681` records; luồng `Parse` mặc định giữ `500,000`).
   - **Giữ nguyên chốt chặn bảo mật External References:** Từ chối mọi tệp có `EXTERNAL_SOURCE`, `EXTERNAL_IDENTIFICATION_ASSIGNMENT`, `DOCUMENT_FILE`, `PRODUCT_DEFINITION_WITH_ASSOCIATED_DOCUMENTS`.
2. **Ghép Tên & Đường dẫn Cây Lắp ráp Chế độ Kép (`Dual-Mode Graph Matcher`):**
   - **Mode A — Multi-Body / Flattened Assembly (`NAUO == 0`, `MSB >= 1`):**
     - Duyệt đúng thứ tự mảng tham chiếu `items` (`vals[1].Items`) của từng `ADVANCED_BREP_SHAPE_REPRESENTATION` để lấy `(EntityId, RawStepName)` của từng `MANIFOLD_SOLID_BREP` (khớp 100% thứ tự `TopExp_Explorer(SOLID)` trên `tube_only.STEP` `19/19` và `mix_type.STEP` `147/147`).
     - Tách chuỗi đường dẫn SOLIDWORKS `SubAssy-idx/PartName-idx-solidK` thành `AssemblyPath`, `CleanPartName` (bỏ hậu tố `-solidK` và chỉ số lặp để hiển thị gọn), `InstanceTag` (fallback `Body_001..N` khi gặp `'NONE'`).
     - Hậu kiểm an toàn: đối chiếu `FaceCount` và tâm hộp bao sơ bộ giữa Part 21 và OCCT.
   - **Mode B — Hierarchical `.SLDASM` Assembly (`NAUO > 0`):**
     - Dựng đồ thị `PRODUCT_DEFINITION` → `NEXT_ASSEMBLY_USAGE_OCCURRENCE` (sắp xếp theo `#id` tăng dần trong từng node cha, khớp chính xác thứ tự mở rộng `TopoDS_Compound` của `STEPControl_Reader`), kết hợp nhân chuỗi biến đổi `AXIS2_PLACEMENT_3D` từ `ITEM_DEFINED_TRANSFORMATION` / `SHAPE_REPRESENTATION_RELATIONSHIP_WITH_TRANSFORMATION` để đối chứng với `TopoDS_Solid.Location()`.
     - **Khử trùng lặp `TShape` (`IsPartner` Fast-Path):** Các `TopoDS_Solid` có `IsPartner() == true` dùng chung dữ liệu nhận diện đặc trưng cơ sở và lưới tam giác cục bộ.
     - **Nướng tọa độ thế giới (`World-Space Baking`):** Khi trích xuất solid thứ `k` có `!solid.Location().IsIdentity()`, gọi `BRepBuilderAPI_Transform(solid.Located(new TopLoc_Location()), solid.Location().Transformation(), copyGeom: true)` để đảm bảo `location.IsIdentity() == true` trên toàn bộ mặt, cạnh và đỉnh.

---

### 2.2. Phân hệ B — Bộ Phân loại 3 Tầng Có Cứu hộ Cảnh báo (`TubeClassifier` trong `src/Tube.Cad`)

Phân loại mỗi solid thành 1 trong 6 trạng thái rõ ràng: `BentTube`, `StraightTube`, `SolidCoreTubeWarning`, `PartialBoreTubeWarning`, `TubeWithAttachedFeatureWarning`, hoặc `NonTube`.

1. **Tầng 1 — Tiền lọc B-Rep Siêu tốc (`< 20 ms` / 147 solids, dùng `BRepAdaptor_Surface(face, false)`):**
   - Loại ngay vào `NonTube` nếu `SphereCount > 0` (vòng bi SKF, khớp cầu) hoặc `ConeCount > 4` (đĩa răng côn, bulông ren).
   - Tìm cặp mặt trụ đồng trục `(R_out, R_in)` thỏa mãn:
     - Góc lệch trục `|Dir_out × Dir_in| <= sin(0.5°)` và khoảng cách tâm–trục `<= 0.05 mm`.
     - Tỷ số chiều dày thành ống: **`0.005 <= (R_out - R_in) / (2 * R_out) <= 0.22`**.
     - Tổng diện tích xấp xỉ của các mặt trụ thuộc cặp `(R_out, R_in)` chiếm **`>= 30%`** tổng diện tích khối (loại tức thì tấm sườn `laser tam than` và mâm đúc `mam/mam2` trước khi vào Tầng 2!).
   - Nếu không có cặp trụ rỗng thành mỏng, kiểm tra quy tắc chặt **`SolidCoreTubeWarning`**: `Sphere == 0`, `Cone == 0`, `2 * R_dom >= 8.0 mm`, `L_bbox / (2 * R_dom) >= 3.0`, diện tích `Cylinder + Torus` bán kính `R_dom` chiếm **`>= 75%`** tổng diện tích (hoặc `>= 55%` kèm mặt phẳng tai hàn cho `SolidCoreWithAttachedFeatureWarning` như `cang truoc` ở `mix_type[34]`), và `BSplineArea < 10%`.
2. **Tầng 2 — Nhận diện Carrier Nhẹ Không Chặn `ExactValid` (`LightweightFacts` + `RecognizeForTriage`, `~0.65 s` / 147 solids):**
   - Không chạy `BRepCheck_Analyzer(exact)` hay `BRepBndLib.AddOptimal`, và **hoãn `PcurveNormalizer` tới khi người dùng thực sự chọn ống** (*Lazy On-Demand Normalization*).
   - **Nhánh cứu hộ cảnh báo (`PartialBoreTubeWarning`):** Nếu ứng viên vượt Tầng 1 nhưng ném `CadException` ở Tầng 2 (`AmbiguousCarrier`, `BranchCarrier`, `FeatureInBend`, `FeatureTouchesInterface`) mà có diện tích `Cylinder + Torus` bán kính chủ đạo `>= 65%` và `L_bbox / OD >= 3.0` → giữ vào nhóm **`⚠ Warnings`** (bảo toàn 2 ống khung chính `42.2 960-1 & -2`, `0%` bỏ sót!).
3. **Tầng 3 — Hậu kiểm Hình học Công nghiệp (`Post-Carrier Discriminants`):**
   - Kiểm tra độ mảnh **`L_developed / OD >= 1.5`** và tỷ phần diện tích vỏ ống **`(Area_inner + Area_outer) / Area_total >= 0.60`**.
   - Kiểm tra độ nhô bán kính cực đại của mọi đỉnh khỏi vỏ ngoài `RadialExcess = max(r_vertex - OD/2)`:
     - Nếu `RadialExcess <= max(0.25 mm, 0.02 * OD)` → **`BentTube`** (`ArcCount >= 1`) hoặc **`StraightTube`** (`ArcCount == 0`).
     - Nếu `RadialExcess > max(0.25 mm, 0.02 * OD)` → **`TubeWithAttachedFeatureWarning`** (ống có tai hàn/bích cộng Boolean dính liền thân ống).

---

### 2.3. Phân hệ C — Gom nhóm BOM Chuẩn `SE(3)` Thuận Tay Phải (`AssemblyBomGrouper`, `det(R) = +1`)

1. **Nhánh nhanh `TShape` cho Mode B (`NAUO`):** Hai instance chia sẻ `IsPartner() == true` và `det(Trsf_A) * det(Trsf_B) > 0` được gom chung nhóm BOM tức thì `O(1)`. Nếu `det < 0` (chi tiết đối xứng gương *Mirror Component*), chuyển xuống Cấp 2.
2. **Cấp 1 — Khóa Băm Bất biến Hình học:**
   So khớp `(Category, BendCount, round(OD, 0.02), round(ID, 0.02), round(L_dev, 0.05))` kèm sai lệch tương đối `Volume <= 0.2%`, `SurfaceArea <= 0.2%`.
3. **Cấp 2 — Chồng khít Cứng Nội tại (`Intrinsic Carrier/Datum SE(3) Congruence, det(R) = +1`):**
   - Sử dụng trực tiếp `CarrierChain` và `DatumTerminals` (`EndA`, `EndB`) thay cho vector riêng quán tính (tránh hoàn toàn suy biến `I1 ≈ I2` ở ống chữ L/U cân và lệch đường sinh `seam` Weldment):
     - **Với `BentTube`:** Chỉ thử đúng **2 chiều duyệt `A → B` và `B → A`**, dựng hệ trục chuẩn trực thuận tay phải `R = [T, N, T × N]` (`det(R) = +1`, cấm tuyệt đối phản xạ `det = -1`) từ tiếp tuyến đoạn đầu và pháp tuyến mặt phẳng uốn đầu tiên; kiểm tra sai lệch tâm uốn và khoảng cách Hausdorff hai chiều trên tập mẫu điểm chia đều theo chiều dài cung của các cạnh cắt thực (`<= 0.05 mm`).
     - **Với `StraightTube`:** Thử 2 chiều trục `+Axis` và `-Axis` (`det(R) = +1`) kết hợp căn chỉnh góc xoay clocking `φ` quanh trục theo các điểm đặc trưng ngàm cắt 2 đầu (`<= 0.05 mm`).

---

### 2.4. Phân hệ D — Vá 3 Điểm Nghẽn Kernel trong `src/Tube.Cad`

1. **[StepRoundTripVerifier.cs:474](file:///c:/Users/brand/OneDrive/Documents/CODING/tube_works/src/Tube.Cad/StepRoundTripVerifier.cs#L474):** Bọc `NumericalPolicy.Create(...)` để chuyển `ArgumentOutOfRangeException` (`MaxToleranceMm > 0.00125 mm`) thành `CadException("QualityFailure", ...)`.
2. **[CylindricalNativeExact.cs:91-127](file:///c:/Users/brand/OneDrive/Documents/CODING/tube_works/src/Tube.Cad/CylindricalNativeExact.cs#L91-L127):** Sửa kiểm tra giao cắt seam để đo bước nhảy tham số `U` giữa **điểm cuối cạnh `i` và điểm đầu cạnh `i+1`** (kết hợp `loops.All(l => l.NonzeroConnectors == 0)`), xóa bỏ lỗi đếm nhầm đường cắt đi qua `U = π` trên vòng 2 cạnh (`tube_only[04, 06]` đạt `Adopt = 6/6`).
3. **[NormalizationReferenceVerifier.cs:115-172](file:///c:/Users/brand/OneDrive/Documents/CODING/tube_works/src/Tube.Cad/NormalizationReferenceVerifier.cs#L115-L172) & [ErrorBudgetLedger.cs:129-151](file:///c:/Users/brand/OneDrive/Documents/CODING/tube_works/src/Tube.Cad/ErrorBudgetLedger.cs#L129-L151):**
   - Bổ sung nhánh chứng nhận cho mặt `Geom_Plane` có `PcurveRebuilds == 0` với pcurve chiếu trực giao `Geom2d_Circle` / `Geom2d_Ellipse` trùng cơ sở (`SameBase` + `PlanarProjectionBounds.EdgeUpper`).
   - Khi `auditClosedReferences == true` và `PcurveRebuilds == 0` trên toàn bộ các mặt, đóng kín cận trên Stage 2 (`normalization-material`) bao hàm độ lệch curve-on-surface đã hiệu chỉnh (`processingFacts.MaxToleranceMm`), giúp **13/13 ống `tube_only.STEP` và 25/25 ống `mix_type.STEP`** đạt chứng nhận 5-stage `<= 0.05 mm`.

---

### 2.5. Phân hệ E — Cache Phiên Assembly, Nén Lưới Ghost Thích Ứng & Hợp đồng IPC

1. **`AssemblySessionCache` & Mở rộng Khóa `CadInputSessionCache` (Không Giả mạo `InputSha256`!):**
   - **Quy tắc bất biến:** Mọi trường `InputSha256` trên `JobRequest`, `JobResult` và `PreviewArtifact` **giữ nguyên 100% SHA-256 thực của tệp STEP trên đĩa** để vượt qua toàn bộ chốt kiểm tra toàn vẹn ở `JobCoordinator`, `StepRoundTripVerifier` và `PreviewArtifactLoader`.
   - `AssemblySessionCache` lưu tối đa `2` cụm Assembly theo `InputSha256`: giữ mảng `ExtractedWorldSolids` (đã bake `Location = Identity`), `AssemblyManifestDto`, và tệp `preview-assembly-context.json`.
   - [CadInputSessionCache.cs](file:///c:/Users/brand/OneDrive/Documents/CODING/tube_works/src/Tube.Cad/CadInputSessionCache.cs) đổi khóa tra cứu nội bộ thành `(InputSha256, SolidIndex ?? -1)`, nâng `maxEntries = 32`, và giữ bản sao `RawSourceShapeForAudit` (`BRepBuilderAPI_Copy` của solid gốc thứ `k`) trong RAM để `UpgradeToAudited` chuẩn hóa trực tiếp mà không bao giờ gọi `StepGateway.Import(fullInputPath)` trên tệp đa chi tiết.
2. **Nén Lưới Ghost Thích Ứng (`Target-Budget Adaptive Grid Clustering <= 35,000 tris`):**
   - Trong `PreviewMesher.BuildAssemblyContextPreview`:
     - Các solid là `BentTube` / `StraightTube` / `Warning` giữ nguyên lưới mịn `0.1 mm` (`42,016` tam giác trên `mix_type.STEP`).
     - Các solid `NonTube` (`491,379` tam giác gốc) được gom cụm đỉnh trên lưới ô vuông Rossignac–Borrel khởi tạo `cellMm = Math.Max(assemblyDiagonal / 160.0, 2.5)`; nếu tổng tam giác `NonTube` còn `> 35,000`, nhân `cellMm *= 1.6` và gom lặp trên tập đỉnh rút gọn (`< 8 ms`), **cam kết cứng `<= 35,000` tam giác Ghost** (`< 3.5 MiB` JSON) kèm mảng `TriangleSolidIndices` để loại trừ động ống đang chọn ngay trên client.
3. **Mở rộng Hợp đồng IPC (`Tube.Contracts` & `Tube.Worker` — Tương thích Ngược 100%):**
   - `JobRequest`: bổ sung `int? AssemblySolidIndex = null`, `int[] BatchSolidIndices = null`, `bool ForceTubeOverride = false`; `ProcessingMode` hỗ trợ thêm `"InspectAssembly"` và `"BatchUnbendAssembly"`. *(Mẹo tối ưu hóa 1-part: nếu gọi `"InspectAssembly"` trên tệp STEP chỉ có đúng `1` solid hợp lệ, Worker tự động trả kèm luôn kết quả `PreviewDatum` trong cùng 1 lượt để không tốn 2 vòng IPC!).*
   - `JobStatus`: bổ sung `int? BatchCompletedCount`, `int? BatchTotalCount`, `string CurrentBatchItemName`.
   - `JobResult`: bổ sung `AssemblyManifestDto AssemblyManifest`, `string AssemblyContextPreviewPath`, `BatchUnbendItemResultDto[] BatchResults`, `string BatchSummaryCsvPath`, `int? AssemblySolidIndex`.
   - `WorkerOptions.MaxJobsPerSession`: mặc định giữ nguyên **`64`** (bảo toàn 100% bài test `Recovery.ClientRapidCancelSupersedeAndSessionRollover` tại [RecoveryClientChecks.cs:388](file:///c:/Users/brand/OneDrive/Documents/CODING/tube_works/tests/Tube.ClientChecks/RecoveryClientChecks.cs#L388)); riêng `TubeHostEnvironment` truyền `--max-jobs 512` cho ứng dụng Workstation, kết hợp chạy trọn gói `BatchUnbendAssembly` trong **1 Job hợp nhất duy nhất**.

---

### 2.6. Phân hệ F — Thiết kế UX/UI `Tube.Wpf` (`.NET Framework 4.8.1`) & Tương tác 3D Xuyên Ghost

```mermaid
flowchart LR
    subgraph SceneGraph["MeshPresenter._sceneGroup.Children (MILCore Z-Buffer Order)"]
        direction LR
        L["1. Studio 3-Point Lights"] --> C["2. _contentGroup (Opaque Active Tube: Base + Feed Y + Bend B + Wireframe + Triad + Markers A/B)"]
        C --> O["3. _overlayGroup (Opaque _pivotIndicatorModel)"]
        O --> G["4. _ghostGroup (Translucent, BackMaterial=null: _ghostSelectableTubes + _ghostNonTubeContext)"]
    end
```

1. **Chế độ Tự động Thích ứng (`IsAssemblyMode = AssemblyManifest?.TotalSolidCount > 1`):**
   - `IsAssemblyMode == false`: Card `1B` ẩn hoàn toàn (`Visibility.Collapsed`), tiêu đề và bố cục giữ nguyên 100% như hiện tại (`36/36 WpfPanelChecks` pass không cần sửa test cũ).
   - `IsAssemblyMode == true`: Hiển thị Card **`1B. ASSEMBLY EXPLORER & TUBE BOM`** ngay dưới Card `1. INPUT STEP`:
     - Dòng tóm tắt: `25 Hollow Tubes (13 BOM) • 6 Warnings • 116 Non-Tube`.
     - Thanh chọn chế độ lọc (Segmented Radio Pills): `BOM (13)` | `All Tubes (25)` | `⚠ Warn (6)` | `Non-Tube (116)` + ô tìm kiếm nhanh theo tên Part hoặc `OD`.
     - Danh sách cuộn ảo hóa (`VirtualizingStackPanel`, chiều cao gọn `185 px`): hiển thị `[Icon Ống uốn / Ống thẳng / ⚠]`, `CleanPartName` (tooltip hiện đầy đủ đường dẫn `AssemblyPath`), `OD×t`, `Bends`, `L (mm)`, badge `Qty ×N`, và trạng thái (`•` / `✓`).
     - Menu ngữ cảnh chuột phải trên dòng `Warning` / `Non-Tube`: **`Force Inspect as Tube (Relaxed Wall Threshold)`** để hỗ trợ trường hợp đặc biệt người dùng muốn ép duỗi ống thành siêu dày (`t/OD <= 0.45`).
     - Thanh hành động Batch dưới đáy Card `1B`: ComboBox nhỏ `All BOM (13)` / `Bent Only (3)` + nút **`▶ Batch Unbend...`** (hiển thị thanh tiến trình ngay trong Card 3 `Batching 4/13: ong_swingarm 1...`, nút `Cancel` dùng chung cơ chế hủy tức thời, xuất `<CleanPartName>_Qty<N>_straight_<End>_deg<Offset>.step` + `.CalYBC.json` + `.csv` + bảng tổng hợp `Assembly_CutList_BOM.csv`).
2. **Đồng bộ Trạng thái Theo Khóa Bốn Thành Phần trong `TubePanelViewModel`:**
   - Mọi chốt kiểm tra tái sử dụng/xuất dữ liệu tại [TubePanelViewModel.cs:846,899,983](file:///c:/Users/brand/OneDrive/Documents/CODING/tube_works/src/Tube.Wpf/TubePanelViewModel.cs#L846) mở rộng thành bộ khóa `(InputSha256, SelectedAssemblySolidIndex, StartEndId, AngularOffsetDegrees)`, ngăn chặn tuyệt đối lỗi hiển thị hoặc xuất nhầm dữ liệu của ống trước đó khi chuyển ống trong cùng một tệp STEP.
3. **Thứ tự Z-Buffer & Bộ Dò Tia Ưu tiên (`Priority Raycast`) trong [MeshPresenter.cs](file:///c:/Users/brand/OneDrive/Documents/CODING/tube_works/src/Tube.Wpf/MeshPresenter.cs):**
   - Đặt `_ghostGroup` **sau cả `_contentGroup` và `_overlayGroup`** với `BackMaterial = null` để: (a) ống đang chọn và phân đoạn màu `Feed Y` (`#0284C7`) / `Bend B` (`#EA580C`) luôn sắc nét 100%; (b) viên kim cương tâm xoay `_pivotIndicatorModel` không bao giờ bị lớp vỏ mờ che khuất.
   - Tách `_ghostGroup` thành `_ghostSelectableTubesModel` (các ống khác trong cụm, loại trừ động `owner == activeSolidIndex` ngay trên RAM mà không cần tải lại JSON) và `_ghostNonTubeContextModel` (chi tiết máy/vỏ xe phụ).
   - **Quy tắc `TryRaycastScene` mới:**
     - **Khi click `LMB`:** Bỏ qua 100% `_ghostNonTubeContextModel` (tia chuột đi xuyên qua tấm vỏ xe/lốp xe mờ!), xét độ ưu tiên: `(1) Markers A/B của ống đang chọn` → `(2) Các mặt đoạn Y / B của ống đang chọn` → `(3) _ghostSelectableTubesModel` (phát sự kiện `AssemblyTubeSelected(solidIndex)` để chuyển sang ống được click ngay trên màn hình 3D!).
     - **Khi xoay `MMB` / lăn `Wheel`:** Ưu tiên bắt tâm xoay vào ống đang chọn hoặc các ống rỗng trước; chỉ fallback sang `_ghostNonTubeContextModel` nếu tia chuột đi vào khoảng trống không có ống.
   - Thanh công cụ phía trên Viewport trái bổ sung CheckBox **`Ghost Context`** (bật mặc định khi `IsAssemblyMode`) và nút **`Fit Tube` / `Fit Assembly`**.

---

## 3. Bảng So sánh Trade-Off Giữa Các Phương Án Kỹ Thuật

| Hạng mục Thiết kế | Phương án A (Khuyến nghị) | Phương án B (Thay thế) | Lý do Kỹ thuật Chọn Phương án A |
|---|---|---|---|
| **1. Phạm vi Schema STEP** | Tách `AssemblyStepGateway` nhận cả Multi-Body (`0 NAUO`) & `.SLDASM` (`NAUO`) trên **AP203 / AP203e2 / AP214 / AP242**; giữ `StepGateway.Import` khóa chặt 1-part AP203 | Chỉ nhận Multi-Body `CONFIG_CONTROL_DESIGN`, từ chối AP214/AP242 | SOLIDWORKS mặc định xuất `.SLDASM` ở `AP214 ("AUTOMOTIVE_DESIGN { ... }")`; tách cổng riêng vừa thực dụng cho kỹ sư SOLIDWORKS vừa giữ xanh 100% 5 test `GateA.*`. |
| **2. Chiến lược Phân loại & Pcurve** | Tầng 1 lọc diện tích trụ + `Cone<=4` (`< 20 ms`) → Tầng 2 `LightweightFacts` (`~0.65 s`) + Cứu hộ `Warning` → **Lazy `PcurveNormalizer`** khi chọn ống | Chạy `SolidInspector` + `PcurveNormalizer` ngay lúc mở Assembly | Giảm thời gian phân loại `mix_type.STEP` từ **`238.9 s`** xuống **`~0.65 s`** (nhanh hơn `> 350×`) và không bỏ sót ống `42.2 960`. |
| **3. Gom nhóm BOM `SE(3)`** | `TShape` fast-path (Mode B) + **Hệ trục nội tại `CarrierChain / DatumTerminals` (`det = +1`)** & mẫu điểm cạnh cắt | Hệ trục quán tính chính `(e1, e2, e3)` + tập đỉnh B-Rep | Không suy biến khi `I1 ≈ I2` (ống chữ L/U cân) hay lệch đường sinh `seam` Weldment; chống tuyệt đối lỗi gộp nhầm ống đối xứng gương Trái/Phải (`det = -1`). |
| **4. Xử lý Ống Đặc Thiếu Lỗ (`ID = 0`)** | Đưa vào nhóm cảnh báo riêng **`⚠ Warnings`** (hiển thị rõ lý do, khóa nút Unbend rỗng) | Tự giả định chiều dày mặc định (ví dụ `t = 2.0 mm`) | Tuân thủ nghiêm ngặt an toàn miền công nghiệp: tự bịa chiều dày `t` sẽ làm sai biên dạng cắt ngàm mặt trong và sai bù giãn dài uốn ống! |
| **5. Ghost Mesh & Raycast 3D** | **Adaptive Clustering `<= 35,000` tris**; đặt `_ghostGroup` sau `_overlayGroup`; tia `LMB` xuyên qua `_ghostNonTubeContext` | Ô cố định `<= 3.5 mm` (`187.5k` tris) đặt chung trong `_contentGroup` | Giữ JSON `< 3.5 MiB` an toàn cho `net481 x86`, không che `_pivotIndicatorModel`, bảo toàn 100% click `Markers A/B` & `Feed Y / Bend B` xuyên qua vỏ xe. |
| **6. Thực thi `Batch Unbend` IPC** | **1 Job hợp nhất `BatchUnbendAssembly`** có báo tiến độ trên `JobStatus` + `MaxJobsPerSession` cấu hình được | Vòng lặp UI bắn rời rạc `N` job `UnbendExport` | Không chạm trần `64` jobs/session gây kill worker (mất `52 s` nạp lại STEP!) trong khi vẫn giữ mặc định `64` cho test `RecoveryClientChecks`. |

---

## 4. Năm Quyết định Thiết kế Cần Duyệt Trước Khi Bắt đầu Viết Code

1. **[Q1 — Schema & Trần Bản ghi STEP Assembly]:** Duyệt cho phép luồng Assembly mới nhận cả **Multi-Body (`0 NAUO`) và `.SLDASM` (`NAUO`)** trên **AP203 / AP203e2 / AP214 / AP242** (vẫn chặn cứng External File References) và nâng giới hạn bản ghi `StepDocument` của luồng Assembly lên **`2,500,000` records**?
2. **[Q2 — Bộ Ngưỡng Phân loại, Nhóm `⚠ Warnings` & Override Thủ công]:** Duyệt bộ ngưỡng mặc định (`0.005 <= t/OD <= 0.22`, `L/OD >= 1.5`, `SkinArea >= 60%`, `RadialExcess <= max(0.25 mm, 2% OD)`), xếp các thanh vẽ đặc (`26.7 1660`, `cang truoc`, `can_sau`), ống khoét hốc cục bộ (`42.2 960`) và ống dính tai hàn vào tab **`⚠ Warnings`** (không tự bịa chiều dày `t`), kèm menu chuột phải **"Force Inspect as Tube"**? *(Đồng thời xác nhận: 4 thanh đặc trong file mẫu chỉ là sơ suất quên bật Thin Feature trong SOLIDWORKS chứ xưởng chưa yêu cầu tính lịch uốn cho cây tròn đặc `ID = 0`, đúng không?)*
3. **[Q3 — Vá 3 Điểm Nghẽn Nhỏ trong Kernel `src/Tube.Cad`]:** Duyệt áp dụng 3 bản vá đã khoanh vùng chính xác (`StepRoundTripVerifier` guard `MaxTol > 0.00125`, `CylindricalNativeExact` sửa đếm nhầm đường cắt qua `U = π` cho `tube_only[04, 06]`, và đóng kín Stage 2 `ErrorBudgetLedger` cho mặt phẳng chiếu `Geom2d_Circle` + trường hợp `PcurveRebuilds == 0`) để toàn bộ `13/13` ống `tube_only.STEP` và `25/25` ống `mix_type.STEP` đạt `100%` Face Adoption và `ComposedErrorUpperBoundMm <= 0.05 mm`?
4. **[Q4 — Quy ước Xuất `Batch Unbend`]:** Duyệt xuất mỗi đại diện nhóm BOM duy nhất (mặc định cả `BentTube` và `StraightTube` chuẩn hóa về trục `+Z`, có bộ lọc chọn *All Hollow Tubes* hoặc *Bent Tubes Only*) ra bộ tệp `<CleanPartName>_Qty<N>_straight_<End>_deg<Offset>.step` + `.CalYBC.json` + `.csv`, kèm bảng tổng hợp `Assembly_CutList_BOM.csv`?
5. **[Q5 — Thời gian Mở Lạnh Tệp Nặng `~30 MiB` (`~52 giây` 1 lần đầu/phiên) vs. Tùy chọn Lọc Sớm Vòng Bi]:** Trên `mix_type.STEP` (`30.5 MiB`), riêng 12 vòng bi cầu SKF chiếm `48.8%` dung lượng tệp khiến hàm C++ `StepReader.ReadFromFile` mất `~52 s` ở lần mở đầu tiên (mọi thao tác chọn ống sau đó chỉ mất `~0.25 – 0.40 s` nhờ `AssemblySessionCache`). Mức `~52 s` mở lần đầu có thông báo trạng thái đã chấp nhận được cho P21 chưa, hay bạn muốn bổ sung thêm CheckBox tùy chọn **"Fast Import (Skip Spherical Bearings)"** cắt bỏ các khối chứa `SPHERICAL_SURFACE` ở tầng Part 21 trước khi nạp OCCT (giảm ~50% thời gian mở lạnh, đổi lại không vẽ vòng bi trong lớp nền Ghost)?

---

## 5. Kế hoạch Triển khai Chi tiết 5 Task TDD (`P21.1 – P21.5`)

> **Lưu ý vận hành:** Chỉ bắt đầu thực thi sau khi bạn phê duyệt các quyết định ở Mục 4. Giữ nguyên và tích hợp sạch lên trên 6 tệp đang sửa cục bộ trong working tree.

### Task P21.1 — Vá 3 Điểm Nghẽn Kernel & Đồ thị `StepDocument.InspectAssemblyProfile` (`src/Tube.Cad`)
- **Tệp tạo mới / cập nhật:**
  - Cập nhật [StepDocument.cs](file:///c:/Users/brand/OneDrive/Documents/CODING/tube_works/src/Tube.Cad/StepDocument.cs): thêm `StepAssemblyProfile`, `StepSolidNode`, `InspectAssemblyProfile(maxRecords: 2_500_000)` hỗ trợ tiền tố Schema AP203/e2/214/242, trích xuất thứ tự `ABSR.items` (Mode A) và đồ thị DFS `PRODUCT_DEFINITION / NAUO / CDSR / ITEM_DEFINED_TRANSFORMATION` (Mode B); giữ nguyên 100% `CheckInputProfile()`.
  - Cập nhật [StepRoundTripVerifier.cs](file:///c:/Users/brand/OneDrive/Documents/CODING/tube_works/src/Tube.Cad/StepRoundTripVerifier.cs), [CylindricalNativeExact.cs](file:///c:/Users/brand/OneDrive/Documents/CODING/tube_works/src/Tube.Cad/CylindricalNativeExact.cs), [NormalizationReferenceVerifier.cs](file:///c:/Users/brand/OneDrive/Documents/CODING/tube_works/src/Tube.Cad/NormalizationReferenceVerifier.cs), [ErrorBudgetLedger.cs](file:///c:/Users/brand/OneDrive/Documents/CODING/tube_works/src/Tube.Cad/ErrorBudgetLedger.cs).
- **Kiểm thử TDD (`tests/Tube.Checks`):**
  - Xác nhận 5 bài test `GateA.*` cũ vẫn pass 100%.
  - Test mới kiểm chứng `tube_only[04, 06]` đạt `Adopt = 6/6` và `tube_only[07, 13, 17]` đạt `Stage 1–5 <= 0.05 mm` khi bật `AuditClosedReferences = true`.

### Task P21.2 — `AssemblyStepGateway`, `TubeClassifier`, `AssemblyBomGrouper` & Session Cache (`src/Tube.Cad`)
- **Tệp tạo mới / cập nhật:**
  - Tạo mới `src/Tube.Cad/AssemblyStepGateway.cs`, `src/Tube.Cad/TubeClassifier.cs`, `src/Tube.Cad/AssemblyBomGrouper.cs`, `src/Tube.Cad/AssemblySessionCache.cs`.
  - Cập nhật [CarrierRecognizer.cs](file:///c:/Users/brand/OneDrive/Documents/CODING/tube_works/src/Tube.Cad/CarrierRecognizer.cs) (thêm nhánh nội bộ `RecognizeForTriage` không chặn `ExactValid`) và [CadInputSessionCache.cs](file:///c:/Users/brand/OneDrive/Documents/CODING/tube_works/src/Tube.Cad/CadInputSessionCache.cs) (khóa phức hợp `(InputSha256, SolidIndex)`, `maxEntries = 32`, giữ `RawSourceShapeForAudit` trong RAM).
- **Kiểm thử TDD (`tests/Tube.Checks`):**
  - Kiểm chứng phân loại trên `tube_only.STEP` (`4 Bent + 9 Straight + 6 Warnings + 0 NonTube`, `10 BOM`) và `mix_type.STEP` (`4 Bent + 21 Straight + 6 Warnings + 116 NonTube`, `13 BOM`, `0` False Positive).
  - Kiểm chứng fixture `AP214 NAUO` 2 cấp (`IsPartner` fast-path + nướng `Location = Identity`) và test chống gộp nhầm 2 ống uốn đối xứng gương Trái/Phải (`det(R) = -1` → bắt buộc tách thành 2 mã BOM!).

### Task P21.3 — Nén Lưới Ghost Thích Ứng (`<= 35k` tris) & Hợp đồng IPC (`Tube.Contracts`, `Tube.Client`, `Tube.Worker`)
- **Tệp tạo mới / cập nhật:**
  - Cập nhật `src/Tube.Contracts/` (`JobRequest`, `JobStatus`, `JobResult`, thêm `AssemblyManifestDto.cs`, `BatchUnbendResultDto.cs`, mở rộng `PreviewArtifact` với `TriangleSolidIndices`).
  - Cập nhật `src/Tube.Cad/PreviewMesher.cs` (`BuildAssemblyContextPreview` với Adaptive Grid Clustering cam kết `<= 35,000` tam giác `NonTube`).
  - Cập nhật `src/Tube.Worker/WorkerOptions.cs`, `src/Tube.Worker/JobCoordinator.cs` (`InspectAssembly`, `BatchUnbendAssembly` 1-job có tiến độ và hủy giữa chừng, truyền `AssemblySolidIndex` xuống `PreviewDatum` / `UnbendExport`) và `src/Tube.Client/TubeHostEnvironment.cs` (`--max-jobs 512`).
- **Kiểm thử TDD (`tests/Tube.Checks` & `tests/Tube.ClientChecks`):**
  - Kiểm chứng kích thước lưới Ghost `mix_type.STEP` `<= 35,000` tam giác `NonTube`; kiểm chứng `BatchUnbendAssembly` xuất đủ tệp + CSV tổng hợp trong 1 job và hủy giữa chừng sạch sẽ; xác nhận `RecoveryClientChecks` vẫn pass 100% với mặc định `64`.

### Task P21.4 — Giao diện `Tube.Wpf` (`net481`) Assembly Explorer, `_ghostGroup` Priority Raycast & Batch Unbend
- **Tệp tạo mới / cập nhật (tích hợp bảo toàn 6 tệp đang sửa cục bộ):**
  - Tạo mới `src/Tube.Wpf/AssemblyItemViewItem.cs`.
  - Cập nhật [MeshPresenter.cs](file:///c:/Users/brand/OneDrive/Documents/CODING/tube_works/src/Tube.Wpf/MeshPresenter.cs): thêm `_ghostGroup` sau `_overlayGroup`, tách `_ghostSelectableTubesModel` / `_ghostNonTubeContextModel` (`BackMaterial = null`), loại trừ động `activeSolidIndex`, và `Priority Raycast` xuyên `_ghostNonTubeContextModel` để bảo vệ `Markers A/B` + `Feed Y / Bend B` picking.
  - Cập nhật [TubePanelViewModel.cs](file:///c:/Users/brand/OneDrive/Documents/CODING/tube_works/src/Tube.Wpf/TubePanelViewModel.cs), [TubePanel.xaml](file:///c:/Users/brand/OneDrive/Documents/CODING/tube_works/src/Tube.Wpf/TubePanel.xaml), [TubePanel.xaml.cs](file:///c:/Users/brand/OneDrive/Documents/CODING/tube_works/src/Tube.Wpf/TubePanel.xaml.cs).
- **Kiểm thử TDD (`tests/Tube.ClientChecks/WpfPanelChecks.cs`):**
  - Giữ xanh toàn bộ `36/36` bài kiểm thử WPF hiện hữu (bao gồm các test chọn riêng `Feed Y / Bend B`).
  - Thêm bộ test STA mới: ẩn Card `1B` ở chế độ 1-part; hiển thị Card `1B` + lọc tab + đổi ống vô hiệu hóa đúng gói Export cũ theo `AssemblySolidIndex`; click `LMB` xuyên qua `_ghostNonTubeContextModel` trúng `Marker B` và trúng đoạn `Bend B1` của ống bên trong; click `LMB` lên `_ghostSelectableTubesModel` chuyển sang ống mới; tiến trình & hủy `BatchUnbend`.

### Task P21.5 — Kiểm thử Tích hợp Đa Runtime, Benchmark & Đóng gói Release
- Chạy đầy đủ cổng nghiệm thu dự án:
  1. `powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Build.ps1 -Configuration Release` (`0 errors, 0 warnings` trên cả `net10.0-windows` và `net481 x86/x64`).
  2. `powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Check.ps1 -Suite All -Configuration Release` (`100% pass, Exit 0`, kiểm chứng `0 native refs` trên mọi assembly `net481`).
  3. `powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Package.ps1 -Configuration Release` và cập nhật `PROJECT_STATUS.md` / `docs/PROJECT_STATUS.md`.
