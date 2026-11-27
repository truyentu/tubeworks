# P11E cylindrical restrictions inline review

Reviewed implementation against
`superpowers/plans/2026-11-17-step-tube-unbend-cylinder-trims.md`. Review is inline;
the user does not authorize delegation. No Git repository is initialized.

## Checks

- ExactTrimParameter normalizes signed dyadic integers. Equality, hashing, sorting
  and +/- arithmetic retain all endpoint bits. One plus the smallest subnormal
  is distinguished from one. Only bounds use an outward conversion. Very large
  values that cannot be enclosed finitely fail closed.
- AffineTrimCorrespondence accepts axis-line signed translations only. Constant
  coordinate, effective orientation, unique loop identity and every coverage
  cell are exact. It preserves strict basis matching for other curve families.
  No modulo seam reduction, coefficient epsilon or shape sampling is introduced.
- Trimmed pcurve wrappers must contain the actual edge range. Existing audited
  projection, outer role, orientation and complexity/work guards are retained.
- AffineTrimBounds uses independent line/circle coefficient identities, native
  range/placement checks and all two-way split endpoint vertices. Unsupported
  mapped curve types and extra interior vertices remain unresolved.
- The boundary bound handles rotation, source origin and developed station;
  independent fixtures check these with a cyclic axis permutation and translation.
- The three existing correspondence/bound paths remain intact. New fallback
  cannot override a lost loop or face validity/orientation failure. A finite UV
  identity alone cannot close an unsupported or changed3Dboundary.
- Method version is bumped to p11-representation-5. Product capability flags,
  whole-job null upper and0.05mm threshold remain unchanged.
- Real supplied diagnostics explicitly retain nonidentical domains as unresolved;
  a passing synthetic affine fixture does not prove those actual domains.

## Focused evidence

Primary native RED: `debug_output/checks/20261116T185532954-c50a47740ed04e83a1528800f1552a7e/Validation.json`.
Native valid faces failed the old comparator with expected Verified/actual
Unverified. The focused GREEN runs also check an unchanged inner loop,
independently constructed wrapped3D/pcurve restrictions, nonidentity pose,
one-ULP gap/overlap, changed role/orientation, unaudited projection, shifted
seam/support, lost hole, shifted3Dsupport/curve, displaced split vertex, mismatched
native ranges and extra interior vertices.

The initial process invocation was blocked by PowerShell's script policy;
execution then used per-process ExecutionPolicy Bypass without changing the
machine's policy. An intermediate compile caught local-variable declaration order
and an unavailable unary BoundVector operator; both were corrected before the
GREEN tests. These build failures are preserved in debug_output/environment.

## Remaining limitations

General perturbed/toleranced material-domain semantics, seam chart changes,
normalization material validity, full source recognition and complete error
composition are not proved. Real cut A/0 discovery still has26unresolved pairs.
Final All passed197executions/58Validation cases,0failures; see
[p11e-cylinder-verification.md](p11e-cylinder-verification.md). Full acceptance
remains Partial.

The independent IPC readback rejected an overly broad delivery assumption that
the four newly matched B/90 UV domains also had full 3D boundary bounds. Actual
reports show finite surface bounds but null 3D boundary uppers, with a trig
argument outside the audited [-8,8] range. The corrected readback checks that
separation explicitly (216 checks across all three runtimes). Product and test
source stayed frozen; no missing bound was replaced or threshold changed.
