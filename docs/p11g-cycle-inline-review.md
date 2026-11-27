# P11G exact reference cycles: inline review

2026-11-17. Reviewed inline without an independent reviewer or delegated agent,
following the user's restriction. No Git repository or integration operation.

## Scope and proof

- The new result concerns an explicit virtual winding reference. Every
  native `/trim`, `/surface`, `/3d-trims` and P11F closure row must remain exactly
  equal to the previous checkpoint. The collector compares complete metric
  objects and shape fingerprints in native A0/B90 and all three IPC jobs.
- Boundary-nearness/homotopy alone was rejected because opposite annulus loops
  can cancel. The implementation instead proves zero signed difference of path
  integrals. It uses no floating epsilon or sampling for domain identity.
- All supported nonlinear paths are continuous and piecewise smooth, with finite
  complete poles and positive weights, clamped natural knot domains and guarded
  restrictions. Exact rational endpoints close every cycle mathematically.
- Shared native vertices establish topology/order only. Their coordinates,
  tolerances and P11F residuals do not establish native adoption or material cost.
- Linear support equality uses exact rational cross products and signed interval
  coverage. Nonlinear equality requires an identical stored parameter basis and
  signed parameter coverage. Per-loop unique matching preserves loop role,
  orientation and complete hole coverage. Different charts are not reduced modulo
  a rounded period. Unsupported equivalent representations may remain unavailable.
- Nonzero winding sets are compared after closure, off finite traces with empty
  interior. Retraces do not become extra material. Exact per-loop equality implies
  equality of the aggregate winding domain, including outer/inner cancellation.
- The common UV rectangle encloses all supported curve traces, virtual straight
  connectors and bounded filled regions. A separately bounded support/pose map
  on that rectangle provides the reference image distance, never native cost.

## Numerical and resource review

- Binary64 values are decoded exactly, including negative and subnormal values.
  Fractions reduce with a canonical positive denominator; default means zero.
  Exact equality is intentional stored-coefficient semantics, not an approximate
  float comparison. Arithmetic/work overflow fails closed.
- Outward conversion certifies final endpoints by exact comparison, independently
  of its initial estimate. Independent Python Fraction/Bernstein anchors check
  non-dyadic values, cancellation low bits, half-subnormals and maximum finite.
- Review found endpoint-span-only pole validation was insufficient for a theorem
  over an entire nonlinear curve. A native spline with NaN at an unvisited pole
  reproduced a failing test. Production now checks every pole for finiteness.
  This second RED/GREEN regression is retained in the evidence.
- A nonlinear identity group must contain its seed; an explicit empty-group guard
  returns unavailable immediately. Degree, pole, recursion, integer-bit and charged
  comparison-work limits bound the other paths. Larger valid inputs can safely
  be refused; no completeness/performance claim is made for them.
- All wrapper/face/wire/edge objects follow the existing scoped disposal pattern;
  borrowed TrimEdges live until FaceTrims is disposed. Actual native shape/input
  fingerprints and frozen binary hashes check absence of mutation.

## Executable checks and retained limitations

Six new tests exercise exact arithmetic, rational Bezier and B-spline endpoints,
internal knots, wrappers, periodic/nonclamped guards, complete-pole validation,
collinear virtual connectors, tiny and one-subnormal-ULP slivers, missing holes,
wrong/duplicate traversal, reversed face, nonidentity placement, unreduced seam,
independently displaced support, split/rebased/reversed paths and supplied files.

The supplied native regression and a separate hash-bound probe must agree on
8/26cut exact reference proofs and0/33normalization reference proofs. The entire
26cut/33normalization native-material backlog remains. The8reference image bounds
do not establish3Dcut-wall/native-reference correspondence or a whole-job bound.
P12's20exact-invalid STEP faces remain unchanged. Final Release/All/IPC results
and collector counts are recorded in the verification report after execution;
this review is not a passing-test or0.05mm completion claim.
