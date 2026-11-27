using System;
using System.Collections.Generic;

namespace Tube.Cad
{
    internal sealed class ScalarCurveBound
    {
        internal BoundInterval Range { get; }
        internal double? MinimumWitness { get; }
        internal double? MaximumWitness { get; }
        internal ScalarCurveBound(BoundInterval range, double? minimum = null, double? maximum = null)
        { Range = range; MinimumWitness = minimum; MaximumWitness = maximum; }
    }
    internal static class ScalarCurveBounds
    {
        private static BoundInterval I(double value) => BoundInterval.Exact(value);
        internal static ScalarCurveBound Line(BoundInterval origin, BoundInterval direction, BoundInterval parameter)
        {
            var first = origin + direction * I(parameter.Lo); var last = origin + direction * I(parameter.Hi);
            return new ScalarCurveBound(origin + direction * parameter, Math.Min(first.Hi, last.Hi), Math.Max(first.Lo, last.Lo));
        }
        // Complete interval coverage plus bounded point witnesses. The finite
        // refinement budget only affects tightness, never validity of the hull.
        internal static ScalarCurveBound Conic(BoundInterval origin, BoundInterval cosine, BoundInterval sine, BoundInterval parameter)
        {
            var unit = new BoundInterval(-1, 1); var global = origin + cosine * unit + sine * unit;
            if (parameter.Lo < -8 || parameter.Hi > 8) return new ScalarCurveBound(global);
            double minWitness = double.PositiveInfinity, maxWitness = double.NegativeInfinity;
            BoundInterval Point(double t)
            {
                var trig = IntervalTrig.SinCos(I(t)); var p = origin + cosine * trig.Cos + sine * trig.Sin;
                minWitness = Math.Min(minWitness, p.Hi); maxWitness = Math.Max(maxWitness, p.Lo); return p;
            }
            Point(parameter.Lo); Point(parameter.Hi);
            var pending = new Stack<BoundInterval>(); pending.Push(parameter);
            BoundInterval? hull = null; int evaluations = 0;
            var secondDerivative = I(cosine.AbsMax) + I(sine.AbsMax);
            while (pending.Count != 0)
            {
                var t = pending.Pop(); double center = t.Lo + (t.Hi - t.Lo) * 0.5;
                var p = Point(center); var trig = IntervalTrig.SinCos(I(center));
                var derivative = -cosine * trig.Sin + sine * trig.Cos;
                var dt = t - I(center);
                double remainder = (secondDerivative * dt.Square() * I(0.5)).Hi;
                var enclosure = p + derivative * dt + new BoundInterval(-remainder, remainder);
                enclosure = new BoundInterval(Math.Max(global.Lo, enclosure.Lo), Math.Min(global.Hi, enclosure.Hi));
                bool loose = enclosure.Lo < minWitness - 0.001 || enclosure.Hi > maxWitness + 0.001;
                if (++evaluations < 1023 && loose && center > t.Lo && center < t.Hi)
                { pending.Push(new BoundInterval(center, t.Hi)); pending.Push(new BoundInterval(t.Lo, center)); }
                else hull = hull.HasValue ? BoundInterval.Hull(hull.Value, enclosure) : enclosure;
            }
            return new ScalarCurveBound(hull.Value, minWitness, maxWitness);
        }
    }
}
