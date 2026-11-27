# Kiểm tra cặp STEP SOLIDWORKS: original và cut

Ngày: 2026-11-15. Phạm vi: đọc dữ liệu, đối chiếu geometry/topology declarations và suy ra carrier analytic. **Chưa chạy CAD kernel để chứng nhận solid validity, chưa duỗi hoặc export STEP.**

## 1. File nguồn và integrity

| File | Dung lượng | SHA-256 |
|---|---:|---|
| [3dtube_ori.STEP](3dtube_ori.STEP) | 72.318 bytes | `21f34cd663cef0e549a0cbe5e5fdb57c7c0fb53e2099a14d5eb87b0d09df14d8` |
| [3dtube_cut.STEP](3dtube_cut.STEP) | 294.480 bytes | `eb2ceb68caf7431c8e9fd22c66e2d80263338dc832749446cf4a5f1a850ad882` |

Không thay đổi file gốc. Kết quả đo, entity references và so sánh lưu tại [inspection.json](sample-step-inspection/inspection.json), [carrier-analysis.json](sample-step-inspection/carrier-analysis.json).

## 2. Header và đơn vị thực tế

Cả hai file:

- `FILE_SCHEMA = CONFIG_CONTROL_DESIGN`: AP203 classic.
- `originating_system = SolidWorks 2025`, `preprocessor_version = SwSTEP 2.0`.
- `APPLICATION_PROTOCOL_DEFINITION` ghi `config_control_design`, năm `1994`.
- `FILE_DESCRIPTION` ghi implementation level **`'1'`**, không phải `'2;1'`. Importer phải chấp nhận dạng legacy hợp lệ phù hợp translator; không dùng một giá trị header duy nhất làm bộ lọc.
- Representation context dùng `SI_UNIT(.MILLI.,.METRE.)`, plane angle radian và solid angle steradian.
- `UNCERTAINTY_MEASURE_WITH_UNIT` là khoảng **0,00001 mm**. Đây là uncertainty khai báo trong file, không phải kết quả đo độ chính xác unbend hoặc dung sai chế tạo.
- Mỗi file khai báo một `ADVANCED_BREP_SHAPE_REPRESENTATION`, một `MANIFOLD_SOLID_BREP` và một `CLOSED_SHELL`.

Tên solid là `Sweep-Thin1` ở original và `Cut-Extrude5` ở cut. Đây là label trong STEP, không phải toàn bộ feature history có thể replay.

## 3. So sánh cấu trúc

| Thành phần | Original | Cut |
|---|---:|---:|
| Entity instances | 981 | 2.917 |
| Advanced faces | 30 | 49 |
| Edge curves | 72 | 138 |
| Vertex points | 44 | 84 |
| Cylinder surfaces | 16 | 24 |
| Torus surfaces | 12 | 12 |
| Plane surfaces | 2 | 8 |
| B-spline surfaces, gồm rational | 0 | 5 |
| B-spline curves, gồm rational | 0 | 36 |

Trong cut, 5 B-spline surfaces gồm 4 rational B-spline và 1 non-rational B-spline. Đây là dữ liệu STEP thực tế, không phải suy đoán về export setting. Không được coi mọi B-spline surface là unsupported carrier: chúng có thể là mặt cắt cần mang nguyên đi theo đoạn thẳng.

Kiểm tra đồ thị tham chiếu có giới hạn:

- Không có unresolved entity reference trong hai DATA graphs đã đọc.
- Original có 72/72 cạnh được sử dụng hai lần trong face boundaries; cut có 138/138.
- Tất cả edge loops kiểm tra được đều khép theo chuỗi vertex references có hướng.
- Face adjacency có một connected component: 30 faces ở original, 49 faces ở cut.

Những kết quả này phù hợp với khai báo closed solid, nhưng **không thay cho kiểm tra hình học** về self-intersection, độ lệch curve/surface, normals/orientation, sewing gaps hay kernel validity. Utility không thực hiện đầy đủ EXPRESS WHERE/global rules.

## 4. Carrier và kích thước suy ra từ file gốc

Nhóm các support surfaces theo cùng axis/center, không dùng “một face = một segment”:

- **OD = 34 mm; ID = 32 mm; wall thickness = 1 mm.** Các bán kính thân chính là 17 và 16 mm, trong sai số số học STEP.
- 4 straight carrier groups, mỗi group có hai inner và hai outer cylinder faces.
- 3 bend carrier groups, mỗi group có hai inner và hai outer torus faces.
- Hai bend đầu cùng mặt phẳng XY; bend cuối chuyển sang mặt phẳng khác.

Chọn chiều đi từ đầu gần `(0,0,0)` của original. Kích thước là suy ra từ support geometry, boundary vertices, adjacency và tangency; không phải đọc lại sketch dimensions SOLIDWORKS.

| Thứ tự | Loại | Chiều dài / CLR (mm) | Góc bend | Chiều dài khai triển (mm) |
|---|---|---:|---:|---:|
| S1 | Straight | 255,024159 | — | 255,024159 |
| B1 | Arc | CLR 100 | 48,432466° | 84,530600 |
| S2 | Straight | 249,993029 | — | 249,993029 |
| B2 | Arc | CLR 150 | 70,000000° | 183,259571 |
| S3 | Straight | 346,895207 | — | 346,895207 |
| B3 | Arc | CLR 150 | 89,259448° | 233,680689 |
| S4 | Straight | 151,926338 | — | 151,926338 |
| **Tổng** | | | | **1.505,309593** |

Arc length dùng `CLR × angle_radians`. Chiều arc được chọn bằng tangent trước bend và kiểm tra radial/plane residual; vertex angular positions của torus trims nằm trong sweep đã chọn. Có kiểm tra tiếp tuyến vào/ra để tránh dùng chỉ `acos` rồi chọn nhầm phía arc.

**1.505,309593 mm là chiều dài centerline lý tưởng của original.** Không tự coi đây là chiều dài axial envelope của cut sau duỗi hoặc chiều dài phôi đã bù vật liệu. Các end cuts đã thay đổi hình học đầu/cuối.

## 5. Bends có bị cut thay đổi không?

So sánh recursive fingerprints, thay entity IDs bằng dependencies và làm tròn số tới 8 chữ số sau dấu thập phân:

- Cả **12/12 torus support surfaces** của cut khớp original.
- Cả **12/12 torus advanced faces**, bao gồm dependencies của bounds, edge curves và vertices, khớp original theo phép so sánh này.
- 16 cylinder support surfaces của thân ống vẫn có trong cut; trims của các đoạn thẳng thay đổi.
- 8 cylinder surfaces bổ sung thuộc cut geometry: hai support radii mới khoảng **7,758929907 mm** và **25 mm**; cần phân biệt với carrier radii 16/17 mm.

Đây là bằng chứng trực tiếp trong cặp file này rằng các bend faces không bị thay đổi bởi cut ở độ phân giải đối chiếu đã dùng. Không suy thành cam kết rằng mọi STEP có cùng số torus faces đều không có cut trong bend.

## 6. Các vùng cut nối vào đoạn nào?

Sau khi phân loại 28 carrier faces trong cut, 21 faces còn lại tạo 7 connected face patches. Mỗi patch chỉ nối với carrier của **một đoạn thẳng**, không patch nào nối vào bend. Các patch gồm:

| Đoạn | Các support surfaces trong patch |
|---|---|
| S1 | Cylinder R25 tại đầu và nhóm planar cut faces |
| S2 | Hai nhóm rational B-spline cut faces |
| S3 | Hai nhóm cylinder/plane cut faces, có cùng support cylinders R≈7,75893 |
| S4 | Một B-spline face tại đầu cuối |

**7 patches không đồng nghĩa 7 lệnh cut hoặc 7 feature.** Một cut xuyên hai thành có thể tạo các patch tách rời. Lần kiểm tra này không cố suy lại native feature tree.

`carrier-analysis.json` lưu các khoảng station đo từ boundary vertices để định vị vùng cut. Các khoảng đó **chưa phải global extrema của đường cong/mặt cắt**; không dùng chúng làm khoảng cách an toàn tới bend trong sản phẩm nếu chưa kiểm tra extrema/intersection bằng kernel.

## 7. Hình minh họa từ dữ liệu edge

![Original và cut dưới dạng sampled edge wireframe](sample-step-inspection/original-vs-cut-wireframe.png)

Ảnh lấy mẫu line, circle và B-spline edge curves trực tiếp từ STEP; hai panel cùng phép chiếu và tỉ lệ. Xanh là centerline suy ra; cam là cạnh thuộc các cut/end faces. Không phải screenshot SOLIDWORKS hoặc shaded CAD rendering.

Cả 72 original edges và 138 cut edges đều được lấy mẫu; không có endpoint mismatch vượt 0,0001 mm giữa đầu/cuối support-curve samples và vertex coordinates. Đây là sanity check của minh họa, không phải sai số solid hoặc kết quả unbend. Xem [render-checks.json](sample-step-inspection/render-checks.json).

## 8. Hệ quả cụ thể cho design spec

1. **Giữ hướng OCCT B-rep + rigid transform của nguyên đoạn thẳng.** Mẫu này hỗ trợ trực tiếp giả thiết feature-free bends; không cần tái dựng mọi cut theo tên hoặc hình phẳng.
2. Nhận dạng carrier phải nhóm split faces và phân biệt **cylinder thân ống với cylinder mặt cắt**. Mẫu đã có R16/17 và các cylinder cuts R7,75893/R25.
3. Phải hỗ trợ **B-spline cut faces từ MVP**. Có thể giới hạn recognition của carrier vào cylinder/torus analytic ở giai đoạn đầu, nhưng không loại B-spline khỏi B-rep được chuyển cứng.
4. Không coi tên `Cut-Extrude5` là thông tin đủ để dựng lại cut hoặc bend history.
5. Importer cần nhận `FILE_DESCRIPTION` legacy `'1'` của SOLIDWORKS 2025 và đọc đúng unit context.
6. Chọn chính sách **datum và stock reference khi đầu đã bị notch/cut**. Original có hai mặt đầu phẳng, cut đã thay chúng. Khi chỉ có cut file, hình học còn lại không xác định duy nhất phần vật liệu đầu/cuối đã xóa. Có thể chọn quy ước output dựa trên cut envelope hoặc metadata/reference stock; không tự khẳng định khôi phục đúng original end planes.
7. Cặp original/cut là **dữ liệu đối chiếu cho PoC**, không trở thành yêu cầu sản phẩm luôn cần hai file. Engine mục tiêu vẫn xử lý một cut STEP; original giúp kiểm tra centerline và tính đúng đắn.

## 9. Chưa kiểm chứng và bước tiếp theo

Môi trường hiện có Python 3.15 và môi trường phân tích Python 3.13/Pillow/NumPy; chưa tìm thấy OCP, pythonocc, CadQuery hoặc FreeCAD để chạy B-rep kernel. Không install dependency hoặc thay đổi CAD runtime trong lần đọc này.

Phần đã làm: đọc header/entity graph, đo analytic carrier, đối chiếu original/cut, lấy mẫu curves và kiểm tra integrity.

PoC tiếp theo cần thực hiện qua kernel:

- Import hai file và kiểm tra solid validity/orientation/tolerances thực.
- Split theo các interface straight/bend trong vùng cục bộ.
- Chuyển nguyên cut-bearing straight B-rep bằng transported frames, thay bends và ghép solid.
- Kiểm tra hình học cut sau inverse transform, station/clocking, output solid và AP203 export/re-import.
- Đối chiếu mở lại trong SOLIDWORKS và chốt datum/end-envelope policy trước khi cam kết chiều dài output.

Chưa tạo app, chưa có straight STEP kết quả và chưa tác động controller/máy.

## 10. Tái lập và QA

Các utility dưới `docs/research-tools/` chỉ phục vụ nghiên cứu cặp file được cung cấp, không phải parser/recognizer production:

```powershell
python docs/research-tools/inspect_user_step.py
python docs/research-tools/analyze_sample_carrier.py
& 'C:/Users/Kamira/.agents/tools/manual-survey/.venv/Scripts/python.exe' docs/research-tools/render_sample_edges.py
```

Tokenizer/reader chỉ bao phủ cấu trúc trong hai mẫu; không dùng thay OCCT import/export. QA tổng hợp tại [QA.json](sample-step-inspection/QA.json). File nguồn được kiểm tra SHA-256 sau phân tích để xác nhận không thay đổi.
