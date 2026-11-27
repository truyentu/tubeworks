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
                }
            }));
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
    }
}
