using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Data;
using Tube.Contracts;
using Tube.Transport;

namespace Tube.Wpf
{
    public sealed class BudgetStageItem
    {
        public string StageName { get; set; }
        public string BoundText { get; set; }
        public string StatusText { get; set; }
        public string Note { get; set; }
    }

    public sealed class TubePanelViewModel : INotifyPropertyChanged, IDisposable
    {
        private readonly ITubeSessionFactory _sessionFactory;
        private readonly int _pollIntervalMs;
        private readonly SemaphoreSlim _jobTransitionLock = new SemaphoreSlim(1, 1);
        private readonly SemaphoreSlim _clientLock = new SemaphoreSlim(1, 1);
        private readonly object _disposeSync = new object();
        private readonly CancellationTokenSource _disposeCts = new CancellationTokenSource();
        private readonly object _collectionSync = new object();

        private ITubeJobClient _client;
        private CancellationTokenSource _activePollCts;
        private string _activeJobId;
        private int _runGeneration;
        private int _disposedFlag;

        private string _sourcePreviewInputSha256;
        private int? _sourcePreviewAssemblySolidIndex;
        private string _sourcePreviewStartEndId;
        private double _sourcePreviewOffsetDegrees;

        private string _inputPath = string.Empty;
        private string _outputDirectory;
        private string _startEndId = "A";
        private double _angularOffsetDegrees;
        private string _angularOffsetText = "0";
        private bool _auditClosedReferences;
        private string _activeViewSpace = "Source";
        private bool _showWireframeOverlay;
        private bool _showBendLabels = true;
        private bool _showGhostContext = true;

        private bool _isBusy;
        private string _currentStateText = "Idle";
        private string _statusMessage = "Select an AP203 / AP214 / AP242 STEP file to begin.";
        private string _errorMessage = string.Empty;

        private string _certificationBadgeText = "Awaiting Job";
        private string _composedBoundText = "—";
        private string _faceCoverageText = "—";
        private string _dimensionsSummaryText = "—";
        private string _tubeOdIdSummaryText = "OD — / ID — mm";
        private string _tubeWallSummaryText = "Wall — mm";
        private string _tubeCutBadgeText = "Awaiting STEP";
        private string _ybcSummaryText = "Load a STEP bent tube or assembly to compute YBC schedule.";
        private string _limitationsText = string.Empty;

        private sealed class CachedBatchStraightItem
        {
            public string JobId;
            public string InputPath;
            public string InputSha256;
            public int RepresentativeSolidIndex;
            public string BomGroupId;
            public string StartEndId;
            public double AngularOffsetDegrees;
            public bool IsSolidCoreOrigin;
            public double? AssumedWallThicknessMm;
            public BatchUnbendItemResultDto BatchDto;
            public PreviewArtifact StraightPreview;
        }

        private sealed class CachedSourcePreviewEntry
        {
            public string InputPath;
            public string InputSha256;
            public int? SolidIndex;
            public string StartEndId;
            public double AngularOffsetDegrees;
            public double? AssumedWallThicknessMm;
            public PreviewArtifact SourcePreview;
        }

        private readonly string _sessionStagingDirectory;
        private readonly List<CachedSourcePreviewEntry> _sessionSourcePreviews = new List<CachedSourcePreviewEntry>();
        private readonly List<CachedBatchStraightItem> _sessionConvertedHistory = new List<CachedBatchStraightItem>();

        private PreviewArtifact _sourcePreview;
        private PreviewArtifact _straightPreview;
        private PreviewArtifact _assemblyContextPreview;
        private AssemblyManifestDto _assemblyManifest;
        private int? _selectedAssemblySolidIndex;
        private int? _singleSolidAssemblyIndex;
        private readonly HashSet<int> _forceOverrideSolidIndices = new HashSet<int>();
        private readonly Dictionary<int, double> _assumedWallOverrides = new Dictionary<int, double>();
        private double? _singlePartAssumedWallMm;
        private bool _isSinglePartSolidCoreOrigin;
        private string _assumedWallText = "2.0";
        private readonly Dictionary<int, CachedBatchStraightItem> _batchStraightBySolid = new Dictionary<int, CachedBatchStraightItem>();
        private readonly Dictionary<string, CachedBatchStraightItem> _batchStraightByBomGroup = new Dictionary<string, CachedBatchStraightItem>(StringComparer.OrdinalIgnoreCase);
        private StraightViewportDisplayMode _straightDisplayMode = StraightViewportDisplayMode.SingleTube;
        private AssemblyExplorerFilterMode _assemblyFilterMode = AssemblyExplorerFilterMode.BomUnique;
        private string _assemblySearchText = string.Empty;
        private BatchTargetScopeMode _batchTargetScope = BatchTargetScopeMode.AllBomHollowTubes;
        private string _batchProgressText = string.Empty;
        private BatchUnbendItemResultDto[] _latestBatchResults;
        private string _latestBatchSummaryCsvPath;

        private JobPreparationPackage _latestPackage;
        private YbcRowViewItem _selectedYbcRow;
        private YbcHighlightScope _selectedHighlightScope = YbcHighlightScope.None;

        private bool _exportAlignedWithCurrentInputs;
        private bool _ybcAlignedWithCurrentInputs;
        private string _lastYbcInputSha256;
        private int? _lastYbcAssemblySolidIndex;
        private string _lastYbcStartEndId;
        private double _lastOuterDiameterMm;
        private double _lastInnerDiameterMm;
        private double _lastDevelopedLengthMm;

        public event PropertyChangedEventHandler PropertyChanged;
        public event EventHandler<JobPreparationPackage> OutputReady;
        public event EventHandler PreviewChanged;
        public event EventHandler OverlayStateChanged;

        public ObservableCollection<CarrierSegmentSummary> CarrierSegments { get; } = new ObservableCollection<CarrierSegmentSummary>();
        public ObservableCollection<YbcRowViewItem> YbcRows { get; } = new ObservableCollection<YbcRowViewItem>();
        public ObservableCollection<BudgetStageItem> BudgetStages { get; } = new ObservableCollection<BudgetStageItem>();
        public ObservableCollection<AssemblyItemViewItem> AllAssemblyItems { get; } = new ObservableCollection<AssemblyItemViewItem>();
        public ObservableCollection<AssemblyItemViewItem> FilteredAssemblyItems { get; } = new ObservableCollection<AssemblyItemViewItem>();

        public TubePanelViewModel(ITubeSessionFactory sessionFactory, string defaultOutputDirectory, int pollIntervalMs = 15)
        {
            _sessionFactory = sessionFactory ?? throw new ArgumentNullException(nameof(sessionFactory));
            _outputDirectory = string.IsNullOrWhiteSpace(defaultOutputDirectory)
                ? Path.Combine(Path.GetTempPath(), "TubeWorks", "output")
                : Path.GetFullPath(defaultOutputDirectory);
            _sessionStagingDirectory = Path.Combine(
                Path.GetTempPath(),
                "TubeWorks",
                "session-cache-" + Guid.NewGuid().ToString("N").Substring(0, 12));
            _pollIntervalMs = Math.Max(2, pollIntervalMs);

            BindingOperations.EnableCollectionSynchronization(CarrierSegments, _collectionSync);
            BindingOperations.EnableCollectionSynchronization(YbcRows, _collectionSync);
            BindingOperations.EnableCollectionSynchronization(BudgetStages, _collectionSync);
            BindingOperations.EnableCollectionSynchronization(AllAssemblyItems, _collectionSync);
            BindingOperations.EnableCollectionSynchronization(FilteredAssemblyItems, _collectionSync);
        }

        public async Task WarmUpAsync(CancellationToken cancellation = default)
        {
            await EnsureClientAsync(cancellation).ConfigureAwait(false);
        }

        public void WarmUpInBackground()
        {
            if (Volatile.Read(ref _disposedFlag) != 0)
                return;
            _ = Task.Run(async () =>
            {
                try
                {
                    await WarmUpAsync().ConfigureAwait(false);
                }
                catch
                {
                    // Silent background warm-up: any real failure surfaces cleanly when user submits a job.
                }
            });
        }

        public string InputPath
        {
            get => _inputPath;
            private set
            {
                if (_inputPath == value) return;
                _inputPath = value ?? string.Empty;
                InvalidateAlignedExport(invalidateYbc: true);
                OnPropertyChanged();
                OnPropertyChanged(nameof(HasInputLoaded));
                OnPropertyChanged(nameof(LoadedBadgeText));
                OnPropertyChanged(nameof(CanPreviewDatum));
                OnPropertyChanged(nameof(CanUnbend));
                OnPropertyChanged(nameof(StraightEmptyOverlayDetail));
            }
        }

        public string OutputDirectory
        {
            get => _outputDirectory;
            set
            {
                if (string.IsNullOrWhiteSpace(value) || _outputDirectory == value) return;
                _outputDirectory = Path.GetFullPath(value);
                OnPropertyChanged();
            }
        }

        public string StartEndId
        {
            get => _startEndId;
            set
            {
                var normalized = value == "B" ? "B" : "A";
                if (_startEndId == normalized) return;
                _startEndId = normalized;
                SelectedYbcRow = null;
                InvalidateAlignedExport(invalidateYbc: true);
                if (!_isBusy && !string.IsNullOrWhiteSpace(_inputPath) && File.Exists(_inputPath))
                {
                    CertificationBadgeText = "START END CHANGED (AWAITING REFRESH / UNBEND)";
                    StatusMessage = string.Format(
                        CultureInfo.InvariantCulture,
                        "Start End changed to {0} — click '↻ Refresh Bent Datum & YBC Preview' or '▶ Unbend & Verify AP203'.",
                        _startEndId);
                    if (YbcRows.Count > 0)
                    {
                        YbcSummaryText = string.Format(
                            CultureInfo.InvariantCulture,
                            "Pending refresh for Start End {0} @ {1:0.###}° — click Refresh or Unbend to update YBC schedule.",
                            _startEndId,
                            _angularOffsetDegrees);
                    }
                }
                OnPropertyChanged();
                OnPropertyChanged(nameof(IsStartEndA));
                OnPropertyChanged(nameof(IsStartEndB));
                OnPropertyChanged(nameof(StraightEmptyOverlayDetail));
                PreviewChanged?.Invoke(this, EventArgs.Empty);
            }
        }

        public bool IsStartEndA
        {
            get => _startEndId == "A";
            set { if (value) StartEndId = "A"; }
        }

        public bool IsStartEndB
        {
            get => _startEndId == "B";
            set { if (value) StartEndId = "B"; }
        }

        public double AngularOffsetDegrees
        {
            get => _angularOffsetDegrees;
            set
            {
                if (double.IsNaN(value) || double.IsInfinity(value)) return;
                if (Math.Abs(_angularOffsetDegrees - value) <= 1e-12) return;
                _angularOffsetDegrees = value;
                _angularOffsetText = value.ToString("0.###", CultureInfo.InvariantCulture);
                InvalidateAlignedExport(invalidateYbc: false);
                NotifyClockingOffsetChanged();
                OnPropertyChanged();
                OnPropertyChanged(nameof(AngularOffsetText));
                OnPropertyChanged(nameof(StraightEmptyOverlayDetail));
                PreviewChanged?.Invoke(this, EventArgs.Empty);
            }
        }

        public string AngularOffsetText
        {
            get => _angularOffsetText;
            set
            {
                if (_angularOffsetText == value) return;
                _angularOffsetText = value ?? "0";
                OnPropertyChanged();
                if (double.TryParse(_angularOffsetText, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed) &&
                    !double.IsNaN(parsed) && !double.IsInfinity(parsed))
                {
                    if (Math.Abs(_angularOffsetDegrees - parsed) > 1e-12)
                    {
                        _angularOffsetDegrees = parsed;
                        InvalidateAlignedExport(invalidateYbc: false);
                        NotifyClockingOffsetChanged();
                        OnPropertyChanged(nameof(AngularOffsetDegrees));
                        OnPropertyChanged(nameof(StraightEmptyOverlayDetail));
                        PreviewChanged?.Invoke(this, EventArgs.Empty);
                    }
                }
            }
        }

        public bool AuditClosedReferences
        {
            get => _auditClosedReferences;
            set
            {
                if (_auditClosedReferences == value) return;
                _auditClosedReferences = value;
                if (_auditClosedReferences &&
                    _exportAlignedWithCurrentInputs &&
                    _latestPackage != null &&
                    !_latestPackage.ComposedErrorUpperBoundMm.HasValue)
                {
                    InvalidateAlignedExport(invalidateYbc: false);
                    if (!_isBusy)
                    {
                        CertificationBadgeText = "P11H AUDIT ENABLED (AWAITING AUDITED UNBEND)";
                        StatusMessage = "P11H Closed-Reference Homotopy Audit enabled — click '▶ Unbend & Verify AP203' to evaluate full 5-stage bound.";
                    }
                    PreviewChanged?.Invoke(this, EventArgs.Empty);
                }
                OnPropertyChanged();
            }
        }

        public string ActiveViewSpace
        {
            get => _activeViewSpace;
            set => SetActiveViewSpaceCore(value, raisePreviewChanged: true);
        }

        private void SetActiveViewSpaceCore(string value, bool raisePreviewChanged)
        {
            var normalized = value == "Straight" ? "Straight" : "Source";
            if (_activeViewSpace == normalized) return;
            _activeViewSpace = normalized;
            OnPropertyChanged(nameof(ActiveViewSpace));
            OnPropertyChanged(nameof(IsSourceViewActive));
            OnPropertyChanged(nameof(IsStraightViewActive));
            OnPropertyChanged(nameof(ActivePreview));
            if (raisePreviewChanged)
                PreviewChanged?.Invoke(this, EventArgs.Empty);
        }

        public bool IsSourceViewActive
        {
            get => _activeViewSpace == "Source";
            set { if (value) ActiveViewSpace = "Source"; }
        }

        public bool IsStraightViewActive
        {
            get => _activeViewSpace == "Straight";
            set { if (value) ActiveViewSpace = "Straight"; }
        }

        public bool ShowWireframeOverlay
        {
            get => _showWireframeOverlay;
            set
            {
                if (_showWireframeOverlay == value) return;
                _showWireframeOverlay = value;
                OnPropertyChanged();
                OverlayStateChanged?.Invoke(this, EventArgs.Empty);
            }
        }

        public bool ShowBendLabels
        {
            get => _showBendLabels;
            set
            {
                if (_showBendLabels == value) return;
                _showBendLabels = value;
                OnPropertyChanged();
                OverlayStateChanged?.Invoke(this, EventArgs.Empty);
            }
        }

        public bool ShowGhostContext
        {
            get => _showGhostContext;
            set
            {
                if (_showGhostContext == value) return;
                _showGhostContext = value;
                OnPropertyChanged();
                OverlayStateChanged?.Invoke(this, EventArgs.Empty);
            }
        }

        public AssemblyManifestDto AssemblyManifest => _assemblyManifest;
        public PreviewArtifact AssemblyContextPreview => _assemblyContextPreview;
        public int? SelectedAssemblySolidIndex => _selectedAssemblySolidIndex;
        public bool IsAssemblyMode => _assemblyManifest != null && _assemblyManifest.TotalSolidCount > 1;
        private int? EffectiveJobSolidIndex => IsAssemblyMode ? _selectedAssemblySolidIndex : _singleSolidAssemblyIndex;
        public string InputCardHeaderText => IsAssemblyMode
            ? "1. INPUT STEP ASSEMBLY / MULTI-BODY"
            : "1. INPUT BENT TUBE (AP203 CLASSIC)";

        public string AssemblySummaryText => _assemblyManifest == null
            ? string.Empty
            : string.Format(
                CultureInfo.InvariantCulture,
                "{0} Solids  •  {1} Tubes ({2} BOM)  •  {3} Warn  •  {4} Ghost",
                _assemblyManifest.TotalSolidCount,
                _assemblyManifest.HollowTubeCount,
                _assemblyManifest.BomGroupCount,
                _assemblyManifest.WarningCount,
                _assemblyManifest.NonTubeCount);

        public string BomTabText => string.Format(CultureInfo.InvariantCulture, "BOM ({0})", _assemblyManifest?.BomGroupCount ?? 0);
        public string AllTubesTabText => string.Format(CultureInfo.InvariantCulture, "Tubes ({0})", _assemblyManifest?.HollowTubeCount ?? 0);
        public string WarningsTabText => string.Format(CultureInfo.InvariantCulture, "⚠ Warn ({0})", _assemblyManifest?.WarningCount ?? 0);
        public string NonTubesTabText => string.Format(CultureInfo.InvariantCulture, "Ghost ({0})", _assemblyManifest?.NonTubeCount ?? 0);

        public AssemblyExplorerFilterMode AssemblyFilterMode
        {
            get => _assemblyFilterMode;
            set
            {
                if (_assemblyFilterMode == value) return;
                _assemblyFilterMode = value;
                RebuildFilteredAssemblyItems();
                OnPropertyChanged();
                OnPropertyChanged(nameof(IsFilterBomActive));
                OnPropertyChanged(nameof(IsFilterAllTubesActive));
                OnPropertyChanged(nameof(IsFilterWarningsActive));
                OnPropertyChanged(nameof(IsFilterNonTubesActive));
            }
        }

        public bool IsFilterBomActive
        {
            get => _assemblyFilterMode == AssemblyExplorerFilterMode.BomUnique;
            set { if (value) AssemblyFilterMode = AssemblyExplorerFilterMode.BomUnique; }
        }

        public bool IsFilterAllTubesActive
        {
            get => _assemblyFilterMode == AssemblyExplorerFilterMode.AllHollowTubes;
            set { if (value) AssemblyFilterMode = AssemblyExplorerFilterMode.AllHollowTubes; }
        }

        public bool IsFilterWarningsActive
        {
            get => _assemblyFilterMode == AssemblyExplorerFilterMode.WarningsOnly;
            set { if (value) AssemblyFilterMode = AssemblyExplorerFilterMode.WarningsOnly; }
        }

        public bool IsFilterNonTubesActive
        {
            get => _assemblyFilterMode == AssemblyExplorerFilterMode.NonTubesOnly;
            set { if (value) AssemblyFilterMode = AssemblyExplorerFilterMode.NonTubesOnly; }
        }

        public string AssemblySearchText
        {
            get => _assemblySearchText;
            set
            {
                var next = value ?? string.Empty;
                if (_assemblySearchText == next) return;
                _assemblySearchText = next;
                RebuildFilteredAssemblyItems();
                OnPropertyChanged();
            }
        }

        public BatchTargetScopeMode BatchTargetScope
        {
            get => _batchTargetScope;
            set
            {
                if (_batchTargetScope == value) return;
                _batchTargetScope = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(BatchTargetScopeIndex));
                OnPropertyChanged(nameof(CanRunBatchUnbend));
                OnPropertyChanged(nameof(BatchButtonText));
            }
        }

        public int BatchTargetScopeIndex
        {
            get => (int)_batchTargetScope;
            set => BatchTargetScope = value == 1 ? BatchTargetScopeMode.BentBomTubesOnly : BatchTargetScopeMode.AllBomHollowTubes;
        }

        public string BatchProgressText
        {
            get => _batchProgressText;
            private set
            {
                if (_batchProgressText == value) return;
                _batchProgressText = value ?? string.Empty;
                OnPropertyChanged();
                OnPropertyChanged(nameof(HasBatchProgress));
            }
        }

        public bool HasBatchProgress => !string.IsNullOrEmpty(_batchProgressText);
        public BatchUnbendItemResultDto[] LatestBatchResults => _latestBatchResults;
        public string LatestBatchSummaryCsvPath => _latestBatchSummaryCsvPath;
        public bool CanRunBatchUnbend => !_isBusy && IsAssemblyMode && ResolveBatchTargetIndices().Length > 0;
        public string BatchButtonText
        {
            get
            {
                int count = ResolveBatchTargetIndices().Length;
                return count > 0
                    ? string.Format(CultureInfo.InvariantCulture, "▶ Batch Unbend ({0})...", count)
                    : "▶ Batch Unbend...";
            }
        }

        public AssemblyItemViewItem SelectedAssemblyItem
        {
            get
            {
                if (!_selectedAssemblySolidIndex.HasValue) return null;
                int idx = _selectedAssemblySolidIndex.Value;
                lock (_collectionSync)
                {
                    for (int i = 0; i < AllAssemblyItems.Count; i++)
                        if (AllAssemblyItems[i].SolidIndex == idx)
                            return AllAssemblyItems[i];
                }
                return null;
            }
        }

        public YbcRowViewItem SelectedYbcRow
        {
            get => _selectedYbcRow;
            set
            {
                if (value == null)
                {
                    SetYbcHighlightCore(null, YbcHighlightScope.None);
                    return;
                }
                var defaultScope = value.IsTerminalStraight ? YbcHighlightScope.FeedOnly : YbcHighlightScope.StepBoth;
                SetYbcHighlightCore(value, defaultScope);
            }
        }

        public YbcHighlightScope SelectedHighlightScope
        {
            get => _selectedHighlightScope;
            set
            {
                if (_selectedYbcRow == null || value == YbcHighlightScope.None)
                {
                    SetYbcHighlightCore(null, YbcHighlightScope.None);
                    return;
                }
                SetYbcHighlightCore(_selectedYbcRow, value);
            }
        }

        public int EffectiveHighlightedLineSegmentIndex =>
            _selectedYbcRow != null &&
            (_selectedHighlightScope == YbcHighlightScope.StepBoth || _selectedHighlightScope == YbcHighlightScope.FeedOnly)
                ? _selectedYbcRow.LineSegmentPositionIndex
                : -1;

        public int EffectiveHighlightedArcSegmentIndex =>
            _selectedYbcRow != null &&
            !_selectedYbcRow.IsTerminalStraight &&
            (_selectedHighlightScope == YbcHighlightScope.StepBoth || _selectedHighlightScope == YbcHighlightScope.BendOnly)
                ? _selectedYbcRow.ArcSegmentPositionIndex
                : -1;

        public string ActiveFeedLabelText
        {
            get
            {
                var r = _selectedYbcRow;
                if (r == null || EffectiveHighlightedLineSegmentIndex < 0)
                    return null;
                return string.Format(
                    CultureInfo.InvariantCulture,
                    "Y{0} ({1} mm)",
                    r.StepNumber,
                    FormatBadgeNumber(r.Y, "0.0", 1));
            }
        }

        public bool HasSelectedYbcRow => _selectedYbcRow != null && _selectedHighlightScope != YbcHighlightScope.None;
        public bool ShowRightHighlightBadge => HasSelectedYbcRow && HasAlignedStraightPreview;

        public string LeftHighlightBadgeText
        {
            get
            {
                var r = _selectedYbcRow;
                if (r == null || _selectedHighlightScope == YbcHighlightScope.None) return string.Empty;

                if (_selectedHighlightScope == YbcHighlightScope.FeedOnly)
                {
                    if (r.IsTerminalStraight)
                    {
                        return string.Format(
                            CultureInfo.InvariantCulture,
                            "Selected Feed Y{0} (Final Straight): Y = {1} mm",
                            r.StepNumber,
                            FormatBadgeNumber(r.Y, "0.00", 2));
                    }
                    return string.Format(
                        CultureInfo.InvariantCulture,
                        "Selected Feed Y{0} (Straight): Y = {1} mm  •  Before Bend #{0} ({2}°)",
                        r.StepNumber,
                        FormatBadgeNumber(r.Y, "0.00", 2),
                        FormatBadgeNumber(r.B, "0.00", 2));
                }

                if (_selectedHighlightScope == YbcHighlightScope.BendOnly && !r.IsTerminalStraight)
                {
                    return string.Format(
                        CultureInfo.InvariantCulture,
                        "Selected Bend B{0}: Angle B = {1}°  •  Arc Larc = {2} mm (CLR {3})  •  Next Rotate C = {4}°",
                        r.StepNumber,
                        FormatBadgeNumber(r.B, "0.00", 2),
                        FormatBadgeNumber(r.Larc, "0.00", 2),
                        FormatBadgeNumber(r.ClrMm, "0.##", 2),
                        FormatBadgeNumber(r.C, "0.00", 2));
                }

                if (r.IsTerminalStraight)
                {
                    return string.Format(
                        CultureInfo.InvariantCulture,
                        "Selected Step #{0}: Final Straight Y = {1} mm",
                        r.StepNumber,
                        FormatBadgeNumber(r.Y, "0.00", 2));
                }
                return string.Format(
                    CultureInfo.InvariantCulture,
                    "Selected Bend #{0}: Feed Y = {1} mm  •  Bend B = {2}° (CLR {3})  •  Next Rotate C = {4}°",
                    r.StepNumber,
                    FormatBadgeNumber(r.Y, "0.00", 2),
                    FormatBadgeNumber(r.B, "0.00", 2),
                    FormatBadgeNumber(r.ClrMm, "0.##", 2),
                    FormatBadgeNumber(r.C, "0.00", 2));
            }
        }

        public string RightHighlightBadgeText
        {
            get
            {
                var r = _selectedYbcRow;
                if (r == null || _selectedHighlightScope == YbcHighlightScope.None) return string.Empty;

                if (_selectedHighlightScope == YbcHighlightScope.FeedOnly)
                {
                    return string.Format(
                        CultureInfo.InvariantCulture,
                        "Straight Feed Y{0} Station: {1} → {2} mm",
                        r.StepNumber,
                        FormatBadgeNumber(r.FeedStartStationMm, "0.00", 2),
                        FormatBadgeNumber(r.FeedEndStationMm, "0.00", 2));
                }

                if (_selectedHighlightScope == YbcHighlightScope.BendOnly && !r.IsTerminalStraight)
                {
                    return string.Format(
                        CultureInfo.InvariantCulture,
                        "Unbent Bend B{0} Station: {1} → {2} mm",
                        r.StepNumber,
                        FormatBadgeNumber(r.BendStartStationMm, "0.00", 2),
                        FormatBadgeNumber(r.BendEndStationMm, "0.00", 2));
                }

                return string.Format(
                    CultureInfo.InvariantCulture,
                    "Developed Station: {0} → {1} mm",
                    FormatBadgeNumber(r.StartStationMm, "0.00", 2),
                    FormatBadgeNumber(r.EndStationMm, "0.00", 2));
            }
        }

        private void SetYbcHighlightCore(YbcRowViewItem row, YbcHighlightScope requestedScope)
        {
            YbcRowViewItem targetRow = row;
            YbcHighlightScope normalizedScope = requestedScope;

            if (targetRow == null || normalizedScope == YbcHighlightScope.None)
            {
                targetRow = null;
                normalizedScope = YbcHighlightScope.None;
            }
            else
            {
                bool hasLine = targetRow.LineSegmentPositionIndex >= 0;
                bool hasArc = !targetRow.IsTerminalStraight && targetRow.ArcSegmentPositionIndex >= 0;
                if (normalizedScope == YbcHighlightScope.BendOnly && !hasArc)
                    normalizedScope = hasLine ? YbcHighlightScope.FeedOnly : YbcHighlightScope.None;
                else if (normalizedScope == YbcHighlightScope.FeedOnly && !hasLine)
                    normalizedScope = hasArc ? YbcHighlightScope.BendOnly : YbcHighlightScope.None;
                else if (normalizedScope == YbcHighlightScope.StepBoth && !hasLine && !hasArc)
                    normalizedScope = YbcHighlightScope.None;

                if (normalizedScope == YbcHighlightScope.None)
                    targetRow = null;
            }

            if (ReferenceEquals(_selectedYbcRow, targetRow) && _selectedHighlightScope == normalizedScope)
                return;

            var previousRow = _selectedYbcRow;
            _selectedYbcRow = targetRow;
            _selectedHighlightScope = normalizedScope;

            if (previousRow != null && !ReferenceEquals(previousRow, targetRow))
                previousRow.ActiveHighlightScope = YbcHighlightScope.None;
            if (targetRow != null)
                targetRow.ActiveHighlightScope = normalizedScope;

            OnPropertyChanged(nameof(SelectedYbcRow));
            OnPropertyChanged(nameof(SelectedHighlightScope));
            OnPropertyChanged(nameof(EffectiveHighlightedLineSegmentIndex));
            OnPropertyChanged(nameof(EffectiveHighlightedArcSegmentIndex));
            OnPropertyChanged(nameof(ActiveFeedLabelText));
            OnPropertyChanged(nameof(HasSelectedYbcRow));
            OnPropertyChanged(nameof(ShowRightHighlightBadge));
            OnPropertyChanged(nameof(LeftHighlightBadgeText));
            OnPropertyChanged(nameof(RightHighlightBadgeText));
            OverlayStateChanged?.Invoke(this, EventArgs.Empty);
        }

        public bool IsBusy
        {
            get => _isBusy;
            private set
            {
                if (_isBusy == value) return;
                _isBusy = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(CanPreviewDatum));
                OnPropertyChanged(nameof(CanUnbend));
                OnPropertyChanged(nameof(CanRunBatchUnbend));
                OnPropertyChanged(nameof(CanApplyWallToSelected));
                OnPropertyChanged(nameof(CanApplyWallToAllWarnings));
                OnPropertyChanged(nameof(CanResetAssumedWalls));
                OnPropertyChanged(nameof(CanCancel));
                OnPropertyChanged(nameof(CanExportStep));
                OnPropertyChanged(nameof(CanExportYbc));
                OnPropertyChanged(nameof(CanConvertAllAndCache));
                OnPropertyChanged(nameof(CanResetSessionCache));
                OnPropertyChanged(nameof(CanExportAssemblyPackage));
                OnPropertyChanged(nameof(LoadedBadgeText));
            }
        }

        public string CurrentStateText
        {
            get => _currentStateText;
            private set { if (_currentStateText != value) { _currentStateText = value; OnPropertyChanged(); } }
        }

        public string StatusMessage
        {
            get => _statusMessage;
            private set { if (_statusMessage != value) { _statusMessage = value; OnPropertyChanged(); } }
        }

        public string ErrorMessage
        {
            get => _errorMessage;
            private set
            {
                if (_errorMessage == value) return;
                _errorMessage = value ?? string.Empty;
                OnPropertyChanged();
                OnPropertyChanged(nameof(HasError));
            }
        }

        public bool HasError => !string.IsNullOrEmpty(_errorMessage);

        public string CertificationBadgeText
        {
            get => _certificationBadgeText;
            private set { if (_certificationBadgeText != value) { _certificationBadgeText = value; OnPropertyChanged(); } }
        }

        public string ComposedBoundText
        {
            get => _composedBoundText;
            private set { if (_composedBoundText != value) { _composedBoundText = value; OnPropertyChanged(); } }
        }

        public string FaceCoverageText
        {
            get => _faceCoverageText;
            private set { if (_faceCoverageText != value) { _faceCoverageText = value; OnPropertyChanged(); } }
        }

        public string DimensionsSummaryText
        {
            get => _dimensionsSummaryText;
            private set { if (_dimensionsSummaryText != value) { _dimensionsSummaryText = value; OnPropertyChanged(); } }
        }

        public string TubeOdIdSummaryText
        {
            get => _tubeOdIdSummaryText;
            private set { if (_tubeOdIdSummaryText != value) { _tubeOdIdSummaryText = value; OnPropertyChanged(); } }
        }

        public string TubeWallSummaryText
        {
            get => _tubeWallSummaryText;
            private set { if (_tubeWallSummaryText != value) { _tubeWallSummaryText = value; OnPropertyChanged(); } }
        }

        public string TubeCutBadgeText
        {
            get => _tubeCutBadgeText;
            private set { if (_tubeCutBadgeText != value) { _tubeCutBadgeText = value; OnPropertyChanged(); } }
        }

        public string YbcSummaryText
        {
            get => _ybcSummaryText;
            private set { if (_ybcSummaryText != value) { _ybcSummaryText = value; OnPropertyChanged(); } }
        }

        public string LimitationsText
        {
            get => _limitationsText;
            private set { if (_limitationsText != value) { _limitationsText = value; OnPropertyChanged(); } }
        }

        public PreviewArtifact SourcePreview => _sourcePreview;
        public PreviewArtifact StraightPreview => _straightPreview;
        public PreviewArtifact ActivePreview => _activeViewSpace == "Straight" ? (_straightPreview ?? _sourcePreview) : (_sourcePreview ?? _straightPreview);
        public JobPreparationPackage LatestPackage => _latestPackage;
        public int ActiveWorkerProcessId => _client?.WorkerProcessId ?? 0;

        public bool HasInputLoaded => !string.IsNullOrWhiteSpace(_inputPath) && File.Exists(_inputPath) && (_sourcePreview != null || _assemblyContextPreview != null);
        public string LoadedBadgeText => HasInputLoaded
            ? (IsAssemblyMode ? string.Format(CultureInfo.InvariantCulture, "✓ {0} Solids", _assemblyManifest.TotalSolidCount) : "✓ Loaded")
            : (_isBusy && !string.IsNullOrWhiteSpace(_inputPath) ? "Loading..." : "No File");
        public bool HasAlignedStraightPreview => _exportAlignedWithCurrentInputs && _straightPreview != null;
        public StraightViewportDisplayMode StraightDisplayMode
        {
            get => _straightDisplayMode;
            set
            {
                if (_straightDisplayMode == value) return;
                _straightDisplayMode = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(IsStraightSingleMode));
                OnPropertyChanged(nameof(IsStraightRackMode));
                OnPropertyChanged(nameof(IsActiveStraightRackView));
                OnPropertyChanged(nameof(StraightViewportHeaderText));
                OnPropertyChanged(nameof(ShowStraightEmptyOverlay));
                PreviewChanged?.Invoke(this, EventArgs.Empty);
            }
        }

        public bool IsStraightSingleMode
        {
            get => _straightDisplayMode == StraightViewportDisplayMode.SingleTube;
            set { if (value) StraightDisplayMode = StraightViewportDisplayMode.SingleTube; }
        }

        public bool IsStraightRackMode
        {
            get => _straightDisplayMode == StraightViewportDisplayMode.BomRack;
            set { if (value) StraightDisplayMode = StraightViewportDisplayMode.BomRack; }
        }

        public IReadOnlyList<StraightRackItem> GetAlignedStraightRackItems()
        {
            if (!IsAssemblyMode || _batchStraightBySolid.Count == 0 || string.IsNullOrWhiteSpace(_inputPath))
                return Array.Empty<StraightRackItem>();

            string fullInput = Path.GetFullPath(_inputPath);
            string knownSha = _sourcePreviewInputSha256 ?? _lastYbcInputSha256;
            var aligned = new List<CachedBatchStraightItem>(_batchStraightBySolid.Count);

            foreach (var entry in _batchStraightBySolid.Values)
            {
                if (entry?.StraightPreview == null || entry.BatchDto == null)
                    continue;
                if (!string.Equals(entry.InputPath, fullInput, StringComparison.OrdinalIgnoreCase))
                    continue;
                if (!string.IsNullOrEmpty(knownSha) && !string.Equals(entry.InputSha256, knownSha, StringComparison.OrdinalIgnoreCase))
                    continue;
                if (!string.Equals(entry.StartEndId, _startEndId, StringComparison.Ordinal))
                    continue;
                if (Math.Abs(entry.AngularOffsetDegrees - _angularOffsetDegrees) > 1e-9)
                    continue;

                double? curWall = GetCurrentEffectiveAssumedWall(entry.RepresentativeSolidIndex);
                if (!NullableWallMatches(entry.AssumedWallThicknessMm, curWall))
                    continue;

                aligned.Add(entry);
            }

            if (aligned.Count == 0)
                return Array.Empty<StraightRackItem>();

            aligned.Sort((a, b) =>
            {
                bool aHasBom = !string.IsNullOrEmpty(a.BomGroupId);
                bool bHasBom = !string.IsNullOrEmpty(b.BomGroupId);
                if (aHasBom != bHasBom) return aHasBom ? -1 : 1;
                if (aHasBom)
                {
                    int aNum = ParseBomGroupNumber(a.BomGroupId);
                    int bNum = ParseBomGroupNumber(b.BomGroupId);
                    if (aNum != bNum) return aNum.CompareTo(bNum);
                    int cmp = StringComparer.OrdinalIgnoreCase.Compare(a.BomGroupId, b.BomGroupId);
                    if (cmp != 0) return cmp;
                }
                return a.RepresentativeSolidIndex.CompareTo(b.RepresentativeSolidIndex);
            });

            var rack = new StraightRackItem[aligned.Count];
            for (int i = 0; i < aligned.Count; i++)
            {
                var c = aligned[i];
                int qty = Math.Max(1, c.BatchDto.Quantity);
                string clean = !string.IsNullOrWhiteSpace(c.BatchDto.CleanPartName)
                    ? c.BatchDto.CleanPartName
                    : ("Solid_" + (c.RepresentativeSolidIndex + 1).ToString(CultureInfo.InvariantCulture));
                string header = !string.IsNullOrEmpty(c.BomGroupId)
                    ? string.Format(CultureInfo.InvariantCulture, "{0} • {1} (×{2})", c.BomGroupId, clean, qty)
                    : string.Format(CultureInfo.InvariantCulture, "[#{0}] {1} (×{2})", c.RepresentativeSolidIndex + 1, clean, qty);

                rack[i] = new StraightRackItem
                {
                    RepresentativeSolidIndex = c.RepresentativeSolidIndex,
                    BomGroupId = c.BomGroupId,
                    CleanPartName = clean,
                    Quantity = qty,
                    HeaderText = header,
                    Artifact = c.StraightPreview
                };
            }
            return rack;
        }

        public int AlignedRackItemCount => GetAlignedStraightRackItems().Count;
        public int CachedBomGroupCount => IsAssemblyMode ? AlignedRackItemCount : (HasAlignedStraightPreview ? 1 : 0);
        public int TotalConvertibleGroupCount
        {
            get
            {
                if (!HasInputLoaded) return 0;
                if (!IsAssemblyMode) return 1;
                int bomCount = _assemblyManifest?.BomGroupCount ?? 0;
                int unassignedId0 = UnassignedSolidCoreWarningCount;
                return Math.Max(bomCount + unassignedId0, ResolveBatchTargetIndices().Length);
            }
        }
        public bool HasSessionCachedItems => CachedBomGroupCount > 0 || _sessionConvertedHistory.Count > 0;
        public bool CanConvertAllAndCache => !_isBusy && HasInputLoaded && (!IsAssemblyMode || TotalConvertibleGroupCount > 0);
        public bool CanResetSessionCache => !_isBusy && HasSessionCachedItems;
        public bool CanExportAssemblyPackage => !_isBusy && IsAssemblyMode && TotalConvertibleGroupCount > 0;
        public string SessionCacheBadgeText => IsAssemblyMode
            ? string.Format(CultureInfo.InvariantCulture, "Session Cache: {0}/{1}", CachedBomGroupCount, TotalConvertibleGroupCount)
            : (HasAlignedStraightPreview ? "Session Cache: Ready" : "Session Cache: 0/1");
        public string ConvertAllButtonText
        {
            get
            {
                if (!IsAssemblyMode)
                    return HasAlignedStraightPreview ? "✓ Converted (+Z Cached)" : "⚡ Convert & Cache (+Z)";
                int cached = CachedBomGroupCount;
                int total = TotalConvertibleGroupCount;
                if (total > 0 && cached >= total && UnassignedSolidCoreWarningCount == 0)
                    return string.Format(CultureInfo.InvariantCulture, "✓ All {0} BOM Cached", total);
                return total > 0
                    ? string.Format(CultureInfo.InvariantCulture, "⚡ Convert All & Cache ({0})", total)
                    : "⚡ Convert All & Cache";
            }
        }
        public string CompactQualityBadgeText => HasError
            ? "⚠ Check Diagnostics"
            : (HasAlignedStraightPreview || IsActiveStraightRackView
                ? (!string.IsNullOrWhiteSpace(FaceCoverageText) && FaceCoverageText != "—"
                    ? "✓ Verified • " + FaceCoverageText
                    : "✓ +Z Ready")
                : (HasInputLoaded ? "Ready to Convert" : "Idle"));
        public bool ShowYbcDrawer => (HasAlignedStraightPreview && YbcRows.Count > 0) || IsActiveStraightRackView;
        public bool HasBatchRackAvailable => IsAssemblyMode && AlignedRackItemCount > 0;
        public bool IsActiveStraightRackView => HasBatchRackAvailable && _straightDisplayMode == StraightViewportDisplayMode.BomRack;
        public string StraightRackButtonText => string.Format(CultureInfo.InvariantCulture, "Rack ({0})", AlignedRackItemCount);
        public string StraightViewportHeaderText => IsActiveStraightRackView
            ? string.Format(CultureInfo.InvariantCulture, "UNBENT BOM RACK (+Z • {0} GROUPS)", AlignedRackItemCount)
            : "UNBENT STRAIGHT TUBE (+Z OUTPUT)";

        public int? ActiveRackRepresentativeSolidIndex
        {
            get
            {
                if (!_selectedAssemblySolidIndex.HasValue || !HasAlignedStraightPreview)
                    return null;
                int sel = _selectedAssemblySolidIndex.Value;
                if (_batchStraightBySolid.ContainsKey(sel))
                    return sel;
                var items = _assemblyManifest?.Items;
                if (items != null && sel >= 0 && sel < items.Length)
                {
                    string bomId = items[sel]?.BomGroupId;
                    if (!string.IsNullOrEmpty(bomId) && _batchStraightByBomGroup.TryGetValue(bomId, out var grp))
                        return grp.RepresentativeSolidIndex;
                }
                return null;
            }
        }

        public bool ShowStraightEmptyOverlay => !HasAlignedStraightPreview && !IsActiveStraightRackView;
        public string StraightEmptyOverlayTitle => "Unbent Straight Tube (+Z) Not Yet Generated";
        public string StraightEmptyOverlayDetail => string.IsNullOrWhiteSpace(_inputPath)
            ? "Select an AP203 / AP214 / AP242 STEP file on the left, then click '▶ Unbend & Verify AP203'."
            : (IsCurrentTargetSolidCoreOrigin && !CanUnbend)
                ? "Outer-skin YBC is ready! Enter Wall t (mm) (or Rod 0) in Card 2 and click Apply to unbend this ID = 0 part."
                : (IsAssemblyMode && (!SelectedAssemblyItem?.IsHollowTube ?? true) && !_forceOverrideSolidIndices.Contains(_selectedAssemblySolidIndex ?? -1) && !(SelectedAssemblyItem?.HasAssumedWall ?? false))
                    ? "Select a recognized hollow tube in the Assembly Explorer (or right-click 'Force Inspect as Tube') to unbend."
                    : string.Format(
                        CultureInfo.InvariantCulture,
                        "Click '▶ Unbend & Verify AP203' to generate the +Z straight solid for Start End {0} @ {1:0.###}°.",
                        _startEndId,
                        _angularOffsetDegrees);

        public bool IsCurrentTargetSolidCoreOrigin => IsAssemblyMode
            ? (SelectedAssemblyItem?.IsSolidCoreOrigin == true)
            : (_isSinglePartSolidCoreOrigin || (_assemblyManifest?.Items != null && _assemblyManifest.Items.Length == 1 && _assemblyManifest.Items[0].IsSolidCoreOrigin));

        public int SolidCoreItemCount
        {
            get
            {
                if (IsAssemblyMode && _assemblyManifest?.Items != null)
                {
                    int c = 0;
                    for (int i = 0; i < _assemblyManifest.Items.Length; i++)
                        if (_assemblyManifest.Items[i] != null && _assemblyManifest.Items[i].IsSolidCoreOrigin)
                            c++;
                    return c;
                }
                return IsCurrentTargetSolidCoreOrigin ? 1 : 0;
            }
        }

        public int UnassignedSolidCoreWarningCount
        {
            get
            {
                if (IsAssemblyMode && _assemblyManifest?.Items != null)
                {
                    int c = 0;
                    for (int i = 0; i < _assemblyManifest.Items.Length; i++)
                        if (_assemblyManifest.Items[i] != null && _assemblyManifest.Items[i].IsSolidCoreOrigin && !_assemblyManifest.Items[i].HasAssumedWall && !_assumedWallOverrides.ContainsKey(_assemblyManifest.Items[i].SolidIndex))
                            c++;
                    return c;
                }
                return (IsCurrentTargetSolidCoreOrigin && !_singlePartAssumedWallMm.HasValue) ? 1 : 0;
            }
        }

        public bool ShowSolidCoreWallPanel => HasInputLoaded && (IsCurrentTargetSolidCoreOrigin || SolidCoreItemCount > 0);

        public string AssumedWallText
        {
            get => _assumedWallText;
            set
            {
                var next = value ?? string.Empty;
                if (_assumedWallText == next) return;
                _assumedWallText = next;
                OnPropertyChanged();
            }
        }

        public bool CanApplyWallToSelected => !_isBusy && HasInputLoaded && IsCurrentTargetSolidCoreOrigin;
        public bool CanApplyWallToAllWarnings => !_isBusy && IsAssemblyMode && SolidCoreItemCount > 0;
        public bool CanResetAssumedWalls => !_isBusy && HasInputLoaded && (_assumedWallOverrides.Count > 0 || _singlePartAssumedWallMm.HasValue);
        public string ApplyAllSolidCoreButtonText => string.Format(CultureInfo.InvariantCulture, "Apply All ID=0 ({0})", SolidCoreItemCount);

        public string SolidCoreWallStatusText
        {
            get
            {
                if (IsCurrentTargetSolidCoreOrigin)
                {
                    double? eff = GetCurrentEffectiveAssumedWall(EffectiveJobSolidIndex);
                    if (eff.HasValue)
                    {
                        return eff.Value > 0.0
                            ? string.Format(CultureInfo.InvariantCulture, "Active ID=0 part: Assumed Wall t = {0:0.###} mm (Ready to Unbend)", eff.Value)
                            : "Active ID=0 part: Solid Rod Mode (t = 0 mm, ID = 0)";
                    }
                    return "Selected CAD part has ID = 0 — assign Wall t (mm) or Rod 0 to enable Unbend & BOM.";
                }
                int total = SolidCoreItemCount;
                int unassigned = UnassignedSolidCoreWarningCount;
                return unassigned > 0
                    ? string.Format(CultureInfo.InvariantCulture, "{0} solid-core (ID=0) part(s) detected ({1} awaiting Wall t).", total, unassigned)
                    : string.Format(CultureInfo.InvariantCulture, "All {0} solid-core (ID=0) part(s) promoted into Tube BOM.", total);
            }
        }

        public bool CanPreviewDatum =>
            !_isBusy &&
            !string.IsNullOrWhiteSpace(_inputPath) &&
            File.Exists(_inputPath) &&
            (!IsAssemblyMode || (SelectedAssemblyItem != null && (
                SelectedAssemblyItem.IsHollowTube ||
                SelectedAssemblyItem.IsSolidCoreOrigin ||
                _forceOverrideSolidIndices.Contains(SelectedAssemblyItem.SolidIndex))));

        public bool CanUnbend =>
            CanPreviewDatum &&
            (IsAssemblyMode
                ? (SelectedAssemblyItem != null && (
                    SelectedAssemblyItem.IsHollowTube ||
                    SelectedAssemblyItem.HasAssumedWall ||
                    _assumedWallOverrides.ContainsKey(SelectedAssemblyItem.SolidIndex) ||
                    _forceOverrideSolidIndices.Contains(SelectedAssemblyItem.SolidIndex)))
                : (!IsCurrentTargetSolidCoreOrigin || _singlePartAssumedWallMm.HasValue));
        public bool CanCancel => _isBusy;
        public bool CanExportStep =>
            !_isBusy &&
            _exportAlignedWithCurrentInputs &&
            _latestPackage != null &&
            !string.IsNullOrEmpty(_latestPackage.OutputStepPath) &&
            File.Exists(_latestPackage.OutputStepPath);

        public bool CanExportYbc =>
            !_isBusy &&
            _ybcAlignedWithCurrentInputs &&
            YbcRows.Count > 0;

        public void ToggleStartEnd() => StartEndId = _startEndId == "A" ? "B" : "A";

        public void SelectYbcRowByIndex(int? rowIndex)
        {
            if (!rowIndex.HasValue || rowIndex.Value < 0 || rowIndex.Value >= YbcRows.Count)
            {
                SelectedYbcRow = null;
                return;
            }
            SelectedYbcRow = YbcRows[rowIndex.Value];
        }

        public void SelectYbcHighlight(YbcRowViewItem row, YbcHighlightScope scope)
        {
            SetYbcHighlightCore(row, scope);
        }

        public void ToggleYbcHighlight(YbcRowViewItem row, YbcHighlightScope scope)
        {
            if (row == null || scope == YbcHighlightScope.None)
            {
                SetYbcHighlightCore(null, YbcHighlightScope.None);
                return;
            }

            // Normalize target scope before comparing so clicking a terminal straight row's B cell toggles FeedOnly cleanly
            var effectiveScope = scope;
            if (effectiveScope == YbcHighlightScope.BendOnly && (row.IsTerminalStraight || row.ArcSegmentPositionIndex < 0))
                effectiveScope = row.LineSegmentPositionIndex >= 0 ? YbcHighlightScope.FeedOnly : YbcHighlightScope.None;
            else if (effectiveScope == YbcHighlightScope.FeedOnly && row.LineSegmentPositionIndex < 0)
                effectiveScope = (!row.IsTerminalStraight && row.ArcSegmentPositionIndex >= 0) ? YbcHighlightScope.BendOnly : YbcHighlightScope.None;

            if (ReferenceEquals(_selectedYbcRow, row) && _selectedHighlightScope == effectiveScope)
                SetYbcHighlightCore(null, YbcHighlightScope.None);
            else
                SetYbcHighlightCore(row, effectiveScope);
        }

        public bool SelectSegmentByIndex(int segmentIndex)
        {
            if (segmentIndex < 0)
                return false;

            for (int i = 0; i < YbcRows.Count; i++)
            {
                var row = YbcRows[i];
                if (row.LineSegmentPositionIndex == segmentIndex)
                {
                    ToggleYbcHighlight(row, YbcHighlightScope.FeedOnly);
                    return true;
                }
                if (!row.IsTerminalStraight && row.ArcSegmentPositionIndex == segmentIndex)
                {
                    ToggleYbcHighlight(row, YbcHighlightScope.BendOnly);
                    return true;
                }
            }
            return false;
        }

        public void ToggleYbcRowSelection(YbcRowViewItem row)
        {
            if (row == null || ReferenceEquals(_selectedYbcRow, row))
                SelectedYbcRow = null;
            else
                SelectedYbcRow = row;
        }

        public void ClearYbcHighlight() => SetYbcHighlightCore(null, YbcHighlightScope.None);

        public async Task SelectInputAsync(string path, bool autoPreview = true)
        {
            if (string.IsNullOrWhiteSpace(path)) return;
            var full = Path.GetFullPath(path);
            if (!File.Exists(full))
            {
                ErrorMessage = "Selected STEP file does not exist: " + full;
                return;
            }

            int selectGen = Interlocked.Increment(ref _runGeneration);
            CancelCurrentPollOnly();
            try
            {
                await _jobTransitionLock.WaitAsync(_disposeCts.Token);
            }
            catch (OperationCanceledException)
            {
                return;
            }

            try
            {
                await CancelActiveWorkerJobLockedAsync();
                if (selectGen != Volatile.Read(ref _runGeneration))
                    return;

                _sourcePreview = null;
                _sourcePreviewInputSha256 = null;
                _sourcePreviewAssemblySolidIndex = null;
                _sourcePreviewStartEndId = null;
                _sourcePreviewOffsetDegrees = 0.0;
                _straightPreview = null;
                _assemblyContextPreview = null;
                _assemblyManifest = null;
                _selectedAssemblySolidIndex = null;
                _singleSolidAssemblyIndex = null;
                _lastYbcAssemblySolidIndex = null;
                _forceOverrideSolidIndices.Clear();
                _assumedWallOverrides.Clear();
                _singlePartAssumedWallMm = null;
                _isSinglePartSolidCoreOrigin = false;
                _sessionSourcePreviews.Clear();
                _sessionConvertedHistory.Clear();
                _batchStraightBySolid.Clear();
                _batchStraightByBomGroup.Clear();
                _straightDisplayMode = StraightViewportDisplayMode.SingleTube;
                _latestBatchResults = null;
                _latestBatchSummaryCsvPath = null;
                BatchProgressText = string.Empty;
                _assemblyFilterMode = AssemblyExplorerFilterMode.BomUnique;
                _assemblySearchText = string.Empty;
                SelectedYbcRow = null;
                lock (_collectionSync)
                {
                    CarrierSegments.Clear();
                    YbcRows.Clear();
                    BudgetStages.Clear();
                    AllAssemblyItems.Clear();
                    FilteredAssemblyItems.Clear();
                }
                CertificationBadgeText = "Input Selected (Unprocessed)";
                ComposedBoundText = "—";
                FaceCoverageText = "—";
                DimensionsSummaryText = "—";
                TubeOdIdSummaryText = "OD — / ID — mm";
                TubeWallSummaryText = "Wall — mm";
                TubeCutBadgeText = "Selected";
                YbcSummaryText = "Resolving YBC bending schedule...";
                LimitationsText = string.Empty;
                ErrorMessage = string.Empty;
                InputPath = full;
                SetActiveViewSpaceCore("Source", raisePreviewChanged: false);
                if (!autoPreview && selectGen == Volatile.Read(ref _runGeneration))
                    IsBusy = false;
                StatusMessage = "Selected: " + Path.GetFileName(full);
                NotifyAssemblyProperties();
                NotifyViewportAlignmentProperties();
            }
            finally
            {
                _jobTransitionLock.Release();
            }

            if (selectGen != Volatile.Read(ref _runGeneration))
                return;

            PreviewChanged?.Invoke(this, EventArgs.Empty);

            if (autoPreview && selectGen == Volatile.Read(ref _runGeneration))
                await InspectInitialInputAsync();
        }

        private async Task InspectInitialInputAsync()
        {
            bool useInspectAssembly = false;
            try
            {
                var client = await EnsureClientAsync(_disposeCts.Token);
                useInspectAssembly = client?.Capabilities?.InspectAssemblyAvailable == true;
            }
            catch
            {
                // Fall through to ExecuteJobCoreAsync which handles client errors uniformly
            }
            await ExecuteJobCoreAsync(useInspectAssembly ? "InspectAssembly" : "PreviewDatum");
        }

        public async Task SelectAssemblySolidAsync(int solidIndex, bool forceTubeOverride = false)
        {
            if (_assemblyManifest == null || _assemblyManifest.Items == null || solidIndex < 0 || solidIndex >= _assemblyManifest.Items.Length)
                return;

            bool hasAlignedPreviewForTarget = _sourcePreview != null && _sourcePreviewAssemblySolidIndex == solidIndex && _ybcAlignedWithCurrentInputs;
            var targetDto = _assemblyManifest.Items[solidIndex];
            bool targetSupportsPreview = targetDto.IsHollowTube || targetDto.IsSolidCoreOrigin;
            if (!forceTubeOverride && _selectedAssemblySolidIndex == solidIndex && (hasAlignedPreviewForTarget || !targetSupportsPreview))
                return;

            if (forceTubeOverride)
                _forceOverrideSolidIndices.Add(solidIndex);

            bool solidChanged = _sourcePreviewAssemblySolidIndex != solidIndex;
            SetSelectedAssemblySolidCore(solidIndex);
            SelectedYbcRow = null;
            _straightPreview = null;
            if (solidChanged)
            {
                _sourcePreview = null;
                _sourcePreviewInputSha256 = null;
                _sourcePreviewAssemblySolidIndex = null;
                lock (_collectionSync)
                {
                    CarrierSegments.Clear();
                    YbcRows.Clear();
                    BudgetStages.Clear();
                }
            }
            ErrorMessage = string.Empty;
            InvalidateAlignedExport(invalidateYbc: true);

            var item = SelectedAssemblyItem;
            bool shouldInspectAsTube = item != null && (item.IsHollowTube || item.IsSolidCoreOrigin || _forceOverrideSolidIndices.Contains(solidIndex));
            if (!shouldInspectAsTube)
            {
                int skipGen = Interlocked.Increment(ref _runGeneration);
                CancelCurrentPollOnly();
                try
                {
                    await _jobTransitionLock.WaitAsync(_disposeCts.Token);
                    try
                    {
                        await CancelActiveWorkerJobLockedAsync();
                    }
                    finally
                    {
                        _jobTransitionLock.Release();
                    }
                }
                catch (OperationCanceledException)
                {
                    return;
                }
                if (skipGen != Volatile.Read(ref _runGeneration))
                    return;

                _sourcePreview = null;
                _sourcePreviewInputSha256 = null;
                _sourcePreviewAssemblySolidIndex = null;
                lock (_collectionSync)
                {
                    CarrierSegments.Clear();
                    YbcRows.Clear();
                    BudgetStages.Clear();
                }

                IsBusy = false;
                SetActiveViewSpaceCore("Source", raisePreviewChanged: false);
                ApplyNonTubeItemSummary(item);
                NotifyAssemblyProperties();
                NotifyViewportAlignmentProperties();
                PreviewChanged?.Invoke(this, EventArgs.Empty);
                return;
            }

            await ExecuteJobCoreAsync("PreviewDatum");
        }

        public Task ForceInspectAsTubeAsync(int solidIndex) => SelectAssemblySolidAsync(solidIndex, forceTubeOverride: true);

        public async Task SelectAndAutoConvertSolidAsync(int solidIndex)
        {
            if (_assemblyManifest == null || _assemblyManifest.Items == null || solidIndex < 0 || solidIndex >= _assemblyManifest.Items.Length)
                return;

            var targetDto = _assemblyManifest.Items[solidIndex];
            bool canAutoConvert = targetDto != null &&
                (targetDto.IsHollowTube || targetDto.IsSolidCoreOrigin || _forceOverrideSolidIndices.Contains(solidIndex));
            if (!canAutoConvert)
            {
                await SelectAssemblySolidAsync(solidIndex);
                return;
            }

            bool keepRackMode = IsStraightRackMode;

            // Seamlessly assign default Wall t when clicking an unassigned solid-core (ID = 0) rod/tube
            if (targetDto.IsSolidCoreOrigin && !targetDto.HasAssumedWall && !_assumedWallOverrides.ContainsKey(solidIndex))
            {
                double defaultWall = ResolveSafeDefaultWallForSolidCore(targetDto.OuterDiameterMm ?? 0.0);
                _assumedWallOverrides[solidIndex] = defaultWall;
            }

            string fullPath = Path.GetFullPath(_inputPath);
            string knownSha = _sourcePreviewInputSha256 ?? _lastYbcInputSha256 ?? ComputeSha256(fullPath);
            double? effWall = GetCurrentEffectiveAssumedWall(solidIndex);

            // Fast 0-worker-submit in-session RAM cache hit when both SourcePreview and +Z Converted entry exist!
            if (TryFindSessionSourcePreview(fullPath, knownSha, solidIndex, _startEndId, _angularOffsetDegrees, effWall, out var cachedSrc) &&
                TryFindSessionConvertedEntry(fullPath, knownSha, solidIndex, _startEndId, _angularOffsetDegrees, effWall, out var cachedConv))
            {
                Interlocked.Increment(ref _runGeneration);
                CancelCurrentPollOnly();

                SetSelectedAssemblySolidCore(solidIndex);
                SelectedYbcRow = null;
                ErrorMessage = string.Empty;

                _sourcePreview = cachedSrc.SourcePreview;
                _sourcePreviewInputSha256 = knownSha;
                _sourcePreviewAssemblySolidIndex = solidIndex;
                _sourcePreviewStartEndId = _startEndId;
                _sourcePreviewOffsetDegrees = _angularOffsetDegrees;

                RebuildActiveDatumBatchCacheFromSessionHistory(fullPath, knownSha, _startEndId, _angularOffsetDegrees);
                ApplyCachedBatchEntryToActiveState(cachedConv, solidIndex, cachedConv.BatchDto?.YbcRows);
                _straightDisplayMode = (keepRackMode && HasBatchRackAvailable)
                    ? StraightViewportDisplayMode.BomRack
                    : StraightViewportDisplayMode.SingleTube;

                StatusMessage = string.Format(
                    CultureInfo.InvariantCulture,
                    "Session Cache hit: {0} (Start End {1} @ {2:0.###}°)",
                    targetDto.CleanPartName ?? ("Solid #" + (solidIndex + 1).ToString(CultureInfo.InvariantCulture)),
                    _startEndId,
                    _angularOffsetDegrees);

                SyncAssemblyItemCacheFlags();
                NotifyAssemblyProperties();
                NotifySolidCoreProperties();
                NotifyViewportAlignmentProperties();
                PreviewChanged?.Invoke(this, EventArgs.Empty);
                return;
            }

            SetSelectedAssemblySolidCore(solidIndex);
            SelectedYbcRow = null;
            ErrorMessage = string.Empty;
            RebuildActiveDatumBatchCacheFromSessionHistory(fullPath, knownSha, _startEndId, _angularOffsetDegrees);

            // If this solid is a BOM twin whose BOM group's +Z straight tube is ALREADY cached, only fetch its 3D SourcePreview via PreviewDatum!
            if (TryFindSessionConvertedEntry(fullPath, knownSha, solidIndex, _startEndId, _angularOffsetDegrees, effWall, out _))
            {
                await ExecuteJobCoreAsync("PreviewDatum", customOutputDirectoryOverride: _sessionStagingDirectory, preserveRackMode: keepRackMode);
                return;
            }

            await ExecuteJobCoreAsync("UnbendExport", customOutputDirectoryOverride: _sessionStagingDirectory, preserveRackMode: keepRackMode);
        }

        public async Task SetDatumAndAutoConvertAsync(string startEndId, double angularOffsetDegrees)
        {
            string normEnd = startEndId == "B" ? "B" : "A";
            if (double.IsNaN(angularOffsetDegrees) || double.IsInfinity(angularOffsetDegrees))
                angularOffsetDegrees = _angularOffsetDegrees;

            bool endChanged = !string.Equals(_startEndId, normEnd, StringComparison.Ordinal);
            bool offsetChanged = Math.Abs(_angularOffsetDegrees - angularOffsetDegrees) > 1e-12;
            if (!endChanged && !offsetChanged && (HasAlignedStraightPreview || IsActiveStraightRackView))
                return;

            bool keepRack = IsStraightRackMode;
            bool wasConverted = ShowYbcDrawer || HasAlignedStraightPreview || IsActiveStraightRackView;

            _startEndId = normEnd;
            _angularOffsetDegrees = angularOffsetDegrees;
            _angularOffsetText = angularOffsetDegrees.ToString("0.###", CultureInfo.InvariantCulture);
            SelectedYbcRow = null;

            OnPropertyChanged(nameof(StartEndId));
            OnPropertyChanged(nameof(IsStartEndA));
            OnPropertyChanged(nameof(IsStartEndB));
            OnPropertyChanged(nameof(AngularOffsetDegrees));
            OnPropertyChanged(nameof(AngularOffsetText));

            if (!HasInputLoaded || string.IsNullOrWhiteSpace(_inputPath) || !File.Exists(_inputPath))
            {
                InvalidateAlignedExport(invalidateYbc: endChanged);
                PreviewChanged?.Invoke(this, EventArgs.Empty);
                return;
            }

            string fullPath = Path.GetFullPath(_inputPath);
            string knownSha = _sourcePreviewInputSha256 ?? _lastYbcInputSha256 ?? ComputeSha256(fullPath);
            RebuildActiveDatumBatchCacheFromSessionHistory(fullPath, knownSha, _startEndId, _angularOffsetDegrees);

            if (IsAssemblyMode)
            {
                if (_selectedAssemblySolidIndex.HasValue)
                {
                    await SelectAndAutoConvertSolidAsync(_selectedAssemblySolidIndex.Value);
                    if (keepRack && HasBatchRackAvailable)
                        StraightDisplayMode = StraightViewportDisplayMode.BomRack;
                }
                else
                {
                    InvalidateAlignedExport(invalidateYbc: endChanged);
                    SyncAssemblyItemCacheFlags();
                    NotifyViewportAlignmentProperties();
                    PreviewChanged?.Invoke(this, EventArgs.Empty);
                }
                return;
            }

            // Single-part STEP mode
            double? singleWall = _singlePartAssumedWallMm;
            if (TryFindSessionSourcePreview(fullPath, knownSha, _singleSolidAssemblyIndex, _startEndId, _angularOffsetDegrees, singleWall, out var singleSrc) &&
                TryFindSessionConvertedEntry(fullPath, knownSha, -1, _startEndId, _angularOffsetDegrees, singleWall, out var singleConv))
            {
                _sourcePreview = singleSrc.SourcePreview;
                _sourcePreviewInputSha256 = knownSha;
                _sourcePreviewAssemblySolidIndex = _singleSolidAssemblyIndex;
                _sourcePreviewStartEndId = _startEndId;
                _sourcePreviewOffsetDegrees = _angularOffsetDegrees;
                ApplyCachedBatchEntryToActiveState(singleConv, _singleSolidAssemblyIndex, singleConv.BatchDto?.YbcRows);
                NotifyViewportAlignmentProperties();
                PreviewChanged?.Invoke(this, EventArgs.Empty);
                return;
            }

            if (wasConverted && (CanUnbend || IsCurrentTargetSolidCoreOrigin))
            {
                if (IsCurrentTargetSolidCoreOrigin && !_singlePartAssumedWallMm.HasValue)
                    _singlePartAssumedWallMm = ResolveSafeDefaultWallForSolidCore(_lastOuterDiameterMm);
                await ExecuteJobCoreAsync("UnbendExport", customOutputDirectoryOverride: _sessionStagingDirectory);
            }
            else
            {
                InvalidateAlignedExport(invalidateYbc: endChanged);
                await RefreshDatumPreviewAsync();
            }
        }

        public void DeselectAssemblySelection()
        {
            if (!IsAssemblyMode)
                return;

            Interlocked.Increment(ref _runGeneration);
            CancelCurrentPollOnly();

            SetSelectedAssemblySolidCore(null);
            SelectedYbcRow = null;
            _sourcePreview = null;
            _sourcePreviewAssemblySolidIndex = null;
            _straightPreview = null;
            _exportAlignedWithCurrentInputs = false;
            _ybcAlignedWithCurrentInputs = false;
            _straightDisplayMode = StraightViewportDisplayMode.SingleTube;
            lock (_collectionSync)
            {
                CarrierSegments.Clear();
                YbcRows.Clear();
            }
            CurrentStateText = "Assembly Overview";
            StatusMessage = "Full assembly overview — click any BOM item or 3D tube to convert & inspect YBC.";
            NotifyAssemblyProperties();
            NotifyViewportAlignmentProperties();
            PreviewChanged?.Invoke(this, EventArgs.Empty);
        }

        public void ResetSessionCache()
        {
            _sessionSourcePreviews.Clear();
            _sessionConvertedHistory.Clear();
            _batchStraightBySolid.Clear();
            _batchStraightByBomGroup.Clear();
            _straightPreview = null;
            _exportAlignedWithCurrentInputs = false;
            _straightDisplayMode = StraightViewportDisplayMode.SingleTube;
            BatchProgressText = string.Empty;
            SyncAssemblyItemCacheFlags();
            if (!_isBusy && HasInputLoaded)
                StatusMessage = "Session cache cleared — click any part to convert on-demand or click '⚡ Convert All & Cache'.";
            NotifyAssemblyProperties();
            NotifyViewportAlignmentProperties();
            PreviewChanged?.Invoke(this, EventArgs.Empty);
        }

        public async Task ConvertAllAndCacheAsync()
        {
            if (_isBusy || string.IsNullOrWhiteSpace(_inputPath) || !File.Exists(_inputPath))
                return;

            if (!IsAssemblyMode)
            {
                if (IsCurrentTargetSolidCoreOrigin && !_singlePartAssumedWallMm.HasValue)
                    _singlePartAssumedWallMm = ResolveSafeDefaultWallForSolidCore(_lastOuterDiameterMm);
                await ExecuteJobCoreAsync("UnbendExport", customOutputDirectoryOverride: _sessionStagingDirectory);
                return;
            }

            // Seamlessly promote any unassigned ID=0 solid-core bars with default Wall t so all tubes/rods convert in one click!
            if (_assemblyManifest?.Items != null)
            {
                for (int i = 0; i < _assemblyManifest.Items.Length; i++)
                {
                    var it = _assemblyManifest.Items[i];
                    if (it != null && it.IsSolidCoreOrigin && !it.HasAssumedWall && !_assumedWallOverrides.ContainsKey(it.SolidIndex))
                    {
                        _assumedWallOverrides[it.SolidIndex] = ResolveSafeDefaultWallForSolidCore(it.OuterDiameterMm ?? 0.0);
                    }
                }
            }

            if (!_selectedAssemblySolidIndex.HasValue && _assemblyManifest?.Items != null)
            {
                var firstTube = _assemblyManifest.Items.FirstOrDefault(x => x != null && (x.IsHollowTube || x.IsSolidCoreOrigin));
                if (firstTube != null)
                    SetSelectedAssemblySolidCore(firstTube.SolidIndex);
            }

            // Pass null explicit indices when AllBomHollowTubes is active so JobCoordinator promotes ID=0 bars & deduplicates SE(3) BOM groups first!
            int[] explicitTargets = _batchTargetScope == BatchTargetScopeMode.BentBomTubesOnly
                ? ResolveBatchTargetIndices()
                : null;

            await ExecuteJobCoreAsync(
                "BatchUnbendAssembly",
                explicitBatchIndices: explicitTargets,
                customOutputDirectoryOverride: _sessionStagingDirectory);
        }

        public async Task<string> ExportAssemblyPackageAsync(string destinationFolder)
        {
            if (string.IsNullOrWhiteSpace(destinationFolder))
                throw new ArgumentException("Destination folder is required.", nameof(destinationFolder));
            if (!IsAssemblyMode || _assemblyManifest == null)
                throw new InvalidOperationException("Assembly package export is only available for multi-body STEP assemblies.");

            string destFull = Path.GetFullPath(destinationFolder);
            string sourceFull = Path.GetFullPath(_inputPath);

            // Auto-apply default wall to any unassigned ID=0 bars if user clicks Export directly
            bool hadUnassignedId0 = false;
            if (_assemblyManifest.Items != null)
            {
                for (int i = 0; i < _assemblyManifest.Items.Length; i++)
                {
                    var it = _assemblyManifest.Items[i];
                    if (it != null && it.IsSolidCoreOrigin && !it.HasAssumedWall && !_assumedWallOverrides.ContainsKey(it.SolidIndex))
                    {
                        _assumedWallOverrides[it.SolidIndex] = ResolveSafeDefaultWallForSolidCore(it.OuterDiameterMm ?? 0.0);
                        hadUnassignedId0 = true;
                    }
                }
            }

            var targets = ResolveBatchTargetIndices();
            string knownSha = _sourcePreviewInputSha256 ?? _lastYbcInputSha256 ?? ComputeSha256(sourceFull);

            // Fast zero-worker-submit path when all target BOM groups are already cached & verified in session!
            if (!hadUnassignedId0 && targets.Length > 0)
            {
                var readyEntries = new List<CachedBatchStraightItem>(targets.Length);
                bool allCachedAndVerified = true;
                for (int i = 0; i < targets.Length; i++)
                {
                    int tIdx = targets[i];
                    double? effWall = GetCurrentEffectiveAssumedWall(tIdx);
                    if (!TryFindSessionConvertedEntry(sourceFull, knownSha, tIdx, _startEndId, _angularOffsetDegrees, effWall, out var entry) ||
                        entry?.BatchDto == null ||
                        string.IsNullOrEmpty(entry.BatchDto.OutputStepPath) ||
                        !File.Exists(entry.BatchDto.OutputStepPath) ||
                        !string.Equals(ComputeSha256(entry.BatchDto.OutputStepPath), entry.BatchDto.OutputStepSha256, StringComparison.OrdinalIgnoreCase))
                    {
                        allCachedAndVerified = false;
                        break;
                    }
                    readyEntries.Add(entry);
                }

                if (allCachedAndVerified)
                {
                    Directory.CreateDirectory(destFull);
                    OutputDirectory = destFull;
                    var exportedResults = new List<BatchUnbendItemResultDto>(readyEntries.Count);
                    var usedStems = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                    readyEntries.Sort((a, b) =>
                    {
                        int aNum = ParseBomGroupNumber(a.BomGroupId);
                        int bNum = ParseBomGroupNumber(b.BomGroupId);
                        if (aNum != bNum) return aNum.CompareTo(bNum);
                        return a.RepresentativeSolidIndex.CompareTo(b.RepresentativeSolidIndex);
                    });

                    for (int i = 0; i < readyEntries.Count; i++)
                    {
                        var entry = readyEntries[i];
                        var srcDto = entry.BatchDto;
                        int qty = Math.Max(1, srcDto.Quantity);
                        string rawPart = string.IsNullOrWhiteSpace(srcDto.CleanPartName) ? ("Solid_" + (entry.RepresentativeSolidIndex + 1)) : srcDto.CleanPartName;
                        char[] invalid = Path.GetInvalidFileNameChars();
                        var safeArr = rawPart.Trim().ToCharArray();
                        for (int c = 0; c < safeArr.Length; c++)
                        {
                            if (Array.IndexOf(invalid, safeArr[c]) >= 0 || safeArr[c] == '/' || safeArr[c] == '\\')
                                safeArr[c] = '_';
                        }
                        string safeName = new string(safeArr).Trim(' ', '.');
                        if (string.IsNullOrEmpty(safeName)) safeName = "tube";

                        string baseStem = string.Format(
                            CultureInfo.InvariantCulture,
                            "{0}_Qty{1}_straight_{2}_deg{3:0.###}",
                            safeName,
                            qty,
                            entry.StartEndId,
                            entry.AngularOffsetDegrees);
                        string stem = baseStem;
                        int suffix = 2;
                        while (!usedStems.Add(stem))
                        {
                            stem = baseStem + "_" + suffix.ToString(CultureInfo.InvariantCulture);
                            suffix++;
                        }

                        string destStep = Path.Combine(destFull, stem + ".step");
                        if (string.Equals(destStep, sourceFull, StringComparison.OrdinalIgnoreCase))
                            throw new InvalidOperationException("Refusing to overwrite source STEP file.");
                        if (!string.Equals(destStep, Path.GetFullPath(srcDto.OutputStepPath), StringComparison.OrdinalIgnoreCase))
                        {
                            File.Copy(srcDto.OutputStepPath, destStep, overwrite: true);
                            if (!string.Equals(ComputeSha256(destStep), srcDto.OutputStepSha256, StringComparison.OrdinalIgnoreCase))
                                throw new InvalidOperationException("Copied STEP SHA-256 verification failed for " + stem);
                        }

                        var ybcRows = srcDto.YbcRows ?? Array.Empty<YbcRowDto>();
                        string destJson = Path.Combine(destFull, stem + ".CalYBC.json");
                        string destCsv = Path.Combine(destFull, stem + ".csv");
                        File.WriteAllText(
                            destJson,
                            YbcExportFormatter.FormatCalYbcJson(
                                ybcRows,
                                srcDto.OuterDiameterMm,
                                srcDto.InnerDiameterMm,
                                srcDto.DevelopedLengthMm,
                                sourceFull,
                                entry.StartEndId,
                                entry.AngularOffsetDegrees,
                                isSolidCoreOrigin: entry.IsSolidCoreOrigin,
                                assumedWallThicknessMm: entry.AssumedWallThicknessMm),
                            new UTF8Encoding(false));
                        File.WriteAllText(destCsv, YbcExportFormatter.FormatCsv(ybcRows), new UTF8Encoding(false));

                        exportedResults.Add(new BatchUnbendItemResultDto
                        {
                            SolidIndex = srcDto.SolidIndex,
                            BomGroupId = srcDto.BomGroupId,
                            Quantity = qty,
                            CleanPartName = srcDto.CleanPartName,
                            Category = srcDto.Category,
                            Succeeded = true,
                            OuterDiameterMm = srcDto.OuterDiameterMm,
                            InnerDiameterMm = srcDto.InnerDiameterMm,
                            IsSolidCoreOrigin = srcDto.IsSolidCoreOrigin,
                            HasAssumedWall = srcDto.HasAssumedWall,
                            AssumedWallThicknessMm = srcDto.AssumedWallThicknessMm,
                            BendCount = srcDto.BendCount,
                            DevelopedLengthMm = srcDto.DevelopedLengthMm,
                            CertificationStatus = srcDto.CertificationStatus,
                            ComposedErrorUpperBoundMm = srcDto.ComposedErrorUpperBoundMm,
                            AdoptedFaceCount = srcDto.AdoptedFaceCount,
                            TotalEvaluatedFaceCount = srcDto.TotalEvaluatedFaceCount,
                            OutputStepPath = destStep,
                            OutputStepSha256 = srcDto.OutputStepSha256,
                            CalYbcJsonPath = destJson,
                            YbcCsvPath = destCsv,
                            StraightPreviewPath = srcDto.StraightPreviewPath,
                            StraightPreviewSha256 = srcDto.StraightPreviewSha256,
                            ReportPath = srcDto.ReportPath,
                            Datum = srcDto.Datum,
                            CarrierSegments = srcDto.CarrierSegments,
                            YbcRows = srcDto.YbcRows,
                            ErrorBudgetStages = srcDto.ErrorBudgetStages,
                            Limitations = srcDto.Limitations
                        });
                    }

                    string summaryCsvPath = Path.Combine(destFull, "Assembly_CutList_BOM.csv");
                    File.WriteAllText(summaryCsvPath, YbcExportFormatter.FormatAssemblyCutListCsv(exportedResults), new UTF8Encoding(false));

                    _latestBatchResults = exportedResults.ToArray();
                    _latestBatchSummaryCsvPath = summaryCsvPath;
                    BatchProgressText = string.Format(
                        CultureInfo.InvariantCulture,
                        "✓ Exported {0}/{0} cached BOM group(s) + Cut-List CSV",
                        exportedResults.Count);
                    StatusMessage = string.Format(
                        CultureInfo.InvariantCulture,
                        "Exported {0} cached BOM group(s) directly to {1}",
                        exportedResults.Count,
                        Path.GetFileName(summaryCsvPath));
                    OnPropertyChanged(nameof(LatestBatchResults));
                    OnPropertyChanged(nameof(LatestBatchSummaryCsvPath));
                    return summaryCsvPath;
                }
            }

            OutputDirectory = destFull;
            int[] batchTargets = _batchTargetScope == BatchTargetScopeMode.BentBomTubesOnly
                ? ResolveBatchTargetIndices()
                : null;
            await ExecuteJobCoreAsync("BatchUnbendAssembly", explicitBatchIndices: batchTargets, customOutputDirectoryOverride: destFull);
            return _latestBatchSummaryCsvPath;
        }

        private double ResolveSafeDefaultWallForSolidCore(double odMm)
        {
            if (!TryParseAssumedWallInput(out double wallMm, out _))
                wallMm = 2.0;
            if (wallMm <= 0.0 || odMm <= 1e-6)
                return Math.Max(0.0, wallMm);
            if (ValidateWallForOuterDiameter(wallMm, odMm, null, out _))
                return wallMm;
            return Math.Round(Math.Max(0.2, 0.10 * odMm), 2);
        }

        public async Task ApplyAssumedWallToSelectedAsync(double? explicitWallMm = null)
        {
            if (explicitWallMm.HasValue)
                AssumedWallText = explicitWallMm.Value.ToString("0.###", CultureInfo.InvariantCulture);

            if (!TryParseAssumedWallInput(out double wallMm, out string parseError))
            {
                ErrorMessage = parseError;
                return;
            }

            if (IsAssemblyMode)
            {
                var item = SelectedAssemblyItem;
                if (item == null || !item.IsSolidCoreOrigin)
                {
                    ErrorMessage = "Select a solid-core (ID = 0) part first, or click 'Apply All ID=0'.";
                    return;
                }
                if (!ValidateWallForOuterDiameter(wallMm, item.OuterDiameterMm ?? 0.0, item.CleanPartName, out string rangeErr))
                {
                    ErrorMessage = rangeErr;
                    return;
                }
                _assumedWallOverrides[item.SolidIndex] = wallMm;
                RemoveCachedBatchEntriesForSolid(item.SolidIndex);
            }
            else
            {
                if (!IsCurrentTargetSolidCoreOrigin)
                {
                    ErrorMessage = "Current single-part STEP already has an analytical CAD inner bore.";
                    return;
                }
                if (!ValidateWallForOuterDiameter(wallMm, _lastOuterDiameterMm, Path.GetFileNameWithoutExtension(_inputPath), out string rangeErr))
                {
                    ErrorMessage = rangeErr;
                    return;
                }
                _singlePartAssumedWallMm = wallMm;
            }

            ErrorMessage = string.Empty;
            _straightPreview = null;
            InvalidateAlignedExport(invalidateYbc: false);
            NotifySolidCoreProperties();
            await ExecuteJobCoreAsync("PreviewDatum");
        }

        public async Task ApplyAssumedWallToAllWarningsAsync(double? explicitWallMm = null)
        {
            if (!IsAssemblyMode || _assemblyManifest?.Items == null)
                return;

            if (explicitWallMm.HasValue)
                AssumedWallText = explicitWallMm.Value.ToString("0.###", CultureInfo.InvariantCulture);

            if (!TryParseAssumedWallInput(out double wallMm, out string parseError))
            {
                ErrorMessage = parseError;
                return;
            }

            var solidCoreItems = _assemblyManifest.Items.Where(x => x != null && x.IsSolidCoreOrigin).ToArray();
            if (solidCoreItems.Length == 0)
            {
                ErrorMessage = "No solid-core (ID = 0) tubular parts exist in this assembly.";
                return;
            }

            for (int i = 0; i < solidCoreItems.Length; i++)
            {
                var it = solidCoreItems[i];
                if (!ValidateWallForOuterDiameter(wallMm, it.OuterDiameterMm ?? 0.0, it.CleanPartName, out string rangeErr))
                {
                    ErrorMessage = rangeErr;
                    return;
                }
            }

            for (int i = 0; i < solidCoreItems.Length; i++)
            {
                _assumedWallOverrides[solidCoreItems[i].SolidIndex] = wallMm;
                RemoveCachedBatchEntriesForSolid(solidCoreItems[i].SolidIndex);
            }

            if (!_selectedAssemblySolidIndex.HasValue)
                SetSelectedAssemblySolidCore(solidCoreItems[0].SolidIndex);

            ErrorMessage = string.Empty;
            _straightPreview = null;
            InvalidateAlignedExport(invalidateYbc: false);
            NotifySolidCoreProperties();
            await ExecuteJobCoreAsync("PreviewDatum");
        }

        public Task SetSolidRodModeToSelectedAsync() => ApplyAssumedWallToSelectedAsync(0.0);

        public async Task ResetAssumedWallOverridesAsync()
        {
            if (_assumedWallOverrides.Count == 0 && !_singlePartAssumedWallMm.HasValue)
                return;

            var prevOverridden = _assumedWallOverrides.Keys.ToArray();
            _assumedWallOverrides.Clear();
            _singlePartAssumedWallMm = null;
            for (int i = 0; i < prevOverridden.Length; i++)
                RemoveCachedBatchEntriesForSolid(prevOverridden[i]);

            ErrorMessage = string.Empty;
            _straightPreview = null;
            InvalidateAlignedExport(invalidateYbc: false);
            NotifySolidCoreProperties();
            await ExecuteJobCoreAsync(IsAssemblyMode && !_selectedAssemblySolidIndex.HasValue ? "InspectAssembly" : "PreviewDatum");
        }

        private bool TryParseAssumedWallInput(out double wallMm, out string error)
        {
            wallMm = 0.0;
            error = string.Empty;
            string normalized = (_assumedWallText ?? string.Empty).Trim().Replace(',', '.');
            if (!double.TryParse(normalized, NumberStyles.Float, CultureInfo.InvariantCulture, out double parsed) ||
                double.IsNaN(parsed) || double.IsInfinity(parsed) || parsed < 0.0)
            {
                error = "Enter a valid non-negative wall thickness t in mm (e.g. 2.0, or 0 for Solid Rod).";
                return false;
            }
            wallMm = parsed;
            return true;
        }

        private static bool ValidateWallForOuterDiameter(double wallMm, double odMm, string partName, out string error)
        {
            error = string.Empty;
            if (wallMm <= 0.0 || odMm <= 1e-6)
                return true;
            double ratio = wallMm / odMm;
            if (ratio < 0.005 || ratio > 0.45)
            {
                error = string.Format(
                    CultureInfo.InvariantCulture,
                    "Wall t = {0:0.###} mm on '{1}' (OD {2:0.##} mm) gives t/OD = {3:0.000}, outside safe range [0.005, 0.45].",
                    wallMm,
                    string.IsNullOrWhiteSpace(partName) ? "part" : partName,
                    odMm,
                    ratio);
                return false;
            }
            return true;
        }

        private double? GetCurrentEffectiveAssumedWall(int? solidIndex)
        {
            if (IsAssemblyMode)
            {
                if (!solidIndex.HasValue)
                    return null;
                if (_assumedWallOverrides.TryGetValue(solidIndex.Value, out double w))
                    return w;
                var items = _assemblyManifest?.Items;
                if (items != null && solidIndex.Value >= 0 && solidIndex.Value < items.Length && items[solidIndex.Value]?.HasAssumedWall == true)
                    return items[solidIndex.Value].AssumedWallThicknessMm;
                return null;
            }
            return _singlePartAssumedWallMm;
        }

        private static bool NullableWallMatches(double? a, double? b)
        {
            if (a.HasValue != b.HasValue) return false;
            return !a.HasValue || Math.Abs(a.Value - b.Value) <= 1e-6;
        }

        private void RemoveCachedBatchEntriesForSolid(int solidIndex)
        {
            string removedBomId = null;
            if (_batchStraightBySolid.TryGetValue(solidIndex, out var existing))
            {
                _batchStraightBySolid.Remove(solidIndex);
                removedBomId = existing.BomGroupId;
                if (!string.IsNullOrEmpty(removedBomId))
                    _batchStraightByBomGroup.Remove(removedBomId);
            }
            var items = _assemblyManifest?.Items;
            if (items != null && solidIndex >= 0 && solidIndex < items.Length)
            {
                string bomId = items[solidIndex]?.BomGroupId;
                if (!string.IsNullOrEmpty(bomId))
                {
                    removedBomId = removedBomId ?? bomId;
                    _batchStraightByBomGroup.Remove(bomId);
                }
            }

            _sessionSourcePreviews.RemoveAll(s => s != null && s.SolidIndex == solidIndex);
            _sessionConvertedHistory.RemoveAll(c =>
                c != null && (c.RepresentativeSolidIndex == solidIndex ||
                (!string.IsNullOrEmpty(removedBomId) && string.Equals(c.BomGroupId, removedBomId, StringComparison.OrdinalIgnoreCase))));
            SyncAssemblyItemCacheFlags();
        }

        public Task RefreshDatumPreviewAsync() => ExecuteJobCoreAsync("PreviewDatum");

        public Task RunUnbendAsync() => ExecuteJobCoreAsync("UnbendExport");

        public Task RunBatchUnbendAsync(string customOutputDirectory = null)
        {
            if (!string.IsNullOrWhiteSpace(customOutputDirectory))
                OutputDirectory = customOutputDirectory;
            var targets = ResolveBatchTargetIndices();
            if (targets.Length == 0)
            {
                ErrorMessage = "No recognized hollow tubes match the selected Batch Unbend filter.";
                return Task.CompletedTask;
            }
            return ExecuteJobCoreAsync("BatchUnbendAssembly", targets);
        }

        public async Task CancelActiveJobAsync()
        {
            int cancelGen = Interlocked.Increment(ref _runGeneration);
            CancelCurrentPollOnly();

            try
            {
                await _jobTransitionLock.WaitAsync(_disposeCts.Token);
            }
            catch (OperationCanceledException)
            {
                return;
            }

            try
            {
                await CancelActiveWorkerJobLockedAsync();
                if (cancelGen == Volatile.Read(ref _runGeneration))
                {
                    InvalidateAlignedExport(invalidateYbc: false);
                    IsBusy = false;
                    CurrentStateText = "Cancelled";
                    StatusMessage = "Job cancelled.";
                    if (IsAssemblyMode && _sourcePreview == null)
                        PreviewChanged?.Invoke(this, EventArgs.Empty);
                }
            }
            finally
            {
                _jobTransitionLock.Release();
            }
        }

        public string ExportVerifiedStepTo(string destinationPath)
        {
            if (string.IsNullOrWhiteSpace(destinationPath))
                throw new ArgumentException("Destination STEP path is required.", nameof(destinationPath));
            if (!CanExportStep || _latestPackage == null)
                throw new InvalidOperationException("No current, datum-aligned STEP output is available to export.");

            var destFull = Path.GetFullPath(destinationPath);
            var sourceFull = Path.GetFullPath(_inputPath);
            if (string.Equals(destFull, sourceFull, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Refusing to overwrite the input STEP file.");
            if (_latestPackage != null && !string.IsNullOrEmpty(_latestPackage.OutputStepPath) &&
                string.Equals(destFull, Path.GetFullPath(_latestPackage.OutputStepPath), StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Refusing to overwrite the staged straight STEP output file.");

            var currentSourceHash = ComputeSha256(sourceFull);
            var currentAssumedWall = GetCurrentEffectiveAssumedWall(EffectiveJobSolidIndex);
            if (!string.Equals(currentSourceHash, _latestPackage.InputSha256, StringComparison.OrdinalIgnoreCase) ||
                _latestPackage.AssemblySolidIndex != EffectiveJobSolidIndex ||
                !NullableWallMatches(_latestPackage.AssumedWallThicknessMm, currentAssumedWall) ||
                _latestPackage.StartEndId != _startEndId ||
                Math.Abs(_latestPackage.AngularOffsetDegrees - _angularOffsetDegrees) > 1e-9)
            {
                InvalidateAlignedExport(invalidateYbc: true);
                throw new InvalidOperationException("Source file, selected assembly tube, assumed wall t, or datum changed since this result was generated.");
            }

            var actualWorkerOutSha = ComputeSha256(_latestPackage.OutputStepPath);
            if (!string.Equals(actualWorkerOutSha, _latestPackage.OutputStepSha256, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Worker output STEP hash mismatch; refusing to publish.");

            var destDir = Path.GetDirectoryName(destFull);
            if (!string.IsNullOrEmpty(destDir))
                Directory.CreateDirectory(destDir);
            var stageDest = destFull + ".tmp-" + Guid.NewGuid().ToString("N").Substring(0, 8);
            try
            {
                File.Copy(_latestPackage.OutputStepPath, stageDest, overwrite: true);
                var copiedSha = ComputeSha256(stageDest);
                if (!string.Equals(copiedSha, _latestPackage.OutputStepSha256, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("Copied STEP verification hash mismatch.");
                if (File.Exists(destFull))
                    File.Delete(destFull);
                File.Move(stageDest, destFull);
                StatusMessage = "Saved AP203 STEP: " + Path.GetFileName(destFull);
                return destFull;
            }
            finally
            {
                if (File.Exists(stageDest))
                {
                    try { File.Delete(stageDest); } catch { }
                }
            }
        }

        public string ExportYbcTo(string destinationPath)
        {
            if (string.IsNullOrWhiteSpace(destinationPath))
                throw new ArgumentException("Destination YBC path is required.", nameof(destinationPath));
            if (!CanExportYbc || YbcRows.Count == 0)
                throw new InvalidOperationException("No current, datum-aligned YBC schedule is available to export.");

            var destFull = Path.GetFullPath(destinationPath);
            var sourceFull = Path.GetFullPath(_inputPath);
            if (string.Equals(destFull, sourceFull, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Refusing to overwrite the input STEP file.");
            if (_latestPackage != null && !string.IsNullOrEmpty(_latestPackage.OutputStepPath) &&
                string.Equals(destFull, Path.GetFullPath(_latestPackage.OutputStepPath), StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Refusing to overwrite the staged straight STEP output file.");

            var currentSourceHash = ComputeSha256(sourceFull);
            if (!string.Equals(currentSourceHash, _lastYbcInputSha256, StringComparison.OrdinalIgnoreCase) ||
                _lastYbcAssemblySolidIndex != EffectiveJobSolidIndex ||
                _lastYbcStartEndId != _startEndId)
            {
                InvalidateAlignedExport(invalidateYbc: true);
                throw new InvalidOperationException("Source file, selected assembly tube, or Start End changed since this YBC table was computed.");
            }

            var dtos = YbcRows.Select(r => r.ToDto()).ToArray();
            bool isCsv = destFull.EndsWith(".csv", StringComparison.OrdinalIgnoreCase);
            string payload = isCsv
                ? YbcExportFormatter.FormatCsv(dtos)
                : YbcExportFormatter.FormatCalYbcJson(
                    dtos,
                    _lastOuterDiameterMm,
                    _lastInnerDiameterMm,
                    _lastDevelopedLengthMm,
                    sourceFull,
                    _startEndId,
                    _angularOffsetDegrees,
                    isSolidCoreOrigin: IsCurrentTargetSolidCoreOrigin,
                    assumedWallThicknessMm: GetCurrentEffectiveAssumedWall(EffectiveJobSolidIndex));

            var destDir = Path.GetDirectoryName(destFull);
            if (!string.IsNullOrEmpty(destDir))
                Directory.CreateDirectory(destDir);
            var stageDest = destFull + ".tmp-" + Guid.NewGuid().ToString("N").Substring(0, 8);
            try
            {
                File.WriteAllText(stageDest, payload, new UTF8Encoding(false));
                if (File.Exists(destFull))
                    File.Delete(destFull);
                File.Move(stageDest, destFull);
                StatusMessage = "Exported YBC schedule: " + Path.GetFileName(destFull);
                return destFull;
            }
            finally
            {
                if (File.Exists(stageDest))
                {
                    try { File.Delete(stageDest); } catch { }
                }
            }
        }

        private async Task ExecuteJobCoreAsync(
            string mode,
            int[] explicitBatchIndices = null,
            string customOutputDirectoryOverride = null,
            bool preserveRackMode = false)
        {
            if (string.IsNullOrWhiteSpace(_inputPath) || !File.Exists(_inputPath))
            {
                ErrorMessage = "Please select an existing STEP file first.";
                return;
            }

            var capturedInputPath = Path.GetFullPath(_inputPath);
            var capturedStartEnd = _startEndId;
            var capturedOffset = _angularOffsetDegrees;
            var capturedAudit = _auditClosedReferences;
            var capturedOutDir = Path.GetFullPath(!string.IsNullOrWhiteSpace(customOutputDirectoryOverride) ? customOutputDirectoryOverride : _outputDirectory);
            bool isSessionCacheOnly = !string.IsNullOrWhiteSpace(customOutputDirectoryOverride) &&
                string.Equals(capturedOutDir, Path.GetFullPath(_sessionStagingDirectory), StringComparison.OrdinalIgnoreCase);
            int? capturedSolidIndex = (mode == "InspectAssembly" || mode == "BatchUnbendAssembly")
                ? (int?)null
                : EffectiveJobSolidIndex;
            int[] capturedForceOverrideIndices = _forceOverrideSolidIndices.Count > 0
                ? _forceOverrideSolidIndices.OrderBy(x => x).ToArray()
                : null;
            AssumedWallOverrideDto[] capturedAssumedWallOverrides = _assumedWallOverrides.Count > 0
                ? _assumedWallOverrides
                    .OrderBy(kv => kv.Key)
                    .Select(kv => new AssumedWallOverrideDto { SolidIndex = kv.Key, WallThicknessMm = kv.Value })
                    .ToArray()
                : null;
            double? capturedSinglePartWall = IsAssemblyMode ? null : _singlePartAssumedWallMm;
            double? capturedEffectiveWall = IsAssemblyMode
                ? GetCurrentEffectiveAssumedWall(capturedSolidIndex)
                : _singlePartAssumedWallMm;
            bool capturedForceOverride =
                (capturedSolidIndex.HasValue && _forceOverrideSolidIndices.Contains(capturedSolidIndex.Value)) ||
                (mode == "BatchUnbendAssembly" && explicitBatchIndices != null && explicitBatchIndices.Length > 0 && explicitBatchIndices.All(idx => _forceOverrideSolidIndices.Contains(idx)));

            int generation = Interlocked.Increment(ref _runGeneration);
            CancelCurrentPollOnly();

            var pollCts = CancellationTokenSource.CreateLinkedTokenSource(_disposeCts.Token);
            ITubeJobClient client = null;
            JobStatus submitted = null;
            string inputSha = null;

            try
            {
                await _jobTransitionLock.WaitAsync(_disposeCts.Token);
                try
                {
                    await CancelActiveWorkerJobLockedAsync();
                    if (generation != Volatile.Read(ref _runGeneration))
                        return;

                    _activePollCts = pollCts;
                    ErrorMessage = string.Empty;
                    if (mode == "BatchUnbendAssembly")
                        BatchProgressText = string.Format(CultureInfo.InvariantCulture, "Starting batch ({0} tube(s))...", explicitBatchIndices?.Length ?? 0);
                    IsBusy = true;
                    CurrentStateText = "Starting";
                    StatusMessage = mode == "BatchUnbendAssembly"
                        ? "Running unified Batch Unbend & Cut-List export..."
                        : mode == "InspectAssembly"
                            ? "Importing STEP, classifying assembly solids & SE(3) BOM..."
                            : mode == "UnbendExport"
                                ? "Unbending tube & verifying AP203 + YBC..."
                                : "Resolving carrier, CutEnvelope datum & YBC preview...";

                    inputSha = ComputeSha256(capturedInputPath);
                    Directory.CreateDirectory(capturedOutDir);

                    bool reuseAlignedSourcePreview =
                        mode == "UnbendExport" &&
                        _sourcePreview != null &&
                        string.Equals(_sourcePreviewInputSha256, inputSha, StringComparison.OrdinalIgnoreCase) &&
                        _sourcePreviewAssemblySolidIndex == capturedSolidIndex &&
                        _sourcePreviewStartEndId == capturedStartEnd &&
                        Math.Abs(_sourcePreviewOffsetDegrees - capturedOffset) <= 1e-9;

                    var request = new JobRequest
                    {
                        InputPath = capturedInputPath,
                        InputSha256 = inputSha,
                        OutputDirectory = capturedOutDir,
                        StartEndId = capturedStartEnd,
                        AngularOffsetDegrees = capturedOffset,
                        ProcessingMode = mode,
                        AuditClosedReferences = capturedAudit,
                        SkipSourcePreview = reuseAlignedSourcePreview,
                        AssemblySolidIndex = capturedSolidIndex,
                        BatchSolidIndices = explicitBatchIndices,
                        ForceTubeOverride = capturedForceOverride,
                        ForceOverrideSolidIndices = capturedForceOverrideIndices,
                        AssumedWallOverrides = capturedAssumedWallOverrides,
                        SinglePartAssumedWallMm = capturedSinglePartWall
                    };

                    client = await EnsureClientAsync(_disposeCts.Token);
                    if (generation != Volatile.Read(ref _runGeneration))
                        return;

                    try
                    {
                        submitted = await client.SubmitAsync(request, _disposeCts.Token);
                    }
                    catch (Exception ex) when (
                        ex is ObjectDisposedException ||
                        ex is IOException ||
                        (ex is ProtocolException pe && (
                            pe.Code == "WorkerDisconnected" ||
                            pe.Code == "RequestTimeout" ||
                            pe.Code == "SessionJobLimit" ||
                            pe.Code == "WorkerBusy")))
                    {
                        await ResetClientAsync();
                        if (generation != Volatile.Read(ref _runGeneration))
                            return;
                        client = await EnsureClientAsync(_disposeCts.Token);
                        submitted = await client.SubmitAsync(request, _disposeCts.Token);
                    }

                    _activeJobId = submitted.JobId;
                    if (generation != Volatile.Read(ref _runGeneration))
                    {
                        await CancelActiveWorkerJobLockedAsync();
                        return;
                    }
                }
                finally
                {
                    _jobTransitionLock.Release();
                }

                JobStatus status = submitted;
                int pollStep = 0;
                while (!JobStates.IsTerminal(status.State))
                {
                    pollCts.Token.ThrowIfCancellationRequested();
                    if (generation != Volatile.Read(ref _runGeneration)) return;
                    CurrentStateText = status.State.ToString();
                    if (mode == "BatchUnbendAssembly" && status.BatchTotalCount.HasValue && status.BatchTotalCount.Value > 0)
                    {
                        int done = status.BatchCompletedCount ?? 0;
                        int total = status.BatchTotalCount.Value;
                        string curName = string.IsNullOrWhiteSpace(status.CurrentBatchItemName) ? "processing" : status.CurrentBatchItemName;
                        string prog = string.Format(CultureInfo.InvariantCulture, "Batch [{0}/{1}]: {2}", done, total, curName);
                        BatchProgressText = prog;
                        StatusMessage = prog;
                    }
                    else
                    {
                        StatusMessage = string.Format(CultureInfo.InvariantCulture, "{0}: {1}", mode, status.State);
                    }
                    int delayMs = pollStep == 0 ? Math.Min(4, _pollIntervalMs)
                                : pollStep == 1 ? Math.Min(8, _pollIntervalMs)
                                : pollStep == 2 ? Math.Min(15, _pollIntervalMs)
                                : _pollIntervalMs;
                    pollStep++;
                    await Task.Delay(delayMs, pollCts.Token);
                    if (generation != Volatile.Read(ref _runGeneration)) return;
                    status = await client.GetStatusAsync(submitted.JobId, _disposeCts.Token);
                }

                Interlocked.CompareExchange(ref _activeJobId, null, submitted.JobId);
                if (generation != Volatile.Read(ref _runGeneration)) return;

                var result = await client.GetResultAsync(submitted.JobId, _disposeCts.Token);
                if (generation != Volatile.Read(ref _runGeneration)) return;

                ApplyCompletedResult(
                    client,
                    result,
                    capturedInputPath,
                    inputSha,
                    capturedSolidIndex,
                    capturedEffectiveWall,
                    capturedStartEnd,
                    capturedOffset,
                    mode,
                    isSessionCacheOnly,
                    preserveRackMode);
            }
            catch (OperationCanceledException)
            {
                if (generation == Volatile.Read(ref _runGeneration))
                {
                    if (mode == "BatchUnbendAssembly")
                        BatchProgressText = "Batch cancelled.";
                    CurrentStateText = "Cancelled";
                    StatusMessage = "Operation cancelled.";
                    if (mode != "BatchUnbendAssembly" && IsAssemblyMode && _sourcePreview == null)
                        PreviewChanged?.Invoke(this, EventArgs.Empty);
                }
            }
            catch (Exception ex)
            {
                if (ex is ProtocolException || ex is IOException || ex is ObjectDisposedException)
                {
                    await ResetClientAsync();
                }
                if (generation == Volatile.Read(ref _runGeneration))
                {
                    RollbackUnverifiedForceOverride(capturedSolidIndex);
                    if (mode != "BatchUnbendAssembly")
                    {
                        InvalidateAlignedExport(invalidateYbc: true);
                        if (IsAssemblyMode && _sourcePreview == null)
                            SyncRejectedAssemblyItemMetadataOnly(SelectedAssemblyItem);
                    }
                    CurrentStateText = "Error";
                    ErrorMessage = ex.Message;
                    StatusMessage = "Operation failed.";
                    NotifyAssemblyProperties();
                    NotifyViewportAlignmentProperties();
                    if (mode != "BatchUnbendAssembly" && IsAssemblyMode && _sourcePreview == null)
                        PreviewChanged?.Invoke(this, EventArgs.Empty);
                }
            }
            finally
            {
                Interlocked.CompareExchange(ref _activePollCts, null, pollCts);
                if (generation == Volatile.Read(ref _runGeneration))
                {
                    IsBusy = false;
                }
                pollCts.Dispose();
            }
        }

        private void ApplyCompletedResult(
            ITubeJobClient client,
            JobResult result,
            string expectedPath,
            string expectedSha,
            int? expectedSolidIndex,
            double? expectedAssumedWall,
            string expectedStartEnd,
            double expectedOffset,
            string mode,
            bool isSessionCacheOnly = false,
            bool preserveRackMode = false)
        {
            if (result.State == JobState.Cancelled)
            {
                if (mode == "BatchUnbendAssembly")
                    BatchProgressText = "Batch cancelled.";
                else
                    InvalidateAlignedExport(invalidateYbc: false);
                CurrentStateText = "Cancelled";
                StatusMessage = "Job cancelled.";
                if (mode != "BatchUnbendAssembly" && IsAssemblyMode && _sourcePreview == null)
                    PreviewChanged?.Invoke(this, EventArgs.Empty);
                return;
            }

            if (result.State == JobState.Failed || result.State == JobState.Unsupported || result.Error != null)
            {
                RollbackUnverifiedForceOverride(expectedSolidIndex);
                if (mode != "BatchUnbendAssembly")
                {
                    InvalidateAlignedExport(invalidateYbc: true);
                    if (IsAssemblyMode && _sourcePreview == null)
                        SyncRejectedAssemblyItemMetadataOnly(SelectedAssemblyItem);
                }
                CurrentStateText = result.State.ToString();
                ErrorMessage = result.Error != null
                    ? result.Error.Code + ": " + result.Error.Message
                    : "Worker returned " + result.State + ".";
                StatusMessage = "Processing rejected.";
                NotifyAssemblyProperties();
                NotifyViewportAlignmentProperties();
                if (mode != "BatchUnbendAssembly" && IsAssemblyMode && _sourcePreview == null)
                    PreviewChanged?.Invoke(this, EventArgs.Empty);
                return;
            }

            if (!string.Equals(Path.GetFullPath(_inputPath), expectedPath, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            if (result.AssemblyManifest != null)
            {
                ApplyAssemblyManifest(result.AssemblyManifest, mode == "InspectAssembly" ? result.AssemblySolidIndex : EffectiveJobSolidIndex);
            }

            if (!string.IsNullOrEmpty(result.AssemblyContextPreviewPath))
            {
                _assemblyContextPreview = PreviewArtifactLoader.LoadVerified(
                    result.AssemblyContextPreviewPath,
                    client.SessionDirectory,
                    result.JobId,
                    expectedSha,
                    result.AssemblyContextPreviewSha256);
            }

            if (mode == "BatchUnbendAssembly")
            {
                _latestBatchResults = result.BatchResults ?? Array.Empty<BatchUnbendItemResultDto>();
                if (!isSessionCacheOnly)
                    _latestBatchSummaryCsvPath = result.BatchSummaryCsvPath;
                PopulateBatchStraightPreviewCache(client, result, expectedPath, expectedSha, expectedStartEnd, expectedOffset);
                if (!_selectedAssemblySolidIndex.HasValue && AlignedRackItemCount > 0)
                {
                    var rackItems = GetAlignedStraightRackItems();
                    if (rackItems.Count > 0)
                        SetSelectedAssemblySolidCore(rackItems[0].RepresentativeSolidIndex);
                }
                bool appliedActiveBatchPreview = TryApplyCachedBatchToCurrentSelection(expectedPath, expectedSha);
                if (AlignedRackItemCount > 0)
                    _straightDisplayMode = StraightViewportDisplayMode.BomRack;

                int okCount = _latestBatchResults.Count(r => r.Succeeded);
                int totalCount = _latestBatchResults.Length;
                BatchProgressText = isSessionCacheOnly
                    ? string.Format(CultureInfo.InvariantCulture, "✓ Cached {0}/{1} BOM group(s) in session", okCount, totalCount)
                    : string.Format(CultureInfo.InvariantCulture, "✓ Batch exported {0}/{1} BOM tube(s) + Cut-List CSV", okCount, totalCount);
                CurrentStateText = isSessionCacheOnly ? "Session Cached" : "Batch Exported";
                StatusMessage = isSessionCacheOnly
                    ? string.Format(CultureInfo.InvariantCulture, "Converted & cached {0}/{1} unique BOM group(s) in session.", okCount, totalCount)
                    : string.Format(
                        CultureInfo.InvariantCulture,
                        "Batch Unbend exported {0}/{1} unique tube(s) to {2}",
                        okCount,
                        totalCount,
                        !string.IsNullOrEmpty(_latestBatchSummaryCsvPath) ? Path.GetFileName(_latestBatchSummaryCsvPath) : _outputDirectory);
                SyncAssemblyItemCacheFlags();
                OnPropertyChanged(nameof(LatestBatchResults));
                OnPropertyChanged(nameof(LatestBatchSummaryCsvPath));
                NotifyAssemblyProperties();
                NotifySolidCoreProperties();
                NotifyViewportAlignmentProperties();
                if (appliedActiveBatchPreview || AlignedRackItemCount > 0 || !string.IsNullOrEmpty(result.AssemblyContextPreviewPath))
                    PreviewChanged?.Invoke(this, EventArgs.Empty);
                return;
            }

            if (!IsAssemblyMode && result.Limitations != null && result.Limitations.Contains("SolidCoreCadInput_MissingInnerBore"))
            {
                _isSinglePartSolidCoreOrigin = true;
            }

            int? effectiveExpectedSolid = mode == "InspectAssembly" ? EffectiveJobSolidIndex : expectedSolidIndex;
            if (EffectiveJobSolidIndex != effectiveExpectedSolid)
            {
                return;
            }

            if (_startEndId != expectedStartEnd || Math.Abs(_angularOffsetDegrees - expectedOffset) > 1e-9)
            {
                bool endChanged = _startEndId != expectedStartEnd;
                InvalidateAlignedExport(invalidateYbc: endChanged);
                CurrentStateText = "Awaiting Refresh";
                if (endChanged)
                {
                    CertificationBadgeText = "START END CHANGED (AWAITING REFRESH / UNBEND)";
                    StatusMessage = string.Format(
                        CultureInfo.InvariantCulture,
                        "Start End changed to {0} — click '↻ Refresh Bent Datum & YBC Preview' or '▶ Unbend & Verify AP203'.",
                        _startEndId);
                }
                else
                {
                    CertificationBadgeText = "CLOCKING CHANGED (AWAITING UNBEND)";
                    StatusMessage = string.Format(
                        CultureInfo.InvariantCulture,
                        "Clocking offset changed to {0:0.###}° — click '▶ Unbend & Verify AP203' to regenerate +Z straight STEP.",
                        _angularOffsetDegrees);
                }
                PreviewChanged?.Invoke(this, EventArgs.Empty);
                return;
            }

            // Assembly with 0 recognized hollow tubes (e.g. only Warnings / NonTube): display Ghost context & Explorer cleanly!
            if (mode == "InspectAssembly" && string.IsNullOrEmpty(result.SourcePreviewPath) && IsAssemblyMode)
            {
                _sourcePreview = null;
                _straightPreview = null;
                ApplyNonTubeItemSummary(SelectedAssemblyItem);
                NotifyAssemblyProperties();
                NotifyViewportAlignmentProperties();
                PreviewChanged?.Invoke(this, EventArgs.Empty);
                return;
            }

            bool reuseExistingSourcePreview =
                mode == "UnbendExport" &&
                _sourcePreview != null &&
                string.Equals(_sourcePreviewInputSha256, expectedSha, StringComparison.OrdinalIgnoreCase) &&
                _sourcePreviewAssemblySolidIndex == effectiveExpectedSolid &&
                _sourcePreviewStartEndId == expectedStartEnd &&
                Math.Abs(_sourcePreviewOffsetDegrees - expectedOffset) <= 1e-9;

            if (!reuseExistingSourcePreview && !string.IsNullOrEmpty(result.SourcePreviewPath))
            {
                _sourcePreview = PreviewArtifactLoader.LoadVerified(
                    result.SourcePreviewPath,
                    client.SessionDirectory,
                    result.JobId,
                    expectedSha,
                    result.SourcePreviewSha256);
                _sourcePreviewInputSha256 = expectedSha;
                _sourcePreviewAssemblySolidIndex = effectiveExpectedSolid;
                _sourcePreviewStartEndId = expectedStartEnd;
                _sourcePreviewOffsetDegrees = expectedOffset;
            }

            if (_sourcePreview != null)
            {
                UpsertSessionSourcePreview(
                    expectedPath,
                    expectedSha,
                    effectiveExpectedSolid,
                    expectedStartEnd,
                    expectedOffset,
                    GetCurrentEffectiveAssumedWall(effectiveExpectedSolid),
                    _sourcePreview);
            }

            if (mode == "UnbendExport" && !string.IsNullOrEmpty(result.StraightPreviewPath))
            {
                _straightPreview = PreviewArtifactLoader.LoadVerified(
                    result.StraightPreviewPath,
                    client.SessionDirectory,
                    result.JobId,
                    expectedSha,
                    result.StraightPreviewSha256);
            }
            else if (mode == "PreviewDatum" || mode == "InspectAssembly")
            {
                _straightPreview = null;
            }

            int? prevSelectedStep = _selectedYbcRow?.StepNumber;
            var prevSelectedScope = _selectedHighlightScope;
            var resolvedYbcDtos = ResolveYbcDtos(result);
            YbcRowViewItem restoredSelection = null;

            lock (_collectionSync)
            {
                CarrierSegments.Clear();
                if (result.CarrierSegments != null)
                {
                    for (int i = 0; i < result.CarrierSegments.Length; i++)
                        CarrierSegments.Add(result.CarrierSegments[i]);
                }

                YbcRows.Clear();
                for (int i = 0; i < resolvedYbcDtos.Length; i++)
                {
                    var item = new YbcRowViewItem(resolvedYbcDtos[i]);
                    YbcRows.Add(item);
                    if (prevSelectedStep.HasValue && item.StepNumber == prevSelectedStep.Value)
                        restoredSelection = item;
                }

                BudgetStages.Clear();
                if (result.ErrorBudgetStages != null)
                {
                    for (int i = 0; i < result.ErrorBudgetStages.Length; i++)
                    {
                        var s = result.ErrorBudgetStages[i];
                        BudgetStages.Add(new BudgetStageItem
                        {
                            StageName = string.Format(CultureInfo.InvariantCulture, "{0}. {1}", i + 1, s.StageId),
                            BoundText = s.UpperBoundMm.HasValue
                                ? s.UpperBoundMm.Value.ToString("0.000000", CultureInfo.InvariantCulture) + " mm"
                                : "N/A (Fast Mode)",
                            StatusText = s.Status ?? "Unverified",
                            Note = s.Note ?? string.Empty
                        });
                    }
                }
            }

            if (restoredSelection != null && prevSelectedScope != YbcHighlightScope.None)
                SetYbcHighlightCore(restoredSelection, prevSelectedScope);
            else
                SetYbcHighlightCore(restoredSelection, restoredSelection != null ? (restoredSelection.IsTerminalStraight ? YbcHighlightScope.FeedOnly : YbcHighlightScope.StepBoth) : YbcHighlightScope.None);

            int bendCount = YbcRows.Count(r => !r.IsTerminalStraight);
            if (result.Datum != null)
            {
                _lastOuterDiameterMm = result.Datum.OuterDiameterMm;
                _lastInnerDiameterMm = result.Datum.InnerDiameterMm;
                _lastDevelopedLengthMm = result.Datum.DevelopedLengthMm;
                double wallMm = Math.Max(0.0, 0.5 * (result.Datum.OuterDiameterMm - result.Datum.InnerDiameterMm));

                double? activeEffWall = GetCurrentEffectiveAssumedWall(effectiveExpectedSolid);
                bool isUnassignedSolidCore = IsCurrentTargetSolidCoreOrigin && !activeEffWall.HasValue && result.Datum.InnerDiameterMm <= 1e-9;

                if (isUnassignedSolidCore)
                {
                    TubeOdIdSummaryText = string.Format(
                        CultureInfo.InvariantCulture,
                        "OD {0:0.00} mm / ⚠ ID = 0",
                        result.Datum.OuterDiameterMm);
                    TubeWallSummaryText = "Assign Wall t in Card 2";
                }
                else if (IsCurrentTargetSolidCoreOrigin && activeEffWall.HasValue)
                {
                    TubeOdIdSummaryText = string.Format(
                        CultureInfo.InvariantCulture,
                        "OD {0:0.00} / ID {1:0.00} mm",
                        result.Datum.OuterDiameterMm,
                        result.Datum.InnerDiameterMm);
                    TubeWallSummaryText = activeEffWall.Value > 0.0
                        ? string.Format(CultureInfo.InvariantCulture, "Wall {0:0.00}* mm", activeEffWall.Value)
                        : "Solid Rod (t = 0)";
                }
                else
                {
                    TubeOdIdSummaryText = string.Format(
                        CultureInfo.InvariantCulture,
                        "OD {0:0.00} / ID {1:0.00} mm",
                        result.Datum.OuterDiameterMm,
                        result.Datum.InnerDiameterMm);
                    TubeWallSummaryText = string.Format(CultureInfo.InvariantCulture, "Wall {0:0.00} mm", wallMm);
                }

                bool hasCutNotes = YbcRows.Any(r => r.Notes.IndexOf("Cut", StringComparison.OrdinalIgnoreCase) >= 0);
                TubeCutBadgeText = hasCutNotes ? "Laser Cuts" : "Uncut Ref";

                DimensionsSummaryText = string.Format(
                    CultureInfo.InvariantCulture,
                    "OD {0:0.##} / ID {1:0.##} mm  |  Length {2:0.000} mm  |  Start {3} @ {4:0.###}°",
                    result.Datum.OuterDiameterMm,
                    result.Datum.InnerDiameterMm,
                    result.Datum.DevelopedLengthMm,
                    result.Datum.StartEndId,
                    result.Datum.AngularOffsetDegrees);

                YbcSummaryText = string.Format(
                    CultureInfo.InvariantCulture,
                    "Start End: {0} @ {1:0.###}°  |  OD {2:0.##} / ID {3:0.##} mm  |  Bends: {4}  |  Total Developed Length (Lsum): {5:0.00} mm",
                    result.Datum.StartEndId,
                    result.Datum.AngularOffsetDegrees,
                    result.Datum.OuterDiameterMm,
                    result.Datum.InnerDiameterMm,
                    bendCount,
                    result.Datum.DevelopedLengthMm);
            }

            _lastYbcInputSha256 = expectedSha;
            _lastYbcAssemblySolidIndex = effectiveExpectedSolid;
            _lastYbcStartEndId = expectedStartEnd;
            _ybcAlignedWithCurrentInputs = YbcRows.Count > 0;

            if (result.TotalEvaluatedFaceCount > 0)
            {
                double pct = 100.0 * result.AdoptedFaceCount / result.TotalEvaluatedFaceCount;
                FaceCoverageText = string.Format(
                    CultureInfo.InvariantCulture,
                    "{0}/{1} faces ({2:0.0}%)",
                    result.AdoptedFaceCount,
                    result.TotalEvaluatedFaceCount,
                    pct);
            }

            LimitationsText = result.Limitations != null && result.Limitations.Length > 0
                ? string.Join(" • ", result.Limitations)
                : string.Empty;

            if (mode == "UnbendExport" && result.StepExportCompleted && !string.IsNullOrEmpty(result.OutputStepPath))
            {
                bool isAssumedSolidCore = IsCurrentTargetSolidCoreOrigin || expectedAssumedWall.HasValue ||
                    string.Equals(result.CertificationStatus, "AssumedWallSolidCore_Unverified", StringComparison.Ordinal) ||
                    string.Equals(result.CertificationStatus, "SolidRodUnbend_Unverified", StringComparison.Ordinal);

                ComposedBoundText = result.ComposedErrorUpperBoundMm.HasValue
                    ? result.ComposedErrorUpperBoundMm.Value.ToString("0.000000", CultureInfo.InvariantCulture) + " mm (≤ 0.05 mm)"
                    : (isAssumedSolidCore ? "N/A (Assumed Solid-Core Bore)" : "Partial (Homotopy Skipped)");

                CertificationBadgeText = result.ComposedErrorUpperBoundMm.HasValue
                    ? "ANALYTICAL BUDGET ≤ 0.05 mm (UNVERIFIED PARSER)"
                    : (string.Equals(result.CertificationStatus, "SolidRodUnbend_Unverified", StringComparison.Ordinal)
                        ? "SOLID ROD UNBEND (ID = 0, UNVERIFIED PARSER)"
                        : (isAssumedSolidCore
                            ? string.Format(CultureInfo.InvariantCulture, "ASSUMED WALL t = {0:0.###} mm SOLID-CORE UNBEND", expectedAssumedWall ?? 0.0)
                            : "FAST MODE EXPORT (HOMOTOPY SKIPPED)"));

                _latestPackage = new JobPreparationPackage
                {
                    JobId = result.JobId,
                    InputPath = expectedPath,
                    InputSha256 = expectedSha,
                    AssemblySolidIndex = effectiveExpectedSolid,
                    OutputStepPath = result.OutputStepPath,
                    OutputStepSha256 = result.OutputStepSha256,
                    StartEndId = expectedStartEnd,
                    AngularOffsetDegrees = expectedOffset,
                    OuterDiameterMm = result.Datum?.OuterDiameterMm ?? 0,
                    InnerDiameterMm = result.Datum?.InnerDiameterMm ?? 0,
                    IsSolidCoreOrigin = IsCurrentTargetSolidCoreOrigin,
                    AssumedWallThicknessMm = expectedAssumedWall,
                    DevelopedLengthMm = result.Datum?.DevelopedLengthMm ?? 0,
                    CertificationStatus = result.CertificationStatus,
                    ComposedErrorUpperBoundMm = result.ComposedErrorUpperBoundMm,
                    AdoptedFaceCount = result.AdoptedFaceCount,
                    TotalEvaluatedFaceCount = result.TotalEvaluatedFaceCount,
                    YbcRows = resolvedYbcDtos,
                    ReportPath = result.ReportPath,
                    Limitations = result.Limitations
                };
                _exportAlignedWithCurrentInputs = true;
                if (_straightPreview != null)
                {
                    RecordSingleUnbendInSessionCache(
                        result,
                        expectedPath,
                        expectedSha,
                        effectiveExpectedSolid,
                        expectedAssumedWall,
                        expectedStartEnd,
                        expectedOffset,
                        resolvedYbcDtos);
                }
                _straightDisplayMode = (preserveRackMode && HasBatchRackAvailable)
                    ? StraightViewportDisplayMode.BomRack
                    : StraightViewportDisplayMode.SingleTube;
                SetActiveViewSpaceCore("Straight", raisePreviewChanged: false);
                CurrentStateText = "Export Ready";
                StatusMessage = string.Format(
                    CultureInfo.InvariantCulture,
                    "Straight AP203 STEP & YBC Table ready (Start End {0} @ {1:0.###}°): {2}",
                    expectedStartEnd,
                    expectedOffset,
                    Path.GetFileName(result.OutputStepPath));
                SyncAssemblyItemCacheFlags();
                OnPropertyChanged(nameof(LatestPackage));
                OutputReady?.Invoke(this, _latestPackage);
            }
            else if (TryResolveAlignedBatchCacheEntry(expectedPath, expectedSha, effectiveExpectedSolid, expectedStartEnd, expectedOffset, resolvedYbcDtos, out var cachedBatch))
            {
                ApplyCachedBatchEntryToActiveState(cachedBatch, effectiveExpectedSolid, resolvedYbcDtos);
                SyncAssemblyItemCacheFlags();
            }
            else
            {
                _exportAlignedWithCurrentInputs = false;
                double? effWall = GetCurrentEffectiveAssumedWall(effectiveExpectedSolid);
                if (IsCurrentTargetSolidCoreOrigin && !effWall.HasValue)
                {
                    CertificationBadgeText = "⚠ SOLID-CORE WARNING (ID = 0) — YBC READY, ASSIGN WALL t TO UNBEND";
                    ComposedBoundText = "Assign Wall t to unbend";
                    SetActiveViewSpaceCore("Source", raisePreviewChanged: false);
                    CurrentStateText = "CAD Warning (YBC Ready)";
                    StatusMessage = "Outer-skin YBC resolved! Enter Wall t (mm) in Card 2 and click Apply to unbend this ID = 0 part.";
                }
                else
                {
                    CertificationBadgeText = "DATUM & YBC PREVIEW READY (AWAITING UNBEND)";
                    ComposedBoundText = "Run Unbend to evaluate";
                    SetActiveViewSpaceCore("Source", raisePreviewChanged: false);
                    CurrentStateText = "Awaiting Unbend";
                    StatusMessage = "Carrier, CutEnvelope & YBC Table resolved. Click '▶ Unbend & Verify AP203' to generate +Z solid.";
                }
            }

            NotifyAssemblyProperties();
            NotifySolidCoreProperties();
            NotifyViewportAlignmentProperties();
            PreviewChanged?.Invoke(this, EventArgs.Empty);
        }

        private void PopulateBatchStraightPreviewCache(
            ITubeJobClient client,
            JobResult batchResult,
            string expectedPath,
            string expectedSha,
            string expectedStartEnd,
            double expectedOffset)
        {
            _batchStraightBySolid.Clear();
            _batchStraightByBomGroup.Clear();
            if (batchResult?.BatchResults == null || client == null)
                return;

            for (int i = 0; i < batchResult.BatchResults.Length; i++)
            {
                var item = batchResult.BatchResults[i];
                if (item == null || !item.Succeeded || string.IsNullOrEmpty(item.StraightPreviewPath) || string.IsNullOrEmpty(item.StraightPreviewSha256))
                    continue;

                PreviewArtifact loadedStraight;
                try
                {
                    loadedStraight = PreviewArtifactLoader.LoadVerified(
                        item.StraightPreviewPath,
                        client.SessionDirectory,
                        batchResult.JobId,
                        expectedSha,
                        item.StraightPreviewSha256);
                }
                catch
                {
                    continue;
                }

                var cached = new CachedBatchStraightItem
                {
                    JobId = batchResult.JobId,
                    InputPath = expectedPath,
                    InputSha256 = expectedSha,
                    RepresentativeSolidIndex = item.SolidIndex,
                    BomGroupId = item.BomGroupId,
                    StartEndId = expectedStartEnd,
                    AngularOffsetDegrees = expectedOffset,
                    IsSolidCoreOrigin = item.IsSolidCoreOrigin,
                    AssumedWallThicknessMm = item.HasAssumedWall ? item.AssumedWallThicknessMm : null,
                    BatchDto = item,
                    StraightPreview = loadedStraight
                };

                _batchStraightBySolid[item.SolidIndex] = cached;
                if (!string.IsNullOrEmpty(item.BomGroupId))
                    _batchStraightByBomGroup[item.BomGroupId] = cached;
                UpsertSessionConvertedItem(cached);
            }
            SyncAssemblyItemCacheFlags();
        }

        private bool TryApplyCachedBatchToCurrentSelection(string expectedPath, string expectedSha)
        {
            int? activeSolid = EffectiveJobSolidIndex;
            if (!activeSolid.HasValue)
                return false;

            var activeYbc = YbcRows.Select(r => r.ToDto()).ToArray();
            if (!TryResolveAlignedBatchCacheEntry(expectedPath, expectedSha, activeSolid, _startEndId, _angularOffsetDegrees, activeYbc, out var cached))
                return false;

            var ybcToUse = activeYbc.Length > 0 ? activeYbc : (cached.BatchDto.YbcRows ?? Array.Empty<YbcRowDto>());
            ApplyCachedBatchEntryToActiveState(cached, activeSolid, ybcToUse);
            return true;
        }

        private bool TryResolveAlignedBatchCacheEntry(
            string expectedPath,
            string expectedSha,
            int? targetSolidIndex,
            string targetStartEnd,
            double targetOffsetDeg,
            YbcRowDto[] targetYbcRows,
            out CachedBatchStraightItem cached)
        {
            cached = null;
            if (!IsAssemblyMode || !targetSolidIndex.HasValue)
                return false;

            CachedBatchStraightItem candidate = null;
            if (!_batchStraightBySolid.TryGetValue(targetSolidIndex.Value, out candidate))
            {
                var items = _assemblyManifest?.Items;
                if (items != null && targetSolidIndex.Value >= 0 && targetSolidIndex.Value < items.Length)
                {
                    string bomId = items[targetSolidIndex.Value]?.BomGroupId;
                    if (!string.IsNullOrEmpty(bomId))
                        _batchStraightByBomGroup.TryGetValue(bomId, out candidate);
                }
            }

            if (candidate == null || candidate.StraightPreview == null || candidate.BatchDto == null)
                return false;

            if (!string.Equals(candidate.InputPath, expectedPath, StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(candidate.InputSha256, expectedSha, StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(candidate.StartEndId, targetStartEnd, StringComparison.Ordinal) ||
                Math.Abs(candidate.AngularOffsetDegrees - targetOffsetDeg) > 1e-9)
            {
                return false;
            }

            double? currentEffWall = GetCurrentEffectiveAssumedWall(targetSolidIndex);
            if (!NullableWallMatches(candidate.AssumedWallThicknessMm, currentEffWall))
                return false;

            if (candidate.RepresentativeSolidIndex != targetSolidIndex.Value &&
                targetYbcRows != null && targetYbcRows.Length > 0 &&
                candidate.BatchDto.YbcRows != null && candidate.BatchDto.YbcRows.Length > 0)
            {
                if (!AreYbcSchedulesCompatible(targetYbcRows, candidate.BatchDto.YbcRows))
                    return false;
            }

            cached = candidate;
            return true;
        }

        private static bool AreYbcSchedulesCompatible(YbcRowDto[] a, YbcRowDto[] b)
        {
            if (a.Length != b.Length)
                return false;
            for (int i = 0; i < a.Length; i++)
            {
                if (Math.Abs(a[i].Y - b[i].Y) > 0.25 || Math.Abs(a[i].B - b[i].B) > 0.25)
                    return false;
            }
            return true;
        }

        private void ApplyCachedBatchEntryToActiveState(
            CachedBatchStraightItem cached,
            int? effectiveSolidIndex,
            YbcRowDto[] ybcDtos)
        {
            var dto = cached.BatchDto;
            _straightPreview = cached.StraightPreview;
            var effectiveYbc = (ybcDtos != null && ybcDtos.Length > 0)
                ? ybcDtos
                : (dto.YbcRows ?? Array.Empty<YbcRowDto>());

            lock (_collectionSync)
            {
                if (dto.CarrierSegments != null && dto.CarrierSegments.Length > 0 && CarrierSegments.Count == 0)
                {
                    for (int i = 0; i < dto.CarrierSegments.Length; i++)
                        CarrierSegments.Add(dto.CarrierSegments[i]);
                }

                if (effectiveYbc.Length > 0 &&
                    (YbcRows.Count != effectiveYbc.Length ||
                     _lastYbcAssemblySolidIndex != effectiveSolidIndex ||
                     !string.Equals(_lastYbcStartEndId, cached.StartEndId, StringComparison.Ordinal)))
                {
                    YbcRows.Clear();
                    for (int i = 0; i < effectiveYbc.Length; i++)
                        YbcRows.Add(new YbcRowViewItem(effectiveYbc[i]));
                }

                if (dto.ErrorBudgetStages != null && dto.ErrorBudgetStages.Length > 0)
                {
                    BudgetStages.Clear();
                    for (int i = 0; i < dto.ErrorBudgetStages.Length; i++)
                    {
                        var s = dto.ErrorBudgetStages[i];
                        BudgetStages.Add(new BudgetStageItem
                        {
                            StageName = string.Format(CultureInfo.InvariantCulture, "{0}. {1}", i + 1, s.StageId),
                            BoundText = s.UpperBoundMm.HasValue
                                ? s.UpperBoundMm.Value.ToString("0.000000", CultureInfo.InvariantCulture) + " mm"
                                : "N/A (Fast Mode)",
                            StatusText = s.Status ?? "Unverified",
                            Note = s.Note ?? string.Empty
                        });
                    }
                }
            }

            if (effectiveYbc.Length > 0)
            {
                _lastOuterDiameterMm = dto.OuterDiameterMm;
                _lastInnerDiameterMm = dto.InnerDiameterMm;
                _lastDevelopedLengthMm = dto.DevelopedLengthMm;
                _lastYbcInputSha256 = cached.InputSha256;
                _lastYbcAssemblySolidIndex = effectiveSolidIndex;
                _lastYbcStartEndId = cached.StartEndId;
                _ybcAlignedWithCurrentInputs = true;

                int bendCount = YbcRows.Count(r => !r.IsTerminalStraight);
                double wallMm = Math.Max(0.0, 0.5 * (dto.OuterDiameterMm - dto.InnerDiameterMm));
                TubeOdIdSummaryText = string.Format(
                    CultureInfo.InvariantCulture,
                    "OD {0:0.00} / ID {1:0.00} mm",
                    dto.OuterDiameterMm,
                    dto.InnerDiameterMm);
                TubeWallSummaryText = cached.AssumedWallThicknessMm.HasValue
                    ? (cached.AssumedWallThicknessMm.Value > 0.0
                        ? string.Format(CultureInfo.InvariantCulture, "Wall {0:0.00}* mm", cached.AssumedWallThicknessMm.Value)
                        : "Solid Rod (t = 0)")
                    : string.Format(CultureInfo.InvariantCulture, "Wall {0:0.00} mm", wallMm);
                YbcSummaryText = string.Format(
                    CultureInfo.InvariantCulture,
                    "Start End: {0} @ {1:0.###}°  |  OD {2:0.##} / ID {3:0.##} mm  |  Bends: {4}  |  Total Developed Length (Lsum): {5:0.00} mm",
                    cached.StartEndId,
                    cached.AngularOffsetDegrees,
                    dto.OuterDiameterMm,
                    dto.InnerDiameterMm,
                    bendCount,
                    dto.DevelopedLengthMm);
            }

            if (dto.TotalEvaluatedFaceCount > 0)
            {
                double pct = 100.0 * dto.AdoptedFaceCount / dto.TotalEvaluatedFaceCount;
                FaceCoverageText = string.Format(
                    CultureInfo.InvariantCulture,
                    "{0}/{1} faces ({2:0.0}%)",
                    dto.AdoptedFaceCount,
                    dto.TotalEvaluatedFaceCount,
                    pct);
            }

            bool isAssumedSolidCore = cached.IsSolidCoreOrigin || cached.AssumedWallThicknessMm.HasValue;
            ComposedBoundText = dto.ComposedErrorUpperBoundMm.HasValue
                ? dto.ComposedErrorUpperBoundMm.Value.ToString("0.000000", CultureInfo.InvariantCulture) + " mm (≤ 0.05 mm)"
                : (isAssumedSolidCore ? "N/A (Assumed Solid-Core Bore)" : "Partial (Homotopy Skipped)");

            CertificationBadgeText = dto.ComposedErrorUpperBoundMm.HasValue
                ? "BATCH VERIFIED ≤ 0.05 mm (CACHED +Z PREVIEW)"
                : (isAssumedSolidCore
                    ? string.Format(CultureInfo.InvariantCulture, "BATCH ASSUMED WALL t = {0:0.###} mm (CACHED +Z PREVIEW)", cached.AssumedWallThicknessMm ?? 0.0)
                    : "BATCH FAST EXPORT (CACHED +Z PREVIEW)");

            if (dto.Limitations != null && dto.Limitations.Length > 0)
                LimitationsText = string.Join(" • ", dto.Limitations);

            bool stepExists = !string.IsNullOrEmpty(dto.OutputStepPath) && File.Exists(dto.OutputStepPath);
            _latestPackage = new JobPreparationPackage
            {
                JobId = cached.JobId,
                InputPath = cached.InputPath,
                InputSha256 = cached.InputSha256,
                AssemblySolidIndex = effectiveSolidIndex,
                OutputStepPath = dto.OutputStepPath,
                OutputStepSha256 = dto.OutputStepSha256,
                StartEndId = cached.StartEndId,
                AngularOffsetDegrees = cached.AngularOffsetDegrees,
                OuterDiameterMm = dto.OuterDiameterMm,
                InnerDiameterMm = dto.InnerDiameterMm,
                IsSolidCoreOrigin = cached.IsSolidCoreOrigin,
                AssumedWallThicknessMm = cached.AssumedWallThicknessMm,
                DevelopedLengthMm = dto.DevelopedLengthMm,
                CertificationStatus = dto.CertificationStatus,
                ComposedErrorUpperBoundMm = dto.ComposedErrorUpperBoundMm,
                AdoptedFaceCount = dto.AdoptedFaceCount,
                TotalEvaluatedFaceCount = dto.TotalEvaluatedFaceCount,
                YbcRows = ybcDtos,
                ReportPath = dto.ReportPath,
                Limitations = dto.Limitations
            };
            _exportAlignedWithCurrentInputs = stepExists;
            SetActiveViewSpaceCore("Straight", raisePreviewChanged: false);
            CurrentStateText = "Batch Cached";
            OnPropertyChanged(nameof(LatestPackage));
        }

        private void ApplyAssemblyManifest(AssemblyManifestDto manifest, int? preferredSelectedIndex)
        {
            _assemblyManifest = manifest;
            if (manifest == null || manifest.TotalSolidCount <= 1 || manifest.Items == null)
            {
                _selectedAssemblySolidIndex = null;
                _singleSolidAssemblyIndex = (manifest != null && manifest.TotalSolidCount == 1)
                    ? preferredSelectedIndex
                    : null;
                lock (_collectionSync)
                {
                    AllAssemblyItems.Clear();
                    FilteredAssemblyItems.Clear();
                }
                NotifyAssemblyProperties();
                return;
            }
            _singleSolidAssemblyIndex = null;

            lock (_collectionSync)
            {
                if (AllAssemblyItems.Count == manifest.Items.Length)
                {
                    for (int i = 0; i < manifest.Items.Length; i++)
                        AllAssemblyItems[i].UpdateDto(manifest.Items[i]);
                }
                else
                {
                    AllAssemblyItems.Clear();
                    for (int i = 0; i < manifest.Items.Length; i++)
                        AllAssemblyItems.Add(new AssemblyItemViewItem(manifest.Items[i]));
                }
            }

            int? chosen = preferredSelectedIndex ?? manifest.DefaultSelectedSolidIndex;
            if (!chosen.HasValue && manifest.Items.Length > 0)
            {
                var firstWarn = manifest.Items.FirstOrDefault(x => x.IsWarning);
                chosen = firstWarn != null ? firstWarn.SolidIndex : 0;
            }

            if (manifest.BomGroupCount == 0 && _assemblyFilterMode == AssemblyExplorerFilterMode.BomUnique)
            {
                _assemblyFilterMode = manifest.HollowTubeCount > 0
                    ? AssemblyExplorerFilterMode.AllHollowTubes
                    : (manifest.WarningCount > 0 ? AssemblyExplorerFilterMode.WarningsOnly : AssemblyExplorerFilterMode.NonTubesOnly);
            }
            else if (chosen.HasValue &&
                     (_forceOverrideSolidIndices.Contains(chosen.Value) || _assumedWallOverrides.ContainsKey(chosen.Value)) &&
                     chosen.Value >= 0 &&
                     chosen.Value < manifest.Items.Length &&
                     manifest.Items[chosen.Value].IsHollowTube &&
                     (_assemblyFilterMode == AssemblyExplorerFilterMode.WarningsOnly || _assemblyFilterMode == AssemblyExplorerFilterMode.NonTubesOnly))
            {
                var promotedItem = manifest.Items[chosen.Value];
                _assemblyFilterMode = (promotedItem.IsBomRepresentative || string.IsNullOrEmpty(promotedItem.BomGroupId))
                    ? AssemblyExplorerFilterMode.BomUnique
                    : AssemblyExplorerFilterMode.AllHollowTubes;
            }
            else if (chosen.HasValue &&
                     chosen.Value >= 0 &&
                     chosen.Value < manifest.Items.Length &&
                     manifest.Items[chosen.Value].IsWarning &&
                     (_assemblyFilterMode == AssemblyExplorerFilterMode.BomUnique || _assemblyFilterMode == AssemblyExplorerFilterMode.AllHollowTubes))
            {
                _assemblyFilterMode = AssemblyExplorerFilterMode.WarningsOnly;
            }

            SetSelectedAssemblySolidCore(chosen);
            RebuildFilteredAssemblyItems();
            NotifyAssemblyProperties();
        }

        private void SetSelectedAssemblySolidCore(int? solidIndex)
        {
            _selectedAssemblySolidIndex = solidIndex;
            lock (_collectionSync)
            {
                for (int i = 0; i < AllAssemblyItems.Count; i++)
                    AllAssemblyItems[i].IsSelected = solidIndex.HasValue && AllAssemblyItems[i].SolidIndex == solidIndex.Value;
            }
            OnPropertyChanged(nameof(SelectedAssemblySolidIndex));
            OnPropertyChanged(nameof(SelectedAssemblyItem));
            OnPropertyChanged(nameof(CanPreviewDatum));
            OnPropertyChanged(nameof(CanUnbend));
            NotifySolidCoreProperties();
        }

        private void RebuildFilteredAssemblyItems()
        {
            string query = (_assemblySearchText ?? string.Empty).Trim();
            lock (_collectionSync)
            {
                var matched = new List<AssemblyItemViewItem>();
                for (int i = 0; i < AllAssemblyItems.Count; i++)
                {
                    var item = AllAssemblyItems[i];
                    bool modeMatch;
                    switch (_assemblyFilterMode)
                    {
                        case AssemblyExplorerFilterMode.BomUnique:
                            modeMatch = item.IsHollowTube && (item.IsBomRepresentative || string.IsNullOrEmpty(item.BomGroupId));
                            break;
                        case AssemblyExplorerFilterMode.AllHollowTubes:
                            modeMatch = item.IsHollowTube;
                            break;
                        case AssemblyExplorerFilterMode.WarningsOnly:
                            modeMatch = item.IsWarning;
                            break;
                        case AssemblyExplorerFilterMode.NonTubesOnly:
                            modeMatch = item.IsNonTube;
                            break;
                        default:
                            modeMatch = true;
                            break;
                    }
                    if (!modeMatch) continue;

                    if (query.Length > 0)
                    {
                        bool textMatch =
                            item.CleanPartName.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0 ||
                            item.BomGroupId.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0 ||
                            item.AssemblyPath.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0 ||
                            item.Category.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0 ||
                            item.Note.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0;
                        if (!textMatch) continue;
                    }

                    matched.Add(item);
                }

                if (_assemblyFilterMode == AssemblyExplorerFilterMode.BomUnique && matched.Count > 1)
                    matched.Sort(CompareBomDisplayOrder);

                FilteredAssemblyItems.Clear();
                for (int i = 0; i < matched.Count; i++)
                    FilteredAssemblyItems.Add(matched[i]);
            }
        }

        private static int CompareBomDisplayOrder(AssemblyItemViewItem a, AssemblyItemViewItem b)
        {
            bool aHasBom = !string.IsNullOrEmpty(a.BomGroupId);
            bool bHasBom = !string.IsNullOrEmpty(b.BomGroupId);
            if (aHasBom != bHasBom) return aHasBom ? -1 : 1;
            if (aHasBom)
            {
                int aNum = ParseBomGroupNumber(a.BomGroupId);
                int bNum = ParseBomGroupNumber(b.BomGroupId);
                if (aNum != bNum) return aNum.CompareTo(bNum);
                int cmp = StringComparer.OrdinalIgnoreCase.Compare(a.BomGroupId, b.BomGroupId);
                if (cmp != 0) return cmp;
            }
            if (a.IsBentTube != b.IsBentTube) return a.IsBentTube ? -1 : 1;
            return a.SolidIndex.CompareTo(b.SolidIndex);
        }

        private static int ParseBomGroupNumber(string bomGroupId)
        {
            if (string.IsNullOrEmpty(bomGroupId)) return int.MaxValue;
            int dash = bomGroupId.LastIndexOf('-');
            string tail = dash >= 0 && dash + 1 < bomGroupId.Length ? bomGroupId.Substring(dash + 1) : bomGroupId;
            return int.TryParse(tail, NumberStyles.Integer, CultureInfo.InvariantCulture, out int num) ? num : int.MaxValue;
        }

        public int[] ResolveBatchTargetIndices()
        {
            if (_assemblyManifest == null)
                return Array.Empty<int>();

            var list = new List<int>();
            var seen = new HashSet<int>();
            if (_assemblyManifest.BomGroups != null)
            {
                for (int i = 0; i < _assemblyManifest.BomGroups.Length; i++)
                {
                    var g = _assemblyManifest.BomGroups[i];
                    if (_batchTargetScope == BatchTargetScopeMode.BentBomTubesOnly && g.BendCount <= 0 && g.Category != "BentTube")
                        continue;
                    if (seen.Add(g.RepresentativeSolidIndex))
                        list.Add(g.RepresentativeSolidIndex);
                }
            }

            if (_assemblyManifest.Items != null)
            {
                for (int i = 0; i < _assemblyManifest.Items.Length; i++)
                {
                    var it = _assemblyManifest.Items[i];
                    bool isPromoted = _forceOverrideSolidIndices.Contains(it.SolidIndex);
                    if ((!it.IsHollowTube && !isPromoted) || !string.IsNullOrEmpty(it.BomGroupId))
                        continue;
                    if (_batchTargetScope == BatchTargetScopeMode.BentBomTubesOnly && it.BendCount <= 0 && it.Category != "BentTube")
                        continue;
                    if (seen.Add(it.SolidIndex))
                        list.Add(it.SolidIndex);
                }
            }

            return list.ToArray();
        }

        private void RollbackUnverifiedForceOverride(int? solidIndex)
        {
            if (!solidIndex.HasValue || !_forceOverrideSolidIndices.Contains(solidIndex.Value))
                return;
            var items = _assemblyManifest?.Items;
            bool alreadyPromotedHollow = items != null &&
                solidIndex.Value >= 0 &&
                solidIndex.Value < items.Length &&
                items[solidIndex.Value] != null &&
                items[solidIndex.Value].IsHollowTube;
            if (!alreadyPromotedHollow)
                _forceOverrideSolidIndices.Remove(solidIndex.Value);
        }

        private void ApplyNonTubeItemSummary(AssemblyItemViewItem item)
        {
            if (item == null)
            {
                TubeOdIdSummaryText = "No Hollow Tube";
                TubeWallSummaryText = "Inspect Warnings / Ghost";
                TubeCutBadgeText = "Assembly";
                CertificationBadgeText = "NO HOLLOW TUBE SELECTED";
                ComposedBoundText = "—";
                FaceCoverageText = "—";
                YbcSummaryText = "Select a recognized hollow tube in the Assembly Explorer to compute YBC schedule.";
                CurrentStateText = "Assembly Ready";
                StatusMessage = "STEP Assembly loaded — inspect warnings or select a hollow tube.";
                return;
            }

            if (item.IsWarning)
            {
                TubeOdIdSummaryText = item.OuterDiameterMm.HasValue
                    ? string.Format(CultureInfo.InvariantCulture, "OD {0:0.00} mm / ⚠ No Bore", item.OuterDiameterMm.Value)
                    : "⚠ Tube Warning";
                TubeWallSummaryText = item.Category == "SolidCoreTubeWarning"
                    ? "ID = 0 (Missing Thin Feature)"
                    : (item.Category == "PartialBoreTubeWarning" ? "Blind / Partial Bore" : "Attached Tab/Boss");
                TubeCutBadgeText = "⚠ Warning";
                CertificationBadgeText = "⚠ CAD TUBE WARNING — CANNOT UNBEND WITHOUT CONTINUOUS HOLLOW BORE";
                ComposedBoundText = "—";
                FaceCoverageText = "—";
                YbcSummaryText = item.Note;
                CurrentStateText = "CAD Warning";
                StatusMessage = "⚠ " + item.CleanPartName + ": " + item.Note;
            }
            else
            {
                TubeOdIdSummaryText = "Non-Tube Part";
                TubeWallSummaryText = string.Format(CultureInfo.InvariantCulture, "{0} faces", item.Dto.FaceCount);
                TubeCutBadgeText = "Ghost Context";
                CertificationBadgeText = "NON-TUBE MECHANICAL CONTEXT SELECTED";
                ComposedBoundText = "—";
                FaceCoverageText = "—";
                YbcSummaryText = "Non-tube mechanical part — right-click 'Force Inspect as Tube' only for ultra-thick hollow tubes.";
                CurrentStateText = "Non-Tube";
                StatusMessage = item.CleanPartName + " (Non-Tube Ghost Context).";
            }
        }

        private void SyncRejectedAssemblyItemMetadataOnly(AssemblyItemViewItem item)
        {
            ComposedBoundText = "—";
            FaceCoverageText = "—";
            DimensionsSummaryText = "—";
            LimitationsText = string.Empty;

            if (item == null)
            {
                TubeOdIdSummaryText = "No Hollow Tube";
                TubeWallSummaryText = "Inspect Warnings / Ghost";
                TubeCutBadgeText = "Assembly";
                CertificationBadgeText = "NO HOLLOW TUBE SELECTED";
                YbcSummaryText = "Select a recognized hollow tube in the Assembly Explorer to compute YBC schedule.";
                return;
            }

            if (item.IsWarning)
            {
                TubeOdIdSummaryText = item.OuterDiameterMm.HasValue
                    ? string.Format(CultureInfo.InvariantCulture, "OD {0:0.00} mm / ⚠ No Bore", item.OuterDiameterMm.Value)
                    : "⚠ Tube Warning";
                TubeWallSummaryText = item.Category == "SolidCoreTubeWarning"
                    ? "ID = 0 (Missing Thin Feature)"
                    : (item.Category == "PartialBoreTubeWarning" ? "Blind / Partial Bore" : "Attached Tab/Boss");
                TubeCutBadgeText = "⚠ Warning";
                CertificationBadgeText = "⚠ CAD TUBE WARNING — CANNOT UNBEND WITHOUT CONTINUOUS HOLLOW BORE";
                YbcSummaryText = item.Note;
            }
            else if (!item.IsHollowTube)
            {
                TubeOdIdSummaryText = "Non-Tube Part";
                TubeWallSummaryText = string.Format(CultureInfo.InvariantCulture, "{0} faces", item.Dto.FaceCount);
                TubeCutBadgeText = "Ghost Context";
                CertificationBadgeText = "NON-TUBE MECHANICAL CONTEXT SELECTED";
                YbcSummaryText = "Non-tube mechanical part — right-click 'Force Inspect as Tube' only for ultra-thick hollow tubes.";
            }
            else
            {
                TubeOdIdSummaryText = item.OuterDiameterMm.HasValue && item.InnerDiameterMm.HasValue
                    ? string.Format(CultureInfo.InvariantCulture, "OD {0:0.00} / ID {1:0.00} mm", item.OuterDiameterMm.Value, item.InnerDiameterMm.Value)
                    : "OD — / ID — mm";
                TubeWallSummaryText = item.WallThicknessMm.HasValue
                    ? string.Format(CultureInfo.InvariantCulture, "Wall {0:0.00} mm", item.WallThicknessMm.Value)
                    : "Wall — mm";
                TubeCutBadgeText = "Rejected";
                CertificationBadgeText = "PROCESSING REJECTED";
                YbcSummaryText = "Inspection failed for " + item.CleanPartName + ".";
            }
        }

        private void NotifyAssemblyProperties()
        {
            OnPropertyChanged(nameof(AssemblyManifest));
            OnPropertyChanged(nameof(AssemblyContextPreview));
            OnPropertyChanged(nameof(IsAssemblyMode));
            OnPropertyChanged(nameof(InputCardHeaderText));
            OnPropertyChanged(nameof(AssemblySummaryText));
            OnPropertyChanged(nameof(BomTabText));
            OnPropertyChanged(nameof(AllTubesTabText));
            OnPropertyChanged(nameof(WarningsTabText));
            OnPropertyChanged(nameof(NonTubesTabText));
            OnPropertyChanged(nameof(IsFilterBomActive));
            OnPropertyChanged(nameof(IsFilterAllTubesActive));
            OnPropertyChanged(nameof(IsFilterWarningsActive));
            OnPropertyChanged(nameof(IsFilterNonTubesActive));
            OnPropertyChanged(nameof(CanRunBatchUnbend));
            OnPropertyChanged(nameof(BatchButtonText));
            OnPropertyChanged(nameof(CanPreviewDatum));
            OnPropertyChanged(nameof(CanUnbend));
            NotifySolidCoreProperties();
        }

        private void NotifySolidCoreProperties()
        {
            OnPropertyChanged(nameof(IsCurrentTargetSolidCoreOrigin));
            OnPropertyChanged(nameof(SolidCoreItemCount));
            OnPropertyChanged(nameof(UnassignedSolidCoreWarningCount));
            OnPropertyChanged(nameof(ShowSolidCoreWallPanel));
            OnPropertyChanged(nameof(CanApplyWallToSelected));
            OnPropertyChanged(nameof(CanApplyWallToAllWarnings));
            OnPropertyChanged(nameof(CanResetAssumedWalls));
            OnPropertyChanged(nameof(ApplyAllSolidCoreButtonText));
            OnPropertyChanged(nameof(SolidCoreWallStatusText));
        }

        private static YbcRowDto[] ResolveYbcDtos(JobResult result)
        {
            if (result.YbcRows != null && result.YbcRows.Length > 0)
                return result.YbcRows;

            if (result.CarrierSegments == null || result.CarrierSegments.Length == 0)
                return Array.Empty<YbcRowDto>();

            // Fallback synthesis for lightweight mock/fake sessions that only populate CarrierSegments
            var list = new List<YbcRowDto>();
            CarrierSegmentSummary pendingLine = null;
            int pendingLineIdx = -1;
            double lastClr = 0.0;
            int step = 1;

            for (int i = 0; i < result.CarrierSegments.Length; i++)
            {
                var seg = result.CarrierSegments[i];
                if (seg == null) continue;
                if (string.Equals(seg.Kind, "Line", StringComparison.OrdinalIgnoreCase))
                {
                    pendingLine = seg;
                    pendingLineIdx = i;
                }
                else
                {
                    double clr = seg.RadiusMm ?? 0.0;
                    lastClr = clr;
                    list.Add(new YbcRowDto
                    {
                        StepNumber = step,
                        StepLabel = "Bend " + step.ToString(CultureInfo.InvariantCulture),
                        IsTerminalStraight = false,
                        Y = pendingLine?.LengthMm ?? 0.0,
                        B = seg.AngleDegrees ?? 0.0,
                        C = 0.0,
                        Larc = seg.LengthMm,
                        ClrMm = clr,
                        StartStationMm = pendingLine?.StartStationMm ?? seg.StartStationMm,
                        EndStationMm = seg.EndStationMm,
                        LineSegmentPositionIndex = pendingLine != null ? pendingLineIdx : -1,
                        ArcSegmentPositionIndex = i,
                        Notes = "Bend " + step.ToString(CultureInfo.InvariantCulture)
                    });
                    step++;
                    pendingLine = null;
                    pendingLineIdx = -1;
                }
            }

            if (pendingLine != null)
            {
                list.Add(new YbcRowDto
                {
                    StepNumber = step,
                    StepLabel = list.Count == 0 ? "1 (Straight)" : step.ToString(CultureInfo.InvariantCulture) + " (End)",
                    IsTerminalStraight = true,
                    Y = pendingLine.LengthMm,
                    B = 0.0,
                    C = 0.0,
                    Larc = 0.0,
                    ClrMm = lastClr,
                    StartStationMm = pendingLine.StartStationMm,
                    EndStationMm = pendingLine.EndStationMm,
                    LineSegmentPositionIndex = pendingLineIdx,
                    ArcSegmentPositionIndex = -1,
                    Notes = "Final Straight"
                });
            }

            return list.ToArray();
        }

        private void CancelCurrentPollOnly()
        {
            var prevCts = Interlocked.Exchange(ref _activePollCts, null);
            if (prevCts != null)
            {
                try { prevCts.Cancel(); } catch { }
            }
        }

        private async Task CancelActiveWorkerJobLockedAsync()
        {
            CancelCurrentPollOnly();
            var prevJob = Interlocked.Exchange(ref _activeJobId, null);
            var client = _client;
            if (client != null && !string.IsNullOrEmpty(prevJob))
            {
                try
                {
                    await client.CancelAsync(prevJob, _disposeCts.Token);
                }
                catch
                {
                    await ResetClientAsync();
                }
            }
        }

        private async Task<ITubeJobClient> EnsureClientAsync(CancellationToken cancellation)
        {
            if (Volatile.Read(ref _disposedFlag) != 0)
                throw new ObjectDisposedException(nameof(TubePanelViewModel));

            using (var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellation, _disposeCts.Token))
            {
                await _clientLock.WaitAsync(linked.Token).ConfigureAwait(false);
                try
                {
                    lock (_disposeSync)
                    {
                        if (_disposedFlag != 0)
                            throw new ObjectDisposedException(nameof(TubePanelViewModel));
                        if (_client != null)
                            return _client;
                    }

                    var started = await _sessionFactory.StartClientAsync(linked.Token).ConfigureAwait(false);
                    lock (_disposeSync)
                    {
                        if (_disposedFlag != 0)
                        {
                            started?.Dispose();
                            throw new ObjectDisposedException(nameof(TubePanelViewModel));
                        }
                        _client = started;
                        return _client;
                    }
                }
                finally
                {
                    _clientLock.Release();
                }
            }
        }

        private async Task ResetClientAsync()
        {
            Interlocked.Exchange(ref _activeJobId, null);
            await _clientLock.WaitAsync().ConfigureAwait(false);
            try
            {
                ITubeJobClient old;
                lock (_disposeSync)
                {
                    old = _client;
                    _client = null;
                }
                old?.Dispose();
            }
            finally
            {
                _clientLock.Release();
            }
        }

        private void InvalidateAlignedExport(bool invalidateYbc)
        {
            _exportAlignedWithCurrentInputs = false;
            if (invalidateYbc)
                _ybcAlignedWithCurrentInputs = false;
            NotifyViewportAlignmentProperties();
        }

        private void NotifyClockingOffsetChanged()
        {
            if (!_isBusy && !string.IsNullOrWhiteSpace(_inputPath) && File.Exists(_inputPath))
            {
                CertificationBadgeText = "CLOCKING CHANGED (AWAITING UNBEND)";
                StatusMessage = string.Format(
                    CultureInfo.InvariantCulture,
                    "Clocking offset changed to {0:0.###}° — click '▶ Unbend & Verify AP203' to regenerate +Z straight STEP.",
                    _angularOffsetDegrees);
            }
        }

        private static string FormatBadgeNumber(double value, string format, int decimals)
        {
            if (double.IsNaN(value) || double.IsInfinity(value))
                return "—";
            double rounded = Math.Round(value, decimals, MidpointRounding.AwayFromZero);
            if (Math.Abs(rounded) < 1e-12)
                rounded = 0.0;
            return rounded.ToString(format, CultureInfo.InvariantCulture);
        }

        private void UpsertSessionSourcePreview(
            string inputPath,
            string inputSha,
            int? solidIndex,
            string startEndId,
            double offsetDeg,
            double? assumedWallMm,
            PreviewArtifact sourcePreview)
        {
            if (sourcePreview == null || string.IsNullOrEmpty(inputPath) || string.IsNullOrEmpty(inputSha))
                return;

            for (int i = 0; i < _sessionSourcePreviews.Count; i++)
            {
                var cur = _sessionSourcePreviews[i];
                if (cur != null &&
                    string.Equals(cur.InputPath, inputPath, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(cur.InputSha256, inputSha, StringComparison.OrdinalIgnoreCase) &&
                    cur.SolidIndex == solidIndex &&
                    string.Equals(cur.StartEndId, startEndId, StringComparison.Ordinal) &&
                    Math.Abs(cur.AngularOffsetDegrees - offsetDeg) <= 1e-9 &&
                    NullableWallMatches(cur.AssumedWallThicknessMm, assumedWallMm))
                {
                    cur.SourcePreview = sourcePreview;
                    return;
                }
            }

            _sessionSourcePreviews.Add(new CachedSourcePreviewEntry
            {
                InputPath = inputPath,
                InputSha256 = inputSha,
                SolidIndex = solidIndex,
                StartEndId = startEndId,
                AngularOffsetDegrees = offsetDeg,
                AssumedWallThicknessMm = assumedWallMm,
                SourcePreview = sourcePreview
            });
        }

        private bool TryFindSessionSourcePreview(
            string inputPath,
            string inputSha,
            int? solidIndex,
            string startEndId,
            double offsetDeg,
            double? assumedWallMm,
            out CachedSourcePreviewEntry entry)
        {
            for (int i = 0; i < _sessionSourcePreviews.Count; i++)
            {
                var cur = _sessionSourcePreviews[i];
                if (cur?.SourcePreview != null &&
                    string.Equals(cur.InputPath, inputPath, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(cur.InputSha256, inputSha, StringComparison.OrdinalIgnoreCase) &&
                    cur.SolidIndex == solidIndex &&
                    string.Equals(cur.StartEndId, startEndId, StringComparison.Ordinal) &&
                    Math.Abs(cur.AngularOffsetDegrees - offsetDeg) <= 1e-9 &&
                    NullableWallMatches(cur.AssumedWallThicknessMm, assumedWallMm))
                {
                    entry = cur;
                    return true;
                }
            }
            entry = null;
            return false;
        }

        private void UpsertSessionConvertedItem(CachedBatchStraightItem entry)
        {
            if (entry?.StraightPreview == null || entry.BatchDto == null)
                return;

            for (int i = 0; i < _sessionConvertedHistory.Count; i++)
            {
                var cur = _sessionConvertedHistory[i];
                if (cur != null &&
                    string.Equals(cur.InputPath, entry.InputPath, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(cur.InputSha256, entry.InputSha256, StringComparison.OrdinalIgnoreCase) &&
                    cur.RepresentativeSolidIndex == entry.RepresentativeSolidIndex &&
                    string.Equals(cur.StartEndId, entry.StartEndId, StringComparison.Ordinal) &&
                    Math.Abs(cur.AngularOffsetDegrees - entry.AngularOffsetDegrees) <= 1e-9 &&
                    NullableWallMatches(cur.AssumedWallThicknessMm, entry.AssumedWallThicknessMm))
                {
                    _sessionConvertedHistory[i] = entry;
                    return;
                }
            }

            _sessionConvertedHistory.Add(entry);
        }

        private bool TryFindSessionConvertedEntry(
            string inputPath,
            string inputSha,
            int solidIndex,
            string startEndId,
            double offsetDeg,
            double? assumedWallMm,
            out CachedBatchStraightItem found)
        {
            string targetBomId = null;
            var items = _assemblyManifest?.Items;
            if (items != null && solidIndex >= 0 && solidIndex < items.Length)
                targetBomId = items[solidIndex]?.BomGroupId;

            CachedBatchStraightItem bomFallback = null;
            for (int i = 0; i < _sessionConvertedHistory.Count; i++)
            {
                var cur = _sessionConvertedHistory[i];
                if (cur?.StraightPreview == null || cur.BatchDto == null)
                    continue;
                if (!string.Equals(cur.InputPath, inputPath, StringComparison.OrdinalIgnoreCase) ||
                    !string.Equals(cur.InputSha256, inputSha, StringComparison.OrdinalIgnoreCase) ||
                    !string.Equals(cur.StartEndId, startEndId, StringComparison.Ordinal) ||
                    Math.Abs(cur.AngularOffsetDegrees - offsetDeg) > 1e-9 ||
                    !NullableWallMatches(cur.AssumedWallThicknessMm, assumedWallMm))
                {
                    continue;
                }

                if (cur.RepresentativeSolidIndex == solidIndex)
                {
                    found = cur;
                    return true;
                }

                if (bomFallback == null &&
                    !string.IsNullOrEmpty(targetBomId) &&
                    string.Equals(cur.BomGroupId, targetBomId, StringComparison.OrdinalIgnoreCase))
                {
                    bomFallback = cur;
                }
            }

            found = bomFallback;
            return found != null;
        }

        private void RebuildActiveDatumBatchCacheFromSessionHistory(
            string inputPath,
            string inputSha,
            string startEndId,
            double offsetDeg)
        {
            _batchStraightBySolid.Clear();
            _batchStraightByBomGroup.Clear();
            if (!IsAssemblyMode)
                return;

            for (int i = 0; i < _sessionConvertedHistory.Count; i++)
            {
                var cur = _sessionConvertedHistory[i];
                if (cur?.StraightPreview == null || cur.BatchDto == null || cur.RepresentativeSolidIndex < 0)
                    continue;
                if (!string.Equals(cur.InputPath, inputPath, StringComparison.OrdinalIgnoreCase) ||
                    (!string.IsNullOrEmpty(inputSha) && !string.Equals(cur.InputSha256, inputSha, StringComparison.OrdinalIgnoreCase)) ||
                    !string.Equals(cur.StartEndId, startEndId, StringComparison.Ordinal) ||
                    Math.Abs(cur.AngularOffsetDegrees - offsetDeg) > 1e-9)
                {
                    continue;
                }

                double? effWall = GetCurrentEffectiveAssumedWall(cur.RepresentativeSolidIndex);
                if (!NullableWallMatches(cur.AssumedWallThicknessMm, effWall))
                    continue;

                _batchStraightBySolid[cur.RepresentativeSolidIndex] = cur;
                if (!string.IsNullOrEmpty(cur.BomGroupId))
                {
                    var items = _assemblyManifest?.Items;
                    bool isRep = items != null &&
                        cur.RepresentativeSolidIndex < items.Length &&
                        items[cur.RepresentativeSolidIndex]?.IsBomRepresentative == true;
                    if (isRep || !_batchStraightByBomGroup.ContainsKey(cur.BomGroupId))
                        _batchStraightByBomGroup[cur.BomGroupId] = cur;
                }
            }
        }

        private void RecordSingleUnbendInSessionCache(
            JobResult result,
            string expectedPath,
            string expectedSha,
            int? effectiveExpectedSolid,
            double? expectedAssumedWall,
            string expectedStartEnd,
            double expectedOffset,
            YbcRowDto[] resolvedYbcDtos)
        {
            if (_straightPreview == null || result == null)
                return;

            int repIdx = IsAssemblyMode ? (effectiveExpectedSolid ?? -1) : -1;
            string bomGroupId = null;
            string cleanPartName = Path.GetFileNameWithoutExtension(expectedPath);
            string category = (resolvedYbcDtos != null && resolvedYbcDtos.Any(r => !r.IsTerminalStraight)) ? "BentTube" : "StraightTube";
            int qty = 1;
            int bendCount = resolvedYbcDtos != null ? resolvedYbcDtos.Count(r => !r.IsTerminalStraight) : 0;

            var items = _assemblyManifest?.Items;
            int canonicalRepIdx = repIdx;
            if (IsAssemblyMode && items != null && repIdx >= 0 && repIdx < items.Length && items[repIdx] != null)
            {
                var itemMeta = items[repIdx];
                bomGroupId = itemMeta.BomGroupId;
                if (!string.IsNullOrWhiteSpace(itemMeta.CleanPartName))
                    cleanPartName = itemMeta.CleanPartName;
                if (!string.IsNullOrWhiteSpace(itemMeta.Category))
                    category = itemMeta.Category;
                qty = Math.Max(1, itemMeta.BomQuantity);
                if (_assemblyManifest.BomGroups != null && !string.IsNullOrEmpty(bomGroupId))
                {
                    var g = _assemblyManifest.BomGroups.FirstOrDefault(x => x != null && string.Equals(x.BomGroupId, bomGroupId, StringComparison.OrdinalIgnoreCase));
                    if (g != null)
                        canonicalRepIdx = g.RepresentativeSolidIndex;
                }
            }

            var dto = new BatchUnbendItemResultDto
            {
                SolidIndex = canonicalRepIdx,
                BomGroupId = bomGroupId,
                Quantity = qty,
                CleanPartName = cleanPartName,
                Category = category,
                Succeeded = true,
                OuterDiameterMm = result.Datum?.OuterDiameterMm ?? _lastOuterDiameterMm,
                InnerDiameterMm = result.Datum?.InnerDiameterMm ?? _lastInnerDiameterMm,
                IsSolidCoreOrigin = IsCurrentTargetSolidCoreOrigin,
                HasAssumedWall = expectedAssumedWall.HasValue,
                AssumedWallThicknessMm = expectedAssumedWall,
                BendCount = bendCount,
                DevelopedLengthMm = result.Datum?.DevelopedLengthMm ?? _lastDevelopedLengthMm,
                CertificationStatus = result.CertificationStatus,
                ComposedErrorUpperBoundMm = result.ComposedErrorUpperBoundMm,
                AdoptedFaceCount = result.AdoptedFaceCount,
                TotalEvaluatedFaceCount = result.TotalEvaluatedFaceCount,
                OutputStepPath = result.OutputStepPath,
                OutputStepSha256 = result.OutputStepSha256,
                ReportPath = result.ReportPath,
                Datum = result.Datum,
                CarrierSegments = result.CarrierSegments,
                YbcRows = resolvedYbcDtos,
                ErrorBudgetStages = result.ErrorBudgetStages,
                Limitations = result.Limitations
            };

            var cached = new CachedBatchStraightItem
            {
                JobId = result.JobId,
                InputPath = expectedPath,
                InputSha256 = expectedSha,
                RepresentativeSolidIndex = canonicalRepIdx,
                BomGroupId = bomGroupId,
                StartEndId = expectedStartEnd,
                AngularOffsetDegrees = expectedOffset,
                IsSolidCoreOrigin = IsCurrentTargetSolidCoreOrigin,
                AssumedWallThicknessMm = expectedAssumedWall,
                BatchDto = dto,
                StraightPreview = _straightPreview
            };

            UpsertSessionConvertedItem(cached);
            if (IsAssemblyMode && canonicalRepIdx >= 0)
            {
                _batchStraightBySolid[canonicalRepIdx] = cached;
                if (repIdx >= 0 && repIdx != canonicalRepIdx)
                    _batchStraightBySolid[repIdx] = cached;
                if (!string.IsNullOrEmpty(bomGroupId))
                    _batchStraightByBomGroup[bomGroupId] = cached;
            }
        }

        private void SyncAssemblyItemCacheFlags()
        {
            if (!IsAssemblyMode)
                return;

            string fullInput = string.IsNullOrWhiteSpace(_inputPath) ? string.Empty : Path.GetFullPath(_inputPath);
            string knownSha = _sourcePreviewInputSha256 ?? _lastYbcInputSha256;

            lock (_collectionSync)
            {
                for (int i = 0; i < AllAssemblyItems.Count; i++)
                {
                    var item = AllAssemblyItems[i];
                    bool isCached = false;
                    if (!string.IsNullOrEmpty(fullInput))
                    {
                        CachedBatchStraightItem cand = null;
                        if (!_batchStraightBySolid.TryGetValue(item.SolidIndex, out cand) &&
                            !string.IsNullOrEmpty(item.BomGroupId))
                        {
                            _batchStraightByBomGroup.TryGetValue(item.BomGroupId, out cand);
                        }

                        if (cand?.StraightPreview != null &&
                            string.Equals(cand.InputPath, fullInput, StringComparison.OrdinalIgnoreCase) &&
                            (string.IsNullOrEmpty(knownSha) || string.Equals(cand.InputSha256, knownSha, StringComparison.OrdinalIgnoreCase)) &&
                            string.Equals(cand.StartEndId, _startEndId, StringComparison.Ordinal) &&
                            Math.Abs(cand.AngularOffsetDegrees - _angularOffsetDegrees) <= 1e-9 &&
                            NullableWallMatches(cand.AssumedWallThicknessMm, GetCurrentEffectiveAssumedWall(item.SolidIndex)))
                        {
                            isCached = true;
                        }
                    }
                    item.IsCachedInSession = isCached;
                }
            }
        }

        private void NotifyViewportAlignmentProperties()
        {
            SyncAssemblyItemCacheFlags();
            OnPropertyChanged(nameof(HasInputLoaded));
            OnPropertyChanged(nameof(LoadedBadgeText));
            OnPropertyChanged(nameof(SourcePreview));
            OnPropertyChanged(nameof(StraightPreview));
            OnPropertyChanged(nameof(ActivePreview));
            OnPropertyChanged(nameof(HasAlignedStraightPreview));
            OnPropertyChanged(nameof(AlignedRackItemCount));
            OnPropertyChanged(nameof(CachedBomGroupCount));
            OnPropertyChanged(nameof(TotalConvertibleGroupCount));
            OnPropertyChanged(nameof(HasSessionCachedItems));
            OnPropertyChanged(nameof(CanConvertAllAndCache));
            OnPropertyChanged(nameof(CanResetSessionCache));
            OnPropertyChanged(nameof(CanExportAssemblyPackage));
            OnPropertyChanged(nameof(SessionCacheBadgeText));
            OnPropertyChanged(nameof(ConvertAllButtonText));
            OnPropertyChanged(nameof(CompactQualityBadgeText));
            OnPropertyChanged(nameof(ShowYbcDrawer));
            OnPropertyChanged(nameof(HasBatchRackAvailable));
            OnPropertyChanged(nameof(StraightDisplayMode));
            OnPropertyChanged(nameof(IsStraightSingleMode));
            OnPropertyChanged(nameof(IsStraightRackMode));
            OnPropertyChanged(nameof(IsActiveStraightRackView));
            OnPropertyChanged(nameof(StraightRackButtonText));
            OnPropertyChanged(nameof(StraightViewportHeaderText));
            OnPropertyChanged(nameof(ActiveRackRepresentativeSolidIndex));
            OnPropertyChanged(nameof(ShowRightHighlightBadge));
            OnPropertyChanged(nameof(ShowStraightEmptyOverlay));
            OnPropertyChanged(nameof(StraightEmptyOverlayDetail));
            OnPropertyChanged(nameof(CanExportStep));
            OnPropertyChanged(nameof(CanExportYbc));
        }

        private static string ComputeSha256(string path)
        {
            using (var sha = SHA256.Create())
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, FileOptions.SequentialScan))
                return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
        }

        private void OnPropertyChanged([CallerMemberName] string propertyName = null) =>
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));

        public void Dispose()
        {
            ITubeJobClient clientToDispose;
            lock (_disposeSync)
            {
                if (_disposedFlag != 0) return;
                _disposedFlag = 1;
                clientToDispose = _client;
                _client = null;
            }
            Interlocked.Increment(ref _runGeneration);
            try { _disposeCts.Cancel(); } catch { }
            try { _activePollCts?.Cancel(); } catch { }
            clientToDispose?.Dispose();
        }
    }
}
