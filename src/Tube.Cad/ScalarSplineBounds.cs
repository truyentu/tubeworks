using System;
using System.Collections.Generic;
using Macad.Occt;

namespace Tube.Cad
{
    internal static class ScalarSplineBounds
    {
        private static BoundInterval I(double value) => BoundInterval.Exact(value);
        internal static ScalarCurveBound Project(ControlNet net, BoundInterval range, Func<Pnt, BoundInterval> project, bool refine = true)
        {
            var values = new BoundInterval[net.Nu];
            for (int i = 0; i < values.Length; i++) values[i] = project(net.Poles[i, 0]);
            return ProjectValues(net, range, values, refine);
        }
        // Interval-valued coefficients may be used for a tensor upper enclosure.
        // Its witnesses are coefficient-family bounds, not surface-membership
        // witnesses; the surface caller must discard them.
        internal static ScalarCurveBound ProjectValues(ControlNet net, BoundInterval range, BoundInterval[] values, bool refine = true)
        {
            int degree = net.UDegree, count = net.Nu;
            if (net.Nv != 1 || degree < 1 || degree > 25 || count > 65536 || values.Length != count)
                throw new BoundUnavailable("Audited scalar curve spline degree/control-net guard exceeded.");
            double[] flat = net.CachedUFlatKnots;
            if (flat == null)
            {
                var flatList = new List<double>(count + degree + 1);
                if (net.UKnots == null)
                {
                    if (count != degree + 1) throw new BoundUnavailable("Invalid scalar Bezier net.");
                    for (int i = 0; i <= degree; i++) flatList.Add(0);
                    for (int i = 0; i <= degree; i++) flatList.Add(1);
                }
                else
                {
                    if (net.UKnots.Length != net.UMults.Length || net.UMults[0] != degree + 1 || net.UMults[net.UMults.Length - 1] != degree + 1)
                        throw new BoundUnavailable("Scalar spline refinement requires clamped end knots.");
                    for (int i = 0; i < net.UKnots.Length; i++)
                    {
                        int maximum = i == 0 || i == net.UKnots.Length - 1 ? degree + 1 : degree;
                        if (!double.IsFinite(net.UKnots[i]) || i > 0 && net.UKnots[i] <= net.UKnots[i - 1] || net.UMults[i] < 1 || net.UMults[i] > maximum)
                            throw new BoundUnavailable("Invalid/discontinuous scalar spline knot vector.");
                        for (int j = 0; j < net.UMults[i]; j++)
                        { if (flatList.Count >= 131072) throw new BoundUnavailable("Scalar flat knot complexity exceeded."); flatList.Add(net.UKnots[i]); }
                    }
                }
                if (flatList.Count != count + degree + 1 || !flatList[degree].Equals(net.U0) || !flatList[count].Equals(net.U1))
                    throw new BoundUnavailable("Scalar natural and flattened knot domains disagree.");
                flat = flatList.ToArray();
            }
            double minWeight = double.PositiveInfinity, maxWeight = 0;
            BoundInterval? poleHull = null;
            for (int i = 0; i < count; i++)
            {
                double w = net.Weights[i, 0];
                if (!double.IsFinite(w) || w <= 0) throw new BoundUnavailable("Positive finite scalar spline weights required.");
                minWeight = Math.Min(minWeight, w); maxWeight = Math.Max(maxWeight, w);
                poleHull = poleHull.HasValue ? BoundInterval.Hull(poleHull.Value, values[i]) : values[i];
            }
            double center = poleHull.Value.Lo;
            var fallback = poleHull.Value;
            if (range.Lo < net.U0 || range.Hi > net.U1)
            {
                double factor = SplineContinuation.AxisFactor(range, net.U0, net.U1, degree, count, net.UKnots, net.UMults);
                double upper = SplineContinuation.ErrorUpper((fallback - I(center)).AbsMax, minWeight, maxWeight, factor, 1);
                fallback = I(center) + new BoundInterval(-upper, upper);
            }
            bool singleSpan = count == degree + 1 && (net.UKnots == null || net.UKnots.Length == 2);
            BoundInterval RestrictedBezier(BoundInterval t)
            {
                var denominator = I(net.U1) - I(net.U0);
                var a = (I(t.Lo) - I(net.U0)) / denominator; var b = (I(t.Hi) - I(net.U0)) / denominator;
                a = new BoundInterval(Math.Max(0, a.Lo), Math.Min(1, a.Hi));
                b = new BoundInterval(Math.Max(0, b.Lo), Math.Min(1, b.Hi));
                BoundInterval? local = null;
                // The j-th restricted homogeneous control coefficient is the
                // blossom with degree-j copies of a and j copies of b. This
                // interval de Casteljau construction avoids global-t dependency
                // and never rounds a native reparameterized control net.
                for (int j = 0; j <= degree; j++)
                {
                    var numerator = new BoundInterval[count]; var weights = new BoundInterval[count];
                    for (int i = 0; i < count; i++)
                    { weights[i] = I(net.Weights[i, 0]); numerator[i] = (values[i] - I(center)) * weights[i]; }
                    for (int step = 0; step < degree; step++)
                    {
                        var parameter = step < degree - j ? a : b; var complement = I(1) - parameter;
                        for (int i = 0; i < degree - step; i++)
                        {
                            numerator[i] = numerator[i] * complement + numerator[i + 1] * parameter;
                            weights[i] = weights[i] * complement + weights[i + 1] * parameter;
                        }
                    }
                    // Natural-domain blossoms are convex combinations of the
                    // original positive weights, independently of rounding.
                    var w = new BoundInterval(Math.Max(minWeight, weights[0].Lo), Math.Min(maxWeight, weights[0].Hi));
                    var value = I(center) + numerator[0] / w;
                    local = local.HasValue ? BoundInterval.Hull(local.Value, value) : value;
                }
                return local.Value;
            }
            BoundInterval? Evaluate(BoundInterval t, int span, bool natural)
            {
                try
                {
                    if (natural && singleSpan) return RestrictedBezier(t);
                    // Cox-de Boor span basis, identical indexing to the audited
                    // continuation basis. No native Value()/conversion rounding.
                    var basis = new BoundInterval[degree + 1]; basis[0] = I(1);
                    for (int j = 1; j <= degree; j++)
                    {
                        var saved = I(0);
                        for (int r = 0; r < j; r++)
                        {
                            var denominator = I(flat[span + r + 1]) - I(flat[span + 1 - j + r]);
                            if (denominator.Lo <= 0) throw new BoundUnavailable("Unresolved scalar spline basis denominator.");
                            var temp = basis[r] / denominator;
                            basis[r] = saved + (I(flat[span + r + 1]) - t) * temp;
                            saved = (t - I(flat[span + 1 - j + r])) * temp;
                        }
                        basis[j] = saved;
                    }
                    // Partition of unity permits any scalar center. A center
                    // from this active span avoids coupling every interval basis
                    // to the displacement from distant, inactive control poles.
                    double localCenter = values[span - degree].Lo;
                    var numerator = I(0); var den = I(0);
                    for (int j = 0; j <= degree; j++)
                    {
                        int index = span - degree + j;
                        var b = natural ? new BoundInterval(Math.Max(0, basis[j].Lo), Math.Min(1, basis[j].Hi)) : basis[j];
                        var w = b * I(net.Weights[index, 0]);
                        numerator += (values[index] - I(localCenter)) * w; den += w;
                    }
                    if (natural) den = new BoundInterval(Math.Max(minWeight, den.Lo), Math.Min(maxWeight, den.Hi));
                    if (den.Lo <= 0) return null;
                    return I(localCenter) + numerator / den;
                }
                catch (BoundUnavailable) { return null; }
            }
            var pending = new Stack<(BoundInterval t, int span, bool natural)>();
            if (range.Lo < net.U0) pending.Push((new BoundInterval(range.Lo, Math.Min(range.Hi, net.U0)), degree, false));
            for (int span = degree; span < count; span++) if (flat[span] < flat[span + 1])
            {
                double lo = Math.Max(range.Lo, flat[span]), hi = Math.Min(range.Hi, flat[span + 1]);
                if (lo <= hi) pending.Push((new BoundInterval(lo, hi), span, true));
            }
            if (range.Hi > net.U1) pending.Push((new BoundInterval(Math.Max(range.Lo, net.U1), range.Hi), count - 1, false));
            if (pending.Count == 0 || pending.Count > 4096) throw new BoundUnavailable("Scalar spline span coverage/complexity unresolved.");
            double minWitness = double.PositiveInfinity, maxWitness = double.NegativeInfinity;
            void Witness(double t, int span, bool natural)
            {
                var point = Evaluate(I(t), span, natural);
                if (point.HasValue) { minWitness = Math.Min(minWitness, point.Value.Hi); maxWitness = Math.Max(maxWitness, point.Value.Lo); }
            }
            BoundInterval? hull = null; int evaluations = 0;
            while (pending.Count > 0)
            {
                var node = pending.Pop(); var t = node.t;
                double middle = t.Lo + (t.Hi - t.Lo) * 0.5;
                Witness(t.Lo, node.span, node.natural); Witness(middle, node.span, node.natural); Witness(t.Hi, node.span, node.natural);
                var enclosing = Evaluate(t, node.span, node.natural);
                var value = enclosing.HasValue ? new BoundInterval(Math.Max(fallback.Lo, enclosing.Value.Lo), Math.Min(fallback.Hi, enclosing.Value.Hi)) : fallback;
                bool loose = value.Lo < minWitness - 0.001 || value.Hi > maxWitness + 0.001;
                if (++evaluations < 8191 && refine && loose && middle > t.Lo && middle < t.Hi)
                { pending.Push((new BoundInterval(middle, t.Hi), node.span, node.natural)); pending.Push((new BoundInterval(t.Lo, middle), node.span, node.natural)); }
                else hull = hull.HasValue ? BoundInterval.Hull(hull.Value, value) : value;
            }
            return new ScalarCurveBound(hull.Value, double.IsFinite(minWitness) ? minWitness : (double?)null, double.IsFinite(maxWitness) ? maxWitness : (double?)null);
        }
    }
}
