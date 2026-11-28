using System;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Windows;
using Tube.Wpf;

namespace Tube.HostStub
{
    public partial class MainWindow : Window, IDisposable
    {
        private readonly TubePanelViewModel _viewModel;
        private bool _disposed;

        public TubePanel Panel => EmbeddedTubePanel;
        public int HostProcessBits => IntPtr.Size * 8;
        public JobPreparationPackage StagedControllerPackage { get; private set; }

        public MainWindow()
            : this(null)
        {
        }

        public MainWindow(string customWorkRoot)
        {
            InitializeComponent();
            string workRoot = string.IsNullOrWhiteSpace(customWorkRoot)
                ? Path.Combine(Path.GetTempPath(), "TubeWorks", "controller-stub-" + HostProcessBits)
                : Path.GetFullPath(customWorkRoot);

            var options = TubeHostEnvironment.DiscoverWorkerOptions(
                sessionDirectory: Path.Combine(workRoot, "sessions"),
                maxJobsPerSession: 512);
            var factory = new TubeClientSessionFactory(options);
            _viewModel = new TubePanelViewModel(factory, Path.Combine(workRoot, "controller-staging"));
            _viewModel.OutputReady += OnModuleOutputReady;
            EmbeddedTubePanel.AttachViewModel(_viewModel);

            HostArchitectureText.Text = string.Format(
                CultureInfo.InvariantCulture,
                "Controller Host Process: {0}-bit  |  CLR {1}",
                HostProcessBits,
                Environment.Version);

            Closed += (_, __) => Dispose();
        }

        private void OnModuleOutputReady(object sender, JobPreparationPackage package)
        {
            if (package == null || string.IsNullOrEmpty(package.OutputStepPath) || !File.Exists(package.OutputStepPath))
                return;

            string actualHash;
            using (var sha = SHA256.Create())
            using (var stream = File.OpenRead(package.OutputStepPath))
                actualHash = BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();

            if (!string.Equals(actualHash, package.OutputStepSha256, StringComparison.OrdinalIgnoreCase))
            {
                JobSlotStatusText.Text = "REJECTED: Prepared STEP SHA-256 mismatch.";
                return;
            }

            StagedControllerPackage = package;
            JobSlotStatusText.Text = string.Format(
                CultureInfo.InvariantCulture,
                "STAGED: {0}  |  OD {1:0.##}/ID {2:0.##} mm  |  L={3:0.000} mm  |  Start {4} @ {5:0.###}°  |  SHA-256 {6}…",
                Path.GetFileName(package.OutputStepPath),
                package.OuterDiameterMm,
                package.InnerDiameterMm,
                package.DevelopedLengthMm,
                package.StartEndId,
                package.AngularOffsetDegrees,
                package.OutputStepSha256.Substring(0, 12));
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            if (_viewModel != null)
            {
                _viewModel.OutputReady -= OnModuleOutputReady;
                _viewModel.Dispose();
            }
        }
    }
}
