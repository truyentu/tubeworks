using System;
using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Windows.Media;
using Tube.Contracts;

namespace Tube.Wpf
{
    public enum AssemblyExplorerFilterMode
    {
        BomUnique = 0,
        AllHollowTubes = 1,
        WarningsOnly = 2,
        NonTubesOnly = 3
    }

    public enum BatchTargetScopeMode
    {
        AllBomHollowTubes = 0,
        BentBomTubesOnly = 1
    }

    public sealed class AssemblyItemViewItem : INotifyPropertyChanged
    {
        private static readonly Brush BentDotBrush = Freeze(new SolidColorBrush(Color.FromRgb(234, 88, 12)));       // #EA580C
        private static readonly Brush StraightDotBrush = Freeze(new SolidColorBrush(Color.FromRgb(2, 132, 199)));   // #0284C7
        private static readonly Brush WarningDotBrush = Freeze(new SolidColorBrush(Color.FromRgb(217, 119, 6)));    // #D97706
        private static readonly Brush NonTubeDotBrush = Freeze(new SolidColorBrush(Color.FromRgb(148, 163, 184)));  // #94A3B8

        private static readonly Brush BomBadgeBgBrush = Freeze(new SolidColorBrush(Color.FromRgb(224, 242, 254)));  // #E0F2FE
        private static readonly Brush BomBadgeFgBrush = Freeze(new SolidColorBrush(Color.FromRgb(3, 105, 161)));    // #0369A1
        private static readonly Brush WarnBadgeBgBrush = Freeze(new SolidColorBrush(Color.FromRgb(254, 243, 199))); // #FEF3C7
        private static readonly Brush WarnBadgeFgBrush = Freeze(new SolidColorBrush(Color.FromRgb(180, 83, 9)));    // #B45309
        private static readonly Brush MutedBadgeBgBrush = Freeze(new SolidColorBrush(Color.FromRgb(241, 245, 249))); // #F1F5F9
        private static readonly Brush MutedBadgeFgBrush = Freeze(new SolidColorBrush(Color.FromRgb(100, 116, 139))); // #64748B
        private static readonly Brush CachedFillBrush = Freeze(new SolidColorBrush(Color.FromRgb(16, 185, 129)));     // #10B981
        private static readonly Brush CachedStrokeBrush = Freeze(new SolidColorBrush(Color.FromRgb(5, 150, 105)));    // #059669
        private static readonly Brush UncachedFillBrush = Brushes.Transparent;
        private static readonly Brush UncachedStrokeBrush = Freeze(new SolidColorBrush(Color.FromRgb(148, 163, 184)));// #94A3B8

        private AssemblySolidItemDto _dto;
        private bool _isSelected;
        private bool _isCachedInSession;

        public event PropertyChangedEventHandler PropertyChanged;

        public AssemblyItemViewItem(AssemblySolidItemDto dto)
        {
            _dto = dto ?? throw new ArgumentNullException(nameof(dto));
        }

        public AssemblySolidItemDto Dto => _dto;
        public int SolidIndex => _dto.SolidIndex;
        public string RawStepName => _dto.RawStepName ?? string.Empty;
        public string AssemblyPath => _dto.AssemblyPath ?? string.Empty;
        public string CleanPartName => !string.IsNullOrWhiteSpace(_dto.CleanPartName)
            ? _dto.CleanPartName
            : "Solid_" + (_dto.SolidIndex + 1).ToString(CultureInfo.InvariantCulture);
        public string InstanceTag => _dto.InstanceTag ?? string.Empty;
        public string Category => _dto.Category ?? "NonTube";
        public bool IsHollowTube => _dto.IsHollowTube;
        public bool IsBentTube => _dto.Category == "BentTube";
        public bool IsStraightTube => _dto.Category == "StraightTube";
        public bool IsWarning => _dto.IsWarning;
        public bool IsNonTube => !IsHollowTube && !IsWarning;
        public bool IsSolidCoreOrigin => _dto.IsSolidCoreOrigin;
        public bool HasAssumedWall => _dto.HasAssumedWall;
        public double? AssumedWallThicknessMm => _dto.AssumedWallThicknessMm;
        public bool CanForceInspectAsTube => !IsHollowTube;

        public string BomGroupId => _dto.BomGroupId ?? string.Empty;
        public int BomQuantity => _dto.BomQuantity;
        public bool IsBomRepresentative => _dto.IsBomRepresentative;
        public double? OuterDiameterMm => _dto.OuterDiameterMm;
        public double? InnerDiameterMm => _dto.InnerDiameterMm;
        public double? WallThicknessMm => _dto.WallThicknessMm;
        public int BendCount => _dto.BendCount;
        public double? DevelopedLengthMm => _dto.DevelopedLengthMm;
        public string Note => _dto.Note ?? string.Empty;

        public bool IsSelected
        {
            get => _isSelected;
            internal set
            {
                if (_isSelected == value) return;
                _isSelected = value;
                OnPropertyChanged();
            }
        }

        public bool IsCachedInSession
        {
            get => _isCachedInSession;
            internal set
            {
                if (_isCachedInSession == value) return;
                _isCachedInSession = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(CacheStatusFillBrush));
                OnPropertyChanged(nameof(CacheStatusStrokeBrush));
                OnPropertyChanged(nameof(CacheStatusTooltip));
            }
        }

        public Brush CacheStatusFillBrush => _isCachedInSession ? CachedFillBrush : UncachedFillBrush;
        public Brush CacheStatusStrokeBrush => _isCachedInSession ? CachedStrokeBrush : UncachedStrokeBrush;
        public string CacheStatusTooltip => _isCachedInSession
            ? "Converted & cached in current session (instant 0 ms view)"
            : ((IsHollowTube || IsSolidCoreOrigin) ? "Not yet converted — click to auto-convert & cache" : "Non-tube mechanical context");

        public string DisplayTitle => !string.IsNullOrEmpty(BomGroupId) && IsBomRepresentative
            ? string.Format(CultureInfo.InvariantCulture, "{0}  •  {1}", BomGroupId, CleanPartName)
            : string.Format(CultureInfo.InvariantCulture, "[#{0}] {1}", _dto.SolidIndex + 1, CleanPartName);

        public string BadgeText
        {
            get
            {
                if (IsHollowTube)
                    return "×" + Math.Max(1, _dto.BomQuantity).ToString(CultureInfo.InvariantCulture);
                if (IsWarning)
                    return "⚠ Warn";
                return "Ghost";
            }
        }

        public Brush DotBrush
        {
            get
            {
                if (IsBentTube) return BentDotBrush;
                if (IsStraightTube) return StraightDotBrush;
                if (IsWarning) return WarningDotBrush;
                return NonTubeDotBrush;
            }
        }

        public Brush BadgeBackground => IsHollowTube ? BomBadgeBgBrush : (IsWarning ? WarnBadgeBgBrush : MutedBadgeBgBrush);
        public Brush BadgeForeground => IsHollowTube ? BomBadgeFgBrush : (IsWarning ? WarnBadgeFgBrush : MutedBadgeFgBrush);

        public string SubtitleText
        {
            get
            {
                if (IsHollowTube)
                {
                    string bends = _dto.BendCount == 0
                        ? "Straight"
                        : _dto.BendCount == 1 ? "1 Bend" : _dto.BendCount.ToString(CultureInfo.InvariantCulture) + " Bends";
                    if (_dto.HasAssumedWall)
                    {
                        double w = _dto.AssumedWallThicknessMm ?? (_dto.WallThicknessMm ?? 0.0);
                        if (w <= 0.0)
                        {
                            return string.Format(
                                CultureInfo.InvariantCulture,
                                "Ø{0:0.##} mm (Solid Rod)  •  {1}  •  L={2:0.0} mm",
                                _dto.OuterDiameterMm ?? 0.0,
                                bends,
                                _dto.DevelopedLengthMm ?? 0.0);
                        }
                        return string.Format(
                            CultureInfo.InvariantCulture,
                            "Ø{0:0.##} × {1:0.##}* mm  •  {2}  •  L={3:0.0} mm",
                            _dto.OuterDiameterMm ?? 0.0,
                            w,
                            bends,
                            _dto.DevelopedLengthMm ?? 0.0);
                    }
                    return string.Format(
                        CultureInfo.InvariantCulture,
                        "Ø{0:0.##} × {1:0.##} mm  •  {2}  •  L={3:0.0} mm",
                        _dto.OuterDiameterMm ?? 0.0,
                        _dto.WallThicknessMm ?? 0.0,
                        bends,
                        _dto.DevelopedLengthMm ?? 0.0);
                }

                if (IsWarning)
                {
                    if (_dto.IsSolidCoreOrigin)
                    {
                        string bends = _dto.BendCount == 0
                            ? "Straight"
                            : _dto.BendCount == 1 ? "1 Bend" : _dto.BendCount.ToString(CultureInfo.InvariantCulture) + " Bends";
                        string lenPart = _dto.DevelopedLengthMm.HasValue
                            ? string.Format(CultureInfo.InvariantCulture, "  •  L={0:0.0} mm", _dto.DevelopedLengthMm.Value)
                            : string.Empty;
                        return string.Format(
                            CultureInfo.InvariantCulture,
                            "Ø{0:0.##} mm  •  {1}{2}  •  ID=0 (Assign t)",
                            _dto.OuterDiameterMm ?? 0.0,
                            bends,
                            lenPart);
                    }

                    string odPart = _dto.OuterDiameterMm.HasValue
                        ? string.Format(CultureInfo.InvariantCulture, "Ø{0:0.##} mm  •  ", _dto.OuterDiameterMm.Value)
                        : string.Empty;
                    if (_dto.Category == "SolidCoreTubeWarning")
                        return odPart + "Solid Core (ID=0, Missing Wall t)";
                    if (_dto.Category == "PartialBoreTubeWarning")
                        return odPart + "Incomplete / Blind Bore";
                    return odPart + "Tube + Attached Feature/Tab";
                }

                return string.Format(CultureInfo.InvariantCulture, "Non-Tube Context  •  {0} faces", _dto.FaceCount);
            }
        }

        public string TooltipText => string.Format(
            CultureInfo.InvariantCulture,
            "Solid #{0} (Entity #{1})\nPart: {2}\nPath: {3}\nCategory: {4}{5}\n{6}",
            _dto.SolidIndex + 1,
            _dto.ManifoldSolidEntityId,
            CleanPartName,
            string.IsNullOrEmpty(AssemblyPath) ? RawStepName : AssemblyPath,
            Category,
            !string.IsNullOrEmpty(BomGroupId) ? string.Format(CultureInfo.InvariantCulture, " ({0}, Qty {1})", BomGroupId, BomQuantity) : string.Empty,
            Note);

        internal void UpdateDto(AssemblySolidItemDto updated)
        {
            _dto = updated ?? throw new ArgumentNullException(nameof(updated));
            OnPropertyChanged(string.Empty);
        }

        private void OnPropertyChanged([CallerMemberName] string propertyName = null) =>
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));

        private static Brush Freeze(SolidColorBrush brush)
        {
            brush.Freeze();
            return brush;
        }
    }
}
