# S05a verification — 2026-11-16

Support7/7 cases passed in the full run:
`debug_output/checks/20261115T170712927-12dc2d1572f64c97a907f1fe0de60a2f/summary.json`.
All implemented suites total61 executions,0 failures. All exits2/Incomplete because
Carrier,Comparator,Partition,Unbend,Validation,RoundTrip,Recovery are unopened.
GateA remains passed. Build0 errors/6 existing facade warnings; standalone net481
client builds0 warnings. Logs: `debug_output/environment/support-inventory-{red,review-build,all}.txt`.

`SurfaceSupportInventory.Extract` snapshots all bounded faces without changing
their geometry. Cut input alone gives49 rows, including5 B-spline faces and12
torus patches. Grouping finds8 body cylinder supports R16/17 and6 bend supports
CLR100/150/150 with minor R16/17. Separate cut supports include R7.7589299066
and25mm. Original split periodic faces give14 analytic groups with2 patches each.
These are support observations, not selected/ordered carrier segments.

Tests verify restricted parameter ranges, nonidentity analytic placement and an
additional TopLoc translation; the old snapshot remains unchanged. Managed
grouping tests verify unsigned-axis/origin equivalence, separate close supports,
all6 input permutations of a nontransitive tolerance chain, duplicate index,
resource count, finite geometry and positive-radius guards.

Inline review confirmed native wrappers are disposed, snapshots contain copied
values only, policy is explicit, no support averaging occurs and ambiguity does
not depend on first-match enumeration. The representative is a real source support;
it is not a fit or a geometry replacement. UV rectangles are diagnostics of face
restriction, not a bound on trimmed-face coverage or axial extrema. Face indices
are local to one traversal and cannot identify source entities after editing.

Source SHA256 remains:

- ori: `21f34cd663cef0e549a0cbe5e5fdb57c7c0fb53e2099a14d5eb87b0d09df14d8`
- cut: `eb2ceb68caf7431c8e9fd22c66e2d80263338dc832749446cf4a5f1a850ad882`

S05a does not select OD/ID, construct a centerline graph, certify bend scope,
compute terminal envelopes, transform portions or emit straight STEP. The next
slice must combine bounded topology and analytic geometry rather than treating
coaxial support equivalence as physical segment connectivity.
