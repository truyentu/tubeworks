# P08 topology-local B-rep partition execution slice

Execute inline using the approved spec/master P08 and the user's explicit request
to implement partition and region/trim/cut-wall correspondence. No agents, Git
initialization, unbend, controller operation or dependency replacement.

## Design and reviewed refinement

P07 already establishes complete native cylinder/torus interface rings. The
recommended path is **extract full face regions and cap their existing rings**.
This refines the master's generic bounded splitting tool: a Boolean intersection
is unnecessary when every partition boundary is already an edge in the input.
Finite-face Splitter remains an alternative for future inputs lacking this
topology; an infinite-plane/half-space split risks capturing adjacent legs. This
slice rejects missing/ambiguous native ring topology rather than inventing a split.

Copy the source with `BRepBuilderAPI_Copy(source,false,false)`: topology is
independent, while unmodified support/curve/pcurve geometry is shared. Audit the
copy's ModifiedShape lineage. No geometry-mutating API, sewing, healing,
SameParameter or tolerance update is used. Explicit-plane MakeFace only adds
existing wires; it avoids the wire-only overload's tolerance/SameParameter work.

For each interface, select exact ring edge occurrences from the preceding
segment, reverse them, order by shared native vertices, and build two closed
wires. Make one annular planar cap and use its opposite orientations in the two
adjacent regions. Assemble independent shells/solids from entire copied source
faces and these caps. Never select by a spatial half-space, nearest axis or box.

Validate output independently against the original source and copy history:

1. Every source face occurs exactly once in its prescribed segment, with unchanged
   orientation/location and shared support. No unexplained output face is allowed.
2. Every original wire and its ordered edge occurrences map through copy history;
   3D curves, parameters, vertices, stored pcurves and entity tolerances are retained.
   Periodic seams/split faces are handled as actual occurrences, without outer/hole
   wire-count heuristics or radial-cut assumptions.
3. Each cap has exactly the two expected rings, native vertex-connected loops,
   positive annulus area, two adjacent owners and opposite oriented uses. Each
   region has one connected closed two-use boundary, exact validity and positive
   volume. Original source topology remains independent.
4. Cancel paired caps and rebuild the exterior source shell/solid. Check its
   original face/trim coverage and topology, and run the P07A comparator on this
   exterior and on each region's retained external faces. Volume is diagnostic.
   All provisional distances must have face/edge coverage and no observed failure.
5. Result retains Unverified geometry, null maximum-error bound, and native handles
   only in scoped IDisposable objects. Reports contain job/region IDs and indices,
   never native handles. This does not claim Gate B/C or 0.05mm certification.

## Tasks

- [x] Research/API audit: NotebookLM first, release-specific wrapper headers and
  official OCCT7.9.1 implementations; record limitations and design review.
- [x] RED: add PartitionChecks and register Partition in runner/Check.ps1. Cover
  supplied cut/original, full-wall spline preservation, close parallel legs,
  180/225degree bends, nonplanar/same-axis paths, straight-only, interface rejection,
  and deliberate lost face/trim/cap/extra material mutations.
- [x] Implement scoped result/managed report, native topology-local caps/regions,
  copy lineage and independent correspondence verifier. Cleanup on every failure.
- [x] Run Partition cases, investigate root causes without changing policy or
  weakening expected invariants, save pre-transform BREP and managed diagnostics.
- [x] Review inline, run build + All after relevant passes; preserve Framework
  client matrix and source hashes. Update readiness/status/master/fixture evidence.

Files: `src/Tube.Cad/{RegionPartitioner,PartitionVerifier,PartitionTopology,PartitionCurveIdentity}.cs`,
`src/Tube.Domain/PartitionModel.cs`, `tests/Tube.Checks/PartitionChecks.cs`, runner,
`scripts/Check.ps1`, and P08 research/API/verification docs.

Commands (locked SDK/runtime, no installs):

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Build.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Check.ps1 -Suite Partition
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Check.ps1 -Suite All
```

Expected remaining unopened suites: Unbend, Validation, RoundTrip, Recovery.
Partition artifacts are bent local pieces, not straight STEP output.

Final checkpoint:113executions pass/0failures, including13Partition cases.
History-map orientation, cached planar pcurve representation and common-reference
volume observations were reviewed explicitly; no geometry certification follows.
See [verification](../../p08-verification.md).
