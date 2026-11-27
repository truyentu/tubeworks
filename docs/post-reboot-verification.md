# Post-restart verification — 2026-11-15

The user restarted the PC after the signed Framework4.8.1 Developer Pack returned3010. Both native and WOW6432Node Framework registry views now report **Release533325, version4.8.09037**.

Command run against existing built application/tests:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Check.ps1 -Suite All
```

| Executed suite/runtime | Passed | Failed |
|---|---:|---:|
| Runner |5|0|
| Kernel/protocol |19|0|
| Client net10 → x64 worker |4|0|
| Client net481 x86 → x64 worker |4|0|
| Client net481 x64 → x64 worker |4|0|
| Numerical policy |5|0|
| Managed geometry math |7|0|
| Total executions |**48**|**0**|

The four client tests on each runtime cover handshake/native inspection of both sources, wrong input hash, cooperative cancellation and concurrent disposal. Framework tests now actually ran. Controller/WPF integration remains untested.

Full All exits **2/Incomplete**: cut strict validation/roundtrip (B001), genuine external-reference fixture and unopened downstream suites remain outstanding. The restart prerequisite and actual net481 runtime matrix are complete. GateA is not Passed; no straight STEP or0.05mm certificate was produced.

Evidence:

- `debug_output/environment/post-reboot-runtime.json` — registry and runtime matrix results.
- `debug_output/environment/post-reboot-all.txt` — wrapper stdout/exit result.
- `debug_output/checks/20261115T145114169-44d79d59141f4a4d8962f261f9d9f93e/summary.json` — summary and per-runtime report paths.
- Corresponding Client-net481-x86.json and Client-net481-x64.json each contain4 passing cases.

Continued B001 diagnosis (debug artifacts only): native AP203 write/reimport of the bent cut shape remains exact-invalid. Source has no explicit PCURVE entity records. At parameters flagged by curve/pcurve mismatch, point-to-underlying-surface projection returned at most0.0006563660318560317mm, with0 failures across276 checked edge/face occurrences. This is pointwise numerical evidence, not a global bound; investigate parameter correspondence before interpreting0.008mm as tube distortion. Product repair/export guards were unchanged. See BUG_TRACKER.md and `debug_output/environment/b001-projection.txt`.

No installer rerun, global PATH changes or agent-initiated reboot occurred during this verification. Original STEP files remain the immutable test inputs.
