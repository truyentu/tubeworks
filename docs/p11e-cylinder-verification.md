# P11E cylindrical trim verification

Date: 2026-11-17 (Asia/Bangkok). Status: **Partial** for full P11E/P11 acceptance.
The exact affine correspondence slice passes its verification. No product STEP,
GUI or 0.05 mm end-to-end certificate is produced.

## What changed

The old matcher rejected an identical cylindrical UV trace if sewing reversed
its line direction, rebased its origin or split its edges. The new fallback
compares axis-line restrictions in their common coordinate using exact dyadic
arithmetic. It requires complete oriented interval coverage, the same chart and
unique outer/inner-loop correspondence. Other curves keep the strict basis rule.

Mapped line/circle coefficient bounds and all two-way stored split vertices
independently bound supported 3D boundaries. Trimmed wrappers, native ranges, placements
and stored vertex coverage are checked. No curve/surface/topology/tolerance in
the unbend/join pipeline is changed. Comparator method is **p11-representation-5**.

## Verification

- Final Release build: exit 0, 0 errors / 6 known facade warnings; separate net481 x86
  and x64 builds each have 0 warnings/errors.
- Final All: **197 executions pass, 0 failures**, including 58 Validation cases and
  the 4 new cylinder cases. All remains Incomplete/exit 2 solely because RoundTrip
  and Recovery are unopened. It is not a full GateC pass.
- Actual net10/net481 x86/x64 GateA and diagnostic Join IPC paths pass.
- 117 source/build files and 25 tested binaries match the
  final snapshot; source timestamps precede the final build. The evidence
  collector checks 657 conditions, including actual case records,
  input identities, native reports and all 3 IPC manifests/artifact hashes.
- Both supplied STEP hashes and 15 unique frozen
  history/source-asset records are unchanged.

New cases:

1. CylinderExactParameterArithmetic: exact low-bit retention and outward endpoint
   enclosures, including subnormals, negatives and extreme scale differences.
2. CylinderAffineRestrictions: independent valid native cylinders, reversed /
   rebased / split angular and axial restrictions, unchanged holes, 3D/pcurve
   wrappers, and a nonidentity rotation/origin/station pose.
3. CylinderAffineGuards: one-ULP gap/overlap, wrong traversal/loop/outer role,
   unaudited projection, shifted line/seam, wrapper containment and lost hole.
4. CylinderAffineBoundaryBounds: displaced new split vertex, independent 0.06 mm
   surface/curve displacement, native/pcurve range mismatch and internal vertex.

RED: the old comparator returned Unverified on independently built exact-valid
equivalent native faces. [RED report](../debug_output/checks/20261116T185532954-c50a47740ed04e83a1528800f1552a7e/Validation.json).
Focused GREEN and final All retain the negative controls.

## Actual supplied results

| Input/configuration | Verified trim pairs | Remaining |
|---|---:|---:|
| Cut native, A/0 degrees | 54/80 | 26 |
| Original native, A/0 degrees | 14/42 | 28 |
| Cut diagnostic IPC, B/90 degrees, each runtime | 54/80 | 26 |

Native A/0 trim counts stay unchanged. **Actual B/90 IPC gains 4 exact UV-domain
matches: 50 -> 54/80 in every runtime.** Their surface bounds are finite, but all 4
3D boundary bounds remain Unverified because phase arguments exceed the audited
[-8,8] trig range. Thus no additional complete face pair is certified. Independent
[IPC readback](../debug_output/environment/p11e-cylinder-ipc-readback.json) checks
the prior/current regions, unchanged geometry and separate metric states.
All 16 planar comparisons stay verified. The remaining cylindrical pairs are not just differently named
parameters: exact coverage reveals nonzero gaps/overlaps and/or different exact
line bases. A Python Fraction audit independently confirms defects in all 26 A/0
cut comparisons. Some coordinate defects are only 1e-16--1e-14 UV units, but their
small size alone does not prove the full material-domain correspondence.

The first reported exact-affine rejection categories on the cut are
22 gap/overlap comparisons and
4 unmatched exact base/chart
comparisons. These are first failure reasons, not mutually exclusive proofs
that each comparison has only that one defect.

The real cut has 365 Verified / 127 Unverified / 0 Failed metrics.
Original has 138 / 99 / 0 respectively.
All native/IPC jobs retain Unverified, null whole-job upper,
GeometryCertified=false and ProductStepPublished=false.

Normalization remains 45 pcurve rebuilds, 16/49 proved trim domains and 33 unresolved;
raw cut exact-valid status, full source section/carrier/reference and sequential
error budget remain separate obligations. P12 and GUI stay unopened.

## Evidence and next step

- [All case summary](../debug_output/checks/20261116T190714821-3fb422f211f7453387cc7b626bc1af6e/summary.json)
- [Final build log](../debug_output/environment/p11e-cylinder-final-build.txt)
- [All log](../debug_output/environment/p11e-cylinder-final-all.txt)
- [Frozen source and binary hashes](../debug_output/environment/p11e-cylinder-final-tested-source.json)
- [Collected results](cylindrical-trim-fixture-results.json)
- [Native cut report](../debug_output/kernel-checks/20261116T192801228-cecebfde6ce24961bcce528fb22d1593/cut.p11e.json)
- [Native cut rejection details](../debug_output/kernel-checks/20261116T192801228-cecebfde6ce24961bcce528fb22d1593/3dtube_cut.STEP.cylinder-rejections.json)
- [Original rejection details](../debug_output/kernel-checks/20261116T192801228-cecebfde6ce24961bcce528fb22d1593/3dtube_ori.STEP.cylinder-rejections.json)
- [Research, derivation and primary-source review](research-p11e-cylinder-trims.md)
- [Inline review](p11e-cylinder-inline-review.md)
- [Plan](superpowers/plans/2026-11-17-step-tube-unbend-cylinder-trims.md)

The immediate missing local bound is audited circle phase reduction for the 4
B/90 exact-domain comparisons. Further acceptance work is a bounded relation for nonidentical/toleranced trim
domains, including exact closures, holes and seams, with repair/reference cost
included in the error budget. The new 2026 topology-first meshing paper explicitly
does not offer formal geometric guarantees; planar homotopy testing also does
not supply a geometric displacement bound. Neither is used as a certificate.
