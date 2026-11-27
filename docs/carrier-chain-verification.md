# P06 bounded carrier chain verification — 2026-11-16

The bounded line/arc carrier core is implemented and verified on the supplied
processing-imported STEP files and native analytical fixtures. **81 implemented
test executions pass,0failures**, including16Carrier cases. This is recognition
evidence; straight STEP output and0.05mm geometric certification are not implemented.

## Verification evidence

- Build: `powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Build.ps1`,
  exit0; full solution0errors/6known bridge-facade MSB3277 warnings. Separate
  net481x86/x64 targets each build with0warnings/0errors.
  [Build log](../debug_output/environment/carrier-chain-verified-build.txt).
- Carrier-only run:16/16passed, exit0.
  [Summary](../debug_output/checks/20261115T180017988-accd9ce456294b5982c32880eca7876f/summary.json).
  The final full run also verifies the subsequently strengthened torus ownership assertions.
- Final `Check.ps1 -Suite All`:81passed,0failed, exit2/Incomplete because
  Comparator,Partition,Unbend,Validation,RoundTrip,Recovery are NotRun/unopened.
  [Summary](../debug_output/checks/20261115T180221090-91dab49267734ded9357138413856be5/summary.json),
  [Carrier cases](../debug_output/checks/20261115T180221090-91dab49267734ded9357138413856be5/Carrier.json),
  [console log](../debug_output/environment/carrier-chain-verified-all.txt).

| Execution target | Passed |
|---|---:|
| Runner | 5 |
| GateA kernel | 25 |
| net10 client | 4 |
| net481x86 client | 4 |
| net481x64 client | 4 |
| Policy | 5 |
| Math | 7 |
| Support | 11 |
| Carrier | 16 |
| Total | 81 |

RED missing-API evidence precedes production implementation in
`debug_output/environment/carrier-chain-red.txt`; the opposite-semicircle
correspondence regression has separate `carrier-semicircle-red.txt` and
`carrier-semicircle-green.txt` evidence. Existing full GateA acceptance remains Passed.
Log names use UTC; the local checkpoint date is2026-11-16 (UTC+7).

## Supplied cut result

Recognizer input is **only** `3dtube_cut.STEP`'s exact-valid processing solid plus
its numerical policy; the original model is used separately as a test oracle.
OD34/ID32mm is inferred from paired skins rather than imposed as a section filter.

- Seven ordered segments: Line/Arc/Line/Arc/Line/Arc/Line.
- Six paired physical interfaces, each retaining inner/outer source edge IDs.
- All49source faces occur exactly once as28carrier faces or21payload faces.
  All5`BSplineSurface` cut faces remain payload; notch/cut cylinders are not
  misclassified as tube carrier.
- CLR100/150/150mm; bend magnitudes48.4324660805966,70.0000000000002,
  89.25944831343785degrees. Signed sweeps depend on the provisional traversal.
- Internal line lengths249.99302857417848 and346.8952068483534mm.
- Terminal external endpoints and terminal lengths are null. No total developed
  length is returned; original stock length is not reconstructed from cut ends.

[Final chain artifact](../debug_output/kernel-checks/20261115T180331514-d47d10059d1849b5af0365a28095dcc8/3dtube_cut.STEP.carrier.json).
This records geometry observations and face ownership, not a transformed or
feature-preserved output solid. JSON segment kinds are0=Line,1=Arc.

## Implemented method and regression coverage

1. Read actual shared-edge topology and world-space bounded face range observations.
   Group infinite analytic supports with pairwise consistency, then separate
   resolved disconnected axial/angular range components.
2. Require real cylinder/torus shared boundaries. Validate circle radii, centers,
   axes, bounded component membership and G1 tangency. Assemble signed circle
   spans; measure total missing and duplicate angular coverage separately.
3. Build bounded skin paths, match inner/outer region geometry and interface
   centers in either orientation, and require exactly one eligible pair.
4. Return immutable managed chain metadata, source patch ownership and payload.
   Reversed traversal flips tangents and signed sweeps without changing ownership.

Native fixtures verify hollow90/180/225degree bends; CLR20half-turn with6mmleg
clearance; a nonplanar two-bend chain; a9segment same-axis-terminal chain; separated
coaxial patches; merged/separated torus U patches; and opposite occupied
semicircles with identical endpoints and sweep magnitude. Analytical primitive
recipes and volume oracles are independent of the recognizer. Saved fixture facts
and chain JSON are beside the final chain artifact, including
`same-axis-ends.carrier-fixture.json`.

Negative cases reject a solid rod, a damaged annular interface, and an ambiguous
stepped bore. Supplied source/cut graphs agree despite split periodic faces.
Input exact validity, volume, face count and tolerances remain unchanged by recognition.

## Inline review and limits

Review was performed inline without delegation or a Git root. It checked bounded
versus infinite support identity, clique grouping, ring gap/overlap handling,
opposite-semicircle correspondence, nonmutating candidate alignment, reversal,
unit tangents/G1, unique ownership and unresolved terminal metadata.

Bounded UV rectangles are conservative recognition observations. They do not
prove complete trimmed material coverage or terminal extrema. The current code
can conservatively reject unusual cut topology; the16cases do not establish
universal support for every cut. Full bend-feature scope classification and
supported partition topology remain P07 work. `ScopeValidated`,
`TerminalDatumResolved` and `GeometryCertified` remain false.

Raw cut import remains exact-invalid as previously recorded in B001. Explicit
`ImportForProcessing` normalizes an independent copy, retains raw facts and
Unverified geometry status, and supplies the exact-valid shape used here.
Recognition does not conceal or repair that raw finding. Worker IPC capabilities
remain import/inspect only; no GUI/controller/motion/laser action was added.

Next: P07scope/CutEnvelope, followed by P07Acomparator feasibility before
partition/unbend. GateB/C and final0.05mm round-trip certification remain open.

Source STEP SHA-256 values rechecked unchanged after verification:

```text
3dtube_ori.STEP  21f34cd663cef0e549a0cbe5e5fdb57c7c0fb53e2099a14d5eb87b0d09df14d8
3dtube_cut.STEP  eb2ceb68caf7431c8e9fd22c66e2d80263338dc832749446cf4a5f1a850ad882
```

Implementation: `src/Tube.Domain/{AngularCoverage,TubeModel}.cs`,
`src/Tube.Cad/{CarrierObservationReader,CarrierRegions,CarrierInterfaces,CarrierRecognizer}.cs`,
`tests/Tube.Checks/{CarrierChecks,CarrierFixtureBuilder,Program}.cs`, `scripts/Check.ps1`.
Native API audit: [carrier-chain-api-map.md](carrier-chain-api-map.md).
Execution plan: [P06 slice](superpowers/plans/2026-11-16-step-tube-unbend-carrier-chain.md).
