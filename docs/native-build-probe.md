# Native runtime probe

Post-restart update2026-11-15: actual Framework4.8.1 Release533325 is active, and net481 x86/x64 IPC tests passed4 each. Pending-restart notes below describe the earlier state. Full GateA still requires cut strict roundtrip and the external-reference fixture; see post-reboot-verification.md.

2026-11-15: official Macad4.4 setup extracted using innoextract1.9; the Macad application installer was not run. Pair: Macad.Occt/Macad.Managed4.4.2193.0 + OCCT7.9.1. SDK10.0.404/Core+WindowsDesktop10.0.15.

`debug_output/native-probe/NativeProbe.csproj` built; process exit0. Full output: `debug_output/environment/native-probe.txt`. Annular cylinder R17/R16,H200 is valid. Native schema selector returns AP203. Actual output declares CONFIG_CONTROL_DESIGN and reimports valid. Both immutable source files import as one valid solid. These are bent-shape/runtime checks, not unbending.

Build reports two MSB3277 warnings: the net8 bridge references older facade assembly versions (Microsoft.VisualBasic/System.Drawing), resolved to primary net10 framework references. Do not suppress these or describe the probe as warning-free. Exercised API paths run correctly. Broader net10 bridge compatibility and clean-machine deployment remain unverified.

Source compilation: NotRun/unsupported on this IoT/LTSC machine with VS2026. Actual Framework4.8.1 runtime test is pending reboot (Developer Pack returned3010; targeting files installed but runtime registry still4.8). Neither condition is a successful GateA.

Subsequent exact-mode analysis found cut-sample inconsistencies despite the initial default-check pass. See BUG_TRACKER B001 and native-probe-status/deviation/repair logs. Product export now rejects exact-invalid shapes; do not interpret the earlier default-check smoke as cut roundtrip acceptance.
