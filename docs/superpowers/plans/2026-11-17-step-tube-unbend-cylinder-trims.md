# P11E cylindrical trim correspondence

Execute inline using writing-plans, executing-plans, systematic-debugging and TDD
under the user's approved four-step scope. No agents or Git initialization. Keep
the pinned Macad4.4.2193/OCCT7.9.1 stack and all historical evidence. No GUI,
hardware action, STEP publication or tolerance changes.

## Design and investigation

The existing comparator only accepts the same parameter on both restrictions.
Sewing may reverse/rebase a pcurve line: p(t)=(o+s*t,c), s=+1 or -1. Its trace
can be compared exactly in coordinate q=o+s*t. Split intervals and their
orientation must cover identical cells, preserving each uniquely matched loop's
outer role and orientation. Seam coordinates remain distinct: never reduce U
modulo a floating-point approximation of 2*pi. Non-axis curves retain the exact
base/shared-parameter rule. Unsupported changed charts remain unresolved.

Use exact dyadic integers for coordinate endpoints, equality, sorting and gap /
overlap decisions; rounded binary64 sums could conceal a one-ULP missing cell.
Only bound calculations convert exact endpoints to outward intervals. The full
3D boundary needs independently mapped line/circle coefficient bounds, wrapper
containment, native range/placement checks and every stored split-endpoint vertex.
This is a narrow exact trace identity argument, not a homotopy theorem.

Alternatives considered: coefficient epsilon cannot prove material coverage;
general toleranced-domain homotopy needs a reference semantics/proof absent from
the indexed papers; rewriting sewing geometry changes more of P10 than needed.
The exact affine extension is the smallest justified comparator correction.

Discovery: `debug_output/p11e-cylinder-survey/cut-trims-bases.json` surveys all
80 current A/0 pairs. The 26 unresolved pairs are cylindrical. Independent Python
Fraction analysis in `exact-affine-classification.json` finds an exact line
coverage defect in every pair, sometimes only 1e-16--1e-14 UV units. Other pairs
also have changed nonzero line slopes/offsets. Therefore the extension must not
be expected to turn those 26 real pairs Verified without additional material
domain proof. It must replace generic reasons with precise rejection evidence.

Notebook b9438774-8fa9-4a93-8d0b-99a18ee704db, conversation
10dc5f93-70e6-43b2-bb61-03156fe9ae0a, was queried before design. It reports no
indexed primary theorem for general periodic/toleranced trim-domain equivalence.
No generated theorem, sampling maximum or native tolerance is accepted as proof.
API references: pinned Macad-release-Geom2d.h line/trim wrappers and OCCT791
headers under external/occt791-fixture-tool/occt_vc14-64/inc.

## Task 1 — RED native fixtures

Files: `tests/Tube.Checks/CylindricalTrimChecks.cs`, registration in Program.cs.

- [x] Independently construct valid cylindrical UV rectangle faces, with split,
  reversed/rebased horizontal angular pcurves and vertical axial pcurves. Assert
  `BoundedFaceComparer.Compare(a,b,Identity).Status == "Verified"`. Reproduce
  failure before production changes.
- [x] Add negatives for one-ULP gaps/overlaps, changed orientation/outer role,
  translated chart/seam, missing loop and unaudited projection. Retain positive
  fixtures with an unchanged inner loop, so lost-hole behavior is exercised.
- [x] Add a mapped 3D split-endpoint displacement case and independent curve
  translation >0.05mm; neither can be hidden by zero UV trace difference.

Commands: `powershell -NoProfile -File scripts/Build.ps1 -Configuration Release`,
then `powershell -NoProfile -File scripts/Check.ps1 -Suite Validation -Case
Validation.CylinderAffineRestrictions` (and each registered new case).

## Task 2 — exact affine correspondence and mapped 3D bounds

Files: new `ExactTrimParameter.cs`, `AffineTrimCorrespondence.cs`,
`AffineTrimBounds.cs` under src/Tube.Cad; edit BoundedFaceComparer.cs and
TrimSpanBounds.cs, plus src/Tube.Domain/ValidationModel.cs.

- [x] Exact dyadic endpoint operations, ordering/equality, outward interval
  conversion and containment. No approximate equality or discarded low bits in
  the correspondence decision.
- [x] Axis-line canonical coordinate intervals and effective orientation;
  unchanged non-axis bases use the existing exact rule. Unique complete loop
  coverage, gap/overlap and complexity guards, trimmed-wrapper containment.
- [x] Add fallback only after the two existing exact matchers. Domain identity
  remains separate from full 3D boundary proof. Bound independently parameterized
  lines/circles continuously; preserve stored vertex coverage and placements.
- [x] Bump geometry method to p11-representation-5, because comparator mathematics
  changes. Run RED cases GREEN and all native Validation.

## Task 3 — real files and regression

Files: tests/Tube.Checks/CylindricalTrimChecks.cs, docs/research-p11e-cylinder-trims.md,
docs/p11e-cylinder-verification.md, docs/PROJECT_STATUS.md,
docs/execution-readiness.json, docs/geometry-validation-method.md.

- [x] Test both supplied STEP files, A/0 and B/90 settings through existing IPC.
  Persist full reports and precise cylindrical rejection reasons. Confirm no
  new Failed metric or accidental certification from small numerical defects.
- [x] Freeze final source hashes, run Release build and All; report implemented
  passes and unopened RoundTrip/Recovery separately. Verify both source STEP
  hashes and retain earlier P11E logs/checkpoints.
- [x] Inline review correctness and negative-test coverage. Record real progress
  accurately, including any unchanged 54/80 or 50/80 counts. Full P11 remains
  Partial while normalization/source/reference/error obligations are missing.

Final evidence:197executions/58Validation pass,0failures; All Incomplete only
for RoundTrip/Recovery. A/0cut remains54/80; B/90IPC UV domains improve50->54/80
but4new3Dboundaries still lack audited phase reduction. Full P11E/P11 remains
Partial. See p11e-cylinder-verification.md.
