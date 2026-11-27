# P09 execution slice: rigid pieces and bend replacements

Scope: approved master P09 only. Input is the cut processing solid, selected A/B
datum and clocking; output owns ordered pre-fuse solids along +Z. No assembly,
STEP publication, compensation, controller changes or accuracy certificate.

1. Audit Macad4.4 release signatures and OCCT7.9.1 transform implementation.
2. RED: open Unbend suite with six master cases, source/mutation guards and
   independent NonPlanarMarked fixture. Markers and frame tables use constants,
   not the frame engine. Full-wall rational slots and bevels follow master §7.
3. Resolve fresh datum and partition; bind source fingerprint and verify segment
   ownership agreement. Retain partition for subsequent inverse comparisons.
4. Transform each complete line solid with copyGeom=true/copyMesh=false. Retain
   source IDs, native history, forward/inverse matrices and immutable fingerprints.
   Check ordered face/wire/edge/vertex history and numerical metadata.
5. Replace every arc by an annular cylinder at its developed station interval,
   length CLR*abs(angle). Check exact-valid closed solids, analytic annular caps,
   opposing normals, radii, centers and adjacent station coincidence before fuse.
6. Compare each rigid piece against its source through inverse(output); require
   face and edge observation coverage. Keep Unverified/null bound regardless of
   observed residual. Verify immutability and fail on modified outputs.
7. GREEN: targeted Unbend, full build and All regression. Save per-piece BREP and
   managed reports; audit original hashes and record unopened downstream suites.
8. Review inline (no agents), update status/readiness/results and evidence.

Review: inverse(self) is insufficient for clocking; independent physical marker
axes, bounds and spline control-net checks are required. No default-volume
equality assertion on transformed spline solids (B004). Copy history orientation
must be restored per occurrence (P08 finding). Root has no Git repository; work
continues in the authorized workspace without initializing one.

Rollback: leave new APIs/suite closed if native acceptance fails; preserve logs,
source assets and prior evidence. Never relax numerical policy to pass a case.

## Execution outcome

All eight steps complete for this supported P09 slice. See docs/p09-verification.md
for 121 passing regression executions, eight Unbend cases, three killed mutations,
pre-fuse artifacts and explicit downstream limits. Review performed inline; no agents.
