# Development environment compatibility — 2026-11-15

Post-restart runtime verification: Framework4.8.1 is active (Release533325/version4.8.09037 in both views); x86/x64 client IPC tests passed4 each. See post-reboot-verification.md. This closes the runtime-installation check; native-source toolchain restrictions below remain.

Machine inventory: Windows10 IoT Enterprise LTSC2021, edition IoTEnterpriseS,21H2/build19044.7846, x64. Evidence: `debug_output/environment/inventory-20261115.json` and official-source snapshots/manifests alongside it.

| Component | Official evidence | Decision |
|---|---|---|
| .NET10 x64 runtime/SDK | [dotnet/core supported OS](https://github.com/dotnet/core/blob/main/release-notes/10.0/supported-os.md) explicitly lists Windows10 21H2(IoT); [Windows installation guide](https://learn.microsoft.com/en-us/dotnet/core/install/windows) supports LTSC/Enterprise versions | Supported branch. Install SDK10.0.404 and WindowsDesktop10.0.15 locally in `.tools/dotnet`; SHA512 verified against Microsoft release metadata |
| .NET Framework4.8.1 | [requirements](https://learn.microsoft.com/en-us/dotnet/framework/get-started/system-requirements) lists Windows10 November2021 Update21H2 x86/x64 installable4.8.1; no edition exclusion stated in this framework table | Official Microsoft Developer Pack selected. Verify Authenticode, installer result, targeting pack and runtime separately; no reboot |
| Visual Studio/Build Tools2026 | [2026 system requirements](https://learn.microsoft.com/en-us/visualstudio/releases/2026/vs-system-requirements) explicitly excludes Windows Enterprise IoT/LTSC. BuildTools inherits requirements with exceptions for ServerCore/containers, not IoT | **Unsupported native development toolchain on this OS. Do not add C++/CLI components or claim supported native build.** Existing MSBuild/MSVC inventory does not override the matrix |
| Pinned Macad main | commit7fb1f28535433d990cfbba1debc382acda8c59f8: net10.0-windows, v145, VS2026; OCCT package7.9.2 | Source checkout is permitted for audit; compile path blocked by preceding OS finding |
| Macad4.4 prebuilt alternative | Official site supplies setup; release tag4.4.2193 source targets net8.0-windows | Investigation only. Must verify exact binary/version/runtime/OCCT pair/API coverage before changing product base. Never mix release binary with main native DLLs |

Initial release metadata: SDK10.0.404/runtime10.0.15, released2026-11-10; source URL `https://dotnetcli.blob.core.windows.net/dotnet/release-metadata/10.0/releases.json`. Download checksums are in `debug_output/environment/download-verification.json`.

Execution adaptation: managed foundation tasks can proceed with stage `ManagedSdkReady` because they require only the supported SDK. P00 native compile/Gate0 and native GateA remain incomplete. Agent audits a supported prebuilt alternative while implementing independent managed work; no OS upgrade, global PATH change or unsupported VS component install is authorized by a successful runtime check.
