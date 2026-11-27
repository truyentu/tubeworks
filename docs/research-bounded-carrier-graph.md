# Bounded carrier graph checkpoint — 2026-11-16

> Historical research checkpoint, superseded by the implemented bounded carrier
> chain in [verification](carrier-chain-verification.md) and its
> [execution plan](superpowers/plans/2026-11-16-step-tube-unbend-carrier-chain.md).
> Scope/CutEnvelope and geometric certification remain separate work.

At this research checkpoint, S05a/b supplied native support and shared-edge
snapshots; full P06 recognition was not yet implemented. The observations and
proposed decisions below are retained as pre-implementation evidence.

## Observations from the actual cut snapshot

`debug_output/geometry/cut-interface-rings-diagnostic.json` groups the36shared
cylinder/torus circular boundary pieces into12circle supports at6centers, with
R16/R17at each center. Some circles have2half arcs, others4pieces due to different
seam origins on adjacent surfaces. The angular span sum for each is360degrees.
Coordinates in this exploratory grouping were rounded6decimal places; this is
not a policy-driven recognizer and does not establish gap-free/overlap-free trim
coverage. Production logic must use explicit policy and bounded intervals.

The six center observations (mm, rounded here for readability) are:

| X | Y | Z |
|---:|---:|---:|
|255.024159|0|0|
|329.841577|33.649763|0|
|495.712545|220.688091|0|
|663.078318|260.660475|0|
|985.685633|133.142614|0|
|1140.867983|117.717532|141.770566|

These agree with the independently researched sample carrier interfaces; the
recognizer must consume only the cut solid, not this table or original model.

## Required next graph refinement

1. Candidate interface pieces require **native shared topology** between cylinder
   and torus patches, a circular edge, consistent section radius, circle center on
   cylinder axis and on the torus centerline circle, and G1 tangent compatibility.
   Record rejected candidates; do not treat absence of a recognized edge as proof
   of a feature-free bend.
2. Assemble bounded arcs into rings using their real start radial vector, native
   circle-axis orientation and parameter span, all in one circle frame. Compute
   interval union on S1 and detect gaps/overlaps; summing arc lengths alone can hide
   a removed arc replaced by an overlapping duplicate. Reverse-axis and seam-wrap
   cases need independent angular interval oracles.
3. Pair inner/outer rings only when cylinder centerline and torus centerline also
   correspond, with common section radii across the whole candidate chain. Multiple
   valid choices return AmbiguousCarrier; radius equality alone cannot choose a
   carrier or distinguish a cut cylinder.
4. Separate **bounded physical regions** from infinite support groups. Coaxial
   straight portions may be separate segments; disconnected cut patches may still
   belong to the same segment. Use bounded axial intervals, topology/connectivity
   and candidate interfaces. A simple one-node-per-infinite-support graph cannot
   satisfy the approved close-leg/same-support cases.
5. Torus periodic faces can be split along either parameter. Determine angular
   interval union in a common world-space centerline frame. Do not assume each
   face's U span equals the full bend angle or assume every bend is under180deg.
   Signed traversal must match the incoming tangent, including the180deg case.
6. Require a unique open G1 chain with2terminal straight regions and consistent
   OD/ID. Terminal CutEnvelope extrema and final A/B datum belong to P07; never
   substitute the ori length or terminal boundary vertices for full bounded extrema.

Before P06 coding, audit any additional native calls for parametric/world-frame
interval extraction and save concrete structures/merge/order/ambiguity rules and
test bodies in its execution slice. S05a/b tested APIs remain reusable inputs.
P07 scope/annular fullness and P07A comparator still precede partition/join;
no final0.05mm certification is inferred from this graph work.
