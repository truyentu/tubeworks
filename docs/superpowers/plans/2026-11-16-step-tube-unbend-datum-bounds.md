# P11B independent datum arithmetic bounds implementation plan

> Continue inline with executing-plans and TDD. User authorized remaining tasks
> in order. No agents, worktrees, Git initialization, dependency change or hardware.

**Goal:** Independently enclose station and transported-frame arithmetic before
continuing the remaining P11 geometric reference/section/envelope work.

**Architecture:** Reconstruct reference traversal from CarrierChain and terminal
markers, not the computed DatumSegment stations/frames. Use outward intervals for
line norms, CLR*stored sweep, normalization, initial reference projection and
Rodrigues transport. Add an explicit mandatory CarrierReference uncertainty so
arithmetic verification cannot hide source recognition/CutEnvelope uncertainty.

**Stack:** Existing netstandard2.0 Domain / net10 CAD, locked OCCT7.9.1 worker.

## Method constraints

Stored binary64 carrier and marker values define a **conditional reference**.
They are not proved exact measurements of the source B-rep. Current full-job
acceptance remains blocked by CarrierReference, EndEnvelope, InputReference,
section and unsupported trim data until each receives a separate proof.

Use fixed finite interval Taylor polynomials for sin/cos on[-8,8]radians, with
analytic Lagrange remainders and explicit outward arithmetic. No Math.Sin/Cos
result enters the proof. Large angles return Unverified; no implicit reduction.
Use interval normalization and fail closed on a zero-containing norm or reference
projection branch ambiguity. Verify traversal order, endpoints, station continuity
and each start/end frame. Do not reset frame at a downstream straight.

Clocking is a displacement metric at the stored nominal OD/2; source-to-output
pose uncertainty uses a separately stated local ball enclosure. Reference-carrier
validity remains mandatory rather than absorbed into arithmetic roundoff.

## Execution

- [x] Save NotebookLM/source assessment and mathematical derivation.
- [x] RED: independent trig oracles, known norm/station, nonplanar frame, shifted
  station, downstream frame reset, reverse/offset, ambiguous projection branch.
- [x] GREEN: interval trig/vector operations and immutable datum-bound reports.
- [x] Integrate metrics into GeometryVerifier without changing capability flags,
  acceptance0.05mm, working guard0.005mm, native datum construction or source data.
  Require an explicit composed ErrorBudget: max of separate stage bounds cannot
  become the reported whole-job deviation. Source/STEP terms remain unresolved.
- [x] Verify supplied inputs and existing independent marked fixtures; every
  mandatory uncertainty remains explicit in native and worker reports.
- [x] Review arithmetic/domain assumptions and run affected build/test matrix.
- [x] Update project checkpoint and survey the next remaining P11 slice (DiscoveryOnly).

Evidence: docs/p11b-verification.md; full All164executions/25Validation pass,
0failures. Delivery audit1571checks. Source-to-carrier/terminal and complete-path
geometry accuracy remain unresolved; P11/GateC are not complete.

## Files

Create `src/Tube.Cad/IntervalTrig.cs`, `DatumBoundVerifier.cs`,
`tests/Tube.Checks/DatumBoundChecks.cs`, research/API/evidence under docs/.
Extend `BoundArithmetic.cs`, `ValidationModel.cs`, `GeometryVerifier.cs`, test
registration and script dispatch only as necessary. No STEP publication in P11B.
