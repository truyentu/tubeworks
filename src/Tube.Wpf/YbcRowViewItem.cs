using System;
using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Windows.Media;
using Tube.Contracts;

namespace Tube.Wpf
{
    public enum YbcHighlightScope
    {
        None = 0,
        StepBoth = 1,
        FeedOnly = 2,
        BendOnly = 3
    }

    public sealed class YbcRowViewItem : INotifyPropertyChanged
    {
        private static readonly Brush BendDotBrush = Freeze(new SolidColorBrush(Color.FromRgb(234, 88, 12)));     // #EA580C
        private static readonly Brush StraightDotBrush = Freeze(new SolidColorBrush(Color.FromRgb(2, 132, 199))); // #0284C7
        private static readonly Brush ActiveBendTextBrush = Freeze(new SolidColorBrush(Color.FromRgb(194, 65, 12))); // #C2410C
        private static readonly Brush ActiveRotTextBrush = Freeze(new SolidColorBrush(Color.FromRgb(109, 40, 217))); // #6D28D9
        private static readonly Brush MutedZeroBrush = Freeze(new SolidColorBrush(Color.FromRgb(100, 116, 139)));    // #64748B

        private static readonly Brush ActiveFeedBgBrush = Freeze(new SolidColorBrush(Color.FromRgb(224, 242, 254)));   // #E0F2FE
        private static readonly Brush ActiveFeedBorderBrush = Freeze(new SolidColorBrush(Color.FromRgb(2, 132, 199))); // #0284C7
        private static readonly Brush ActiveBendBgBrush = Freeze(new SolidColorBrush(Color.FromRgb(255, 237, 213)));   // #FFEDD5
        private static readonly Brush ActiveBendBorderBrush = Freeze(new SolidColorBrush(Color.FromRgb(234, 88, 12))); // #EA580C

        private readonly YbcRowDto _dto;
        private YbcHighlightScope _activeHighlightScope = YbcHighlightScope.None;

        public event PropertyChangedEventHandler PropertyChanged;

        public YbcRowViewItem(YbcRowDto dto)
        {
            _dto = dto ?? throw new ArgumentNullException(nameof(dto));
        }

        public int StepNumber => _dto.StepNumber;
        public string StepLabel => !string.IsNullOrWhiteSpace(_dto.StepLabel)
            ? _dto.StepLabel
            : (_dto.IsTerminalStraight ? _dto.StepNumber.ToString(CultureInfo.InvariantCulture) + " (End)" : "Bend " + _dto.StepNumber.ToString(CultureInfo.InvariantCulture));
        public bool IsTerminalStraight => _dto.IsTerminalStraight;
        public double Y => _dto.Y;
        public double B => _dto.B;
        public double C => _dto.C;
        public double Larc => _dto.Larc;
        public double ClrMm => _dto.ClrMm;
        public double StartStationMm => _dto.StartStationMm;
        public double EndStationMm => _dto.EndStationMm;
        public double FeedStartStationMm => _dto.StartStationMm;
        public double FeedEndStationMm => _dto.IsTerminalStraight
            ? _dto.EndStationMm
            : Math.Min(_dto.EndStationMm, _dto.StartStationMm + Math.Max(0.0, _dto.Y));
        public double BendStartStationMm => FeedEndStationMm;
        public double BendEndStationMm => _dto.EndStationMm;
        public int LineSegmentPositionIndex => _dto.LineSegmentPositionIndex;
        public int ArcSegmentPositionIndex => _dto.ArcSegmentPositionIndex;
        public string Notes => _dto.Notes ?? string.Empty;

        public string YText => FormatFixed(_dto.Y, 2);
        public string BText => FormatFixed(_dto.B, 2) + "°";
        public string CText => FormatFixed(_dto.C, 2) + "°";
        public string LarcText => _dto.Larc > 1e-6 ? FormatFixed(_dto.Larc, 2) : "—";
        public string ClrText => _dto.ClrMm > 1e-6 ? FormatFixed(_dto.ClrMm, 2) : "—";
        public string StationRangeText => FormatFixed(_dto.StartStationMm, 1) + " → " + FormatFixed(_dto.EndStationMm, 1);

        public Brush StepDotBrush => _dto.IsTerminalStraight ? StraightDotBrush : BendDotBrush;
        public Brush BForegroundBrush => _dto.B > 1e-6 ? ActiveBendTextBrush : MutedZeroBrush;
        public Brush CForegroundBrush => Math.Abs(_dto.C) > 5e-3 ? ActiveRotTextBrush : MutedZeroBrush;

        public YbcHighlightScope ActiveHighlightScope
        {
            get => _activeHighlightScope;
            internal set
            {
                if (_activeHighlightScope == value) return;
                _activeHighlightScope = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(IsFeedHighlightActive));
                OnPropertyChanged(nameof(IsBendHighlightActive));
                OnPropertyChanged(nameof(FeedCellBackground));
                OnPropertyChanged(nameof(FeedCellBorderBrush));
                OnPropertyChanged(nameof(BendCellBackground));
                OnPropertyChanged(nameof(BendCellBorderBrush));
            }
        }

        public bool IsFeedHighlightActive =>
            _dto.LineSegmentPositionIndex >= 0 &&
            (_activeHighlightScope == YbcHighlightScope.FeedOnly || _activeHighlightScope == YbcHighlightScope.StepBoth);

        public bool IsBendHighlightActive =>
            !_dto.IsTerminalStraight &&
            _dto.ArcSegmentPositionIndex >= 0 &&
            (_activeHighlightScope == YbcHighlightScope.BendOnly || _activeHighlightScope == YbcHighlightScope.StepBoth);

        public Brush FeedCellBackground => IsFeedHighlightActive ? ActiveFeedBgBrush : Brushes.Transparent;
        public Brush FeedCellBorderBrush => IsFeedHighlightActive ? ActiveFeedBorderBrush : Brushes.Transparent;
        public Brush BendCellBackground => IsBendHighlightActive ? ActiveBendBgBrush : Brushes.Transparent;
        public Brush BendCellBorderBrush => IsBendHighlightActive ? ActiveBendBorderBrush : Brushes.Transparent;

        public YbcRowDto ToDto() => _dto;

        private void OnPropertyChanged([CallerMemberName] string propertyName = null) =>
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));

        private static string FormatFixed(double value, int decimals)
        {
            if (double.IsNaN(value) || double.IsInfinity(value))
                return "—";
            double rounded = Math.Round(value, decimals, MidpointRounding.AwayFromZero);
            if (Math.Abs(rounded) < 1e-12)
                rounded = 0.0;
            return rounded.ToString("F" + decimals.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);
        }

        private static Brush Freeze(SolidColorBrush b)
        {
            b.Freeze();
            return b;
        }
    }
}
