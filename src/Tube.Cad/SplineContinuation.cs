using System;
using System.Collections.Generic;

namespace Tube.Cad
{
    internal static class SplineContinuation
    {
        // On the natural domain sum|N_i|=1. OCCT nonperiodic continuation uses
        // the first/last polynomial span. Bound its entire exterior interval.
        internal static double AxisFactor(BoundInterval range, double first, double last, int degree, int poles, double[] knots, int[] mults)
        {
            if (range.Lo >= first && range.Hi <= last) return 1;
            if (degree < 1 || degree > 25) throw new BoundUnavailable("Continuation degree outside audited1..25range.");
            var flat = new List<double>();
            if (knots == null)
            {
                if (poles != degree + 1) throw new BoundUnavailable("Invalid Bezier net.");
                for (int i = 0; i <= degree; i++) flat.Add(0);
                for (int i = 0; i <= degree; i++) flat.Add(1);
            }
            else
            {
                if (knots.Length != mults.Length || mults[0] != degree + 1 || mults[mults.Length - 1] != degree + 1) throw new BoundUnavailable("Continuation requires audited clamped end knots.");
                for (int k = 0; k < knots.Length; k++)
                {
                    if (!double.IsFinite(knots[k]) || (k > 0 && knots[k] <= knots[k - 1]) || mults[k] < 1 || mults[k] > degree + 1) throw new BoundUnavailable("Invalid continuation knot vector.");
                    for (int j = 0; j < mults[k]; j++) { if (flat.Count >= 131072) throw new BoundUnavailable("Flat knot vector too large."); flat.Add(knots[k]); }
                }
            }
            if (flat.Count != poles + degree + 1 || !first.Equals(flat[degree]) || !last.Equals(flat[poles])) throw new BoundUnavailable("Natural/flat continuation domains disagree.");
            double factor = 1;
            if (range.Lo < first) factor = Math.Max(factor, SpanFactor(new BoundInterval(range.Lo, Math.Min(range.Hi, first)), degree, degree, flat));
            if (range.Hi > last) factor = Math.Max(factor, SpanFactor(new BoundInterval(Math.Max(range.Lo, last), range.Hi), poles - 1, degree, flat));
            return factor;
        }
        private static double SpanFactor(BoundInterval t, int span, int degree, List<double> knots)
        {
            var n = new BoundInterval[degree + 1]; n[0] = BoundInterval.Exact(1);
            for (int j = 1; j <= degree; j++)
            {
                var saved = BoundInterval.Exact(0);
                for (int r = 0; r < j; r++)
                {
                    var denominator = BoundInterval.Exact(knots[span + r + 1]) - BoundInterval.Exact(knots[span + 1 - j + r]);
                    if (denominator.Lo <= 0) throw new BoundUnavailable("Unresolved continuation basis denominator.");
                    var temp = n[r] / denominator;
                    n[r] = saved + (BoundInterval.Exact(knots[span + r + 1]) - t) * temp;
                    saved = (t - BoundInterval.Exact(knots[span + 1 - j + r])) * temp;
                }
                n[j] = saved;
            }
            var sum = BoundInterval.Exact(0); foreach (var basis in n) sum += BoundInterval.Exact(basis.AbsMax);
            return Math.Max(1, sum.Hi);
        }
        internal static double ErrorUpper(double delta, double minWeight, double maxWeight, double uFactor, double vFactor)
        {
            var one = BoundInterval.Exact(1); var factor = BoundInterval.Exact(uFactor) * BoundInterval.Exact(vFactor);
            // sum B=1, A=sum|B| -> negative basis mass=(A-1)/2.
            var denominator = BoundInterval.Exact(minWeight) - (BoundInterval.Exact(maxWeight) - BoundInterval.Exact(minWeight)) * (factor - one) * BoundInterval.Exact(0.5);
            if (denominator.Lo <= 0) throw new BoundUnavailable("Rational continuation denominator not proven positive.");
            return (BoundInterval.Exact(delta) * BoundInterval.Exact(maxWeight) * factor / denominator).Hi;
        }
    }
}
