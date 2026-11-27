# Đọc ba paper gốc: ứng dụng cho duỗi STEP tube có notch/cutout

Ngày: 2026-11-15. Phạm vi: ống tròn tiết diện không đổi; các feature cần giữ nằm hoàn toàn trên đoạn thẳng hoặc hai đầu. Đích là straight **solid B-rep**, xuất STEP AP203/AP214.

## Kết luận kỹ thuật

Ba paper cung cấp nền tảng cho các thành phần của app, **không paper nào trong ba tài liệu trình bày trọn quy trình STEP bent solid có cuts → straight valid STEP solid**. Hướng ưu tiên là centerline line/arc + transported frame + rigid transform nguyên đoạn thẳng có feature + thay bend bằng đoạn cylinder thẳng. Đây là **PROPOSED**, chưa được triển khai hoặc benchmark. [E-012](surveys/tube-unbend-papers/evidence/E-012.md)

| Paper local | Nên dùng cho phần nào | Mức ưu tiên cho phạm vi hiện tại | Giới hạn chính |
|---|---|---|---|
| Wang et al. (2008), *Computation of Rotation Minimizing Frames* | Vận chuyển hướng tiết diện, tránh roll sai giữa các đoạn | Cao: nền tảng orientation | Không xử lý cut topology, sewing hay STEP export. [E-001](surveys/tube-unbend-papers/evidence/E-001.md), [E-002](surveys/tube-unbend-papers/evidence/E-002.md) |
| Bauer–Polthier (2009), *Generating parametric models of tubes from laser scans* | Khôi phục spine line/arc, biểu diễn LRA; fallback khi cần fitting | Có chọn lọc: ưu tiên analytic geometry nếu STEP còn cylinder/torus | Đầu vào là point cloud; dựng carrier tube không tự giữ notch/hole B-rep. [E-005](surveys/tube-unbend-papers/evidence/E-005.md), [E-008](surveys/tube-unbend-papers/evidence/E-008.md) |
| Joshi–Chang (1988), *Graph-based heuristics for recognition of machined features from a 3D solid model* | Tham khảo AAG, phân loại feature và quan hệ mặt | Thấp hơn cho lõi unbend; hữu ích khi mở rộng nhận dạng | Implementation giới hạn polyhedral features/parts; curved faces cần mở rộng. [E-010](surveys/tube-unbend-papers/evidence/E-010.md), [E-011](surveys/tube-unbend-papers/evidence/E-011.md) |

Quy ước: **PAPER** = nội dung trực tiếp của paper; **INFERRED** = suy luận về phạm vi; **PROPOSED** = cách áp dụng cho app. Các số trang dưới đây là **PDF page**, kèm trang in khi khác. Bộ evidence và coverage nằm tại [survey](surveys/tube-unbend-papers/README.md).

## 1. Wang et al.: giữ đúng góc của feature qua nhiều bend

### Nội dung có thể dùng trực tiếp — PAPER

Tại PDF p5 (§3.1, Definition 1, Eq. 4–7), frame được viết:

\[
U(u)=[\mathbf r(u),\mathbf s(u),\mathbf t(u)],\qquad
\mathbf s=\mathbf t\times\mathbf r.
\]

Đây là frame orthonormal thuận tay phải, với \(\mathbf t\) là unit tangent. Vector \(\mathbf r\) được vận chuyển theo RMF; với đường đủ trơn:

\[
\mathbf r'=(\mathbf t\times\mathbf t')\times\mathbf r
=-(\mathbf r\cdot\mathbf t')\mathbf t.
\]

Dấu trừ ở biểu thức cuối là thiết yếu. RMF không tự quay thêm quanh tangent; Eq. 5 đưa ra weak formulation cho curve C1 như chỗ nối line–arc không C2. [E-001](surveys/tube-unbend-papers/evidence/E-001.md)

**Double reflection**, PDF p7 Table I và p8 Eq. 13–14:

\[
H(\mathbf v)=I-2\frac{\mathbf v\mathbf v^T}{\mathbf v^T\mathbf v},\quad
\mathbf v_1=\mathbf x_{i+1}-\mathbf x_i,\quad
\widetilde{\mathbf t}_i=H(\mathbf v_1)\mathbf t_i,
\]
\[
\mathbf v_2=\mathbf t_{i+1}-\widetilde{\mathbf t}_i,\quad
\mathbf r_{i+1}=H(\mathbf v_2)H(\mathbf v_1)\mathbf r_i,\quad
\mathbf s_{i+1}=\mathbf t_{i+1}\times\mathbf r_{i+1}.
\]

Mỗi reflection có determinant −1; tích hai reflection là proper rotation khi xác định. Theorem 4.3, PDF p7–8, cho kết quả chính xác trên planar/spherical curve segments với boundary data và điều kiện không suy biến. [E-002](surveys/tube-unbend-papers/evidence/E-002.md)

### Điều kiện cần giữ

- PDF p8 §4.4: phải kiểm tra reflection suy biến, gồm hai sample trùng nhau hoặc \(\mathbf v_2=0\). Sự ổn định gần đoạn thẳng không loại bỏ các kiểm tra này; có thể cần chia nhỏ bước. [E-003](surveys/tube-unbend-papers/evidence/E-003.md)
- PDF p9 Theorem 4.4–4.5: local error O(h5), global O(h4) theo giả thiết của định lý. Không tự gán bậc hội tụ này cho mọi sampling qua các điểm nhảy curvature của line–arc. PDF p10/p12 bàn về ước lượng tangent; nếu CAD có tangent chính xác thì nên dùng trực tiếp. [E-004](surveys/tube-unbend-papers/evidence/E-004.md)
- PDF p13–14 §6.3: có thể bổ sung rotation quanh tangent để thỏa boundary conditions. RMF là frame tham chiếu hình học, không phải phép đo material twist trong quá trình uốn thật. [E-004](surveys/tube-unbend-papers/evidence/E-004.md)

### Áp dụng cho app — PROPOSED

Đối với centerline gồm line và planar circular arc, giữ frame không đổi trên mỗi line và vận chuyển qua bend bằng rotation chính xác quanh binormal \(\mathbf n_j\):

\[
F_{out}=\operatorname{Rot}(\mathbf n_j,\theta_j)F_{in}.
\]

Chiều \(\mathbf n_j\) và dấu góc phải theo thứ tự đi dọc centerline. Bend 180° cần dựa vào tâm/mặt phẳng arc, vì riêng cross product của hai tangent đầu/cuối không xác định được trục quay. Double reflection là lựa chọn khi cần sampling curve tổng quát. Chọn angular datum ban đầu và giả định không có twist vật liệu bổ sung. [E-012](surveys/tube-unbend-papers/evidence/E-012.md)

## 2. Bauer–Polthier: centerline và LRA, chưa phải bảo toàn cutout

### Pipeline gốc — PAPER

PDF p3/trang in 721, §1.3 và Figure 3:

`surface point cloud → MLS spine samples → NN-Crust polyline → simplification → G1 arc-line approximation → least-squares optimization`.

PDF p4/trang in 722 §3 dùng weighted local cylinder fitting và chiếu điểm lên axis cylinder để khôi phục spine. Khởi tạo tốt là quan trọng để tránh local minima. [E-005](surveys/tube-unbend-papers/evidence/E-005.md)

PDF p5/trang in 723 §3.1 có điều kiện **bend radius rB > 2 × pipe radius rP** cho cách ước lượng radius bằng curvature đang xét. Đây là điều kiện của phương pháp đó, không phải điều kiện bắt buộc cho mọi STEP tube. Neighborhood sizes cũng có thành phần heuristic. [E-006](surveys/tube-unbend-papers/evidence/E-006.md)

PDF p5–6/trang in 723–724 §4.1 và Algorithm 1: dựng shortcut graph và tìm chuỗi transition line/arc. Phương pháp giới hạn khoảng cách tới các vertex đầu vào trong cách kiểm tra được mô tả; không được biến nó thành bảo đảm Hausdorff cho toàn solid hoặc surface. Do giới hạn candidate tangent, phương pháp không bảo đảm minimum number of segments toàn cục trong tất cả đường cong khả dĩ. PDF p7 §4.4 nêu worst-case O(n3) cho bước arc-line approximation. [E-007](surveys/tube-unbend-papers/evidence/E-007.md)

PDF p8/trang in 726 §5.3/Figure 8 biểu diễn **LRA** bằng straight length, rotation và arc angle; có thể bổ sung từng bend radius. Global pose có start point và unit quaternion. §6 tối ưu các tham số bằng Levenberg–Marquardt. Hạn chế với bend ≥π trong §5.2 thuộc cách biểu diễn control polygon; không được suy thành giới hạn chung của mọi biểu diễn LRA hoặc toàn pipeline. [E-008](surveys/tube-unbend-papers/evidence/E-008.md)

### Kết quả và phạm vi bằng chứng — PAPER / INFERRED

PDF p9–10/trang in 727–728 §8: benchmark 30 tube scans, đúng segmentation 28/30; hai ca còn lại có thêm arc. Sau fitting, median sample-to-reconstructed-surface distance khoảng 50–150 µm. Các con số này đo reconstruction trên dữ liệu scan của paper, **không phải tolerance xuất STEP hoặc độ chính xác bảo toàn feature**. PDF p11/trang in 729 §9–10 nêu mở rộng khỏi constant radius/circular section là hướng nghiên cứu tiếp và thuật toán đã được dùng trong software của industry partner. [E-009](surveys/tube-unbend-papers/evidence/E-009.md)

LRA mang thông tin centerline, không chứa toàn bộ faces/trims của hole, slot, bevel hay notch. Vì vậy dựng lại tube trơn chỉ từ LRA sẽ không tự khôi phục các cutout. [E-008](surveys/tube-unbend-papers/evidence/E-008.md)

### Áp dụng cho STEP — PROPOSED

Ưu tiên đọc analytic cylinder axes và torus centerline từ B-rep nếu dữ liệu còn canonical. Chỉ dùng recognition/fitting khi surfaces bị chuyển thành NURBS, chia nhỏ hoặc không nhận ra được. Nếu sampling để fitting carrier surface, cần loại ảnh hưởng của cut faces và giữ riêng B-rep nguồn chứa các cut. Không thay toàn bộ solid gốc bằng một tube trơn fit lại. Đây là đề xuất ứng dụng, không phải workflow STEP đã được paper kiểm chứng. [E-012](surveys/tube-unbend-papers/evidence/E-012.md)

## 3. Joshi–Chang: AAG có giá trị nhưng scope gốc hẹp

### Nội dung gốc — PAPER

PDF p2/trang in 59 định nghĩa **Attributed Adjacency Graph (AAG)**: node tương ứng face, graph arc tương ứng shared edge; attribute 0 cho concave adjacency, 1 cho convex adjacency. Figure 1 minh họa liên hệ B-rep–graph. [E-010](surveys/tube-unbend-papers/evidence/E-010.md)

PDF p4/trang in 61 tách các subgraph để nhận dạng feature. Paper nói rõ thao tác xóa node/arc là trên graph; **không phải xóa face của boundary model**. PDF p5–7/trang in 62–64 có Split_Edges, Split_Nodes, Join_Features và virtual pockets để xử lý tương tác feature; các heuristic có thể tách quá mức rồi cần ghép lại. [E-010](surveys/tube-unbend-papers/evidence/E-010.md)

### Giới hạn cần sửa so với suy nghĩ ban đầu

PDF p3/trang in 60 và p8/trang in 65 nói implementation giới hạn ở **polyhedral parts với polyhedral features**; cylindrical holes được xử lý riêng. Phần kết luận đề xuất mở rộng sang phối hợp planar/cylindrical faces; cone, sphere và torus cần nghiên cứu tiếp. Recognizer cũng không nhận ra mọi loại hole. Do đó paper gốc chưa giải quyết nguyên bản circular tube có notch và toroidal bends. [E-011](surveys/tube-unbend-papers/evidence/E-011.md)

### Áp dụng cho app — PROPOSED

Có thể dùng tư duy AAG để tổ chức quan hệ mặt, phân nhóm feature hoặc hỗ trợ phân biệt tube-body cylinder với hole cylinder. Tuy nhiên, **không bắt buộc tái tạo semantic feature tree để bảo toàn hình học**. Trong phạm vi user đã chốt, chuyển nguyên đoạn B-rep thường là hướng trực tiếp hơn; feature recognition đầy đủ chỉ nên thêm khi có nhu cầu phân loại/chỉnh sửa/CAM. [E-012](surveys/tube-unbend-papers/evidence/E-012.md)

## 4. Phép toán nối các thành phần — PROPOSED

Đây là đề xuất tổng hợp cho app; chưa phải algorithm end-to-end được ba paper xác nhận. [E-012](surveys/tube-unbend-papers/evidence/E-012.md)

Với đoạn thẳng i, lấy origin \(\mathbf o_i\), frame thuận tay phải \(F_i=[\mathbf r_i,\mathbf s_i,\mathbf t_i]\), station \(S_i\) theo chiều dọc ống. Điểm \(\mathbf p\) được chuyển về straight tube trục Z:

\[
\mathbf p_{straight}=F_i^T(\mathbf p-\mathbf o_i)+
\begin{bmatrix}0\\0\\S_i\end{bmatrix}.
\]

Vì \(F_i^TF_i=I\), \(\det F_i=+1\), đây là proper rigid transform: khoảng cách, góc, bán kính và hình học xuyên chiều dày trong **cùng đoạn thẳng** được giữ tới sai số kernel. Tất cả inner/outer/cut faces của đoạn đi cùng một transform; không chỉ chuyển contour ngoài rồi extrude lại theo radial direction.

Station tính bằng tổng chiều dài các line và bend đã đi qua:

\[
B_j=R_{CLR,j}\theta_j,\qquad
S_i=\sum_{k<i}l_k+\sum_{j\text{ trước }i}B_j,
\]

với góc theo radian và chiều dài cùng đơn vị. Ví dụ 150 mm + bend CLR 75 mm, 90° + 200 mm cho chiều dài lý tưởng 467.809725 mm. Feature cách đầu đoạn thứ hai 30 mm có station 297.809725 mm.

```mermaid
flowchart LR
    A[STEP B-rep] --> B[Nhận dạng carrier tube và line/arc]
    B --> C[Tính station và vận chuyển frame]
    C --> D[Tách và chuyển cứng các đoạn có cut]
    D --> E[Thay bend bằng annular cylinder]
    E --> F[Ghép solid và kiểm tra topology]
    F --> G[Export và re-import STEP]
```

Feature phải nằm hoàn toàn trong phần được chuyển cứng. Chỗ nối cần section phù hợp để ghép; feature chạm hoặc vượt ranh giới bend cần kiểm tra riêng. Tách bằng plane vô hạn có thể cắt nhầm nhánh ống gập sát nhau, nên cần giới hạn theo vùng và connectivity.

Các phần còn phải xây dựng và xác minh gồm: nhận dạng carrier khi faces bị split/NURBS, local splitting, tolerance/healing, ghép B-rep kín, và STEP round-trip. Không có paper nào ở đây bảo đảm các bước kernel này tự thành công. Không thể phục hồi duy nhất chiều dài phôi thực, springback hoặc material twist từ hình học cuối; compensation sản xuất cần dữ liệu riêng. Giữ geometry không đồng nghĩa giữ native Cut-Extrude history.

## 5. Bước kiểm chứng có giá trị nhất

Đề xuất PoC trên STEP của chính user, chưa triển khai trong lần đọc paper này: một bend với hai end notch; nhiều bend khác mặt phẳng với holes ở nhiều đoạn; through-hole hai thành; cut xiên/bevel; và file có split/NURBS faces. Cần đối chiếu feature sau inverse transform, station, clocking, solid validity, và export/re-import AP203/AP214. Chưa có kết quả để công bố tolerance hoặc tỷ lệ tự động hóa. [E-012](surveys/tube-unbend-papers/evidence/E-012.md)

## 6. Nguồn local và phạm vi kiểm tra

- SRC-001 / [P2]: Wang, Jüttler, Zheng, Liu (2008), DOI 10.1145/1330511.1330513, PDF 18 trang.
- SRC-002 / [P1]: Bauer, Polthier (2009), DOI 10.1016/j.cad.2009.01.002, PDF 11 trang, trang in 719–729.
- SRC-003 / [P4]: Joshi, Chang (1988), DOI 10.1016/0010-4485(88)90050-4, PDF 9 trang, trang in 58–66.

Đã khảo sát text và mở ảnh render của 38/38 trang để đối chiếu cấu trúc, hình và các trang thuật toán liên quan. Đây là thematic source review; không phải tái chứng minh từng định lý, audit mọi công thức phụ lục hoặc tái lập benchmark. Các thuật toán, benchmark và proprietary implementation chưa được chạy. PDF nguồn giữ nguyên; SHA-256, page ledger và evidence có trong [survey package](surveys/tube-unbend-papers/README.md).

Đánh giá sản phẩm TubeWorks/ArTube/Almacam và các nguồn web trước đó nằm trong [báo cáo tổng](research-step-tube-unbending.md). Ba PDF này không xác minh thêm thuật toán độc quyền hoặc STEP export cụ thể của các sản phẩm đó.
