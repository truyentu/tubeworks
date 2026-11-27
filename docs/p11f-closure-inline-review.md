# P11F inline review

Date: 2026-11-17. Inline review only; no independent reviewer or agent was used.
No Git repository, initialization, merge, GUI or controller deployment is involved.

## Scope and mathematical checks

- Exact matcher order and strict /trim rejection remain unchanged. New rows have
  Kind=TrimClosure and explicitly exclude material, full-curve and repair claims.
  Missing required bounds still leave whole-job upper null and certification false.
- WireExplorer order is checked against complete oriented occurrence coverage;
  repeated/omitted/unexplained/internal occurrences fail closed. Adjacent vertices
  must be the same native vertex; virtual connectors are never added to BREP.
- Exact multiplication preserves dyadic low bits and sign; outward conversion
  and analytic derivative/lift formulas include stored coefficient arithmetic.
  Unreduced U prevents a whole seam traversal from collapsing to zero cost.
- Reports carry correct support parameter units. Unsupported support, location,
  wrapper, range and arithmetic return incomplete reports with null aggregate bounds.
  Partial connection rows do not supply a complete face bound.
- Native tolerance participates in no residual proof. Raw exact-invalid status
  is not repaired or erased by the audit. Shape fingerprints check read-only use.

## Verification scope

RED was observed through the existing comparer: the tiny gap kept material trim
unresolved but lacked the required separate closure rows. GREEN fixtures exercise
the gap, exact products, independent vertex/support displacement, inner loops,
reversed/split traversal, wrong edge orientation, nonidentity placement, unsupported
support, interior vertices and unreduced seams. A missing cutout still fails.

Actual survey covers all 26 unresolved cut pairs and all 33 normalization faces.
The export probe uses the pinned native API, hashes the prior manifest/artifacts,
isolates STEP transfer with a deep geometry copy, and re-imports in a fresh process
through raw Import. No passing product round-trip is inferred from this experiment.

## Findings retained

The Unicode filename reader failure is isolated by a byte-identical ASCII copy.
STEP transfer changes payload serialization; before/after BREP is retained for
independent readback. The evidence candidate remains unchanged. Raw STEP re-import
passes standard validation but fails exact validation, so P12 acceptance remains
unopened. Full material correspondence, source/reference and composed error
obligations remain unresolved. See the final verification report for test counts
and the evidence collector result; this review alone is not a completion claim.
