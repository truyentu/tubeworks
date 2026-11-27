using System;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;

namespace Tube.Wpf
{
    public partial class TubePanel : UserControl
    {
        private readonly MeshPresenter _sourcePresenter = new MeshPresenter();
        private readonly MeshPresenter _straightPresenter = new MeshPresenter();
        private TubePanelViewModel _viewModel;
        private bool _syncingDataGridSelection;

        public MeshPresenter Presenter => _sourcePresenter;
        public MeshPresenter SourcePresenter => _sourcePresenter;
        public MeshPresenter StraightPresenter => _straightPresenter;
        public TubePanelViewModel ViewModel => _viewModel;

        public TubePanel()
        {
            InitializeComponent();
            SourceViewportContainer.Content = _sourcePresenter.View;
            StraightViewportContainer.Content = _straightPresenter.View;

            _sourcePresenter.StartEndSelected += OnPresenterStartEndSelected;
            _straightPresenter.StartEndSelected += OnPresenterStartEndSelected;
            PreviewKeyDown += OnPanelPreviewKeyDown;
            Loaded += OnPanelLoaded;
        }

        private void OnPanelLoaded(object sender, RoutedEventArgs e)
        {
            if (!DesignerProperties.GetIsInDesignMode(this))
                _viewModel?.WarmUpInBackground();
        }

        public void AttachViewModel(TubePanelViewModel viewModel)
        {
            if (_viewModel != null)
            {
                _viewModel.PreviewChanged -= OnViewModelPreviewChanged;
                _viewModel.OverlayStateChanged -= OnViewModelOverlayStateChanged;
            }

            _viewModel = viewModel;
            DataContext = _viewModel;

            if (_viewModel != null)
            {
                _viewModel.PreviewChanged += OnViewModelPreviewChanged;
                _viewModel.OverlayStateChanged += OnViewModelOverlayStateChanged;
                RefreshViewports();
                if (IsLoaded && !DesignerProperties.GetIsInDesignMode(this))
                    _viewModel.WarmUpInBackground();
            }
        }

        public void FitBothViewports()
        {
            if (_sourcePresenter.CurrentArtifact != null)
                _sourcePresenter.ZoomToFit();
            if (_straightPresenter.CurrentArtifact != null)
                _straightPresenter.ZoomToFit();
        }

        private void OnViewModelPreviewChanged(object sender, EventArgs e)
        {
            if (!Dispatcher.CheckAccess())
            {
                Dispatcher.BeginInvoke(new Action(RefreshViewports));
                return;
            }
            RefreshViewports();
        }

        private void OnViewModelOverlayStateChanged(object sender, EventArgs e)
        {
            if (!Dispatcher.CheckAccess())
            {
                Dispatcher.BeginInvoke(new Action(SyncOverlayStateOnly));
                return;
            }
            SyncOverlayStateOnly();
        }

        private void RefreshViewports()
        {
            if (_viewModel == null)
            {
                _sourcePresenter.Clear();
                _straightPresenter.Clear();
                SyncDataGridSelection(null);
                return;
            }

            SyncDataGridSelection(_viewModel.SelectedYbcRow);
            bool wire = _viewModel.ShowWireframeOverlay;
            _sourcePresenter.ShowBendLabels = _viewModel.ShowBendLabels;
            _straightPresenter.ShowBendLabels = _viewModel.ShowBendLabels;

            var sel = _viewModel.SelectedYbcRow;
            int hiLine = sel?.LineSegmentPositionIndex ?? -1;
            int hiArc = sel?.ArcSegmentPositionIndex ?? -1;
            _sourcePresenter.SetHighlightedSegments(hiLine, hiArc);
            _straightPresenter.SetHighlightedSegments(hiLine, hiArc);

            if (_viewModel.SourcePreview != null)
                _sourcePresenter.Present(_viewModel.SourcePreview, wire);
            else
                _sourcePresenter.Clear();

            if (_viewModel.HasAlignedStraightPreview && _viewModel.StraightPreview != null)
                _straightPresenter.Present(_viewModel.StraightPreview, wire);
            else
                _straightPresenter.Clear();
        }

        private void SyncOverlayStateOnly()
        {
            if (_viewModel == null) return;

            SyncDataGridSelection(_viewModel.SelectedYbcRow);
            bool wire = _viewModel.ShowWireframeOverlay;
            _sourcePresenter.ShowBendLabels = _viewModel.ShowBendLabels;
            _straightPresenter.ShowBendLabels = _viewModel.ShowBendLabels;

            var sel = _viewModel.SelectedYbcRow;
            int hiLine = sel?.LineSegmentPositionIndex ?? -1;
            int hiArc = sel?.ArcSegmentPositionIndex ?? -1;

            if (!ReferenceEquals(_sourcePresenter.CurrentArtifact, _viewModel.SourcePreview))
            {
                _sourcePresenter.SetHighlightedSegments(hiLine, hiArc);
                if (_viewModel.SourcePreview != null)
                    _sourcePresenter.Present(_viewModel.SourcePreview, wire);
                else
                    _sourcePresenter.Clear();
            }
            else
            {
                _sourcePresenter.SetWireframeOverlay(wire);
                _sourcePresenter.SetHighlightedSegments(hiLine, hiArc);
            }

            var expectedStraight = _viewModel.HasAlignedStraightPreview ? _viewModel.StraightPreview : null;
            if (!ReferenceEquals(_straightPresenter.CurrentArtifact, expectedStraight))
            {
                _straightPresenter.SetHighlightedSegments(hiLine, hiArc);
                if (expectedStraight != null)
                    _straightPresenter.Present(expectedStraight, wire);
                else
                    _straightPresenter.Clear();
            }
            else
            {
                _straightPresenter.SetWireframeOverlay(wire);
                _straightPresenter.SetHighlightedSegments(hiLine, hiArc);
            }
        }

        private async void OnBrowseInputClick(object sender, RoutedEventArgs e)
        {
            if (_viewModel == null) return;
            var dialog = new OpenFileDialog
            {
                Filter = "STEP Files (*.step;*.stp)|*.step;*.stp|All Files (*.*)|*.*",
                Title = "Select Bent Circular Tube STEP (AP203 Classic)"
            };
            if (dialog.ShowDialog() == true)
                await _viewModel.SelectInputAsync(dialog.FileName, autoPreview: true);
        }

        private void OnSwapEndClick(object sender, RoutedEventArgs e)
        {
            _viewModel?.ToggleStartEnd();
        }

        private void OnPresetOffsetClick(object sender, RoutedEventArgs e)
        {
            if (_viewModel == null) return;
            if (sender is Button btn && btn.Tag != null &&
                double.TryParse(btn.Tag.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var deg))
            {
                _viewModel.AngularOffsetDegrees = deg;
            }
        }

        private async void OnPreviewDatumClick(object sender, RoutedEventArgs e)
        {
            if (_viewModel != null)
                await _viewModel.RefreshDatumPreviewAsync();
        }

        private async void OnRunUnbendClick(object sender, RoutedEventArgs e)
        {
            if (_viewModel != null)
                await _viewModel.RunUnbendAsync();
        }

        private async void OnCancelClick(object sender, RoutedEventArgs e)
        {
            if (_viewModel != null)
                await _viewModel.CancelActiveJobAsync();
        }

        private void OnSaveStepClick(object sender, RoutedEventArgs e)
        {
            if (_viewModel == null || !_viewModel.CanExportStep) return;
            string defaultName = "straight_" + Path.GetFileNameWithoutExtension(_viewModel.InputPath) + ".step";
            var dialog = new SaveFileDialog
            {
                Filter = "STEP AP203 Files (*.step)|*.step|All Files (*.*)|*.*",
                Title = "Save Verified Straight AP203 STEP",
                FileName = defaultName
            };
            if (dialog.ShowDialog() == true)
            {
                try
                {
                    _viewModel.ExportVerifiedStepTo(dialog.FileName);
                }
                catch (Exception ex)
                {
                    MessageBox.Show(ex.Message, "Export Blocked", MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            }
        }

        private void OnExportYbcClick(object sender, RoutedEventArgs e)
        {
            if (_viewModel == null || !_viewModel.CanExportYbc) return;
            var dialog = new SaveFileDialog
            {
                Filter = "G60BMT / readstep CalYBC JSON (*.json)|*.json|YBC Schedule CSV (*.csv)|*.csv",
                Title = "Export YBC Bending Schedule (.json / .csv)",
                FileName = "CalYBC.json"
            };
            if (dialog.ShowDialog() == true)
            {
                try
                {
                    _viewModel.ExportYbcTo(dialog.FileName);
                }
                catch (Exception ex)
                {
                    MessageBox.Show(ex.Message, "YBC Export Blocked", MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            }
        }

        private void OnClearHighlightClick(object sender, RoutedEventArgs e)
        {
            _viewModel?.ClearYbcHighlight();
        }

        private void SyncDataGridSelection(YbcRowViewItem expected)
        {
            if (ReferenceEquals(YbcDataGrid.SelectedItem, expected))
                return;
            _syncingDataGridSelection = true;
            try
            {
                YbcDataGrid.SelectedItem = expected;
            }
            finally
            {
                _syncingDataGridSelection = false;
            }
        }

        private void OnYbcDataGridSelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_syncingDataGridSelection || _viewModel == null)
                return;

            if (YbcDataGrid.SelectedItem is YbcRowViewItem selected)
            {
                _viewModel.SelectedYbcRow = selected;
            }
            else if (_viewModel.SelectedYbcRow == null || !_viewModel.YbcRows.Contains(_viewModel.SelectedYbcRow))
            {
                _viewModel.SelectedYbcRow = null;
            }
            else
            {
                SyncDataGridSelection(_viewModel.SelectedYbcRow);
            }
        }

        private void OnYbcDataGridPreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (_viewModel == null) return;
            var dep = e.OriginalSource as DependencyObject;
            while (dep != null && !(dep is DataGridRow))
            {
                dep = (dep is Visual || dep is System.Windows.Media.Media3D.Visual3D)
                    ? VisualTreeHelper.GetParent(dep)
                    : LogicalTreeHelper.GetParent(dep);
            }
            if (dep is DataGridRow row && row.Item is YbcRowViewItem item && ReferenceEquals(_viewModel.SelectedYbcRow, item))
            {
                _viewModel.ClearYbcHighlight();
                SyncDataGridSelection(null);
                e.Handled = true;
            }
        }

        private void OnFitBothClick(object sender, RoutedEventArgs e)
        {
            FitBothViewports();
        }

        private void OnSourceStandardViewClick(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag != null &&
                Enum.TryParse(btn.Tag.ToString(), ignoreCase: true, out StandardViewKind kind))
            {
                _sourcePresenter.SetStandardView(kind);
            }
        }

        private void OnStraightStandardViewClick(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag != null &&
                Enum.TryParse(btn.Tag.ToString(), ignoreCase: true, out StandardViewKind kind))
            {
                _straightPresenter.SetStandardView(kind);
            }
        }

        private void OnReverseWheelChanged(object sender, RoutedEventArgs e)
        {
            bool rev = ReverseWheelCheckBox.IsChecked == true;
            _sourcePresenter.ReverseWheelZoom = rev;
            _straightPresenter.ReverseWheelZoom = rev;
        }

        private void OnPresenterStartEndSelected(object sender, string endId)
        {
            if (_viewModel != null && (endId == "A" || endId == "B"))
                _viewModel.StartEndId = endId;
        }

        private void OnPanelPreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.OriginalSource is TextBox)
                return;

            if (Keyboard.Modifiers == ModifierKeys.None && e.Key == Key.F)
            {
                FitBothViewports();
                e.Handled = true;
                return;
            }

            var targetPresenter = _straightPresenter.View.IsKeyboardFocusWithin ? _straightPresenter : _sourcePresenter;
            if (targetPresenter.HandleShortcutKey(e.Key, Keyboard.Modifiers))
                e.Handled = true;
        }
    }
}
