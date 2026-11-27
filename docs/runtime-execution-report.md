# Runtime/foundation execution checkpoint — 2026-11-15

**Latest continuation:** [explicit normalization verification](pcurve-normalization-verification.md).53 implemented executions pass, including four new normalization cases and the classic associated-document preflight regression. Explicit processing cut round-trip is exact-valid with reported bounded corrections; raw inspection remains exact-invalid. Genuine external-reference fixture is the remaining GateA acceptance gap. Earlier40/48-case figures below are historical checkpoints.

**Latest post-restart checkpoint:** see [post-reboot verification](post-reboot-verification.md). Framework4.8.1 Release533325 is active; both actual net481 architectures passed4 tests each.48 executions now pass; full GateA still incomplete for cut exact validation/roundtrip and external-reference fixture. The40-case result and restart-pending statements below are the earlier pre-restart checkpoint, preserved as history.

User authorized the reviewed plan. Implemented inline without subagents. This checkpoint is **partial implementation with a blocked GateA**, not completion of the tube-unbending application.

| Work | Actual result |
|---|---|
| P00 setup | Local SDK10.0.404 + Core/WindowsDesktop10.0.15, official checksums verified. Signed Framework481 Developer Pack installed with3010; references ready, runtime restart pending. VS2026 source-build branch unsupported on this IoT/LTSC OS |
| P01 foundation | Solution/runner/contracts/transport/domain projects and scripts implemented; Runner5 cases pass |
| P02 native subset | Official prebuilt Macad4.4.2193/OCCT7.9.1 isolated in x64 worker; exact local DLL hashes/architecture/load paths checked. Primitive probe passes. Native-source build/geometry API rows remain deferred |
| P03 import/export | Actual AP203 parsing, source hashes, unit-context conversion, one-solid checks. Original bent sample exports real CONFIG_CONTROL_DESIGN/mm and reimports. Cut default-valid but exact-invalid; cut export blocked (B001) |
| Input-profile fixtures | Genuine CATIA AP203e2; actual OCCT-generated AP214/AP242/inch/one-solid assembly/wireframe with sidecar provenance and direct native inspection. External-reference fixture still NotRun |
| P03A | Initial measured-tolerance numerical policy, working guard0.005mm, no additive Boolean fuzzy;5 tests pass. Not a production calibration/certificate |
| P04 IPC | Shared framing/JSON/protocol, current-user pipe worker, identity/cancel/report and isolated client. Four real net10-client worker cases pass. net481 x86/x64 executables build with correct PE types; actual481 runtime tests NotRun |
| P05 math | Seven cases pass: station accumulation, CLR×angle, inverse(output), proper frames, nonplanar downstream markers, reverse/end/offset and180degree signed rotation |
| P06–P17 | Recognition, partition, unbend, bounded comparator/certifier, preview, WPF hosts, full recovery and release packaging not implemented/opened |

Fresh final commands:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Build.ps1 -Configuration Release
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Probe.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Check.ps1 -Suite All
```

Build/probe exit0. Main build0 errors/6 known MSB3277 facade-version warnings from the prebuilt net8 bridge referenced by net10; each separate net481 architecture build0 errors/warnings. Warnings are retained, not suppressed. Probe reports Runtime10.0.15, Bridge4.4.2193.0, kernel7.9.1, ImportInspectSmoke, UnbendAvailable=false, AccuracyVerified=false.

**40 implemented cases pass**: Runner5 + kernel/protocol19 + client-net104 + policy5 + math7. Full All returns **exit2/Incomplete**, correctly preserving missing acceptance and unopened suites. Machine-readable evidence: `debug_output/checks/20261115T135715696-6d3712a6403640c19a101195d5cda60d/summary.json`; build/probe logs: `debug_output/environment/verification-build.txt`, `verification-worker-probe.txt`, `verification-all.txt`.

Full GateA remains incomplete for cut strict roundtrip, genuine external-reference input and actual481 runtime matrix. Gate0 incomplete; GateB/C/D NotRun. A passing regression that reproduces/rejects the known cut inconsistency is **not** successful cut roundtrip acceptance. No geometry error bound or preserved-notch unbend result has been produced.

Detailed B001 evidence and unsuccessful diagnostic SameParameter attempt are in BUG_TRACKER.md. Original input SHA256 values remain cataloged and are checked before/after tests; original STEP/PDF files were not modified. No automatic healing, tolerance inflation, reboot, global PATH modification, GUI launch, controller deployment or machine command was performed. The initial SDK template bootstrap printed ASP.NET development-certificate creation; subsequent scripts disable certificate bootstrap. No user certificate cleanup was attempted.

Next dependent work waits for source/translator consistency resolution and native GateA. The net481 runtime installation requires a user-controlled restart, after which Check.ps1 automatically checks registry and runs both architectures if ready. Current controller OS/bitness and clean-machine release acceptance remain unverified.
