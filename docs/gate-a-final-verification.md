# Gate A acceptance — 2026-11-15

Full `scripts/Check.ps1 -Suite GateA` returned **0**, with 37 executions and no
failures: kernel/protocol25, net10 client4, actual net481 x86 client4 and x64 client4.
Summary: `debug_output/checks/20261115T165318577-f7474868d40547d09c4db90193a81138/summary.json`.

The last missing input fixture is now a genuine native-exporter AP203 multifile
document, generated using official OCCT7.9.1 DRAW/XDE. Recipe, immutable STEP pair
and provenance are in `tests/fixtures/external-reference/`. Isolated tooling has
no effect on the selected Macad4.4/OCCT7.9.1 product runtime.

The generated root uses `PRODUCT_DEFINITION_WITH_ASSOCIATED_DOCUMENTS` linked to
`DOCUMENT` and `DOCUMENT_TYPE('cad_filename')`, without an EXTERNAL-named entity.
The independently read linked cylinder is one default/exact-valid solid with the
analytical expected volume. The acceptance case rejects the root with its linked
file deliberately absent, before the native reader is created. Existing synthetic
parser tests remain separate. RED (fixture absent) and GREEN evidence:
`debug_output/environment/external-fixture-{red,green}.txt`.

DRAW startup initially failed because its statically imported TKService required
FreeImage, FFmpeg and OpenVR DLLs even in batch mode. Its dependency graph was
inspected using dumpbin only; no compiler/build was run. The required DLLs were
extracted from the same official third-party archive. Tcl8.6.15 also normalized
this machine's Documents directory to an empty path component; an extended-path
probe demonstrated correct file access, used for Tcl-only source/check operations.
Logs: `debug_output/environment/draw-*-probe*.log` and
`debug_output/environment/external-fixture-generation.log`.

Gate A covers import/export profile and IPC. The cut model requires the explicit
copy-only processing normalization documented in `pcurve-normalization-verification.md`;
raw import continues to report its exact-validity failure. This gate does not
certify feature preservation, straightening,0.05mm geometry or controller deployment.
Downstream geometry/UI/release gates remain open.
