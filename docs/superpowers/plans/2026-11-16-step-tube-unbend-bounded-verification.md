# P11 bounded geometry verification implementation plan

> Execute inline using executing-plans and TDD. No subagents, worktrees or Git
> initialization: the project root is not a Git repository. User approved the
> master plan and P11 execution; this refines its method without changing scope.

**Goal:** Add conservative continuous representation bounds and fail-closed
mandatory-metric aggregation for the actual P10 output.

**Architecture:** Keep P07A observations unchanged. Add immutable interval/verdict
reports in Domain, outward-rounded arithmetic and supported face/curve bounds in
Cad, then GeometryVerifier over P10 face ownership. Unresolved metrics are explicit.

**Stack:** Existing netstandard2.0 contracts, net10 x64 CAD and pinned native pair.

## Tasks

- [x] Read/audit release signatures and official sources; record method proof/API map.
- [x] RED: Validation interval verdict boundaries and mandatory-metric aggregation.
  Add Validation dispatch to Program/Check.ps1; build/run and record failure.
- [x] GREEN: Domain metric/report model, preserving null upper for unresolved bounds.
- [x] RED: native planes0/0.02/0.06, nonidentity pose, localized spline bump,
  rational spline copies/weight mismatch, shifted/reversed trims, lost hole.
- [x] GREEN: outward-rounded arithmetic; matched surface/control-net bounds;
  exact oriented UV-loop correspondence; separately bound matched3Dtrim curves.
  Unsupported/native nonidentity placement returns Unverified with reason.
- [x] RED/GREEN: final P10 output, invalid topology, immutable input snapshots,
  all five supplied spline walls and independent marked clocking fixtures.
- [x] Integrate GeometryVerifier report over actual final faces; retain mandatory
  station/section/end-envelope/clocking uncertainty when no proof is available.
  Do not promote diagnostic worker capabilities or write a STEP in P11.
- [x] Run Validation and relevant regression suites; build net481 clients and full
  All matrix once after local checks pass. Record hashes, results and limitations.
- [x] Inline technical review, update method/status/readiness/master checklist.

## Verification and acceptance

Run `scripts/Build.ps1 -Configuration Release` and
`scripts/Check.ps1 -Suite Validation -Configuration Release` after RED/GREEN.
Then `-Suite All`; exit2 may remain only for unopened RoundTrip/Recovery, never
hide failed cases. All requested source assets remain unchanged. P11's supported
bound implementation and full-job certification are reported separately. If any
mandatory metric lacks a continuous bound, whole job remains Unverified and GateC
remains open, with the next mathematical work identified rather than a false pass.

## Remaining P11 acceptance work

- [ ] Enclose recognition/CLR/sweep, station and transported-frame uncertainty.
- [ ] Bound full section/axis and CutEnvelope metrics independently.
- [ ] Cover remaining sewing trims/generated projections/native location chains.
- [ ] Enclose raw-import/processing reference change before total P12 acceptance.

P11B independently encloses station/frame arithmetic conditional on stored data;
source recognition/marker uncertainty is still open. It adds mandatory
CarrierReference and composed ErrorBudget. Full regression164executions passes;
this does not close the unchecked full-job obligations above. See
[P11B evidence](../../p11b-verification.md) and
[P11C discovery](../../research-p11c-trim-envelope.md).

Supported bound implementation/tests above are verified; these open items prevent
whole-job P11 completion. See docs/p11-verification.md.
