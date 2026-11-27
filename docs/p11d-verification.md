# P11D trim restrictions, source reference and budget verification

Status: the implemented P11D slice passed regression. Full P11 acceptance
remains **Partial**. Neither supplied job has a finite whole-job maximum-error
upper bound or GeometryCertified=true. No straight product STEP or 0.05 mm
end-to-end certificate is published.

## Implemented scope

Method `p11-representation-4` preserves strict trim matching and adds a fallback
for exactly identical pcurve bases with different restrictions or segmentation.
Unique loop pairing preserves outer/inner role and orientation. Every active
parameter cell has exactly one source and one target occurrence. Wrappers must
contain the actual edge range; unaudited projections, one-ULP gaps/overlaps,
periodic chart changes and unsupported placements reject.

Every matched span receives a continuous 3D curve bound. Original and new split
endpoints are bounded against the opposite full curve at the common parameter.
Additional stored interior vertices reject until separately covered. These
synthetic exact-split/wrapper fixtures do not establish correspondence for the
41 unresolved pairs in the supplied cut.

Native normalization evidence separates support, 3D curve/stored-vertex and
material trim correspondence. Complete face/wire/edge/vertex copy history is
checked with oriented occurrences. A foreign processing fingerprint rejects
before comparisons. Unchanged support and 3D data do not prove unchanged
pcurve-defined material; raw STEP transfer is a separate unresolved obligation.

Conditional native cylinder/torus support maps use explicit ideal supports from
stored carrier coefficients and outward arithmetic. They exclude full section,
finite sweep/trim, interface/marker recognition and pose-ball membership. The
mandatory complete CarrierReference row remains unresolved.

The budget composer applies `eNext <= L*ePrevious + stageUpper` sequentially with
outward arithmetic and explicit source/target reference identities. Missing
displacement or Lipschitz evidence, duplicate stages and incompatible chains
reject. Alternative regions use max only after each complete path is composed
and the supplied required-region set is covered. The utility does not prove its
caller's geometric evidence. Actual reports retain five stage obligations:
raw STEP transfer, normalization material, source carrier/datum,
unbend/assembly material and P12 STEP transfer.

## Fresh verification

Release build ran at 2026-11-16 15:42:26--15:42:43 UTC and returned 0. The solution
had 0 errors and 6 known facade warnings. Separate net481 x86/x64 builds each had
0 errors and 0 warnings. The Macad4.4.2193/OCCT7.9.1 stack remains locked.

All ran at 15:42:43--16:01:14 UTC and passed **190 executions, 0 failures**:
Runner 5; Kernel 25; GateA clients 12; Policy 5; Math 7; Support 11; Carrier 16;
Scope 6; Datum 8; Comparator 5; Partition 13; Unbend 8; Join 9; Join clients 9;
Validation 51. Validation includes all 10 new P11D cases. Both client groups
exercise actual net10, net481 x86 and net481 x64. The three diagnostic manifests
contain the new normalization audit and budget ledger with verified artifact
SHA-256 and byte counts.

RoundTrip and Recovery alone are NotRun. All therefore remains Incomplete, with
captured outer process exit 2; these passing implemented cases do not close Gate C.
The evidence collector passed **319 checks**, including actual case records,
fresh native identities, all six client runtime labels, locked native dependencies
and unchanged source/input hashes. Production/test/build source hashes match the
pre-build snapshot and their timestamps precede the final build. No source was
edited during or after that build and regression.

- [Build log](../debug_output/environment/p11d-release-build.txt)
- [Build exit capture](../debug_output/environment/p11d-build-exit.json)
- [All log](../debug_output/environment/p11d-all-verification.txt)
- [All exit capture](../debug_output/environment/p11d-all-exit.json)
- [All case summary](../debug_output/checks/20261116T154243869-40fafcdd14474513ab3438a8e6a8c21c/summary.json)
- [Collected fixture results](trim-reference-budget-fixture-results.json)
- [Frozen source/binary/input hashes](../debug_output/environment/p11d-tested-source.json)
- [Initial evidence audit: 319 checks](../debug_output/environment/p11d-delivery-audit.json)
- [Final checkpoint audit](../debug_output/environment/p11d-checkpoint-audit.json)

Retained RED reports demonstrate failures before the corresponding implementation
or guard. Their GREEN counterparts are included in the final Validation run.

| Regression | RED evidence |
|---|---|
| Exact edge segmentation | [Unverified instead of Verified](../debug_output/checks/20261116T152115419-b1765b4b1e994bdc93a74186aa94e6c4/Validation.json) |
| Exact trimmed-curve wrapper | [Unverified instead of Verified](../debug_output/checks/20261116T152120537-df8c6503ee8b4f75963218390b251873/Validation.json) |
| Native normalization reference separation | [Missing audit](../debug_output/checks/20261116T152604410-f70bac1a507b4a61a819ff186265f586/Validation.json) and [incomplete support coverage](../debug_output/checks/20261116T152845311-9ec4c2ecaa0447cba60f389f07c7a94c/Validation.json) |
| Torus support coefficient bound | [Unsupported torus](../debug_output/checks/20261116T152612235-a0f4b48798ff4f20aef12e0b2517cc99/Validation.json) |
| Sequential budget composition | [Unimplemented composer](../debug_output/checks/20261116T153036347-402cbd9ae93941c0b9ce0acefa0f42a9/Validation.json) |
| Source carrier support map | [Unimplemented support map](../debug_output/checks/20261116T153442769-0d57740fa8a94348a28ee862761df2b9/Validation.json) |
| Additional stored interior vertex | [Omitted occurrence was not rejected](../debug_output/checks/20261116T153951095-9553ef4c464e4961ab3d9c265bf1a392/Validation.json) |

## Supplied input results

| Input | Trim pairs Verified / total | Exact-restriction fallback matches | Verified / Unverified / Failed metrics |
|---|---:|---:|---:|
| 3dtube_cut.STEP | 39 / 80 | 0 | 356 / 172 / 0 |
| 3dtube_ori.STEP | 12 / 42 | 0 | 140 / 105 / 0 |

The supplied cut has **no new proven trim pairs**. Exact split/wrapper support
currently closes synthetic fixtures only. The cut native report has 528 metrics
and includes the optional normalization audit; the original report has 245 and
does not include that optional audit. Its historical `.p11c.json` filename is
retained, but both reports contain method `p11-representation-4`.

- [Cut native report](../debug_output/kernel-checks/20261116T155704702-53393e08591c47f9a25cac83cd2fff48/cut.p11d.json)
- [Original native report](../debug_output/kernel-checks/20261116T155704702-53393e08591c47f9a25cac83cd2fff48/3dtube_ori.STEP.p11c.json)
- [Cut normalization reference audit](../debug_output/kernel-checks/20261116T155704702-53393e08591c47f9a25cac83cd2fff48/cut.normalization-reference.json)

The cut normalization rebuilds **45 pcurves**, with 36 tolerance-update
occurrences. All 49 support and all 49 3D curve/stored-vertex groups are Verified.
Their maximum local uppers are respectively `1.329540991424337e-13` mm and
`1.1761496746596417e-13` mm. Only **16/49 normalization trim domains** have exact
correspondence; 33 remain Unverified. These small support/3D bounds do not bound
material-domain changes. Raw exact-invalid status remains explicit and the
normalization material upper is null.

Each supplied job has 28 Verified conditional source carrier support maps,
maximum `1.1027710245094659e-12` mm. Complete CarrierReference and Section remain
Unverified. Existing conditional terminal scalar bounds are preserved:

| Input | Terminal A upper (mm) | Terminal B upper (mm) |
|---|---:|---:|
| 3dtube_cut.STEP | 0.002776377 | 0.001001332 |
| 3dtube_ori.STEP | 1.990e-13 | 4.264e-13 |

This table rounds upward; native JSON retains full binary64 values. These are
local conditional bounds, excluding source recognition and reference uncertainty.

Both jobs contain every required metric kind, zero Failed metrics, five explicit
budget stage rows and a null composed job-path upper. Whole jobs remain
Unverified, MaximumErrorUpperBoundMm=null and GeometryCertified=false. Raw STEP
transfer, normalization material, full source reference and complete error
composition are unresolved. Diagnostic manifests retain ProductStepPublished=false.

Original source STEP SHA-256 values remain unchanged:

- cut: `eb2ceb68caf7431c8e9fd22c66e2d80263338dc832749446cf4a5f1a850ad882`
- original: `21f34cd663cef0e549a0cbe5e5fdb57c7c0fb53e2099a14d5eb87b0d09df14d8`

## Remaining acceptance work

Prove complete material-domain correspondence for generated/perturbed and
nonidentical parameterizations, including all unresolved supplied-cut pairs.
Exact synthetic restrictions do not resolve those pairs. The raw cut remains
exact-invalid and its normalization rebuilds pcurves; a complete reference bound
must account for both validity/semantics and changed material domains.

Bound full source section/carrier/sweep/interface/marker recognition and its
sensitivity, raw STEP translation, normalization material and complete-path
uncertainty. Local support and datum arithmetic do not discharge those stages.
P12 AP203 export/re-import remains unopened until its pre-export obligations are
resolved. Recovery, wider P07 fixtures/B004 and product/UI/controller work also
remain open.

See [research](research-p11d-trim-reference-budget.md),
[method](geometry-validation-method.md), [inline review](p11d-inline-review.md)
and [execution plan](superpowers/plans/2026-11-16-step-tube-unbend-trim-reference-budget.md).
