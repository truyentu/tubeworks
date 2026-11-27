# Research: STEP bent tube → straight tube, giữ notch và cutout

Ngày khảo sát: 2026-11-15.

## 1. Phạm vi và kết luận

Phạm vi người dùng đã xác nhận: **ống tròn; notch, hole, cut-extrude và các mặt cắt chỉ nằm trên đoạn thẳng hoặc hai đầu; không có feature cắt nằm trong vùng bend**. Đầu vào là STEP xuất từ CAD phổ biến; mong muốn đầu ra là solid straight tube trong STEP AP203/AP214.

**Đã có phần mềm tương tự**, nổi bật là TubeWorks, BLM ArTube và Almacam Tube. Không nên xem đây là một bài toán chưa có sản phẩm. Tuy vậy, các tài liệu công khai được kiểm tra chưa đủ để bảo đảm từng sản phẩm thực hiện trọn vẹn `STEP AP203/AP214 → unbend → solid STEP AP203/AP214`, giữ nguyên mọi mặt của feature bất kỳ. Cần phân biệt chức năng được hãng công bố, tài liệu kỹ thuật mô tả, và chức năng đã được thử trên mẫu thực tế.

**Bổ sung từ nguồn người dùng cung cấp:** bài DPS Today năm 2018 cùng cặp ảnh bent/straight minh họa TubeWorks giữ các chi tiết lỗ/cutout trên mẫu được trình bày. Bài viết cũng nói rõ hỗ trợ các định dạng neutral STEP, IGES, Parasolid. TubeWorks vì vậy là **sản phẩm tham chiếu trực tiếp cho hành vi mục tiêu**, mạnh hơn mức chỉ có công bố unbend chung. Chưa xác định file demo trong ảnh có phải STEP nhập vào hay không và chưa có file solid STEP xuất ra để đo kiểm. [S7]

Với phạm vi trên, hướng kỹ thuật phù hợp là **khôi phục centerline + khai triển chiều dài bend + vận chuyển frame + rigid transform từng đoạn thẳng có feature**. Không cần FEM để thực hiện phép duỗi hình học lý tưởng này. Độ tin cậy khi nhận dạng STEP và tạo lại B-rep kín là phần khó hơn bản thân công thức biến đổi.

Đây là nghiên cứu tài liệu và đề xuất kỹ thuật; chưa chạy các sản phẩm, chưa xử lý STEP mẫu, và chưa có benchmark xác nhận độ chính xác của app.

## 2. Phần mềm hiện có và mức độ bằng chứng

| Phần mềm | Điều đã xác minh từ nguồn | Mức phù hợp và phần chưa xác minh |
|---|---|---|
| **TubeWorks Pro / TubeWorks for SOLIDWORKS** | Trang hãng công bố STEP/IGES import, `UNBEND TUBE FOR LASER`, stretch compensation và công cụ xử lý cuts/notches/holes. FAQ xác nhận Pro là standalone, bản còn lại là SOLIDWORKS add-in. Bài DPS Today năm 2018 và ảnh do người dùng cung cấp minh họa cấu hình thẳng giữ lỗ/cutout, đồng thời bài viết nêu hỗ trợ STEP/IGES/Parasolid. | Sản phẩm tham chiếu trực tiếp cho hành vi mục tiêu trong mẫu minh họa. Chưa xác minh mọi feature tùy ý được giữ nguyên qua unbend và xuất lại thành **solid** AP203/AP214. FAQ nhắc STEP export trong ngữ cảnh exporter cho bender; điều đó chưa chứng minh solid thẳng giữ đủ feature. Nguồn năm 2018 mô tả add-in lịch sử, không tự chứng minh mọi chức năng của bản Pro hiện hành. [S1][S2][S7] |
| **BLM GROUP ArTube** | Trang hãng có `Bent tube analysis` và export dự án sang 3D. Bản manual công khai mô tả straightening ống nhập vào, phân biệt straight/bent segments và đặt lại laser jobs trên straight segments. | Bằng chứng kỹ thuật sát nhất với phạm vi đã chốt. Manual nói cuts trên bent segments bị loại bỏ. Manual này được đọc qua bản sao trên Scribd; chưa xác minh phiên bản hiện hành hoặc AP203/AP214 solid export. Giữ laser jobs cũng chưa tự động chứng minh giữ nguyên toàn bộ mặt cut qua chiều dày. [S3][S4] |
| **Almacam Tube** | Trang hãng liệt kê STEP import, nhận dạng section, customizable holes/end cuts, và khả năng unfold hoặc unbend imported CAD part. | Là sản phẩm tương tự có công bố trực tiếp unbend imported CAD. Chưa có đủ tài liệu công khai trong khảo sát này để xác nhận cách giữ từng loại cut hoặc straight solid STEP export. [S5] |

Đoạn then chốt trong ArTube manual, phần Basic Concepts, khoảng trang in 93–94: **“repositions the laser jobs correctly on the straight segments.”** Ngay sau đó manual nêu rằng cuts trên bent segments bị loại bỏ. Đây là bằng chứng về hành vi CAM có giới hạn rõ ràng, không phải chứng nhận universal geometry preservation.

TubeWorks có thêm `VERTICAL CUT PREPARATION FOR LASER`: chức năng này chuẩn hóa hướng cuts/notches/holes để phù hợp máy không có head tilt. Nếu yêu cầu là giữ nguyên mặt cắt xiên hoặc bevel trong STEP, phải đánh giá riêng tùy chọn này, vì chuẩn hóa cho máy có thể chủ động thay đổi hình học. [S1]

### Bằng chứng bổ sung: DPS Today, TubeWorks by 3DCompound

Nguồn do người dùng cung cấp: bài **“TubeWorks dodatek do gięcia rur w SOLIDWORKS”**, DPS Today/DPS Software, năm 2018. [S7]

Hai ý chính được xác nhận trực tiếp trong bài:

1. Phần mềm làm việc với native SOLIDWORKS và các định dạng neutral **STEP, IGES, Parasolid**; có thể tạo cấu hình thẳng dùng cho laser cắt ống.
2. Có thể tạo cấu hình ống đã duỗi và tính đến việc rút ngắn theo giá trị phần trăm, rồi dùng file này để cắt các chi tiết cần thiết trên laser chuyên dụng.

Trong cặp ảnh người dùng gửi, mẫu cong có lỗ trên đoạn thẳng và vùng khoét/slot ở đầu ống; ảnh straight vẫn thể hiện các hình học này. Điều đó cung cấp bằng chứng trực quan về bent-to-straight **có giữ feature trên mẫu**, ngoài mô tả chức năng bằng chữ. Các reference planes trên ảnh straight phù hợp với việc đánh dấu station dọc chiều dài khai triển, nhưng không đủ để suy ra thuật toán nội bộ của TubeWorks.

Phần đã có bằng chứng: sản phẩm có workflow tương tự mục tiêu và minh họa giữ hình học lỗ/cutout sau unbend. Phần chưa đo kiểm: kích thước chính xác, hình học mặt khuất/qua chiều dày, vị trí góc của mọi feature, protocol export, và nguồn gốc native hay imported STEP của chính mẫu demo.

Ảnh cũng không chứng minh việc giữ nguyên native `Cut-Extrude` feature tree. Với app đọc STEP, yêu cầu vẫn nên được hiểu là giữ **hình học của phần bị khoét**, dù lịch sử tạo hình không còn trong file.

Lantek Flex3d Tubes, TRUMPF Programming Tube, BySoft Tube và Hexagon BendingStudio cũng xuất hiện trong bước tìm nguồn. Chưa có đủ bằng chứng đã kiểm tra trực tiếp để xếp chúng ngang với ba ứng viên trên cho đúng toàn bộ yêu cầu. Đặc biệt, sheet-metal unfolding, trích LRA/XYZ, hoặc import STEP để lập trình cắt ống thẳng không tự chứng minh bent-tube solid unbending.

### Cách kiểm chứng sản phẩm cho đúng yêu cầu

Đưa cho hãng hoặc chạy thử cùng một bộ STEP thực, gồm bend nhiều mặt phẳng, hai end notch khác nhau, lỗ xuyên hai thành và cut xiên. Yêu cầu lấy lại **file straight solid STEP**, sau đó nhập vào một CAD độc lập để đo và kiểm tra. Cần kiểm chứng:

- Hỗ trợ AP203 và AP214 ở cả chiều nhập và xuất; không chỉ xuất centerline hoặc bend data.
- Giữ cả mặt ngoài, mặt trong, cut faces, bevel và thành lỗ; không chỉ giữ đường contour phía ngoài.
- Góc quanh ống của feature trên các đoạn sau bend có đúng hay không.
- Có bật stretch compensation hoặc cut normalization không; ảnh hưởng cụ thể đến kích thước nào.
- Solid xuất ra kín, đúng đơn vị và đúng số body mong muốn.

## 3. STEP giữ cái gì?

Đối với STEP solid B-rep thường được xuất từ CAD, có thể dựa vào mặt, cạnh, vertex, trims và topology của hình học sau cùng. Không nên kỳ vọng có nguyên native feature tree như `Sweep1`, `Cut-Extrude2`, sketch constraints và lịch sử tạo hình. Không nên suy rộng rằng mọi biến thể của chuẩn STEP đều chỉ chứa B-rep; đây là giả định thực dụng cho các file đầu vào thông thường.

Vì vậy, yêu cầu khả thi nên là **giữ hình học tương ứng của feature**, thay vì hứa khôi phục đúng feature tree của phần mềm gốc. Một notch vẫn là một tập mặt/cạnh có thể chuyển nguyên vẹn dù không biết nó được tạo bằng cut-extrude hay Boolean nào.

OCCT có tài liệu chính thức cho đọc/ghi STEP AP203/AP214, geometry, topology và assembly; XDE hỗ trợ thêm metadata như màu và tên. Đây là cơ sở phù hợp để đánh giá một implementation dùng Open CASCADE. [S6]

## 4. Phép toán phù hợp

Các công thức dưới đây là **đề xuất kỹ thuật cho phạm vi đã chốt**, không phải thuật toán độc quyền được suy ra từ các sản phẩm.

### 4.1. Khôi phục đường tâm

Một bent tube lý tưởng, tiết diện tròn không đổi, thường có thể mô hình hóa bằng chuỗi:

`line → circular arc → line → circular arc → ...`

Trong B-rep canonical, các đoạn thẳng thường có mặt cylindrical, còn bend tròn thường có mặt toroidal. Các cặp mặt trong/ngoài, tính đồng trục, bán kính, bề dày và quan hệ tiếp giáp giúp xác định thân ống. Không được nhầm cylinder của một lỗ khoan với cylinder của thân ống.

Một số CAD exporter chuyển mặt analytic sang NURBS hoặc chia một mặt thành nhiều face. Khi đó cần canonical recognition hoặc fitting có kiểm soát sai số; không được mặc định mọi STEP đều có `cylinder/torus` sạch. Paper Bauer–Polthier là nguồn tham khảo gần cho khôi phục spine bằng line/arc từ dữ liệu mặt, dù đầu vào của paper là point cloud. [P1]

Với đầu bị notch, phải suy ra điểm đầu tham chiếu trên centerline bằng hình học thân ống hoặc một mặt chuẩn; không dùng khoảng cách giữa hai đầu ngoài cùng hay bounding box để thay chiều dài centerline.

### 4.2. Chiều dài khai triển

Với bend tròn lý tưởng thứ j:

\[
B_j=R_{c,j}\theta_j
\]

trong đó R_c là **centerline radius (CLR)**, theta tính bằng radian. Tổng chiều dài lý tưởng giữa hai station tham chiếu:

\[
L_{ideal}=\sum_i l_i+\sum_j R_{c,j}\theta_j.
\]

Nếu cần phôi phục vụ uốn thực tế, B_j phải được thay bằng bend allowance đã hiệu chuẩn cho material/tooling/process hoặc một model cơ học được xác nhận. Không thể khôi phục duy nhất stretch, springback hay chiều dài phôi thực từ STEP hình học sau cùng.

**Không áp dụng máy móc công thức sheet-metal `R_inner + K × wall_thickness` cho uốn cả ống tròn.** Chiều dày thành ống không phải toàn bộ chiều cao tiết diện chịu uốn; CLR, bán kính ngoài ống và wall thickness là những đại lượng khác nhau. TubeWorks công bố tooling calibration và stretch compensation, phù hợp với việc tách hình học lý tưởng khỏi hiệu chỉnh sản xuất. [S1]

### 4.3. Rigid transform đoạn thẳng và toàn bộ feature

Trên đoạn thẳng i, chọn:

- o_i: điểm đầu tham chiếu trên trục đoạn;
- t_i: unit tangent theo thứ tự từ đầu đã chọn đến cuối ống;
- e1_i, e2_i: hai vector đơn vị vuông góc với t_i, tạo frame thuận tay phải;
- S_i: station khai triển của o_i trên trục straight tube.

Mọi điểm p trên đoạn, kể cả các mặt của notch và lỗ, được chuyển về một straight tube có trục Z bằng:

\[
T_i(p)=
\begin{bmatrix}
e_{1,i}\cdot(p-o_i)\\
e_{2,i}\cdot(p-o_i)\\
S_i+t_i\cdot(p-o_i)
\end{bmatrix}.
\]

Tương đương `p_straight = Q_i p + b_i`, với Q_i là proper orthogonal rotation. Vì Q_i^T Q_i = I và det(Q_i)=+1, phép biến đổi giữ khoảng cách, góc, bán kính và độ dày của **toàn bộ hình học trên cùng đoạn thẳng**, tới sai số tính toán/kernel.

Điều này áp dụng cho hole, slot, fish-mouth notch, mặt cắt xiên và cut-extrude có hình dạng bất kỳ, miễn toàn bộ phần hình học cần giữ nằm trong đoạn được chuyển cứng. Lỗ xuyên hai thành được giữ bằng việc chuyển cả B-rep của đoạn, bao gồm thành lỗ, không chỉ một contour trên mặt ngoài.

### 4.4. Góc xoay quanh ống phải được vận chuyển xuyên các bend

Chỉ căn từng t_i về trục Z là chưa đủ: còn một bậc tự do roll quanh Z. Nếu chọn roll độc lập cho từng đoạn, khoảng cách giữa feature có thể đúng nhưng feature trên hai phía ống hoặc sau các bend nhiều mặt phẳng sẽ sai góc.

Nên chọn frame ban đầu và vận chuyển nó bằng **parallel transport / Bishop frame / rotation-minimizing frame (RMF)**, theo giả định pure bending và không có material twist bổ sung. Với bend tròn phẳng, có thể vận chuyển frame bằng phép quay chính xác quanh binormal của bend; không nhất thiết phải xấp xỉ số. RMF tổng quát và double reflection hữu ích khi mở rộng sang đường tâm phức tạp. [P2][P3]

Frenet frame không thuận tiện trên đoạn thẳng vì curvature bằng 0 làm normal không xác định. Khi thực hiện cần xử lý ổn định tại chỗ nối G1, bend 180 độ, vector gần song song và thứ tự đi dọc ống.

Mốc góc tuyệt đối của một ống tròn đối xứng là quy ước. Phải cố định đầu xuất phát, chiều trục và angular datum. STEP hình học đơn thuần không chứng minh lịch sử xoắn vật liệu thực trong các bend; nếu có twist phải bổ sung giả định hoặc dữ liệu sản xuất.

### 4.5. Ví dụ station

Giả sử hai đoạn thẳng dài 150 mm và 200 mm, nối bởi bend 90 độ, CLR = 75 mm:

\[
B=75\pi/2\approx117.810\text{ mm},\qquad
L_{ideal}\approx467.810\text{ mm}.
\]

Một feature cách điểm tiếp tuyến đầu đoạn thẳng thứ hai 30 mm sẽ nằm tại:

\[
S=150+117.810+30=297.810\text{ mm}.
\]

Toàn bộ feature đi theo cùng rigid transform của đoạn thứ hai. Hình dạng cục bộ giữ nguyên; góc quanh straight tube lấy theo transported frame. Ví dụ này dùng chiều dài centerline lý tưởng và chưa có stretch compensation.

## 5. Cách tạo lại solid thẳng

Luồng xử lý có thể đánh giá cho app:

```mermaid
flowchart LR
    A[STEP solid B-rep] --> B[Nhận dạng thân ống và centerline]
    B --> C[Tách đoạn thẳng và bend]
    C --> D[Tính station và vận chuyển frame]
    D --> E[Chuyển cứng các đoạn có feature]
    E --> F[Thay bend bằng đoạn ống thẳng]
    F --> G[Ghép và kiểm tra solid]
    G --> H[Export AP203 hoặc AP214]
```

Một cách phù hợp với phạm vi hiện tại là tách B-rep ở các ranh giới straight/bend, giữ nguyên các phần thẳng có cut, chuyển cứng chúng rồi thay mỗi bend bằng annular cylinder dài B_j. Ghép các phần thành solid kín và xuất STEP.

Không nhất thiết phải nhận dạng ngữ nghĩa đầy đủ mọi cut là hole, slot hay notch để giữ chúng: chuyển nguyên B-rep của đoạn có thể giữ hình học mà không dựng lại cut từ tên feature. Vẫn cần nhận dạng thân ống, ranh giới các đoạn và kiểm tra feature có vượt qua ranh giới bend hay không.

Các điểm phải xử lý khi hiện thực:

- Split theo vùng lân cận tương ứng, tránh dùng một cutting plane vô hạn làm cắt nhầm đoạn khác của ống gập gần nhau.
- Đặt tolerance theo đơn vị và độ chính xác file; kiểm soát sai số fitting và healing.
- Quản lý seams, split faces, B-spline trims, orientation và hình học inner/outer wall.
- Tạo solid kín đúng topology; không chỉ ghép mesh hoặc xuất shell hở.
- Nhận diện trường hợp không thuộc phạm vi: tee/branch, ống đổi tiết diện, elbow hàn ghép thay cho một ống uốn liên tục, feature lấn vào bend, hoặc flattening/ovalization thực tế.
- Không dùng chỉ UV unwrap contour rồi cắt lại theo phương radial nếu phải giữ mặt cắt xiên/bevel xuyên chiều dày; thao tác đó có thể đổi cut faces.

OCCT là nền tảng đáng đánh giá vì đã hỗ trợ STEP B-rep và modeling. Chưa kiểm tra binding, phiên bản hay API implementation cụ thể trong nghiên cứu này. Khi có PoC cần khóa version và kiểm tra trực tiếp tài liệu của version đó.

## 6. Papers gần vấn đề và giá trị sử dụng

| Paper | Nội dung liên quan | Giới hạn bằng chứng/phạm vi |
|---|---|---|
| **[P1] Ulrich Bauer, Konrad Polthier (2009), “Generating parametric models of tubes from laser scans”, Computer-Aided Design 41(10), 719–729. DOI: 10.1016/j.cad.2009.01.002.** | Khôi phục pipe gồm cylinder/torus, spine line/arc liên tục G1; LRA mô tả centerline. | Đã đọc PDF local 11 trang và đối chiếu ảnh. Pipeline ở PDF p3; Algorithm 1 p6; LRA p8. Đầu vào point cloud; LRA không chứa B-rep của cutout. Ưu tiên đọc analytic geometry từ STEP, dùng fitting làm fallback. |
| **[P2] Wenping Wang, Bert Jüttler, Dayue Zheng, Yang Liu (2008), “Computation of rotation minimizing frames”, ACM Transactions on Graphics 27(1), 1–18. DOI: 10.1145/1330511.1330513.** | RMF cho vận chuyển orientation; double reflection. | Đã khảo sát PDF local 18 trang và đối chiếu ảnh. Definition 1 p5, Table I p7, Theorem 4.3 p7–8, degeneracy p8. Nền tảng trực tiếp cho frame; không xử lý B-rep cut preservation hay STEP export. |
| **[P3] Richard L. Bishop (1975), “There is More than One Way to Frame a Curve”, The American Mathematical Monthly. DOI: 10.1080/00029890.1975.11993807.** | Nguồn nền tảng cho cách xây moving frame thay thế Frenet. | Đã kiểm tra metadata; chưa đọc toàn văn trong khảo sát này. Tham khảo nền tảng toán. |
| **[P4] S. Joshi, T. C. Chang (1988), “Graph-based heuristics for recognition of machined features from a 3D solid model”, Computer-Aided Design. DOI: 10.1016/0010-4485(88)90050-4.** | AAG biểu diễn face adjacency, hỗ trợ phân loại feature. | Đã đọc PDF local 9 trang và đối chiếu ảnh. Định nghĩa AAG PDF p2; giới hạn implementation p3/p8: polyhedral features/parts, curved faces cần mở rộng. Chưa phải recognizer áp dụng nguyên bản cho notch trên ống tròn. Không bắt buộc nhận dạng semantic feature để chuyển nguyên đoạn B-rep. |

Chưa xác minh được một paper mô tả đầy đủ đúng chuỗi yêu cầu `arbitrary imported STEP + all straight-segment features → straight valid STEP solid`. Không thể kết luận không có paper như vậy; các paper trên là nền tảng cho từng phần của bài toán, còn phần mềm thương mại đã cung cấp bằng chứng về workflow tương tự.

Không cần dùng inverse FEM cho phạm vi hiện tại. Nếu sau này có feature trong bend hoặc yêu cầu tính hình cắt bù để uốn thật ra đúng hình đích, đó là một bài toán khác, cần material/process data và kiểm chứng bằng mô phỏng hoặc thử nghiệm. Không thể hứa bảo toàn đồng thời mọi khoảng cách trên một bề mặt bend và biến nó thành cylinder thẳng bằng rigid transform.

Đối chiếu full text và công thức, số trang cụ thể: [Đọc ba paper gốc và áp dụng cho tube unbend](research-paper-review-tube-unbending.md). Hồ sơ nguồn, SHA-256, coverage và evidence: [survey package](surveys/tube-unbend-papers/README.md). Ba paper hỗ trợ từng thành phần; chưa kiểm chứng pipeline STEP end-to-end hoặc thuật toán độc quyền của TubeWorks.

## 7. Đánh giá tính khả thi và bước kiểm chứng kỹ thuật

**Khả thi cao về mô hình toán** cho một ống tròn liên tục, tiết diện không đổi, bend tròn lý tưởng, feature nằm hoàn toàn trên các đoạn thẳng. Chưa có cơ sở định lượng tỷ lệ tự động hóa cho STEP đa nguồn khi chưa có dataset.

Một PoC có giá trị cần dùng các mẫu sau: một bend và hai end notches; nhiều bend cùng mặt phẳng; nhiều bend khác mặt phẳng với holes trên các đoạn khác nhau; lỗ xuyên hai thành; slot và cut xiên; mô hình có mặt bị chia nhỏ hoặc NURBS; STEP AP203/AP214 từ ít nhất các exporter mà người dùng dự định hỗ trợ.

Các phép kiểm chứng cần thiết:

1. Giữ đúng OD/ID và hình học từng feature sau phép inverse rigid transform tương ứng. So sánh point/surface distance theo tolerance, không chỉ số face.
2. Station dọc ống và góc quanh trục đúng theo quy ước frame đã công bố.
3. Với pure geometric mode, kiểm tra round-trip straight → bent lý tưởng; không dùng round-trip để chứng minh bù uốn thực tế.
4. Solid kín/valid, đúng số body, không có self-intersection hoặc khe hở ở mối nối.
5. Export rồi re-import AP203/AP214 trong kernel/CAD độc lập; kiểm tra geometry, units và schema.

Chỉ nên đặt mục tiêu độ chính xác số cụ thể sau khi biết kích thước chi tiết, tolerance CAD đầu vào và nhu cầu sản xuất. Chưa có kết quả thực nghiệm để công bố trong lần research này.

## 8. Nguồn

- [S1] TubeWorks official product/features: https://www.tubeworkssoftware.com/
- [S2] TubeWorks official FAQ: https://www.tubeworkssoftware.com/faq/
- [S3] BLM GROUP ArTube official: https://www.blmgroup.com/software/artube
- [S4] ArTube EN manual, bản sao công khai trên Scribd, khoảng trang in 93–94: https://www.scribd.com/document/835722590/ArTube-EN
- [S5] Almacam Tube official: https://almacam.com/software/3d-cam/almacam-tube/
- [S6] OCCT STEP documentation: https://dev.opencascade.org/doc/overview/html/occt_user_guides__step.html (chuyển hướng sang occt3d.com tại lúc truy cập).
- [S7] DPS Today/DPS Software, “TubeWorks dodatek do gięcia rur w SOLIDWORKS”, năm 2018; nguồn và hai ảnh bent/straight do người dùng bổ sung: https://www.dpstoday.pl/tubeworks-by-3dcompound/
- [P1] DOI: https://doi.org/10.1016/j.cad.2009.01.002 ; abstract và bibliographic record: https://portal.fis.tum.de/de/publications/generating-parametric-models-of-tubes-from-laser-scans/
- [P2] DOI: https://doi.org/10.1145/1330511.1330513 ; metadata/abstract: https://api.crossref.org/works/10.1145/1330511.1330513
- [P3] DOI: https://doi.org/10.1080/00029890.1975.11993807
- [P4] DOI: https://doi.org/10.1016/0010-4485(88)90050-4

Các nguồn hãng ở S1–S6 và bài DPS Today ở S7 đã được đọc trực tiếp qua HTTP, không chỉ dựa vào đoạn kết quả tìm kiếm. Cặp ảnh ở S7 được quan sát từ ảnh người dùng đính kèm. Trang đối tác SOLIDWORKS cho TubeWorks được tìm thấy nhưng không tải thành công khi kiểm tra trực tiếp nên không dùng làm bằng chứng chính.

Đã tra notebook có liên quan `laser_tube_control_book` (ID `b9438774-8fa9-4a93-8d0b-99a18ee704db`); nguồn sẵn có chưa cung cấp workflow đúng yêu cầu. NotebookLM research được dùng để tìm nguồn bên ngoài; các khẳng định quan trọng được đối chiếu trang gốc hoặc metadata. Không sử dụng các công thức sheet-metal K-factor hay khẳng định export protocol thiếu bằng chứng từ báo cáo AI tổng hợp. Không import hàng loạt kết quả tìm kiếm vào notebook.

Evidence cards và các trích đoạn ngắn được lưu cùng thư mục tại `research-tube-unbend-source-extracts.json`.
