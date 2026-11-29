using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media.Media3D;
using Tube.Contracts;
using Tube.Testing;
using Tube.Transport;
using Tube.Wpf;

namespace Tube.ClientChecks
{
    internal static class WpfPanelChecks
    {
        internal static void Add(IDictionary<string, Action> cases, string root)
        {
            cases.Add("Wpf.DatumChangeInvalidatesExportUntilReprocessed", () => RunAsync(async () =>
            {
                var tempDir = NewTempDir(root, "wpf-datum");
                var inputStep = CreateDummyInput(tempDir);
                var fake = new FakeSessionFactory(tempDir);
                using (var vm = new TubePanelViewModel(fake, Path.Combine(tempDir, "out"), pollIntervalMs: 10))
                {
                    await vm.SelectInputAsync(inputStep, autoPreview: false);
                    Check.True(!vm.CanExportStep, "Cannot export before processing");

                    await vm.RunUnbendAsync();
                    Check.True(vm.CanExportStep, "Export enabled after matching UnbendExport");
                    Check.Equal("A", vm.LatestPackage.StartEndId, "Package bound to StartEnd A");

                    // Mutating StartEndId or AngularOffsetDegrees must immediately invalidate export
                    vm.StartEndId = "B";
                    Check.True(!vm.CanExportStep, "Changing StartEndId invalidates previous export");

                    await vm.RunUnbendAsync();
                    Check.True(vm.CanExportStep, "Export re-enabled after reprocessing StartEnd B");
                    Check.Equal("B", vm.LatestPackage.StartEndId, "Package updated to StartEnd B");

                    vm.AngularOffsetDegrees = 90.0;
                    Check.True(!vm.CanExportStep, "Changing AngularOffsetDegrees invalidates previous export");
                }
            }));

            cases.Add("Wpf.StaleCompletedJobIgnoredAfterNewSubmission", () => RunAsync(async () =>
            {
                var tempDir = NewTempDir(root, "wpf-stale");
                var inputStep = CreateDummyInput(tempDir);
                var fake = new ControlledSessionFactory(tempDir);
                using (var vm = new TubePanelViewModel(fake, Path.Combine(tempDir, "out"), pollIntervalMs: 10))
                {
                    await vm.SelectInputAsync(inputStep, autoPreview: false);
                    vm.StartEndId = "A";
                    var firstTask = vm.RunUnbendAsync();
                    await fake.FirstJobSubmitted.Task;

                    // User changes StartEnd to B and starts a new job while first job is still in flight
                    vm.StartEndId = "B";
                    var secondTask = vm.RunUnbendAsync();
                    await fake.SecondJobSubmitted.Task;

                    // Complete second job first, then let stale first job finish afterwards
                    fake.AllowSecondToComplete.TrySetResult(true);
                    await secondTask;
                    fake.AllowFirstToComplete.TrySetResult(true);
                    await firstTask;

                    Check.True(vm.CanExportStep, "Second job export remains valid");
                    Check.Equal("B", vm.LatestPackage.StartEndId, "Stale first job (StartEnd A) did not overwrite StartEnd B result");
                }

                // Also verify: mutating StartEndId / AngularOffsetDegrees while a job is running WITHOUT submitting a second job
                // must NOT leave CurrentStateText stuck on an in-flight polling state when that stale job completes!
                var fakeSingleStale = new ControlledSessionFactory(tempDir);
                using (var vmStale = new TubePanelViewModel(fakeSingleStale, Path.Combine(tempDir, "out-stale2"), pollIntervalMs: 10))
                {
                    await vmStale.SelectInputAsync(inputStep, autoPreview: false);
                    var inFlight = vmStale.RunUnbendAsync();
                    await fakeSingleStale.FirstJobSubmitted.Task;
                    vmStale.StartEndId = "B";
                    fakeSingleStale.AllowFirstToComplete.TrySetResult(true);
                    await inFlight;
                    Check.True(!vmStale.IsBusy && !vmStale.CanExportStep, "Stale completed job with mutated StartEndId does not enable export");
                    Check.Equal("Awaiting Refresh", vmStale.CurrentStateText, "CurrentStateText transitions cleanly to Awaiting Refresh instead of stuck polling state");
                    Check.True(vmStale.CertificationBadgeText.IndexOf("CHANGED", StringComparison.OrdinalIgnoreCase) >= 0, "CertificationBadgeText reflects pending StartEndId change");
                }

                // Verify bit-exact IEEE-754 double round-trip (including 0.84551240822557006d & subnormal double.Epsilon) across net481-x86, net481-x64, and net10!
                var rtJobId = Guid.NewGuid().ToString("N");
                var rtSha = new string('f', 64);
                double trickyDouble = 0.84551240822557006d;
                var rtArtifact = new PreviewArtifact
                {
                    SchemaVersion = 1,
                    JobId = rtJobId,
                    InputSha256 = rtSha,
                    CoordinateSpace = "Source",
                    Units = "mm",
                    IsApproximation = true,
                    LinearDeflectionMm = trickyDouble,
                    Positions = new double[] { trickyDouble, double.Epsilon, 0.0, 10.0, 0.0, 0.0, 0.0, 10.0, 0.0 },
                    Normals = new double[] { 0.0, 0.0, 1.0, 0.0, 0.0, 1.0, 0.0, 0.0, 1.0 },
                    TriangleIndices = new int[] { 0, 1, 2 },
                    BoundsMin = new PreviewVec3 { X = 0.0, Y = 0.0, Z = 0.0 },
                    BoundsMax = new PreviewVec3 { X = 10.0, Y = 10.0, Z = 0.0 }
                };
                var rtDir = Path.Combine(tempDir, rtJobId);
                Directory.CreateDirectory(rtDir);
                var rtPath = Path.Combine(rtDir, "preview-rt.json");
                File.WriteAllText(rtPath, PreviewArtifactLoader.Serialize(rtArtifact), new UTF8Encoding(false));
                var rtReloaded = PreviewArtifactLoader.LoadVerified(rtPath, tempDir, rtJobId, rtSha);
                Check.Equal(BitConverter.DoubleToInt64Bits(trickyDouble), BitConverter.DoubleToInt64Bits(rtReloaded.Positions[0]),
                    "Bit-exact binary64 round-trip for 0.84551240822557006d on current runtime");
                Check.Equal(BitConverter.DoubleToInt64Bits(double.Epsilon), BitConverter.DoubleToInt64Bits(rtReloaded.Positions[1]),
                    "Bit-exact binary64 round-trip for subnormal double.Epsilon on current runtime");
            }));

            cases.Add("Wpf.CancelResetsBusyAndAllowsRetry", () => RunAsync(async () =>
            {
                var tempDir = NewTempDir(root, "wpf-cancel");
                var inputStep = CreateDummyInput(tempDir);
                var fake = new ControlledSessionFactory(tempDir);
                using (var vm = new TubePanelViewModel(fake, Path.Combine(tempDir, "out"), pollIntervalMs: 10))
                {
                    await vm.SelectInputAsync(inputStep, autoPreview: false);
                    var runTask = vm.RunUnbendAsync();
                    await fake.FirstJobSubmitted.Task;
                    Check.True(vm.IsBusy && vm.CanCancel, "ViewModel is busy while job runs");

                    await vm.CancelActiveJobAsync();
                    await runTask;

                    Check.True(!vm.IsBusy && !vm.CanExportStep, "Cancel clears busy flag and publishes no export");

                    // Retry succeeds cleanly
                    var retryFactory = new FakeSessionFactory(tempDir);
                    using (var vmRetry = new TubePanelViewModel(retryFactory, Path.Combine(tempDir, "out2"), pollIntervalMs: 10))
                    {
                        await vmRetry.SelectInputAsync(inputStep, autoPreview: false);
                        await vmRetry.RunUnbendAsync();
                        Check.True(vmRetry.CanExportStep, "Retry succeeds cleanly");
                    }
                }
            }));

            cases.Add("Wpf.SaveStepVerifiesHashAndRefusesSourceOverwrite", () => RunAsync(async () =>
            {
                var tempDir = NewTempDir(root, "wpf-save");
                var inputStep = CreateDummyInput(tempDir);
                var fake = new FakeSessionFactory(tempDir);
                using (var vm = new TubePanelViewModel(fake, Path.Combine(tempDir, "out"), pollIntervalMs: 10))
                {
                    await vm.SelectInputAsync(inputStep, autoPreview: false);
                    await vm.RunUnbendAsync();

                    // Must refuse overwriting source input STEP
                    bool refusedOverwrite = false;
                    try { vm.ExportVerifiedStepTo(inputStep); }
                    catch (InvalidOperationException) { refusedOverwrite = true; }
                    Check.True(refusedOverwrite, "Refuses overwriting input STEP path");

                    var savedPath = Path.Combine(tempDir, "saved_output.step");
                    vm.ExportVerifiedStepTo(savedPath);
                    Check.True(File.Exists(savedPath), "Saved STEP file created");
                    Check.Equal(vm.LatestPackage.OutputStepSha256, Sha256Hex(savedPath), "Saved STEP SHA-256 matches worker output");
                }
            }));

            cases.Add("Wpf.MeshPresenterPreservesRightHandednessAndOverlays", () => RunSta(() =>
            {
                var jobId = Guid.NewGuid().ToString("N");
                var sha = new string('d', 64);
                var artifact = new PreviewArtifact
                {
                    SchemaVersion = 1,
                    JobId = jobId,
                    InputSha256 = sha,
                    CoordinateSpace = "Straight",
                    Units = "mm",
                    IsApproximation = true,
                    LinearDeflectionMm = 0.1,
                    Positions = new double[] { -17, 0, 0, 17, 0, 0, 0, 17, 200 },
                    Normals = new double[] { 0, 0, 1, 0, 0, 1, 0, 0, 1 },
                    TriangleIndices = new int[] { 0, 1, 2 },
                    BoundsMin = new PreviewVec3 { X = -17, Y = -17, Z = 0 },
                    BoundsMax = new PreviewVec3 { X = 17, Y = 17, Z = 200 },
                    Markers = new[]
                    {
                        new PreviewMarker { Id = "A", Selected = true, Position = new PreviewVec3 { X = 0, Y = 0, Z = 0 }, OutwardTangent = new PreviewVec3 { X = 0, Y = 0, Z = -1 } },
                        new PreviewMarker { Id = "B", Selected = false, Position = new PreviewVec3 { X = 0, Y = 0, Z = 200 }, OutwardTangent = new PreviewVec3 { X = 0, Y = 0, Z = 1 } }
                    },
                    InitialTriad = new PreviewTriad
                    {
                        Origin = new PreviewVec3 { X = 0, Y = 0, Z = 0 },
                        AxisR = new PreviewVec3 { X = 1, Y = 0, Z = 0 },
                        AxisS = new PreviewVec3 { X = 0, Y = 1, Z = 0 },
                        AxisT = new PreviewVec3 { X = 0, Y = 0, Z = 1 },
                        ScaleMm = 25.0
                    },
                    Centerline = new[]
                    {
                        new PreviewPolyline { Kind = "CenterlineLine", SegmentIndex = 0, Points = new double[] { 0, 0, 0, 0, 0, 200 } }
                    }
                };

                var presenter = new MeshPresenter();
                presenter.Present(artifact, showWireframeOverlay: true);
                Check.True(presenter.ModelCount >= 4, "Tube mesh + wireframe + triad + markers/centerline added");

                foreach (var angles in new[] { new[] { -45.0, 25.0 }, new[] { 120.0, -40.0 }, new[] { 0.0, 80.0 } })
                {
                    presenter.SetOrbitDegrees(angles[0], angles[1]);
                    var look = presenter.Camera.LookDirection;
                    look.Normalize();
                    var up = presenter.Camera.UpDirection;
                    up.Normalize();
                    var right = Vector3D.CrossProduct(look, up);
                    Check.Near(1.0, right.Length, 1e-6, "Camera Look and Up are orthogonal unit vectors");
                    // Determinant [right, up, -look] == +1 proves right-handedness without reflection
                    var back = -look;
                    double det = Vector3D.DotProduct(Vector3D.CrossProduct(right, up), back);
                    Check.Near(1.0, det, 1e-6, "Camera basis preserves right-handedness without mirroring");
                }

                // Also instantiate TubePanel on STA thread to verify XAML template loads cleanly on net481
                var panel = new TubePanel();
                Check.True(panel != null, "TubePanel XAML instantiated cleanly");
            }));

            cases.Add("Wpf.SolidWorksCameraWheelDirectionAndZoomToCursorInvariance", () =>
            {
                Check.Equal(ViewportNavigationMode.Orbit, ViewportCameraController.ResolveMiddleDragMode(System.Windows.Input.ModifierKeys.None), "MMB alone maps to Orbit");
                Check.Equal(ViewportNavigationMode.Pan, ViewportCameraController.ResolveMiddleDragMode(System.Windows.Input.ModifierKeys.Control), "Ctrl+MMB maps to Pan");
                Check.Equal(ViewportNavigationMode.Zoom, ViewportCameraController.ResolveMiddleDragMode(System.Windows.Input.ModifierKeys.Shift), "Shift+MMB maps to Zoom");
                Check.Equal(ViewportNavigationMode.Roll, ViewportCameraController.ResolveMiddleDragMode(System.Windows.Input.ModifierKeys.Alt), "Alt+MMB maps to Roll");

                var ctrl = new ViewportCameraController();
                ctrl.FitToBounds(new System.Windows.Media.Media3D.Point3D(-17, -17, 0), new System.Windows.Media.Media3D.Point3D(17, 17, 1000));
                Check.True(!ctrl.ReverseWheelZoom, "SOLIDWORKS native wheel direction is default (ReverseWheelZoom == false)");

                double d0 = ctrl.Distance;
                var anchor = new System.Windows.Media.Media3D.Point3D(12.5, -8.0, 920.0);
                double w = 1000.0, h = 700.0;
                var screenBefore = ctrl.ProjectToScreen(anchor, w, h);

                // SOLIDWORKS default: wheel forward (+120) zooms OUT (distance increases), keeping 3D anchor under cursor
                ctrl.ZoomAtScreenPoint(+120, screenBefore, w, h, anchor);
                double dOut = ctrl.Distance;
                Check.True(dOut > d0 * 1.10, "SOLIDWORKS default wheel +120 zooms OUT (increases camera distance)");
                var screenAfterOut = ctrl.ProjectToScreen(anchor, w, h);
                Check.Near(screenBefore.X, screenAfterOut.X, 1e-6, "Zoom-to-cursor preserves X pixel of 3D hit anchor");
                Check.Near(screenBefore.Y, screenAfterOut.Y, 1e-6, "Zoom-to-cursor preserves Y pixel of 3D hit anchor");

                // SOLIDWORKS default: wheel backward (-120) zooms IN (distance decreases), keeping 3D anchor under cursor
                ctrl.ZoomAtScreenPoint(-240, screenBefore, w, h, anchor);
                Check.True(ctrl.Distance < d0, "SOLIDWORKS default wheel -240 zooms IN (decreases camera distance)");
                var screenAfterIn = ctrl.ProjectToScreen(anchor, w, h);
                Check.Near(screenBefore.X, screenAfterIn.X, 1e-6, "Zoom-in-to-cursor preserves X pixel of 3D hit anchor");
                Check.Near(screenBefore.Y, screenAfterIn.Y, 1e-6, "Zoom-in-to-cursor preserves Y pixel of 3D hit anchor");

                // Reversed wheel option inverts behavior (+120 zooms IN)
                ctrl.ReverseWheelZoom = true;
                double dBeforeRev = ctrl.Distance;
                ctrl.ZoomAtScreenPoint(+120, screenBefore, w, h, anchor);
                Check.True(ctrl.Distance < dBeforeRev, "ReverseWheelZoom=true makes wheel +120 zoom IN");
            });

            cases.Add("Wpf.SolidWorksDynamicPivotOrbitPanRollAndStandardViews", () =>
            {
                var ctrl = new ViewportCameraController();
                ctrl.FitToBounds(new System.Windows.Media.Media3D.Point3D(-17, -17, 0), new System.Windows.Media.Media3D.Point3D(17, 17, 1475));
                double w = 1200.0, h = 800.0;

                // Distal cut feature near tube end Z=1450 mm: dynamic pivot must keep it pinned on screen during full 360-degree free orbit
                var endCutPoint = new System.Windows.Media.Media3D.Point3D(16.0, 4.0, 1450.0);
                var pivotScreen0 = ctrl.ProjectToScreen(endCutPoint, w, h);
                ctrl.BeginPivot(endCutPoint, w, h);
                Check.True(ctrl.HasExplicitHitPivot, "Raycast hit locks explicit 3D rotation pivot");

                // Orbit past 90 degrees vertically (verifying no Euler +-88.5 deg gimbal clamp) and horizontally
                ctrl.Orbit(140.0, 260.0);
                ctrl.Orbit(-95.0, 190.0);
                var pivotScreen1 = ctrl.ProjectToScreen(endCutPoint, w, h);
                Check.Near(pivotScreen0.X, pivotScreen1.X, 1e-5, "Dynamic 3D pivot stays at exact screen X during free trackball orbit");
                Check.Near(pivotScreen0.Y, pivotScreen1.Y, 1e-5, "Dynamic 3D pivot stays at exact screen Y during free trackball orbit");
                AssertRightHandedOrthonormal(ctrl);

                // 1:1 Pixel-exact Pan shifts ActivePivot on screen by exact (dx, dy) pixels
                ctrl.PanByPixels(75.0, -40.0, w, h);
                var pivotAfterPan = ctrl.ProjectToScreen(endCutPoint, w, h);
                Check.Near(pivotScreen1.X + 75.0, pivotAfterPan.X, 1e-5, "1:1 pixel-exact pan shifts X by +75 px");
                Check.Near(pivotScreen1.Y - 40.0, pivotAfterPan.Y, 1e-5, "1:1 pixel-exact pan shifts Y by -40 px");
                AssertRightHandedOrthonormal(ctrl);

                // Alt+MMB Roll preserves pivot screen pixel and right-handed basis
                var beforeRoll = ctrl.ProjectToScreen(ctrl.ActivePivot, w, h);
                ctrl.Roll(40.0, 15.0, new System.Windows.Point(w * 0.75, h * 0.35), w, h);
                var afterRoll = ctrl.ProjectToScreen(ctrl.ActivePivot, w, h);
                Check.Near(beforeRoll.X, afterRoll.X, 1e-5, "Alt+MMB Roll preserves pivot X");
                Check.Near(beforeRoll.Y, afterRoll.Y, 1e-5, "Alt+MMB Roll preserves pivot Y");
                AssertRightHandedOrthonormal(ctrl);

                // All 7 SOLIDWORKS standard views (Ctrl+1..7) produce proper right-handed orthonormal bases
                foreach (StandardViewKind view in Enum.GetValues(typeof(StandardViewKind)))
                {
                    ctrl.SetStandardView(view);
                    AssertRightHandedOrthonormal(ctrl);
                }
            });

            cases.Add("Wpf.SolidWorksCursorsAndPresenterMarkerSelection", () => RunSta(() =>
            {
                Check.True(SolidWorksCursors.ForMode(ViewportNavigationMode.Orbit) != null, "Custom Orbit cursor created");
                Check.True(SolidWorksCursors.ForMode(ViewportNavigationMode.Pan) != null, "Custom Pan cursor created");
                Check.True(SolidWorksCursors.ForMode(ViewportNavigationMode.Zoom) != null, "Custom Zoom cursor created");
                Check.True(SolidWorksCursors.ForMode(ViewportNavigationMode.Roll) != null, "Custom Roll cursor created");

                var presenter = new MeshPresenter();
                var artifact = new PreviewArtifact
                {
                    SchemaVersion = 1,
                    JobId = Guid.NewGuid().ToString("N"),
                    InputSha256 = new string('e', 64),
                    CoordinateSpace = "Source",
                    Units = "mm",
                    IsApproximation = true,
                    LinearDeflectionMm = 0.1,
                    Positions = new double[] { -10, 0, 0, 10, 0, 0, 0, 10, 100 },
                    Normals = new double[] { 0, 0, 1, 0, 0, 1, 0, 0, 1 },
                    TriangleIndices = new int[] { 0, 1, 2 },
                    BoundsMin = new PreviewVec3 { X = -10, Y = -10, Z = 0 },
                    BoundsMax = new PreviewVec3 { X = 10, Y = 10, Z = 100 },
                    Markers = new[]
                    {
                        new PreviewMarker { Id = "A", Selected = true, Position = new PreviewVec3 { X = 0, Y = 0, Z = 0 }, OutwardTangent = new PreviewVec3 { X = 0, Y = 0, Z = -1 } },
                        new PreviewMarker { Id = "B", Selected = false, Position = new PreviewVec3 { X = 0, Y = 0, Z = 100 }, OutwardTangent = new PreviewVec3 { X = 0, Y = 0, Z = 1 } }
                    }
                };
                presenter.Present(artifact);
                var camPosBefore = presenter.Camera.Position;

                string selectedEnd = null;
                presenter.StartEndSelected += (_, endId) => selectedEnd = endId;
                presenter.TriggerMarkerSelection("B");
                Check.Equal("B", selectedEnd, "Selecting marker B raises StartEndSelected('B')");
                Check.Near(camPosBefore.X, presenter.Camera.Position.X, 1e-9, "Marker selection does not disturb camera position");

                var tempDir = NewTempDir(root, "wpf-sw-panel");
                var fake = new FakeSessionFactory(tempDir);
                using (var vm = new TubePanelViewModel(fake, Path.Combine(tempDir, "out"), pollIntervalMs: 10))
                {
                    var panel = new TubePanel();
                    panel.AttachViewModel(vm);
                    Check.Equal("A", vm.StartEndId, "Initial StartEndId is A");
                    panel.Presenter.TriggerMarkerSelection("B");
                    Check.Equal("B", vm.StartEndId, "Clicking marker B in 3D updates TubePanelViewModel.StartEndId to B");
                }
            }));

            cases.Add("Wpf.LiveWorkerEndToEndThroughPanelAndHostSlot", () => RunSta(() =>
            {
                var tempDir = NewTempDir(root, "wpf-live");
                var options = TubeHostEnvironment.DiscoverWorkerOptions(root, Path.Combine(tempDir, "sessions"));
                var factory = new TubeClientSessionFactory(options);
                JobPreparationPackage receivedByHost = null;

                using (var vm = new TubePanelViewModel(factory, Path.Combine(tempDir, "published"), pollIntervalMs: 50))
                {
                    var panel = new TubePanel();
                    panel.AttachViewModel(vm);
                    vm.OutputReady += (_, pkg) => receivedByHost = pkg;

                    var oriStep = Path.Combine(root, "docs", "3dtube_ori.STEP");
                    vm.SelectInputAsync(oriStep, autoPreview: true).GetAwaiter().GetResult();
                    Check.True(vm.SourcePreview != null, "Live worker bent preview loaded into ViewModel");
                    Check.Equal(7, vm.CarrierSegments.Count, "7 carrier segments populated in UI schedule");

                    vm.StartEndId = "B";
                    vm.AngularOffsetDegrees = 90.0;
                    vm.RunUnbendAsync().GetAwaiter().GetResult();

                    Check.True(vm.CanExportStep, "Live worker UnbendExport enabled Export button");
                    Check.True(vm.StraightPreview != null, "Live worker straight preview loaded");
                    Check.Equal(5, vm.BudgetStages.Count, "5 dynamic error budget stages populated");
                    Check.True(receivedByHost != null, "Host received OutputReady JobPreparationPackage");
                    Check.Equal("B", receivedByHost.StartEndId, "Host package StartEnd B");
                    Check.Near(90.0, receivedByHost.AngularOffsetDegrees, 1e-9, "Host package offset 90 deg");
                    Check.Equal(receivedByHost.OutputStepSha256, Sha256Hex(receivedByHost.OutputStepPath), "Host package STEP SHA-256 verified");
                }

#if NET481
                using (var standaloneWin = new Tube.Standalone.MainWindow(Path.Combine(tempDir, "sa")))
                using (var hostStubWin = new Tube.HostStub.MainWindow(Path.Combine(tempDir, "hs")))
                {
                    Check.True(standaloneWin.Panel != null && standaloneWin.Panel.ViewModel != null, "Standalone MainWindow hosts TubePanel");
                    Check.True(hostStubWin.Panel != null && hostStubWin.Panel.ViewModel != null, "HostStub MainWindow hosts shared TubePanel");
                    Check.Equal(IntPtr.Size * 8, hostStubWin.HostProcessBits, "HostStub reports actual net481 process bitness (x86/x64)");
                }
#endif
            }));

            cases.Add("Wpf.DualViewportLightThemeDisabledButtonsAndCrossHighlight", () => RunSta(() =>
            {
                var jobId = Guid.NewGuid().ToString("N");
                var sha = new string('a', 64);

                // Build multi-segment Source & Straight PreviewArtifacts (Line 0 -> Arc 1 -> Line 2)
                var sourceArtifact = new PreviewArtifact
                {
                    SchemaVersion = 1,
                    JobId = jobId,
                    InputSha256 = sha,
                    CoordinateSpace = "Source",
                    Units = "mm",
                    IsApproximation = true,
                    LinearDeflectionMm = 0.1,
                    Positions = new double[]
                    {
                        // Triangle 0 near Line 0 (X in 0..100, Y=0, Z=0)
                        20, -5, 0,  40, 5, 0,  30, 0, 5,
                        // Triangle 1 near Arc 1 (around X=170, Y=30, Z=0)
                        165, 25, 0, 175, 35, 0, 170, 30, 5,
                        // Triangle 2 near Line 2 (X=200, Y in 100..200, Z=0)
                        200, 140, -5, 200, 160, 5, 205, 150, 0
                    },
                    Normals = new double[]
                    {
                        0, 0, 1,  0, 0, 1,  0, 0, 1,
                        0, 0, 1,  0, 0, 1,  0, 0, 1,
                        1, 0, 0,  1, 0, 0,  1, 0, 0
                    },
                    TriangleIndices = new int[] { 0, 1, 2, 3, 4, 5, 6, 7, 8 },
                    BoundsMin = new PreviewVec3 { X = 0, Y = -10, Z = -10 },
                    BoundsMax = new PreviewVec3 { X = 210, Y = 200, Z = 10 },
                    Centerline = new[]
                    {
                        new PreviewPolyline { Kind = "CenterlineLine", SegmentIndex = 0, Points = new double[] { 0, 0, 0, 100, 0, 0 } },
                        new PreviewPolyline { Kind = "CenterlineArc",  SegmentIndex = 1, Points = new double[] { 100, 0, 0, 170.7107, 29.2893, 0, 200, 100, 0 } },
                        new PreviewPolyline { Kind = "CenterlineLine", SegmentIndex = 2, Points = new double[] { 200, 100, 0, 200, 200, 0 } }
                    }
                };

                var straightArtifact = new PreviewArtifact
                {
                    SchemaVersion = 1,
                    JobId = jobId,
                    InputSha256 = sha,
                    CoordinateSpace = "Straight",
                    Units = "mm",
                    IsApproximation = true,
                    LinearDeflectionMm = 0.1,
                    Positions = new double[]
                    {
                        // Single welded full-length axial triangle spanning Z=0..357.08 across ALL 3 station segments!
                        -17, 0, 0,  17, 0, 0,  0, 17, 357.08
                    },
                    Normals = new double[]
                    {
                        0, 1, 0,  0, 1, 0,  0, 1, 0
                    },
                    TriangleIndices = new int[] { 0, 1, 2 },
                    BoundsMin = new PreviewVec3 { X = -17, Y = -17, Z = 0 },
                    BoundsMax = new PreviewVec3 { X = 17, Y = 17, Z = 357.08 },
                    Centerline = new[]
                    {
                        new PreviewPolyline { Kind = "CenterlineLine", SegmentIndex = 0, Points = new double[] { 0, 0, 0, 0, 0, 100 } },
                        new PreviewPolyline { Kind = "CenterlineArc",  SegmentIndex = 1, Points = new double[] { 0, 0, 100, 0, 0, 178.54, 0, 0, 257.08 } },
                        new PreviewPolyline { Kind = "CenterlineLine", SegmentIndex = 2, Points = new double[] { 0, 0, 257.08, 0, 0, 357.08 } }
                    }
                };

                var panel = new TubePanel();
                Check.True(panel.SourcePresenter != null && panel.StraightPresenter != null, "TubePanel exposes independent SourcePresenter and StraightPresenter");
                Check.True(!ReferenceEquals(panel.SourcePresenter, panel.StraightPresenter), "SourcePresenter and StraightPresenter are distinct instances");

                // Verify SOLIDWORKS Sky Vertical Gradient backdrop on both viewports
                var skyBrush = ((System.Windows.Controls.Border)panel.SourcePresenter.View).Background as System.Windows.Media.LinearGradientBrush;
                Check.True(skyBrush != null && skyBrush.GradientStops.Count == 3, "Viewport uses 3-stop SOLIDWORKS Sky LinearGradientBrush");
                Check.Equal("#FFFFFFFF", skyBrush.GradientStops[0].Color.ToString(), "Sky gradient top stop is #FFFFFF");
                Check.Equal("#FFEBF2FA", skyBrush.GradientStops[1].Color.ToString(), "Sky gradient middle stop is #EBF2FA");
                Check.Equal("#FFBFD0E4", skyBrush.GradientStops[2].Color.ToString(), "Sky gradient bottom stop is #BFD0E4");

                // Verify Bend Labels default ON and toggle OFF without disturbing camera
                Check.True(panel.SourcePresenter.ShowBendLabels, "ShowBendLabels defaults to true");
                panel.SourcePresenter.Present(sourceArtifact);
                panel.StraightPresenter.Present(straightArtifact);
                Check.Equal(1, panel.SourcePresenter.VisibleBendLabelCount, "SourcePresenter renders B1 bend label");
                panel.SourcePresenter.SetOrbitDegrees(30.0, 20.0);
                var camPos = panel.SourcePresenter.Camera.Position;

                panel.SourcePresenter.SetHighlightedSegments(0, 1);
                panel.StraightPresenter.SetHighlightedSegments(0, 1);
                Check.Equal(1, panel.SourcePresenter.HighlightedFeedTriangleCount, "SourcePresenter highlights 1 feed (Y) triangle");
                Check.Equal(1, panel.SourcePresenter.HighlightedBendTriangleCount, "SourcePresenter highlights 1 bend (B) triangle");
                Check.True(panel.StraightPresenter.HighlightedFeedTriangleCount > 0, "StraightPresenter splits welded triangle and highlights feed (Y) station band");
                Check.True(panel.StraightPresenter.HighlightedBendTriangleCount > 0, "StraightPresenter splits welded triangle and highlights bend (B) station band");
                Check.Near(camPos.X, panel.SourcePresenter.Camera.Position.X, 1e-9, "Highlighting segments preserves user camera pose");

                panel.SourcePresenter.ShowBendLabels = false;
                Check.Equal(0, panel.SourcePresenter.VisibleBendLabelCount, "Unchecking Bend Labels hides bend overlays");

                panel.SourcePresenter.ClearHighlight();
                Check.Equal(0, panel.SourcePresenter.HighlightedFeedTriangleCount, "ClearHighlight resets feed highlight");
                Check.Equal(0, panel.SourcePresenter.HighlightedBendTriangleCount, "ClearHighlight resets bend highlight");

                // Verify SOLIDWORKS Light Button styles exist and render explicit readable disabled #E9ECEF / #8A94A0 colors
                var stdStyle = panel.TryFindResource("SwStandardButtonStyle") as System.Windows.Style;
                var blueStyle = panel.TryFindResource("SwPrimaryBlueButtonStyle") as System.Windows.Style;
                var greenStyle = panel.TryFindResource("SwPrimaryGreenButtonStyle") as System.Windows.Style;
                Check.True(stdStyle != null && blueStyle != null && greenStyle != null, "SOLIDWORKS Light button styles loaded in TubePanel resources");

                foreach (var btnStyle in new[] { stdStyle, blueStyle, greenStyle })
                {
                    var testBtn = new System.Windows.Controls.Button { Style = btnStyle, Content = "Test", IsEnabled = false };
                    testBtn.Measure(new System.Windows.Size(120, 32));
                    testBtn.Arrange(new System.Windows.Rect(0, 0, 120, 32));
                    testBtn.ApplyTemplate();
                    var bd = testBtn.Template.FindName("Bd", testBtn) as System.Windows.Controls.Border;
                    var cp = testBtn.Template.FindName("Cp", testBtn) as System.Windows.Controls.ContentPresenter;
                    var bg = (bd?.Background as System.Windows.Media.SolidColorBrush)?.Color.ToString();
                    var fg = (System.Windows.Documents.TextElement.GetForeground(cp) as System.Windows.Media.SolidColorBrush)?.Color.ToString();
                    Check.Equal("#FFE9ECEF", bg, "Disabled button background is crisp #E9ECEF");
                    Check.Equal("#FF8A94A0", fg, "Disabled button foreground is crisp #8A94A0");
                }

                // Regression: Even-vertex CenterlineArc (ptCount == 4 on 90-deg bend) must compute exact 90.0 deg label (not 180.0 deg),
                // intrados straight triangle (-0.5, 17, 0) before 180-deg bend must stay on Line 0 (no chordal bleed),
                // and explicit TriangleSegmentIndices overrides geometric proximity on tight 180-deg U-bend branches!
                var arcTestPts = new List<double>();
                for (int k = 0; k <= 24; k++)
                {
                    double th = Math.PI * k / 24.0;
                    arcTestPts.Add(100.0 * Math.Sin(th));
                    arcTestPts.Add(100.0 * (1.0 - Math.Cos(th)));
                    arcTestPts.Add(0.0);
                }
                var bleedTestArtifact = new PreviewArtifact
                {
                    SchemaVersion = 1,
                    JobId = jobId,
                    InputSha256 = sha,
                    CoordinateSpace = "Source",
                    Units = "mm",
                    IsApproximation = true,
                    LinearDeflectionMm = 0.1,
                    Positions = new double[]
                    {
                        // Triangle 0 centroid = (-0.5, 17.0, 0) strictly on straight Line 0 near intrados of 180-deg bend
                        -0.6, 17.0, -0.1,  -0.4, 17.0, -0.1,  -0.5, 17.0, 0.2,
                        // Triangle 1 on Arc 1
                        99.0, 100.0, 0.0,  101.0, 100.0, 0.0,  100.0, 100.0, 1.0
                    },
                    Normals = new double[] { 0, 1, 0,  0, 1, 0,  0, 1, 0,  1, 0, 0,  1, 0, 0,  1, 0, 0 },
                    TriangleIndices = new int[] { 0, 1, 2, 3, 4, 5 },
                    BoundsMin = new PreviewVec3 { X = -100, Y = -17, Z = -17 },
                    BoundsMax = new PreviewVec3 { X = 117, Y = 217, Z = 17 },
                    Centerline = new[]
                    {
                        new PreviewPolyline { Kind = "CenterlineLine", SegmentIndex = 0, Points = new double[] { -100, 0, 0, 0, 0, 0 } },
                        new PreviewPolyline { Kind = "CenterlineArc",  SegmentIndex = 1, Points = arcTestPts.ToArray() }
                    }
                };
                var bleedPresenter = new MeshPresenter();
                bleedPresenter.Present(bleedTestArtifact);
                bleedPresenter.SetHighlightedSegments(0, 1);
                Check.Equal(1, bleedPresenter.HighlightedFeedTriangleCount, "Intrados straight triangle (-0.5, 17, 0) stays in Feed Y without chordal bleed");
                Check.Equal(1, bleedPresenter.HighlightedBendTriangleCount, "Arc triangle classified in Bend B");

                // Even-vertex (4 points: 0, 30, 60, 90 deg) 90-degree arc label check + explicit TriangleSegmentIndices override
                var evenArcArtifact = new PreviewArtifact
                {
                    SchemaVersion = 1,
                    JobId = jobId,
                    InputSha256 = sha,
                    CoordinateSpace = "Source",
                    Units = "mm",
                    IsApproximation = true,
                    LinearDeflectionMm = 0.1,
                    Positions = new double[]
                    {
                        // Overhanging bevel triangle geometrically close to leg 2, but topologically owned by segment 0!
                        0, 38, 0,  2, 38, 0,  1, 38, 2
                    },
                    Normals = new double[] { 0, 1, 0,  0, 1, 0,  0, 1, 0 },
                    TriangleIndices = new int[] { 0, 1, 2 },
                    TriangleSegmentIndices = new int[] { 0 },
                    BoundsMin = new PreviewVec3 { X = 0, Y = 0, Z = 0 },
                    BoundsMax = new PreviewVec3 { X = 100, Y = 100, Z = 10 },
                    Centerline = new[]
                    {
                        new PreviewPolyline { Kind = "CenterlineLine", SegmentIndex = 0, Points = new double[] { 0, 0, 0, 50, 0, 0 } },
                        new PreviewPolyline
                        {
                            Kind = "CenterlineArc",
                            SegmentIndex = 1,
                            Points = new double[]
                            {
                                100.0, 0.0, 0.0,
                                86.6025403784, 50.0, 0.0,
                                50.0, 86.6025403784, 0.0,
                                0.0, 100.0, 0.0
                            }
                        },
                        new PreviewPolyline { Kind = "CenterlineLine", SegmentIndex = 2, Points = new double[] { 0, 40, 0, 50, 40, 0 } }
                    }
                };
                bleedPresenter.Present(evenArcArtifact);
                Check.Equal("B1 (90.0°)", bleedPresenter.GetBendLabelText(0), "Even-vertex (4-pt) 90-deg CenterlineArc resolves exact B1 (90.0°) label");
                bleedPresenter.SetHighlightedSegments(0, 1);
                Check.Equal(1, bleedPresenter.HighlightedFeedTriangleCount, "Explicit B-rep TriangleSegmentIndices keeps overhanging bevel triangle on segment 0");

                // Wide/short viewport FitToBounds aspect-ratio framing check + negative-zero YbcRowViewItem check
                var wideCtrl = new ViewportCameraController();
                wideCtrl.FitToBounds(new Point3D(-17, -17, 0), new Point3D(17, 17, 1475), resetOrientationToIsometric: true, viewportWidth: 800.0, viewportHeight: 340.0);
                var topScreen = wideCtrl.ProjectToScreen(new Point3D(0, 0, 1475), 800.0, 340.0);
                var botScreen = wideCtrl.ProjectToScreen(new Point3D(0, 0, 0), 800.0, 340.0);
                Check.True(topScreen.Y >= 15.0 && topScreen.Y <= 325.0 && botScreen.Y >= 15.0 && botScreen.Y <= 325.0,
                    "Aspect-aware FitToBounds frames +Z straight tube inside wide/short 800x340 viewport without vertical clipping");

                var negZeroItem = new YbcRowViewItem(new YbcRowDto { StepNumber = 1, Y = 100, B = 45, C = -0.0004, Larc = 78.5, ClrMm = 100 });
                Check.Equal("0.00°", negZeroItem.CText, "YbcRowViewItem canonicalizes -0.0004 deg to 0.00° without negative zero");
            }));

            cases.Add("Wpf.LiveWorkerYbcSwapEndHighlightAndExportJsonCsv", () => RunSta(() =>
            {
                var tempDir = NewTempDir(root, "wpf-ybc-live");
                var options = TubeHostEnvironment.DiscoverWorkerOptions(root, Path.Combine(tempDir, "sessions"));
                var factory = new TubeClientSessionFactory(options);

                using (var vm = new TubePanelViewModel(factory, Path.Combine(tempDir, "published"), pollIntervalMs: 50))
                {
                    var panel = new TubePanel();
                    panel.AttachViewModel(vm);
                    // Measure & Arrange DataGrid before async background completions to verify thread-safe CollectionView binding!
                    panel.Measure(new System.Windows.Size(1440, 860));
                    panel.Arrange(new System.Windows.Rect(0, 0, 1440, 860));
                    panel.UpdateLayout();

                    var cutStep = Path.Combine(root, "docs", "3dtube_cut.STEP");
                    vm.SelectInputAsync(cutStep, autoPreview: true).GetAwaiter().GetResult();

                    // After PreviewDatum: Left SourcePreview & YBC Table are ready; Right StraightPreview shows empty-state overlay
                    Check.Equal(4, vm.YbcRows.Count, "4 YBC rows populated on PreviewDatum for 3dtube_cut.STEP");
                    Check.True(vm.CanExportYbc, "CanExportYbc is true immediately after PreviewDatum");
                    Check.True(!vm.HasAlignedStraightPreview && vm.ShowStraightEmptyOverlay, "Right Straight viewport shows guidance overlay before Unbend");
                    vm.SelectYbcRowByIndex(0);
                    Check.True(!vm.ShowRightHighlightBadge, "Right highlight badge hidden while Right Straight viewport is in empty-state");

                    double yFirstA = vm.YbcRows[0].Y;
                    double yLastA = vm.YbcRows[3].Y;

                    // Swap A <-> B clears stale End-A highlight, updates status/summary, and runs full UnbendExport
                    vm.ToggleStartEnd();
                    Check.Equal("B", vm.StartEndId, "ToggleStartEnd switched to B");
                    Check.True(!vm.HasSelectedYbcRow, "Switching StartEndId clears stale opposite-end row highlight");
                    Check.True(!vm.CanExportYbc, "Mutating StartEndId invalidates stale YBC export until refreshed");
                    Check.True(vm.StatusMessage.Contains("Start End changed to B"), "StatusMessage prompts refresh/unbend for Start End B");
                    vm.RunUnbendAsync().GetAwaiter().GetResult();

                    Check.True(vm.HasAlignedStraightPreview && !vm.ShowStraightEmptyOverlay, "Right Straight viewport shows +Z mesh after UnbendExport");
                    Check.Equal(4, vm.YbcRows.Count, "4 YBC rows populated on UnbendExport B");
                    Check.Near(yLastA, vm.YbcRows[0].Y, 1e-4, "Reversed YBC row 1 feed matches End B straight");
                    Check.Near(yFirstA, vm.YbcRows[3].Y, 1e-4, "Reversed YBC final straight matches End A straight");

                    // Select Row #1 (Bend 1) -> highlights BOTH SourcePresenter and StraightPresenter + callout badges
                    vm.SelectYbcRowByIndex(0);
                    Check.True(vm.HasSelectedYbcRow && vm.ShowRightHighlightBadge, "Row 0 selected and both badges active after Unbend");
                    Check.True(panel.SourcePresenter.HighlightedFeedTriangleCount > 0 && panel.SourcePresenter.HighlightedBendTriangleCount > 0,
                        "Left Bent viewport highlights both Y feed and B bend triangles");
                    Check.True(panel.StraightPresenter.HighlightedFeedTriangleCount > 0 && panel.StraightPresenter.HighlightedBendTriangleCount > 0,
                        "Right Straight viewport highlights both Y feed and B bend triangles");
                    Check.True(!string.IsNullOrEmpty(vm.LeftHighlightBadgeText) && !string.IsNullOrEmpty(vm.RightHighlightBadgeText),
                        "Both viewports display active YBC callout badges");

                    // Dispatch real WPF PreviewMouseLeftButtonDownEvent on active DataGridRow to verify visual click-again deselect!
                    panel.UpdateLayout();
                    var dataGrid = panel.FindName("YbcDataGrid") as System.Windows.Controls.DataGrid;
                    Check.True(dataGrid != null, "YbcDataGrid located in TubePanel visual tree");
                    var rowContainer = dataGrid.ItemContainerGenerator.ContainerFromIndex(0) as System.Windows.Controls.DataGridRow;
                    if (rowContainer != null)
                    {
                        var clickAgainArgs = new System.Windows.Input.MouseButtonEventArgs(
                            System.Windows.Input.Mouse.PrimaryDevice, 0, System.Windows.Input.MouseButton.Left)
                        {
                            RoutedEvent = System.Windows.UIElement.PreviewMouseLeftButtonDownEvent,
                            Source = rowContainer
                        };
                        dataGrid.RaiseEvent(clickAgainArgs);
                        Check.True(!vm.HasSelectedYbcRow && dataGrid.SelectedItem == null, "Real MouseLeftButtonDown on active DataGridRow toggles highlight off");
                    }
                    else
                    {
                        vm.ToggleYbcRowSelection(vm.YbcRows[0]);
                        Check.True(!vm.HasSelectedYbcRow, "Re-clicking active YBC row clears selection");
                    }
                    Check.Equal(0, panel.SourcePresenter.HighlightedBendTriangleCount, "Left Bent highlight cleared");
                    Check.Equal(0, panel.StraightPresenter.HighlightedBendTriangleCount, "Right Straight highlight cleared");

                    // Export CalYBC.json and YBC.csv (including Vietnamese Unicode directory & UTF-8 no-BOM check) and verify refuse-overwrite safety
                    bool refusedSourceOverwrite = false;
                    try { vm.ExportYbcTo(cutStep); }
                    catch (InvalidOperationException) { refusedSourceOverwrite = true; }
                    Check.True(refusedSourceOverwrite, "ExportYbcTo refuses overwriting source STEP");

                    var vnSubDir = Path.Combine(tempDir, "Xuất_YBC_Tiếng_Việt");
                    var jsonOut = Path.Combine(vnSubDir, "CalYBC.json");
                    var csvOut = Path.Combine(vnSubDir, "schedule.csv");
                    vm.ExportYbcTo(jsonOut);
                    vm.ExportYbcTo(csvOut);
                    var jsonBytes = File.ReadAllBytes(jsonOut);
                    Check.True(jsonBytes.Length > 2 && jsonBytes[0] == (byte)'{', "CalYBC.json written as clean UTF-8 without BOM");
                    Check.True(File.ReadAllText(jsonOut).Contains("\"mode\": \"discrete\""), "CalYBC.json exported with G60BMT discrete schema");
                    Check.True(File.Exists(csvOut) && File.ReadAllText(csvOut).StartsWith("Step,Y_mm,B_deg,C_deg,Larc_mm,CLR_mm,StartStation_mm,EndStation_mm", StringComparison.Ordinal),
                        "YBC CSV exported with exact header");

                    // Enabling P11H Homotopy Audit after an unaudited Fast-Mode Unbend must invalidate CanExportStep until re-unbent
                    Check.True(vm.CanExportStep, "Fast-mode STEP export enabled before toggling AuditClosedReferences");
                    vm.AuditClosedReferences = true;
                    Check.True(!vm.CanExportStep, "Enabling P11H Homotopy Audit invalidates previous fast-mode STEP export");

                    // Regression: 1-solid AP214 STEP file MUST keep Card 1B collapsed (IsAssemblyMode == false)
                    // AND succeed end-to-end on RefreshDatumPreviewAsync, RunUnbendAsync, ExportVerifiedStepTo & ExportYbcTo!
                    vm.AuditClosedReferences = false;
                    var oriStepPath = Path.Combine(root, "docs", "3dtube_ori.STEP");
                    var ap214SinglePath = Path.Combine(tempDir, "single_part_ap214.step");
                    var ap214Text = File.ReadAllText(oriStepPath).Replace(
                        "CONFIG_CONTROL_DESIGN",
                        "AUTOMOTIVE_DESIGN { 1 0 10303 214 1 1 1 1 }");
                    File.WriteAllText(ap214SinglePath, ap214Text, new UTF8Encoding(false));

                    vm.SelectInputAsync(ap214SinglePath, autoPreview: true).GetAwaiter().GetResult();
                    panel.UpdateLayout();
                    Check.True(!vm.HasError && !vm.IsAssemblyMode && vm.CanUnbend, "1-solid AP214 STEP loads cleanly with IsAssemblyMode == false: " + vm.ErrorMessage);
                    vm.StartEndId = "A";
                    vm.RefreshDatumPreviewAsync().GetAwaiter().GetResult();
                    Check.True(!vm.HasError && vm.YbcRows.Count == 4, "RefreshDatumPreviewAsync succeeds on 1-solid AP214 STEP: " + vm.ErrorMessage);
                    vm.RunUnbendAsync().GetAwaiter().GetResult();
                    Check.True(!vm.HasError && vm.CanExportStep && vm.CanExportYbc, "RunUnbendAsync succeeds on 1-solid AP214 STEP: " + vm.ErrorMessage);
                    Check.True(Path.GetFileName(vm.LatestPackage.OutputStepPath).StartsWith("single_part_ap214_straight_A_deg0", StringComparison.OrdinalIgnoreCase),
                        "1-solid AP214 export uses single-part filename stem without _Qty1: " + Path.GetFileName(vm.LatestPackage.OutputStepPath));
                    var ap214SavedStep = vm.ExportVerifiedStepTo(Path.Combine(tempDir, "saved_ap214_straight.step"));
                    var ap214SavedYbc = vm.ExportYbcTo(Path.Combine(tempDir, "saved_ap214_ybc.json"));
                    Check.True(File.Exists(ap214SavedStep) && File.Exists(ap214SavedYbc), "ExportVerifiedStepTo & ExportYbcTo succeed on 1-solid AP214 STEP");

                    // E2E Real-Worker ForceInspectAsTubeAsync -> refreshes preview-assembly-context.json over IPC
                    // and upgrades the promoted thick-walled tube (OD=30, ID=12, t/OD=0.30) into _ghostSelectableTubesModel for 3D LMB picking!
                    string thickBushPairStep =
                        "ISO-10303-21;\nHEADER;\nFILE_DESCRIPTION(('thick bush pair'),'2;1');\nFILE_NAME('thick_pair.step','','','','','','');\n" +
                        "FILE_SCHEMA(('AUTOMOTIVE_DESIGN'));\nENDSEC;\nDATA;\n" +
                        "#1=PRODUCT('ThickBushAssy','ThickBushAssy','',());\n#2=PRODUCT_DEFINITION_FORMATION('1','',#1);\n" +
                        "#3=PRODUCT_DEFINITION('design','',#2,#4);\n#4=PRODUCT_DEFINITION_CONTEXT('part definition',#5,'design');\n" +
                        "#5=APPLICATION_CONTEXT('automotive design');\n#6=PRODUCT_DEFINITION_SHAPE('','',#3);\n#7=SHAPE_DEFINITION_REPRESENTATION(#6,#118);\n" +
                        "#10=( GEOMETRIC_REPRESENTATION_CONTEXT(3) GLOBAL_UNCERTAINTY_ASSIGNED_CONTEXT((#13)) GLOBAL_UNIT_ASSIGNED_CONTEXT((#11,#12)) REPRESENTATION_CONTEXT('ctx','3D') );\n" +
                        "#11=( LENGTH_UNIT() NAMED_UNIT(*) SI_UNIT(.MILLI.,.METRE.) );\n#12=( NAMED_UNIT(*) PLANE_ANGLE_UNIT() SI_UNIT($,.RADIAN.) );\n" +
                        "#13=UNCERTAINTY_MEASURE_WITH_UNIT(LENGTH_MEASURE(1.E-06),#11,'','');\n" +
                        "#20=CARTESIAN_POINT('',(0.,0.,0.));\n#21=CARTESIAN_POINT('',(0.,0.,96.));\n" +
                        "#22=DIRECTION('',(0.,0.,1.));\n#23=DIRECTION('',(1.,0.,0.));\n#24=VECTOR('',#22,1.);\n" +
                        "#25=AXIS2_PLACEMENT_3D('',#20,#22,#23);\n#26=AXIS2_PLACEMENT_3D('',#21,#22,#23);\n" +
                        "#30=CYLINDRICAL_SURFACE('',#25,15.);\n#31=CYLINDRICAL_SURFACE('',#25,6.);\n#32=PLANE('',#25);\n#33=PLANE('',#26);\n" +
                        "#40=CARTESIAN_POINT('',(15.,0.,0.));\n#41=CARTESIAN_POINT('',(15.,0.,96.));\n" +
                        "#42=CARTESIAN_POINT('',(6.,0.,0.));\n#43=CARTESIAN_POINT('',(6.,0.,96.));\n" +
                        "#44=VERTEX_POINT('',#40);\n#45=VERTEX_POINT('',#41);\n#46=VERTEX_POINT('',#42);\n#47=VERTEX_POINT('',#43);\n" +
                        "#50=CIRCLE('',#25,15.);\n#51=CIRCLE('',#26,15.);\n#52=CIRCLE('',#25,6.);\n#53=CIRCLE('',#26,6.);\n" +
                        "#54=LINE('',#40,#24);\n#55=LINE('',#42,#24);\n" +
                        "#60=EDGE_CURVE('',#44,#44,#50,.T.);\n#61=EDGE_CURVE('',#45,#45,#51,.T.);\n" +
                        "#62=EDGE_CURVE('',#46,#46,#52,.T.);\n#63=EDGE_CURVE('',#47,#47,#53,.T.);\n" +
                        "#64=EDGE_CURVE('',#44,#45,#54,.T.);\n#65=EDGE_CURVE('',#46,#47,#55,.T.);\n" +
                        "#70=ORIENTED_EDGE('',*,*,#60,.T.);\n#71=ORIENTED_EDGE('',*,*,#64,.T.);\n#72=ORIENTED_EDGE('',*,*,#61,.F.);\n#73=ORIENTED_EDGE('',*,*,#64,.F.);\n" +
                        "#74=EDGE_LOOP('',(#70,#71,#72,#73));\n#75=FACE_OUTER_BOUND('',#74,.T.);\n#76=ADVANCED_FACE('',(#75),#30,.T.);\n" +
                        "#80=ORIENTED_EDGE('',*,*,#62,.T.);\n#81=ORIENTED_EDGE('',*,*,#65,.T.);\n#82=ORIENTED_EDGE('',*,*,#63,.F.);\n#83=ORIENTED_EDGE('',*,*,#65,.F.);\n" +
                        "#84=EDGE_LOOP('',(#80,#81,#82,#83));\n#85=FACE_OUTER_BOUND('',#84,.T.);\n#86=ADVANCED_FACE('',(#85),#31,.F.);\n" +
                        "#90=ORIENTED_EDGE('',*,*,#60,.F.);\n#91=ORIENTED_EDGE('',*,*,#62,.T.);\n#92=EDGE_LOOP('',(#90));\n#93=EDGE_LOOP('',(#91));\n" +
                        "#94=FACE_OUTER_BOUND('',#92,.T.);\n#95=FACE_BOUND('',#93,.T.);\n#96=ADVANCED_FACE('',(#94,#95),#32,.F.);\n" +
                        "#100=ORIENTED_EDGE('',*,*,#61,.T.);\n#101=ORIENTED_EDGE('',*,*,#63,.F.);\n#102=EDGE_LOOP('',(#100));\n#103=EDGE_LOOP('',(#101));\n" +
                        "#104=FACE_OUTER_BOUND('',#102,.T.);\n#105=FACE_BOUND('',#103,.T.);\n#106=ADVANCED_FACE('',(#104,#105),#33,.T.);\n" +
                        "#110=CLOSED_SHELL('',(#76,#86,#96,#106));\n#111=MANIFOLD_SOLID_BREP('ThickBush',#110);\n" +
                        "#112=ADVANCED_BREP_SHAPE_REPRESENTATION('BushRep',(#25,#111),#10);\n#113=REPRESENTATION_MAP(#25,#112);\n" +
                        "#114=CARTESIAN_POINT('',(120.,0.,0.));\n#115=AXIS2_PLACEMENT_3D('',#114,#22,#23);\n" +
                        "#116=MAPPED_ITEM('Bush_1',#113,#25);\n#117=MAPPED_ITEM('Bush_2',#113,#115);\n" +
                        "#118=SHAPE_REPRESENTATION('RootAssy',(#25,#116,#117),#10);\nENDSEC;\nEND-ISO-10303-21;\n";

                    var thickPairPath = Path.Combine(tempDir, "e2e_thick_bush_pair.step");
                    File.WriteAllText(thickPairPath, thickBushPairStep, new UTF8Encoding(false));

                    Action flushSta = () =>
                    {
                        panel.Dispatcher.Invoke(new Action(() => { }), System.Windows.Threading.DispatcherPriority.Background);
                        panel.UpdateLayout();
                    };

                    vm.SelectInputAsync(thickPairPath, autoPreview: true).GetAwaiter().GetResult();
                    flushSta();
                    Check.True(vm.IsAssemblyMode && vm.AssemblyManifest.HollowTubeCount == 0 && vm.AssemblyManifest.NonTubeCount == 2,
                        "2-solid t/OD=0.30 assembly initially loads with 0 HollowTube and 2 NonTube");
                    Check.Equal(0, panel.SourcePresenter.GhostSelectableTubeTriangleCount, "Initially 0 selectable tube triangles in _ghostSelectableTubesModel");
                    var initialCtxArtifact = vm.AssemblyContextPreview;
                    Check.True(initialCtxArtifact != null, "Initial AssemblyContextPreview loaded");

                    // Promote Bush_2 [1] via real worker -> worker rebuilds preview-assembly-context.json and client reloads it!
                    vm.ForceInspectAsTubeAsync(1).GetAwaiter().GetResult();
                    flushSta();
                    Check.True(!vm.HasError && vm.SelectedAssemblyItem.IsHollowTube, "Real worker promoted Bush_2 [1] to StraightTube: " + vm.ErrorMessage);
                    Check.True(vm.AssemblyContextPreview != null && !ReferenceEquals(initialCtxArtifact, vm.AssemblyContextPreview),
                        "JobCoordinator.PreviewDatum emitted refreshed preview-assembly-context.json and client reloaded it");

                    // Promote Bush_1 [0] -> active tube is now [0], BOM-01 Qty==2, and Bush_2 [1] is upgraded in _ghostSelectableTubesModel & clickable by LMB!
                    vm.ForceInspectAsTubeAsync(0).GetAwaiter().GetResult();
                    flushSta();
                    panel.SourcePresenter.FitAssemblyBounds();
                    panel.SourcePresenter.SetStandardView(StandardViewKind.Front);
                    panel.UpdateLayout();
                    Check.Equal(2, vm.AssemblyManifest.HollowTubeCount, "Both thick bushes promoted to HollowTube");
                    Check.Equal(1, vm.AssemblyManifest.BomGroupCount, "Both SE(3)-congruent promoted bushes merged into BOM-01 (Qty=2)");
                    Check.True(panel.SourcePresenter.GhostSelectableTubeTriangleCount > 0 && panel.SourcePresenter.GhostNonTubeTriangleCount == 0,
                        "Promoted Bush_2 [1] upgraded into _ghostSelectableTubesModel with 0 remaining GhostNonTube triangles");

                    double vpW = panel.SourcePresenter.View.ActualWidth > 1.0 ? panel.SourcePresenter.View.ActualWidth : 640.0;
                    double vpH = panel.SourcePresenter.View.ActualHeight > 1.0 ? panel.SourcePresenter.View.ActualHeight : 480.0;
                    var ptBush2Screen = panel.SourcePresenter.CameraController.ProjectToScreen(new Point3D(120.0, -15.0, 48.0), vpW, vpH);
                    Check.True(panel.SourcePresenter.TestLmbRaycast(ptBush2Screen, out _, out _, out int pickedPromotedSolid) && pickedPromotedSolid == 1,
                        "3D LMB raycast hit newly promoted thick-walled tube Bush_2 [1] in _ghostSelectableTubesModel");
                }
            }));

            cases.Add("Wpf.FeedOnlyBendOnlyCellAnd3DSegmentPicking", () => RunSta(() =>
            {
                var tempDir = NewTempDir(root, "wpf-feed-pick");
                var inputStep = CreateDummyInput(tempDir);
                var fake = new SegmentedFakeSessionFactory(tempDir);

                using (var vm = new TubePanelViewModel(fake, Path.Combine(tempDir, "out"), pollIntervalMs: 10))
                {
                    var panel = new TubePanel();
                    panel.AttachViewModel(vm);
                    panel.Measure(new System.Windows.Size(1440, 860));
                    panel.Arrange(new System.Windows.Rect(0, 0, 1440, 860));
                    panel.UpdateLayout();

                    vm.SelectInputAsync(inputStep, autoPreview: false).GetAwaiter().GetResult();
                    vm.RunUnbendAsync().GetAwaiter().GetResult();
                    panel.UpdateLayout();

                    Check.Equal(2, vm.YbcRows.Count, "2 YBC rows (Bend 1 + Final Straight 2) loaded");
                    Check.Equal(0, panel.SourcePresenter.VisibleFeedLabelCount, "No Feed Y pill shown before selecting any feed");
                    Check.Equal(0, panel.StraightPresenter.VisibleFeedLabelCount, "No Straight Feed Y pill shown before selecting any feed");
                    Check.Equal(1, panel.SourcePresenter.VisibleBendLabelCount, "Source bend label B1 visible by default");

                    // Verify O(1) triangle-vertex segment lookup for 3D raycast picking on Bent mesh
                    Check.Equal(0, panel.SourcePresenter.ResolveSegmentForTriangleVertices(0, 1, 2), "Bent triangle 0 maps to straight segment 0 (Y1)");
                    Check.Equal(1, panel.SourcePresenter.ResolveSegmentForTriangleVertices(3, 4, 5), "Bent triangle 1 maps to bend arc segment 1 (B1)");
                    Check.Equal(2, panel.SourcePresenter.ResolveSegmentForTriangleVertices(6, 7, 8), "Bent triangle 2 maps to final straight segment 2 (Y2)");

                    var dataGrid = panel.FindName("YbcDataGrid") as System.Windows.Controls.DataGrid;
                    Check.True(dataGrid != null, "YbcDataGrid located");
                    var row0 = vm.YbcRows[0];
                    var row1 = vm.YbcRows[1];
                    var row0Container = dataGrid.ItemContainerGenerator.ContainerFromIndex(0) as System.Windows.Controls.DataGridRow;

                    // 1. Click Y — Feed (mm) cell (column index 1) on Row 0 -> highlights ONLY Straight Feed Y1 on BOTH viewports + Y1 pill
                    var yCell = FindDataGridCell(row0Container, 1);
                    if (yCell != null)
                    {
                        dataGrid.RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(
                            System.Windows.Input.Mouse.PrimaryDevice, 0, System.Windows.Input.MouseButton.Left)
                        {
                            RoutedEvent = System.Windows.UIElement.PreviewMouseLeftButtonDownEvent,
                            Source = yCell
                        });
                    }
                    else
                    {
                        vm.ToggleYbcHighlight(row0, YbcHighlightScope.FeedOnly);
                    }

                    Check.Equal(YbcHighlightScope.FeedOnly, vm.SelectedHighlightScope, "Clicking Y cell selects FeedOnly scope");
                    Check.True(row0.IsFeedHighlightActive && !row0.IsBendHighlightActive, "Row 0 shows active Feed cell cue only");
                    Check.Equal(1, panel.SourcePresenter.HighlightedFeedTriangleCount, "Bent viewport highlights ONLY Feed Y1 triangle");
                    Check.Equal(0, panel.SourcePresenter.HighlightedBendTriangleCount, "Bent viewport does NOT highlight Bend B1 in FeedOnly mode");
                    Check.True(panel.StraightPresenter.HighlightedFeedTriangleCount > 0 && panel.StraightPresenter.HighlightedBendTriangleCount == 0,
                        "Straight viewport highlights ONLY Feed Y1 station band in FeedOnly mode");
                    Check.Equal(1, panel.SourcePresenter.VisibleFeedLabelCount, "Bent viewport displays floating Feed Y1 pill while highlighted");
                    Check.Equal("Y1 (100.0 mm)", panel.SourcePresenter.ActiveFeedLabelText, "Bent Feed Y1 pill shows exact Y length");
                    Check.Equal(1, panel.StraightPresenter.VisibleFeedLabelCount, "Straight viewport displays floating Feed Y1 pill while highlighted");
                    Check.Equal("Y1 (100.0 mm)", panel.StraightPresenter.ActiveFeedLabelText, "Straight Feed Y1 pill shows exact Y length");
                    Check.True(vm.LeftHighlightBadgeText.Contains("Selected Feed Y1"), "Left callout badge reports Feed Y1");
                    Check.True(vm.RightHighlightBadgeText.Contains("0.00 → 100.00 mm"), "Right callout badge reports exact Feed Y1 station range");

                    // 2. Click B — Bend (°) cell (column index 2) on SAME Row 0 -> switches cleanly to BendOnly (no Y pill, no Y triangles)
                    var bCell = FindDataGridCell(row0Container, 2);
                    if (bCell != null)
                    {
                        dataGrid.RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(
                            System.Windows.Input.Mouse.PrimaryDevice, 0, System.Windows.Input.MouseButton.Left)
                        {
                            RoutedEvent = System.Windows.UIElement.PreviewMouseLeftButtonDownEvent,
                            Source = bCell
                        });
                    }
                    else
                    {
                        vm.ToggleYbcHighlight(row0, YbcHighlightScope.BendOnly);
                    }

                    Check.Equal(YbcHighlightScope.BendOnly, vm.SelectedHighlightScope, "Clicking B cell switches to BendOnly scope");
                    Check.True(!row0.IsFeedHighlightActive && row0.IsBendHighlightActive, "Row 0 shows active Bend cell cue only");
                    Check.Equal(0, panel.SourcePresenter.HighlightedFeedTriangleCount, "Bent viewport clears Feed Y1 in BendOnly mode");
                    Check.Equal(1, panel.SourcePresenter.HighlightedBendTriangleCount, "Bent viewport highlights Bend B1 in BendOnly mode");
                    Check.True(panel.StraightPresenter.HighlightedFeedTriangleCount == 0 && panel.StraightPresenter.HighlightedBendTriangleCount > 0,
                        "Straight viewport highlights ONLY Bend B1 band in BendOnly mode");
                    Check.Equal(0, panel.SourcePresenter.VisibleFeedLabelCount, "Bent Feed Y pill hidden in BendOnly mode");
                    Check.Equal(0, panel.StraightPresenter.VisibleFeedLabelCount, "Straight Feed Y pill hidden in BendOnly mode");
                    Check.True(vm.RightHighlightBadgeText.Contains("100.00 → 257.08 mm"), "Right callout badge reports exact Bend B1 station range");

                    // 3. Re-click same B cell -> toggles highlight OFF
                    if (bCell != null)
                    {
                        dataGrid.RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(
                            System.Windows.Input.Mouse.PrimaryDevice, 0, System.Windows.Input.MouseButton.Left)
                        {
                            RoutedEvent = System.Windows.UIElement.PreviewMouseLeftButtonDownEvent,
                            Source = bCell
                        });
                    }
                    else
                    {
                        vm.ToggleYbcHighlight(row0, YbcHighlightScope.BendOnly);
                    }
                    Check.True(!vm.HasSelectedYbcRow && vm.SelectedHighlightScope == YbcHighlightScope.None, "Re-clicking same B cell clears highlight");

                    // 4. Direct 3D picking on Left (Bent) straight segment 0 -> selects Row 0 FeedOnly on BOTH viewports
                    panel.SourcePresenter.TriggerSegmentSelection(0);
                    Check.True(ReferenceEquals(row0, vm.SelectedYbcRow) && vm.SelectedHighlightScope == YbcHighlightScope.FeedOnly,
                        "Clicking straight segment 0 in Bent 3D viewport selects Row 0 FeedOnly");
                    Check.Equal(1, panel.SourcePresenter.HighlightedFeedTriangleCount, "3D Bent pick highlights Bent Feed Y1");
                    Check.True(panel.StraightPresenter.HighlightedFeedTriangleCount > 0 && panel.StraightPresenter.HighlightedBendTriangleCount == 0,
                        "3D Bent pick cross-highlights Straight Feed Y1 only");

                    // 5. Direct 3D picking on Right (Straight) terminal straight segment 2 -> selects Row 1 FeedOnly on BOTH viewports
                    panel.StraightPresenter.TriggerSegmentSelection(2);
                    Check.True(ReferenceEquals(row1, vm.SelectedYbcRow) && vm.SelectedHighlightScope == YbcHighlightScope.FeedOnly,
                        "Clicking terminal straight segment 2 in Straight 3D viewport selects Row 1 FeedOnly");
                    Check.True(!row0.IsFeedHighlightActive && row1.IsFeedHighlightActive, "Active Feed cell cue moved to Row 1");
                    Check.Equal("Y2 (100.0 mm)", panel.SourcePresenter.ActiveFeedLabelText, "Bent Feed pill updated to Y2 (100.0 mm)");
                    Check.Equal("Y2 (100.0 mm)", panel.StraightPresenter.ActiveFeedLabelText, "Straight Feed pill updated to Y2 (100.0 mm)");

                    // 6. Direct 3D picking on Right (Straight) bend arc segment 1 -> selects Row 0 BendOnly on BOTH viewports
                    panel.StraightPresenter.TriggerSegmentSelection(1);
                    Check.True(ReferenceEquals(row0, vm.SelectedYbcRow) && vm.SelectedHighlightScope == YbcHighlightScope.BendOnly,
                        "Clicking bend arc segment 1 in Straight 3D viewport selects Row 0 BendOnly");
                    Check.Equal(1, panel.SourcePresenter.HighlightedBendTriangleCount, "3D Straight arc pick cross-highlights Bent Bend B1");
                    Check.Equal(0, panel.SourcePresenter.VisibleFeedLabelCount, "Feed pill hidden when 3D pick switches to Bend B1");

                    // 7. Re-clicking active bend arc segment 1 in Bent 3D viewport toggles highlight off
                    panel.SourcePresenter.TriggerSegmentSelection(1);
                    Check.True(!vm.HasSelectedYbcRow, "Re-clicking active segment in 3D viewport clears highlight");

                    // 8. Hiding Bend Labels also hides active Feed pill
                    panel.SourcePresenter.TriggerSegmentSelection(0);
                    Check.Equal(1, panel.SourcePresenter.VisibleFeedLabelCount, "Feed Y1 pill visible when ShowBendLabels is true");
                    vm.ShowBendLabels = false;
                    Check.Equal(0, panel.SourcePresenter.VisibleBendLabelCount, "Bend labels hidden when ShowBendLabels is false");
                    Check.Equal(0, panel.SourcePresenter.VisibleFeedLabelCount, "Feed pill hidden when ShowBendLabels is false");
                }
            }));

            cases.Add("Wpf.AssemblyExplorerTabsFourTupleAlignmentAndBatchUnbend", () => RunSta(() =>
            {
                var tempDir = NewTempDir(root, "wpf-asm-explorer");
                var singleStep = CreateDummyInput(tempDir);
                var singleFake = new FakeSessionFactory(tempDir);

                // 1. Single-part mode MUST keep Card 1B & assembly toolbar controls 100% Collapsed!
                using (var singleVm = new TubePanelViewModel(singleFake, Path.Combine(tempDir, "single-out"), pollIntervalMs: 10))
                {
                    var singlePanel = new TubePanel();
                    singlePanel.AttachViewModel(singleVm);
                    singlePanel.Measure(new System.Windows.Size(1440, 860));
                    singlePanel.Arrange(new System.Windows.Rect(0, 0, 1440, 860));
                    singlePanel.UpdateLayout();

                    singleVm.SelectInputAsync(singleStep, autoPreview: true).GetAwaiter().GetResult();
                    singlePanel.UpdateLayout();

                    Check.True(!singleVm.IsAssemblyMode, "Single-part STEP keeps IsAssemblyMode == false");
                    var asmCard = singlePanel.FindName("AssemblyExplorerCard") as System.Windows.FrameworkElement;
                    var fitAsmBtn = singlePanel.FindName("FitAssemblyButton") as System.Windows.FrameworkElement;
                    var ghostChk = singlePanel.FindName("GhostContextCheckBox") as System.Windows.FrameworkElement;
                    Check.True(asmCard != null && asmCard.Visibility == System.Windows.Visibility.Collapsed, "Card 1B is Collapsed in single-part mode");
                    Check.True(fitAsmBtn != null && fitAsmBtn.Visibility == System.Windows.Visibility.Collapsed, "Fit Assembly button is Collapsed in single-part mode");
                    Check.True(ghostChk != null && ghostChk.Visibility == System.Windows.Visibility.Collapsed, "Ghost Context checkbox is Collapsed in single-part mode");
                }

                // 2. Multi-body / Assembly mode: Card 1B tabs, search, 4-tuple invalidation, Warnings, ForceOverride & Batch Unbend!
                var asmStep = Path.Combine(tempDir, "multi_assembly.step");
                File.WriteAllText(asmStep, "ISO-10303-21;\n/* ASSEMBLY */\nEND-ISO-10303-21;\n", new UTF8Encoding(false));
                var asmFake = new AssemblyFakeSessionFactory(Path.Combine(tempDir, "asm-sess"));

                using (var vm = new TubePanelViewModel(asmFake, Path.Combine(tempDir, "asm-out"), pollIntervalMs: 8))
                {
                    var panel = new TubePanel();
                    panel.AttachViewModel(vm);
                    panel.Measure(new System.Windows.Size(1440, 860));
                    panel.Arrange(new System.Windows.Rect(0, 0, 1440, 860));
                    panel.UpdateLayout();

                    vm.SelectInputAsync(asmStep, autoPreview: true).GetAwaiter().GetResult();
                    panel.UpdateLayout();

                    Check.True(vm.IsAssemblyMode, "Multi-solid STEP enables IsAssemblyMode");
                    var asmCard = panel.FindName("AssemblyExplorerCard") as System.Windows.FrameworkElement;
                    Check.True(asmCard != null && asmCard.Visibility == System.Windows.Visibility.Visible, "Card 1B is Visible in Assembly mode");
                    Check.Equal(0, vm.SelectedAssemblySolidIndex.GetValueOrDefault(-1), "Initial DefaultSelectedSolidIndex is BOM-01 rep [0]");
                    Check.Equal(2, vm.FilteredAssemblyItems.Count, "BOM filter shows 2 unique BOM groups ([0] Qty=2, [2] Qty=1)");
                    Check.True(vm.FilteredAssemblyItems[0].SubtitleText.Contains("L=955.0 mm") && !vm.FilteredAssemblyItems[0].SubtitleText.Contains("9551"),
                        "AssemblyItemViewItem formats DevelopedLengthMm with 1 decimal place (L=955.0 mm, not L=9551 mm)");
                    Check.Equal(2, panel.SourcePresenter.GhostSelectableTubeTriangleCount, "Ghost selectable tubes contain [1] and [2] (excluding active [0])");
                    Check.Equal(2, panel.SourcePresenter.GhostNonTubeTriangleCount, "Ghost non-tube context contains Warning [3] and NonTube [4]");

                    // Filter tabs & search box
                    vm.AssemblyFilterMode = AssemblyExplorerFilterMode.AllHollowTubes;
                    Check.Equal(3, vm.FilteredAssemblyItems.Count, "All Hollow Tubes tab shows 3 tubes");
                    vm.AssemblyFilterMode = AssemblyExplorerFilterMode.WarningsOnly;
                    Check.Equal(1, vm.FilteredAssemblyItems.Count, "Warnings tab shows 1 CAD warning");
                    vm.AssemblyFilterMode = AssemblyExplorerFilterMode.NonTubesOnly;
                    Check.Equal(1, vm.FilteredAssemblyItems.Count, "Ghost Non-Tube tab shows 1 mechanical part");
                    vm.AssemblyFilterMode = AssemblyExplorerFilterMode.BomUnique;
                    vm.AssemblySearchText = "CrossStrut";
                    Check.Equal(1, vm.FilteredAssemblyItems.Count, "Search filters BOM list down to CrossStrut");
                    vm.AssemblySearchText = string.Empty;
                    Check.Equal(2, vm.FilteredAssemblyItems.Count, "Clearing search restores 2 BOM items");

                    // Unbend Tube [0] -> Export ready for (Sha, SolidIndex=0, StartEnd=A, Offset=0)
                    vm.RunUnbendAsync().GetAwaiter().GetResult();
                    panel.UpdateLayout();
                    Check.True(vm.CanExportStep && vm.CanExportYbc, "Export enabled after unbending Tube [0]");
                    Check.Equal(0, vm.LatestPackage.AssemblySolidIndex.GetValueOrDefault(-1), "LatestPackage bound to SolidIndex 0");

                    // Switching to Tube [2] MUST immediately invalidate Tube [0]'s export & straight preview via 4-tuple alignment!
                    vm.SelectAssemblySolidAsync(2).GetAwaiter().GetResult();
                    panel.UpdateLayout();
                    Check.Equal(2, vm.SelectedAssemblySolidIndex.GetValueOrDefault(-1), "Switched active tube to SolidIndex 2");
                    Check.True(!vm.CanExportStep && !vm.HasAlignedStraightPreview, "Switching AssemblySolidIndex immediately invalidates previous STEP export & Straight preview");
                    bool blockedStaleExport = false;
                    try { vm.ExportVerifiedStepTo(Path.Combine(tempDir, "stale_export.step")); }
                    catch (InvalidOperationException) { blockedStaleExport = true; }
                    Check.True(blockedStaleExport, "ExportVerifiedStepTo blocks stale export from previous AssemblySolidIndex");
                    Check.Equal(2, panel.SourcePresenter.GhostSelectableTubeTriangleCount, "Active [2] dynamically excluded from Ghost selectable tubes ([0] and [1] now shown)");

                    // Right-clicking Warning [3] ('Force Inspect as Tube') directly while HollowTube [2] is active MUST NOT leave split-brain stale mesh/YBC from [2]!
                    Check.True(vm.SourcePreview != null && vm.YbcRows.Count > 0, "Precondition: HollowTube [2] has active SourcePreview and YBC rows");
                    panel.SourcePresenter.SetOrbitDegrees(38.0, 24.0);
                    var userCamBeforeWarning = panel.SourcePresenter.Camera.Position;
                    var ctxRefBeforeWarning = panel.SourcePresenter.CurrentAssemblyContextArtifact;

                    vm.ForceInspectAsTubeAsync(3).GetAwaiter().GetResult();
                    panel.UpdateLayout();
                    Check.True(vm.HasError && vm.ErrorMessage.Contains("SolidCoreTubeUnsupported"), "Direct ForceInspectAsTubeAsync on ID=0 bar reports SolidCoreTubeUnsupported");
                    Check.True(!vm.CanUnbend, "Rejected ForceInspectAsTubeAsync rolls back override so CanUnbend stays false on ID=0 bar");
                    Check.True(vm.SourcePreview == null && panel.SourcePresenter.CurrentArtifact == null && vm.YbcRows.Count == 0,
                        "Rejected ForceInspectAsTubeAsync cleared stale SourcePreview and YBC rows from previous Tube [2]");
                    Check.True(vm.TubeOdIdSummaryText.Contains("No Bore"), "Header OD/ID summary updated to Warning [3] instead of stale Tube [2]");
                    Check.Equal(3, panel.SourcePresenter.GhostSelectableTubeTriangleCount, "Tube [2] restored into _ghostSelectableTubesModel ([0, 1, 2] all selectable)");
                    Check.Equal(2, vm.ResolveBatchTargetIndices().Length, "Rejected ID=0 bar is NOT added to ResolveBatchTargetIndices");
                    Check.True(ReferenceEquals(ctxRefBeforeWarning, panel.SourcePresenter.CurrentAssemblyContextArtifact), "ClearTubeContent preserved Ghost context artifact without teardown");
                    Check.Near(userCamBeforeWarning.X, panel.SourcePresenter.Camera.Position.X, 1e-6, "Rejected ForceInspect preserved user 3D camera X");
                    Check.Near(userCamBeforeWarning.Y, panel.SourcePresenter.Camera.Position.Y, 1e-6, "Rejected ForceInspect preserved user 3D camera Y");
                    Check.Near(userCamBeforeWarning.Z, panel.SourcePresenter.Camera.Position.Z, 1e-6, "Rejected ForceInspect preserved user 3D camera Z");

                    // Selecting HollowTube [2] then Warning [3] cleanly transitions between active tube and warning summary
                    vm.SelectAssemblySolidAsync(2).GetAwaiter().GetResult();
                    Check.True(vm.SourcePreview != null && vm.SelectedAssemblySolidIndex == 2, "Re-selected HollowTube [2] after rejected ForceInspect");
                    vm.SelectAssemblySolidAsync(3).GetAwaiter().GetResult();
                    panel.UpdateLayout();
                    Check.True(!vm.CanUnbend && vm.CertificationBadgeText.Contains("WARNING"), "Warning solid disables Unbend and explains CAD missing bore");

                    Check.Equal(512, TubeHostEnvironment.DiscoverWorkerOptions().MaxJobsPerSession, "TubeHostEnvironment defaults MaxJobsPerSession to 512 for workstation hosts");
                    Check.Equal(64, new Tube.Client.WorkerOptions().MaxJobsPerSession, "WorkerOptions keeps default MaxJobsPerSession == 64 for recovery rollover tests");

                    // Right-click 'Force Inspect as Tube' from the Ghost tab on thick hollow bush [4] promotes it to StraightTube, assigns BOM-03 Qty=1, and switches filter tab from Ghost to BOM so item stays visible!
                    vm.AssemblyFilterMode = AssemblyExplorerFilterMode.NonTubesOnly;
                    Check.Equal(1, vm.FilteredAssemblyItems.Count, "Ghost tab initially lists [4] ThickHollowBush");
                    vm.ForceInspectAsTubeAsync(4).GetAwaiter().GetResult();
                    Check.True(vm.CanUnbend && vm.SelectedAssemblyItem.IsHollowTube, "ForceInspectAsTubeAsync promoted thick hollow bush [4] to HollowTube");
                    Check.Equal(AssemblyExplorerFilterMode.BomUnique, vm.AssemblyFilterMode, "Promoting item from Ghost tab auto-switched Explorer filter to BOM so promoted tube remains visible");
                    Check.True(vm.FilteredAssemblyItems.Contains(vm.SelectedAssemblyItem), "FilteredAssemblyItems contains newly promoted tube [4]");
                    Check.Equal("×1", vm.SelectedAssemblyItem.BadgeText, "Promoted thick hollow bush displays BOM badge '×1' instead of 'Ghost'");
                    Check.Equal("BOM (3)", vm.BomTabText, "Manifest BomGroupCount updated to 3 after Force Inspect promotion");

                    // Batch scope filter: Bent Only (1 target: [0]) vs All BOM + promoted (3 targets: [0, 2, 4])
                    vm.BatchTargetScope = BatchTargetScopeMode.BentBomTubesOnly;
                    Check.Equal(1, vm.ResolveBatchTargetIndices().Length, "BentBomTubesOnly targets only Bent BOM group [0]");
                    vm.BatchTargetScope = BatchTargetScopeMode.AllBomHollowTubes;
                    Check.Equal(3, vm.ResolveBatchTargetIndices().Length, "AllBomHollowTubes targets [0, 2] + promoted [4]");

                    // Simulate worker session rollover (SessionJobLimit -> fresh cold worker whose manifest starts with [4] as NonTube!)
                    asmFake.SimulateColdWorkerRolloverOnNextSubmit();
                    var batchDir = Path.Combine(tempDir, "batch-export");
                    vm.RunBatchUnbendAsync(batchDir).GetAwaiter().GetResult();
                    Check.True(vm.LatestBatchResults != null && vm.LatestBatchResults.Length == 3 && Array.TrueForAll(vm.LatestBatchResults, r => r.Succeeded),
                        "BatchUnbend preserved ForceOverrideSolidIndices=[4] across cold worker session rollover and exported all 3 tubes");
                    Check.True(File.Exists(vm.LatestBatchSummaryCsvPath), "Assembly_CutList_BOM.csv written");
                    Check.True(vm.BatchProgressText.Contains("3/3"), "BatchProgressText reports 3/3 completion");

                    // Clicking another tube in 3D via AssemblyTubeSelected switches active tube cleanly
                    panel.SourcePresenter.TriggerAssemblyTubeSelection(0);
                    Check.Equal(0, vm.SelectedAssemblySolidIndex.GetValueOrDefault(-1), "3D AssemblyTubeSelected switched active tube back to [0]");
                }
            }));

            cases.Add("Wpf.GhostRenderOrderAndLmbPiercesGhostWallToHitMarkersSegmentsAndTubes", () => RunSta(() =>
            {
                var jobId = Guid.NewGuid().ToString("N");
                var sha = new string('c', 64);

                var presenter = new MeshPresenter();
                // 1. Verify MILCore DX9 Scene Graph Render Order: _contentGroup < _overlayGroup < _ghostGroup!
                Check.True(presenter.ContentGroupSceneIndex >= 0, "_contentGroup in scene");
                Check.True(presenter.ContentGroupSceneIndex < presenter.OverlayGroupSceneIndex, "_overlayGroup renders after _contentGroup");
                Check.True(presenter.OverlayGroupSceneIndex < presenter.GhostGroupSceneIndex, "_ghostGroup renders AFTER _overlayGroup so translucent ghost never hides _pivotIndicatorModel");

                // Layout real Viewport3D at 900x600 looking straight down -Z from +Z (Front view: camera at +Z looking toward Z=0)
                presenter.View.Measure(new System.Windows.Size(900, 600));
                presenter.View.Arrange(new System.Windows.Rect(0, 0, 900, 600));
                presenter.View.UpdateLayout();

                // Active Tube [0] at Z = 0:
                // - Feed Y1 triangle (seg 0) centered at (-40, 0, 0)
                // - Bend B1 triangle (seg 1) centered at (+40, 0, 0)
                // - Marker A at (-90, 0, 0), Marker B at (+90, 0, 0)
                var activeTubeArtifact = new PreviewArtifact
                {
                    SchemaVersion = 1,
                    JobId = jobId,
                    InputSha256 = sha,
                    CoordinateSpace = "Source",
                    Units = "mm",
                    IsApproximation = true,
                    LinearDeflectionMm = 0.1,
                    Positions = new double[]
                    {
                        // Tri 0: Feed Y1 (seg 0) around (-40, 0, 0)
                        -52, -12, 0,  -28, -12, 0,  -40, 14, 0,
                        // Tri 1: Bend B1 (seg 1) around (+40, 0, 0)
                         28, -12, 0,   52, -12, 0,   40, 14, 0
                    },
                    Normals = new double[]
                    {
                        0, 0, 1,  0, 0, 1,  0, 0, 1,
                        0, 0, 1,  0, 0, 1,  0, 0, 1
                    },
                    TriangleIndices = new int[] { 0, 1, 2, 3, 4, 5 },
                    TriangleSegmentIndices = new int[] { 0, 1 },
                    BoundsMin = new PreviewVec3 { X = -120, Y = -80, Z = -20 },
                    BoundsMax = new PreviewVec3 { X = 120, Y = 80, Z = 60 },
                    Markers = new[]
                    {
                        new PreviewMarker { Id = "A", Selected = true,  Position = new PreviewVec3 { X = -90, Y = 0, Z = 0 }, OutwardTangent = new PreviewVec3 { X = -1, Y = 0, Z = 0 } },
                        new PreviewMarker { Id = "B", Selected = false, Position = new PreviewVec3 { X =  90, Y = 0, Z = 0 }, OutwardTangent = new PreviewVec3 { X =  1, Y = 0, Z = 0 } }
                    },
                    Centerline = new[]
                    {
                        new PreviewPolyline { Kind = "CenterlineLine", SegmentIndex = 0, Points = new double[] { -90, 0, 0, 0, 0, 0 } },
                        new PreviewPolyline { Kind = "CenterlineArc",  SegmentIndex = 1, Points = new double[] { 0, 0, 0, 45, 5, 0, 90, 0, 0 } }
                    }
                };

                // AssemblyContext mesh:
                // - Solid 0 (active tube, dynamically excluded) at Z = 0
                // - Solid 1 (second selectable HollowTube) around (0, -55, 0)
                // - Solid 2 (GIANT NonTube Ghost Shield Wall at Z = +40 directly between camera and ALL inner geometry: X in [-200..200], Y in [-150..150]!)
                var contextArtifact = new PreviewArtifact
                {
                    SchemaVersion = 1,
                    JobId = jobId,
                    InputSha256 = sha,
                    CoordinateSpace = "AssemblyContext",
                    Units = "mm",
                    IsApproximation = true,
                    LinearDeflectionMm = 0.5,
                    Positions = new double[]
                    {
                        // Solid 0 tri
                        -45, -5, 0,  -35, -5, 0,  -40, 5, 0,
                        // Solid 1 (selectable other tube) around (0, -55, 0)
                        -18, -68, 0,  18, -68, 0,  0, -40, 0,
                        // Solid 2 (GIANT front NonTube Ghost Shield Wall at Z = +40 covering [-200..200] x [-150..150]!)
                        -200, -150, 40,   200, -150, 40,   200, 150, 40,  -200, 150, 40
                    },
                    Normals = new double[]
                    {
                        0, 0, 1,  0, 0, 1,  0, 0, 1,
                        0, 0, 1,  0, 0, 1,  0, 0, 1,
                        0, 0, 1,  0, 0, 1,  0, 0, 1,  0, 0, 1
                    },
                    TriangleIndices = new int[]
                    {
                        0, 1, 2,
                        3, 4, 5,
                        6, 7, 8,  6, 8, 9
                    },
                    TriangleSolidIndices = new int[] { 0, 1, 2, 2 },
                    BoundsMin = new PreviewVec3 { X = -200, Y = -150, Z = -20 },
                    BoundsMax = new PreviewVec3 { X = 200, Y = 150, Z = 40 }
                };

                var manifest = new AssemblyManifestDto
                {
                    TotalSolidCount = 3,
                    HollowTubeCount = 2,
                    NonTubeCount = 1,
                    Items = new[]
                    {
                        new AssemblySolidItemDto { SolidIndex = 0, CleanPartName = "ActiveTube", Category = "BentTube" },
                        new AssemblySolidItemDto { SolidIndex = 1, CleanPartName = "OtherChassisTube", Category = "StraightTube" },
                        new AssemblySolidItemDto { SolidIndex = 2, CleanPartName = "OuterBodyPanelShield", Category = "NonTube" }
                    }
                };

                presenter.Present(activeTubeArtifact);
                presenter.PresentAssemblyContext(contextArtifact, manifest, activeSolidIndex: 0, showGhostContext: true);
                // Set Top view (camera on +Z axis looking straight down -Z through the Z=+40 Ghost shield wall onto Z=0!)
                presenter.SetStandardView(StandardViewKind.Top);
                presenter.View.UpdateLayout();

                Check.Equal(1, presenter.GhostSelectableTubeTriangleCount, "Active Solid 0 excluded; Solid 1 kept in _ghostSelectableTubesModel");
                Check.Equal(2, presenter.GhostNonTubeTriangleCount, "Front Ghost Shield Wall (2 tris) in _ghostNonTubeContextModel");

                // Fire real VisualTreeHelper.HitTest rays through the Z=+40 Ghost Shield Wall!
                var ptMarkerB = presenter.CameraController.ProjectToScreen(new Point3D(90, 0, 0), 900, 600);
                Check.True(presenter.TestLmbRaycast(ptMarkerB, out string hitMarker, out int hitSeg, out int hitTube), "Ray through Ghost wall onto Marker B registered hit");
                Check.Equal("B", hitMarker, "LMB ray pierced Ghost shield wall and hit Marker B");

                var ptFeedY1 = presenter.CameraController.ProjectToScreen(new Point3D(-40, -2, 0), 900, 600);
                Check.True(presenter.TestLmbRaycast(ptFeedY1, out hitMarker, out hitSeg, out hitTube), "Ray through Ghost wall onto Feed Y1 registered hit");
                Check.Equal(0, hitSeg, "LMB ray pierced Ghost shield wall and hit Feed Y1 (segment 0)");

                var ptBendB1 = presenter.CameraController.ProjectToScreen(new Point3D(40, -2, 0), 900, 600);
                Check.True(presenter.TestLmbRaycast(ptBendB1, out hitMarker, out hitSeg, out hitTube), "Ray through Ghost wall onto Bend B1 registered hit");
                Check.Equal(1, hitSeg, "LMB ray pierced Ghost shield wall and hit Bend B1 (segment 1)");

                var ptOtherTube = presenter.CameraController.ProjectToScreen(new Point3D(0, -56, 0), 900, 600);
                Check.True(presenter.TestLmbRaycast(ptOtherTube, out hitMarker, out hitSeg, out hitTube), "Ray through Ghost wall onto OtherChassisTube registered hit");
                Check.Equal(1, hitTube, "LMB ray pierced Ghost shield wall and hit selectable tube SolidIndex 1");

                // Ray hitting ONLY the Ghost Shield Wall at (-160, +110, 40) MUST pass completely through (return false)!
                var ptGhostOnly = presenter.CameraController.ProjectToScreen(new Point3D(-160, 110, 40), 900, 600);
                Check.True(!presenter.TestLmbRaycast(ptGhostOnly, out hitMarker, out hitSeg, out hitTube),
                    "LMB ray hitting ONLY _ghostNonTubeContextModel passes 100% through without false pick");

                // Toggle ShowGhostContext = false preserves camera pose and clears _ghostGroup
                var camBeforeToggle = presenter.Camera.Position;
                presenter.ShowGhostContext = false;
                Check.Equal(0, presenter.GhostNonTubeTriangleCount, "ShowGhostContext=false clears ghost non-tube triangles");
                Check.Equal(0, presenter.GhostSelectableTubeTriangleCount, "ShowGhostContext=false clears ghost tube triangles");
                Check.Near(camBeforeToggle.Z, presenter.Camera.Position.Z, 1e-9, "Toggling ShowGhostContext preserves camera position");

                // Regression: PreviewKeyUp when NOT middle-dragging MUST NOT activate Orbit drag mode or Orbit cursor!
                var keyUpPresenter = new MeshPresenter();
                var hwndParams = new System.Windows.Interop.HwndSourceParameters("KeyUpGuardTest")
                {
                    Width = 120,
                    Height = 90,
                    WindowStyle = 0 // hidden off-screen HWND
                };
                using (var hwnd = new System.Windows.Interop.HwndSource(hwndParams))
                {
                    hwnd.RootVisual = keyUpPresenter.View;
                    keyUpPresenter.View.RaiseEvent(new System.Windows.Input.KeyEventArgs(
                        System.Windows.Input.Keyboard.PrimaryDevice,
                        hwnd,
                        0,
                        System.Windows.Input.Key.LeftShift)
                    {
                        RoutedEvent = System.Windows.UIElement.PreviewKeyUpEvent
                    });
                    Check.Equal(ViewportNavigationMode.None, keyUpPresenter.ActiveDragMode,
                        "PreviewKeyUp outside MMB drag keeps ActiveDragMode == None");
                    Check.True(keyUpPresenter.View.Cursor != SolidWorksCursors.ForMode(ViewportNavigationMode.Orbit),
                        "PreviewKeyUp outside MMB drag does NOT switch cursor to Orbit");
                    hwnd.RootVisual = null;
                }

                // Regression: 0-hollow-tube assembly presented BEFORE layout auto-fits to Ghost context bounds on SizeChanged!
                var zeroTubePresenter = new MeshPresenter();
                zeroTubePresenter.PresentAssemblyContext(contextArtifact, manifest, activeSolidIndex: null, showGhostContext: true);
                zeroTubePresenter.View.Measure(new System.Windows.Size(800, 500));
                zeroTubePresenter.View.Arrange(new System.Windows.Rect(0, 0, 800, 500));
                zeroTubePresenter.View.UpdateLayout();
                Check.True(zeroTubePresenter.CameraController.Distance > 100.0, "0-tube Ghost assembly auto-fitted camera on layout SizeChanged");
            }));

            cases.Add("Wpf.AssemblyBomOrderLengthFormatAndLoadingBadgeRegressions", () => RunSta(() =>
            {
                // 1. Decimal format regression: L={3:0.0} mm (previously {3:0.1} rendered literal '1' -> L=1461 mm!)
                var straightShort = new AssemblyItemViewItem(new AssemblySolidItemDto
                {
                    SolidIndex = 0,
                    CleanPartName = "Brace_26_7",
                    Category = "StraightTube",
                    OuterDiameterMm = 26.7,
                    WallThicknessMm = 2.0,
                    BendCount = 0,
                    DevelopedLengthMm = 146.23,
                    BomGroupId = "BOM-03",
                    BomQuantity = 1,
                    IsBomRepresentative = true
                });
                Check.Equal("Ø26.7 × 2 mm  •  Straight  •  L=146.2 mm", straightShort.SubtitleText,
                    "Straight tube subtitle formats L=146.2 mm cleanly");

                var bentLong = new AssemblyItemViewItem(new AssemblySolidItemDto
                {
                    SolidIndex = 3,
                    CleanPartName = "FrameRail",
                    Category = "BentTube",
                    OuterDiameterMm = 26.7,
                    WallThicknessMm = 2.0,
                    BendCount = 2,
                    DevelopedLengthMm = 954.97,
                    BomGroupId = "BOM-01",
                    BomQuantity = 2,
                    IsBomRepresentative = true
                });
                Check.Equal("Ø26.7 × 2 mm  •  2 Bends  •  L=955.0 mm", bentLong.SubtitleText,
                    "Bent tube subtitle rounds 954.97 to L=955.0 mm cleanly");

                // 2. BOM tab numeric display order: BOM-01, BOM-02, BOM-03, BOM-10 even when SolidIndex order is [BOM-03, BOM-10, BOM-01, BOM-02]
                var tempDir = NewTempDir(root, "wpf-bom-order");
                var asmStep = CreateDummyInput(tempDir);
                var outOfOrderFake = new AssemblyFakeSessionFactory(Path.Combine(tempDir, "sess"), outOfOrderBom: true);
                using (var vm = new TubePanelViewModel(outOfOrderFake, Path.Combine(tempDir, "out"), pollIntervalMs: 8))
                {
                    vm.SelectInputAsync(asmStep, autoPreview: true).GetAwaiter().GetResult();
                    Check.Equal(4, vm.FilteredAssemblyItems.Count, "BOM tab lists all 4 unique BOM groups");
                    Check.Equal("BOM-01", vm.FilteredAssemblyItems[0].BomGroupId, "BOM-01 appears first in BOM tab");
                    Check.Equal("BOM-02", vm.FilteredAssemblyItems[1].BomGroupId, "BOM-02 appears second in BOM tab");
                    Check.Equal("BOM-03", vm.FilteredAssemblyItems[2].BomGroupId, "BOM-03 appears third in BOM tab");
                    Check.Equal("BOM-10", vm.FilteredAssemblyItems[3].BomGroupId, "BOM-10 appears fourth in numeric BOM order (not before BOM-02)");
                }

                // 3. LoadedBadgeText shows "Loading..." (not "No File") while a selected file is still importing
                var ctrlDir = NewTempDir(root, "wpf-loading-badge");
                var ctrlInput = CreateDummyInput(ctrlDir);
                var ctrlFactory = new ControlledSessionFactory(Path.Combine(ctrlDir, "sess"));
                using (var vm = new TubePanelViewModel(ctrlFactory, Path.Combine(ctrlDir, "out"), pollIntervalMs: 10))
                {
                    Check.Equal("No File", vm.LoadedBadgeText, "LoadedBadgeText starts as 'No File' before selection");
                    var selectTask = vm.SelectInputAsync(ctrlInput, autoPreview: true);
                    ctrlFactory.FirstJobSubmitted.Task.GetAwaiter().GetResult();
                    Check.True(vm.IsBusy, "ViewModel is busy during active import");
                    Check.Equal("Loading...", vm.LoadedBadgeText, "LoadedBadgeText shows 'Loading...' instead of 'No File' while importing");
                    ctrlFactory.AllowFirstToComplete.TrySetResult(true);
                    selectTask.GetAwaiter().GetResult();
                }
            }));

            cases.Add("Wpf.SolidCoreWallAssignmentAndPostBatchStraightPreviewCache", () => RunSta(() =>
            {
                var tempDir = NewTempDir(root, "wpf-p22-solidcore");
                var singleHollowStep = CreateDummyInput(tempDir);
                var singleFake = new FakeSessionFactory(Path.Combine(tempDir, "single-sess"));

                // 1. Hollow single-part STEP MUST keep SolidCoreWallPanel Collapsed!
                using (var singleVm = new TubePanelViewModel(singleFake, Path.Combine(tempDir, "single-out"), pollIntervalMs: 8))
                {
                    var singlePanel = new TubePanel();
                    singlePanel.AttachViewModel(singleVm);
                    singlePanel.Measure(new System.Windows.Size(1440, 860));
                    singlePanel.Arrange(new System.Windows.Rect(0, 0, 1440, 860));
                    singlePanel.UpdateLayout();

                    singleVm.SelectInputAsync(singleHollowStep, autoPreview: true).GetAwaiter().GetResult();
                    singlePanel.UpdateLayout();

                    Check.True(!singleVm.ShowSolidCoreWallPanel, "Hollow single-part STEP keeps ShowSolidCoreWallPanel == false");
                    var wallBox = singlePanel.FindName("SolidCoreWallPanel") as System.Windows.FrameworkElement;
                    Check.True(wallBox != null && wallBox.Visibility == System.Windows.Visibility.Collapsed,
                        "SolidCoreWallPanel is Collapsed for hollow single-part STEP");
                }

                // 2. Assembly with ID=0 SolidBumper [3]: immediate outer-skin YBC, Wall t assignment, 5-tuple invalidation, Solid Rod mode, Reset, Worker Rollover & Post-Batch +Z Straight Preview Cache!
                var asmStep = Path.Combine(tempDir, "p22_assembly.step");
                File.WriteAllText(asmStep, "ISO-10303-21;\n/* P22 ASSEMBLY */\nEND-ISO-10303-21;\n", new UTF8Encoding(false));
                var asmFake = new AssemblyFakeSessionFactory(Path.Combine(tempDir, "asm-sess"));

                using (var vm = new TubePanelViewModel(asmFake, Path.Combine(tempDir, "asm-out"), pollIntervalMs: 8))
                {
                    var panel = new TubePanel();
                    panel.AttachViewModel(vm);
                    panel.Measure(new System.Windows.Size(1440, 860));
                    panel.Arrange(new System.Windows.Rect(0, 0, 1440, 860));
                    panel.UpdateLayout();

                    vm.SelectInputAsync(asmStep, autoPreview: true).GetAwaiter().GetResult();
                    panel.UpdateLayout();

                    var wallBox = panel.FindName("SolidCoreWallPanel") as System.Windows.FrameworkElement;
                    Check.True(vm.ShowSolidCoreWallPanel && wallBox != null && wallBox.Visibility == System.Windows.Visibility.Visible,
                        "SolidCoreWallPanel is Visible when assembly contains ID=0 solid-core parts");
                    Check.Equal("Apply All ID=0 (1)", vm.ApplyAllSolidCoreButtonText, "Apply All button displays ID=0 count");

                    // Select SolidBumper [3] in Warnings tab -> immediate outer-skin SourcePreview + YbcRows, CanPreviewDatum=true, CanUnbend=false!
                    vm.AssemblyFilterMode = AssemblyExplorerFilterMode.WarningsOnly;
                    vm.SelectAssemblySolidAsync(3).GetAwaiter().GetResult();
                    panel.UpdateLayout();

                    Check.True(vm.CanPreviewDatum && vm.CanExportYbc && !vm.CanUnbend,
                        "Unassigned ID=0 part enables PreviewDatum & ExportYbc while keeping CanUnbend == false");
                    Check.True(vm.SourcePreview != null && vm.YbcRows.Count > 0,
                        "Selecting unassigned ID=0 part immediately loads outer-skin 3D SourcePreview and YbcRows");
                    Check.True(vm.CertificationBadgeText.Contains("WARNING"), "Badge clearly flags ID=0 SOLID-CORE WARNING");
                    Check.True(vm.SelectedAssemblyItem.SubtitleText.Contains("ID=0 (Assign t)"), "Warning item subtitle prompts ID=0 (Assign t)");

                    // Out-of-range wall t = 15.0 mm on OD 26.7 mm (t/OD = 0.562 > 0.45) rejected cleanly before worker submission
                    vm.ApplyAssumedWallToSelectedAsync(15.0).GetAwaiter().GetResult();
                    Check.True(vm.HasError && vm.ErrorMessage.Contains("[0.005, 0.45]") && !vm.CanUnbend,
                        "Out-of-range Wall t rejected with clear [0.005, 0.45] validation message");

                    // Apply Wall t = 2.0 mm to selected [3] -> promotes to BentTube, switches filter to BOM, enables Unbend!
                    vm.ApplyAssumedWallToSelectedAsync(2.0).GetAwaiter().GetResult();
                    panel.UpdateLayout();

                    Check.True(!vm.HasError && vm.CanUnbend && vm.SelectedAssemblyItem.IsHollowTube && vm.SelectedAssemblyItem.HasAssumedWall,
                        "ApplyAssumedWallToSelectedAsync(2.0) promoted [3] to BentTube with HasAssumedWall == true");
                    Check.Equal(AssemblyExplorerFilterMode.BomUnique, vm.AssemblyFilterMode,
                        "Promoting ID=0 item from Warnings tab auto-switched Explorer filter to BOM");
                    Check.True(vm.SelectedAssemblyItem.SubtitleText.Contains("2* mm"),
                        "Promoted ID=0 item subtitle marks assumed wall with asterisk (2* mm): " + vm.SelectedAssemblyItem.SubtitleText);

                    // Unbend [3] with t = 2.0 mm -> CanExportStep == true; then change wall to t = 3.0 mm -> 5-tuple invalidates stale export!
                    vm.RunUnbendAsync().GetAwaiter().GetResult();
                    panel.UpdateLayout();
                    Check.True(vm.CanExportStep && vm.HasAlignedStraightPreview, "Single Unbend succeeded on promoted [3] at t = 2.0 mm");
                    int unbendSubmitsBeforeCacheTest = asmFake.UnbendExportSubmitCount;
                    Check.Equal(1, unbendSubmitsBeforeCacheTest, "Exactly 1 UnbendExport job submitted");

                    vm.ApplyAssumedWallToSelectedAsync(3.0).GetAwaiter().GetResult();
                    panel.UpdateLayout();
                    Check.True(!vm.CanExportStep && !vm.HasAlignedStraightPreview,
                        "5-tuple alignment: changing Wall t from 2.0 to 3.0 mm immediately invalidated stale t=2.0 STEP export & straight preview");

                    // Solid Rod Mode (t = 0 mm)
                    vm.SetSolidRodModeToSelectedAsync().GetAwaiter().GetResult();
                    panel.UpdateLayout();
                    Check.True(vm.CanUnbend && vm.SelectedAssemblyItem.SubtitleText.Contains("(Solid Rod)"),
                        "Solid Rod Mode (t=0) sets (Solid Rod) subtitle and keeps CanUnbend == true");

                    // Reset overrides -> restores [3] back to WarningsOnly, WarningCount == 1, CanUnbend == false!
                    vm.ResetAssumedWallOverridesAsync().GetAwaiter().GetResult();
                    panel.UpdateLayout();
                    Check.Equal(1, vm.AssemblyManifest.WarningCount, "Reset restored WarningCount == 1");
                    Check.Equal(AssemblyExplorerFilterMode.WarningsOnly, vm.AssemblyFilterMode,
                        "Resetting active ID=0 item auto-switched Explorer filter back to Warnings so item stays visible");
                    Check.True(!vm.CanUnbend && !vm.CanResetAssumedWalls, "Reset disabled CanUnbend and CanResetAssumedWalls");

                    // Apply Wall t = 2.0 mm to All ID=0 warnings + simulate cold worker session rollover on Batch Unbend!
                    vm.ApplyAssumedWallToAllWarningsAsync(2.0).GetAwaiter().GetResult();
                    panel.UpdateLayout();
                    Check.Equal(0, vm.AssemblyManifest.WarningCount, "ApplyAssumedWallToAllWarningsAsync promoted all ID=0 warnings");
                    Check.Equal(3, vm.AssemblyManifest.BomGroupCount, "Manifest now has 3 BOM groups ([0] Qty=2, [2] Qty=1, [3] Qty=1)");

                    asmFake.SimulateColdWorkerRolloverOnNextSubmit();
                    var batchDir = Path.Combine(tempDir, "p22-batch-out");
                    vm.RunBatchUnbendAsync(batchDir).GetAwaiter().GetResult();
                    panel.UpdateLayout();

                    Check.True(vm.LatestBatchResults != null && vm.LatestBatchResults.Length == 3 && Array.TrueForAll(vm.LatestBatchResults, r => r.Succeeded),
                        "BatchUnbend preserved AssumedWallOverrides across cold worker rollover and exported all 3 BOM groups");

                    // IMMEDIATELY after Batch Unbend finishes, active item [3] MUST display its cached +Z StraightPreview in Right Viewport!
                    Check.True(vm.HasAlignedStraightPreview && panel.StraightPresenter.CurrentArtifact != null,
                        "Post-Batch Cache: active item [3] immediately renders its +Z straight solid in StraightPresenter right after Batch Unbend");
                    Check.Near(130.0, panel.StraightPresenter.CurrentArtifact.BoundsMax.Z, 1e-6,
                        "StraightPresenter displays exact cached +Z mesh for active SolidIndex 3 (BoundsMax.Z == 130)");
                    Check.True(vm.CanExportStep, "Save Straight STEP button immediately active from Batch Unbend output");

                    // Switch across BOM-01 rep [0], its SE(3) twin member [1], and BOM-02 [2] -> instant 0-UnbendExport cache hits!
                    vm.SelectAssemblySolidAsync(0).GetAwaiter().GetResult();
                    panel.UpdateLayout();
                    Check.True(vm.HasAlignedStraightPreview && panel.StraightPresenter.CurrentArtifact != null,
                        "Switching to BOM-01 rep [0] immediately displays its cached +Z StraightPreview");
                    Check.Near(100.0, panel.StraightPresenter.CurrentArtifact.BoundsMax.Z, 1e-6,
                        "StraightPresenter displays cached +Z mesh for SolidIndex 0 (BoundsMax.Z == 100)");

                    vm.SelectAssemblySolidAsync(1).GetAwaiter().GetResult();
                    panel.UpdateLayout();
                    Check.True(vm.HasAlignedStraightPreview && panel.StraightPresenter.CurrentArtifact != null,
                        "Switching to BOM-01 twin member [1] (SideRail_R) hits BOM-group +Z StraightPreview cache");
                    Check.Near(100.0, panel.StraightPresenter.CurrentArtifact.BoundsMax.Z, 1e-6,
                        "Twin member [1] shares BOM-01 cached +Z mesh (BoundsMax.Z == 100)");

                    vm.SelectAssemblySolidAsync(2).GetAwaiter().GetResult();
                    panel.UpdateLayout();
                    Check.True(vm.HasAlignedStraightPreview && panel.StraightPresenter.CurrentArtifact != null,
                        "Switching to BOM-02 [2] (CrossStrut) immediately displays its cached +Z StraightPreview");
                    Check.Near(120.0, panel.StraightPresenter.CurrentArtifact.BoundsMax.Z, 1e-6,
                        "StraightPresenter displays cached +Z mesh for SolidIndex 2 (BoundsMax.Z == 120)");

                    Check.Equal(unbendSubmitsBeforeCacheTest, asmFake.UnbendExportSubmitCount,
                        "Zero extra UnbendExport worker jobs were submitted while switching across cached BOM items!");

                    // Changing StartEndId or AngularOffsetDegrees invalidates cached +Z preview until re-run at new datum
                    vm.AngularOffsetDegrees = 90.0;
                    panel.UpdateLayout();
                    Check.True(!vm.HasAlignedStraightPreview && panel.StraightPresenter.CurrentArtifact == null,
                        "Changing AngularOffsetDegrees to 90° invalidates 0°-aligned batch straight preview");
                }
            }));

            cases.Add("Wpf.ParallelStraightBomRackViewPickingCameraStabilityAndModeToggle", () => RunSta(() =>
            {
                var tempDir = NewTempDir(root, "wpf-p23-rack");
                var asmStep = Path.Combine(tempDir, "p23_rack_assembly.step");
                File.WriteAllText(asmStep, "ISO-10303-21;\n/* P23 RACK ASSEMBLY */\nEND-ISO-10303-21;\n", new UTF8Encoding(false));
                var asmFake = new AssemblyFakeSessionFactory(Path.Combine(tempDir, "asm-sess"));

                using (var vm = new TubePanelViewModel(asmFake, Path.Combine(tempDir, "asm-out"), pollIntervalMs: 8))
                {
                    var panel = new TubePanel();
                    panel.AttachViewModel(vm);
                    panel.Measure(new System.Windows.Size(1440, 860));
                    panel.Arrange(new System.Windows.Rect(0, 0, 1440, 860));
                    panel.UpdateLayout();

                    vm.SelectInputAsync(asmStep, autoPreview: true).GetAwaiter().GetResult();
                    panel.UpdateLayout();

                    var rackTogglePill = panel.FindName("StraightRackTogglePill") as System.Windows.FrameworkElement;
                    Check.True(!vm.HasBatchRackAvailable && rackTogglePill != null && rackTogglePill.Visibility == System.Windows.Visibility.Collapsed,
                        "Rack toggle HUD pill is Collapsed before Batch Unbend runs");

                    // Promote ID=0 SolidBumper [3] with Wall t = 2.0 mm -> 3 BOM groups:
                    // BOM-01 (SideRail_L [0], Qty=2), BOM-02 (SolidBumper [3], Qty=1), BOM-03 (CrossStrut [2], Qty=1)
                    vm.ApplyAssumedWallToAllWarningsAsync(2.0).GetAwaiter().GetResult();
                    panel.UpdateLayout();

                    var batchDir = Path.Combine(tempDir, "rack-batch-out");
                    vm.RunBatchUnbendAsync(batchDir).GetAwaiter().GetResult();
                    panel.UpdateLayout();

                    // 1. Auto-activation of Parallel BOM Rack right after Batch Unbend!
                    Check.True(vm.HasBatchRackAvailable && vm.IsStraightRackMode && vm.IsActiveStraightRackView,
                        "Batch Unbend automatically activates Parallel BOM Rack mode in Right Viewport");
                    Check.Equal("Rack (3)", vm.StraightRackButtonText, "Rack button reports 3 BOM groups");
                    Check.True(rackTogglePill.Visibility == System.Windows.Visibility.Visible, "Rack toggle HUD pill is Visible after Batch Unbend");
                    Check.True(panel.StraightPresenter.IsRackMode && panel.StraightPresenter.RackSlotCount == 3,
                        "StraightPresenter renders 3 parallel BOM slots");
                    Check.Equal(2, panel.StraightPresenter.RackNeighborTriangleCount,
                        "2 non-active BOM tubes merged into 1-draw-call _rackNeighborsModel (active slot [0] rendered in _contentGroup)");
                    Check.Equal(0, panel.StraightPresenter.ActiveRackSlotIndex,
                        "Initial active SideRail_L [0] (BOM-01) occupies slot 0");

                    // Verify numeric BOM order & collision-free +X spacing + floating BOM header pills
                    Check.True(panel.StraightPresenter.GetRackHeaderText(0).StartsWith("BOM-01 • SideRail_L (×2)", StringComparison.Ordinal),
                        "Slot 0 header shows BOM-01 • SideRail_L (×2)");
                    Check.True(panel.StraightPresenter.GetRackHeaderText(1).StartsWith("BOM-02 • SolidBumper (×1)", StringComparison.Ordinal),
                        "Slot 1 header shows BOM-02 • SolidBumper (×1)");
                    Check.True(panel.StraightPresenter.GetRackHeaderText(2).StartsWith("BOM-03 • CrossStrut (×1)", StringComparison.Ordinal),
                        "Slot 2 header shows BOM-03 • CrossStrut (×1)");
                    double x0 = panel.StraightPresenter.GetRackSlotCenterX(0);
                    double x1 = panel.StraightPresenter.GetRackSlotCenterX(1);
                    double x2 = panel.StraightPresenter.GetRackSlotCenterX(2);
                    Check.True(x0 < x1 - 50.0 && x1 < x2 - 50.0,
                        $"Rack slots spaced cleanly along +X without overlap (x0={x0:F1}, x1={x1:F1}, x2={x2:F1})");
                    Check.Equal(3, panel.StraightPresenter.VisibleRackHeaderCount, "All 3 floating BOM rack header pills projected on Canvas");

                    // 2. Direct LMB raycast click on neighbor tube BOM-02 (slot 1, SolidBumper SolidIndex 3) in Right Viewport!
                    var camBeforePick = panel.StraightPresenter.Camera.Position;
                    var lookBeforePick = panel.StraightPresenter.Camera.LookDirection;

                    double vpW = panel.StraightPresenter.View.ActualWidth > 1.0 ? panel.StraightPresenter.View.ActualWidth : 640.0;
                    double vpH = panel.StraightPresenter.View.ActualHeight > 1.0 ? panel.StraightPresenter.View.ActualHeight : 480.0;

                    // Triangle for slot 1 (SolidIndex 3) has vertices (-13+x1, 0, 0), (13+x1, 0, 0), (0+x1, 13, 130) -> centroid (x1, 4.33, 43.33)
                    var ptSlot1 = panel.StraightPresenter.CameraController.ProjectToScreen(new Point3D(x1, 4.3, 43.3), vpW, vpH);
                    Check.True(panel.StraightPresenter.TestLmbRaycast(ptSlot1, out string hitMarker, out int hitSeg, out int hitRackSolid) && hitRackSolid == 3,
                        "LMB raycast in Right Viewport hit neighbor tube BOM-02 (SolidIndex 3) on Parallel Rack");

                    // Trigger selection through StraightPresenter -> updates ViewModel, Left Viewport, Explorer & YBC WITHOUT jumping Right Camera!
                    panel.StraightPresenter.TriggerAssemblyTubeSelection(hitRackSolid);
                    panel.Dispatcher.Invoke(new Action(() => { }), System.Windows.Threading.DispatcherPriority.Background);
                    panel.UpdateLayout();

                    Check.Equal(3, vm.SelectedAssemblySolidIndex.GetValueOrDefault(-1), "Clicking BOM-02 on Right Rack selected SolidIndex 3 across workstation");
                    Check.Equal(1, panel.StraightPresenter.ActiveRackSlotIndex, "Active rack slot moved to slot 1 (BOM-02)");
                    Check.Near(x1, panel.StraightPresenter.ActiveContentOffsetX, 1e-6, "_contentGroup shifted to slot 1 X coordinate");
                    Check.Near(camBeforePick.X, panel.StraightPresenter.Camera.Position.X, 1e-9, "Zero-jump camera: Right Camera Position.X preserved on rack selection change");
                    Check.Near(camBeforePick.Y, panel.StraightPresenter.Camera.Position.Y, 1e-9, "Zero-jump camera: Right Camera Position.Y preserved on rack selection change");
                    Check.Near(camBeforePick.Z, panel.StraightPresenter.Camera.Position.Z, 1e-9, "Zero-jump camera: Right Camera Position.Z preserved on rack selection change");
                    Check.Near(lookBeforePick.X, panel.StraightPresenter.Camera.LookDirection.X, 1e-9, "Zero-jump camera: Right Camera LookDirection preserved");

                    // Selecting twin member [1] (SideRail_R of BOM-01) from Explorer highlights BOM-01 slot 0 on the rack with zero camera jump!
                    vm.SelectAssemblySolidAsync(1).GetAwaiter().GetResult();
                    panel.UpdateLayout();
                    Check.Equal(0, panel.StraightPresenter.ActiveRackSlotIndex, "Selecting BOM-01 twin member [1] highlights BOM-01 slot 0 on rack");
                    Check.Near(x0, panel.StraightPresenter.ActiveContentOffsetX, 1e-6, "_contentGroup shifted to slot 0 X coordinate");
                    Check.Near(camBeforePick.X, panel.StraightPresenter.Camera.Position.X, 1e-9, "Twin member selection also preserves Right Camera pose");

                    // Verify 3D segment raycast & Feed Y highlight + floating Y1 pill on the X-shifted active rack slot!
                    var ptActiveSlot0 = panel.StraightPresenter.CameraController.ProjectToScreen(new Point3D(x0, 4.3, 33.3), vpW, vpH);
                    Check.True(panel.StraightPresenter.TestLmbRaycast(ptActiveSlot0, out _, out int activeRackSeg, out _) && activeRackSeg == 0,
                        "LMB raycast on X-shifted active rack tube hits Feed Y segment 0 through TranslateTransform3D");
                    vm.ToggleYbcHighlight(vm.YbcRows[0], YbcHighlightScope.FeedOnly);
                    panel.UpdateLayout();
                    Check.True(panel.StraightPresenter.HighlightedFeedTriangleCount > 0 && panel.StraightPresenter.VisibleFeedLabelCount == 1,
                        "Feed Y highlight and floating Y1 pill render cleanly on X-shifted active rack slot");

                    // 3. Toggle HUD 'Single' <-> 'Rack (3)'
                    vm.IsStraightSingleMode = true;
                    panel.UpdateLayout();
                    Check.True(!panel.StraightPresenter.IsRackMode && panel.StraightPresenter.RackNeighborTriangleCount == 0,
                        "Switching to Single mode clears neighbor rack tubes");
                    Check.Near(0.0, panel.StraightPresenter.ActiveContentOffsetX, 1e-9, "Single mode resets ActiveContentOffsetX to 0");

                    vm.IsStraightRackMode = true;
                    panel.UpdateLayout();
                    Check.True(panel.StraightPresenter.IsRackMode && panel.StraightPresenter.RackSlotCount == 3 && panel.StraightPresenter.RackNeighborTriangleCount == 2,
                        "Switching back to Rack (3) restores all 3 parallel BOM tubes instantaneously");

                    // 4. Running single-tube Unbend switches cleanly to SingleTube mode
                    vm.RunUnbendAsync().GetAwaiter().GetResult();
                    panel.UpdateLayout();
                    Check.True(vm.IsStraightSingleMode && !panel.StraightPresenter.IsRackMode,
                        "Single-tube RunUnbendAsync switches right viewport cleanly to Single mode");

                    // 5. Datum change invalidates stale 0° rack
                    vm.IsStraightRackMode = true;
                    panel.UpdateLayout();
                    Check.True(panel.StraightPresenter.IsRackMode, "Precondition: Rack active at 0°");
                    vm.AngularOffsetDegrees = 45.0;
                    panel.UpdateLayout();
                    Check.True(!vm.HasBatchRackAvailable && !panel.StraightPresenter.IsRackMode && panel.StraightPresenter.CurrentArtifact == null,
                        "Changing AngularOffsetDegrees to 45° invalidates 0°-aligned Parallel BOM Rack");
                }
            }));

            cases.Add("Wpf.StreamlinedHmiOnDemandConvertSessionCacheTwinHighlightAndProgressiveYbc", () => RunSta(() =>
            {
                var tempDir = NewTempDir(root, "wpf-p24-hmi");
                var asmStep = Path.Combine(tempDir, "p24_hmi_assembly.step");
                File.WriteAllText(asmStep, "ISO-10303-21;\n/* P24 HMI ASSEMBLY */\nEND-ISO-10303-21;\n", new UTF8Encoding(false));
                var userOutDir = Path.Combine(tempDir, "user-export-folder");
                var asmFake = new AssemblyFakeSessionFactory(Path.Combine(tempDir, "asm-sess"));

                using (var vm = new TubePanelViewModel(asmFake, userOutDir, pollIntervalMs: 8))
                {
                    var panel = new TubePanel();
                    panel.AttachViewModel(vm);
                    panel.Measure(new System.Windows.Size(1440, 860));
                    panel.Arrange(new System.Windows.Rect(0, 0, 1440, 860));
                    panel.UpdateLayout();

                    vm.SelectInputAsync(asmStep, autoPreview: true).GetAwaiter().GetResult();
                    panel.UpdateLayout();

                    // 1. Progressive-disclosure YBC drawer starts Collapsed before any tube is converted!
                    var ybcDrawer = panel.FindName("YbcBottomDrawer") as System.Windows.FrameworkElement;
                    Check.True(!vm.ShowYbcDrawer && ybcDrawer != null && ybcDrawer.Visibility == System.Windows.Visibility.Collapsed,
                        "YBC bottom drawer stays Collapsed on initial load before conversion");
                    Check.Equal(0, vm.CachedBomGroupCount, "In-session cache starts empty (0 cached BOM groups)");

                    // 2. Left 3D Viewport highlights SE(3) BOM twin [1] (SideRail_R) when BOM-01 [0] is selected, AND allows LMB click on ID=0 rod [3]!
                    Check.Equal(1, panel.SourcePresenter.GhostBomTwinTriangleCount,
                        "BOM-01 twin member [1] rendered in highlighted _ghostBomTwinModel while [0] is active");
                    panel.SourcePresenter.SetStandardView(StandardViewKind.Top);
                    panel.UpdateLayout();
                    double srcW = panel.SourcePresenter.View.ActualWidth > 1.0 ? panel.SourcePresenter.View.ActualWidth : 640.0;
                    double srcH = panel.SourcePresenter.View.ActualHeight > 1.0 ? panel.SourcePresenter.View.ActualHeight : 480.0;
                    var ptId0Rod = panel.SourcePresenter.CameraController.ProjectToScreen(new Point3D(63.0, 3.0, 0.0), srcW, srcH);
                    Check.True(panel.SourcePresenter.TestLmbRaycast(ptId0Rod, out _, out _, out int hitId0Solid) && hitId0Solid == 3,
                        "Unassigned ID=0 solid-core rod [3] is directly LMB-clickable in Left 3D Viewport");
                    var ptNonTube = panel.SourcePresenter.CameraController.ProjectToScreen(new Point3D(83.0, 3.0, 0.0), srcW, srcH);
                    Check.True(!panel.SourcePresenter.TestLmbRaycast(ptNonTube, out _, out _, out _),
                        "NonTube mechanical context [4] still passes LMB raycast 100% through");

                    // 3. On-Demand Click-to-Convert on BOM-01 [0]: stages into session cache WITHOUT touching userOutDir, opens YBC drawer!
                    vm.SelectAndAutoConvertSolidAsync(0).GetAwaiter().GetResult();
                    panel.UpdateLayout();
                    Check.True(vm.HasAlignedStraightPreview && vm.ShowYbcDrawer && ybcDrawer.Visibility == System.Windows.Visibility.Visible,
                        "Clicking BOM-01 auto-converts +Z straight preview and slides open YBC bottom drawer");
                    Check.Equal(1, vm.CachedBomGroupCount, "CachedBomGroupCount incremented to 1 after converting BOM-01");
                    Check.True(vm.FilteredAssemblyItems[0].IsCachedInSession, "BOM-01 item marked IsCachedInSession == true");
                    Check.True(!Directory.Exists(userOutDir) || Directory.GetFiles(userOutDir).Length == 0,
                        "On-demand session convert does NOT pollute user export directory before explicit Export");

                    // 4. Seamless On-Demand Click-to-Convert on unassigned ID=0 rod [3] (auto-applies default t = 2.0 mm)!
                    vm.SelectAndAutoConvertSolidAsync(3).GetAwaiter().GetResult();
                    panel.UpdateLayout();
                    Check.True(vm.SelectedAssemblyItem != null && vm.SelectedAssemblyItem.IsHollowTube && vm.SelectedAssemblyItem.HasAssumedWall,
                        "Clicking unassigned ID=0 rod [3] seamlessly promoted it with default Wall t = 2.0 mm");
                    Check.True(vm.HasAlignedStraightPreview && vm.ShowYbcDrawer,
                        "Promoted ID=0 rod [3] auto-converted straight +Z preview and kept YBC drawer open");
                    Check.Equal(2, vm.CachedBomGroupCount, "CachedBomGroupCount incremented to 2");

                    // 5. Clicking BOM-01 [0] again -> 100% 0-worker-submit RAM session cache hit!
                    int submitsBeforeCacheHit = asmFake.TotalSubmitCount;
                    vm.SelectAndAutoConvertSolidAsync(0).GetAwaiter().GetResult();
                    panel.UpdateLayout();
                    Check.Equal(submitsBeforeCacheHit, asmFake.TotalSubmitCount,
                        "Re-selecting cached BOM-01 [0] served SourcePreview + StraightPreview + YBC in 0 worker submissions!");
                    Check.True(vm.HasAlignedStraightPreview && vm.ShowYbcDrawer && vm.SelectedAssemblySolidIndex == 0,
                        "Cached BOM-01 [0] restored aligned +Z preview and YBC drawer immediately");

                    // 6. Inline YBC header datum switch ('End B') auto-converts at End B, and switching back to 'End A' hits session cache!
                    vm.SetDatumAndAutoConvertAsync("B", 0.0).GetAwaiter().GetResult();
                    panel.UpdateLayout();
                    Check.True(vm.StartEndId == "B" && vm.HasAlignedStraightPreview && vm.ShowYbcDrawer,
                        "SetDatumAndAutoConvertAsync('B', 0) seamlessly updated +Z preview & YBC drawer for End B");
                    int submitsBeforeEndACacheHit = asmFake.TotalSubmitCount;
                    vm.SetDatumAndAutoConvertAsync("A", 0.0).GetAwaiter().GetResult();
                    panel.UpdateLayout();
                    Check.Equal(submitsBeforeEndACacheHit, asmFake.TotalSubmitCount,
                        "Switching datum back to End A hit session cache with 0 worker submissions!");

                    // 7. DeselectAssemblySelection ('View Full Frame') hides YBC drawer and clears active tube focus
                    vm.DeselectAssemblySelection();
                    panel.UpdateLayout();
                    Check.True(!vm.SelectedAssemblySolidIndex.HasValue && !vm.ShowYbcDrawer && ybcDrawer.Visibility == System.Windows.Visibility.Collapsed,
                        "DeselectAssemblySelection collapses YBC drawer and returns Left Viewport to full-frame overview");

                    // 8. ResetSessionCache + ResetAssumedWallOverridesAsync -> ConvertAllAndCacheAsync promotes ID=0 & caches all 3 BOM groups in one shot!
                    vm.ResetSessionCache();
                    vm.ResetAssumedWallOverridesAsync().GetAwaiter().GetResult();
                    Check.Equal(0, vm.CachedBomGroupCount, "ResetSessionCache cleared session cache");
                    Check.Equal(1, vm.AssemblyManifest.WarningCount, "Precondition: [3] is back to unassigned ID=0 warning");

                    vm.ConvertAllAndCacheAsync().GetAwaiter().GetResult();
                    panel.UpdateLayout();
                    Check.Equal(0, vm.AssemblyManifest.WarningCount, "ConvertAllAndCacheAsync auto-applied default Wall t to unassigned ID=0 rod");
                    Check.Equal(3, vm.CachedBomGroupCount, "ConvertAllAndCacheAsync cached all 3/3 BOM groups in session");
                    Check.True(vm.IsStraightRackMode && panel.StraightPresenter.IsRackMode && panel.StraightPresenter.RackSlotCount == 3,
                        "ConvertAllAndCacheAsync automatically opens 3-group Parallel +Z BOM Rack");
                    Check.True(vm.ShowYbcDrawer && ybcDrawer.Visibility == System.Windows.Visibility.Visible,
                        "ConvertAllAndCacheAsync opens YBC drawer");
                    Check.True(!Directory.Exists(userOutDir) || Directory.GetFiles(userOutDir).Length == 0,
                        "ConvertAllAndCacheAsync staged into session cache without writing to userOutDir");

                    // 9. Instant ExportAssemblyPackageAsync copies verified cached session deliverables with ZERO extra worker jobs!
                    int submitsBeforeExport = asmFake.TotalSubmitCount;
                    string summaryCsv = vm.ExportAssemblyPackageAsync(userOutDir).GetAwaiter().GetResult();
                    Check.Equal(submitsBeforeExport, asmFake.TotalSubmitCount,
                        "ExportAssemblyPackageAsync exported all 3 cached BOM groups in 0 worker submissions!");
                    Check.True(!string.IsNullOrEmpty(summaryCsv) && File.Exists(summaryCsv), "Assembly_CutList_BOM.csv exported to userOutDir");
                    Check.True(Directory.GetFiles(userOutDir, "*.step").Length == 3, "All 3 straight STEP files exported to userOutDir");

                    // 10. Staggered compact rack tags for >= 5 BOM groups prevent horizontal text collision in Front view!
                    var denseRack = new List<StraightRackItem>();
                    for (int s = 0; s < 6; s++)
                    {
                        denseRack.Add(new StraightRackItem
                        {
                            RepresentativeSolidIndex = s,
                            BomGroupId = "BOM-0" + (s + 1),
                            CleanPartName = "LongPartName_" + (s + 1),
                            Quantity = (s % 2) + 1,
                            HeaderText = string.Format("BOM-0{0} • LongPartName_{0} (×{1})", s + 1, (s % 2) + 1),
                            Artifact = SamplePreview(Guid.NewGuid().ToString("N"), new string('a', 64), "Straight")
                        });
                    }
                    panel.StraightPresenter.PresentStraightRack(denseRack, activeRepresentativeSolidIndex: 2);
                    panel.StraightPresenter.SetStandardView(StandardViewKind.Front);
                    panel.UpdateLayout();
                    Check.Equal(6, panel.StraightPresenter.VisibleRackHeaderCount, "All 6 rack header pills rendered");
                    double ySlot0 = panel.StraightPresenter.GetRackHeaderCanvasTop(0);
                    double ySlot1 = panel.StraightPresenter.GetRackHeaderCanvasTop(1);
                    Check.True(Math.Abs(ySlot0 - ySlot1) >= 12.0,
                        $"Dense rack (>=5 slots) staggers adjacent header pills vertically (y0={ySlot0:F1}, y1={ySlot1:F1})");
                }
            }));

            cases.Add("Wpf.SourceAssemblyCameraPreservedAcrossPartClicksPromotionsAndFullFrame", () => RunSta(() =>
            {
                var tempDir = NewTempDir(root, "wpf-p24-camlock");
                var asmStep = Path.Combine(tempDir, "p24_camlock_assembly.step");
                File.WriteAllText(asmStep, "ISO-10303-21;\n/* CAMLOCK ASSEMBLY */\nEND-ISO-10303-21;\n", new UTF8Encoding(false));
                var asmFake = new AssemblyFakeSessionFactory(Path.Combine(tempDir, "asm-sess"));

                using (var vm = new TubePanelViewModel(asmFake, Path.Combine(tempDir, "out"), pollIntervalMs: 8))
                {
                    var panel = new TubePanel();
                    panel.AttachViewModel(vm);
                    panel.Measure(new System.Windows.Size(1440, 860));
                    panel.Arrange(new System.Windows.Rect(0, 0, 1440, 860));
                    panel.UpdateLayout();

                    vm.SelectInputAsync(asmStep, autoPreview: true).GetAwaiter().GetResult();
                    panel.UpdateLayout();

                    // 1. Initial load of an Assembly MUST frame the full Assembly envelope (center X ~ 45), NOT zoom into single tube [0] (center X = 5)!
                    Check.True(panel.SourcePresenter.CameraController.Target.X > 30.0,
                        $"Initial assembly load frames full assembly bounds (Target.X={panel.SourcePresenter.CameraController.Target.X:F2}, expected ~45)");

                    // 2. User actively sets a custom camera orbit & zoom in Left Viewport
                    panel.SourcePresenter.SetOrbitDegrees(42.0, -19.0);
                    panel.UpdateLayout();
                    var lockedPos = panel.SourcePresenter.Camera.Position;
                    var lockedLook = panel.SourcePresenter.Camera.LookDirection;
                    var lockedUp = panel.SourcePresenter.Camera.UpDirection;
                    double lockedViewportHeight = panel.SourcePresenter.View.ActualHeight;

                    void AssertLeftCameraUnchanged(string stepName)
                    {
                        Check.Near(lockedPos.X, panel.SourcePresenter.Camera.Position.X, 1e-9, stepName + ": Camera.Position.X preserved");
                        Check.Near(lockedPos.Y, panel.SourcePresenter.Camera.Position.Y, 1e-9, stepName + ": Camera.Position.Y preserved");
                        Check.Near(lockedPos.Z, panel.SourcePresenter.Camera.Position.Z, 1e-9, stepName + ": Camera.Position.Z preserved");
                        Check.Near(lockedLook.X, panel.SourcePresenter.Camera.LookDirection.X, 1e-9, stepName + ": Camera.LookDirection.X preserved");
                        Check.Near(lockedLook.Y, panel.SourcePresenter.Camera.LookDirection.Y, 1e-9, stepName + ": Camera.LookDirection.Y preserved");
                        Check.Near(lockedLook.Z, panel.SourcePresenter.Camera.LookDirection.Z, 1e-9, stepName + ": Camera.LookDirection.Z preserved");
                        Check.Near(lockedUp.X, panel.SourcePresenter.Camera.UpDirection.X, 1e-9, stepName + ": Camera.UpDirection.X preserved");
                        Check.Near(lockedViewportHeight, panel.SourcePresenter.View.ActualHeight, 1e-6, stepName + ": Viewport pixel height unchanged (zero layout jump)");
                    }

                    // Full Frame overview -> Click Tube [0] (opens YBC!) -> Click ID=0 Rod [3] (rebuilds context mesh!) -> Click Tube [2] -> 3D pick Twin [1] -> Datum B@90 -> Convert All
                    vm.DeselectAssemblySelection();
                    panel.UpdateLayout();
                    AssertLeftCameraUnchanged("DeselectAssemblySelection (Full Frame)");

                    vm.SelectAndAutoConvertSolidAsync(0).GetAwaiter().GetResult();
                    panel.UpdateLayout();
                    AssertLeftCameraUnchanged("First click-to-convert on Tube [0] (YBC appears)");

                    vm.SelectAndAutoConvertSolidAsync(3).GetAwaiter().GetResult();
                    panel.UpdateLayout();
                    AssertLeftCameraUnchanged("Click unassigned ID=0 Rod [3] (context mesh refreshed)");

                    vm.SelectAndAutoConvertSolidAsync(2).GetAwaiter().GetResult();
                    panel.UpdateLayout();
                    AssertLeftCameraUnchanged("Switch to Straight Tube [2]");

                    panel.SourcePresenter.TriggerAssemblyTubeSelection(1);
                    panel.Dispatcher.Invoke(new Action(() => { }), System.Windows.Threading.DispatcherPriority.Background);
                    panel.UpdateLayout();
                    AssertLeftCameraUnchanged("3D click on Twin Tube [1]");

                    vm.SetDatumAndAutoConvertAsync("B", 90.0).GetAwaiter().GetResult();
                    panel.UpdateLayout();
                    AssertLeftCameraUnchanged("Switch datum to End B @ 90°");

                    vm.ConvertAllAndCacheAsync().GetAwaiter().GetResult();
                    panel.UpdateLayout();
                    AssertLeftCameraUnchanged("ConvertAllAndCacheAsync");

                    // 3. Explicit user camera command (SetStandardView Front) MUST still move camera as requested!
                    panel.SourcePresenter.SetStandardView(StandardViewKind.Front);
                    panel.UpdateLayout();
                    Check.True(Math.Abs(panel.SourcePresenter.Camera.LookDirection.X - lockedLook.X) > 0.1,
                        "Explicit user camera command (Front view) updates camera normally");
                }
            }));
        }

        private static System.Windows.Controls.DataGridCell FindDataGridCell(System.Windows.Controls.DataGridRow row, int displayIndex)
        {
            if (row == null) return null;
            var stack = new Stack<System.Windows.DependencyObject>();
            stack.Push(row);
            while (stack.Count > 0)
            {
                var cur = stack.Pop();
                if (cur is System.Windows.Controls.DataGridCell cell && cell.Column != null && cell.Column.DisplayIndex == displayIndex)
                    return cell;
                int count = System.Windows.Media.VisualTreeHelper.GetChildrenCount(cur);
                for (int i = 0; i < count; i++)
                    stack.Push(System.Windows.Media.VisualTreeHelper.GetChild(cur, i));
            }
            return null;
        }

        private static void AssertRightHandedOrthonormal(ViewportCameraController ctrl)
        {
            var f = ctrl.Forward;
            var u = ctrl.Up;
            var r = ctrl.Right;
            Check.Near(1.0, f.Length, 1e-6, "Forward is unit length");
            Check.Near(1.0, u.Length, 1e-6, "Up is unit length");
            Check.Near(1.0, r.Length, 1e-6, "Right is unit length");
            Check.Near(0.0, Vector3D.DotProduct(f, u), 1e-6, "Forward orthogonal to Up");
            var back = -f;
            double det = Vector3D.DotProduct(Vector3D.CrossProduct(r, u), back);
            Check.Near(1.0, det, 1e-6, "Camera basis det([Right, Up, -Forward]) == +1");
        }

        private static void RunAsync(Func<Task> test) => test().GetAwaiter().GetResult();

        private static void RunSta(Action action)
        {
            Exception caught = null;
            var thread = new Thread(() =>
            {
                try { action(); }
                catch (Exception ex) { caught = ex; }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();
            if (caught != null)
                throw new InvalidOperationException("STA WPF check failed: " + caught.Message, caught);
        }

        private static string NewTempDir(string root, string prefix)
        {
            var path = Path.Combine(root, "debug_output", "wpf-checks", prefix + "-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(path);
            return path;
        }

        private static string CreateDummyInput(string dir)
        {
            var path = Path.Combine(dir, "input_sample.step");
            File.WriteAllText(path, "ISO-10303-21;\nEND-ISO-10303-21;\n", new UTF8Encoding(false));
            return path;
        }

        internal static string Sha256Hex(string path)
        {
            using (var sha = SHA256.Create())
            using (var stream = File.OpenRead(path))
                return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
        }

        private sealed class FakeSessionFactory : ITubeSessionFactory, ITubeJobClient
        {
            private readonly Dictionary<string, JobResult> _results = new Dictionary<string, JobResult>();
            public string SessionDirectory { get; }
            public int WorkerProcessId => 0;
            public WorkerCapabilities Capabilities { get; } = new WorkerCapabilities
            {
                ProtocolMajor = 1,
                AssemblyDiagnosticAvailable = true,
                PreviewDatumAvailable = true,
                UnbendExportAvailable = true
            };

            public FakeSessionFactory(string sessionDir)
            {
                SessionDirectory = sessionDir;
                Directory.CreateDirectory(sessionDir);
            }

            public Task<ITubeJobClient> StartClientAsync(CancellationToken cancellation = default) => Task.FromResult<ITubeJobClient>(this);

            public Task<JobStatus> SubmitAsync(JobRequest request, CancellationToken cancellation = default)
            {
                request.Validate();
                var jobId = Guid.NewGuid().ToString("N");
                var jobDir = Path.Combine(SessionDirectory, jobId);
                Directory.CreateDirectory(jobDir);
                Directory.CreateDirectory(request.OutputDirectory);

                var preview = SamplePreview(jobId, request.InputSha256, "Straight");
                var previewJson = PreviewArtifactLoader.Serialize(preview);
                var previewPath = Path.Combine(jobDir, "preview-straight.json");
                File.WriteAllText(previewPath, previewJson, new UTF8Encoding(false));
                var previewSha = Sha256Hex(previewPath);

                var sourcePreview = SamplePreview(jobId, request.InputSha256, "Source");
                var sourcePath = Path.Combine(jobDir, "preview-source.json");
                File.WriteAllText(sourcePath, PreviewArtifactLoader.Serialize(sourcePreview), new UTF8Encoding(false));
                var sourceSha = Sha256Hex(sourcePath);

                string outStep = null, outSha = null;
                bool exported = request.ProcessingMode == "UnbendExport";
                if (exported)
                {
                    outStep = Path.Combine(request.OutputDirectory, "out_" + jobId.Substring(0, 8) + ".step");
                    File.WriteAllText(outStep, "ISO-10303-21;\n/* STRAIGHT OUTPUT */\nEND-ISO-10303-21;\n", new UTF8Encoding(false));
                    outSha = Sha256Hex(outStep);
                }

                _results[jobId] = new JobResult
                {
                    JobId = jobId,
                    InputSha256 = request.InputSha256,
                    State = JobState.Unverified,
                    InspectionCompleted = true,
                    AssemblyCompleted = exported,
                    StepExportCompleted = exported,
                    CertificationStatus = "ProxyBudgetWithinTarget_UnverifiedFullP11",
                    ComposedErrorUpperBoundMm = 0.047032,
                    AdoptedFaceCount = 39,
                    TotalEvaluatedFaceCount = 43,
                    OutputStepPath = outStep,
                    OutputStepSha256 = outSha,
                    SourcePreviewPath = sourcePath,
                    SourcePreviewSha256 = sourceSha,
                    StraightPreviewPath = exported ? previewPath : null,
                    StraightPreviewSha256 = exported ? previewSha : null,
                    Datum = new DatumSummaryDto
                    {
                        StartEndId = request.StartEndId,
                        AngularOffsetDegrees = request.AngularOffsetDegrees,
                        OuterDiameterMm = 34,
                        InnerDiameterMm = 32,
                        DevelopedLengthMm = 1474.63
                    },
                    CarrierSegments = new[]
                    {
                        new CarrierSegmentSummary { PositionIndex = 1, SourceSegmentIndex = 0, Kind = "Line", LengthMm = 200, StartStationMm = 0, EndStationMm = 200 }
                    },
                    ErrorBudgetStages = new[]
                    {
                        new ErrorBudgetStageDto { StageId = "raw-step-transfer", UpperBoundMm = 0.001023, Status = "Verified" },
                        new ErrorBudgetStageDto { StageId = "normalization-material", UpperBoundMm = 0.039987, Status = "Verified" },
                        new ErrorBudgetStageDto { StageId = "source-carrier-datum", UpperBoundMm = 0.0, Status = "Verified" },
                        new ErrorBudgetStageDto { StageId = "unbend-assembly-material", UpperBoundMm = 0.005, Status = "Verified" },
                        new ErrorBudgetStageDto { StageId = "p12-step-transfer", UpperBoundMm = 0.001023, Status = "Verified" }
                    }
                };

                return Task.FromResult(new JobStatus { JobId = jobId, InputSha256 = request.InputSha256, State = JobState.Unverified });
            }

            public Task<JobStatus> GetStatusAsync(string jobId, CancellationToken cancellation = default)
            {
                var r = _results[jobId];
                return Task.FromResult(new JobStatus { JobId = jobId, InputSha256 = r.InputSha256, State = r.State });
            }

            public Task<JobStatus> CancelAsync(string jobId, CancellationToken cancellation = default)
            {
                var r = _results[jobId];
                r.State = JobState.Cancelled;
                return Task.FromResult(new JobStatus { JobId = jobId, InputSha256 = r.InputSha256, State = JobState.Cancelled });
            }

            public Task<JobResult> GetResultAsync(string jobId, CancellationToken cancellation = default) => Task.FromResult(_results[jobId]);

            public void Dispose() { }
        }

        private sealed class ControlledSessionFactory : ITubeSessionFactory, ITubeJobClient
        {
            private readonly object _lock = new object();
            private readonly Dictionary<string, JobRequest> _requests = new Dictionary<string, JobRequest>();
            private readonly HashSet<string> _cancelled = new HashSet<string>();
            private string _firstId;
            private string _secondId;

            public string SessionDirectory { get; }
            public int WorkerProcessId => 0;
            public WorkerCapabilities Capabilities { get; } = new WorkerCapabilities { ProtocolMajor = 1, PreviewDatumAvailable = true, UnbendExportAvailable = true };
            public TaskCompletionSource<bool> FirstJobSubmitted { get; } = new TaskCompletionSource<bool>();
            public TaskCompletionSource<bool> SecondJobSubmitted { get; } = new TaskCompletionSource<bool>();
            public TaskCompletionSource<bool> AllowFirstToComplete { get; } = new TaskCompletionSource<bool>();
            public TaskCompletionSource<bool> AllowSecondToComplete { get; } = new TaskCompletionSource<bool>();

            public ControlledSessionFactory(string sessionDir)
            {
                SessionDirectory = sessionDir;
                Directory.CreateDirectory(sessionDir);
            }

            public Task<ITubeJobClient> StartClientAsync(CancellationToken cancellation = default) => Task.FromResult<ITubeJobClient>(this);

            public Task<JobStatus> SubmitAsync(JobRequest request, CancellationToken cancellation = default)
            {
                var id = Guid.NewGuid().ToString("N");
                lock (_lock)
                {
                    _requests[id] = request;
                    if (_firstId == null) { _firstId = id; FirstJobSubmitted.TrySetResult(true); }
                    else if (_secondId == null) { _secondId = id; SecondJobSubmitted.TrySetResult(true); }
                }
                return Task.FromResult(new JobStatus { JobId = id, InputSha256 = request.InputSha256, State = JobState.Processing });
            }

            public Task<JobStatus> GetStatusAsync(string jobId, CancellationToken cancellation = default)
            {
                JobRequest req;
                bool isCancelled;
                bool ready;
                lock (_lock)
                {
                    req = _requests[jobId];
                    isCancelled = _cancelled.Contains(jobId);
                    ready = (jobId == _firstId && AllowFirstToComplete.Task.IsCompleted) ||
                            (jobId == _secondId && AllowSecondToComplete.Task.IsCompleted);
                }
                if (isCancelled)
                    return Task.FromResult(new JobStatus { JobId = jobId, InputSha256 = req.InputSha256, State = JobState.Cancelled });
                return Task.FromResult(new JobStatus { JobId = jobId, InputSha256 = req.InputSha256, State = ready ? JobState.Unverified : JobState.Processing });
            }

            public Task<JobStatus> CancelAsync(string jobId, CancellationToken cancellation = default)
            {
                JobRequest req;
                lock (_lock) { _cancelled.Add(jobId); req = _requests[jobId]; }
                return Task.FromResult(new JobStatus { JobId = jobId, InputSha256 = req.InputSha256, State = JobState.Cancelled });
            }

            public Task<JobResult> GetResultAsync(string jobId, CancellationToken cancellation = default)
            {
                JobRequest req;
                bool isCancelled;
                lock (_lock) { req = _requests[jobId]; isCancelled = _cancelled.Contains(jobId); }
                if (isCancelled)
                    return Task.FromResult(new JobResult { JobId = jobId, InputSha256 = req.InputSha256, State = JobState.Cancelled });

                Directory.CreateDirectory(req.OutputDirectory);
                var outStep = Path.Combine(req.OutputDirectory, "out_" + jobId.Substring(0, 8) + ".step");
                File.WriteAllText(outStep, "STEP-" + req.StartEndId, new UTF8Encoding(false));
                return Task.FromResult(new JobResult
                {
                    JobId = jobId,
                    InputSha256 = req.InputSha256,
                    State = JobState.Unverified,
                    InspectionCompleted = true,
                    AssemblyCompleted = true,
                    StepExportCompleted = true,
                    CertificationStatus = "ProxyBudgetWithinTarget_UnverifiedFullP11",
                    ComposedErrorUpperBoundMm = 0.01,
                    OutputStepPath = outStep,
                    OutputStepSha256 = Sha256Hex(outStep),
                    Datum = new DatumSummaryDto { StartEndId = req.StartEndId, AngularOffsetDegrees = req.AngularOffsetDegrees, OuterDiameterMm = 34, InnerDiameterMm = 32, DevelopedLengthMm = 200 }
                });
            }

            public void Dispose() { }
        }

        private sealed class SegmentedFakeSessionFactory : ITubeSessionFactory, ITubeJobClient
        {
            private readonly Dictionary<string, JobResult> _results = new Dictionary<string, JobResult>();
            public string SessionDirectory { get; }
            public int WorkerProcessId => 0;
            public WorkerCapabilities Capabilities { get; } = new WorkerCapabilities
            {
                ProtocolMajor = 1,
                AssemblyDiagnosticAvailable = true,
                PreviewDatumAvailable = true,
                UnbendExportAvailable = true
            };

            public SegmentedFakeSessionFactory(string sessionDir)
            {
                SessionDirectory = sessionDir;
                Directory.CreateDirectory(sessionDir);
            }

            public Task<ITubeJobClient> StartClientAsync(CancellationToken cancellation = default) => Task.FromResult<ITubeJobClient>(this);

            public Task<JobStatus> SubmitAsync(JobRequest request, CancellationToken cancellation = default)
            {
                request.Validate();
                var jobId = Guid.NewGuid().ToString("N");
                var jobDir = Path.Combine(SessionDirectory, jobId);
                Directory.CreateDirectory(jobDir);
                Directory.CreateDirectory(request.OutputDirectory);

                var sourceArtifact = new PreviewArtifact
                {
                    SchemaVersion = 1,
                    JobId = jobId,
                    InputSha256 = request.InputSha256,
                    CoordinateSpace = "Source",
                    Units = "mm",
                    IsApproximation = true,
                    LinearDeflectionMm = 0.1,
                    Positions = new double[]
                    {
                        20, -5, 0,   40, 5, 0,    30, 0, 5,
                        165, 25, 0,  175, 35, 0,  170, 30, 5,
                        200, 140, -5, 200, 160, 5, 205, 150, 0
                    },
                    Normals = new double[]
                    {
                        0, 0, 1,  0, 0, 1,  0, 0, 1,
                        0, 0, 1,  0, 0, 1,  0, 0, 1,
                        1, 0, 0,  1, 0, 0,  1, 0, 0
                    },
                    TriangleIndices = new int[] { 0, 1, 2, 3, 4, 5, 6, 7, 8 },
                    TriangleSegmentIndices = new int[] { 0, 1, 2 },
                    BoundsMin = new PreviewVec3 { X = 0, Y = -10, Z = -10 },
                    BoundsMax = new PreviewVec3 { X = 210, Y = 200, Z = 10 },
                    Centerline = new[]
                    {
                        new PreviewPolyline { Kind = "CenterlineLine", SegmentIndex = 0, Points = new double[] { 0, 0, 0, 100, 0, 0 } },
                        new PreviewPolyline { Kind = "CenterlineArc",  SegmentIndex = 1, Points = new double[] { 100, 0, 0, 170.7107, 29.2893, 0, 200, 100, 0 } },
                        new PreviewPolyline { Kind = "CenterlineLine", SegmentIndex = 2, Points = new double[] { 200, 100, 0, 200, 200, 0 } }
                    }
                };

                var straightArtifact = new PreviewArtifact
                {
                    SchemaVersion = 1,
                    JobId = jobId,
                    InputSha256 = request.InputSha256,
                    CoordinateSpace = "Straight",
                    Units = "mm",
                    IsApproximation = true,
                    LinearDeflectionMm = 0.1,
                    Positions = new double[] { -17, 0, 0, 17, 0, 0, 0, 17, 357.08 },
                    Normals = new double[] { 0, 1, 0, 0, 1, 0, 0, 1, 0 },
                    TriangleIndices = new int[] { 0, 1, 2 },
                    BoundsMin = new PreviewVec3 { X = -17, Y = -17, Z = 0 },
                    BoundsMax = new PreviewVec3 { X = 17, Y = 17, Z = 357.08 },
                    Centerline = new[]
                    {
                        new PreviewPolyline { Kind = "CenterlineLine", SegmentIndex = 0, Points = new double[] { 0, 0, 0, 0, 0, 100 } },
                        new PreviewPolyline { Kind = "CenterlineArc",  SegmentIndex = 1, Points = new double[] { 0, 0, 100, 0, 0, 178.54, 0, 0, 257.08 } },
                        new PreviewPolyline { Kind = "CenterlineLine", SegmentIndex = 2, Points = new double[] { 0, 0, 257.08, 0, 0, 357.08 } }
                    }
                };

                var sourcePath = Path.Combine(jobDir, "preview-source.json");
                File.WriteAllText(sourcePath, PreviewArtifactLoader.Serialize(sourceArtifact), new UTF8Encoding(false));
                var sourceSha = Sha256Hex(sourcePath);

                var straightPath = Path.Combine(jobDir, "preview-straight.json");
                File.WriteAllText(straightPath, PreviewArtifactLoader.Serialize(straightArtifact), new UTF8Encoding(false));
                var straightSha = Sha256Hex(straightPath);

                var outStep = Path.Combine(request.OutputDirectory, "out_" + jobId.Substring(0, 8) + ".step");
                File.WriteAllText(outStep, "ISO-10303-21;\n/* STRAIGHT */\nEND-ISO-10303-21;\n", new UTF8Encoding(false));

                _results[jobId] = new JobResult
                {
                    JobId = jobId,
                    InputSha256 = request.InputSha256,
                    State = JobState.Unverified,
                    InspectionCompleted = true,
                    AssemblyCompleted = true,
                    StepExportCompleted = true,
                    CertificationStatus = "FastMode_HomotopyAuditSkipped_Unverified",
                    OutputStepPath = outStep,
                    OutputStepSha256 = Sha256Hex(outStep),
                    SourcePreviewPath = sourcePath,
                    SourcePreviewSha256 = sourceSha,
                    StraightPreviewPath = straightPath,
                    StraightPreviewSha256 = straightSha,
                    Datum = new DatumSummaryDto
                    {
                        StartEndId = request.StartEndId,
                        AngularOffsetDegrees = request.AngularOffsetDegrees,
                        OuterDiameterMm = 34,
                        InnerDiameterMm = 32,
                        DevelopedLengthMm = 357.08
                    },
                    YbcRows = new[]
                    {
                        new YbcRowDto
                        {
                            StepNumber = 1,
                            StepLabel = "Bend 1",
                            IsTerminalStraight = false,
                            Y = 100.0,
                            B = 90.0,
                            C = 0.0,
                            Larc = 157.08,
                            ClrMm = 100.0,
                            StartStationMm = 0.0,
                            EndStationMm = 257.08,
                            LineSegmentPositionIndex = 0,
                            ArcSegmentPositionIndex = 1,
                            Notes = "Straight Y1 + Bend 1"
                        },
                        new YbcRowDto
                        {
                            StepNumber = 2,
                            StepLabel = "2 (End)",
                            IsTerminalStraight = true,
                            Y = 100.0,
                            B = 0.0,
                            C = 0.0,
                            Larc = 0.0,
                            ClrMm = 100.0,
                            StartStationMm = 257.08,
                            EndStationMm = 357.08,
                            LineSegmentPositionIndex = 2,
                            ArcSegmentPositionIndex = -1,
                            Notes = "Final Straight Y2"
                        }
                    }
                };

                return Task.FromResult(new JobStatus { JobId = jobId, InputSha256 = request.InputSha256, State = JobState.Unverified });
            }

            public Task<JobStatus> GetStatusAsync(string jobId, CancellationToken cancellation = default)
            {
                var r = _results[jobId];
                return Task.FromResult(new JobStatus { JobId = jobId, InputSha256 = r.InputSha256, State = r.State });
            }

            public Task<JobStatus> CancelAsync(string jobId, CancellationToken cancellation = default)
            {
                var r = _results[jobId];
                r.State = JobState.Cancelled;
                return Task.FromResult(new JobStatus { JobId = jobId, InputSha256 = r.InputSha256, State = JobState.Cancelled });
            }

            public Task<JobResult> GetResultAsync(string jobId, CancellationToken cancellation = default) => Task.FromResult(_results[jobId]);

            public void Dispose() { }
        }

        private static PreviewArtifact SamplePreview(string jobId, string sha, string space) => new PreviewArtifact
        {
            SchemaVersion = 1,
            JobId = jobId,
            InputSha256 = sha,
            CoordinateSpace = space,
            Units = "mm",
            IsApproximation = true,
            LinearDeflectionMm = 0.1,
            Positions = new double[] { 0, 0, 0, 10, 0, 0, 0, 10, 0 },
            Normals = new double[] { 0, 0, 1, 0, 0, 1, 0, 0, 1 },
            TriangleIndices = new int[] { 0, 1, 2 },
            BoundsMin = new PreviewVec3 { X = 0, Y = 0, Z = 0 },
            BoundsMax = new PreviewVec3 { X = 10, Y = 10, Z = 0 }
        };

        private sealed class AssemblyFakeSessionFactory : ITubeSessionFactory, ITubeJobClient
        {
            private readonly Dictionary<string, JobResult> _results = new Dictionary<string, JobResult>();
            private AssemblyManifestDto _manifest;
            private readonly bool _outOfOrderBom;
            private bool _failNextWithSessionLimit;
            public int TotalSubmitCount { get; private set; }
            public int UnbendExportSubmitCount { get; private set; }
            public int BatchUnbendSubmitCount { get; private set; }
            public string SessionDirectory { get; }
            public int WorkerProcessId => 0;
            public WorkerCapabilities Capabilities { get; } = new WorkerCapabilities
            {
                ProtocolMajor = 1,
                AssemblyDiagnosticAvailable = true,
                PreviewDatumAvailable = true,
                UnbendExportAvailable = true,
                InspectAssemblyAvailable = true,
                BatchUnbendAvailable = true
            };

            public AssemblyFakeSessionFactory(string sessionDir, bool outOfOrderBom = false)
            {
                SessionDirectory = sessionDir;
                _outOfOrderBom = outOfOrderBom;
                Directory.CreateDirectory(sessionDir);
                _manifest = outOfOrderBom ? BuildOutOfOrderBomManifest() : BuildColdManifest();
            }

            private static AssemblyManifestDto BuildOutOfOrderBomManifest() => new AssemblyManifestDto
            {
                Schema = "AUTOMOTIVE_DESIGN",
                NormalizedProtocol = "AP214",
                SourceLengthUnitToMm = 1.0,
                IsHierarchicalAssembly = false,
                TotalSolidCount = 4,
                BentTubeCount = 2,
                StraightTubeCount = 2,
                HollowTubeCount = 4,
                WarningCount = 0,
                NonTubeCount = 0,
                BomGroupCount = 4,
                DefaultSelectedSolidIndex = 2,
                Items = new[]
                {
                    new AssemblySolidItemDto { SolidIndex = 0, ManifoldSolidEntityId = 201, CleanPartName = "Brace_Short", Category = "StraightTube", FaceCount = 6, OuterDiameterMm = 26.7, InnerDiameterMm = 22.7, WallThicknessMm = 2.0, BendCount = 0, DevelopedLengthMm = 146.2, BomGroupId = "BOM-03", BomQuantity = 1, IsBomRepresentative = true },
                    new AssemblySolidItemDto { SolidIndex = 1, ManifoldSolidEntityId = 202, CleanPartName = "Swingarm_Tube", Category = "StraightTube", FaceCount = 6, OuterDiameterMm = 26.7, InnerDiameterMm = 22.7, WallThicknessMm = 2.0, BendCount = 0, DevelopedLengthMm = 210.5, BomGroupId = "BOM-10", BomQuantity = 4, IsBomRepresentative = true },
                    new AssemblySolidItemDto { SolidIndex = 2, ManifoldSolidEntityId = 203, CleanPartName = "MainFrame_L", Category = "BentTube", FaceCount = 16, OuterDiameterMm = 26.7, InnerDiameterMm = 22.7, WallThicknessMm = 2.0, BendCount = 2, DevelopedLengthMm = 955.0, BomGroupId = "BOM-01", BomQuantity = 2, IsBomRepresentative = true },
                    new AssemblySolidItemDto { SolidIndex = 3, ManifoldSolidEntityId = 204, CleanPartName = "SideBar_L", Category = "BentTube", FaceCount = 16, OuterDiameterMm = 26.7, InnerDiameterMm = 22.7, WallThicknessMm = 2.0, BendCount = 2, DevelopedLengthMm = 951.0, BomGroupId = "BOM-02", BomQuantity = 2, IsBomRepresentative = true }
                },
                BomGroups = new[]
                {
                    new AssemblyBomGroupDto { BomGroupId = "BOM-01", RepresentativeSolidIndex = 2, CleanPartName = "MainFrame_L", Category = "BentTube", Quantity = 2, OuterDiameterMm = 26.7, InnerDiameterMm = 22.7, WallThicknessMm = 2.0, BendCount = 2, DevelopedLengthMm = 955.0, MemberSolidIndices = new[] { 2 } },
                    new AssemblyBomGroupDto { BomGroupId = "BOM-02", RepresentativeSolidIndex = 3, CleanPartName = "SideBar_L", Category = "BentTube", Quantity = 2, OuterDiameterMm = 26.7, InnerDiameterMm = 22.7, WallThicknessMm = 2.0, BendCount = 2, DevelopedLengthMm = 951.0, MemberSolidIndices = new[] { 3 } },
                    new AssemblyBomGroupDto { BomGroupId = "BOM-03", RepresentativeSolidIndex = 0, CleanPartName = "Brace_Short", Category = "StraightTube", Quantity = 1, OuterDiameterMm = 26.7, InnerDiameterMm = 22.7, WallThicknessMm = 2.0, BendCount = 0, DevelopedLengthMm = 146.2, MemberSolidIndices = new[] { 0 } },
                    new AssemblyBomGroupDto { BomGroupId = "BOM-10", RepresentativeSolidIndex = 1, CleanPartName = "Swingarm_Tube", Category = "StraightTube", Quantity = 4, OuterDiameterMm = 26.7, InnerDiameterMm = 22.7, WallThicknessMm = 2.0, BendCount = 0, DevelopedLengthMm = 210.5, MemberSolidIndices = new[] { 1 } }
                }
            };

            public void SimulateColdWorkerRolloverOnNextSubmit()
            {
                _failNextWithSessionLimit = true;
            }

            private static AssemblyManifestDto BuildColdManifest() => new AssemblyManifestDto
            {
                Schema = "AUTOMOTIVE_DESIGN",
                NormalizedProtocol = "AP214",
                SourceLengthUnitToMm = 1.0,
                IsHierarchicalAssembly = true,
                TotalSolidCount = 5,
                BentTubeCount = 2,
                StraightTubeCount = 1,
                HollowTubeCount = 3,
                WarningCount = 1,
                NonTubeCount = 1,
                BomGroupCount = 2,
                DefaultSelectedSolidIndex = 0,
                Items = new[]
                {
                    new AssemblySolidItemDto { SolidIndex = 0, ManifoldSolidEntityId = 101, CleanPartName = "SideRail_L", Category = "BentTube", FaceCount = 16, OuterDiameterMm = 26.7, InnerDiameterMm = 22.7, WallThicknessMm = 2.0, BendCount = 2, DevelopedLengthMm = 955.0, BomGroupId = "BOM-01", BomQuantity = 2, IsBomRepresentative = true, Note = "2 bends" },
                    new AssemblySolidItemDto { SolidIndex = 1, ManifoldSolidEntityId = 102, CleanPartName = "SideRail_R", Category = "BentTube", FaceCount = 16, OuterDiameterMm = 26.7, InnerDiameterMm = 22.7, WallThicknessMm = 2.0, BendCount = 2, DevelopedLengthMm = 955.0, BomGroupId = "BOM-01", BomQuantity = 2, IsBomRepresentative = false, Note = "2 bends" },
                    new AssemblySolidItemDto { SolidIndex = 2, ManifoldSolidEntityId = 103, CleanPartName = "CrossStrut", Category = "StraightTube", FaceCount = 6, OuterDiameterMm = 26.7, InnerDiameterMm = 22.7, WallThicknessMm = 2.0, BendCount = 0, DevelopedLengthMm = 375.0, BomGroupId = "BOM-02", BomQuantity = 1, IsBomRepresentative = true, Note = "Straight" },
                    new AssemblySolidItemDto { SolidIndex = 3, ManifoldSolidEntityId = 104, CleanPartName = "SolidBumper", Category = "SolidCoreTubeWarning", IsSolidCoreOrigin = true, FaceCount = 12, OuterDiameterMm = 26.7, BendCount = 2, DevelopedLengthMm = 840.0, Note = "Solid-core swept tube (ID = 0)" },
                    new AssemblySolidItemDto { SolidIndex = 4, ManifoldSolidEntityId = 105, CleanPartName = "ThickHollowBush", Category = "NonTube", FaceCount = 4, Note = "t/OD = 0.30 > 0.22" }
                },
                BomGroups = new[]
                {
                    new AssemblyBomGroupDto { BomGroupId = "BOM-01", RepresentativeSolidIndex = 0, CleanPartName = "SideRail_L", Category = "BentTube", Quantity = 2, OuterDiameterMm = 26.7, InnerDiameterMm = 22.7, WallThicknessMm = 2.0, BendCount = 2, DevelopedLengthMm = 955.0, MemberSolidIndices = new[] { 0, 1 } },
                    new AssemblyBomGroupDto { BomGroupId = "BOM-02", RepresentativeSolidIndex = 2, CleanPartName = "CrossStrut", Category = "StraightTube", Quantity = 1, OuterDiameterMm = 26.7, InnerDiameterMm = 22.7, WallThicknessMm = 2.0, BendCount = 0, DevelopedLengthMm = 375.0, MemberSolidIndices = new[] { 2 } }
                }
            };

            private bool SyncAssumedWalls(AssumedWallOverrideDto[] overrides)
            {
                if (_outOfOrderBom)
                    return false;

                double? desiredFor3 = null;
                if (overrides != null)
                {
                    for (int i = 0; i < overrides.Length; i++)
                        if (overrides[i] != null && overrides[i].SolidIndex == 3)
                            desiredFor3 = overrides[i].WallThicknessMm;
                }

                var item3 = _manifest.Items[3];
                bool changed = false;
                if (desiredFor3.HasValue)
                {
                    double w = desiredFor3.Value;
                    if (!item3.HasAssumedWall || Math.Abs((item3.AssumedWallThicknessMm ?? -1.0) - w) > 1e-6 || !item3.IsHollowTube)
                    {
                        item3.Category = "BentTube";
                        item3.HasAssumedWall = true;
                        item3.AssumedWallThicknessMm = w;
                        item3.WallThicknessMm = w;
                        item3.InnerDiameterMm = w > 0.0 ? 26.7 - 2.0 * w : 0.0;
                        changed = true;
                    }
                }
                else if (item3.HasAssumedWall)
                {
                    item3.Category = "SolidCoreTubeWarning";
                    item3.HasAssumedWall = false;
                    item3.AssumedWallThicknessMm = null;
                    item3.WallThicknessMm = null;
                    item3.InnerDiameterMm = null;
                    item3.BomGroupId = null;
                    item3.BomQuantity = 0;
                    item3.IsBomRepresentative = false;
                    changed = true;
                }

                if (changed)
                    RebuildFakeManifestSummary();
                return changed;
            }

            private void RebuildFakeManifestSummary()
            {
                if (_outOfOrderBom)
                    return;

                var groups = new List<AssemblyBomGroupDto>
                {
                    new AssemblyBomGroupDto { BomGroupId = "BOM-01", RepresentativeSolidIndex = 0, CleanPartName = "SideRail_L", Category = "BentTube", Quantity = 2, OuterDiameterMm = 26.7, InnerDiameterMm = 22.7, WallThicknessMm = 2.0, BendCount = 2, DevelopedLengthMm = 955.0, MemberSolidIndices = new[] { 0, 1 } }
                };

                if (_manifest.Items[3].IsHollowTube)
                {
                    var i3 = _manifest.Items[3];
                    string id3 = "BOM-02";
                    groups.Add(new AssemblyBomGroupDto
                    {
                        BomGroupId = id3,
                        RepresentativeSolidIndex = 3,
                        CleanPartName = i3.CleanPartName,
                        Category = "BentTube",
                        Quantity = 1,
                        OuterDiameterMm = i3.OuterDiameterMm ?? 26.7,
                        InnerDiameterMm = i3.InnerDiameterMm ?? 0.0,
                        WallThicknessMm = i3.WallThicknessMm ?? 0.0,
                        IsSolidCoreOrigin = true,
                        HasAssumedWall = true,
                        AssumedWallThicknessMm = i3.AssumedWallThicknessMm,
                        BendCount = 2,
                        DevelopedLengthMm = i3.DevelopedLengthMm ?? 840.0,
                        MemberSolidIndices = new[] { 3 }
                    });
                    i3.BomGroupId = id3;
                    i3.BomQuantity = 1;
                    i3.IsBomRepresentative = true;
                }

                string crossBomId = "BOM-" + (groups.Count + 1).ToString("D2", System.Globalization.CultureInfo.InvariantCulture);
                _manifest.Items[2].BomGroupId = crossBomId;
                _manifest.Items[2].BomQuantity = 1;
                _manifest.Items[2].IsBomRepresentative = true;
                groups.Add(new AssemblyBomGroupDto
                {
                    BomGroupId = crossBomId,
                    RepresentativeSolidIndex = 2,
                    CleanPartName = "CrossStrut",
                    Category = "StraightTube",
                    Quantity = 1,
                    OuterDiameterMm = 26.7,
                    InnerDiameterMm = 22.7,
                    WallThicknessMm = 2.0,
                    BendCount = 0,
                    DevelopedLengthMm = 375.0,
                    MemberSolidIndices = new[] { 2 }
                });

                if (_manifest.Items[4].IsHollowTube)
                {
                    var i4 = _manifest.Items[4];
                    string bushBomId = "BOM-" + (groups.Count + 1).ToString("D2", System.Globalization.CultureInfo.InvariantCulture);
                    i4.BomGroupId = bushBomId;
                    i4.BomQuantity = 1;
                    i4.IsBomRepresentative = true;
                    groups.Add(new AssemblyBomGroupDto
                    {
                        BomGroupId = bushBomId,
                        RepresentativeSolidIndex = 4,
                        CleanPartName = i4.CleanPartName,
                        Category = "StraightTube",
                        Quantity = 1,
                        OuterDiameterMm = 30.0,
                        InnerDiameterMm = 12.0,
                        WallThicknessMm = 9.0,
                        BendCount = 0,
                        DevelopedLengthMm = 90.0,
                        MemberSolidIndices = new[] { 4 }
                    });
                }

                int bent = 0, straight = 0, warn = 0, nonTube = 0;
                for (int i = 0; i < _manifest.Items.Length; i++)
                {
                    var it = _manifest.Items[i];
                    if (it.Category == "BentTube") bent++;
                    else if (it.Category == "StraightTube") straight++;
                    else if (it.IsWarning) warn++;
                    else nonTube++;
                }

                _manifest.BentTubeCount = bent;
                _manifest.StraightTubeCount = straight;
                _manifest.HollowTubeCount = bent + straight;
                _manifest.WarningCount = warn;
                _manifest.NonTubeCount = nonTube;
                _manifest.BomGroupCount = groups.Count;
                _manifest.BomGroups = groups.ToArray();
            }

            private bool PromoteIfForced(int idx)
            {
                if (idx >= 0 && idx < _manifest.Items.Length)
                {
                    var forced = _manifest.Items[idx];
                    if (forced.Category != "SolidCoreTubeWarning" && !forced.IsHollowTube)
                    {
                        forced.Category = "StraightTube";
                        forced.OuterDiameterMm = 30.0;
                        forced.InnerDiameterMm = 12.0;
                        forced.WallThicknessMm = 9.0;
                        forced.DevelopedLengthMm = 90.0;
                        RebuildFakeManifestSummary();
                        return true;
                    }
                }
                return false;
            }

            public Task<ITubeJobClient> StartClientAsync(CancellationToken cancellation = default) => Task.FromResult<ITubeJobClient>(this);

            public Task<JobStatus> SubmitAsync(JobRequest request, CancellationToken cancellation = default)
            {
                request.Validate();
                TotalSubmitCount++;
                if (request.ProcessingMode == "BatchUnbendAssembly")
                    BatchUnbendSubmitCount++;
                if (_failNextWithSessionLimit)
                {
                    _failNextWithSessionLimit = false;
                    _manifest = BuildColdManifest(); // fresh restarted worker has unpromoted cold manifest!
                    throw new ProtocolException("SessionJobLimit", "Simulated worker session rollover.");
                }

                var jobId = Guid.NewGuid().ToString("N");
                var jobDir = Path.Combine(SessionDirectory, jobId);
                Directory.CreateDirectory(jobDir);
                Directory.CreateDirectory(request.OutputDirectory);

                bool ctxInvalidated = SyncAssumedWalls(request.AssumedWallOverrides);
                var forceSet = new HashSet<int>(request.ForceOverrideSolidIndices ?? Array.Empty<int>());
                foreach (int fIdx in forceSet)
                    if (PromoteIfForced(fIdx))
                        ctxInvalidated = true;

                int targetIdx = request.AssemblySolidIndex ?? _manifest.DefaultSelectedSolidIndex ?? 0;
                bool targetForced = request.ForceTubeOverride || forceSet.Contains(targetIdx);
                if (request.ProcessingMode != "BatchUnbendAssembly" && request.ProcessingMode != "InspectAssembly")
                {
                    if (targetIdx >= 0 && targetIdx < _manifest.Items.Length && _manifest.Items[targetIdx].Category == "SolidCoreTubeWarning")
                    {
                        // P22: PreviewDatum without ForceTubeOverride succeeds on IsSolidCoreOrigin (outer-skin YBC);
                        // ForceTubeOverride OR unassigned UnbendExport rejects with SolidCoreTubeUnsupported!
                        if (targetForced || request.ProcessingMode == "UnbendExport" || !_manifest.Items[targetIdx].IsSolidCoreOrigin)
                        {
                            _results[jobId] = new JobResult
                            {
                                JobId = jobId,
                                InputSha256 = request.InputSha256,
                                State = JobState.Failed,
                                Error = new JobError { Code = "SolidCoreTubeUnsupported", Message = "Solid-core rod has no inner bore (ID = 0).", JobId = jobId }
                            };
                            return Task.FromResult(new JobStatus { JobId = jobId, InputSha256 = request.InputSha256, State = JobState.Failed, Error = _results[jobId].Error });
                        }
                    }
                }

                if (request.ForceTubeOverride && targetIdx >= 0 && targetIdx < _manifest.Items.Length)
                    if (PromoteIfForced(targetIdx))
                        ctxInvalidated = true;

                string ctxPath = null, ctxSha = null;
                if (request.ProcessingMode == "InspectAssembly" || ctxInvalidated)
                {
                    var ctxArtifact = new PreviewArtifact
                    {
                        SchemaVersion = 1,
                        JobId = jobId,
                        InputSha256 = request.InputSha256,
                        CoordinateSpace = "AssemblyContext",
                        Units = "mm",
                        IsApproximation = true,
                        LinearDeflectionMm = 0.2,
                        Positions = new double[]
                        {
                            0, 0, 0,  10, 0, 0,  0, 10, 0,
                            20, 0, 0, 30, 0, 0,  20, 10, 0,
                            40, 0, 0, 50, 0, 0,  40, 10, 0,
                            60, 0, 0, 70, 0, 0,  60, 10, 0,
                            80, 0, 0, 90, 0, 0,  80, 10, 0
                        },
                        Normals = new double[]
                        {
                            0, 0, 1, 0, 0, 1, 0, 0, 1,
                            0, 0, 1, 0, 0, 1, 0, 0, 1,
                            0, 0, 1, 0, 0, 1, 0, 0, 1,
                            0, 0, 1, 0, 0, 1, 0, 0, 1,
                            0, 0, 1, 0, 0, 1, 0, 0, 1
                        },
                        TriangleIndices = new int[] { 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14 },
                        TriangleSolidIndices = new int[] { 0, 1, 2, 3, 4 },
                        BoundsMin = new PreviewVec3 { X = 0, Y = 0, Z = 0 },
                        BoundsMax = new PreviewVec3 { X = 90, Y = 10, Z = 0 }
                    };
                    ctxPath = Path.Combine(jobDir, "preview-assembly-context.json");
                    File.WriteAllText(ctxPath, PreviewArtifactLoader.Serialize(ctxArtifact), new UTF8Encoding(false));
                    ctxSha = Sha256Hex(ctxPath);
                }

                if (request.ProcessingMode == "BatchUnbendAssembly")
                {
                    var targets = (request.BatchSolidIndices != null && request.BatchSolidIndices.Length > 0)
                        ? request.BatchSolidIndices
                        : (_manifest.BomGroups != null
                            ? System.Linq.Enumerable.ToArray(System.Linq.Enumerable.Select(_manifest.BomGroups, g => g.RepresentativeSolidIndex))
                            : new[] { 0, 2 });
                    var batchItems = new List<BatchUnbendItemResultDto>();
                    foreach (int idx in targets)
                    {
                        var it = _manifest.Items[idx];
                        bool isForced = request.ForceTubeOverride || forceSet.Contains(idx);
                        if (!it.IsHollowTube && !isForced)
                        {
                            batchItems.Add(new BatchUnbendItemResultDto
                            {
                                SolidIndex = idx,
                                CleanPartName = it.CleanPartName,
                                Category = it.Category,
                                Succeeded = false,
                                ErrorMessage = "NonTubeSelected: Solid was not promoted on this worker session."
                            });
                            continue;
                        }
                        int qty = Math.Max(1, it.BomQuantity);
                        var outStep = Path.Combine(request.OutputDirectory, it.CleanPartName + "_Qty" + qty + "_straight_A_deg0.step");
                        File.WriteAllText(outStep, "STEP-" + it.CleanPartName, new UTF8Encoding(false));
                        var jsonPath = Path.ChangeExtension(outStep, ".CalYBC.json");
                        var csvPath = Path.ChangeExtension(outStep, ".csv");
                        File.WriteAllText(jsonPath, "{}", new UTF8Encoding(false));
                        File.WriteAllText(csvPath, "Step,Y_mm\n", new UTF8Encoding(false));
                        var strBatchArtifact = new PreviewArtifact
                        {
                            SchemaVersion = 1,
                            JobId = jobId,
                            InputSha256 = request.InputSha256,
                            CoordinateSpace = "Straight",
                            Units = "mm",
                            IsApproximation = true,
                            LinearDeflectionMm = 0.1,
                            Positions = new double[] { -13, 0, 0, 13, 0, 0, 0, 13, 100.0 + idx * 10.0 },
                            Normals = new double[] { 0, 1, 0, 0, 1, 0, 0, 1, 0 },
                            TriangleIndices = new int[] { 0, 1, 2 },
                            BoundsMin = new PreviewVec3 { X = -13, Y = -13, Z = 0 },
                            BoundsMax = new PreviewVec3 { X = 13, Y = 13, Z = 100.0 + idx * 10.0 },
                            Centerline = new[]
                            {
                                new PreviewPolyline { Kind = "CenterlineLine", SegmentIndex = 0, Points = new double[] { 0, 0, 0, 0, 0, 100.0 + idx * 10.0 } }
                            }
                        };
                        var strBatchPath = Path.Combine(jobDir, "preview-straight-batch-" + idx + ".json");
                        File.WriteAllText(strBatchPath, PreviewArtifactLoader.Serialize(strBatchArtifact), new UTF8Encoding(false));
                        var strBatchSha = Sha256Hex(strBatchPath);

                        batchItems.Add(new BatchUnbendItemResultDto
                        {
                            SolidIndex = idx,
                            BomGroupId = it.BomGroupId,
                            Quantity = qty,
                            CleanPartName = it.CleanPartName,
                            Category = it.Category,
                            Succeeded = true,
                            OuterDiameterMm = it.OuterDiameterMm ?? 26.7,
                            InnerDiameterMm = it.InnerDiameterMm ?? (it.IsSolidCoreOrigin ? 0.0 : 22.7),
                            IsSolidCoreOrigin = it.IsSolidCoreOrigin,
                            HasAssumedWall = it.HasAssumedWall,
                            AssumedWallThicknessMm = it.AssumedWallThicknessMm,
                            BendCount = it.BendCount,
                            DevelopedLengthMm = it.DevelopedLengthMm ?? 100.0,
                            OutputStepPath = outStep,
                            OutputStepSha256 = Sha256Hex(outStep),
                            CalYbcJsonPath = jsonPath,
                            YbcCsvPath = csvPath,
                            StraightPreviewPath = strBatchPath,
                            StraightPreviewSha256 = strBatchSha,
                            Datum = new DatumSummaryDto
                            {
                                StartEndId = request.StartEndId,
                                AngularOffsetDegrees = request.AngularOffsetDegrees,
                                OuterDiameterMm = it.OuterDiameterMm ?? 26.7,
                                InnerDiameterMm = it.InnerDiameterMm ?? 0.0,
                                DevelopedLengthMm = it.DevelopedLengthMm ?? 100.0
                            },
                            CarrierSegments = new[]
                            {
                                new CarrierSegmentSummary { PositionIndex = 1, SourceSegmentIndex = 0, Kind = "Line", LengthMm = 150, StartStationMm = 0, EndStationMm = 150 }
                            },
                            YbcRows = new[]
                            {
                                new YbcRowDto { StepNumber = 1, StepLabel = "1 (Straight)", IsTerminalStraight = true, Y = 150.0, StartStationMm = 0, EndStationMm = 150, LineSegmentPositionIndex = 0 }
                            },
                            CertificationStatus = it.HasAssumedWall ? "AssumedWallSolidCore_Unverified" : "AnalyticalBudgetWithinTarget_ConditionalStepTransfer",
                            ComposedErrorUpperBoundMm = it.HasAssumedWall ? (double?)null : 0.003
                        });
                    }
                    var summaryCsv = Path.Combine(request.OutputDirectory, "Assembly_CutList_BOM.csv");
                    File.WriteAllText(summaryCsv, YbcExportFormatter.FormatAssemblyCutListCsv(batchItems), new UTF8Encoding(false));
                    _results[jobId] = new JobResult
                    {
                        JobId = jobId,
                        InputSha256 = request.InputSha256,
                        State = JobState.Unverified,
                        InspectionCompleted = true,
                        AssemblyCompleted = true,
                        StepExportCompleted = true,
                        AssemblyContextPreviewPath = ctxPath,
                        AssemblyContextPreviewSha256 = ctxSha,
                        AssemblyManifest = _manifest,
                        BatchResults = batchItems.ToArray(),
                        BatchSummaryCsvPath = summaryCsv
                    };
                    return Task.FromResult(new JobStatus
                    {
                        JobId = jobId,
                        InputSha256 = request.InputSha256,
                        State = JobState.Unverified,
                        BatchCompletedCount = targets.Length,
                        BatchTotalCount = targets.Length
                    });
                }

                var srcPreview = SamplePreview(jobId, request.InputSha256, "Source");
                var srcPath = Path.Combine(jobDir, "preview-source.json");
                File.WriteAllText(srcPath, PreviewArtifactLoader.Serialize(srcPreview), new UTF8Encoding(false));
                var srcSha = Sha256Hex(srcPath);

                string strPath = null, strSha = null, outStepSingle = null, outShaSingle = null;
                bool isExport = request.ProcessingMode == "UnbendExport";
                if (isExport)
                {
                    UnbendExportSubmitCount++;
                    var strPreview = SamplePreview(jobId, request.InputSha256, "Straight");
                    strPath = Path.Combine(jobDir, "preview-straight.json");
                    File.WriteAllText(strPath, PreviewArtifactLoader.Serialize(strPreview), new UTF8Encoding(false));
                    strSha = Sha256Hex(strPath);
                    outStepSingle = Path.Combine(request.OutputDirectory, "out_" + targetIdx + "_" + jobId.Substring(0, 6) + ".step");
                    File.WriteAllText(outStepSingle, "ISO-10303-21;\nEND-ISO-10303-21;\n", new UTF8Encoding(false));
                    outShaSingle = Sha256Hex(outStepSingle);
                }

                var selectedItem = _manifest.Items[targetIdx];
                _results[jobId] = new JobResult
                {
                    JobId = jobId,
                    InputSha256 = request.InputSha256,
                    State = JobState.Unverified,
                    InspectionCompleted = true,
                    AssemblyCompleted = isExport,
                    StepExportCompleted = isExport,
                    CertificationStatus = "AnalyticalBudgetWithinTarget_ConditionalStepTransfer",
                    ComposedErrorUpperBoundMm = isExport ? 0.003 : (double?)null,
                    AdoptedFaceCount = selectedItem.FaceCount,
                    TotalEvaluatedFaceCount = selectedItem.FaceCount,
                    OutputStepPath = outStepSingle,
                    OutputStepSha256 = outShaSingle,
                    SourcePreviewPath = srcPath,
                    SourcePreviewSha256 = srcSha,
                    StraightPreviewPath = strPath,
                    StraightPreviewSha256 = strSha,
                    AssemblyContextPreviewPath = ctxPath,
                    AssemblyContextPreviewSha256 = ctxSha,
                    AssemblyManifest = _manifest,
                    AssemblySolidIndex = targetIdx,
                    Datum = new DatumSummaryDto
                    {
                        StartEndId = request.StartEndId,
                        AngularOffsetDegrees = request.AngularOffsetDegrees,
                        OuterDiameterMm = selectedItem.OuterDiameterMm ?? 26.7,
                        InnerDiameterMm = selectedItem.InnerDiameterMm ?? (selectedItem.IsSolidCoreOrigin ? 0.0 : 22.7),
                        DevelopedLengthMm = selectedItem.DevelopedLengthMm ?? 300.0
                    },
                    CarrierSegments = new[]
                    {
                        new CarrierSegmentSummary { PositionIndex = 1, SourceSegmentIndex = 0, Kind = "Line", LengthMm = 150, StartStationMm = 0, EndStationMm = 150 }
                    }
                };

                return Task.FromResult(new JobStatus { JobId = jobId, InputSha256 = request.InputSha256, State = JobState.Unverified });
            }

            public Task<JobStatus> GetStatusAsync(string jobId, CancellationToken cancellation = default)
            {
                var r = _results[jobId];
                return Task.FromResult(new JobStatus { JobId = jobId, InputSha256 = r.InputSha256, State = r.State });
            }

            public Task<JobStatus> CancelAsync(string jobId, CancellationToken cancellation = default)
            {
                var r = _results[jobId];
                r.State = JobState.Cancelled;
                return Task.FromResult(new JobStatus { JobId = jobId, InputSha256 = r.InputSha256, State = JobState.Cancelled });
            }

            public Task<JobResult> GetResultAsync(string jobId, CancellationToken cancellation = default) => Task.FromResult(_results[jobId]);

            public void Dispose() { }
        }
    }
}
