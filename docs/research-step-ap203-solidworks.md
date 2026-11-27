# STEP AP203 cho SOLIDWORKS và ứng dụng duỗi ống

Ngày nghiên cứu: 2026-11-15. Trạng thái: nghiên cứu định dạng và đề xuất exchange profile cho design spec; chưa triển khai hoặc chứng nhận conformance.

## 1. Yêu cầu mới và kết luận

- Mô hình đầu vào chủ yếu được thiết kế bằng SOLIDWORKS.
- Người dùng yêu cầu đầu ra **STEP AP203**. Đây là cập nhật thu hẹp yêu cầu đầu ra AP203/AP214 trước đây; AP214 không còn là đầu ra bắt buộc.
- Phạm vi hình học giữ nguyên: circular tube tiết diện không đổi, cut/notch/hole trên đoạn thẳng hoặc hai đầu, không đi vào bend.
- Chưa có STEP thực tế của người dùng để xác nhận edition/schema, phiên bản SOLIDWORKS và export settings đang dùng. Không suy schema chỉ từ phần mở rộng `.step` hoặc tên phần mềm.

**AP203 đủ khả năng trao đổi straight tube có cut dưới dạng exact solid B-rep.** Để yêu cầu kiểm chứng được, spec cần định nghĩa rõ AP203 schema/edition, representation, units, tọa độ, uncertainty và kiểm tra sau export. Chỉ ghi “file .step 203” chưa đủ: một STEP AP203 có thể chứa solid, surfaces, wireframe hoặc cấu trúc sản phẩm không có geometry. [S1][S2][S8]

Khuyến nghị cho MVP: **AP203 classic/edition-1-compatible, schema `CONFIG_CONTROL_DESIGN`, một tube solid B-rep mỗi file, output mm**. Đây là lựa chọn profile của app, không phải tất cả các giới hạn của ISO AP203, và chưa phải thiết kế đã được duyệt. AP203e2 cần được phân biệt khi đọc file nguồn; chưa đưa yêu cầu bảo toàn PMI/colors của e2 vào MVP.

## 2. Ba lớp tiêu chuẩn cần phân biệt

| Lớp | Vai trò | Ảnh hưởng tới app |
|---|---|---|
| ISO 10303-203 — AP203 | Nội dung mô hình trao đổi: configuration-controlled mechanical design, product/assembly và các cách biểu diễn hình học | Chọn đúng application schema và representation |
| ISO 10303-11 — EXPRESS | Ngôn ngữ định nghĩa entity, attribute, type, cardinality, WHERE/global rules | Entity graph phải phù hợp schema, không chỉ có cú pháp đọc được |
| ISO 10303-21 — Part 21 | Cách tuần tự hóa exchange structure thành clear-text STEP file | HEADER/DATA, tham chiếu `#id`, encoding chuỗi, dấu phân cách |

Edition của AP203 và edition của Part 21 là hai khái niệm độc lập. Ví dụ mẫu AP203e2 được kiểm tra vẫn dùng `FILE_DESCRIPTION(...,'2;1')`; chuỗi `2;1` không có nghĩa AP203 edition 2. [S1][S7][S9]

Toàn văn ISO có bản quyền và thường cần mua. Lần nghiên cứu này đối chiếu tài liệu công khai, EXPRESS listings, implementation source và file mẫu; **không tuyên bố đã đọc đầy đủ mọi điều khoản normative**. Trang ISO Part 21:2002 truy cập được, xác nhận bản này đã được thay bằng 2016; trang ISO AP203:2011 và Part 21:2016 trả HTTP 403. Thông tin AP203:2011 được đối chiếu qua Library of Congress. [S1][S10][S11]

## 3. AP203 classic khác AP203e2

| Nội dung | AP203 classic | AP203e2 |
|---|---|---|
| Schema đã đối chiếu | `CONFIG_CONTROL_DESIGN` | `AP203_CONFIGURATION_CONTROLLED_3D_DESIGN_OF_MECHANICAL_PARTS_AND_ASSEMBLIES_MIM_LF` |
| HEADER thực tế | Mẫu block ghi schema classic và AP definition năm 1994 | Mẫu CATIA ghi schema e2 kèm object identifier `{ 1 0 10303 403 2 1 2 }` |
| Geometry B-rep | Có | Có |
| Color/PMI | Không đặt thành yêu cầu trong profile classic | Nguồn mẫu e2 thể hiện colors, associative/presentation PMI |

Nguồn SOLIDWORKS Help nói AP203 không có color implementation, trong khi STEP Tools có mẫu AP203e2 chứa màu. Vì vậy không mở rộng phát biểu đó thành “mọi edition AP203 đều không có màu”. [S2][S7][S9]

EXPRESS classic tải từ STEPcode là **bản modified AP203 Amendment 1**, có chú thích sửa một nhánh IF không làm thay đổi behavior; không coi đây là bản PDF ISO nguyên gốc. Schema e2 của repo là MIM long form. Cả hai là nguồn đối chiếu kỹ thuật, không thay cho văn bản normative khi cần chứng nhận chính thức. [S5][S6]

## 4. Cấu trúc file Part 21

Với profile legacy thông dụng, file có dạng bao ngoài:

```text
ISO-10303-21;
HEADER;
FILE_DESCRIPTION(('Tube unbend AP203 export'),'2;1');
FILE_NAME('tube_straight.step','2026-11-15T12:00:00',
          ('Author'),('Organization'),'Exporter version','tube_works','');
FILE_SCHEMA(('CONFIG_CONTROL_DESIGN'));
ENDSEC;
DATA;
/* Entity graph đầy đủ của product, context, geometry và topology nằm ở đây. */
ENDSEC;
END-ISO-10303-21;
```

Đây là **sơ đồ cấu trúc**, không phải file tube hoàn chỉnh để đem import: phần DATA đã được lược bỏ. Ba entity HEADER đầu tiên bắt buộc theo thứ tự `FILE_DESCRIPTION`, `FILE_NAME`, `FILE_SCHEMA`. [S1][S4]

Các quy tắc quan trọng khi kiểm tra:

- Entity instance được định danh bằng `#` và chữ số; entity có thể tham chiếu instance xuất hiện sau. Không giả định file được sắp theo thứ tự dependency.
- `;` kết thúc entity/record, không phải mỗi dòng là một entity. Entity có thể trải trên nhiều dòng.
- Có simple entity instance và complex entity instance, ví dụ một unit hoặc representation context kế thừa nhiều type.
- `$` biểu thị giá trị không được cung cấp; `*` dùng cho omitted/derived parameter theo mapping schema. Hai ký hiệu không hoán đổi tùy ý.
- `.T.`/`.F.` là Boolean encoding; `.U.` có ý nghĩa với kiểu LOGICAL. `.MILLI.`/`.METRE.` là enumeration values.
- String dùng dấu nháy đơn; dấu nháy đơn bên trong được nhân đôi. Cần xử lý Unicode escapes như `\X2\...\X0\` theo phiên bản Part 21/exporter.
- Bản Part 21 mới có thể có nhiều DATA sections, ANCHOR/REFERENCE/signatures hoặc packaging. MVP đề xuất một file độc lập, một DATA section, không phụ thuộc external reference. Đây là giới hạn profile của app.

Không viết parser hình học bằng regex hoặc sửa tay entity graph. OCCT reader/writer chịu trách nhiệm EXPRESS/STEP translation; kiểm tra text header chỉ là preflight. [S1][S4][S12]

**Conformance Class 6 của AP203 advanced B-rep** được STEP Tools nhắc trong thư viện mẫu khác với syntactical conformance của Part 21. Không dùng `FILE_DESCRIPTION` làm bằng chứng file có solid B-rep. [S8]

## 5. Hình học và topology của tube có cuts được lưu thế nào

Đường liên kết điển hình, lược bớt các context và metadata phụ:

```text
PRODUCT / PRODUCT_DEFINITION
  → PRODUCT_DEFINITION_SHAPE
  → SHAPE_DEFINITION_REPRESENTATION
  → ADVANCED_BREP_SHAPE_REPRESENTATION
  → MANIFOLD_SOLID_BREP
  → CLOSED_SHELL
  → ADVANCED_FACE
  → FACE_OUTER_BOUND / FACE_BOUND
  → EDGE_LOOP → ORIENTED_EDGE → EDGE_CURVE
  → VERTEX_POINT → CARTESIAN_POINT
```

Đây là đồ thị tham chiếu, không phải thứ tự bắt buộc trong file. Face còn tham chiếu support surface; edge curve tham chiếu đường hình học. Classic EXPRESS quy định `manifold_solid_brep.outer : closed_shell`, và có subtype `brep_with_voids` cho các void shells. [S5][S8]

Các surface/curve liên quan:

- `CYLINDRICAL_SURFACE`: thân thẳng lý tưởng, bán kính và placement.
- `TOROIDAL_SURFACE`: bend tròn lý tưởng, major/minor radius và placement. Với carrier tube lý tưởng tương ứng, major radius cho CLR; phải kiểm tra hình học và trimming trước khi dùng.
- `PLANE`, các conic/line và swept surfaces: mặt đầu, mặt cắt hoặc support geometry khác.
- `B_SPLINE_SURFACE_WITH_KNOTS`, rational B-splines, B-spline curves: hợp lệ trong advanced B-rep; không thể coi chúng là lỗi format.
- `PCURVE`, `SURFACE_CURVE`/`SEAM_CURVE` khi có: biểu diễn curve trên support surface và seam của mặt periodic.

`ADVANCED_FACE.same_sense`, `EDGE_CURVE.same_sense`, `ORIENTED_EDGE.orientation`, `FACE_BOUND.orientation` có vai trò khác nhau. Không được lấy hướng tham số của cylinder hoặc thứ tự edge tùy ý làm chiều đi vật liệu/chiều centerline. [S5][S12]

**Cut không nhất thiết là một entity tên “Cut-Extrude”.** Với solid exchange thông thường, kết quả cut nằm trong các trimmed faces, loops, cut faces và connectivity của solid. Một notch mở vào đầu có thể thay đổi outer boundary thay vì tạo inner loop độc lập. Qua seam/split faces, một lỗ cũng không nhất thiết tương ứng đúng một loop trên một face.

Do đó engine phải chuyển toàn bộ B-rep của đoạn thẳng có cut, gồm inner/outer/cut faces. Chỉ lấy contour mặt ngoài rồi recut theo hướng radial có thể đổi bevel hoặc cut xiên. Không yêu cầu khôi phục native SOLIDWORKS feature tree; “giữ feature” trong app nghĩa là giữ geometry và vị trí/hướng tương ứng.

**Tube hở hai đầu vẫn có thể là closed solid B-rep.** Closed shell bao kín *vùng vật liệu*: mặt trong, mặt ngoài, các mặt đầu và các mặt cắt của lỗ/notch phải nối hợp lệ. Không bịt lòng ống để làm solid. Với ống thông suốt, khoảng không trong lòng nối với bên ngoài; không mặc định mỗi tube phải có một enclosed-void shell.

## 6. Units, uncertainty và coordinate systems

Đơn vị thuộc representation context, không lấy từ tên file hoặc GUI SOLIDWORKS. [S2][S5][S12]

Ví dụ unit mm, đây là một entity riêng trong DATA:

```text
#100=(LENGTH_UNIT()NAMED_UNIT(*)SI_UNIT(.MILLI.,.METRE.));
```

`GLOBAL_UNIT_ASSIGNED_CONTEXT` liên kết length/plane-angle/solid-angle units. `CONVERSION_BASED_UNIT` có thể định nghĩa inch hoặc degree qua conversion factor. Mẫu classic đã đọc dùng mm và degree; mẫu e2 dùng inch cho length context, đồng thời vẫn có mm làm cơ sở conversion. Vì vậy tìm thấy một `SI_UNIT(.MILLI.,.METRE.)` trong file **không đủ kết luận mọi tọa độ đang là mm**. [S8][S9]

`UNCERTAINTY_MEASURE_WITH_UNIT` và `GLOBAL_UNCERTAINTY_ASSIGNED_CONTEXT` cung cấp uncertainty cho representation. Đây không tự động là manufacturing tolerance hoặc độ chính xác đạt được của app. OCCT có thể tạo vertex/edge/face tolerances khác nhau trong transfer/healing; không ép mọi entity về đúng một con số đọc từ header/context. [S12]

Đề xuất spec:

1. Đọc units/context qua translator; chuẩn hóa internal length sang mm, góc nội bộ sang radian.
2. Lưu unit nguồn, scale conversion, uncertainty nguồn và tolerance thực sau import.
3. Tách tolerance nhận dạng analytic/fitting, topology/healing, Boolean và acceptance đo output. Không đặt một epsilon chung cho mọi phép toán.
4. Output mm và khai báo unit đúng; quy đổi số liệu thay vì chỉ sửa unit label.
5. Chưa đặt giá trị sai số nghiệm thu cụ thể khi chưa có kích thước chi tiết và STEP mẫu.

`AXIS2_PLACEMENT_3D` gồm location, axis và ref_direction; hai direction có thể optional theo schema. Với assembly cần xử lý đầy đủ placement/mapping qua các representation relationships, không cộng tọa độ thô từ nhiều component. Profile MVP đề xuất export một part/tube đã resolve placement. Angular datum của tube thẳng vẫn là quy ước ứng dụng cần công bố, không tự xuất hiện từ AP203. [S3][S5][S8]

## 7. SOLIDWORKS: các hành vi đã xác minh

Tài liệu SOLIDWORKS Help 2026 và đối chiếu 2019 xác nhận: [S2][S3]

| Tùy chọn/hành vi | Kết luận cho spec |
|---|---|
| Output as Solid/Surface geometry | Cài đặt nguồn ưu tiên, nhưng vẫn phải kiểm tra nhập được solid; tùy chọn này có thể xuất surface bodies |
| Wireframe / Export sketch entities | Không đủ cho solid unbend; sketches không thay thế vật liệu và cut faces |
| Split periodic faces | Có thể tách cylinder thành hai mặt. Nhận dạng theo cùng support geometry, trimming và connectivity, không đếm một mặt bằng một segment |
| Output coordinate system | Có thể thay đổi pose khi export; default được Help mô tả là không áp transform bổ sung |
| Export unit of length | Không mặc định mọi file SOLIDWORKS là mm |
| STEP configuration data | Metadata cấu hình; không đồng nghĩa native sketch/feature history |
| Assembly components as separate files | Có thể có external files; MVP ưu tiên một part/file độc lập. Help cảnh báo assembly cut features không được xuất khi có nhiều instances của cùng component trong chế độ này |
| Export có serious translation errors | SOLIDWORKS vẫn có thể hoàn tất export và tạo `.err`; “đã có file” không chứng minh hình học đầy đủ |

**Đính chính nguồn:** chưa tìm thấy tùy chọn “export toàn bộ mặt thành B-spline” trong trang STEP Export Options chính thức đã đọc. Không đưa nhận định đó thành yêu cầu cấu hình SOLIDWORKS. B-spline vẫn là kiểu hình học STEP hợp lệ và cần policy hỗ trợ/fallback riêng.

Chưa biết phiên bản SOLIDWORKS thực tế của người dùng. Các lựa chọn UI phải đối chiếu trên phiên bản đó khi có file mẫu; không lấy Help 2026 làm bằng chứng tất cả bản cũ có mọi tùy chọn giống nhau.

## 8. Profile đầu ra đề xuất để đưa vào design spec

Các dòng dưới là **APP PROPOSAL**, không phải toàn bộ các điều kiện conformance của ISO.

| Thuộc tính | Yêu cầu đề xuất |
|---|---|
| Encoding | STEP Part 21 clear text độc lập, một DATA section, không external references |
| Application schema | AP203 classic, `CONFIG_CONTROL_DESIGN`; kiểm tra schema sau ghi |
| Product | Một straight tube part, một connected valid solid mỗi job/file |
| Representation | Advanced solid B-rep, curved/trimmed surfaces được giữ; không xuất wireframe, faceted approximation hoặc open shell làm kết quả thành công |
| Units | mm; internal angles radian; unit graph output phải nhất quán |
| Output pose | Centerline về +Z, đầu xuất phát và angular datum được lưu trong job/report; chi tiết quy ước sẽ chốt trong design |
| Cuts | Giữ cả cut faces xuyên chiều dày, local geometry, developed station và clocking theo frame đã chọn |
| Metadata | Tên part/output, exporter/version, timestamp phù hợp; kernel tạo đủ product/context graph. Không sửa header file AP214 thành AP203 để giả chuyển định dạng |
| Tolerance | Khai báo uncertainty có căn cứ theo chất lượng output; không dùng uncertainty nhỏ để tuyên bố độ chính xác chưa đo |
| Feature tree, colors, PMI | Không cam kết native SOLIDWORKS history hoặc e2 PMI/colors trong profile classic |
| Ngoài phạm vi | Feature vào bend, branch/tee, đổi tiết diện và compensation vật liệu không được âm thầm xử lý như case được hỗ trợ |

Input chủ yếu từ SOLIDWORKS không đồng nghĩa chỉ được nhận một chuỗi schema: phải preflight actual `FILE_SCHEMA`. AP203e2/AP214 nguồn có thể được OCCT hỗ trợ, nhưng mức hỗ trợ sản phẩm và báo lỗi cần chốt trong design, không mặc nhiên nhận mọi kiểu STEP mà kernel đọc được.

## 9. OCCT và Macad.Occt: cấu hình cần kiểm chứng

Source đối chiếu OCCT **V7_9_3**, tag trỏ commit `a016080bf6738d6aeae020badee4e888ad1540a5`. Đây là bản kiểm tra implementation, **không phải quyết định chọn version cho sản phẩm hoặc xác nhận version nằm trong Macad**. [S13]

- `STEPControl_Controller.cxx` khởi tạo `write.step.schema` với các lựa chọn AP203/AP214/AP242; mặc định trong source này là **AP214IS**. Vì vậy bắt buộc cấu hình AP203 tường minh.
- `StepAP214_Protocol.cxx` trả `CONFIG_CONTROL_DESIGN` khi WriteSchema=AP203. Tên package StepAP214 không có nghĩa nó chỉ xử lý AP214.
- `write.step.unit` có MM và các unit khác; default source là MM. App vẫn phải đặt và xác minh, thay vì dựa vào state/default của process.
- `STEPControl_Reader` có `FileUnits`, `SetSystemLengthUnit` và `SystemLengthUnit` trong header đã đọc.
- `STEPControl_Writer` có `Transfer` với `STEPControl_ManifoldSolidBrep`, `SetTolerance`, `Model(newone)` và các overload nhận `DESTEP_Parameters` trong version này. `SetTolerance` chỉ ghi uncertainty cho lần transfer tiếp, không chứng minh shape đã đạt tolerance đó.
- Hướng dẫn legacy dùng `Interface_Static`; cần khởi tạo controller, đặt params trước transfer/model initialization đúng thứ tự. Ưu tiên parameter object/session phù hợp version; nếu dùng global params phải serialize CAD jobs hoặc cô lập worker, tránh job khác thay đổi schema/units.
- Macad bridge hiện có không được coi là đã expose đầy đủ các API nói trên. Cần thử build bridge tối thiểu và AP203 output trước khi chốt interop API.

Tài liệu OCCT 7.9.0 và source V7_9_3 có khác biệt về default schema: documentation liệt kê AP214CD, source đặt AP214IS. Chọn cấu hình tường minh và kiểm tra file thật; không suy default từ tài liệu cũ. Không cài/build/chạy OCCT trong nghiên cứu này. [S12][S13]

## 10. Kiểm tra đúng format và đúng hình học là hai tầng

1. **Syntax/schema:** HEADER hợp lệ, đúng schema classic, entity/attribute/reference phù hợp EXPRESS, không thiếu dependency. NIST STEP File Analyzer có thể hỗ trợ phát hiện basic syntax/entity errors; tài liệu NIST không coi nó là chứng nhận đầy đủ mọi ràng buộc và chất lượng hình học. [S14]
2. **Kernel topology:** import lại thành đúng một solid hợp lệ, closed material boundary, không free boundaries sai, không mất cut hoặc tạo body thừa.
3. **Geometry:** units/scale, OD/ID, station, clocking và cut-face geometry đạt acceptance tolerance. Dùng inverse rigid transform để so sánh nguyên đoạn cut-bearing; không dùng face count làm tiêu chí bảo toàn.
4. **Interoperability:** mở lại trong SOLIDWORKS, chạy Import Diagnostics khi phù hợp và xác nhận solid/cuts; thêm reader độc lập để giảm nguy cơ cùng kernel che cùng lỗi. OCCT→OCCT round-trip là kiểm tra cơ bản, chưa đủ chứng minh trao đổi đa CAD.

Dataset PoC cần có STEP SOLIDWORKS với periodic-face split bật/tắt, mm/inch, một/nhiều bend khác mặt phẳng, end notches, xuyên hai thành, bevel/cut xiên. Thêm ca lỗi wireframe/surface-only, multiple bodies, thiếu external reference và feature vào bend để xác nhận app từ chối/báo đúng lý do.

Các file mẫu công khai lần này chỉ được đọc text để kiểm tra schema, units và entity graph; **không phải dataset tube và chưa qua geometry validation trong project**.

## 11. Nguồn và provenance

- **S1** Library of Congress, [STEP-file ISO 10303-21](https://www.loc.gov/preservation/digital/formats/fdd/fdd000448.shtml): Part 21/EXPRESS/AP, mandatory HEADER, editions, encoding.
- **S2** SOLIDWORKS 2026, [Step Files](https://help.solidworks.com/2026/english/SolidWorks/sldworks/c_STEP_Files.htm): body/wireframe, units, AP203/AP214, configuration data.
- **S3** SOLIDWORKS 2026, [STEP Export Options](https://help.solidworks.com/2026/english/SolidWorks/sldworks/HIDD_EXPORT_OPTIONS_STEP.htm); đối chiếu [2019](https://help.solidworks.com/2019/english/SolidWorks/sldworks/HIDD_EXPORT_OPTIONS_STEP.htm).
- **S4** STEPcode, [Part 21:2002 grammar](https://github.com/stepcode/stepcode/blob/24783b448511b8f6bce2829286a3f00015430236/doc/iso-10303-21--2002.bnf), và STEP Tools [Part 21 edition-3 final draft](https://www.steptools.com/stds/step/IS_final_p21e3.html). Draft không phải bản ISO đã mua.
- **S5** STEPcode, [AP203 Amendment 1 EXPRESS, modified](https://github.com/stepcode/stepcode/blob/24783b448511b8f6bce2829286a3f00015430236/data/ap203/ap203.exp): schema, geometry/topology, units và rules.
- **S6** STEPcode, [AP203e2 MIM long form](https://github.com/stepcode/stepcode/blob/24783b448511b8f6bce2829286a3f00015430236/data/ap203e2/ap203e2_mim_lf.exp).
- **S7** STEP Tools, [AP203e2 samples](https://www.steptools.com/docs/stpfiles/ap203e2/index.html): color/PMI.
- **S8** STEP Tools, [AP203 samples](https://www.steptools.com/docs/stpfiles/ap203/index.html), [block.stp](https://www.steptools.com/docs/stpfiles/ap203/block.stp): classic schema, CC6/class5/class2, sample units và topology.
- **S9** STEP Tools, [123Block_Color.stp](https://www.steptools.com/docs/stpfiles/ap203e2/123Block_Color.stp): e2 schema có OID, inch context, style entities, Part 21 `2;1`.
- **S10** ISO, [ISO 10303-21:2002](https://www.iso.org/standard/33713.html): edition/publication/status; chỉ đọc trang catalogue.
- **S11** STEP Tools, [Getting STEP Documents](https://www.steptools.com/stds/step/isodocs.html): bản quyền ISO và EXPRESS listings.
- **S12** OCCT, [STEP user guide 7.9.0](https://dev.opencascade.org/doc/occt-7.9.0/overview/html/occt_user_guides__step.html): translation, precision/tolerance, entity mapping, units.
- **S13** OCCT source V7_9_3: [Controller](https://github.com/Open-Cascade-SAS/OCCT/blob/a016080bf6738d6aeae020badee4e888ad1540a5/src/STEPControl/STEPControl_Controller.cxx), [Protocol](https://github.com/Open-Cascade-SAS/OCCT/blob/a016080bf6738d6aeae020badee4e888ad1540a5/src/StepAP214/StepAP214_Protocol.cxx), [Reader](https://github.com/Open-Cascade-SAS/OCCT/blob/a016080bf6738d6aeae020badee4e888ad1540a5/src/STEPControl/STEPControl_Reader.hxx), [Writer](https://github.com/Open-Cascade-SAS/OCCT/blob/a016080bf6738d6aeae020badee4e888ad1540a5/src/STEPControl/STEPControl_Writer.hxx).
- **S14** NIST, [STEP File Analyzer and Viewer](https://www.nist.gov/services-resources/software/step-file-analyzer-and-viewer): supported APs và phạm vi basic syntax checks.

Đã hỏi notebook `laser_tube_control_book` trước khi đối chiếu web, conversation `10dc5f93-70e6-43b2-bb61-03156fe9ae0a`, sources `92f26c71-38b9-4728-96f8-421d494fae69`, `0d7d0dff-8ca8-4222-890e-683ca1cb74ef`, `6984c971-0bad-4f08-a84b-beaa6012c76e`. Các nguồn notebook chủ yếu là OCCT 7.2/general geometry, không đủ để kết luận SOLIDWORKS hoặc exact schema. Không dùng các suy diễn của câu trả lời AI về AP203 conformance, Frenet frame hoặc outer-contour-only preservation làm yêu cầu.

Snapshots, extracted text và manifests SHA-256: [research-step203-sources](research-step203-sources/research-step203-source-urls-manifest.json). Raw SOLIDWORKS chứa Next.js JSON; extractor đọc `pageProps.helpContentData.helpText` để lấy đúng nội dung article. HTTP 200 nhưng nội dung không hữu ích (search pages, BSI Product not found) không dùng làm bằng chứng. Giữ logs của các nguồn lỗi/không hữu ích để truy vết.

Kiểm tra integrity của 35 snapshots đã tải, source anchors và local links được ghi tại [RESEARCH_QA.json](research-step203-sources/RESEARCH_QA.json); đây là QA tài liệu, không phải kiểm định hình học hoặc chứng nhận ISO.

Không thay đổi PDF gốc, không thực thi code tải về, không cài CAD dependency, không tạo kết quả unbend, không tác động controller hoặc máy thật.
