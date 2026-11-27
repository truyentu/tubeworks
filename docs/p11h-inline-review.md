# Normalization homotopy: scoped inline review

Date: 2026-11-17. No agents, GUI, installs, tolerance changes or machine actions.
This review is scoped; full supplied normalization and regression are pending.

- A complete continuous closed homotopy covers all oriented curve occurrences
  and their exact endpoint connectors. Arbitrary one-to-one complete loop
  pairing is sufficient for winding containment; it does not establish CAD
  feature identity or native material adoption. Loop roles/counts are retained.
- Every returned convex cell has separate source/output full material-segment
  certificates. Midpoint and endpoint tests only reject search candidates;
  they cannot accept a segment without complete trace separation/nonzero winding.
- Distances are computed in an explicitly derivative-scaled chart. Both support
  derivative columns have norm <=1 there; sqrt(2) is a Frobenius upper. Original
  UV witness coordinates remain in the reports for independent scaled readback.
- All projection images and connector hulls are enclosed independently of the
  freely chosen dyadic chart origin/direction. Rounded search anchors need not
  lie on the actual curve; no true endpoint is rounded into reference geometry.
- The support quotient derivative uses centered homogeneous coefficients,
  full knot-denominator checks and positive rational denominator bounds,
  including continuation. No sampled derivative or orthogonality assumption.
- Winding acceleration splits at actual knots. Outward homogeneous blossoms
  enclose restricted rational Bezier coefficients. Exact rational convex hull
  separation is sufficient for a complete curve-to-chord homotopy certificate.
- Shared internal surrogate vertices are included in both neighboring convex
  node hulls. The homotopy moves each shared actual curve point to the same
  surrogate, preserving continuity. Root endpoints and original connector
  geometry stay exact. Default method-9 winding uses its original exact points.
- Work budgets are explicit and finite. The new homotopy solver has 4,194,304
  units and 8,192 cells; the old 1,048,576-unit residual limit is unchanged.
  A per-query search guard rejects an uncertified candidate. No guard produces
  guessed membership or a finite bound on incomplete coverage.
- Generated plane references are separately labelled with continuous 3D lift
  residuals. They are not relabelled as stored STEP/source pcurves.
- Native source adoption and output adoption remain null in all added local
  budget paths. All old mandatory metrics, job stages, geometry and tolerances
  must be compared in final verification; no finite reference upper promotes them.

Observed checkpoint: analytic/oriented/curved-hole tests pass. The isolated
supplied cylinder re-projection passes all 4 curve/connector pairs with 171
cells, upper 0.03905510544942676 mm and 1,444,870 work units. Independent Fraction
readback passes 1,033 distance/composition/guard checks. The complete 33-pair
normalization survey and final full regression have not yet been accepted.

Failed/interrupt attempts are retained under debug_output/environment/p11h-*.
They exposed degenerate connector search, overly strict internal tightness,
uniform-UV amplification, discarded impossible candidates, complete-segment
intersections, full-net enclosure cost and exact rational denominator growth.
Only compiled passing evidence can support a final completion claim.

## Corridor and derivative refinements, 2026-11-18

- Multi-span corridor projections now use complete restricted coefficient hulls
  split at every internal knot. A quadratic with exact knot insertion provides
  a failing stationary-projection oracle before the change and a passing one
  after it. Both projection directions share coefficients, not sampled extrema.
- The independent-axis derivative shortcut requires exactly equal stored
  weights along that axis and a wholly natural tensor domain. Its denominator
  is independent of that axis. Polynomial derivative coefficient norms bound
  each curve; positive rational weights on the other axis form a convex sum.
  Continuation/nonconstant weights retain the general quotient bound.
- Endpoint rejection remains a search heuristic. Removing it increased failed
  full-segment queries and did not close face 48, so that trial was reverted.
  Degenerate point witnesses reuse their already complete point certificate.
- Real face 48 RED hit the original work limit at 3/4 curves/connectors. With
  the tighter derivative it passes 4/4 with 2,266,728 work and reference upper
  0.03992705195326714 mm. Neither work/time limits nor the 0.05 mm threshold changed.
- The 32/33-candidate All run was deliberately stopped before replacing its
  loaded DLLs. Its partial passes are retained, not relabeled as final evidence.
  Fresh final build/All and the complete opt-in matrix remain required.

The final opt-in matrix now completes all33 cut-input normalization references,
max upper0.03998685061907319mm, max work4,133,379 below the unchanged4,194,304
guard. Independent Fraction distance/composition readback passes8,667 checks;
an independent rational de Boor implementation passes900 anchors on12 real
raw/processing curves (degrees3,8,9,10), using byte-identical production DLLs.
Neither anchor sampling nor distance readback substitutes for the reviewed
complete convex enclosure and winding arguments. The derivative domain covers
the actual source/target reference sets and witnesses; their joining segments
remain in its convex UV rectangle, even when a conservative corridor vertex
falls outside it. Full All is still running; no final regression claim yet.

Final review checkpoint, 2026-11-18: recorded All has 224 passes and one stale
method-version assertion failure. A fresh build/focused rerun passes after only
the expected literal changes; every production source/DLL hash remains the same.
Combined accepted coverage is 225 cases, 86 Validation, with actual net10/net481
x86/x64 IPC; strict collector 1,246 checks passes. The failed All
report/exit remain intact. This is not a fresh full-All pass.
No further issue was found within the scoped continuous-reference argument.
The earlier pending sections are execution history, superseded by the final
verification report. This was an inline review with independent arithmetic
readbacks, not an external reviewer/agent approval. Native material, uncut residual
references, source/composed budget and P12 remain explicit separate obligations.
