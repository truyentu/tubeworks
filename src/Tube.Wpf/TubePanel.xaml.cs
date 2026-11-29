using System;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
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
        private bool _syncingAssemblySelection;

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
            _sourcePresenter.SegmentSelected += OnPresenterSegmentSelected;
            _straightPresenter.SegmentSelected += OnPresenterSegmentSelected;
            _sourcePresenter.AssemblyTubeSelected += OnPresenterAssemblyTubeSelected;
            _straightPresenter.AssemblyTubeSelected += OnPresenterAssemblyTubeSelected;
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
            if (_sourcePresenter.CurrentAssemblyContextArtifact != null || _sourcePresenter.CurrentArtifact != null)
                _sourcePresenter.ZoomToFit();
            if (_straightPresenter.IsRackMode || _straightPresenter.CurrentArtifact != null)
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
                SyncAssemblyListSelection(null);
                return;
            }

            SyncDataGridSelection(_viewModel.SelectedYbcRow);
            SyncAssemblyListSelection(_viewModel.SelectedAssemblyItem);
            bool wire = _viewModel.ShowWireframeOverlay;
            _sourcePresenter.ShowBendLabels = _viewModel.ShowBendLabels;
            _straightPresenter.ShowBendLabels = _viewModel.ShowBendLabels;

            int hiLine = _viewModel.EffectiveHighlightedLineSegmentIndex;
            int hiArc = _viewModel.EffectiveHighlightedArcSegmentIndex;
            string feedLabel = _viewModel.ActiveFeedLabelText;
            _sourcePresenter.SetHighlightedSegments(hiLine, hiArc, feedLabel);
            _straightPresenter.SetHighlightedSegments(hiLine, hiArc, feedLabel);

            if (_viewModel.IsAssemblyMode && _viewModel.AssemblyContextPreview != null)
            {
                _sourcePresenter.PresentAssemblyContext(
                    _viewModel.AssemblyContextPreview,
                    _viewModel.AssemblyManifest,
                    _viewModel.SelectedAssemblySolidIndex,
                    _viewModel.ShowGhostContext);
            }
            else
            {
                _sourcePresenter.ClearAssemblyContext();
            }

            if (_viewModel.SourcePreview != null)
                _sourcePresenter.Present(_viewModel.SourcePreview, wire, preserveCamera: _viewModel.IsAssemblyMode);
            else if (_viewModel.IsAssemblyMode && _viewModel.AssemblyContextPreview != null)
                _sourcePresenter.ClearTubeContent();
            else
                _sourcePresenter.Clear();

            if (_viewModel.IsActiveStraightRackView)
            {
                _straightPresenter.SetHighlightedSegments(hiLine, hiArc, feedLabel);
                _straightPresenter.PresentStraightRack(
                    _viewModel.GetAlignedStraightRackItems(),
                    _viewModel.ActiveRackRepresentativeSolidIndex,
                    wire);
            }
            else if (_viewModel.HasAlignedStraightPreview && _viewModel.StraightPreview != null)
            {
                _straightPresenter.Present(_viewModel.StraightPreview, wire);
            }
            else
            {
                _straightPresenter.Clear();
            }
        }

        private void SyncOverlayStateOnly()
        {
            if (_viewModel == null) return;

            SyncDataGridSelection(_viewModel.SelectedYbcRow);
            SyncAssemblyListSelection(_viewModel.SelectedAssemblyItem);
            bool wire = _viewModel.ShowWireframeOverlay;
            _sourcePresenter.ShowBendLabels = _viewModel.ShowBendLabels;
            _straightPresenter.ShowBendLabels = _viewModel.ShowBendLabels;

            int hiLine = _viewModel.EffectiveHighlightedLineSegmentIndex;
            int hiArc = _viewModel.EffectiveHighlightedArcSegmentIndex;
            string feedLabel = _viewModel.ActiveFeedLabelText;

            if (_viewModel.IsAssemblyMode && _viewModel.AssemblyContextPreview != null)
            {
                _sourcePresenter.PresentAssemblyContext(
                    _viewModel.AssemblyContextPreview,
                    _viewModel.AssemblyManifest,
                    _viewModel.SelectedAssemblySolidIndex,
                    _viewModel.ShowGhostContext);
            }
            else
            {
                _sourcePresenter.ClearAssemblyContext();
            }

            if (!ReferenceEquals(_sourcePresenter.CurrentArtifact, _viewModel.SourcePreview))
            {
                _sourcePresenter.SetHighlightedSegments(hiLine, hiArc, feedLabel);
                if (_viewModel.SourcePreview != null)
                    _sourcePresenter.Present(_viewModel.SourcePreview, wire, preserveCamera: _viewModel.IsAssemblyMode);
                else if (_viewModel.IsAssemblyMode && _viewModel.AssemblyContextPreview != null)
                    _sourcePresenter.ClearTubeContent();
                else
                    _sourcePresenter.Clear();
            }
            else
            {
                _sourcePresenter.SetWireframeOverlay(wire);
                _sourcePresenter.SetHighlightedSegments(hiLine, hiArc, feedLabel);
            }

            if (_viewModel.IsActiveStraightRackView)
            {
                _straightPresenter.SetWireframeOverlay(wire);
                _straightPresenter.SetHighlightedSegments(hiLine, hiArc, feedLabel);
                _straightPresenter.PresentStraightRack(
                    _viewModel.GetAlignedStraightRackItems(),
                    _viewModel.ActiveRackRepresentativeSolidIndex,
                    wire);
            }
            else
            {
                var expectedStraight = _viewModel.HasAlignedStraightPreview ? _viewModel.StraightPreview : null;
                if (_straightPresenter.IsRackMode || !ReferenceEquals(_straightPresenter.CurrentArtifact, expectedStraight))
                {
                    _straightPresenter.SetHighlightedSegments(hiLine, hiArc, feedLabel);
                    if (expectedStraight != null)
                        _straightPresenter.Present(expectedStraight, wire);
                    else
                        _straightPresenter.Clear();
                }
                else
                {
                    _straightPresenter.SetWireframeOverlay(wire);
                    _straightPresenter.SetHighlightedSegments(hiLine, hiArc, feedLabel);
                }
            }
        }

        private async void OnBrowseInputClick(object sender, RoutedEventArgs e)
        {
            if (_viewModel == null) return;
            var dialog = new OpenFileDialog
            {
                Filter = "STEP Files (*.step;*.stp)|*.step;*.stp|All Files (*.*)|*.*",
                Title = "Select Bent Tube or STEP Assembly (AP203 / AP214 / AP242)"
            };
            if (dialog.ShowDialog() == true)
            {
                await _viewModel.SelectInputAsync(dialog.FileName, autoPreview: true);
                if (!_viewModel.IsAssemblyMode && (_viewModel.CanUnbend || _viewModel.IsCurrentTargetSolidCoreOrigin))
                    await _viewModel.ConvertAllAndCacheAsync();
            }
        }

        private async void OnConvertAllClick(object sender, RoutedEventArgs e)
        {
            if (_viewModel != null)
                await _viewModel.ConvertAllAndCacheAsync();
        }

        private void OnResetSessionCacheClick(object sender, RoutedEventArgs e)
        {
            _viewModel?.ResetSessionCache();
        }

        private void OnShowFullFrameClick(object sender, RoutedEventArgs e)
        {
            if (_viewModel == null) return;
            _viewModel.DeselectAssemblySelection();
        }

        private async void OnYbcEndAClick(object sender, RoutedEventArgs e)
        {
            if (_viewModel != null)
                await _viewModel.SetDatumAndAutoConvertAsync("A", _viewModel.AngularOffsetDegrees);
        }

        private async void OnYbcEndBClick(object sender, RoutedEventArgs e)
        {
            if (_viewModel != null)
                await _viewModel.SetDatumAndAutoConvertAsync("B", _viewModel.AngularOffsetDegrees);
        }

        private async void OnYbcPresetOffsetClick(object sender, RoutedEventArgs e)
        {
            if (_viewModel == null) return;
            if (sender is Button btn && btn.Tag != null &&
                double.TryParse(btn.Tag.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var deg))
            {
                await _viewModel.SetDatumAndAutoConvertAsync(_viewModel.StartEndId, deg);
            }
        }

        private void OnPresetWallClick(object sender, RoutedEventArgs e)
        {
            if (_viewModel == null) return;
            if (sender is Button btn && btn.Tag != null)
            {
                _viewModel.AssumedWallText = btn.Tag.ToString();
            }
        }

        private async void OnApplyWallSelectedClick(object sender, RoutedEventArgs e)
        {
            if (_viewModel == null) return;
            await _viewModel.ApplyAssumedWallToSelectedAsync();
            if (!_viewModel.HasError && _viewModel.IsAssemblyMode && _viewModel.SelectedAssemblySolidIndex.HasValue)
                await _viewModel.SelectAndAutoConvertSolidAsync(_viewModel.SelectedAssemblySolidIndex.Value);
            else if (!_viewModel.HasError && !_viewModel.IsAssemblyMode && _viewModel.CanUnbend)
                await _viewModel.ConvertAllAndCacheAsync();
        }

        private async void OnApplyWallAllClick(object sender, RoutedEventArgs e)
        {
            if (_viewModel != null)
                await _viewModel.ApplyAssumedWallToAllWarningsAsync();
        }

        private async void OnResetWallOverridesClick(object sender, RoutedEventArgs e)
        {
            if (_viewModel != null)
                await _viewModel.ResetAssumedWallOverridesAsync();
        }

        private async void OnCancelClick(object sender, RoutedEventArgs e)
        {
            if (_viewModel != null)
                await _viewModel.CancelActiveJobAsync();
        }

        private async void OnExportPackageClick(object sender, RoutedEventArgs e)
        {
            if (_viewModel == null || !_viewModel.CanExportAssemblyPackage) return;
            var dialog = new SaveFileDialog
            {
                Filter = "Assembly Cut-List BOM CSV (*.csv)|*.csv|All Files (*.*)|*.*",
                Title = "Select Output Folder for Manufacturing Package (.step + .CalYBC.json + .csv)",
                InitialDirectory = Directory.Exists(_viewModel.OutputDirectory) ? _viewModel.OutputDirectory : null,
                FileName = "Assembly_CutList_BOM.csv"
            };
            if (dialog.ShowDialog() == true)
            {
                string targetFolder = Path.GetDirectoryName(dialog.FileName);
                try
                {
                    await _viewModel.ExportAssemblyPackageAsync(targetFolder);
                }
                catch (Exception ex)
                {
                    MessageBox.Show(ex.Message, "Package Export Blocked", MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            }
        }

        private void OnSaveStepClick(object sender, RoutedEventArgs e)
        {
            if (_viewModel == null || !_viewModel.CanExportStep) return;
            string defaultName = !string.IsNullOrEmpty(_viewModel.LatestPackage?.OutputStepPath)
                ? Path.GetFileName(_viewModel.LatestPackage.OutputStepPath)
                : "straight_" + Path.GetFileNameWithoutExtension(_viewModel.InputPath) + ".step";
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
            string defaultYbcName = "CalYBC.json";
            if (_viewModel.CanExportStep && !string.IsNullOrEmpty(_viewModel.LatestPackage?.OutputStepPath))
            {
                defaultYbcName = Path.GetFileNameWithoutExtension(_viewModel.LatestPackage.OutputStepPath) + ".CalYBC.json";
            }
            else if (_viewModel.IsAssemblyMode && _viewModel.SelectedAssemblyItem != null)
            {
                int qty = Math.Max(1, _viewModel.SelectedAssemblyItem.BomQuantity);
                string rawPart = _viewModel.SelectedAssemblyItem.CleanPartName ?? "tube";
                char[] invalidChars = Path.GetInvalidFileNameChars();
                var safeChars = rawPart.Trim().ToCharArray();
                for (int c = 0; c < safeChars.Length; c++)
                {
                    if (Array.IndexOf(invalidChars, safeChars[c]) >= 0 || safeChars[c] == '/' || safeChars[c] == '\\')
                        safeChars[c] = '_';
                }
                string safePart = new string(safeChars).Trim(' ', '.');
                if (string.IsNullOrEmpty(safePart))
                    safePart = "tube";

                defaultYbcName = string.Format(
                    CultureInfo.InvariantCulture,
                    "{0}_Qty{1}_{2}_deg{3:0.###}.CalYBC.json",
                    safePart,
                    qty,
                    _viewModel.StartEndId,
                    _viewModel.AngularOffsetDegrees);
            }
            var dialog = new SaveFileDialog
            {
                Filter = "G60BMT / readstep CalYBC JSON (*.json)|*.json|YBC Schedule CSV (*.csv)|*.csv",
                Title = "Export YBC Bending Schedule (.json / .csv)",
                FileName = defaultYbcName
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
            DataGridCell clickedCell = null;
            DataGridRow clickedRow = null;
            while (dep != null && clickedRow == null)
            {
                if (clickedCell == null && dep is DataGridCell c)
                    clickedCell = c;
                if (dep is DataGridRow r)
                {
                    clickedRow = r;
                    break;
                }
                dep = (dep is Visual || dep is System.Windows.Media.Media3D.Visual3D)
                    ? VisualTreeHelper.GetParent(dep)
                    : LogicalTreeHelper.GetParent(dep);
            }

            if (clickedRow != null && clickedRow.Item is YbcRowViewItem item)
            {
                var scope = ResolveColumnHighlightScope(clickedCell?.Column?.DisplayIndex);
                _viewModel.ToggleYbcHighlight(item, scope);
                SyncDataGridSelection(_viewModel.SelectedYbcRow);
                YbcDataGrid.Focus();
                e.Handled = true;
            }
        }

        internal static YbcHighlightScope ResolveColumnHighlightScope(int? displayIndex)
        {
            if (!displayIndex.HasValue)
                return YbcHighlightScope.StepBoth;
            switch (displayIndex.Value)
            {
                case 1: // Y — Feed (mm)
                    return YbcHighlightScope.FeedOnly;
                case 2: // B — Bend (°)
                case 4: // Larc (mm)
                case 5: // CLR / R (mm)
                    return YbcHighlightScope.BendOnly;
                default: // Step #, C — Rotate, Developed Station, Notes
                    return YbcHighlightScope.StepBoth;
            }
        }

        private void OnFitBothClick(object sender, RoutedEventArgs e)
        {
            FitBothViewports();
        }

        private void OnFitAssemblyClick(object sender, RoutedEventArgs e)
        {
            _sourcePresenter.FitAssemblyBounds();
        }

        private void SyncAssemblyListSelection(AssemblyItemViewItem expected)
        {
            if (AssemblyItemsListBox == null) return;
            object target = (expected != null && _viewModel != null && _viewModel.FilteredAssemblyItems.Contains(expected))
                ? expected
                : null;
            if (ReferenceEquals(AssemblyItemsListBox.SelectedItem, target))
                return;
            _syncingAssemblySelection = true;
            try
            {
                AssemblyItemsListBox.SelectedItem = target;
            }
            finally
            {
                _syncingAssemblySelection = false;
            }
        }

        private async void OnAssemblyListBoxSelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_syncingAssemblySelection || _viewModel == null)
                return;
            if (AssemblyItemsListBox.SelectedItem is AssemblyItemViewItem item)
            {
                await _viewModel.SelectAndAutoConvertSolidAsync(item.SolidIndex);
            }
        }

        private async void OnAssemblyListBoxPreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (_syncingAssemblySelection || _viewModel == null)
                return;

            var dep = e.OriginalSource as DependencyObject;
            ListBoxItem clickedItem = null;
            while (dep != null && !ReferenceEquals(dep, AssemblyItemsListBox))
            {
                if (dep is ScrollBar || dep is Thumb || dep is RepeatButton)
                    return;
                if (clickedItem == null && dep is ListBoxItem lbi)
                    clickedItem = lbi;
                dep = (dep is Visual || dep is System.Windows.Media.Media3D.Visual3D)
                    ? VisualTreeHelper.GetParent(dep)
                    : LogicalTreeHelper.GetParent(dep);
            }

            if (clickedItem?.DataContext is AssemblyItemViewItem item &&
                (!item.IsCachedInSession || !_viewModel.ShowYbcDrawer || _viewModel.SelectedAssemblySolidIndex != item.SolidIndex))
            {
                await _viewModel.SelectAndAutoConvertSolidAsync(item.SolidIndex);
            }
        }

        private async void OnForceInspectMenuItemClick(object sender, RoutedEventArgs e)
        {
            if (_viewModel == null) return;
            if (sender is MenuItem mi)
            {
                var item = (mi.DataContext as AssemblyItemViewItem)
                    ?? (((mi.Parent as ContextMenu)?.PlacementTarget as FrameworkElement)?.DataContext as AssemblyItemViewItem);
                if (item != null)
                    await _viewModel.ForceInspectAsTubeAsync(item.SolidIndex);
            }
        }

        private async void OnPresenterAssemblyTubeSelected(object sender, int solidIndex)
        {
            if (_viewModel != null && _viewModel.IsAssemblyMode && solidIndex >= 0)
            {
                await _viewModel.SelectAndAutoConvertSolidAsync(solidIndex);
                if (_viewModel.SelectedAssemblyItem != null && _viewModel.FilteredAssemblyItems.Contains(_viewModel.SelectedAssemblyItem))
                    AssemblyItemsListBox.ScrollIntoView(_viewModel.SelectedAssemblyItem);
            }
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

        private async void OnPresenterStartEndSelected(object sender, string endId)
        {
            if (_viewModel == null || (endId != "A" && endId != "B"))
                return;
            if (_viewModel.ShowYbcDrawer)
                await _viewModel.SetDatumAndAutoConvertAsync(endId, _viewModel.AngularOffsetDegrees);
            else
                _viewModel.StartEndId = endId;
        }

        private void OnPresenterSegmentSelected(object sender, int segmentIndex)
        {
            if (_viewModel == null) return;
            if (_viewModel.SelectSegmentByIndex(segmentIndex))
            {
                SyncDataGridSelection(_viewModel.SelectedYbcRow);
                if (_viewModel.SelectedYbcRow != null)
                    YbcDataGrid.ScrollIntoView(_viewModel.SelectedYbcRow);
            }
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
