using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using Tube.Contracts;

namespace Tube.Wpf
{
    public sealed class MeshPresenter
    {
        private sealed class BendLabelDescriptor
        {
            public int SegmentIndex;
            public Point3D WorldMidpoint;
            public string LabelText;
        }

        private sealed class RackSlotRuntime
        {
            public int RepresentativeSolidIndex;
            public string HeaderText;
            public string ShortTagText;
            public PreviewArtifact Artifact;
            public double ShiftX;
            public double SlotCenterX;
            public double RenderedCanvasTop = double.NaN;
        }

        private struct TriKey : IEquatable<TriKey>
        {
            public readonly int V0;
            public readonly int V1;
            public readonly int V2;

            public TriKey(int v0, int v1, int v2)
            {
                V0 = v0;
                V1 = v1;
                V2 = v2;
            }

            public bool Equals(TriKey other) => V0 == other.V0 && V1 == other.V1 && V2 == other.V2;
            public override bool Equals(object obj) => obj is TriKey other && Equals(other);
            public override int GetHashCode()
            {
                unchecked
                {
                    int h = V0;
                    h = (h * 397) ^ V1;
                    h = (h * 397) ^ V2;
                    return h;
                }
            }
        }

        private readonly Model3DGroup _sceneGroup = new Model3DGroup();
        private readonly Model3DGroup _contentGroup = new Model3DGroup();
        private readonly Model3DGroup _rackGroup = new Model3DGroup();
        private readonly Model3DGroup _overlayGroup = new Model3DGroup();
        private readonly Model3DGroup _ghostGroup = new Model3DGroup();
        private readonly TranslateTransform3D _activeContentTransform = new TranslateTransform3D(0.0, 0.0, 0.0);
        private readonly Dictionary<Model3D, string> _markerModels = new Dictionary<Model3D, string>();
        private readonly List<BendLabelDescriptor> _bendLabels = new List<BendLabelDescriptor>();
        private readonly List<BendLabelDescriptor> _feedLabels = new List<BendLabelDescriptor>();
        private readonly PerspectiveCamera _camera;
        private readonly ViewportCameraController _cameraController = new ViewportCameraController();
        private readonly Viewport3D _viewport;
        private readonly Canvas _labelCanvas;
        private readonly Border _container;

        private PreviewArtifact _currentArtifact;
        private Point3DCollection _preparedPositions;
        private Vector3DCollection _preparedNormals;
        private int[] _preparedTriangles;
        private int[] _triangleSegmentOwners;
        private Dictionary<TriKey, int> _triangleOwnerLookup;
        private GeometryModel3D _baseTubeModel;
        private GeometryModel3D _feedTubeModel;
        private GeometryModel3D _bendTubeModel;
        private bool _showWireframeOverlay;
        private bool _showBendLabels = true;
        private int _highlightedLineSegmentIndex = -1;
        private int _highlightedArcSegmentIndex = -1;
        private string _activeFeedLabelOverride;
        private int _highlightedFeedTriangleCount;
        private int _highlightedBendTriangleCount;
        private int _visibleBendLabelCount;
        private int _visibleFeedLabelCount;
        private string _activeFeedLabelRenderedText;

        private PreviewArtifact _assemblyContextArtifact;
        private string _framedAssemblyInputSha256;
        private AssemblyManifestDto _assemblyManifest;
        private Point3DCollection _contextPositions;
        private Vector3DCollection _contextNormals;
        private GeometryModel3D _ghostBomTwinModel;
        private GeometryModel3D _ghostSelectableTubesModel;
        private GeometryModel3D _ghostSolidCoreRodsModel;
        private GeometryModel3D _ghostNonTubeContextModel;
        private Dictionary<TriKey, int> _ghostTubeOwnerLookup;
        private int? _activeAssemblySolidIndex;
        private bool _showGhostContext = true;
        private int _ghostBomTwinTriangleCount;
        private int _ghostSelectableTubeTriangleCount;
        private int _ghostNonTubeTriangleCount;

        private bool _isRackMode;
        private string _rackSignature;
        private readonly List<RackSlotRuntime> _rackSlots = new List<RackSlotRuntime>();
        private int _activeRackSlotIndex = -1;
        private double _activeContentOffsetX;
        private GeometryModel3D _rackNeighborsModel;
        private GeometryModel3D _rackBaselineModel;
        private Dictionary<TriKey, int> _rackTubeOwnerLookup;
        private PreviewVec3 _rackBoundsMin;
        private PreviewVec3 _rackBoundsMax;
        private double _rackHeaderLeadMm = 20.0;
        private int _rackNeighborTriangleCount;
        private int _visibleRackHeaderCount;

        private GeometryModel3D _pivotIndicatorModel;
        private TranslateTransform3D _pivotTransform;
        private double _sceneScaleMm = 200.0;

        private Point _lastMouse;
        private Point _leftDownPos;
        private bool _leftButtonTracking;
        private bool _middleDragging;
        private bool _pendingLayoutAutoFit;
        private bool _userModifiedCamera;
        private ViewportNavigationMode _activeDragMode = ViewportNavigationMode.None;

        public event EventHandler<string> StartEndSelected;
        public event EventHandler<int> SegmentSelected;
        public event EventHandler<int> AssemblyTubeSelected;

        public FrameworkElement View => _container;
        public Viewport3D Viewport => _viewport;
        public PerspectiveCamera Camera => _camera;
        public ViewportCameraController CameraController => _cameraController;
        public PreviewArtifact CurrentArtifact => _currentArtifact;
        public PreviewArtifact CurrentAssemblyContextArtifact => _assemblyContextArtifact;
        public int? ActiveAssemblySolidIndex => _activeAssemblySolidIndex;
        public int ModelCount => _contentGroup.Children.Count;
        public int ContentGroupSceneIndex => _sceneGroup.Children.IndexOf(_contentGroup);
        public int OverlayGroupSceneIndex => _sceneGroup.Children.IndexOf(_overlayGroup);
        public int GhostGroupSceneIndex => _sceneGroup.Children.IndexOf(_ghostGroup);
        public int GhostBomTwinTriangleCount => _ghostBomTwinTriangleCount;
        public int GhostSelectableTubeTriangleCount => _ghostSelectableTubeTriangleCount;
        public int GhostNonTubeTriangleCount => _ghostNonTubeTriangleCount;
        public bool IsRackMode => _isRackMode;
        public int RackSlotCount => _rackSlots.Count;
        public int ActiveRackSlotIndex => _activeRackSlotIndex;
        public double ActiveContentOffsetX => _activeContentOffsetX;
        public int RackNeighborTriangleCount => _rackNeighborTriangleCount;
        public int VisibleRackHeaderCount => _visibleRackHeaderCount;
        public string GetRackHeaderText(int slotIndex) =>
            slotIndex >= 0 && slotIndex < _rackSlots.Count ? _rackSlots[slotIndex].HeaderText : null;
        public double GetRackHeaderCanvasTop(int slotIndex) =>
            slotIndex >= 0 && slotIndex < _rackSlots.Count ? _rackSlots[slotIndex].RenderedCanvasTop : double.NaN;
        public double GetRackSlotCenterX(int slotIndex) =>
            slotIndex >= 0 && slotIndex < _rackSlots.Count ? _rackSlots[slotIndex].SlotCenterX : 0.0;
        public ViewportNavigationMode ActiveDragMode => _activeDragMode;

        public bool ShowGhostContext
        {
            get => _showGhostContext;
            set
            {
                if (_showGhostContext == value) return;
                _showGhostContext = value;
                RebuildGhostContextGroup();
            }
        }

        public int HighlightedLineSegmentIndex => _highlightedLineSegmentIndex;
        public int HighlightedArcSegmentIndex => _highlightedArcSegmentIndex;
        public int HighlightedFeedTriangleCount => _highlightedFeedTriangleCount;
        public int HighlightedBendTriangleCount => _highlightedBendTriangleCount;
        public int VisibleBendLabelCount => _visibleBendLabelCount;
        public int VisibleFeedLabelCount => _visibleFeedLabelCount;
        public string ActiveFeedLabelText => _activeFeedLabelRenderedText;
        public string GetBendLabelText(int ordinal) =>
            ordinal >= 0 && ordinal < _bendLabels.Count ? _bendLabels[ordinal].LabelText : null;

        public bool ShowBendLabels
        {
            get => _showBendLabels;
            set
            {
                if (_showBendLabels == value) return;
                _showBendLabels = value;
                UpdateOverlayLabels();
            }
        }

        public bool ReverseWheelZoom
        {
            get => _cameraController.ReverseWheelZoom;
            set => _cameraController.ReverseWheelZoom = value;
        }

        public MeshPresenter()
        {
            _camera = new PerspectiveCamera
            {
                FieldOfView = 42.0,
                NearPlaneDistance = 0.5,
                FarPlaneDistance = 500000.0
            };

            // SOLIDWORKS 3-point studio lighting calibrated for Satin Steel Blue-Silver on Light Sky
            // Crucial render order for WPF MILCore DX9: opaque _contentGroup & _overlayGroup FIRST, translucent _ghostGroup LAST!
            _contentGroup.Transform = _activeContentTransform;
            _sceneGroup.Children.Add(new AmbientLight(Color.FromRgb(108, 122, 142)));
            _sceneGroup.Children.Add(new DirectionalLight(Color.FromRgb(242, 246, 252), new Vector3D(-0.55, -0.45, -0.70)));
            _sceneGroup.Children.Add(new DirectionalLight(Color.FromRgb(148, 172, 202), new Vector3D(0.65, 0.50, 0.45)));
            _sceneGroup.Children.Add(_contentGroup);
            _sceneGroup.Children.Add(_rackGroup);
            _sceneGroup.Children.Add(_overlayGroup);
            _sceneGroup.Children.Add(_ghostGroup);

            _viewport = new Viewport3D { Camera = _camera, ClipToBounds = true };
            _viewport.Children.Add(new ModelVisual3D { Content = _sceneGroup });

            _labelCanvas = new Canvas
            {
                IsHitTestVisible = false,
                ClipToBounds = true
            };

            var rootGrid = new Grid { ClipToBounds = true };
            rootGrid.Children.Add(_viewport);
            rootGrid.Children.Add(_labelCanvas);

            var skyGradient = new LinearGradientBrush
            {
                StartPoint = new Point(0.0, 0.0),
                EndPoint = new Point(0.0, 1.0)
            };
            skyGradient.GradientStops.Add(new GradientStop(Color.FromRgb(255, 255, 255), 0.0));  // #FFFFFF
            skyGradient.GradientStops.Add(new GradientStop(Color.FromRgb(235, 242, 250), 0.48)); // #EBF2FA
            skyGradient.GradientStops.Add(new GradientStop(Color.FromRgb(191, 208, 228), 1.0));  // #BFD0E4
            skyGradient.Freeze();

            _container = new Border
            {
                Background = skyGradient,
                Child = rootGrid,
                Focusable = true
            };

            _container.SizeChanged += OnContainerSizeChanged;
            _container.MouseDown += OnMouseDown;
            _container.MouseMove += OnMouseMove;
            _container.MouseUp += OnMouseUp;
            _container.MouseLeave += OnMouseLeave;
            _container.MouseWheel += OnMouseWheel;
            _container.PreviewKeyDown += OnPreviewKeyDown;
            _container.PreviewKeyUp += OnPreviewKeyUp;

            _cameraController.ApplyTo(_camera);
        }

        public void ClearTubeContent()
        {
            _currentArtifact = null;
            _preparedPositions = null;
            _preparedNormals = null;
            _preparedTriangles = null;
            _triangleSegmentOwners = null;
            _triangleOwnerLookup = null;
            _baseTubeModel = null;
            _feedTubeModel = null;
            _bendTubeModel = null;
            _highlightedFeedTriangleCount = 0;
            _highlightedBendTriangleCount = 0;
            _visibleBendLabelCount = 0;
            _visibleFeedLabelCount = 0;
            _activeFeedLabelRenderedText = null;
            if (_assemblyContextArtifact == null)
            {
                _pendingLayoutAutoFit = false;
                _userModifiedCamera = false;
            }
            _bendLabels.Clear();
            _feedLabels.Clear();
            _labelCanvas.Children.Clear();
            _contentGroup.Children.Clear();
            _overlayGroup.Children.Clear();
            _markerModels.Clear();
            _pivotIndicatorModel = null;
            _pivotTransform = null;
        }

        public void Clear()
        {
            ClearStraightRackCore();
            ClearTubeContent();
            _pendingLayoutAutoFit = false;
            _userModifiedCamera = false;
            ClearAssemblyContext();
        }

        private void ClearStraightRackCore()
        {
            _isRackMode = false;
            _rackSignature = null;
            _rackSlots.Clear();
            _activeRackSlotIndex = -1;
            _activeContentOffsetX = 0.0;
            _activeContentTransform.OffsetX = 0.0;
            _rackNeighborsModel = null;
            _rackBaselineModel = null;
            _rackTubeOwnerLookup = null;
            _rackBoundsMin = null;
            _rackBoundsMax = null;
            _rackNeighborTriangleCount = 0;
            _visibleRackHeaderCount = 0;
            _rackGroup.Children.Clear();
        }

        public void ClearAssemblyContext()
        {
            _assemblyContextArtifact = null;
            _framedAssemblyInputSha256 = null;
            _assemblyManifest = null;
            _contextPositions = null;
            _contextNormals = null;
            _ghostBomTwinModel = null;
            _ghostSelectableTubesModel = null;
            _ghostSolidCoreRodsModel = null;
            _ghostNonTubeContextModel = null;
            _ghostTubeOwnerLookup = null;
            _activeAssemblySolidIndex = null;
            _ghostBomTwinTriangleCount = 0;
            _ghostSelectableTubeTriangleCount = 0;
            _ghostNonTubeTriangleCount = 0;
            _ghostGroup.Children.Clear();
        }

        private bool TryGetAssemblyEnvelopeBounds(out PreviewVec3 min, out PreviewVec3 max)
        {
            var ctx = _assemblyContextArtifact;
            var cur = _currentArtifact;
            if (ctx == null && cur == null)
            {
                min = null;
                max = null;
                return false;
            }
            if (ctx == null || ctx.BoundsMin == null || ctx.BoundsMax == null)
            {
                min = cur?.BoundsMin;
                max = cur?.BoundsMax;
                return min != null && max != null;
            }
            if (cur == null || cur.BoundsMin == null || cur.BoundsMax == null)
            {
                min = ctx.BoundsMin;
                max = ctx.BoundsMax;
                return true;
            }
            min = new PreviewVec3
            {
                X = Math.Min(ctx.BoundsMin.X, cur.BoundsMin.X),
                Y = Math.Min(ctx.BoundsMin.Y, cur.BoundsMin.Y),
                Z = Math.Min(ctx.BoundsMin.Z, cur.BoundsMin.Z)
            };
            max = new PreviewVec3
            {
                X = Math.Max(ctx.BoundsMax.X, cur.BoundsMax.X),
                Y = Math.Max(ctx.BoundsMax.Y, cur.BoundsMax.Y),
                Z = Math.Max(ctx.BoundsMax.Z, cur.BoundsMax.Z)
            };
            return true;
        }

        public void PresentAssemblyContext(
            PreviewArtifact contextArtifact,
            AssemblyManifestDto manifest,
            int? activeSolidIndex,
            bool showGhostContext = true)
        {
            if (contextArtifact == null)
            {
                ClearAssemblyContext();
                return;
            }
            contextArtifact.Validate();

            bool sameContext = ReferenceEquals(_assemblyContextArtifact, contextArtifact);
            bool isNewAssemblyFile = string.IsNullOrEmpty(_framedAssemblyInputSha256) ||
                                     !string.Equals(_framedAssemblyInputSha256, contextArtifact.InputSha256, StringComparison.OrdinalIgnoreCase);
            _assemblyContextArtifact = contextArtifact;
            _framedAssemblyInputSha256 = contextArtifact.InputSha256;
            _assemblyManifest = manifest;
            _activeAssemblySolidIndex = activeSolidIndex;
            _showGhostContext = showGhostContext;

            if (!sameContext || _contextPositions == null || _contextNormals == null)
            {
                int vc = contextArtifact.Positions.Length / 3;
                var pos = new Point3DCollection(vc);
                var nrm = new Vector3DCollection(vc);
                for (int v = 0; v < vc; v++)
                {
                    pos.Add(new Point3D(contextArtifact.Positions[v * 3], contextArtifact.Positions[v * 3 + 1], contextArtifact.Positions[v * 3 + 2]));
                    nrm.Add(new Vector3D(contextArtifact.Normals[v * 3], contextArtifact.Normals[v * 3 + 1], contextArtifact.Normals[v * 3 + 2]));
                }
                pos.Freeze();
                nrm.Freeze();
                _contextPositions = pos;
                _contextNormals = nrm;
            }

            RebuildGhostContextGroup();

            // Auto-fit to the full Assembly Envelope ONLY once when a new STEP assembly file is loaded;
            // clicking parts or promoting ID=0 rods (which refreshes contextArtifact for the same InputSha256) preserves camera!
            if (isNewAssemblyFile)
            {
                _userModifiedCamera = false;
                _pendingLayoutAutoFit = _container.ActualWidth <= 1.0 || _container.ActualHeight <= 1.0;
                if (TryGetAssemblyEnvelopeBounds(out var envMin, out var envMax))
                    FitToBoundsCore(envMin, envMax);
            }
            else
            {
                UpdateOverlayLabels();
            }
        }

        public void FitAssemblyBounds()
        {
            if (!TryGetAssemblyEnvelopeBounds(out var unionMin, out var unionMax))
                return;
            _userModifiedCamera = true;
            FitToBounds(unionMin, unionMax);
        }

        public void Present(PreviewArtifact artifact, bool showWireframeOverlay = false, bool preserveCamera = false)
        {
            if (artifact == null)
            {
                Clear();
                return;
            }
            artifact.Validate();

            bool wasRackMode = _isRackMode;
            if (wasRackMode)
                ClearStraightRackCore();

            bool sameArtifact = !wasRackMode && ReferenceEquals(_currentArtifact, artifact);
            _currentArtifact = artifact;
            _showWireframeOverlay = showWireframeOverlay;

            if (!sameArtifact || _triangleSegmentOwners == null || _preparedPositions == null)
            {
                PrepareSegmentedMesh(artifact, out _preparedPositions, out _preparedNormals, out _preparedTriangles, out _triangleSegmentOwners, out _triangleOwnerLookup);
                BuildBendLabelDescriptors(artifact);
            }

            RebuildSceneContent();

            if (!sameArtifact && !preserveCamera && _assemblyContextArtifact == null)
            {
                _userModifiedCamera = false;
                _pendingLayoutAutoFit = _container.ActualWidth <= 1.0 || _container.ActualHeight <= 1.0;
                FitToBoundsCore(artifact.BoundsMin, artifact.BoundsMax);
            }
            else
            {
                UpdateOverlayLabels();
            }
        }

        public void PresentStraightRack(
            IReadOnlyList<StraightRackItem> rackItems,
            int? activeRepresentativeSolidIndex,
            bool showWireframeOverlay = false)
        {
            if (rackItems == null || rackItems.Count == 0)
            {
                Clear();
                return;
            }

            var validItems = new List<StraightRackItem>(rackItems.Count);
            for (int i = 0; i < rackItems.Count; i++)
            {
                var it = rackItems[i];
                if (it?.Artifact == null) continue;
                it.Artifact.Validate();
                validItems.Add(it);
            }

            if (validItems.Count == 0)
            {
                Clear();
                return;
            }

            var sigBuilder = new System.Text.StringBuilder(validItems.Count * 32);
            for (int i = 0; i < validItems.Count; i++)
            {
                if (i > 0) sigBuilder.Append('|');
                sigBuilder.Append(validItems[i].RepresentativeSolidIndex.ToString(CultureInfo.InvariantCulture))
                          .Append(':')
                          .Append(validItems[i].Artifact.JobId ?? string.Empty)
                          .Append(':')
                          .Append(validItems[i].HeaderText ?? string.Empty);
            }
            string nextSignature = sigBuilder.ToString();
            bool rackIdentityChanged = !_isRackMode || !string.Equals(_rackSignature, nextSignature, StringComparison.Ordinal);

            _isRackMode = true;
            _rackSignature = nextSignature;
            _showWireframeOverlay = showWireframeOverlay;

            // Compute collision-free +X slot positions centered around X = 0
            int n = validItems.Count;
            var widths = new double[n];
            var localCenterX = new double[n];
            var rawSlotCenterX = new double[n];

            for (int i = 0; i < n; i++)
            {
                var bMin = validItems[i].Artifact.BoundsMin;
                var bMax = validItems[i].Artifact.BoundsMax;
                widths[i] = Math.Max(12.0, bMax.X - bMin.X);
                localCenterX[i] = 0.5 * (bMin.X + bMax.X);
            }

            rawSlotCenterX[0] = 0.0;
            for (int i = 1; i < n; i++)
            {
                double gap = Math.Max(36.0, 0.85 * Math.Max(widths[i - 1], widths[i]));
                rawSlotCenterX[i] = rawSlotCenterX[i - 1] + 0.5 * widths[i - 1] + gap + 0.5 * widths[i];
            }

            double totalMinEdge = rawSlotCenterX[0] - 0.5 * widths[0];
            double totalMaxEdge = rawSlotCenterX[n - 1] + 0.5 * widths[n - 1];
            double rackMidX = n > 1 ? 0.5 * (totalMinEdge + totalMaxEdge) : 0.0;

            _rackSlots.Clear();
            int resolvedActiveSlot = -1;
            double unionMinX = double.PositiveInfinity, unionMinY = double.PositiveInfinity, unionMinZ = double.PositiveInfinity;
            double unionMaxX = double.NegativeInfinity, unionMaxY = double.NegativeInfinity, unionMaxZ = double.NegativeInfinity;

            for (int i = 0; i < n; i++)
            {
                double slotCenter = n > 1 ? (rawSlotCenterX[i] - rackMidX) : localCenterX[0];
                double shiftX = n > 1 ? (slotCenter - localCenterX[i]) : 0.0;
                var art = validItems[i].Artifact;
                int qty = Math.Max(1, validItems[i].Quantity);
                string bomCode = !string.IsNullOrWhiteSpace(validItems[i].BomGroupId)
                    ? validItems[i].BomGroupId.Replace("BOM-", "#")
                    : ("#" + (validItems[i].RepresentativeSolidIndex + 1).ToString(CultureInfo.InvariantCulture));
                string shortTag = qty > 1
                    ? string.Format(CultureInfo.InvariantCulture, "{0} ×{1}", bomCode, qty)
                    : bomCode;

                _rackSlots.Add(new RackSlotRuntime
                {
                    RepresentativeSolidIndex = validItems[i].RepresentativeSolidIndex,
                    HeaderText = !string.IsNullOrWhiteSpace(validItems[i].HeaderText)
                        ? validItems[i].HeaderText
                        : validItems[i].CleanPartName ?? ("Solid #" + (validItems[i].RepresentativeSolidIndex + 1).ToString(CultureInfo.InvariantCulture)),
                    ShortTagText = shortTag,
                    Artifact = art,
                    ShiftX = shiftX,
                    SlotCenterX = slotCenter
                });

                if (activeRepresentativeSolidIndex.HasValue && validItems[i].RepresentativeSolidIndex == activeRepresentativeSolidIndex.Value)
                    resolvedActiveSlot = i;

                unionMinX = Math.Min(unionMinX, art.BoundsMin.X + shiftX);
                unionMaxX = Math.Max(unionMaxX, art.BoundsMax.X + shiftX);
                unionMinY = Math.Min(unionMinY, art.BoundsMin.Y);
                unionMaxY = Math.Max(unionMaxY, art.BoundsMax.Y);
                unionMinZ = Math.Min(unionMinZ, art.BoundsMin.Z);
                unionMaxZ = Math.Max(unionMaxZ, art.BoundsMax.Z);
            }

            double maxSpanZ = Math.Max(60.0, unionMaxZ - Math.Min(0.0, unionMinZ));
            _rackHeaderLeadMm = Math.Max(18.0, Math.Min(65.0, maxSpanZ * 0.045));
            _rackBoundsMin = new PreviewVec3 { X = unionMinX, Y = unionMinY, Z = Math.Min(unionMinZ, -_rackHeaderLeadMm * 1.35) };
            _rackBoundsMax = new PreviewVec3 { X = unionMaxX, Y = unionMaxY, Z = unionMaxZ };
            _activeRackSlotIndex = resolvedActiveSlot;

            if (resolvedActiveSlot >= 0)
            {
                var activeSlot = _rackSlots[resolvedActiveSlot];
                bool sameActiveArtifact = ReferenceEquals(_currentArtifact, activeSlot.Artifact);
                _currentArtifact = activeSlot.Artifact;
                _activeContentOffsetX = activeSlot.ShiftX;
                _activeContentTransform.OffsetX = _activeContentOffsetX;

                if (!sameActiveArtifact || _triangleSegmentOwners == null || _preparedPositions == null)
                {
                    PrepareSegmentedMesh(activeSlot.Artifact, out _preparedPositions, out _preparedNormals, out _preparedTriangles, out _triangleSegmentOwners, out _triangleOwnerLookup);
                    BuildBendLabelDescriptors(activeSlot.Artifact);
                }
                RebuildSceneContent();
            }
            else
            {
                _currentArtifact = null;
                _preparedPositions = null;
                _preparedNormals = null;
                _preparedTriangles = null;
                _triangleSegmentOwners = null;
                _triangleOwnerLookup = null;
                _baseTubeModel = null;
                _feedTubeModel = null;
                _bendTubeModel = null;
                _highlightedFeedTriangleCount = 0;
                _highlightedBendTriangleCount = 0;
                _bendLabels.Clear();
                _feedLabels.Clear();
                _contentGroup.Children.Clear();
                _markerModels.Clear();
                _activeContentOffsetX = 0.0;
                _activeContentTransform.OffsetX = 0.0;
            }

            RebuildRackNeighborsGroup(unionMinX, unionMaxX);

            if (rackIdentityChanged)
            {
                _userModifiedCamera = false;
                _pendingLayoutAutoFit = _container.ActualWidth <= 1.0 || _container.ActualHeight <= 1.0;
                FitToBoundsCore(_rackBoundsMin, _rackBoundsMax);
            }
            else
            {
                UpdateOverlayLabels();
            }
        }

        private void RebuildRackNeighborsGroup(double unionMinX, double unionMaxX)
        {
            _rackGroup.Children.Clear();
            _rackNeighborsModel = null;
            _rackBaselineModel = null;
            _rackTubeOwnerLookup = null;
            _rackNeighborTriangleCount = 0;

            if (!_isRackMode || _rackSlots.Count == 0)
                return;

            var mergedPos = new Point3DCollection();
            var mergedNorm = new Vector3DCollection();
            var mergedTris = new Int32Collection();
            var ownerLookup = new Dictionary<TriKey, int>();

            for (int s = 0; s < _rackSlots.Count; s++)
            {
                if (s == _activeRackSlotIndex)
                    continue;

                var slot = _rackSlots[s];
                var art = slot.Artifact;
                if (art?.Positions == null || art.Normals == null || art.TriangleIndices == null)
                    continue;

                int baseVert = mergedPos.Count;
                int vc = art.Positions.Length / 3;
                double sx = slot.ShiftX;
                for (int v = 0; v < vc; v++)
                {
                    mergedPos.Add(new Point3D(art.Positions[v * 3] + sx, art.Positions[v * 3 + 1], art.Positions[v * 3 + 2]));
                    mergedNorm.Add(new Vector3D(art.Normals[v * 3], art.Normals[v * 3 + 1], art.Normals[v * 3 + 2]));
                }

                int tc = art.TriangleIndices.Length / 3;
                for (int t = 0; t < tc; t++)
                {
                    int i0 = baseVert + art.TriangleIndices[t * 3];
                    int i1 = baseVert + art.TriangleIndices[t * 3 + 1];
                    int i2 = baseVert + art.TriangleIndices[t * 3 + 2];
                    mergedTris.Add(i0);
                    mergedTris.Add(i1);
                    mergedTris.Add(i2);
                    ownerLookup[new TriKey(i0, i1, i2)] = slot.RepresentativeSolidIndex;
                    _rackNeighborTriangleCount++;
                }
            }

            if (mergedTris.Count > 0)
            {
                mergedPos.Freeze();
                mergedNorm.Freeze();
                mergedTris.Freeze();
                var mesh = new MeshGeometry3D
                {
                    Positions = mergedPos,
                    Normals = mergedNorm,
                    TriangleIndices = mergedTris
                };
                var frontMat = new MaterialGroup();
                frontMat.Children.Add(new DiffuseMaterial(new SolidColorBrush(Color.FromRgb(188, 204, 220)))); // #BCCCDC muted slate-steel
                frontMat.Children.Add(new SpecularMaterial(new SolidColorBrush(Color.FromRgb(241, 245, 249)), 36.0));
                var backMat = new DiffuseMaterial(new SolidColorBrush(Color.FromRgb(82, 102, 122))); // #52667A
                _rackNeighborsModel = new GeometryModel3D(mesh, frontMat) { BackMaterial = backMat };
                _rackGroup.Children.Add(_rackNeighborsModel);
                _rackTubeOwnerLookup = ownerLookup;

                if (_showWireframeOverlay)
                {
                    var wireTris = new int[mergedTris.Count];
                    mergedTris.CopyTo(wireTris, 0);
                    var wire = BuildWireframeModel(mergedPos, wireTris, Math.Max(0.08, _sceneScaleMm * 0.00065));
                    if (wire != null)
                        _rackGroup.Children.Add(wire);
                }
            }

            if (_rackSlots.Count >= 2 && unionMaxX > unionMinX)
            {
                double rackSpan = Math.Sqrt((unionMaxX - unionMinX) * (unionMaxX - unionMinX) + (_rackBoundsMax.Z - _rackBoundsMin.Z) * (_rackBoundsMax.Z - _rackBoundsMin.Z));
                _sceneScaleMm = Math.Max(_sceneScaleMm, rackSpan);
                double railRadius = Math.Max(0.45, rackSpan * 0.0010);
                _rackBaselineModel = BuildRodModel(
                    new Point3D(unionMinX - 10.0, 0.0, 0.0),
                    new Point3D(unionMaxX + 10.0, 0.0, 0.0),
                    railRadius,
                    Color.FromRgb(148, 163, 184)); // Z = 0 datum alignment baseline
                _rackGroup.Children.Add(_rackBaselineModel);
            }
        }

        public void SetWireframeOverlay(bool showWireframeOverlay)
        {
            if (_showWireframeOverlay == showWireframeOverlay) return;
            _showWireframeOverlay = showWireframeOverlay;
            if (_currentArtifact != null)
                RebuildSceneContent();
            if (_isRackMode && _rackBoundsMin != null && _rackBoundsMax != null)
                RebuildRackNeighborsGroup(_rackBoundsMin.X, _rackBoundsMax.X);
            if (_currentArtifact != null || _isRackMode)
                UpdateOverlayLabels();
        }

        public void SetHighlightedSegments(int lineSegmentIndex, int arcSegmentIndex) =>
            SetHighlightedSegments(lineSegmentIndex, arcSegmentIndex, null);

        public void SetHighlightedSegments(int lineSegmentIndex, int arcSegmentIndex, string activeFeedLabel)
        {
            int normLine = lineSegmentIndex >= 0 ? lineSegmentIndex : -1;
            int normArc = arcSegmentIndex >= 0 ? arcSegmentIndex : -1;
            string normFeedLabel = string.IsNullOrWhiteSpace(activeFeedLabel) ? null : activeFeedLabel;
            if (_highlightedLineSegmentIndex == normLine &&
                _highlightedArcSegmentIndex == normArc &&
                string.Equals(_activeFeedLabelOverride, normFeedLabel, StringComparison.Ordinal))
                return;

            bool geometryChanged = _highlightedLineSegmentIndex != normLine || _highlightedArcSegmentIndex != normArc;
            _highlightedLineSegmentIndex = normLine;
            _highlightedArcSegmentIndex = normArc;
            _activeFeedLabelOverride = normFeedLabel;

            if (_currentArtifact != null)
            {
                if (geometryChanged)
                    RebuildSceneContent();
                UpdateOverlayLabels();
            }
            else
            {
                _highlightedFeedTriangleCount = 0;
                _highlightedBendTriangleCount = 0;
            }
        }

        public void ClearHighlight() => SetHighlightedSegments(-1, -1, null);

        public void FitToBounds(PreviewVec3 min, PreviewVec3 max)
        {
            if (min == null || max == null) return;
            _pendingLayoutAutoFit = false;
            FitToBoundsCore(min, max);
        }

        private void FitToBoundsCore(PreviewVec3 min, PreviewVec3 max)
        {
            if (min == null || max == null) return;
            double actualW = _container.ActualWidth > 1.0 ? _container.ActualWidth : 0.0;
            double actualH = _container.ActualHeight > 1.0 ? _container.ActualHeight : 0.0;
            _cameraController.FitToBounds(ToPoint(min), ToPoint(max), resetOrientationToIsometric: true, viewportWidth: actualW, viewportHeight: actualH);
            _cameraController.ApplyTo(_camera);
            UpdateOverlayLabels();
        }

        private void OnContainerSizeChanged(object sender, SizeChangedEventArgs e)
        {
            if (_pendingLayoutAutoFit && !_userModifiedCamera &&
                _container.ActualWidth > 1.0 && _container.ActualHeight > 1.0)
            {
                if (_isRackMode && _rackBoundsMin != null && _rackBoundsMax != null)
                {
                    _pendingLayoutAutoFit = false;
                    FitToBoundsCore(_rackBoundsMin, _rackBoundsMax);
                    return;
                }
                if (_assemblyContextArtifact != null && TryGetAssemblyEnvelopeBounds(out var envMin, out var envMax))
                {
                    _pendingLayoutAutoFit = false;
                    FitToBoundsCore(envMin, envMax);
                    return;
                }
                var fitSource = _currentArtifact ?? _assemblyContextArtifact;
                if (fitSource != null)
                {
                    _pendingLayoutAutoFit = false;
                    FitToBoundsCore(fitSource.BoundsMin, fitSource.BoundsMax);
                    return;
                }
            }
            UpdateOverlayLabels();
        }

        public void ZoomToFit()
        {
            _userModifiedCamera = true;
            _pendingLayoutAutoFit = false;
            if (_isRackMode && _rackBoundsMin != null && _rackBoundsMax != null)
            {
                FitToBoundsCore(_rackBoundsMin, _rackBoundsMax);
                return;
            }
            if (_assemblyContextArtifact != null && TryGetAssemblyEnvelopeBounds(out var envMin, out var envMax))
            {
                _cameraController.SetBounds(ToPoint(envMin), ToPoint(envMax));
            }
            _cameraController.ZoomToFit(ViewportWidth, ViewportHeight);
            _cameraController.ApplyTo(_camera);
            UpdateOverlayLabels();
        }

        public void SetStandardView(StandardViewKind view)
        {
            _userModifiedCamera = true;
            _pendingLayoutAutoFit = false;
            _cameraController.SetStandardView(view, ViewportWidth, ViewportHeight);
            _cameraController.ApplyTo(_camera);
            UpdateOverlayLabels();
        }

        public void ResetCamera()
        {
            _cameraController.ApplyTo(_camera);
            UpdateOverlayLabels();
        }

        public void SetOrbitDegrees(double yawDegrees, double pitchDegrees)
        {
            _userModifiedCamera = true;
            _pendingLayoutAutoFit = false;
            _cameraController.SetOrbitDegrees(yawDegrees, pitchDegrees);
            _cameraController.ApplyTo(_camera);
            UpdateOverlayLabels();
        }

        public void TriggerMarkerSelection(string markerId)
        {
            if (markerId == "A" || markerId == "B")
                StartEndSelected?.Invoke(this, markerId);
        }

        public void TriggerSegmentSelection(int segmentIndex)
        {
            if (segmentIndex >= 0)
                SegmentSelected?.Invoke(this, segmentIndex);
        }

        public void TriggerAssemblyTubeSelection(int solidIndex)
        {
            if (solidIndex >= 0)
                AssemblyTubeSelected?.Invoke(this, solidIndex);
        }

        public int ResolveSegmentForTriangleVertices(int v0, int v1, int v2)
        {
            if (_triangleOwnerLookup != null && _triangleOwnerLookup.TryGetValue(new TriKey(v0, v1, v2), out int owner))
                return owner;
            return -1;
        }

        public int ResolveGhostTubeForTriangleVertices(int v0, int v1, int v2)
        {
            if (_ghostTubeOwnerLookup != null && _ghostTubeOwnerLookup.TryGetValue(new TriKey(v0, v1, v2), out int solidIdx))
                return solidIdx;
            return -1;
        }

        public int ResolveRackTubeForTriangleVertices(int v0, int v1, int v2)
        {
            if (_rackTubeOwnerLookup != null && _rackTubeOwnerLookup.TryGetValue(new TriKey(v0, v1, v2), out int solidIdx))
                return solidIdx;
            return -1;
        }

        public bool HandleShortcutKey(Key key, ModifierKeys modifiers)
        {
            if (modifiers == ModifierKeys.None && key == Key.F)
            {
                ZoomToFit();
                return true;
            }

            if (modifiers == ModifierKeys.Control)
            {
                switch (key)
                {
                    case Key.D1:
                    case Key.NumPad1:
                        SetStandardView(StandardViewKind.Front);
                        return true;
                    case Key.D2:
                    case Key.NumPad2:
                        SetStandardView(StandardViewKind.Back);
                        return true;
                    case Key.D3:
                    case Key.NumPad3:
                        SetStandardView(StandardViewKind.Left);
                        return true;
                    case Key.D4:
                    case Key.NumPad4:
                        SetStandardView(StandardViewKind.Right);
                        return true;
                    case Key.D5:
                    case Key.NumPad5:
                        SetStandardView(StandardViewKind.Top);
                        return true;
                    case Key.D6:
                    case Key.NumPad6:
                        SetStandardView(StandardViewKind.Bottom);
                        return true;
                    case Key.D7:
                    case Key.NumPad7:
                        SetStandardView(StandardViewKind.Isometric);
                        return true;
                }
            }

            return false;
        }

        private void RebuildSceneContent()
        {
            _contentGroup.Children.Clear();
            _markerModels.Clear();
            _baseTubeModel = null;
            _feedTubeModel = null;
            _bendTubeModel = null;
            _highlightedFeedTriangleCount = 0;
            _highlightedBendTriangleCount = 0;

            var artifact = _currentArtifact;
            if (artifact == null || _preparedPositions == null || _preparedTriangles == null) return;

            var sharedPositions = _preparedPositions;
            var sharedNormals = _preparedNormals;
            int triCount = _preparedTriangles.Length / 3;
            var baseTris = new Int32Collection(_preparedTriangles.Length);
            Int32Collection feedTris = null;
            Int32Collection bendTris = null;

            bool hasHighlight = _highlightedLineSegmentIndex >= 0 || _highlightedArcSegmentIndex >= 0;
            if (hasHighlight && _triangleSegmentOwners != null && _triangleSegmentOwners.Length == triCount)
            {
                feedTris = new Int32Collection();
                bendTris = new Int32Collection();
                for (int t = 0; t < triCount; t++)
                {
                    int owner = _triangleSegmentOwners[t];
                    int i0 = _preparedTriangles[t * 3];
                    int i1 = _preparedTriangles[t * 3 + 1];
                    int i2 = _preparedTriangles[t * 3 + 2];

                    if (_highlightedLineSegmentIndex >= 0 && owner == _highlightedLineSegmentIndex)
                    {
                        feedTris.Add(i0); feedTris.Add(i1); feedTris.Add(i2);
                        _highlightedFeedTriangleCount++;
                    }
                    else if (_highlightedArcSegmentIndex >= 0 && owner == _highlightedArcSegmentIndex)
                    {
                        bendTris.Add(i0); bendTris.Add(i1); bendTris.Add(i2);
                        _highlightedBendTriangleCount++;
                    }
                    else
                    {
                        baseTris.Add(i0); baseTris.Add(i1); baseTris.Add(i2);
                    }
                }
            }
            else
            {
                baseTris = new Int32Collection(_preparedTriangles);
            }

            // 1a. Base Satin Steel Blue-Silver (#8FB6DC outer + soft white specular, #334E68 inner bore)
            if (baseTris.Count > 0)
            {
                var baseMesh = new MeshGeometry3D
                {
                    Positions = sharedPositions,
                    Normals = sharedNormals,
                    TriangleIndices = baseTris
                };
                var frontSteel = new MaterialGroup();
                frontSteel.Children.Add(new DiffuseMaterial(new SolidColorBrush(Color.FromRgb(143, 182, 220)))); // #8FB6DC
                frontSteel.Children.Add(new SpecularMaterial(new SolidColorBrush(Color.FromRgb(248, 250, 252)), 52.0));
                var backSteel = new DiffuseMaterial(new SolidColorBrush(Color.FromRgb(51, 78, 104))); // #334E68
                _baseTubeModel = new GeometryModel3D(baseMesh, frontSteel) { BackMaterial = backSteel };
                _contentGroup.Children.Add(_baseTubeModel);
            }

            // 1b. Highlighted Straight Feed Y (#0EA5E9 vivid SOLIDWORKS Sky/Cyan-Blue)
            if (feedTris != null && feedTris.Count > 0)
            {
                var feedMesh = new MeshGeometry3D
                {
                    Positions = sharedPositions,
                    Normals = sharedNormals,
                    TriangleIndices = feedTris
                };
                var frontFeed = new MaterialGroup();
                frontFeed.Children.Add(new DiffuseMaterial(new SolidColorBrush(Color.FromRgb(14, 165, 233)))); // #0EA5E9
                frontFeed.Children.Add(new EmissiveMaterial(new SolidColorBrush(Color.FromArgb(64, 14, 165, 233))));
                frontFeed.Children.Add(new SpecularMaterial(new SolidColorBrush(Color.FromRgb(224, 242, 254)), 60.0));
                var backFeed = new DiffuseMaterial(new SolidColorBrush(Color.FromRgb(3, 105, 161))); // #0369A1
                _feedTubeModel = new GeometryModel3D(feedMesh, frontFeed) { BackMaterial = backFeed };
                _contentGroup.Children.Add(_feedTubeModel);
            }

            // 1c. Highlighted Bend Arc B (#F97316 vibrant SOLIDWORKS Orange)
            if (bendTris != null && bendTris.Count > 0)
            {
                var bendMesh = new MeshGeometry3D
                {
                    Positions = sharedPositions,
                    Normals = sharedNormals,
                    TriangleIndices = bendTris
                };
                var frontBend = new MaterialGroup();
                frontBend.Children.Add(new DiffuseMaterial(new SolidColorBrush(Color.FromRgb(249, 115, 22)))); // #F97316
                frontBend.Children.Add(new EmissiveMaterial(new SolidColorBrush(Color.FromArgb(68, 249, 115, 22))));
                frontBend.Children.Add(new SpecularMaterial(new SolidColorBrush(Color.FromRgb(255, 237, 213)), 60.0));
                var backBend = new DiffuseMaterial(new SolidColorBrush(Color.FromRgb(154, 52, 18))); // #9A3412
                _bendTubeModel = new GeometryModel3D(bendMesh, frontBend) { BackMaterial = backBend };
                _contentGroup.Children.Add(_bendTubeModel);
            }

            double dx = artifact.BoundsMax.X - artifact.BoundsMin.X;
            double dy = artifact.BoundsMax.Y - artifact.BoundsMin.Y;
            double dz = artifact.BoundsMax.Z - artifact.BoundsMin.Z;
            double diag = Math.Sqrt(dx * dx + dy * dy + dz * dz);
            _sceneScaleMm = Math.Max(20.0, diag);

            // 2. Optional wireframe overlay
            if (_showWireframeOverlay)
            {
                var wireModel = BuildWireframeModel(sharedPositions, _preparedTriangles, Math.Max(0.08, _sceneScaleMm * 0.00075));
                if (wireModel != null)
                    _contentGroup.Children.Add(wireModel);
            }

            // 3. Centerline polylines (with thickened highlighted Y/B spines)
            if (artifact.Centerline != null && artifact.Centerline.Length > 0)
            {
                var baseLineMesh = new MeshGeometry3D();
                var hiFeedLineMesh = new MeshGeometry3D();
                var hiBendLineMesh = new MeshGeometry3D();
                double baseRadius = Math.Max(0.35, _sceneScaleMm * 0.0020);
                double hiRadius = baseRadius * 1.75;

                for (int s = 0; s < artifact.Centerline.Length; s++)
                {
                    var poly = artifact.Centerline[s];
                    if (poly?.Points == null) continue;
                    bool isHiFeed = _highlightedLineSegmentIndex >= 0 && poly.SegmentIndex == _highlightedLineSegmentIndex;
                    bool isHiBend = _highlightedArcSegmentIndex >= 0 && poly.SegmentIndex == _highlightedArcSegmentIndex;
                    var targetMesh = isHiBend ? hiBendLineMesh : (isHiFeed ? hiFeedLineMesh : baseLineMesh);
                    double rad = (isHiBend || isHiFeed) ? hiRadius : baseRadius;

                    for (int p = 0; p + 5 < poly.Points.Length; p += 3)
                    {
                        var p0 = new Point3D(poly.Points[p], poly.Points[p + 1], poly.Points[p + 2]);
                        var p1 = new Point3D(poly.Points[p + 3], poly.Points[p + 4], poly.Points[p + 5]);
                        AppendRod(targetMesh, p0, p1, rad);
                    }
                }

                if (baseLineMesh.Positions.Count > 0)
                {
                    var mat = EmissiveDiffuse(Color.FromRgb(180, 83, 9)); // #B45309
                    _contentGroup.Children.Add(new GeometryModel3D(baseLineMesh, mat) { BackMaterial = mat });
                }
                if (hiFeedLineMesh.Positions.Count > 0)
                {
                    var mat = EmissiveDiffuse(Color.FromRgb(2, 132, 199)); // #0284C7
                    _contentGroup.Children.Add(new GeometryModel3D(hiFeedLineMesh, mat) { BackMaterial = mat });
                }
                if (hiBendLineMesh.Positions.Count > 0)
                {
                    var mat = EmissiveDiffuse(Color.FromRgb(234, 88, 12)); // #EA580C
                    _contentGroup.Children.Add(new GeometryModel3D(hiBendLineMesh, mat) { BackMaterial = mat });
                }
            }

            // 4. Initial RGB Datum Triad (+R Red, +S Green, +T Blue)
            if (artifact.InitialTriad != null)
            {
                var t = artifact.InitialTriad;
                var o = ToPoint(t.Origin);
                double len = Math.Max(18.0, t.ScaleMm);
                double rad = Math.Max(0.45, len * 0.03);
                _contentGroup.Children.Add(BuildRodModel(o, o + ToVector(t.AxisR) * len, rad, Color.FromRgb(220, 38, 38)));
                _contentGroup.Children.Add(BuildRodModel(o, o + ToVector(t.AxisS) * len, rad, Color.FromRgb(22, 163, 74)));
                _contentGroup.Children.Add(BuildRodModel(o, o + ToVector(t.AxisT) * len, rad, Color.FromRgb(37, 99, 235)));
            }

            // 5. Terminal Markers A (#059669 Emerald) & B (#DB2777 Magenta)
            if (artifact.Markers != null)
            {
                for (int i = 0; i < artifact.Markers.Length; i++)
                {
                    var m = artifact.Markers[i];
                    if (m == null) continue;
                    var pos = ToPoint(m.Position);
                    double markerRadius = m.Selected ? Math.Max(3.4, _sceneScaleMm * 0.0125) : Math.Max(2.3, _sceneScaleMm * 0.0085);
                    var color = m.Id == "A" ? Color.FromRgb(5, 150, 105) : Color.FromRgb(219, 39, 119);
                    var markerMesh = new MeshGeometry3D();
                    AppendOctahedron(markerMesh, pos, markerRadius);
                    var outward = ToVector(m.OutwardTangent);
                    if (outward.Length > 1e-6)
                    {
                        outward.Normalize();
                        AppendRod(markerMesh, pos, pos + outward * (markerRadius * 2.5), markerRadius * 0.22);
                    }
                    var mat = EmissiveDiffuse(color);
                    var markerModel = new GeometryModel3D(markerMesh, mat) { BackMaterial = mat };
                    _contentGroup.Children.Add(markerModel);
                    if (m.Id == "A" || m.Id == "B")
                        _markerModels[markerModel] = m.Id;
                }
            }
        }

        private void BuildBendLabelDescriptors(PreviewArtifact artifact)
        {
            _bendLabels.Clear();
            _feedLabels.Clear();
            if (artifact?.Centerline == null) return;

            bool isStraight = string.Equals(artifact.CoordinateSpace, "Straight", StringComparison.Ordinal);
            int bendNum = 1;
            int feedNum = 1;
            for (int i = 0; i < artifact.Centerline.Length; i++)
            {
                var poly = artifact.Centerline[i];
                if (poly == null || poly.Points == null || poly.Points.Length < 6)
                    continue;

                int ptCount = poly.Points.Length / 3;
                var startPt = new Point3D(poly.Points[0], poly.Points[1], poly.Points[2]);
                var endPt = new Point3D(poly.Points[(ptCount - 1) * 3], poly.Points[(ptCount - 1) * 3 + 1], poly.Points[(ptCount - 1) * 3 + 2]);

                if (poly.Kind == "CenterlineLine")
                {
                    var lineMid = new Point3D(
                        0.5 * (startPt.X + endPt.X),
                        0.5 * (startPt.Y + endPt.Y),
                        0.5 * (startPt.Z + endPt.Z));
                    double lenMm = (endPt - startPt).Length;
                    _feedLabels.Add(new BendLabelDescriptor
                    {
                        SegmentIndex = poly.SegmentIndex,
                        WorldMidpoint = lineMid,
                        LabelText = string.Format(CultureInfo.InvariantCulture, "Y{0} ({1:0.1} mm)", feedNum, lenMm)
                    });
                    feedNum++;
                    continue;
                }

                if (poly.Kind != "CenterlineArc")
                    continue;

                Point3D midPt;
                string text;
                if (isStraight)
                {
                    midPt = new Point3D(
                        0.5 * (startPt.X + endPt.X),
                        0.5 * (startPt.Y + endPt.Y),
                        0.5 * (startPt.Z + endPt.Z));
                    text = "Unbent B" + bendNum.ToString(CultureInfo.InvariantCulture);
                }
                else if (TryResolve3DArc(poly.Points, out _, out _, out _, out _, out var exactMid, out double sweepRad))
                {
                    midPt = exactMid;
                    double angleDeg = sweepRad * 180.0 / Math.PI;
                    text = string.Format(CultureInfo.InvariantCulture, "B{0} ({1:0.0}°)", bendNum, angleDeg);
                }
                else
                {
                    int midIdx = ptCount / 2;
                    midPt = new Point3D(poly.Points[midIdx * 3], poly.Points[midIdx * 3 + 1], poly.Points[midIdx * 3 + 2]);
                    text = "B" + bendNum.ToString(CultureInfo.InvariantCulture);
                }

                _bendLabels.Add(new BendLabelDescriptor
                {
                    SegmentIndex = poly.SegmentIndex,
                    WorldMidpoint = midPt,
                    LabelText = text
                });
                bendNum++;
            }
        }

        private void UpdateOverlayLabels()
        {
            _labelCanvas.Children.Clear();
            _visibleBendLabelCount = 0;
            _visibleFeedLabelCount = 0;
            _visibleRackHeaderCount = 0;
            _activeFeedLabelRenderedText = null;

            double w = ViewportWidth;
            double h = ViewportHeight;

            if (_isRackMode && _rackSlots.Count > 0)
            {
                bool denseRack = _rackSlots.Count >= 5;
                for (int i = 0; i < _rackSlots.Count; i++)
                {
                    var slot = _rackSlots[i];
                    slot.RenderedCanvasTop = double.NaN;
                    var anchor = new Point3D(slot.SlotCenterX, 0.0, -_rackHeaderLeadMm);
                    double depth = Vector3D.DotProduct(anchor - _cameraController.Position, _cameraController.Forward);
                    if (depth <= 0.1)
                        continue;

                    var screenPt = _cameraController.ProjectToScreen(anchor, w, h);
                    if (double.IsNaN(screenPt.X) || double.IsNaN(screenPt.Y))
                        continue;

                    bool isActiveSlot = i == _activeRackSlotIndex;
                    string displayLabel = (denseRack && !isActiveSlot && !string.IsNullOrWhiteSpace(slot.ShortTagText))
                        ? slot.ShortTagText
                        : slot.HeaderText;

                    var rackPill = new Border
                    {
                        Background = isActiveSlot
                            ? new SolidColorBrush(Color.FromRgb(2, 132, 199))     // #0284C7 active BOM header
                            : new SolidColorBrush(Color.FromArgb(238, 255, 255, 255)),
                        BorderBrush = isActiveSlot
                            ? new SolidColorBrush(Color.FromRgb(3, 105, 161))     // #0369A1
                            : new SolidColorBrush(Color.FromRgb(148, 163, 184)),  // #94A3B8
                        BorderThickness = new Thickness(1),
                        CornerRadius = new CornerRadius(3),
                        Padding = denseRack && !isActiveSlot
                            ? new Thickness(4.5, 1.0, 4.5, 1.0)
                            : new Thickness(5.5, 1.5, 5.5, 1.5),
                        MaxWidth = 195.0,
                        ToolTip = slot.HeaderText,
                        IsHitTestVisible = false,
                        Child = new TextBlock
                        {
                            Text = displayLabel,
                            FontSize = 10.0,
                            FontWeight = isActiveSlot ? FontWeights.Bold : FontWeights.SemiBold,
                            TextTrimming = TextTrimming.CharacterEllipsis,
                            Foreground = isActiveSlot
                                ? Brushes.White
                                : new SolidColorBrush(Color.FromRgb(30, 41, 59))
                        }
                    };

                    rackPill.Measure(new Size(195.0, double.PositiveInfinity));
                    double pw = rackPill.DesiredSize.Width > 1.0 ? rackPill.DesiredSize.Width : 64.0;
                    double topY = !denseRack
                        ? (screenPt.Y - 12.0)
                        : (isActiveSlot
                            ? (screenPt.Y + 26.0)
                            : ((i % 2 == 0) ? (screenPt.Y - 12.0) : (screenPt.Y + 6.0)));

                    slot.RenderedCanvasTop = topY;
                    Canvas.SetLeft(rackPill, screenPt.X - pw * 0.5);
                    Canvas.SetTop(rackPill, topY);
                    _labelCanvas.Children.Add(rackPill);
                    _visibleRackHeaderCount++;
                }
            }

            if (!_showBendLabels || _currentArtifact == null)
                return;

            for (int i = 0; i < _bendLabels.Count; i++)
            {
                var desc = _bendLabels[i];
                var worldMid = new Point3D(desc.WorldMidpoint.X + _activeContentOffsetX, desc.WorldMidpoint.Y, desc.WorldMidpoint.Z);
                double depth = Vector3D.DotProduct(worldMid - _cameraController.Position, _cameraController.Forward);
                if (depth <= 0.1)
                    continue;

                var screenPt = _cameraController.ProjectToScreen(worldMid, w, h);
                if (double.IsNaN(screenPt.X) || double.IsNaN(screenPt.Y))
                    continue;

                bool isHighlighted = _highlightedArcSegmentIndex >= 0 && desc.SegmentIndex == _highlightedArcSegmentIndex;
                var pill = new Border
                {
                    Background = isHighlighted
                        ? new SolidColorBrush(Color.FromRgb(234, 88, 12))     // #EA580C
                        : new SolidColorBrush(Color.FromArgb(232, 255, 255, 255)),
                    BorderBrush = isHighlighted
                        ? new SolidColorBrush(Color.FromRgb(154, 52, 18))     // #9A3412
                        : new SolidColorBrush(Color.FromRgb(148, 163, 184)),  // #94A3B8
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(3),
                    Padding = new Thickness(5, 1.5, 5, 1.5),
                    IsHitTestVisible = false,
                    Child = new TextBlock
                    {
                        Text = desc.LabelText,
                        FontSize = 10.5,
                        FontWeight = isHighlighted ? FontWeights.Bold : FontWeights.SemiBold,
                        Foreground = isHighlighted
                            ? Brushes.White
                            : new SolidColorBrush(Color.FromRgb(30, 41, 59)) // #1E293B
                    }
                };

                pill.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                double pw = pill.DesiredSize.Width > 1.0 ? pill.DesiredSize.Width : 54.0;
                Canvas.SetLeft(pill, screenPt.X - pw * 0.5);
                Canvas.SetTop(pill, screenPt.Y - 24.0);
                _labelCanvas.Children.Add(pill);
                _visibleBendLabelCount++;
            }

            // Show floating Straight Feed (Y) pill ONLY for the currently highlighted Y segment (keeps viewport uncluttered)
            if (_highlightedLineSegmentIndex >= 0)
            {
                for (int i = 0; i < _feedLabels.Count; i++)
                {
                    var desc = _feedLabels[i];
                    if (desc.SegmentIndex != _highlightedLineSegmentIndex)
                        continue;

                    var worldMid = new Point3D(desc.WorldMidpoint.X + _activeContentOffsetX, desc.WorldMidpoint.Y, desc.WorldMidpoint.Z);
                    double depth = Vector3D.DotProduct(worldMid - _cameraController.Position, _cameraController.Forward);
                    if (depth <= 0.1)
                        break;

                    var screenPt = _cameraController.ProjectToScreen(worldMid, w, h);
                    if (double.IsNaN(screenPt.X) || double.IsNaN(screenPt.Y))
                        break;

                    string pillText = !string.IsNullOrWhiteSpace(_activeFeedLabelOverride)
                        ? _activeFeedLabelOverride
                        : desc.LabelText;

                    var feedPill = new Border
                    {
                        Background = new SolidColorBrush(Color.FromRgb(2, 132, 199)),     // #0284C7
                        BorderBrush = new SolidColorBrush(Color.FromRgb(3, 105, 161)),    // #0369A1
                        BorderThickness = new Thickness(1),
                        CornerRadius = new CornerRadius(3),
                        Padding = new Thickness(6, 1.5, 6, 1.5),
                        IsHitTestVisible = false,
                        Child = new TextBlock
                        {
                            Text = pillText,
                            FontSize = 10.5,
                            FontWeight = FontWeights.Bold,
                            Foreground = Brushes.White
                        }
                    };

                    feedPill.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                    double pw = feedPill.DesiredSize.Width > 1.0 ? feedPill.DesiredSize.Width : 68.0;
                    Canvas.SetLeft(feedPill, screenPt.X - pw * 0.5);
                    Canvas.SetTop(feedPill, screenPt.Y - 24.0);
                    _labelCanvas.Children.Add(feedPill);
                    _visibleFeedLabelCount++;
                    _activeFeedLabelRenderedText = pillText;
                    break;
                }
            }
        }

        private static void PrepareSegmentedMesh(
            PreviewArtifact artifact,
            out Point3DCollection outPositions,
            out Vector3DCollection outNormals,
            out int[] outTriangles,
            out int[] outOwners,
            out Dictionary<TriKey, int> outOwnerLookup)
        {
            int rawVertCount = artifact.Positions.Length / 3;
            var posList = new List<Point3D>(rawVertCount + 256);
            var normList = new List<Vector3D>(rawVertCount + 256);
            for (int v = 0; v < rawVertCount; v++)
            {
                posList.Add(new Point3D(artifact.Positions[v * 3], artifact.Positions[v * 3 + 1], artifact.Positions[v * 3 + 2]));
                normList.Add(new Vector3D(artifact.Normals[v * 3], artifact.Normals[v * 3 + 1], artifact.Normals[v * 3 + 2]));
            }

            if (artifact.Centerline == null || artifact.Centerline.Length == 0)
            {
                outPositions = new Point3DCollection(posList);
                outNormals = new Vector3DCollection(normList);
                outTriangles = (int[])artifact.TriangleIndices.Clone();
                int tc = outTriangles.Length / 3;
                outOwners = new int[tc];
                for (int t = 0; t < tc; t++) outOwners[t] = -1;
                outOwnerLookup = new Dictionary<TriKey, int>();
                return;
            }

            bool isStraight = string.Equals(artifact.CoordinateSpace, "Straight", StringComparison.Ordinal);
            if (isStraight)
            {
                int segCount = artifact.Centerline.Length;
                var zMin = new double[segCount];
                var zMax = new double[segCount];
                var segIds = new int[segCount];
                var cutPlanes = new List<double>(segCount);

                for (int s = 0; s < segCount; s++)
                {
                    var poly = artifact.Centerline[s];
                    segIds[s] = poly.SegmentIndex;
                    double za = poly.Points[2];
                    double zb = poly.Points[poly.Points.Length - 1];
                    zMin[s] = Math.Min(za, zb);
                    zMax[s] = Math.Max(za, zb);
                    if (s > 0)
                        cutPlanes.Add(zMin[s]);
                }

                cutPlanes.Sort();
                var uniquePlanes = new List<double>(cutPlanes.Count);
                for (int i = 0; i < cutPlanes.Count; i++)
                {
                    if (uniquePlanes.Count == 0 || Math.Abs(cutPlanes[i] - uniquePlanes[uniquePlanes.Count - 1]) > 1e-4)
                        uniquePlanes.Add(cutPlanes[i]);
                }

                // Split welded axial cylinder triangles along exact Z-station interface planes
                var currentTris = new List<int>(artifact.TriangleIndices);
                var splitEdgeCache = new Dictionary<long, int>();

                for (int pIdx = 0; pIdx < uniquePlanes.Count; pIdx++)
                {
                    double zPlane = uniquePlanes[pIdx];
                    splitEdgeCache.Clear();
                    var nextTris = new List<int>(currentTris.Count + 128);

                    for (int t = 0; t + 2 < currentTris.Count; t += 3)
                    {
                        int i0 = currentTris[t], i1 = currentTris[t + 1], i2 = currentTris[t + 2];
                        double z0 = posList[i0].Z, z1 = posList[i1].Z, z2 = posList[i2].Z;
                        double minZ = Math.Min(z0, Math.Min(z1, z2));
                        double maxZ = Math.Max(z0, Math.Max(z1, z2));

                        if (minZ < zPlane - 1e-5 && maxZ > zPlane + 1e-5)
                        {
                            ClipTriangleHalfSpaceZ(i0, i1, i2, zPlane, keepBelowOrEqual: true, posList, normList, splitEdgeCache, nextTris);
                            ClipTriangleHalfSpaceZ(i0, i1, i2, zPlane, keepBelowOrEqual: false, posList, normList, splitEdgeCache, nextTris);
                        }
                        else
                        {
                            nextTris.Add(i0); nextTris.Add(i1); nextTris.Add(i2);
                        }
                    }
                    currentTris = nextTris;
                }

                outPositions = new Point3DCollection(posList);
                outNormals = new Vector3DCollection(normList);
                outTriangles = currentTris.ToArray();
                int triCount = outTriangles.Length / 3;
                outOwners = new int[triCount];

                for (int t = 0; t < triCount; t++)
                {
                    int i0 = outTriangles[t * 3], i1 = outTriangles[t * 3 + 1], i2 = outTriangles[t * 3 + 2];
                    double zc = (posList[i0].Z + posList[i1].Z + posList[i2].Z) / 3.0;
                    int bestOwner = segIds[0];
                    double bestDist = double.PositiveInfinity;
                    for (int s = 0; s < segCount; s++)
                    {
                        double d = zc < zMin[s] ? (zMin[s] - zc) : (zc > zMax[s] ? (zc - zMax[s]) : 0.0);
                        if (d < bestDist)
                        {
                            bestDist = d;
                            bestOwner = segIds[s];
                            if (d == 0.0) break;
                        }
                    }
                    outOwners[t] = bestOwner;
                }
                outOwnerLookup = BuildTriangleOwnerLookup(outTriangles, outOwners);
                return;
            }

            // 3D Source space: prefer exact B-rep topological segment ownership when provided by PreviewMesher
            outPositions = new Point3DCollection(posList);
            outNormals = new Vector3DCollection(normList);
            outTriangles = (int[])artifact.TriangleIndices.Clone();
            int sourceTriCount = outTriangles.Length / 3;
            if (artifact.TriangleSegmentIndices != null && artifact.TriangleSegmentIndices.Length == sourceTriCount)
            {
                outOwners = (int[])artifact.TriangleSegmentIndices.Clone();
                outOwnerLookup = BuildTriangleOwnerLookup(outTriangles, outOwners);
                return;
            }

            outOwners = new int[sourceTriCount];
            for (int t = 0; t < sourceTriCount; t++)
            {
                int i0 = outTriangles[t * 3], i1 = outTriangles[t * 3 + 1], i2 = outTriangles[t * 3 + 2];
                double cx = (posList[i0].X + posList[i1].X + posList[i2].X) / 3.0;
                double cy = (posList[i0].Y + posList[i1].Y + posList[i2].Y) / 3.0;
                double cz = (posList[i0].Z + posList[i1].Z + posList[i2].Z) / 3.0;

                int bestOwner = -1;
                double bestDistSq = double.PositiveInfinity;
                for (int s = 0; s < artifact.Centerline.Length; s++)
                {
                    var poly = artifact.Centerline[s];
                    if (poly?.Points == null || poly.Points.Length < 6) continue;
                    double dSq = poly.Kind == "CenterlineArc"
                        ? MinDistSqToArcOrPolyline(cx, cy, cz, poly.Points)
                        : MinDistSqToPolyline(cx, cy, cz, poly.Points);
                    if (dSq < bestDistSq)
                    {
                        bestDistSq = dSq;
                        bestOwner = poly.SegmentIndex;
                    }
                }
                outOwners[t] = bestOwner;
            }
            outOwnerLookup = BuildTriangleOwnerLookup(outTriangles, outOwners);
        }

        private static Dictionary<TriKey, int> BuildTriangleOwnerLookup(int[] triangles, int[] owners)
        {
            int triCount = owners != null ? owners.Length : 0;
            var map = new Dictionary<TriKey, int>(triCount);
            for (int t = 0; t < triCount; t++)
            {
                int owner = owners[t];
                if (owner < 0) continue;
                map[new TriKey(triangles[t * 3], triangles[t * 3 + 1], triangles[t * 3 + 2])] = owner;
            }
            return map;
        }

        private static void ClipTriangleHalfSpaceZ(
            int i0,
            int i1,
            int i2,
            double zPlane,
            bool keepBelowOrEqual,
            List<Point3D> posList,
            List<Vector3D> normList,
            Dictionary<long, int> splitEdgeCache,
            List<int> outTris)
        {
            int[] input = { i0, i1, i2 };
            int[] poly = new int[4];
            int count = 0;

            bool Inside(int idx)
            {
                double d = posList[idx].Z - zPlane;
                return keepBelowOrEqual ? d <= 1e-9 : d >= -1e-9;
            }

            int prev = input[2];
            bool prevIn = Inside(prev);
            for (int k = 0; k < 3; k++)
            {
                int curr = input[k];
                bool currIn = Inside(curr);
                if (currIn)
                {
                    if (!prevIn)
                        poly[count++] = IntersectEdgeZ(prev, curr, zPlane, posList, normList, splitEdgeCache);
                    poly[count++] = curr;
                }
                else if (prevIn)
                {
                    poly[count++] = IntersectEdgeZ(prev, curr, zPlane, posList, normList, splitEdgeCache);
                }
                prev = curr;
                prevIn = currIn;
            }

            if (count >= 3)
            {
                outTris.Add(poly[0]); outTris.Add(poly[1]); outTris.Add(poly[2]);
                if (count == 4)
                {
                    outTris.Add(poly[0]); outTris.Add(poly[2]); outTris.Add(poly[3]);
                }
            }
        }

        private static int IntersectEdgeZ(
            int a,
            int b,
            double zPlane,
            List<Point3D> posList,
            List<Vector3D> normList,
            Dictionary<long, int> splitEdgeCache)
        {
            int lo = a < b ? a : b;
            int hi = a < b ? b : a;
            long key = ((long)lo << 32) | (uint)hi;
            if (splitEdgeCache.TryGetValue(key, out int existing))
                return existing;

            var pa = posList[lo];
            var pb = posList[hi];
            double dz = pb.Z - pa.Z;
            double t = Math.Abs(dz) > 1e-12 ? (zPlane - pa.Z) / dz : 0.5;
            if (t < 0.0) t = 0.0;
            else if (t > 1.0) t = 1.0;

            var p = new Point3D(
                pa.X + t * (pb.X - pa.X),
                pa.Y + t * (pb.Y - pa.Y),
                zPlane);
            var na = normList[lo];
            var nb = normList[hi];
            var n = na * (1.0 - t) + nb * t;
            if (n.LengthSquared > 1e-12)
                n.Normalize();
            else
                n = na;

            int newIdx = posList.Count;
            posList.Add(p);
            normList.Add(n);
            splitEdgeCache[key] = newIdx;
            return newIdx;
        }

        private static bool TryResolve3DArc(
            double[] pts,
            out Point3D center,
            out double radius,
            out Vector3D axisUnit,
            out Vector3D r0Unit,
            out Point3D exactMidpoint,
            out double sweepRad)
        {
            center = default;
            radius = 0.0;
            axisUnit = default;
            r0Unit = default;
            exactMidpoint = default;
            sweepRad = 0.0;

            if (pts == null || pts.Length < 9)
                return false;

            int ptCount = pts.Length / 3;
            int sampleIdx = ptCount / 2;
            var startPt = new Point3D(pts[0], pts[1], pts[2]);
            var samplePt = new Point3D(pts[sampleIdx * 3], pts[sampleIdx * 3 + 1], pts[sampleIdx * 3 + 2]);
            var endPt = new Point3D(pts[(ptCount - 1) * 3], pts[(ptCount - 1) * 3 + 1], pts[(ptCount - 1) * 3 + 2]);

            var u = samplePt - startPt;
            var v = endPt - startPt;
            var w = Vector3D.CrossProduct(u, v);
            double wLenSq = w.LengthSquared;
            if (wLenSq <= 1e-12)
                return false;

            var offset = Vector3D.CrossProduct(w, u * v.LengthSquared - v * u.LengthSquared) / (2.0 * wLenSq);
            center = startPt + offset;
            var r0 = startPt - center;
            radius = r0.Length;
            if (radius <= 1e-6)
                return false;

            axisUnit = w;
            axisUnit.Normalize();
            r0Unit = r0 / radius;
            var r1Unit = (endPt - center) / radius;

            double cosB = Math.Max(-1.0, Math.Min(1.0, Vector3D.DotProduct(r0Unit, r1Unit)));
            double sinB = Vector3D.DotProduct(axisUnit, Vector3D.CrossProduct(r0Unit, r1Unit));
            sweepRad = Math.Atan2(sinB, cosB);
            if (sweepRad < 0.0)
                sweepRad += 2.0 * Math.PI;

            var qMid = new Quaternion(axisUnit, 0.5 * sweepRad * 180.0 / Math.PI);
            var mMid = Matrix3D.Identity;
            mMid.Rotate(qMid);
            exactMidpoint = center + mMid.Transform(r0);
            return true;
        }

        private static double MinDistSqToArcOrPolyline(double px, double py, double pz, double[] pts)
        {
            if (!TryResolve3DArc(pts, out var center, out double radius, out var axisUnit, out var r0Unit, out _, out double sweepRad))
                return MinDistSqToPolyline(px, py, pz, pts);

            var q = new Point3D(px, py, pz);
            var d = q - center;
            double h = Vector3D.DotProduct(d, axisUnit);
            var p = d - axisUnit * h;
            double pLen = p.Length;
            if (pLen <= 1e-12)
                return radius * radius + h * h;

            var pUnit = p / pLen;
            var v0Unit = Vector3D.CrossProduct(axisUnit, r0Unit);
            double theta = Math.Atan2(Vector3D.DotProduct(pUnit, v0Unit), Vector3D.DotProduct(pUnit, r0Unit));
            if (theta < 0.0)
                theta += 2.0 * Math.PI;

            if (theta <= sweepRad)
            {
                double dr = pLen - radius;
                return dr * dr + h * h;
            }

            int ptCount = pts.Length / 3;
            var startPt = new Point3D(pts[0], pts[1], pts[2]);
            var endPt = new Point3D(pts[(ptCount - 1) * 3], pts[(ptCount - 1) * 3 + 1], pts[(ptCount - 1) * 3 + 2]);
            double d0Sq = (q - startPt).LengthSquared;
            double d1Sq = (q - endPt).LengthSquared;
            return d0Sq < d1Sq ? d0Sq : d1Sq;
        }

        private static double MinDistSqToPolyline(double px, double py, double pz, double[] pts)
        {
            double best = double.PositiveInfinity;
            for (int i = 0; i + 5 < pts.Length; i += 3)
            {
                double ax = pts[i], ay = pts[i + 1], az = pts[i + 2];
                double bx = pts[i + 3], by = pts[i + 4], bz = pts[i + 5];
                double abx = bx - ax, aby = by - ay, abz = bz - az;
                double abLenSq = abx * abx + aby * aby + abz * abz;
                double u = 0.0;
                if (abLenSq > 1e-18)
                {
                    u = ((px - ax) * abx + (py - ay) * aby + (pz - az) * abz) / abLenSq;
                    if (u < 0.0) u = 0.0;
                    else if (u > 1.0) u = 1.0;
                }
                double dx = px - (ax + u * abx);
                double dy = py - (ay + u * aby);
                double dz = pz - (az + u * abz);
                double dSq = dx * dx + dy * dy + dz * dz;
                if (dSq < best) best = dSq;
            }
            return best;
        }

        private double ViewportWidth => _container.ActualWidth > 1.0 ? _container.ActualWidth : 640.0;
        private double ViewportHeight => _container.ActualHeight > 1.0 ? _container.ActualHeight : 480.0;

        private void OnMouseDown(object sender, MouseButtonEventArgs e)
        {
            _container.Focus();
            var pos = e.GetPosition(_container);
            _lastMouse = pos;

            if (e.ChangedButton == MouseButton.Middle)
            {
                if (e.ClickCount >= 2)
                {
                    EndMiddleDrag();
                    ZoomToFit();
                    e.Handled = true;
                    return;
                }

                bool hasHit = TryRaycastForNavigation(pos, out var hitPoint);
                _cameraController.BeginPivot(hasHit ? hitPoint : (Point3D?)null, ViewportWidth, ViewportHeight);
                _middleDragging = true;
                ShowPivotIndicator(_cameraController.ActivePivot);
                _userModifiedCamera = true;
                _pendingLayoutAutoFit = false;
                SyncDragModeAndCursor(Keyboard.Modifiers);
                _container.CaptureMouse();
                e.Handled = true;
                return;
            }

            if (e.ChangedButton == MouseButton.Left && !_middleDragging)
            {
                _leftDownPos = pos;
                _leftButtonTracking = true;
            }
        }

        private void OnMouseMove(object sender, MouseEventArgs e)
        {
            var pos = e.GetPosition(_container);
            double dx = pos.X - _lastMouse.X;
            double dy = pos.Y - _lastMouse.Y;
            _lastMouse = pos;

            if (_middleDragging)
            {
                if (e.MiddleButton != MouseButtonState.Pressed)
                {
                    EndMiddleDrag();
                    return;
                }

                _userModifiedCamera = true;
                _pendingLayoutAutoFit = false;
                SyncDragModeAndCursor(Keyboard.Modifiers);
                switch (_activeDragMode)
                {
                    case ViewportNavigationMode.Orbit:
                        _cameraController.Orbit(dx, dy);
                        break;
                    case ViewportNavigationMode.Pan:
                        _cameraController.PanByPixels(dx, dy, ViewportWidth, ViewportHeight);
                        UpdatePivotIndicatorPosition(_cameraController.ActivePivot);
                        break;
                    case ViewportNavigationMode.Zoom:
                        _cameraController.ZoomContinuous(dy, _cameraController.ActivePivot);
                        UpdatePivotIndicatorPosition(_cameraController.ActivePivot);
                        break;
                    case ViewportNavigationMode.Roll:
                        _cameraController.Roll(dx, dy, pos, ViewportWidth, ViewportHeight);
                        break;
                }

                _cameraController.ApplyTo(_camera);
                UpdateOverlayLabels();
                return;
            }

            if (e.LeftButton == MouseButtonState.Released && e.MiddleButton == MouseButtonState.Released)
            {
                if (TryRaycastForLmb(pos, out var hoverMarker, out var hoverSeg, out var hoverTube) &&
                    (!string.IsNullOrEmpty(hoverMarker) || hoverSeg >= 0 || hoverTube >= 0))
                    _container.Cursor = Cursors.Hand;
                else
                    _container.Cursor = Cursors.Arrow;
            }
        }

        private void OnMouseUp(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton == MouseButton.Middle)
            {
                EndMiddleDrag();
                e.Handled = true;
                return;
            }

            if (e.ChangedButton == MouseButton.Left && _leftButtonTracking)
            {
                _leftButtonTracking = false;
                var pos = e.GetPosition(_container);
                double moveDistSq = (pos.X - _leftDownPos.X) * (pos.X - _leftDownPos.X) +
                                    (pos.Y - _leftDownPos.Y) * (pos.Y - _leftDownPos.Y);
                if (moveDistSq <= 25.0 && TryRaycastForLmb(pos, out var markerId, out var hitSegment, out var hitAssemblyTube))
                {
                    if (!string.IsNullOrEmpty(markerId))
                    {
                        TriggerMarkerSelection(markerId);
                        e.Handled = true;
                    }
                    else if (hitSegment >= 0)
                    {
                        TriggerSegmentSelection(hitSegment);
                        e.Handled = true;
                    }
                    else if (hitAssemblyTube >= 0)
                    {
                        TriggerAssemblyTubeSelection(hitAssemblyTube);
                        e.Handled = true;
                    }
                }
            }
        }

        private void OnMouseLeave(object sender, MouseEventArgs e)
        {
            if (!_container.IsMouseCaptured)
            {
                _leftButtonTracking = false;
                EndMiddleDrag();
            }
        }

        private void OnMouseWheel(object sender, MouseWheelEventArgs e)
        {
            _userModifiedCamera = true;
            _pendingLayoutAutoFit = false;
            var pos = e.GetPosition(_container);
            bool hasHit = TryRaycastForNavigation(pos, out var hitPoint);
            _cameraController.ZoomAtScreenPoint(
                e.Delta,
                pos,
                ViewportWidth,
                ViewportHeight,
                hasHit ? hitPoint : (Point3D?)null);
            _cameraController.ApplyTo(_camera);
            UpdateOverlayLabels();
            e.Handled = true;
        }

        private void OnPreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (_middleDragging)
            {
                _userModifiedCamera = true;
                _pendingLayoutAutoFit = false;
                SyncDragModeAndCursor(Keyboard.Modifiers);
                return;
            }

            if (HandleShortcutKey(e.Key, Keyboard.Modifiers))
                e.Handled = true;
        }

        private void OnPreviewKeyUp(object sender, KeyEventArgs e)
        {
            if (_middleDragging)
            {
                _userModifiedCamera = true;
                _pendingLayoutAutoFit = false;
                SyncDragModeAndCursor(Keyboard.Modifiers);
            }
        }

        private void SyncDragModeAndCursor(ModifierKeys modifiers)
        {
            _activeDragMode = ViewportCameraController.ResolveMiddleDragMode(modifiers);
            _container.Cursor = SolidWorksCursors.ForMode(_activeDragMode);
        }

        private void EndMiddleDrag()
        {
            _middleDragging = false;
            _activeDragMode = ViewportNavigationMode.None;
            _cameraController.ClearExplicitPivot();
            HidePivotIndicator();
            _container.Cursor = Cursors.Arrow;
            if (_container.IsMouseCaptured)
                _container.ReleaseMouseCapture();
        }

        private void ShowPivotIndicator(Point3D pivot)
        {
            _overlayGroup.Children.Clear();
            double r = Math.Max(1.4, Math.Min(_sceneScaleMm * 0.009, _cameraController.Distance * 0.008));
            var mesh = new MeshGeometry3D();
            AppendOctahedron(mesh, new Point3D(0, 0, 0), r);
            var mat = EmissiveDiffuse(Color.FromRgb(236, 72, 153)); // #EC4899
            _pivotTransform = new TranslateTransform3D(pivot.X, pivot.Y, pivot.Z);
            _pivotIndicatorModel = new GeometryModel3D(mesh, mat)
            {
                BackMaterial = mat,
                Transform = _pivotTransform
            };
            _overlayGroup.Children.Add(_pivotIndicatorModel);
        }

        private void UpdatePivotIndicatorPosition(Point3D pivot)
        {
            if (_pivotTransform != null)
            {
                _pivotTransform.OffsetX = pivot.X;
                _pivotTransform.OffsetY = pivot.Y;
                _pivotTransform.OffsetZ = pivot.Z;
            }
        }

        private void HidePivotIndicator()
        {
            _overlayGroup.Children.Clear();
            _pivotIndicatorModel = null;
            _pivotTransform = null;
        }

        private void RebuildGhostContextGroup()
        {
            _ghostGroup.Children.Clear();
            _ghostBomTwinModel = null;
            _ghostSelectableTubesModel = null;
            _ghostSolidCoreRodsModel = null;
            _ghostNonTubeContextModel = null;
            _ghostTubeOwnerLookup = null;
            _ghostBomTwinTriangleCount = 0;
            _ghostSelectableTubeTriangleCount = 0;
            _ghostNonTubeTriangleCount = 0;

            if (!_showGhostContext || _assemblyContextArtifact == null || _contextPositions == null || _contextNormals == null)
                return;

            var tris = _assemblyContextArtifact.TriangleIndices;
            var owners = _assemblyContextArtifact.TriangleSolidIndices;
            int triCount = tris != null ? tris.Length / 3 : 0;
            if (triCount <= 0)
                return;

            var items = _assemblyManifest?.Items;
            int activeIdx = _activeAssemblySolidIndex ?? -999;
            bool isOverviewMode = !_activeAssemblySolidIndex.HasValue;
            string activeBomGroupId = (activeIdx >= 0 && items != null && activeIdx < items.Length && items[activeIdx] != null)
                ? items[activeIdx].BomGroupId
                : null;

            var bomTwinTris = new Int32Collection();
            var selectableTubeTris = new Int32Collection();
            var solidCoreRodTris = new Int32Collection();
            var nonTubeGhostTris = new Int32Collection();
            var tubeLookup = new Dictionary<TriKey, int>();

            for (int t = 0; t < triCount; t++)
            {
                int owner = (owners != null && t < owners.Length) ? owners[t] : -1;
                if (owner >= 0 && owner == activeIdx)
                    continue; // dynamically hide active tube from _ghostGroup so _contentGroup renders crisp with zero z-fighting!

                int i0 = tris[t * 3];
                int i1 = tris[t * 3 + 1];
                int i2 = tris[t * 3 + 2];

                var ownerDto = (owner >= 0 && items != null && owner < items.Length) ? items[owner] : null;
                bool isSelectableTube = ownerDto != null && ownerDto.IsHollowTube;
                if (isSelectableTube)
                {
                    bool isBomTwin = !string.IsNullOrEmpty(activeBomGroupId) &&
                                     string.Equals(ownerDto.BomGroupId, activeBomGroupId, StringComparison.OrdinalIgnoreCase);
                    if (isBomTwin)
                    {
                        bomTwinTris.Add(i0);
                        bomTwinTris.Add(i1);
                        bomTwinTris.Add(i2);
                        _ghostBomTwinTriangleCount++;
                    }
                    else
                    {
                        selectableTubeTris.Add(i0);
                        selectableTubeTris.Add(i1);
                        selectableTubeTris.Add(i2);
                    }
                    tubeLookup[new TriKey(i0, i1, i2)] = owner;
                    _ghostSelectableTubeTriangleCount++;
                }
                else if (ownerDto != null && ownerDto.IsSolidCoreOrigin)
                {
                    solidCoreRodTris.Add(i0);
                    solidCoreRodTris.Add(i1);
                    solidCoreRodTris.Add(i2);
                    tubeLookup[new TriKey(i0, i1, i2)] = owner;
                    _ghostNonTubeTriangleCount++;
                }
                else
                {
                    nonTubeGhostTris.Add(i0);
                    nonTubeGhostTris.Add(i1);
                    nonTubeGhostTris.Add(i2);
                    _ghostNonTubeTriangleCount++;
                }
            }

            if (bomTwinTris.Count > 0)
            {
                var twinMesh = new MeshGeometry3D
                {
                    Positions = _contextPositions,
                    Normals = _contextNormals,
                    TriangleIndices = bomTwinTris
                };
                var twinMat = new MaterialGroup();
                twinMat.Children.Add(new DiffuseMaterial(new SolidColorBrush(Color.FromArgb(205, 56, 189, 248)))); // #38BDF8 Cobalt-Sky twin glow
                twinMat.Children.Add(new EmissiveMaterial(new SolidColorBrush(Color.FromArgb(62, 2, 132, 199))));
                twinMat.Children.Add(new SpecularMaterial(new SolidColorBrush(Color.FromRgb(224, 242, 254)), 44.0));
                _ghostBomTwinModel = new GeometryModel3D(twinMesh, twinMat) { BackMaterial = null };
                _ghostGroup.Children.Add(_ghostBomTwinModel);
            }

            if (selectableTubeTris.Count > 0)
            {
                var tubeMesh = new MeshGeometry3D
                {
                    Positions = _contextPositions,
                    Normals = _contextNormals,
                    TriangleIndices = selectableTubeTris
                };
                var mat = new MaterialGroup();
                if (isOverviewMode)
                {
                    mat.Children.Add(new DiffuseMaterial(new SolidColorBrush(Color.FromArgb(228, 120, 166, 216))));
                    mat.Children.Add(new SpecularMaterial(new SolidColorBrush(Color.FromRgb(241, 245, 249)), 42.0));
                }
                else
                {
                    mat.Children.Add(new DiffuseMaterial(new SolidColorBrush(Color.FromArgb(88, 86, 142, 204))));
                    mat.Children.Add(new EmissiveMaterial(new SolidColorBrush(Color.FromArgb(22, 44, 106, 178))));
                }
                // BackMaterial = null cuts MILCore DX9 translucent overdraw in half and improves interior visibility
                _ghostSelectableTubesModel = new GeometryModel3D(tubeMesh, mat) { BackMaterial = null };
                _ghostGroup.Children.Add(_ghostSelectableTubesModel);
            }

            if (solidCoreRodTris.Count > 0)
            {
                var rodMesh = new MeshGeometry3D
                {
                    Positions = _contextPositions,
                    Normals = _contextNormals,
                    TriangleIndices = solidCoreRodTris
                };
                var rodMat = new MaterialGroup();
                byte rodAlpha = isOverviewMode ? (byte)205 : (byte)112;
                rodMat.Children.Add(new DiffuseMaterial(new SolidColorBrush(Color.FromArgb(rodAlpha, 118, 148, 182))));
                rodMat.Children.Add(new EmissiveMaterial(new SolidColorBrush(Color.FromArgb(24, 71, 85, 105))));
                _ghostSolidCoreRodsModel = new GeometryModel3D(rodMesh, rodMat) { BackMaterial = null };
                _ghostGroup.Children.Add(_ghostSolidCoreRodsModel);
            }

            if (tubeLookup.Count > 0)
                _ghostTubeOwnerLookup = tubeLookup;

            if (nonTubeGhostTris.Count > 0)
            {
                var ghostMesh = new MeshGeometry3D
                {
                    Positions = _contextPositions,
                    Normals = _contextNormals,
                    TriangleIndices = nonTubeGhostTris
                };
                var mat = new MaterialGroup();
                mat.Children.Add(new DiffuseMaterial(new SolidColorBrush(Color.FromArgb(56, 148, 163, 184))));
                mat.Children.Add(new EmissiveMaterial(new SolidColorBrush(Color.FromArgb(14, 100, 116, 139))));
                _ghostNonTubeContextModel = new GeometryModel3D(ghostMesh, mat) { BackMaterial = null };
                _ghostGroup.Children.Add(_ghostNonTubeContextModel);
            }
        }

        public bool TestLmbRaycast(Point viewportPos, out string markerId, out int segmentIndex, out int assemblySolidIndex) =>
            TryRaycastForLmb(viewportPos, out markerId, out segmentIndex, out assemblySolidIndex);

        private bool TryRaycastForLmb(Point viewportPos, out string markerId, out int segmentIndex, out int assemblySolidIndex)
        {
            markerId = null;
            segmentIndex = -1;
            assemblySolidIndex = -1;

            if (_viewport.ActualWidth <= 0.0 || _viewport.ActualHeight <= 0.0)
                return false;

            string bestMarker = null;
            double bestMarkerDist = double.PositiveInfinity;

            int bestSegment = -1;
            double bestActiveTubeDist = double.PositiveInfinity;
            bool hitActiveTube = false;

            int bestGhostTube = -1;
            double bestGhostTubeDist = double.PositiveInfinity;

            VisualTreeHelper.HitTest(
                _viewport,
                null,
                result =>
                {
                    if (result is RayMeshGeometry3DHitTestResult rayHit && rayHit.ModelHit != null)
                    {
                        var model = rayHit.ModelHit;
                        // LMB passes 100% through _ghostNonTubeContextModel, _pivotIndicatorModel & _rackBaselineModel!
                        if (ReferenceEquals(model, _ghostNonTubeContextModel) ||
                            ReferenceEquals(model, _pivotIndicatorModel) ||
                            ReferenceEquals(model, _rackBaselineModel))
                            return HitTestResultBehavior.Continue;

                        double dist = rayHit.DistanceToRayOrigin;
                        if (_markerModels.TryGetValue(model, out var hitMarker))
                        {
                            if (dist < bestMarkerDist)
                            {
                                bestMarkerDist = dist;
                                bestMarker = hitMarker;
                            }
                        }
                        else if (ReferenceEquals(model, _feedTubeModel))
                        {
                            if (dist < bestActiveTubeDist)
                            {
                                bestActiveTubeDist = dist;
                                bestSegment = _highlightedLineSegmentIndex;
                                hitActiveTube = true;
                            }
                        }
                        else if (ReferenceEquals(model, _bendTubeModel))
                        {
                            if (dist < bestActiveTubeDist)
                            {
                                bestActiveTubeDist = dist;
                                bestSegment = _highlightedArcSegmentIndex;
                                hitActiveTube = true;
                            }
                        }
                        else if (ReferenceEquals(model, _baseTubeModel))
                        {
                            if (dist < bestActiveTubeDist)
                            {
                                bestActiveTubeDist = dist;
                                bestSegment = ResolveSegmentForTriangleVertices(rayHit.VertexIndex1, rayHit.VertexIndex2, rayHit.VertexIndex3);
                                hitActiveTube = true;
                            }
                        }
                        else if (ReferenceEquals(model, _ghostSelectableTubesModel) ||
                                 ReferenceEquals(model, _ghostBomTwinModel) ||
                                 ReferenceEquals(model, _ghostSolidCoreRodsModel))
                        {
                            if (dist < bestGhostTubeDist)
                            {
                                int sIdx = ResolveGhostTubeForTriangleVertices(rayHit.VertexIndex1, rayHit.VertexIndex2, rayHit.VertexIndex3);
                                if (sIdx >= 0)
                                {
                                    bestGhostTubeDist = dist;
                                    bestGhostTube = sIdx;
                                }
                            }
                        }
                        else if (ReferenceEquals(model, _rackNeighborsModel))
                        {
                            if (dist < bestGhostTubeDist)
                            {
                                int sIdx = ResolveRackTubeForTriangleVertices(rayHit.VertexIndex1, rayHit.VertexIndex2, rayHit.VertexIndex3);
                                if (sIdx >= 0)
                                {
                                    bestGhostTubeDist = dist;
                                    bestGhostTube = sIdx;
                                }
                            }
                        }
                    }
                    return HitTestResultBehavior.Continue;
                },
                new PointHitTestParameters(viewportPos));

            // Strict Priority Order: (1) Active tube Markers A/B -> (2) Active tube Feed Y / Bend B -> (3) Other selectable hollow tubes
            if (!string.IsNullOrEmpty(bestMarker))
            {
                markerId = bestMarker;
                return true;
            }
            if (hitActiveTube && bestSegment >= 0)
            {
                segmentIndex = bestSegment;
                return true;
            }
            if (bestGhostTube >= 0)
            {
                assemblySolidIndex = bestGhostTube;
                return true;
            }
            return false;
        }

        private bool TryRaycastForNavigation(Point viewportPos, out Point3D closestHit)
        {
            Point3D bestPrimaryPoint = default;
            double bestPrimaryDist = double.PositiveInfinity;
            bool foundPrimary = false;

            Point3D bestGhostPoint = default;
            double bestGhostDist = double.PositiveInfinity;
            bool foundGhost = false;

            if (_viewport.ActualWidth <= 0.0 || _viewport.ActualHeight <= 0.0)
            {
                closestHit = default;
                return false;
            }

            VisualTreeHelper.HitTest(
                _viewport,
                null,
                result =>
                {
                    if (result is RayMeshGeometry3DHitTestResult rayHit &&
                        rayHit.ModelHit != null &&
                        !ReferenceEquals(rayHit.ModelHit, _pivotIndicatorModel))
                    {
                        if (ReferenceEquals(rayHit.ModelHit, _ghostNonTubeContextModel))
                        {
                            if (rayHit.DistanceToRayOrigin < bestGhostDist)
                            {
                                bestGhostDist = rayHit.DistanceToRayOrigin;
                                bestGhostPoint = rayHit.PointHit;
                                foundGhost = true;
                            }
                        }
                        else
                        {
                            if (rayHit.DistanceToRayOrigin < bestPrimaryDist)
                            {
                                bestPrimaryDist = rayHit.DistanceToRayOrigin;
                                bestPrimaryPoint = rayHit.PointHit;
                                foundPrimary = true;
                            }
                        }
                    }
                    return HitTestResultBehavior.Continue;
                },
                new PointHitTestParameters(viewportPos));

            if (foundPrimary)
            {
                closestHit = bestPrimaryPoint;
                return true;
            }
            closestHit = bestGhostPoint;
            return foundGhost;
        }

        private static GeometryModel3D BuildWireframeModel(Point3DCollection pos, int[] tris, double halfWidth)
        {
            int maxTriangles = Math.Min(tris.Length / 3, 24000);
            if (maxTriangles <= 0) return null;
            var mesh = new MeshGeometry3D();
            var seen = new HashSet<long>();
            for (int t = 0; t < maxTriangles; t++)
            {
                int i0 = tris[t * 3];
                int i1 = tris[t * 3 + 1];
                int i2 = tris[t * 3 + 2];
                AddUniqueEdge(mesh, seen, pos, i0, i1, halfWidth);
                AddUniqueEdge(mesh, seen, pos, i1, i2, halfWidth);
                AddUniqueEdge(mesh, seen, pos, i2, i0, halfWidth);
            }
            if (mesh.Positions.Count == 0) return null;
            var mat = EmissiveDiffuse(Color.FromRgb(30, 58, 95)); // crisp dark-slate wireframe on light steel
            return new GeometryModel3D(mesh, mat) { BackMaterial = mat };
        }

        private static void AddUniqueEdge(MeshGeometry3D mesh, HashSet<long> seen, Point3DCollection pos, int a, int b, double radius)
        {
            int lo = a < b ? a : b;
            int hi = a < b ? b : a;
            long key = ((long)lo << 32) | (uint)hi;
            if (!seen.Add(key)) return;
            AppendRod(mesh, pos[lo], pos[hi], radius);
        }

        private static GeometryModel3D BuildRodModel(Point3D p0, Point3D p1, double radius, Color color)
        {
            var mesh = new MeshGeometry3D();
            AppendRod(mesh, p0, p1, radius);
            var mat = EmissiveDiffuse(color);
            return new GeometryModel3D(mesh, mat) { BackMaterial = mat };
        }

        private static Material EmissiveDiffuse(Color color)
        {
            var group = new MaterialGroup();
            var brush = new SolidColorBrush(color);
            group.Children.Add(new DiffuseMaterial(brush));
            group.Children.Add(new EmissiveMaterial(new SolidColorBrush(Color.FromArgb(140, color.R, color.G, color.B))));
            return group;
        }

        private static void AppendRod(MeshGeometry3D mesh, Point3D p0, Point3D p1, double radius)
        {
            var axis = p1 - p0;
            if (axis.LengthSquared <= 1e-12) return;
            var dir = axis;
            dir.Normalize();
            var refVec = Math.Abs(dir.Z) < 0.9 ? new Vector3D(0, 0, 1) : new Vector3D(1, 0, 0);
            var u = Vector3D.CrossProduct(dir, refVec);
            u.Normalize();
            var v = Vector3D.CrossProduct(dir, u);
            v.Normalize();
            u *= radius;
            v *= radius;

            int baseIdx = mesh.Positions.Count;
            mesh.Positions.Add(p0 + u);
            mesh.Positions.Add(p0 + v);
            mesh.Positions.Add(p0 - u);
            mesh.Positions.Add(p0 - v);
            mesh.Positions.Add(p1 + u);
            mesh.Positions.Add(p1 + v);
            mesh.Positions.Add(p1 - u);
            mesh.Positions.Add(p1 - v);

            for (int side = 0; side < 4; side++)
            {
                int next = (side + 1) % 4;
                int a0 = baseIdx + side;
                int b0 = baseIdx + next;
                int a1 = baseIdx + 4 + side;
                int b1 = baseIdx + 4 + next;
                mesh.TriangleIndices.Add(a0); mesh.TriangleIndices.Add(b0); mesh.TriangleIndices.Add(b1);
                mesh.TriangleIndices.Add(a0); mesh.TriangleIndices.Add(b1); mesh.TriangleIndices.Add(a1);
            }
        }

        private static void AppendOctahedron(MeshGeometry3D mesh, Point3D c, double r)
        {
            int b = mesh.Positions.Count;
            mesh.Positions.Add(new Point3D(c.X, c.Y, c.Z + r));
            mesh.Positions.Add(new Point3D(c.X, c.Y, c.Z - r));
            mesh.Positions.Add(new Point3D(c.X + r, c.Y, c.Z));
            mesh.Positions.Add(new Point3D(c.X, c.Y + r, c.Z));
            mesh.Positions.Add(new Point3D(c.X - r, c.Y, c.Z));
            mesh.Positions.Add(new Point3D(c.X, c.Y - r, c.Z));

            int[] tris =
            {
                0, 2, 3,  0, 3, 4,  0, 4, 5,  0, 5, 2,
                1, 3, 2,  1, 4, 3,  1, 5, 4,  1, 2, 5
            };
            for (int i = 0; i < tris.Length; i++)
                mesh.TriangleIndices.Add(b + tris[i]);
        }

        private static Point3D ToPoint(PreviewVec3 v) => new Point3D(v.X, v.Y, v.Z);
        private static Vector3D ToVector(PreviewVec3 v) => new Vector3D(v.X, v.Y, v.Z);
    }
}
