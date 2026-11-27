# Workflow Map

PAPER reconstruction: scan surface samples → MLS spine → polygon → G1 arc-line approximation → LRA fitting. [E-005](../evidence/E-005.md), [E-007](../evidence/E-007.md), [E-008](../evidence/E-008.md).

PROPOSED STEP workflow: read solid → identify carrier and centerline → split straight/bend regions → transport frame and compute stations → rigidly transform cut-bearing straights → create straight bend replacements → fuse/validate → STEP export/re-import. [E-012](../evidence/E-012.md).

OPEN: robustness on user STEP data, analytic recognition of NURBS exports, close-bend splitting, sewing tolerances, and physical compensation. No software run or STEP round-trip has been performed.

