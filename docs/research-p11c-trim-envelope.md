# P11C discovery: remaining trim and envelope bounds

Status: DiscoveryOnly. No production method is approved by this research note.
Continue the authorized P11 work; P12 still requires its own reference/round-trip
evidence. Locked stack remains OCCT7.9.1/Macad4.4.2193.

## Fresh native survey

A standalone read-only probe under debug_output/p11c-trim-survey constructs the
actual supplied cut pipeline and reads every original/pre-fuse/final trim using
the existing P10 native ownership. It is outside the product/test solution and
does not modify recognition, transformation, tolerances or source assets.

Evidence: cut-trims.json and unresolved-summary.json in that directory.
There are80paired face comparisons:

-39exact trim matches:28cylindrical,10B-spline and1planar.
-41unresolved pairs:26cylindrical and15planar.
-8planar pairs have unique exact coefficient/range/orientation matches but their
  source generated projections are unaudited (28edge occurrences in total).
-The remaining33pairs (26cylindrical/7planar) fail strict coefficient/range matching.
  All surveyed target pcurves are stored/audited. The survey is diagnostic data,
  not proof that every mismatch is harmless rounding or a bijective reparameterization.

One native example changes a line's constant V from90.26792408591456to
90.26792408591457. That small observation cannot justify treating every UV trim
as identical, nor does it prove the material interior or closed-loop coverage.
Keep the exact-match path and its supported spline proofs intact.

## NotebookLM assessment

Notebook b9438774-8fa9-4a93-8d0b-99a18ee704db, conversation
10dc5f93-70e6-43b2-bb61-03156fe9ae0a; async query8c5fd9af7638 completed.
The notebook supplies no indexed OCCT7.9.1 certified trim/extrema solver. Its
generated answer proposes homotopy/reach claims and counterexamples, but its sole
returned citation is a paragraph about topological disks from source
9dc282d1-02c8-40e4-a3ea-de7ce504273f. That paragraph does not support those claims.
Raw source content was inspected: Discrete Differential Geometry, An Applied
Introduction, Keenan Crane,2025-01-29; it does not establish the requested bound.
Native source search is disabled on the configured server; no configuration or
credentials were changed. Do not use the generated counterexample/claims as proof.

In particular, closeness of boundaries as unparameterized sets differs from a
continuous parameter-corresponded homotopy with a uniform displacement bound.
Any winding/domain argument must state which one it assumes, preserve holes,
orientation and periodic seams, and prove its connection to the actual bounded
B-rep. No general homotopy shortcut is implemented.

## Next implementation constraints

1. Generated planar projection: audit direct3Dcurve/plane/pcurve coefficients or
   enclose the projection residual and prove its effect on the trimmed domain.
   Kernel tolerance, a stored/generated flag or a copied pcurve is not enough.
2. Reparameterized trims: start with a narrow independently provable family,
   retain unique oriented loop/edge correspondence, and derive a complete-domain
   bound. Never replace exact identity with an arbitrary coefficient epsilon.
3. CutEnvelope: enclose the full trimmed material in the requested direction and
   pair that upper enclosure with actual bounded witnesses giving a lower one.
   Include interior extrema, all3Dcurves and stored vertices. A control net alone
   can be too loose; an untrimmed maximum may be outside the face. Fixed refinement
   budgets must return Unverified if the requested0.05mm gap is not established.
4. Native location chains and source carrier/section/normalization uncertainty
   remain separate proof obligations. Compose stages into ErrorBudget only after
   their domains and coverage align. The numeric station/frame result from P11B
   does not supply those missing source bounds.

Required RED fixtures include reparameterized planar/cylindrical loops, lost hole,
reversed loop, near seam, narrow feature, shifted domain, projection residual,
hidden interior terminal peak, trimmed-out maximum and unresolved denominator.
Save a concrete execution slice before modifying production coverage.
