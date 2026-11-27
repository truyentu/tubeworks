# P07 scope/CutEnvelope and P07A provisional comparator — 2026-11-16

Core scope validation, full-terminal CutEnvelope/stations/frames and a provisional
bounded-region comparator are implemented. **100 implemented test executions pass,
0failures**. This milestone does not produce a straight STEP or certify0.05mm.

## Verification

- Build.ps1 exit0:0errors/6known bridge-facade MSB3277 warnings. Separate
  net481x86/x64 builds each have0warnings/0errors.
  [Build log](../debug_output/environment/p07-coverage-build.txt).
- Final Check.ps1 -Suite All:100passed,0failed; exit2/Incomplete only for unopened
  Partition,Unbend,Validation,RoundTrip,Recovery.
  [Summary](../debug_output/checks/20261116T050646816-f2855ba6f16c47ba8153da4b45c1c44c/summary.json),
  [console log](../debug_output/environment/p07-all-verification.txt).
- Final suite reports:
  [Scope6](../debug_output/checks/20261116T050646816-f2855ba6f16c47ba8153da4b45c1c44c/Scope.json),
  [Datum8](../debug_output/checks/20261116T050646816-f2855ba6f16c47ba8153da4b45c1c44c/Datum.json),
  [Comparator5](../debug_output/checks/20261116T050646816-f2855ba6f16c47ba8153da4b45c1c44c/Comparator.json).
- Other passing executions: Runner5, GateA kernel25 plus3clients4each, Policy5,
  Math7, Support11, Carrier16. Existing full GateA import/export/IPC remains passed.
- TDD RED missing-API build: debug_output/environment/scope-datum-comparator-red.txt.
  Additional RED/GREEN evidence covers AddOptimal's missed surface peak,
  spline continuation, actual3Dboundary enclosure and narrow-face coverage.

## Scope result

Fresh recognition/topology validates one exact-valid solid with a connected closed
boundary. Each bend boundary is its own skin seam/split or an evidenced annular
interface. Payload components must attach to exactly one straight portion, and
their full bounded axial ranges must remain clear of adjacent interface planes
by the explicit numerical policy.

The cut sample accounts for all49faces, including all5B-spline cut faces.
[Scope artifact](../debug_output/kernel-checks/20261116T050912731-79d1116a2d8d4b36b4a51b7f471e907f/3dtube_cut.STEP.scope.json).
Scope tests cover cuts confined to straight, cuts in a bend, damaged interface,
0.02/0.002mm clearances under a0.008mm policy guard, multiple bodies and surface-only
input. Recognition/scope do not change source volume or exact validity.

Scope ownership is input preparation. Future Boolean split output still needs
independent coverage/correspondence verification. Broader master P07fixtures such
as manufacturing markers and all branch/NURBS-carrier classifications remain partial.

## CutEnvelope result

Terminal portions include full carrier and payload faces. All bounded material,
surface interiors and3Dboundaries participate; boundary vertices alone are not
used as the extrema oracle. A/B uses rounded0.001mm lexicographic source markers,
with full precision tie-break and unresolved-marker rejection. Selected end and
angular offset determine proper transported frames and increasing station.

| Source | CutEnvelope developed length |
|---|---:|
| Original | 1505.309592801548mm |
| Cut | 1474.6297119322462mm |

The original agrees with independent rounded oracle1505.309593mm. The cut's
terminal straight lengths are236.69385652100038 and139.57675949514282mm; internal
carrier geometry remains the P06result. No missing original stock is reconstructed.

Cut markers in source coordinates, shown rounded here only:

```text
A = (18.330302785, 0, 0)mm
B = (1157.341230215, 154.485674925, 275.405918807)mm
```

[Cut datum](../debug_output/kernel-checks/20261116T050924808-616455c2d5804637828e9f66d5fe94b3/3dtube_cut.STEP.datum.json),
[original datum](../debug_output/kernel-checks/20261116T050924808-616455c2d5804637828e9f66d5fe94b3/3dtube_ori.STEP.datum.json).
Both carry real source SHA256values. Reimporting the same cut and starting at B
retains the physical A/B markers and total length; a different hash is rejected
for datum reuse. Source+Z projection/+X fallback and angular offset use the existing
managed frame convention. Only lines expose straight rigid transforms.

Native tests include straight-only, quarter bend, nonplanar bends, circle extrema
between vertices, an interior Bezier maximum, a trimmed-away spline peak, spline
continuation and a rounded tube terminal. The rounded terminal reachesz100.5mm
while all vertices are<=100mm, directly exposing vertex-only datum failure.

**B003 workaround:** AddOptimal(false,false) returned9.6000001for a native Bezier
surface with true peak10. CutEnvelope therefore uses face-compound minimum
distances to enclosing planes. Enclosures include analytic/positive-control-net
surfaces and all3Dboundary edges. Continued knot-edge Bezier patches are evaluated
on independent copies; source UV/geometry/tolerances are unchanged. These are
kernel-computed extrema with native numerical resolution, **not formal maximum
error bounds**. See [research](research-p07-directional-extrema.md).

## Comparator result

Compare source against inverse(sourceToStraight)(output), in both directions,
using surface compounds rather than solid interiors. UV probes are filtered
against actual trim. Narrow-face local grids extend interior observations to all
49/49faces in each direction for the AP203bent-cut round-trip. All276boundary
edge occurrences are sampled per direction;1721probes are accepted per direction.
Observed maximum is about4.996e-10mm, below the1e-7mm requested native distance
resolution. This value does not establish sub-resolution or continuous accuracy.

[Round-trip observations](../debug_output/kernel-checks/20261116T050946687-5fbd4190caba45b4b38e4a65e137be1d/bent-cut-ap203.comparison.json).
The STEP in that diagnostic directory is the bent cut shape exported for
consistency testing; it is not a straight output.

Identity/nonidentity pose, hole deletion and normal shifts0.02/0.06mm behave as
expected. A degree8spline peak0.06mm between grid points is observed as only
0.0277304mm, demonstrating the unresolved continuous coverage.
[Localized-error artifact](../debug_output/kernel-checks/20261116T050946687-5fbd4190caba45b4b38e4a65e137be1d/localized-spline.comparison.json).

Every comparison either rejects observed over-limit displacement or reports
Unverified, with MaximumErrorUpperBoundMm=null and GeometryCertified=false.
Whole trim-loop equivalence, covered area and post-Boolean source/output region
correspondence are not inferred from counts or probes. See
[validation method](geometry-validation-method.md).

## Inline review and next gate

Review checked actual source topology ownership, bend payload boundaries,
full-payload clearance, normal/axis signs, proper frames/reversal, source identity,
trimmed rather than underlying surface probes, inverse transform direction,
bidirectional coverage, native wrapper disposal and null proof bounds. It found
and addressed the under-bound, continuation-domain rejection, missing3Dboundary
enclosure, and42/49initial interior-face coverage. No agents, repository creation,
runtime replacement, GUI/controller/motion/laser action or source-file modification.

P06CarrierChain intentionally remains an immutable recognition snapshot with its
unresolved downstream flags. ScopeResult.ScopeValidated and
DatumResult.TerminalDatumResolved are the new stage results; geometry certification
stays false in every stage. Worker IPC capabilities remain import/inspect only.
Raw exact-invalid cut facts and explicit processing normalization remain visible.

Next is a reviewed P08local-partition execution slice. Its acceptance must establish
source/output region, trim and cut-wall correspondence; these are not supplied by
this comparator automatically. Full master P07fixture breadth and P11/P12formal
continuous/round-trip certification remain open. GateB/C and straight output are
not complete.

Machine-readable evidence: [geometry-fixture-results.json](geometry-fixture-results.json).
API audit: [p07-api-map.md](p07-api-map.md).
Plan: [P07/P07A slice](superpowers/plans/2026-11-16-step-tube-unbend-scope-datum-comparator.md).

Source hashes rechecked unchanged:

```text
3dtube_ori.STEP  21f34cd663cef0e549a0cbe5e5fdb57c7c0fb53e2099a14d5eb87b0d09df14d8
3dtube_cut.STEP  eb2ceb68caf7431c8e9fd22c66e2d80263338dc832749446cf4a5f1a850ad882
```
