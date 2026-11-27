# Technical review và resolution — STEP Tube Unbend plan

Ngày: 2026-11-15. Review ban đầu v0.1: **REQUEST_CHANGES — 4 P1, 3 P2**. Cập nhật sau yêu cầu fix: **DOCUMENT_FINDINGS_RESOLVED** trong master v0.2 và runtime slice; đây không phải native execution readiness hoặc kết quả Gate0/A/B/C/D.

Đối tượng ban đầu: v0.1 SHA-256 `45ccf1cbc4413a0f6a28a1875c4a25a61a577d052a3a84503ddb5fffc478ba17`. File hiện tại là [master v0.2](2026-11-15-step-tube-unbend-implementation.md), đối chiếu [design spec](../specs/2026-11-15-step-tube-unbend-design.md), [bootstrap](../../plan-environment-bootstrap.md) và [runtime slice](2026-11-15-step-tube-unbend-runtime-slice.md). Các line labels Lxx trong phần findings dưới là vị trí **v0.1 lúc review**, không là line mới sau sửa.

Phạm vi: review/fix tài liệu, independent algebraic counterexamples và managed snippet QA. Đã sửa plan theo yêu cầu fix; chưa cài dependency, build ứng dụng net10/native hoặc chạy OCCT. `PASS` structural QA cũ không là bằng chứng execution-ready.

## Resolution sau fix v0.2

| Finding | Thay đổi đã ghi vào plan | Verification của tài liệu |
|---|---|---|
| R01 | P07A RegionComparator trước P08/P10; GateB provisional, certifier cuối P11/P12 | Dependency order/criteria được kiểm, không còn dùng volume/sampling làm proof |
| R02 | NumericalPolicy P03A trước P05/P06; mm/rad/dimensionless riêng, guard/quality rejection và threshold tests | Formula/units và thứ tự kiểm, policy vẫn cần calibration thực |
| R03 | Compare(source,inverse(output)); regression nonidentity pose | Independent forward/inverse algebra kiểm đúng và sai đối tượng bị phát hiện |
| R04 | Downstream one-sided markers/spline/bevel sau cả hai bend; reverse/offset tables | Rodrigues transport tính độc lập, reset-frame mutation lệch180° bị oracle phát hiện |
| R05 | Runner executable riêng; suite Runner và -Case, child exit0/1/2 | Code blocks compile bằng installed .NET Framework trong QA sandbox;5 self-tests pass; wrapper Runner/filter/NotReady exits0/0/2 |
| R06 | Preflight schema/product gate P03;7 fixture rows có facts/provenance, external-ref no resolve | Coverage table/case definitions kiểm; file fixture thật và native negative tests chưa chạy |
| R07 | Master được ghi đúng là roadmap; runtime slice có project/source/scripts; S03 audit/S04 native coding lock, S05 geometry slice lock | Không giả native signatures/version; slice chưa đủ evidence giữ DiscoveryOnly, agent bổ sung concrete coding plan trước dependent coding |

Managed snippet QA chỉ chứng minh logic đoạn code trong tài liệu trên runtime đã cài; chưa chứng minh target net10 hay native bridge. Trên máy hiện tại default execution policy chặn ps1, nên lệnh tài liệu dùng process-scoped `-ExecutionPolicy Bypass` cho local reviewed scripts, không thay policy hệ thống. Report/hash/evidence ở JSON review và `debug_output/plan-v02-qa/`.

Phần findings bên dưới giữ lại làm lịch sử reasoning của v0.1. Những discovery/gate chưa chạy vẫn là công việc triển khai, không bị xóa để đóng finding tài liệu.

P1: cần sửa trước khi code phần phụ thuộc. P2: cần sửa để task/test contract đủ rõ và tránh bỏ sót acceptance. Không tìm thấy P0 trong phạm vi tài liệu đã xem; điều này không xác nhận runtime/kernel đã hoạt động.

## R01 — P1: Acceptance của partition/join dùng phép đo chưa được định nghĩa

**Vị trí:** [thứ tự task (L19)](2026-11-15-step-tube-unbend-implementation.md), [P08 coverage (L289)](2026-11-15-step-tube-unbend-implementation.md), [P10 healing (L312)](2026-11-15-step-tube-unbend-implementation.md), [P11 method discovery (L318)](2026-11-15-step-tube-unbend-implementation.md).

P08 đòi reconstruct source và so geometry hai chiều/cut-wall coverage; P10 đòi before/after healing metrics và quyết định mất cut/vượt budget. Tuy nhiên API/method/bounds của GeometryVerifier được khám phá và implement ở P11, trong khi plan yêu cầu thực hiện tuần tự P00–P17.

Hiện không xác định phép đo nào đủ để đánh dấu P08/P10 đạt, hoặc phép đo nào chỉ là diagnostic tạm. Implementer có thể tự chọn sampling/volume để pass các task này rồi mới phát hiện không đủ căn cứ ở P11.

**Đề xuất:** sau P03, thêm verification-feasibility spike trên straight tube có rational/spline cut, rigid transform và AP203 round-trip. Trước P08 phải định nghĩa comparator sơ bộ, coverage và giới hạn của nó. Giữ phần certifier đầy đủ/final acceptance ở P11/P12, nhưng ghi rõ Gate B provisional không chứng nhận maximum error. Không yêu cầu hoàn tất bộ certifier tổng quát trước khi làm geometry PoC.

**Đóng finding khi:** dependency graph chỉ rõ P08/P10 dùng implementation nào, metric nào có bound, tiêu chí provisional/final khác nhau ra sao; không có việc tự gọi volume/sampling là bảo đảm geometry.

## R02 — P1: Numerical tolerance policy được đặt sau các operation cần dùng nó

**Vị trí:** [P06 grouping (L262)](2026-11-15-step-tube-unbend-implementation.md), [P07 interface test (L275)](2026-11-15-step-tube-unbend-implementation.md), [P08 split (L287)](2026-11-15-step-tube-unbend-implementation.md), [P10 policy (L311)](2026-11-15-step-tube-unbend-implementation.md).

Recognizer đã phải quyết định cylinder/torus trùng nhau, G1 và graph connectivity; scope checker quyết định cut có chạm interface; partitioner đã chạy split. Đến P10 mới định nghĩa tolerance policy. Những quyết định trước đó sẽ phải dùng hằng số tự chọn hoặc implementation riêng, làm sai region assignment hoặc rejection trước khi tới bước có policy.

**Đề xuất:** tạo policy ban đầu sau import diagnostics P03, trước P05/P06. Tách linear tolerance mm, angular tolerance radian, relative comparison/scale và acceptance/error budget. Pass policy rõ ràng vào recognizer, datum, scope, splitter, joiner; P10 chỉ hiệu chỉnh có căn cứ. Giá trị cụ thể lấy từ measured input/native limits và test separation margin, không lấy0.05mm làm kernel epsilon.

**Đóng finding khi:** có policy type/config, đơn vị, nguồn giá trị, hành vi với input tolerance quá lớn và tests ngay hai phía threshold trước P06.

## R03 — P1: Chỉ dẫn inverse transform trong validator sai đối tượng/hệ tọa độ

**Vị trí:** [P05 transform contract (L238)](2026-11-15-step-tube-unbend-implementation.md), [P11 measured regions (L322)](2026-11-15-step-tube-unbend-implementation.md).

P11 viết “source straight region sau inverse transform” đem so với output. Trong khi T ở P05/P09 là phép biến đổi source → straight, phải áp inverse lên **output region**, hoặc áp forward lên source. Thực hiện đúng câu hiện tại sẽ so hai shape không cùng coordinate frame.

Với chính oracle P05: source p=(12,23,34), T(p)=(3,4,102). T⁻¹(T(p)) trả p; nhưng T⁻¹(p)=(-56,32,53), không phải điểm output hay source tương ứng cần so.

**Đề xuất:** ghi công thức validator tường minh:

```text
T_i : source coordinates -> straight coordinates
P_i : original bounded source region
Q_i : corresponding bounded region extracted from final/re-imported output
Compare(P_i, Inverse(T_i)(Q_i))
Equivalent alternative: Compare(T_i(P_i), Q_i)
```

T_i và region correspondence phải được lưu/kiểm tra; oracle station/clocking không chỉ lấy lại cùng implementation đã tạo output, tránh lỗi chung constructor/validator tự triệt tiêu.

**Đóng finding khi:** wording và tests cùng dùng một convention, có source pose khác origin/identity và asymmetric cut, kiểm cả forward/inverse round-trip.

## R04 — P1: Clocking fixtures chưa kiểm được lỗi vận chuyển frame qua bend

**Vị trí:** [NonPlanarFrameClocking test (L298)](2026-11-15-step-tube-unbend-implementation.md), [nonplanar recipe (L444)](2026-11-15-step-tube-unbend-implementation.md), [marker placement (L460)](2026-11-15-step-tube-unbend-implementation.md).

Các asymmetric markers được chỉ định trên **first straight trước mọi bend**. Những đoạn sau bend của NonPlanarTwoBends chỉ là ống tròn không feature. Xoay sai frame quanh tangent ở các đoạn này không đổi hình học cylinder; upstream markers vẫn đúng. Tên test NonPlanarFrameClocking chưa có một oracle downstream thực sự.

Counterexample từ recipe: tại third straight, frame đúng R=-Z/S=-X/T=+Y. Reset angular reference từ source +Z cho R=+Z/S=+X/T=+Y, sai180°. Điểm một phía p=(400,130,183) phải ra (17,0,644.159265359); frame sai cho (-17,0,644.159265359). Cylinder feature-free vẫn là cùng một point set.

**Đề xuất:** đặt asymmetric one-sided hole/notch và ít nhất một spline/bevel cut sau bend đầu và sau bend thứ hai. Ghi expected source pose, developed station và output angular orientation độc lập engine; test reverse A/B và angular offset trên các feature downstream đó. Giữ one-sided markers để phân biệt180°, không chỉ dùng through-hole đối xứng hai phía.

**Đóng finding khi:** một implementation cố tình reset frame ở mỗi straight làm test fail, còn exact signed arc transport pass.

## R05 — P2: P01 không có suite/lệnh dành cho runner self-tests

**Vị trí:** [Check.ps1 whitelist (L102)](2026-11-15-step-tube-unbend-implementation.md), [P01 runner tests (L149)](2026-11-15-step-tube-unbend-implementation.md).

P01 yêu cầu chạy Runner.UnknownSuiteFails/EmptySuiteFails/AssertionFailsExitNonzero và các case khác, nhưng whitelist chỉ có GateA/Math/Carrier/Partition/Unbend/Validation/RoundTrip/Recovery/All. GateA lại bắt buộc chạy net481 client được tạo ở P04; các geometry suites còn chưa có case và phải reject empty suite. Không có `Runner` suite hay `-Case` contract để thực hiện yêu cầu P01 qua lệnh chuẩn.

**Đề xuất:** thêm `Runner` suite độc lập native/client và command chạy cụ thể ngay ở P01, hoặc dùng test runner tiêu chuẩn có discovery/filter. Tách infrastructure self-tests khỏi GateA; mô tả exit code/report của một case intentional-failure chạy trong child process để không làm nhầm kết quả suite.

**Đóng finding khi:** trên scaffold P01, có lệnh chạy toàn bộ runner self-tests mà không cần source P02–P04; unknown/empty suite và intentional assertion failure được kiểm chứng đúng exit code.

## R06 — P2: Coverage table chưa có negative cases cho một số input spec bắt buộc từ chối

**Vị trí:** [spec unsupported inputs (L37)](../specs/2026-11-15-step-tube-unbend-design.md), [P03 import tests (L204)](2026-11-15-step-tube-unbend-implementation.md), [P07 fixture list (L273)](2026-11-15-step-tube-unbend-implementation.md), [coverage claim (L424)](2026-11-15-step-tube-unbend-implementation.md).

Spec yêu cầu trả Unsupported với AP203e2/AP214/AP242, assembly/external references và wireframe. P03 chưa có explicit schema/product-structure rejection step; fixture list P07 không có các case này. Một file AP214 chứa valid solid có thể được OCCT đọc tốt và đi tiếp nếu implementer chỉ kiểm solid/body counts. Schema output AP203 đúng không chứng minh input scope được enforce.

**Đề xuất:** bổ sung preflight scope gate và fixtures cho từng schema/representation/product structure. Dùng fixture source có provenance hoặc kernel-generated files đã xác nhận schema thực, không sửa header để giả protocol. Có assembly một solid để kiểm không nhầm “một solid” với “single-part được hỗ trợ”; external reference không được tự resolve ngoài phạm vi job.

**Đóng finding khi:** các negative cases đều trả stable Unsupported reason trước recognition/transform, output không được publish, coverage matrix có từng case cụ thể.

## R07 — P2: Nhiều checkbox vẫn ở mức roadmap, chưa phải bước thi hành có thể chạy

**Vị trí:** [P01 scripts contract (L151)](2026-11-15-step-tube-unbend-implementation.md), [P06 carrier graph (L263)](2026-11-15-step-tube-unbend-implementation.md), [P08 local split (L287)](2026-11-15-step-tube-unbend-implementation.md), [P11 certifier (L323)](2026-11-15-step-tube-unbend-implementation.md).

Một checkbox còn bao trọn việc thiết kế carrier graph, bounded split hoặc conservative certifier. Phần lớn tests mới có tên/expected prose; project files, build/test runner commands implementation và các algorithm decisions chưa được cung cấp. Người thi hành phải thiết kế lại đáng kể trong lúc “execute task”. Việc có93 checkbox hoặc không có chữ TODO không đủ chứng minh execution readiness.

**Đề xuất:** giữ v0.1 làm master plan, tách execution slice đầu tiên P00–P04. Sau API audit, chốt project files/restore/build commands, helper ownership và test body cho slice này; geometry slice ghi graph construction/ordering/ambiguity rules và local split recipe thành các bước nhỏ có oracle. Không cần chép trước toàn bộ source app vào một plan, nhưng task đang được mở để execute phải có đủ quyết định, signatures, commands và kết quả mong đợi.

**Đóng finding khi:** một người mới có thể thực hiện slice đang active mà không phải tự chọn lại build integration, data structures hoặc algorithm chủ chốt; discovery có output/stop condition rõ và plan được cập nhật trước dependent coding.

## Kết luận review và thứ tự sửa

1. Sửa convention validator R03 và bổ sung downstream oracle R04.
2. Đưa numerical policy và verification feasibility/comparator lên trước recognition/partition theo R01/R02.
3. Sửa runner contract R05, input-negative coverage R06.
4. Chốt execution slice môi trường/runtime theo R07 rồi mới thực thi phần code tương ứng.

Kết luận lịch sử v0.1: kiến trúc net481 UI/client + worker x64/OCCT phù hợp hướng PoC; cần sửa7 findings trước khi xem phần phụ thuộc là execution-ready. Sau fix v0.2, bắt đầu runtime slice S00/S01; native và geometry coding chỉ mở theo readiness gates/evidence. Các gate ứng dụng/geometry/accuracy vẫn chưa chạy.
