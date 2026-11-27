# P09 inline review

Reviewed against approved master P09 and concrete rigid-pieces slice. No agents
were used. Root is not a Git repository; no worktree or repository was created.

Resolved findings:

- A location-only transform would retain shared geometry. The engine explicitly
  uses copyGeom=true and checks independent surface/3D curve handles and native
  subshape history. All occurrence orientations are restored from the source.
- Inverse(self) comparison can accept consistently wrong transported clocking.
  Independent physical one-sided hole walls and constant source/frame tables
  verify both downstream straights, reverse datum and offset. Actual frame-reset
  mutation reaches and fails the single-wall oracle.
- A stored TrimmedCurve can become its basis Line in OCCT NewCurve2d. The edge
  interval is checked separately and enclosing trim wrappers normalized before
  full basis representation comparison; finite point probes are not a fallback
  for changed nonplanar representation.
- A rational slot can produce SurfaceOfExtrusion, previously rejected by P07.
  Exact copied line/BSpline/Bezier extrusion control nets now supply enclosure.
  Unknown bases, nonpositive weights, excessive nets and unsupported continuation
  reject. Official source reveals approximation for offset bases and possible
  clamping outside the basis domain; neither is silently accepted.
- Reports initially had regional source face indices without explicit links to
  original source/cap IDs. A RED regression now requires each rigid output face
  to identify exactly one original source face or P08 partition cap.
- Annular replacement construction avoids the bridge's missing Boolean fuzzy
  setter. It extrudes an annular face; no unverified default fuzzy value is used.
- A mutable candidate/history pair alone could conceal edits. Immutable BREP
  fingerprints bind source/partition/output before subsequent Verify calls;
  removing an actual output face rejects without modifying original geometry.
- Native circle/cylinder wrappers are explicitly disposed. Result owns all
  output shapes, partition and history builders; cleanup also runs on failure.

Acceptance remains limited to pre-fuse pieces. Default/adaptive spline volume
agreement is not used as a geometric certificate (B004). Comparator observations
remain Unverified with null upper bounds. No join, AP203 publication, controller
integration or manufacturing compensation is included. Full regression, mutation
and delivery-audit evidence is linked from p09-verification.md.
