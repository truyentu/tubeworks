using System;
using System.Collections.Generic;
using System.Linq;

namespace Tube.Domain
{
    public sealed class AngularSpan
    {
        public double StartRad { get; }
        public double SweepRad { get; }
        public AngularSpan(double startRad, double sweepRad)
        {
            NumericalPolicy.RequireFinite(startRad); NumericalPolicy.RequireFinite(sweepRad);
            if (Math.Abs(sweepRad) > 2 * Math.PI + 128 * NumericalPolicy.MachineEpsilon) throw new ArgumentOutOfRangeException(nameof(sweepRad));
            StartRad = AngularCoverage.Normalize(startRad); SweepRad = Math.Max(-2 * Math.PI, Math.Min(2 * Math.PI, sweepRad));
        }
    }
    public sealed class AngularCoverageResult
    {
        public IReadOnlyList<AngularSpan> Components { get; }
        public double GapRad { get; }
        public double OverlapRad { get; }
        internal AngularCoverageResult(IReadOnlyList<AngularSpan> components, double gapRad, double overlapRad)
        { Components = components; GapRad = gapRad; OverlapRad = overlapRad; }
    }
    public static class AngularCoverage
    {
        public const double Tau = 2 * Math.PI;
        public static double Normalize(double angle)
        {
            NumericalPolicy.RequireFinite(angle);
            var result = angle % Tau; return result < 0 ? result + Tau : result;
        }
        public static AngularCoverageResult Analyze(IEnumerable<AngularSpan> spans, double toleranceRad)
        {
            NumericalPolicy.RequireFinite(toleranceRad);
            if (toleranceRad < 0 || toleranceRad >= Math.PI) throw new ArgumentOutOfRangeException(nameof(toleranceRad));
            if (spans == null) throw new ArgumentNullException(nameof(spans));
            var source = spans.ToArray();
            if (source.Any(x => x == null)) throw new ArgumentException("Nonnull angular spans required.");
            var pieces = source.SelectMany(Split).OrderBy(x => x.Item1).ToArray();
            var exact = Merge(pieces, 0);
            var unionLength = exact.Sum(x => x.Item2 - x.Item1);
            var merged = Merge(pieces, toleranceRad);
            var components = new List<AngularSpan>();
            if (merged.Count == 1 && merged[0].Item1 <= toleranceRad && merged[0].Item2 >= Tau - toleranceRad)
                components.Add(new AngularSpan(0, Tau));
            else if (merged.Count > 1 && merged[0].Item1 <= toleranceRad && merged[merged.Count - 1].Item2 >= Tau - toleranceRad)
            {
                var first = merged[0]; var last = merged[merged.Count - 1];
                components.Add(new AngularSpan(last.Item1, Tau - last.Item1 + first.Item2));
                for (int i = 1; i < merged.Count - 1; i++) components.Add(new AngularSpan(merged[i].Item1, merged[i].Item2 - merged[i].Item1));
            }
            else foreach (var interval in merged) components.Add(new AngularSpan(interval.Item1, interval.Item2 - interval.Item1));
            return new AngularCoverageResult(components.AsReadOnly(), Math.Max(0, Tau - unionLength), Math.Max(0, source.Sum(x => Math.Abs(x.SweepRad)) - unionLength));
        }
        public static bool Contains(AngularSpan span, double angleRad, double toleranceRad)
        {
            var positiveStart = span.SweepRad < 0 ? span.StartRad + span.SweepRad : span.StartRad;
            var offset = Normalize(angleRad - positiveStart);
            return offset <= Math.Abs(span.SweepRad) + toleranceRad || Tau - offset <= toleranceRad;
        }
        public static double Distance(double a, double b) { var d = Normalize(a - b); return Math.Min(d, Tau - d); }
        private static IEnumerable<Tuple<double, double>> Split(AngularSpan span)
        {
            var width = Math.Abs(span.SweepRad);
            if (width <= 0) yield break;
            if (width >= Tau) { yield return Tuple.Create(0.0, Tau); yield break; }
            var start = Normalize(span.SweepRad < 0 ? span.StartRad + span.SweepRad : span.StartRad);
            var end = start + width;
            yield return Tuple.Create(start, Math.Min(end, Tau));
            if (end > Tau) yield return Tuple.Create(0.0, end - Tau);
        }
        private static List<Tuple<double, double>> Merge(IEnumerable<Tuple<double, double>> pieces, double tolerance)
        {
            var result = new List<Tuple<double, double>>();
            foreach (var interval in pieces)
            {
                if (result.Count == 0 || interval.Item1 > result[result.Count - 1].Item2 + tolerance) result.Add(interval);
                else
                {
                    var last = result[result.Count - 1];
                    result[result.Count - 1] = Tuple.Create(last.Item1, Math.Max(last.Item2, interval.Item2));
                }
            }
            return result;
        }
    }
}
