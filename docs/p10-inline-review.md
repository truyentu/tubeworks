# P10 inline implementation review

Scope: approved P10 sewing/solid assembly, cut-wall correspondence and opt-in
worker diagnostic pipeline. Reviewed inline under the user's instruction to
work without delegated agents. This is not an independent code review.

The implementation follows the existing numerical policy and native stack.
All P09 pieces are verified before their face/cap maps are trusted. Each complete
piece is deep-copied, only audited internal caps are omitted, and every retained
face must have one oriented final owner through sewing history. Final native
topology is checked independently of the sewing summary. Regions refer to actual
final faces. Whole-boundary, per-piece and inverse(final)/source comparisons
observe both directions, including replacement walls.

Findings addressed during this slice:

- A compound of original solid roots changed their native Free flag. Copy each
  root before constructing containers; preserve source/P09 fingerprint checks.
- Global deep-copy BREP byte equality was an invalid oracle because Copy expands
  shared geometry tables and may cache generated planar pcurves. Use isolated
  support signatures, native copy lineage and actual trimmed-region observations.
- Sewing history alone could omit payload trim evidence. Cut walls now require
  unchanged loop/edge counts, one-to-one oriented edge descendants, bounded 3D
  curve signatures and supported pcurve coefficients/ranges. No sample fallback
  approves an unaudited payload representation.
- A disposed P09 parent must reject before native access. Lifetime is checked
  explicitly; disposal of JoinedTube remains idempotent and owns all copies.
- Diagnostic manifests previously preceded the terminal report write. The report
  now precedes the staged/atomic manifest commit. Failure/cancellation results
  clear artifact references; incomplete candidates may remain as diagnostics.
- Worker processing is explicit opt-in. Raw import/inspection remains the default,
  including its raw strict-validity facts. Diagnostic jobs retain raw/processing
  import, partition, datum, unbend and assembly reports; they produce no STEP.

Known limits retained for subsequent phases: finite-precision serialized signatures
and finite probes do not establish continuous maximum deviation; all geometry
verdicts remain Unverified and maximum upper bounds null. One-to-one face assembly
does not cover arbitrary face split/merge. P07 master scope-fixture breadth is
partial, B004 absolute-volume uncertainty remains, and no product STEP round-trip,
WPF/controller deployment or machine operation is included.

Final build and regression evidence is recorded in `p10-verification.md`: 139
implemented executions pass, including 9 native Join cases and 9 client Join
executions. All remains Incomplete only for the three unopened downstream suites.
No repository initialization or branch action is required because this source
root is not a Git repository.
