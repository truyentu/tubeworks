# STEP Tube Unbend — Design spec v0.1

Ngày: 2026-11-15. Trạng thái: **bản nháp thiết kế để review**, chưa phải phê duyệt implementation hoặc kết quả PoC. Các yêu cầu người dùng xác nhận và các lựa chọn kỹ thuật đề xuất được phân biệt bên dưới.

## 1. Mục tiêu và yêu cầu đã xác nhận

Ứng dụng nhận một STEP của bent circular tube, duỗi hình học lý tưởng thành straight **solid B-rep**, giữ hình học notch/hole/cut trên các đoạn thẳng và hai đầu, xuất **STEP AP203**.

| ID | Yêu cầu xác nhận |
|---|---|
| R01 | Circular tube, tiết diện danh nghĩa không đổi; feature cần giữ không đi vào bend |
| R02 | Nguồn chủ yếu SOLIDWORKS; mẫu đã kiểm tra là SOLIDWORKS 2025 / SwSTEP 2.0 |
| R03 | Đầu ra bắt buộc AP203; giữ hình học cắt và vị trí/hướng tương ứng |
| R04 | Có standalone app và module của controller C# WPF |
| R05 | Controller dùng **.NET Framework 4.8.1** |
| R06 | Mục tiêu sai lệch hình học lý thuyết **không quá 0,05 mm**; chưa phải độ chính xác đã đo hoặc dung sai sản phẩm thực |
| R07 | Quy ước đầu ống áp dụng theo khuyến nghị; định nghĩa cụ thể ở mục 5 |

Spec này tập trung vào chuẩn bị geometry/job. Các lựa chọn worker, runtime standalone, IPC và giao diện contract dưới đây là đề xuất thiết kế, chưa được build/kiểm chứng.

## 2. Phạm vi MVP

### Được hỗ trợ

- Một part chứa một connected tube solid; centerline là chuỗi mở line/circular arc, các interface tiếp tuyến G1 trong numerical tolerance.
- Carrier có các support surfaces cylinder/torus analytic, kể cả periodic faces bị chia; OD/ID không đổi.
- Nhiều bend khác mặt phẳng; không có material twist bổ sung ngoài phép vận chuyển frame đã định nghĩa.
- Cut/notch/slot/hole/bevel trên straight portions và terminal ends. **B-spline/rational B-spline của cut faces/curves được giữ nguyên B-rep**, không cần phân loại theo tên feature.
- Input AP203 classic `CONFIG_CONTROL_DESIGN` như hai mẫu. Legacy Part 21 implementation level `'1'` được chấp nhận qua translator.
- Input length units được translator nhận diện và quy đổi sang mm; không suy đơn vị từ tên file hoặc originating system.

### Ngoài cam kết MVP

- Branch/tee, closed-loop tube, nhiều body, variable section, ovalization, mối ghép elbow không tương đương carrier liên tục.
- Cut đi vào bend hoặc làm hỏng annular interface dùng để split/join; trường hợp chạm interface trong tolerance phải báo lỗi hỗ trợ hình học.
- Carrier chỉ còn NURBS và cần fitting/reconstruction. Không loại B-spline cut faces vì giới hạn này.
- AP203e2/AP214/AP242 input, assembly/external references và surface-only/wireframe có thể được kernel đọc, nhưng MVP trả kết quả unsupported input; không coi khả năng đọc của kernel là cam kết sản phẩm.
- Native CAD feature history, PMI/colors, manufacturing compensation, springback, laser toolpath và lệnh motion/laser.

Original và cut STEP là cặp kiểm chứng. **Sử dụng thông thường chỉ cần một cut STEP**, không phụ thuộc có original chưa cắt.

## 3. Nền tảng và hai host

### Các lựa chọn đã cân nhắc

| Hướng | Đánh giá |
|---|---|
| **.NET Framework 4.8.1 UI/SDK + geometry worker riêng + OCCT** | Khuyến nghị: tái sử dụng panel, tách runtime/native CAD khỏi controller |
| Bridge OCCT trực tiếp trong .NET Framework 4.8.1 | Có thể qua bridge tương thích tự duy trì; tăng ràng buộc runtime/bitness/native lifetime trong HMI |
| Python/OCP worker | Hữu ích cho thử thuật toán; thêm Python deployment, không ưu tiên làm product base |

### Cấu trúc khuyến nghị

```text
Standalone WPF (.NET Framework 4.8.1)
                                      → Tube SDK/client → local geometry worker
Controller WPF (.NET Framework 4.8.1)                       → TubeGeometry
                                      ↑                         → .NET bridge
                              Tube panel + managed preview          → OCCT
```

- **Tube.Contracts / Tube.Client**: managed assemblies tương thích .NET Framework 4.8.1; DTO/job state, IPC, progress/cancel; không lộ OCCT/native handles.
- **Tube.Wpf**: UserControl tương thích .NET Framework 4.8.1, dùng chung cho standalone và controller. Không tham chiếu Macad.Occt hoặc Macad workspace.
- **Standalone host**: khởi chạy panel/client và worker; không viết lại geometry algorithm.
- **Tube.Worker**: Windows x64, nhận job local. Runtime đề xuất .NET 10 cho PoC đánh giá Macad.Occt snapshot đã khảo sát; phải xác minh build và hỗ trợ OS triển khai trước khi chốt package phát hành.
- **TubeGeometry**: recognition, station/frame, B-rep split/transform/join, validation và STEP export; không phụ thuộc WPF/controller APIs.
- **OCCT adapter**: ưu tiên đánh giá Macad.Occt; nếu wrapper không đáp ứng, thay bằng bridge C++/CLI hoặc C ABI/PInvoke mà giữ contracts của worker.

Macad.Occt snapshot hiện khảo sát target `net10.0-windows`, `win-x64`; **không nạp DLL đó trực tiếp vào process net481**. Bitness controller hiện chưa được xác nhận: IPC cho phép client managed x86/x64 giao tiếp worker x64; không giả định controller phải x64.

Preview dùng mesh và overlay DTO do worker tạo, hiển thị bằng WPF managed `Viewport3D`/`MeshGeometry3D` hoặc adapter tương thích. Mesh phục vụ hiển thị; geometry nguồn để xử lý/export luôn là B-rep. Không chuyển native viewport của worker thành UserControl dùng trực tiếp trong net481.

Worker xử lý một CAD job tại một thời điểm trong MVP để kiểm soát native state và các global translator settings. CAD job không chạy trong vòng điều khiển motion/laser.

## 4. Input, mô hình trung gian và output

### Input job

- Một đường dẫn STEP local và SHA-256, output directory, profile `AP203Classic`.
- `StartEndId`, tham số angular datum, `ReferenceMode=CutEnvelope`.
- `GeometryAcceptanceMm=0.05`; input unit metadata và report paths.
- Source file read-only. Không overwrite source hoặc file output đã tồn tại; tạo tên output duy nhất.

### Tube model

- OD, ID, unit source/normalized, uncertainty source và measured kernel tolerances.
- Ordered `LineSegment`/`ArcSegment`: source IDs nội bộ job, hình học, station interval, frame endpoints, references tới các B-rep portions.
- Terminal end markers, datum configuration và rigid transforms từng straight segment.
- Carrier groups dựa trên support geometry + trimming + connectivity. Cylinder R của cut không được nhầm với OD/ID của tube.
- Feature-bearing region mapping theo B-rep portions; không bắt buộc biết tên từng hole/notch/slot.

IDs trong STEP hoặc face count không phải định danh ổn định sau split/fuse/export. Mapping trong report dựa trên region/job IDs và geometry correspondence.

### Output job

- Straight solid STEP AP203, report JSON và preview mesh; một connected valid solid.
- Units mm, output axis +Z, reference planes và angular datum theo mục 5.
- Report lưu input/output hashes, app/worker/bridge/kernel versions, schema, units, datum, ordered carrier, transforms, tolerance configuration và kết quả validation.
- Không lưu `Cut-Extrude5` như feature có thể replay. Có thể giữ source part label làm metadata tham khảo.

## 5. Quy ước datum và chiều dài

### Đầu A/B và reference planes

1. Carrier graph có hai terminal straight segments. Trên mỗi đoạn, xác định tangent hướng ra ngoài từ interface bend.
2. Xét **toàn bộ bounded B-rep của terminal portion**, tìm projection xa nhất theo tangent ra ngoài. Mặt phẳng vuông góc trục tại projection này là terminal envelope plane; giao với carrier axis là marker đầu.
3. MVP tự gán A/B bằng thứ tự lexicographic XYZ của hai marker, tọa độ làm tròn 0,001 mm chỉ để gán nhãn hiển thị. Đây là quy tắc mặc định trong source coordinates, không phải mốc vật liệu được STEP bảo đảm. Cho phép người dùng đảo A/B.
4. Mặc định bắt đầu từ A; tangent đi vào tube là chiều tăng station. Job lưu endpoint assignment, input hash và datum để mở lại không tự đảo đầu.
5. Đầu bắt đầu về station 0, output centerline theo +Z. End plane cuối xác định từ envelope của đầu còn lại sau khai triển.

**CutEnvelope là quy ước hình học mặc định.** Không dựng lại end planes của phôi chưa cắt từ phần vật liệu đã mất. Nếu đổi pose/re-export input thì có thể đổi nhãn A/B mặc định; job cũ chỉ được tái sử dụng datum khi input hash hoặc kiểm tra geometry correspondence phù hợp.

Không dùng chỉ boundary vertices để tìm axial extrema. B-spline/circle có thể đạt cực trị giữa vertices. Kết quả từ research utility chỉ dùng tham khảo cho PoC.

### Mốc góc và frame

- Gọi `t0` là unit tangent đi vào tube từ đầu đã chọn.
- Vector tham chiếu mặc định là +Z của source coordinates, chiếu lên mặt phẳng vuông góc `t0` rồi chuẩn hóa thành `r0`.
- Nếu độ dài projection nhỏ hơn `1e-6`, dùng source +X thay thế.
- `s0 = t0 × r0`; frame thuận tay phải `F0=[r0,s0,t0]`.
- Người dùng có thể nhập angular offset; mặc định 0°. Lưu source reference vector và offset theo job.
- Trên output, `r0` ứng với +X, `s0` ứng với +Y. Clocking `atan2(y,x)`, góc dương +X→+Y theo quy tắc tay phải quanh +Z.

Trên line, frame không đổi; qua circular arc, quay chính xác quanh binormal có dấu theo chiều đi. Bend 180° lấy axis từ arc plane/center, không chỉ cross product hai tangent. RMF/double reflection không bắt buộc cho analytic line/arc MVP.

Default clocking phụ thuộc source coordinate system; không tự suy angular datum vật liệu từ một ống tròn đối xứng. UI hiển thị marker đầu và triad trước khi xử lý/export.

## 6. Toán học và pipeline

Với mỗi bend j:

\[
B_j=R_{CLR,j}\theta_j,\qquad \theta_j\text{ tính bằng radian}.
\]

Station của origin `o_i` cộng các line/arc trước nó theo reference mode đã chọn. Với straight segment i, `F_i=[r_i,s_i,t_i]`:

\[
p_{straight}=F_i^T(p-o_i)+[0,0,S_i]^T.
\]

`F_i^T F_i=I`, `det(F_i)=+1`: proper rigid transform giữ geometry cục bộ, bao gồm mặt cắt xuyên chiều dày. Sai số kernel/import/topology/export vẫn phải đo. Không áp sheet-metal K-factor theo wall thickness.

Pipeline:

1. **Preflight/import**: schema, syntax/translator diagnostics, units, product/body count; kiểm tra solid bằng kernel.
2. **Carrier recognition**: nhóm analytic cylinder/torus faces; đối chiếu inner/outer radii, G1 connectivity và open chain; phân biệt cut faces.
3. **Scope validation**: xác nhận feature-free bends và annular interfaces nguyên vẹn; fail nếu topology/geometry không cho phép phân chia rõ.
4. **Reference/frame**: terminal extrema, A/B, angular datum, ordered stations và transforms.
5. **Local split**: chia ở straight/bend interface bằng tools giới hạn vùng + connectivity; không dùng plane vô hạn rồi giữ nhầm phần khi ống gập sát nhau.
6. **Rigid transform**: mang toàn bộ straight portions, gồm inner/outer/cut/B-spline faces.
7. **Bend replacement/join**: mỗi bend thành annular cylinder dài `B_j`; fuse/sew phù hợp để thu solid kín. Healing không được làm mất/đổi cut ngoài error budget.
8. **Validation/export**: kiểm tra geometry, topology, station/clocking; ghi AP203 tường minh; import lại và kiểm tra lần nữa trước khi publish output.

Không flatten UV contour ngoài rồi recut theo radial direction. Khả năng giữ bevel/oblique cut phụ thuộc việc chuyển nguyên B-rep.

## 7. Định nghĩa mục tiêu 0,05 mm

Diễn giải R06 trong draft: **maximum absolute deviation ≤0,05 mm** cho geometry lý tưởng, không phải tổng dải 0,10 mm và không phải chỉ average/RMS. Đây là tiêu chí end-to-end sau export/re-import.

| Thành phần đo | Tiêu chí |
|---|---|
| Cut geometry trên mỗi straight portion | Sau inverse rigid transform và đối chiếu cùng bounded region, sai lệch hình học hai chiều tối đa ≤0,05 mm; kiểm tra cả cut walls, inner/outer boundaries |
| Developed station | Sai lệch vị trí đặc trưng theo trục so với reference ideal model ≤0,05 mm |
| OD/ID và chiều dài reference | Sai lệch kích thước tương ứng ≤0,05 mm, với cùng reference mode |
| Clocking | Sai lệch góc quy đổi thành dịch chuyển trên circumference không quá 0,05 mm; không coi 0,05 mm là một đơn vị góc |
| STEP round-trip | Kết quả đọc lại vẫn thỏa toàn bộ giới hạn trên; không cộng thêm một lần 0,05 mm cho export |

Với tube OD34 của mẫu, chord error 0,05 mm ở R17 tương đương:

\[
|\Delta\phi|\le 2\arcsin\left(\frac{0.05}{2\cdot17}\right)
\approx0.168517^\circ.
\]

Không dùng cố định góc này cho mọi OD; áp công thức theo bán kính đánh giá. Clocking đồng thời phải đúng theo frame convention.

**0,05 mm không được dùng làm sewing/Boolean epsilon mặc định.** Kernel tolerances lấy theo units, chất lượng input và local geometry, phải nhỏ hơn acceptance limit với margin được kiểm chứng. Không tự gán toàn bộ entity về uncertainty `1e-5 mm` của hai mẫu.

Validator phải lưu phương pháp, miền hình học đã đo, cực đại đo được và error bound/resolution của phép kiểm. Khoảng cách geometry yêu cầu theo hai chiều; so sánh một tập vertices hoặc số face không đủ. Nếu chỉ có sampling chưa kiểm soát sai số, kết quả ghi `Unverified`, không được công bố đã bảo đảm maximum 0,05 mm. PoC phải xác nhận cách đo trước khi release gate coi `Verified` là đạt yêu cầu.

Input uncertainty lớn, healing hoặc fitting vượt error budget phải báo quality failure; không tăng acceptance tolerance để ép pass. Đây là xử lý geometry lý tưởng; chưa dự đoán độ chính xác máy, biến dạng vật liệu hoặc vị trí cut sau uốn thực.

## 8. STEP output profile

- ISO 10303-21 clear-text, một file độc lập/một DATA section, AP203 classic `CONFIG_CONTROL_DESIGN`.
- Advanced solid B-rep, mm, không faceted approximation hoặc surface-only fallback làm kết quả thành công.
- Cấu hình AP203 và units trước transfer theo API đúng version. OCCT V7.9.3 source khảo sát default AP214IS; không dựa vào default hoặc sửa text header để đổi AP.
- Giữ geometry qua STEP writer; face splitting/merging/reordering được phép nếu geometry/topology và mapping đo kiểm đúng.
- Kernel tạo đủ product/context/unit graph; kiểm tra export status, schema thực và re-import.
- Report/job metadata ở JSON riêng, không cần custom STEP entity hoặc phải đọc lại native SOLIDWORKS feature tree.

## 9. IPC, UI và trạng thái job

IPC đề xuất: Windows local Named Pipes, UTF-8 JSON với length prefix và protocol major/minor version. Preview lớn qua artifact local trong job directory, không truyền native pointers hoặc đối tượng B-rep trong DTO. Path/units trong messages rõ ràng; số dùng invariant numeric serialization.

Operations: `GetCapabilities`, `SubmitJob`, `GetStatus`, `CancelJob`, `GetResult`. Mỗi job có ID và mọi progress/result/error gắn job ID. Preview/result chỉ được UI chấp nhận khi trùng job và input hash đang mở.

Các trạng thái: `Queued → Importing → Recognizing → AwaitingDatum → Processing → Validating → Exporting → RoundTripValidating → Verified` hoặc `Unsupported / Failed / Unverified / Cancelled`.

- `AwaitingDatum` hiển thị A/B và triad, dùng defaults khi người dùng chưa đổi; không cần thêm dialog xác nhận cho mọi job.
- Hủy ưu tiên cooperative; khi kernel không đáp ứng, client có thể dừng worker và khởi tạo worker mới. Không publish partial STEP như output thành công.
- Job failure không khóa UI thread. Worker timeout cấu hình qua host; không cam kết thời gian xử lý trước benchmark.
- Output chỉ được publish sau validation/re-import. File lỗi/partial giữ trong job workspace với error state; source luôn nguyên vẹn.

UI MVP: chọn input; xem bent/straight preview; chọn/đảo đầu; đặt clocking; xem station/bends và report; export AP203. Không thêm CAD sketch editor hoặc machine control vào panel.

## 10. Lỗi và hành vi bắt buộc

| Nhóm lỗi | Hành vi |
|---|---|
| Invalid STEP/schema/unit | Báo lý do và nguồn diagnostic; không đoán scale |
| Multiple bodies / branch / nonanalytic carrier | Unsupported với vùng/đặc trưng liên quan |
| Feature vào bend / interface hỏng | Dừng trước split/transform; không âm thầm xóa feature |
| Carrier/endpoint/clocking mơ hồ | Hiển thị marker/diagnostic; nếu không giải quyết được thì không export Verified |
| Split/fuse/heal/solid validation fail | Failed và giữ diagnostics, không xuất shell thay solid |
| Vượt 0,05 mm hoặc phép đo chưa đủ | Failed hoặc Unverified tương ứng, kèm metric/method |
| Worker crash / protocol mismatch / cancel | Client phục hồi UI và cho retry; không dùng stale result |

Đặt healing/fitting/unsupported warnings vào report; không ẩn điều kiện khiến kết quả không đạt. Preview không được coi là kiểm chứng geometry.

## 11. PoC và release gates

### Gate 0 — tự thiết lập môi trường (bổ sung theo yêu cầu người dùng)

- Agent kiểm kê, tự cài prerequisites còn thiếu và restore open-source dependencies để thực hiện PoC; không yêu cầu người dùng tự setup OCCT trước.
- Thực hiện [environment bootstrap plan](../../plan-environment-bootstrap.md): tái sử dụng Build Tools/Git hiện có, kiểm tra OS compatibility, bổ sung .NET SDK/net481 targeting pack/C++/CLI nếu thiếu, lấy Macad source pinned và restore OCCT prebuilt đúng wrapper.
- Ghi version/checksum/setup logs và xác minh build/native loader; Gate A kiểm tra STEP thực tế sau đó. Không dùng installer thành công làm bằng chứng unbend đã hoạt động.

### Gate A — runtime/interop

- Build tối thiểu worker x64 + bridge phù hợp; client/panel net481 giao tiếp được.
- Xác minh OS/runtime/native DLL deployment, lifecycle/dispose và API coverage.
- Hai file mẫu import được bằng kernel; thu solid validity và tolerances thực.
- AP203 writer được cấu hình đúng, có schema/units/solid round-trip.

### Gate B — thuật toán trên cặp mẫu

- Recognition khi chỉ nhập `3dtube_cut.STEP` tìm được carrier tương ứng original: OD34/ID32, 4 lines/3 arcs, CLR100/150/150.
- Các bend angles tham chiếu: 48,432466°, 70°, 89,259448°. Original ideal length 1.505,309593 mm chỉ dùng cho **original reference**; cut output theo CutEnvelope, không ép bằng chiều dài original.
- Nhận cả cylinder cut surfaces R7,75893/R25 và 5 B-spline cut faces, không nhầm vào carrier hoặc bỏ đi.
- Tách cục bộ, chuyển nguyên straight portions, thay bend, ghép được một solid; kiểm tra kết quả sau inverse transform.
- Chọn A/B và clock offset khác nhau vẫn đúng geometry, station convention và thuận tay phải.
- Quy trình không cần file original khi chạy cut job. Original phục vụ đối chiếu kết quả recognition/transform.

### Gate C — acceptance và trao đổi

- Sau export/re-import thỏa maximum geometric target 0,05 mm theo phương pháp kiểm đủ cơ sở; giữ mặt cắt xuyên thành.
- Mở trong SOLIDWORKS và thêm reader độc lập khi có; kiểm tra solid, units, cut geometry.
- Bộ fixtures: straight-only, multi-plane bend, bend180°, periodic-face split bật/tắt, mm/inch, oblique/bevel/through-wall cuts và feature gần interface.
- Negative cases: surface-only, wireframe, nhiều solid, branch, feature trong bend, NURBS carrier, file lỗi/thiếu reference. App phải từ chối đúng lý do.
- Kiểm tra cancellation, native worker failure và retry không làm hỏng source/nhận sai kết quả job.

### Gate D — tích hợp sản phẩm

- Cùng panel và client chạy trong standalone và host net481, không phụ thuộc Macad workspace/native handles.
- Controller sử dụng kết quả ở tầng chuẩn bị job; thử integration chưa phát lệnh máy.
- Chốt dependency versions, OS support, packaging và license notices theo stack đã build thật. Macad MIT không thay license OCCT/dependencies.

Không tuyên bố production-ready hoặc đạt 0,05 mm trước các gate tương ứng. Chưa có app code/build hoặc straight STEP hợp lệ trong project hiện tại.

## 12. Traceability và bước tiếp theo

| Yêu cầu | Mục thiết kế | Kiểm chứng |
|---|---|---|
| R01–R03 | 2, 4, 6, 8 | Gate B/C |
| R04–R05 | 3, 9 | Gate A/D |
| R06 | 7 | Gate C |
| R07 | 5 | Gate B/C |

Nguồn nội bộ:

- [Tổng hợp toán học/papers](../../research-paper-review-tube-unbending.md)
- [Nền tảng C#/WPF](../../research-dotnet-wpf-base.md)
- [AP203 và SOLIDWORKS](../../research-step-ap203-solidworks.md)
- [Cặp STEP mẫu](../../research-user-step-inspection.md)
- [Dữ liệu carrier](../../sample-step-inspection/carrier-analysis.json)

Bản nháp đã được tự rà tính nhất quán về runtime, datum, scope và acceptance. Gate0 có bootstrap; [master plan v0.2](../plans/2026-11-15-step-tube-unbend-implementation.md) đã sửa R01–R07 sau review. [Runtime execution slice](../plans/2026-11-15-step-tube-unbend-runtime-slice.md) tách foundation có source/scripts khỏi native coding cần audit evidence trước. GateB provisional và GateC certified được phân biệt; chưa có app/kernel gate nào đạt. Workspace chưa có Git repository; không tự khởi tạo repository trong bước sửa kế hoạch này.
