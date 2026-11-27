# Genuine AP203 external-reference fixture

Generated without STEP text edits by the official OCCT 7.9.1 Windows DRAW batch
distribution, independently of the application's Macad bridge. See
`provenance.json` for archive hashes, source tag/tree, recipe and output hashes.

`external-root.step` contains an associated-document product definition pointing
to `linked_SOLID.stp`. The linked file contains one radius17mm/height200mm cylinder.
No assembly is required to exercise this classic AP203 external-reference graph.

Reproduce into a **new** workspace directory, keeping the checked-in fixture:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Invoke-FixtureDraw.ps1 -Script tests/fixtures/external-reference/generate.tcl -OutputDirectory debug_output/fixtures/ap203-external-new-run
```

The tool requires isolated official distributions under
`external/occt791-fixture-tool/`. It does not use or change the product native DLLs.
Generated timestamps/author metadata mean a new run need not have the same hash;
the immutable acceptance sample is identified by its recorded hashes.

`GateA.ExternalReferenceRejected` verifies the actual schema/document graph,
provenance and linked solid, then copies only the root into a fresh directory and
requires `UnsupportedExternalReference`. `StepGateway.Import` checks the parsed
profile before constructing its native reader. No linked-resource resolution is
implemented by this preflight parser.
