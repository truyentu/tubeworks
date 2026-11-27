# End-to-End Worker Export (P12), Mesh Preview (P13), and Net481 WPF UI (P14–P15) Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use `brand-dev-kit:executing-plans` to implement this plan task-by-task inline in this session. Steps use checkbox (`- [ ]`) syntax for tracking. Follow strict TDD (`test-driven-development`) and `verification-before-completion`.

**Goal:** Connect the verified P06–P12 geometry/export pipeline end-to-end through `Tube.Worker`, add safe IPC-backed B-rep preview meshing (`P13`), and deliver the shared `.NET Framework 4.8.1` WPF `TubePanel` (`P14`), `Tube.Standalone`, and `Tube.HostStub` (`P15`) for both `x86` and `x64` hosts.

**Architecture:** `Tube.Worker` (`net10.0-windows` x64) owns all OCCT/`Macad.Occt` operations (`PreviewDatum` and `UnbendExport` modes), writing SHA-256-verified JSON preview artifacts and atomic AP203 STEP files without mutating B-rep fingerprints. `Tube.Wpf` (`net481` pure managed WPF) renders bent and straight `PreviewArtifact` meshes, A/B markers, RGB datum triad, and centerline overlays in `Viewport3D`, enforcing job/hash/datum correlation before allowing AP203 STEP save/export.

**Tech Stack:** C#, `.NET Framework 4.8.1` (WPF `Viewport3D`), `netstandard2.0` (`DataContractJsonSerializer`), `.NET 10.0-windows` x64 (`Macad.Occt` / `Macad.Managed` v4.4.2193, OCCT 7.9.1), Windows Named Pipes.

---

### Task 1: P13 Preview Contracts, Loader & OCCT PreviewMesher

**Files:**
- Create: `src/Tube.Contracts/PreviewContracts.cs`
- Create: `src/Tube.Client/PreviewArtifactLoader.cs`
- Create: `src/Tube.Cad/PreviewMesher.cs`
- Create: `tests/Tube.Checks/PreviewChecks.cs`
- Modify: `tests/Tube.Checks/Program.cs`
- Modify: `scripts/Check.ps1`

- [x] **Step 1: Write failing `Preview` suite tests (`PreviewChecks.cs`)** covering:
  - `Preview.ContractValidationRejectsInvalidMeshAndStaleIdentity` (out-of-bounds triangle index, non-finite coordinate, zero normal, wrong units, stale job/input SHA-256, path traversal outside session directory).
  - `Preview.SourceAndStraightMeshesPreserveBRepFingerprints` (meshes `3dtube_cut.STEP` source + joined straight solid, asserts `PartitionTopology.Fingerprint` before == after, valid outward normals, markers A/B, RGB triad, centerline segments, and serialized JSON artifact loads via `PreviewArtifactLoader`).
- [x] **Step 2: Run `Check.ps1 -Suite Preview` and verify RED failure.**
- [x] **Step 3: Implement `PreviewContracts.cs`, `PreviewArtifactLoader.cs`, and `PreviewMesher.cs`.**
- [x] **Step 4: Build and run `Check.ps1 -Suite Preview` and verify GREEN pass.**

---

### Task 2: P12 Worker `PreviewDatum` & `UnbendExport` Pipeline + `RoundTrip` Suite

**Files:**
- Modify: `src/Tube.Contracts/Protocol.cs`
- Modify: `src/Tube.Contracts/JobContracts.cs`
- Create: `src/Tube.Cad/StepRoundTripVerifier.cs`
- Modify: `src/Tube.Worker/Program.cs`
- Modify: `src/Tube.Worker/JobArtifacts.cs`
- Modify: `src/Tube.Worker/JobCoordinator.cs`
- Create: `tests/Tube.Checks/RoundTripChecks.cs`
- Modify: `tests/Tube.Checks/Program.cs`
- Modify: `tests/Tube.ClientChecks/Program.cs`
- Modify: `scripts/Check.ps1`

- [x] **Step 1: Write failing `RoundTrip` kernel & `net481` client tests** covering:
  - `RoundTrip.SyntheticPlanar90ExportsClassicAp203AndReimports`
  - `RoundTrip.OutputPathCollisionNeverOverwritesExistingOrSource`
  - `RoundTrip.CutSampleEndToEndBudgetAndPreviews`
  - `RoundTrip.ClientPreviewDatumAndUnbendExport` (runs on `net10`, `net481-x86`, and `net481-x64` in `Tube.ClientChecks`!)
- [x] **Step 2: Run `Check.ps1 -Suite RoundTrip` and verify RED failure.**
- [x] **Step 3: Implement `StepRoundTripVerifier.cs` and `PreviewDatum` / `UnbendExport` in `Tube.Worker` while keeping `Inspect` and `AssembleDiagnostic` behavior unchanged.**
- [x] **Step 4: Build and run `Check.ps1 -Suite RoundTrip` and `Check.ps1 -Suite GateA` + `Join` to verify GREEN pass with zero regressions.**

---

### Task 3: P14 Shared `Tube.Wpf` Net481 Control, 3D MeshPresenter & ViewModel Correlation Checks

**Files:**
- Create: `src/Tube.Wpf/Tube.Wpf.csproj`
- Create: `src/Tube.Wpf/ITubeJobClient.cs`
- Create: `src/Tube.Wpf/TubePanelViewModel.cs`
- Create: `src/Tube.Wpf/MeshPresenter.cs`
- Create: `src/Tube.Wpf/TubePanel.xaml`
- Create: `src/Tube.Wpf/TubePanel.xaml.cs`
- Create: `tests/Tube.ClientChecks/WpfPanelChecks.cs`
- Modify: `tests/Tube.ClientChecks/Tube.ClientChecks.csproj`
- Modify: `tests/Tube.ClientChecks/Program.cs`
- Modify: `TubeWorks.sln`
- Modify: `scripts/Build.ps1`
- Modify: `scripts/Check.ps1`

- [x] **Step 1: Write failing `Wpf` scenario tests (`WpfPanelChecks.cs`)** covering:
  - `Wpf.DatumChangeInvalidatesExportUntilReprocessed`
  - `Wpf.StaleCompletedJobIgnoredAfterNewSubmission`
  - `Wpf.CancelResetsBusyAndAllowsRetry`
  - `Wpf.MeshPresenterPreservesRightHandednessAndOverlays`
  - `Wpf.SaveStepVerifiesHashAndRefusesSourceOverwrite`
- [x] **Step 2: Run `Check.ps1 -Suite Wpf` and verify RED failure.**
- [x] **Step 3: Implement `Tube.Wpf` (`ITubeJobClient`, `TubePanelViewModel`, `MeshPresenter`, `TubePanel.xaml/.cs`) targeting `net481` pure managed WPF.**
- [x] **Step 4: Build (`AnyCPU`, `x86`, `x64`) and run `Check.ps1 -Suite Wpf` across `net481-x86` and `net481-x64` to verify GREEN pass.**

---

### Task 4: P15 `Tube.Standalone` & `Tube.HostStub` Net481 Hosts + Integration Guide

**Files:**
- Create: `src/Tube.Standalone/Tube.Standalone.csproj`
- Create: `src/Tube.Standalone/App.xaml`
- Create: `src/Tube.Standalone/App.xaml.cs`
- Create: `src/Tube.Standalone/MainWindow.xaml`
- Create: `src/Tube.Standalone/MainWindow.xaml.cs`
- Create: `tests/Tube.HostStub/Tube.HostStub.csproj`
- Create: `tests/Tube.HostStub/App.xaml`
- Create: `tests/Tube.HostStub/App.xaml.cs`
- Create: `tests/Tube.HostStub/MainWindow.xaml`
- Create: `tests/Tube.HostStub/MainWindow.xaml.cs`
- Create: `docs/integration-guide.md`
- Modify: `TubeWorks.sln`
- Modify: `scripts/Build.ps1`
- Modify: `tests/Tube.ClientChecks/WpfPanelChecks.cs`

- [x] **Step 1: Add host instantiation/headless smoke test in `WpfPanelChecks.cs` verifying both `TubePanel` and `HostStub` job-preparation package handoff work on `net481-x86` and `net481-x64` with real worker IPC.**
- [x] **Step 2: Run `Check.ps1 -Suite Wpf` and verify RED failure.**
- [x] **Step 3: Implement `Tube.Standalone`, `Tube.HostStub`, update `TubeWorks.sln` + `Build.ps1`, and write `docs/integration-guide.md`.**
- [x] **Step 4: Build and run `Check.ps1 -Suite Wpf` (including STA WPF control instantiation + live worker E2E smoke on `net481-x86` & `net481-x64`), plus launch `Tube.Standalone.exe` briefly to verify native desktop rendering.**

---

### Task 5: Full Regression Verification & Status Documentation Update

**Files:**
- Modify: `docs/PROJECT_STATUS.md`
- Modify: `PROJECT_STATUS.md`

- [x] **Step 1: Run `Build.ps1 -Configuration Release` and regression suites (`Runner`, `GateA`, `Join`, `P12`, `Preview`, `RoundTrip`, `Wpf`) and verify source STEP SHA-256 hashes remain unchanged.**
- [x] **Step 2: Update `docs/PROJECT_STATUS.md` and root `PROJECT_STATUS.md` with accurate verified metrics, architecture, and remaining P16/P17 + 6-planar-face items.**
