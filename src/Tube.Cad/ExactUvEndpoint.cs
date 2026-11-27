using System;
using System.Collections.Generic;
using Macad.Occt;

namespace Tube.Cad
{
    internal static class ExactUvEndpoint
    {
        internal static ExactUv Evaluate(Geom2d_Curve curve, double parameter, int depth = 0)
        {
            if (curve == null || !double.IsFinite(parameter) || depth > 16) throw new BoundUnavailable("Exact UV absent/recursive/nonfinite endpoint.");
            if (curve is Geom2d_TrimmedCurve wrapper)
            {
                if (parameter < wrapper.FirstParameter() || parameter > wrapper.LastParameter()) throw new BoundUnavailable("Exact UV endpoint outside wrapper.");
                using var basis = wrapper.BasisCurve(); return Evaluate(basis, parameter, depth + 1);
            }
            if (curve is Geom2d_Line line)
            {
                var p = line.Position(); return ExactUv.From(p.Location.X, p.Location.Y) + ExactUv.From(p.Direction.X, p.Direction.Y) * ExactRational.From(parameter);
            }
            if (!(curve is Geom2d_BezierCurve || curve is Geom2d_BSplineCurve)) throw new BoundUnavailable("Exact UV endpoint supports line/positive clamped rational spline only.");
            var net = ControlNet.Pcurve(curve);
            return EvaluateControlNet(net, parameter);
        }
        internal static ExactUv Evaluate(ManagedPcurve curve, double parameter, int depth = 0)
        {
            if (curve == null || !double.IsFinite(parameter) || depth > 16 || curve.Kind == ManagedPcurveKind.MaxDepthExceeded)
                throw new BoundUnavailable("Exact UV absent/recursive/nonfinite endpoint.");
            if (curve.Kind == ManagedPcurveKind.Trimmed)
            {
                if (parameter < curve.WrapperFirst || parameter > curve.WrapperLast) throw new BoundUnavailable("Exact UV endpoint outside wrapper.");
                return Evaluate(curve.Basis, parameter, depth + 1);
            }
            if (curve.Kind == ManagedPcurveKind.Line)
            {
                var p = curve.LinePosition;
                return ExactUv.From(p.Location.X, p.Location.Y) + ExactUv.From(p.Direction.X, p.Direction.Y) * ExactRational.From(parameter);
            }
            if (curve.Kind != ManagedPcurveKind.Bezier && curve.Kind != ManagedPcurveKind.BSpline)
                throw new BoundUnavailable("Exact UV endpoint supports line/positive clamped rational spline only.");
            return EvaluateControlNet(curve.RequireControlNet(), parameter);
        }
        private static ExactUv EvaluateControlNet(ControlNet net, double parameter)
        {
            int degree = net.UDegree, count = net.Nu;
            if (degree < 1 || degree > 25 || count > 4096 || parameter < net.U0 || parameter > net.U1)
                throw new BoundUnavailable("Exact UV spline degree/pole/natural-domain guard.");
            for (int i = 0; i < count; i++)
                if (!double.IsFinite(net.Weights[i, 0]) || net.Weights[i, 0] <= 0 || !double.IsFinite(net.Poles[i, 0].X) || !double.IsFinite(net.Poles[i, 0].Y))
                    throw new BoundUnavailable("Exact UV spline finite poles and positive finite weights required on the complete curve.");
            double[] knots = net.CachedUFlatKnots;
            if (knots == null)
            {
                var knotList = new List<double>(count + degree + 1);
                if (net.UKnots == null)
                { for (int i = 0; i <= degree; i++) knotList.Add(0); for (int i = 0; i <= degree; i++) knotList.Add(1); }
                else
                {
                    if (net.UKnots.Length != net.UMults.Length || net.UMults[0] != degree + 1 || net.UMults[net.UMults.Length - 1] != degree + 1)
                        throw new BoundUnavailable("Exact UV endpoint requires clamped knots.");
                    for (int i = 0; i < net.UKnots.Length; i++)
                    {
                        int maximum = i == 0 || i == net.UKnots.Length - 1 ? degree + 1 : degree;
                        if (!double.IsFinite(net.UKnots[i]) || i > 0 && net.UKnots[i] <= net.UKnots[i - 1] || net.UMults[i] < 1 || net.UMults[i] > maximum)
                            throw new BoundUnavailable("Exact UV invalid/discontinuous knot data.");
                        for (int j = 0; j < net.UMults[i]; j++) knotList.Add(net.UKnots[i]);
                    }
                }
                if (knotList.Count != count + degree + 1 || !knotList[degree].Equals(net.U0) || !knotList[count].Equals(net.U1))
                    throw new BoundUnavailable("Exact UV natural/flat knot domains disagree.");
                knots = knotList.ToArray();
            }
            int span = count - 1;
            if (parameter < net.U1)
            { span = degree; while (span < count && !(knots[span] <= parameter && parameter < knots[span + 1])) span++; }
            if (span >= count) throw new BoundUnavailable("Exact UV spline span missing.");
            var values = new ExactUv[degree + 1]; var weights = new ExactRational[degree + 1];
            for (int j = 0; j <= degree; j++)
            {
                int i = span - degree + j; double w = net.Weights[i, 0];
                if (!double.IsFinite(w) || w <= 0) throw new BoundUnavailable("Exact UV spline positive finite weights required.");
                weights[j] = ExactRational.From(w); values[j] = ExactUv.From(net.Poles[i, 0].X, net.Poles[i, 0].Y) * weights[j];
            }
            var t = ExactRational.From(parameter); var one = ExactRational.From(1);
            for (int r = 1; r <= degree; r++) for (int j = degree; j >= r; j--)
            {
                int i = span - degree + j;
                var denominator = ExactRational.From(knots[i + degree - r + 1]) - ExactRational.From(knots[i]);
                if (denominator.CompareTo(default) <= 0) throw new BoundUnavailable("Exact UV nonpositive deBoor denominator.");
                var alpha = (t - ExactRational.From(knots[i])) / denominator;
                values[j] = values[j - 1] * (one - alpha) + values[j] * alpha;
                weights[j] = weights[j - 1] * (one - alpha) + weights[j] * alpha;
            }
            if (weights[degree].CompareTo(default) <= 0) throw new BoundUnavailable("Exact UV nonpositive homogeneous weight.");
            return values[degree] * (one / weights[degree]);
        }
    }
}
