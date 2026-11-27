# P11E planar trim transport verification

Status: the implemented planar transport slice passed final Release/All regression.
Full P11E/P11 acceptance remains **Partial**. No straight product STEP, GUI or
0.05 mm end-to-end certificate is produced by this slice.

## Change and scope

P09 previously left planar pcurves to native regeneration after transforming the
3D curves and surfaces. OCCT7.9.1 NewCurve2d explicitly skips planes. Rounded
regenerated coefficients then prevented exact source/output trim correspondence.

P11E preserves independent clones of source planar pcurves on the native
history-mapped rigid output, with identical bounded parameter ranges. P09 now
checks stored independent output representation and exact coefficients/ranges.
The source, supports, 3D curves, vertices and tolerance values are retained.
Exact-valid output, source immutability, native ownership and continuous geometry
bounds remain mandatory. Unsupported placements, seam/degenerate cases, shared
output, unknown history and mismatched ranges reject.

The comparator mathematics and `p11-representation-4` are unchanged. The actual
pipeline representation changes, so source/binary hashes bind this checkpoint.
Stored exact source UV identity is used instead of an approximate trim matcher.
The method does not supply a general perturbation/homotopy or periodic-domain proof.

## RED/GREEN evidence

| Case | Reproduced failure | GREEN scope |
|---|---|---|
| PlanarRigidTrimIdentity | 36 payload edge occurrences lacked independent stored pcurves | Every actual payload planar occurrence retains exact source coefficients/ranges; source fingerprint unchanged |
| SuppliedPlanarCorrespondence | 15 actual planar pairs lacked a full bound | All 16 planar pairs bounded, including the one previously matched pair |
| PlanarTrimTransportGuards | Foreign source/history threw raw SEHException | Controlled UnbendCorrespondenceFailure; shared output/range mismatch reject; native output-pcurve mutation cannot affect source |

- [Identity RED](../debug_output/checks/20261116T163056695-d58cd410498a4cb7b41ed3513e256bb3/Validation.json)
- [Planar pairs RED](../debug_output/checks/20261116T163135019-2f3c29cf09c8431da0736ab07818c382/Validation.json)
- [History guard RED](../debug_output/checks/20261116T163740869-53a6c16afc2942faa9474a47ac3b0f8e/Validation.json)
- [Legacy integration assertion reproduction](../debug_output/checks/20261116T164301385-512d82bef4cc45c0a905069f45d0f60d/Validation.json)

The old TrimEnvelopeSupplied assertion demanded 36 generated planar assembly
projection rows and one planar trim remaining Unverified. After explicit storage,
the source assembly pcurves are stored and the trim has exact domain identity.
The integration assertion now requires zero generated assembly-source rows, that
exact trim identity and its finite continuous support bound. Independent residual,
one-ULP conic audit, unaudited projection, lost-hole and changed-domain tests remain.
The initial All attempt was stopped early after discovering this obsolete
assertion; its build/log/source snapshot is retained under the `p11e-` prefix.
Only the completed `p11e-final-` build/All run will define final evidence.

## Final verification

Final Release build ran on 2026-11-16 at **16:45:39--16:46:04 UTC**. It returned 0,
with 0 errors / 6 known facade warnings. Separate net481 x86/x64 builds each had
0 warnings/errors. The native stack remains locked Macad4.4.2193/OCCT7.9.1.

All ran at16:46:04--17:05:58 UTC and passed **193executions,0failures**:
Runner5; Kernel25; GateA clients12; Policy5; Math7; Support11; Carrier16; Scope6;
Datum8; Comparator5; Partition13; Unbend8; Join9; Join clients9; Validation54.
Both client groups use actual net10, net481 x86 and net481 x64. Validation includes
the3new P11E cases and the existing independent geometry negatives.

RoundTrip/Recovery alone are NotRun. All correctly remains Incomplete with outer
process exit2; passing implemented cases does not close GateC. Evidence collection
passes **382checks**, including actual case records, both supplied native reports,
all6runtime labels, three fresh diagnostic manifests and their artifact hashes,
locked dependencies, source/binary/input identities and frozen historical evidence.
Product/test/build source and root controls match the pre-build snapshot, with
timestamps no later than final build start. No such source was edited afterward.

- [Final build log](../debug_output/environment/p11e-final-release-build.txt)
- [Final build exit capture](../debug_output/environment/p11e-final-build-exit.json)
- [All log](../debug_output/environment/p11e-final-all-verification.txt)
- [All exit capture](../debug_output/environment/p11e-final-all-exit.json)
- [All case summary](../debug_output/checks/20261116T164605274-ae32ce1a64ab4444baf58cbad56b5a46/summary.json)
- [Results and native report hashes](planar-trim-transport-fixture-results.json)
- [Frozen tested source/binary/input/history hashes](../debug_output/environment/p11e-tested-source.json)
- [Evidence audit:382checks](../debug_output/environment/p11e-delivery-audit.json)
- [Final checkpoint audit](../debug_output/environment/p11e-checkpoint-audit.json)

## Supplied result and remaining work

Final actual cut results at start A / zero clock offset improve
**39 -> 54 Verified of 80 trim pairs**.
All 15 previously unresolved planar pairs are resolved by representation
preservation. The remaining 26 pairs are cylindrical split/reparameterized trims.
They remain Unverified and no coefficient epsilon is substituted.

| Configuration/input | Verified/total trim pairs | Verified/Unverified/Failed metrics |
|---|---:|---:|
| Native cut,A/0degrees | 54/80 | 365/127/0 |
| Native original,A/0degrees | 14/42 | 138/99/0 |
| Actual diagnostic IPC cut,B/90degrees,each runtime | 50/80 | See individual manifests/reports |

The cut has492metrics including native normalization evidence; the original
has237metrics without that optional audit. Its historical `.p11c.json` name is
retained; both use method `p11-representation-4`. Native evidence:

- [Cut geometry](../debug_output/kernel-checks/20261116T170017238-1454f969009f436f9bd9bbf38c771845/cut.p11e.json)
- [Original geometry](../debug_output/kernel-checks/20261116T170017238-1454f969009f436f9bd9bbf38c771845/3dtube_ori.STEP.p11c.json)
- [36independent planar edge representations](../debug_output/kernel-checks/20261116T170017238-1454f969009f436f9bd9bbf38c771845/cut.planar-transport.json)
- [All16planar comparisons](../debug_output/kernel-checks/20261116T170017238-1454f969009f436f9bd9bbf38c771845/cut.planar-pairs.json)

The three real IPC jobs intentionally use start B /90-degree clock offset.
Their50/80trim matches improve from34/80in frozen P11D IPC. All16planar pairs
are Verified through actual persisted source-face/assembly maps, while30cylindrical
pairs remain Unverified. Face indices and overall trim counts cannot be assumed
identical across datum settings. The evidence collector initially assumed54for
both settings and rejected that assumption before writing its summary; actual
settings, reports and identical native DLL hashes were then checked. No product
or test source changed during this audit correction.

Both whole native jobs and all IPC jobs retain Unverified/null whole-job upper,
GeometryCertified=false and ProductStepPublished=false. Original STEP hashes:

- cut: `eb2ceb68caf7431c8e9fd22c66e2d80263338dc832749446cf4a5f1a850ad882`
- original: `21f34cd663cef0e549a0cbe5e5fdb57c7c0fb53e2099a14d5eb87b0d09df14d8`

This change does not alter the 45 raw-import normalization pcurve rebuilds or
their 16/49 proven material trim matches; 33 normalization domains remain open.
Full source section/sweep/interface/marker reference and complete sequential
error composition also remain unresolved. Local support/terminal/datum bounds
do not certify these missing stages. P12 and GUI remain unopened.

See [plan](superpowers/plans/2026-11-16-step-tube-unbend-planar-trim-transport.md),
[research](research-p11e-planar-trim-transport.md) and
[inline review](p11e-inline-review.md).
