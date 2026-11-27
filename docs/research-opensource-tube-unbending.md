# Open-source làm nền cho STEP tube unbending

Ngày kiểm tra trực tiếp GitHub: **2026-11-15**. Yêu cầu: bent circular tube STEP → straight **solid STEP AP203/AP214**, giữ toàn bộ geometry của notch, hole và cut trên straight segments/hai đầu.

## 1. Kết luận và lựa chọn đề xuất

**Cập nhật sau khi user làm rõ host C# WPF:** khuyến nghị nền sản phẩm chuyển sang **OCCT + .NET bridge, ưu tiên đánh giá/tái sử dụng Macad.Occt từ Macad3D**, thay vì Python làm nền mặc định. Xem [đánh giá standalone và controller WPF](research-dotnet-wpf-base.md). Hai hướng Python/FreeCAD dưới đây giữ lại như kết quả khảo sát trước khi có ràng buộc tích hợp này.

**Có thể xây trên nền open-source; không cần viết CAD kernel, STEP parser/writer hay Boolean engine từ đầu.** Trong các repo và nguồn công khai đã kiểm tra, chưa xác minh được một repo có source hoàn chỉnh cho đúng toàn pipeline tube unbend + cut preservation + straight solid STEP export. Kết luận này giới hạn trong phạm vi khảo sát, không phải chứng minh không có repo như vậy.

Hai hướng phát triển hợp lý:

1. **App standalone:** OCP + một lớp tiện ích như CadQuery, dùng trực tiếp OCCT API ở các bước cần kiểm soát topology. Đây là lựa chọn ưu tiên nếu mục tiêu là app riêng, batch processing hoặc tích hợp vào sản phẩm khác.
2. **Chứng minh thuật toán trong giao diện CAD sẵn có:** tạo một FreeCAD workbench bằng Python. Tận dụng viewport, chọn face/edge, cây model, STEP import/export; viết module duỗi ống riêng. Đây là lựa chọn ưu tiên nếu muốn giảm phần UI cần xây trong PoC.

Đây là đề xuất kiến trúc từ source review; chưa cài/chạy/build các repo hoặc thử unbend STEP trong khảo sát này. Không có cơ sở để ước lượng tỷ lệ phần trăm code tái sử dụng hoặc thời gian phát triển khi chưa có dataset.

## 2. Repo đáng dùng và phần có thể tái sử dụng

| Repo | Code/capability đã kiểm tra | Vai trò trong app | License của phần đã kiểm tra |
|---|---|---|---|
| [Open-Cascade-SAS/OCCT](https://github.com/Open-Cascade-SAS/OCCT) | STEP exchange, B-rep surface access, splitting, transform, validity; có công cụ thử chuyển B-spline/Bezier về analytic surface theo tolerance | CAD kernel nền tảng; lựa chọn C++ trực tiếp nếu cần | LGPL-2.1 với OCCT exception |
| [CadQuery/OCP](https://github.com/CadQuery/OCP) | README xác định đây là thin Python binding cho OCCT; không bổ sung chức năng ngoài kernel | Truy cập OCCT từ Python | Binding/config Apache-2.0; OCCT headers/kernel có license riêng LGPL-2.1 + exception |
| [CadQuery/cadquery](https://github.com/CadQuery/cadquery) | `importStep`, `exportStep`, `geomType`, `split`, `transformShape`, `isValid` đã xem source | Lớp tiện ích cho PoC và xử lý solid; gọi OCP cho nhu cầu thấp hơn | Apache-2.0 của CadQuery; giữ nguyên nghĩa vụ dependency |
| [gumyr/build123d](https://github.com/gumyr/build123d) | Python CAD library trên OCP; có STEP import/export; dependency rõ trong pyproject | Thay thế lớp tiện ích CadQuery; không cần dùng cả hai | Apache-2.0; kernel/dependency riêng |
| [FreeCAD/FreeCAD](https://github.com/FreeCAD/FreeCAD) | Có STEP reader, shape transform, `BOPTools.SplitAPI.slice` và generalFuse trong code; GUI/Part framework sẵn có | Host app để viết workbench cho PoC | Chủ yếu LGPL-2.1-or-later; kiểm tra theo file/component khi phân phối |
| [tpaviot/pythonocc-core](https://github.com/tpaviot/pythonocc-core) và [pythonocc-demos](https://github.com/tpaviot/pythonocc-demos) | Python binding khác cho OCCT; demo nhận dạng mặt STEP, splitter và STEP AP203 exporter | Nguồn ví dụ cụ thể, hoặc chọn làm binding thay OCP | Core LGPL-3.0; các demo đã mở có header LGPL-3.0-or-later |
| [CadQuery/AnalysisSitus](https://github.com/CadQuery/AnalysisSitus) | `asiAlgo_AAG.h/.cpp`, feature adjacency, graph inspection; header dẫn trực tiếp paper Joshi–Chang 1988 | Tham khảo C++ cho face graph và nhận dạng, nếu cần | BSD 3-clause style trong LICENSE/header đã đọc; các dependency riêng |

Các tên ở trên không phải bảy CAD kernel độc lập: OCP, CadQuery, build123d, pythonocc và FreeCAD đều kết nối tới OCCT theo cách khác nhau. Tránh trộn object types/binary dependencies giữa OCP, pythonocc và FreeCAD trong cùng một pipeline khi chưa có adapter rõ ràng.

## 3. Các file code sát bài toán nhất

### CadQuery: đủ các thao tác nền, chưa có tube unbend

Source đã đối chiếu ở commit `b3f9afd4f39cbd856d0c46aa30aa37b714b8f6cb`:

- [STEP importer](https://github.com/CadQuery/cadquery/blob/b3f9afd4f39cbd856d0c46aa30aa37b714b8f6cb/cadquery/occ_impl/importers/__init__.py): `importStep`.
- [Shape operations](https://github.com/CadQuery/cadquery/blob/b3f9afd4f39cbd856d0c46aa30aa37b714b8f6cb/cadquery/occ_impl/shapes.py): `geomType` nhận biết CYLINDER/TORUS khi underlying surface thuộc loại đó; `split` gọi `BRepAlgoAPI_Splitter`; `transformShape` dùng `BRepBuilderAPI_Transform`; `isValid` gọi `BRepCheck_Analyzer`; `exportStep` dùng `STEPControl_Writer`.

`transformShape` là lựa chọn phù hợp cho rigid motion. Source cảnh báo `transformGeometry` có thể chuyển line/circle thành spline và còn cho phép skew/stretch; đó không phải thao tác mặc định để giữ nguyên feature hình học trong phạm vi hiện tại.

**Không nên mặc định `exportStep` cấp cao đã chọn đúng AP203/AP214.** Đoạn source đã mở thiết lập pcurves, precision và units, nhưng không cung cấp tham số schema tường minh trong chính method này. PoC cần cấu hình writer/schema theo OCCT version rồi kiểm tra header và re-import file kết quả.

### pythonocc-demos: ví dụ nhỏ dễ học và chuyển ý tưởng

Source tại commit `0bbdf10e716222370ad300e4bb88994e7d9fb5cb`:

| File | Phần có thể học/dùng lại | Giới hạn |
|---|---|---|
| [core_geometry_face_recognition_from_stepfile.py](https://github.com/tpaviot/pythonocc-demos/blob/0bbdf10e716222370ad300e4bb88994e7d9fb5cb/examples/core_geometry_face_recognition_from_stepfile.py) | Đọc STEP, duyệt face, lấy plane/cylinder và axis | Implementation demo chỉ xử lý một số surface types; phần khác còn TODO. Không phải tube-body recognizer hoặc full feature recognition. |
| [core_geometry_recognize_feature.py](https://github.com/tpaviot/pythonocc-demos/blob/0bbdf10e716222370ad300e4bb88994e7d9fb5cb/examples/core_geometry_recognize_feature.py) | Phân biệt planar/cylindrical/B-spline surface | Tên file không chứng minh đã nhận dạng đầy đủ hole/slot/notch theo semantics. |
| [core_topology_splitter.py](https://github.com/tpaviot/pythonocc-demos/blob/0bbdf10e716222370ad300e4bb88994e7d9fb5cb/examples/core_topology_splitter.py) | Cách dùng `BOPAlgo_Splitter` với argument/tool | Demo face/edge; không chứng minh tự tách được mọi bent tube solid. |
| [core_export_step_ap203.py](https://github.com/tpaviot/pythonocc-demos/blob/0bbdf10e716222370ad300e4bb88994e7d9fb5cb/examples/core_export_step_ap203.py) | Ví dụ chọn `write.step.schema = AP203`, transfer shape và kiểm tra write status | Cú pháp binding phải đối chiếu version; OCP và pythonocc khác namespace và một số tên static methods. |

Các demo có thể rút ngắn phần học API, nhưng cần chỉnh theo binding/version đã chọn; chưa chạy thử trong workspace.

### OCCT: có sẵn một phần canonical recognition

Đã đọc [GeomConvert_SurfToAnaSurf.hxx](https://github.com/Open-Cascade-SAS/OCCT/blob/4dbfdcc448c0b3e565488afcd626c84483172db9/src/ModelingData/TKGeomBase/GeomConvert/GeomConvert_SurfToAnaSurf.hxx). Class cung cấp `ConvertToAnalytical` với tolerance, phục vụ trường hợp B-spline/Bezier có thể xấp xỉ bằng analytic surface; có thông tin deviation của phép chuyển đổi.

Đây là phần đáng đánh giá trước khi tự viết toàn bộ surface fitting. Tuy nhiên, chuyển một underlying surface không tự xử lý mọi trimmed face/topology, không nhận dạng carrier tube hoàn chỉnh và không bảo đảm mọi NURBS input sẽ chuyển được. Khả năng expose và signature trong binding được chọn phải kiểm tra ở PoC.

Các primitive khác đã đối chiếu trong source OCCT: [BRepAlgoAPI_Splitter](https://github.com/Open-Cascade-SAS/OCCT/blob/4dbfdcc448c0b3e565488afcd626c84483172db9/src/ModelingAlgorithms/TKBO/BRepAlgoAPI/BRepAlgoAPI_Splitter.hxx), [BRepBuilderAPI_Transform](https://github.com/Open-Cascade-SAS/OCCT/blob/4dbfdcc448c0b3e565488afcd626c84483172db9/src/ModelingAlgorithms/TKTopAlgo/BRepBuilderAPI/BRepBuilderAPI_Transform.hxx), [BRepCheck_Analyzer](https://github.com/Open-Cascade-SAS/OCCT/blob/4dbfdcc448c0b3e565488afcd626c84483172db9/src/ModelingAlgorithms/TKTopAlgo/BRepCheck/BRepCheck_Analyzer.hxx).

### Analysis Situs: liên hệ trực tiếp với paper AAG

[asiAlgo_AAG.h](https://github.com/CadQuery/AnalysisSitus/blob/f3b379ca9158325a21e50fefba8133cab51d9cd9/src/asiAlgo/features/asiAlgo_AAG.h), dòng 56–70, mô tả Attributed Adjacency Graph cho CAD faces và dẫn đúng paper Joshi–Chang. Repo có mã AAG thực tế, phù hợp để học tổ chức face connectivity/attributes.

Bản repo này có `pushed_at` ngày **2020-08-31** trong metadata lúc khảo sát. Không nên coi nó là bản mới nhất của toàn dự án Analysis Situs hoặc bảo đảm build được với OCCT hiện hành. Đề xuất tham khảo/port module cần thiết thay vì lấy nguyên application cũ làm nền mặc định.

### RMF code tham khảo, không phải CAD kernel

[skyzwrl/bezier](https://github.com/skyzwrl/bezier), MIT: [src/frame-table.ts](https://github.com/skyzwrl/bezier/blob/954257d668acf951d81d63259bff58e820518eed/src/frame-table.ts) có implementation double reflection và comment dẫn Wang et al. 2008. Code dùng TypeScript/Roblox Vector3/CFrame; nếu lấy ý tưởng sang Python/C++ cần port, kiểm tra handedness, units, tangent conventions và scale-dependent tolerances. Chưa benchmark/certify code này cho CAD.

Với centerline line/arc lý tưởng hiện tại, phép quay exact qua từng planar bend vẫn có thể đơn giản hơn việc thêm một dependency RMF tổng quát. [GregStanton/proposal-rmf-engine](https://github.com/GregStanton/proposal-rmf-engine) cũng xuất hiện trong tìm kiếm, nhưng README tự ghi Stage 0/proof of concept; không chọn làm nền sản phẩm.

## 4. Những repo dễ nhầm với yêu cầu

| Repo | Điều đã kiểm tra | Kết luận cho dự án |
|---|---|---|
| [EdstromFabrication/AutomaticTubeUnbender](https://github.com/EdstromFabrication/AutomaticTubeUnbender) | Public tree commit `7d74a94c7ea680aa87f139a67a460888db6c8038` chỉ có README. [Release v3.0.0](https://github.com/EdstromFabrication/AutomaticTubeUnbender/releases/tag/v3.0.0), ngày 2026-11-07, công bố STEP bent tube/holes/notches → developed **DXF 2D**, yêu cầu valid license/trial. Có installer và third-party sources ZIP. | Sản phẩm tham khảo thêm. Chưa có public source của thuật toán app để tái sử dụng; third-party sources không tự chứng minh app open-source. Không tải/chạy installer hoặc ZIP trong khảo sát. Chưa xác minh straight STEP solid export. |
| [shaise/FreeCAD_SheetMetal](https://github.com/shaise/FreeCAD_SheetMetal) | README và unfolder source dành cho sheet metal; có thickness/K-factor và flat pattern workflow | Có thể học face traversal/transform/workbench structure. Không lấy sheet-metal unfolder làm tube unbender nguyên trạng. |
| build123d sheet-metal `unfold` trên nhánh dev | Docs mô tả flat sheet pattern, neutral radius, bend lines và DXF | Khác mục tiêu straight hollow-tube solid. Không nhầm tên `unfold` với tính năng tube unbend. Chưa suy ra phần dev này có trong release ổn định. |
| [AutodeskAILab/BRepNet](https://github.com/AutodeskAILab/BRepNet) | B-rep learning/segmentation; README/LICENSE ghi **CC BY-NC-SA 4.0** | Không dùng làm nền mặc định cho app thương mại; cũng không có pipeline duỗi ống. |
| [AutodeskAILab/UV-Net](https://github.com/AutodeskAILab/UV-Net) | MIT; neural network xử lý UV grids và face-adjacency graph | Chỉ cân nhắc nếu sau này cần ML classification/segmentation. Không cần đưa ML vào lõi geometric unbend hiện tại. |

Nguồn tìm kiếm còn gợi ý materializr, solvecraft/solidcraft và brepjs. Đã đọc README/roadmap/changelog liên quan; các mô tả tìm thấy chủ yếu là sheet-metal/2D flattening hoặc general CAD/RMF sweep. Chưa xác minh được pipeline đúng yêu cầu, nên không đưa vào shortlist chính. Mô tả AI/search result không được xem là bằng chứng một feature đã được triển khai.

## 5. Phiên bản và license thực tế

Các release mà GitHub `/releases/latest` trả về khi khảo sát:

| Repo | Release | Ghi chú tương thích đã đối chiếu |
|---|---|---|
| OCCT | V8.0.1 | Kernel C++; không tự nâng dependency wrapper theo version này. |
| OCP | 8.0.1.1 | Release binding; đối chiếu package mà lớp tiện ích yêu cầu. |
| CadQuery | v2.8.0 | [setup.py của chính tag](https://github.com/CadQuery/cadquery/blob/v2.8.0/setup.py) yêu cầu `cadquery-ocp>=7.9.3.1,<8.0`, Python >=3.11. |
| build123d | v0.13.0 | [pyproject của chính tag](https://github.com/gumyr/build123d/blob/v0.13.0/pyproject.toml) yêu cầu Python >=3.11,<3.15; `cadquery-ocp-novtk>=8.0,<8.1`. |
| FreeCAD | 1.1.4 | Dùng Python/OCCT theo bộ build FreeCAD; không mặc định cùng ABI với môi trường OCP của app. |

Do đó **không ghép CadQuery 2.8.0 với OCP 8.x trái dependency của release**. Chọn một trong hai stack tương thích: CadQuery 2.8 + OCP 7.9.x, hoặc build123d 0.13 + OCP 8.0.x; khóa package cụ thể sau khi kiểm tra wheels trên Windows. Nhánh CadQuery master đã xem có dependency khác release; không lấy source master làm bảo đảm API của tag ổn định.

License của wrapper và kernel cần được theo dõi riêng. Apache-2.0 ở CadQuery/OCP/build123d không biến OCCT thành Apache-2.0; OCCT vẫn là LGPL-2.1 + exception. Với repo thiếu root license metadata như pythonocc-demos, đã kiểm tra header từng file được nêu. Bảng license là kết quả đọc các source đã chọn, chưa phải audit toàn bộ dependency hoặc kết luận cho một phương án phân phối cụ thể.

## 6. Phần có sẵn và phần mình cần viết

| Công đoạn | Có thể dùng sẵn | Phần cần phát triển cho bài toán này |
|---|---|---|
| Đọc STEP, units, duyệt B-rep | OCCT/OCP, CadQuery hoặc FreeCAD | Kiểm tra body đầu vào và phạm vi hỗ trợ |
| Lấy surface type, axis/radius | Adaptor/shape APIs; demo pythonocc | Phân biệt cylinder của thân ống với cylinder của hole; ghép split faces |
| Analytic recovery | OCCT có primitive surface conversion | Tolerance policy, topology integration và fallback khi nhận dạng thất bại |
| Centerline có thứ tự | Geometry primitives | Khôi phục line/arc chain, tangent joins, điểm đầu và chiều đi |
| Station và feature clocking | Vector/matrix/transform APIs; RMF reference code | Angular datum, frame transport, no-extra-twist policy và compensation mode |
| Tách đoạn và chuyển nguyên feature | Splitter, rigid transform | Local split tools, nhóm đúng cut-bearing solid portions, bảo vệ feature gần ranh giới |
| Thay bend và ghép solid | Cylinder primitives, Boolean/sewing/healing | Điều phối topology, phát hiện lỗi và đo preservation theo tolerance |
| Xuất STEP | Writer AP203/AP214 của OCCT | Cấu hình schema tường minh; kiểm tra re-import geometry, units và valid solid |
| UI | FreeCAD có sẵn nếu chọn workbench | App standalone cần viewer/interaction riêng |

Mục tiêu là tự viết **module tube unbend chuyên biệt trên kernel có sẵn**, không viết lại nền CAD. Phần quan trọng nhất vẫn là nhận dạng carrier, phân đoạn đúng, vận chuyển orientation và bảo toàn cut-bearing B-rep qua các thao tác kernel.

## 7. Phạm vi và bằng chứng đã lưu

- Đã tra notebook hiện có; không có nguồn đủ cho một repo end-to-end. Câu trả lời notebook thiếu source citations nên chỉ dùng để định hướng, không làm chứng cứ phủ định.
- Đã dùng NotebookLM fast research để tìm thêm URL; không import hàng loạt nguồn hoặc upload PDF. Các repo được khuyến nghị dựa trên GitHub/raw source đã đọc trực tiếp.
- Tìm GitHub repository search bằng các cụm `tube unbend`, `pipe unbend`, `tube unbending`, `tube straightening CAD`, `rotation minimizing frames`, `Analysis Situs`, và truy vấn README bổ sung. Search scope hữu hạn; không thực hiện full code audit hoặc toàn bộ fork search.
- Metadata, cây file, release và commit SHA: [candidate-metadata.json](research-github/candidate-metadata.json), [source-details.json](research-github/source-details.json).
- File nguồn tải về để đọc, cùng URL/commit/hash: [source-fetch-manifest.json](research-github/source-fetch-manifest.json). Metadata API không thay thế đọc LICENSE.
- Source đọc bổ sung, gồm dependency ở tag ổn định và canonical-conversion header: [followup-manifest.json](research-github/followup-manifest.json). Một URL header ban đầu trả 404 đã được sửa theo tree và lấy thành công; log ban đầu giữ nguyên.
- Không cài package, không chạy code của các repo, không clone toàn bộ ứng dụng, không tải binary installer và chưa có benchmark trên STEP của user.

Liên quan: [nghiên cứu sản phẩm và phương pháp](research-step-tube-unbending.md), [review ba paper](research-paper-review-tube-unbending.md).
