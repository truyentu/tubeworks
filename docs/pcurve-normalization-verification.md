# Explicit processing import verification

2026-11-15, selected Macad4.4.2193/OCCT7.9.1, SDK10.0.404/runtime10.0.15. Implemented inline under approved P03 bounded-healing scope; no subagents and no original-file changes.

Implemented `PcurveNormalizer` and `StepGateway.ImportForProcessing`. Raw `Import` and worker ImportInspectSmoke retain the raw exact-validity result. The explicit processing path keeps `SourceFacts`, normalized `Facts`, detailed adjustment report and limitations. All repairs use an independent copy. Only pcurves and tolerance metadata are updated; source3D curves/support surfaces are retained. Projection/tolerance guard is the existing initial0.005mm policy; no acceptance-target increase. Report always has `GeometryCertified=false`.

For STEP output, `NativeProfile.Configure` explicitly sets and queries `write.precision.mode=1` (greatest entity tolerance) before transfer. This addresses OCCT CheckPCurve's uncertainty-based pcurve replacement. Exact-derived tolerance metadata can still need correction on clean processing re-import. Raw and normalized validity are distinct evidence.

Four new checks pass:

- Cut normalized import, actual AP203/MM export, raw inspection and clean processing re-import; re-import needs no pcurve rebuild, smoke volume drift<=1e-4mm3. Source hash unchanged.
- Bounded3D edge points at17 parameters per occurrence unchanged within1e-9mm; raw source remains exact-invalid. This regression is not a global trimmed-domain or feature-error certificate.
- Stricter/invalid/relaxed guards reject and input volume/tolerances stay unchanged.
- Exact-valid original input needs no normalization.

RED compile evidence: `debug_output/environment/pcurve-normalization-red.txt` (missing API). Individual GREEN summaries: `debug_output/checks/20261115T163013361-a1924804e9e04c69a66a79d36df61e4d`, `20261115T163030416-bbba7730a56148d0bc074e9c5c5bb572`, `20261115T163038234-8af0ee0ee87845f09890f5cb1f9aafbc`, `20261115T163043535-e76cb727506244089dec061c166b9927`.

Full build:0 errors,6 known MSB3277 bridge-facade warnings. Separate net481 x86/x64 builds0 errors/warnings. Full verification: **53 executions pass**,0 failures: Runner5, kernel/protocol24, client net10/net481-x86/net481-x64 each4, policy5, math7. Logs: `debug_output/environment/pcurve-normalization-full-build.txt`, `pcurve-normalization-all.txt`. Summary: `debug_output/checks/20261115T163244677-e0a6b245a5c8487aa579c84024821884/summary.json`.

Inline review checked native ownership, independent-copy failure paths, raw-versus-processing API behavior, guard checks before metadata mutation, no3D update overloads, query-back of writer profile and diagnostic honesty. Release wrapper Shape() was inspected: it creates a new TopoDS_Shape value/refcount, so disposing its builder does not invalidate the returned shape. No independent agent review performed per user instruction.

Scope: this verifies processing/import/export consistency. Full GateA still needs the genuine external-reference fixture. GateB/C/D remain unopened. No straight-pipe output, preserved-feature bound or0.05mm certificate is claimed. Downstream geometry verification must account for input normalization and use the raw source/reference; it must not silently replace the reference with the normalized shape.
