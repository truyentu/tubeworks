using System;
using System.IO;
using System.Windows;
using Tube.Wpf;

namespace Tube.Standalone
{
    public partial class MainWindow : Window, IDisposable
    {
        private readonly TubePanelViewModel _viewModel;
        private bool _disposed;

        public TubePanel Panel => TubePanelControl;

        public MainWindow()
            : this(null)
        {
        }

        public MainWindow(string customWorkRoot)
        {
            InitializeComponent();
            string workRoot = string.IsNullOrWhiteSpace(customWorkRoot)
                ? Path.Combine(Path.GetTempPath(), "TubeWorks", "standalone")
                : Path.GetFullPath(customWorkRoot);

            var options = TubeHostEnvironment.DiscoverWorkerOptions(
                sessionDirectory: Path.Combine(workRoot, "sessions"),
                maxJobsPerSession: 512);
            var factory = new TubeClientSessionFactory(options);
            _viewModel = new TubePanelViewModel(factory, Path.Combine(workRoot, "output"));
            TubePanelControl.AttachViewModel(_viewModel);

            RuntimeInfoText.Text = string.Format(
                "Standalone Host (.NET {0}, {1}-bit)  •  Isolated x64 CAD Worker",
                Environment.Version,
                IntPtr.Size * 8);

            LoadCutSampleButton.Visibility = TubeHostEnvironment.TryFindWorkspaceSample("3dtube_cut.STEP") != null
                ? Visibility.Visible : Visibility.Collapsed;
            LoadOriSampleButton.Visibility = TubeHostEnvironment.TryFindWorkspaceSample("3dtube_ori.STEP") != null
                ? Visibility.Visible : Visibility.Collapsed;

            Closed += (_, __) => Dispose();
        }

        private async void OnLoadCutSampleClick(object sender, RoutedEventArgs e)
        {
            var sample = TubeHostEnvironment.TryFindWorkspaceSample("3dtube_cut.STEP");
            if (sample != null)
            {
                await _viewModel.SelectInputAsync(sample, autoPreview: true);
                if (!_viewModel.IsAssemblyMode && _viewModel.CanUnbend)
                    await _viewModel.ConvertAllAndCacheAsync();
            }
        }

        private async void OnLoadOriSampleClick(object sender, RoutedEventArgs e)
        {
            var sample = TubeHostEnvironment.TryFindWorkspaceSample("3dtube_ori.STEP");
            if (sample != null)
            {
                await _viewModel.SelectInputAsync(sample, autoPreview: true);
                if (!_viewModel.IsAssemblyMode && _viewModel.CanUnbend)
                    await _viewModel.ConvertAllAndCacheAsync();
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _viewModel?.Dispose();
        }
    }
}
