using System;

namespace Tube.Cad
{
    internal static class IntervalTrig
    {
        // Bound stored real circle phases without changing any UV chart or
        // reducing modulo a rounded pi. The base Taylor contract stays intact.
        internal static (BoundInterval Sin, BoundInterval Cos) SinCosPhase(BoundInterval x)
        {
            if (x.AbsMax > 1048576) throw new BoundUnavailable("Circle phase exceeds audited absolute2^20radian guard.");
            if (x.Lo >= -8 && x.Hi <= 8) return SinCos(x);
            int halvings = 0;
            while (x.AbsMax > 1)
            {
                if (++halvings > 21) throw new BoundUnavailable("Circle phase scaling exceeds audited21halving budget.");
                x *= BoundInterval.Exact(0.5);
            }
            var (sine, cosine) = SinCos(x);
            BoundInterval Unit(BoundInterval value) => new BoundInterval(Math.Max(-1, value.Lo), Math.Min(1, value.Hi));
            for (int i = 0; i < halvings; i++)
            {
                // Both expressions use the previous pair. Interval dependency
                // widens the enclosure; it never permits discarding real phases.
                var nextSine = BoundInterval.Exact(2) * sine * cosine;
                var nextCosine = cosine.Square() - sine.Square();
                sine = Unit(nextSine); cosine = Unit(nextCosine);
            }
            return (sine, cosine);
        }
        internal static (BoundInterval Sin, BoundInterval Cos) SinCos(BoundInterval x)
        {
            if (x.Lo < -8 || x.Hi > 8) throw new BoundUnavailable("Trig interval exceeds audited[-8,8]radians; argument reduction unavailable.");
            var square = x.Square(); var sine = x; var cosine = BoundInterval.Exact(1);
            var sinTerm = x; var cosTerm = cosine;
            for (int k = 1; k <= 40; k++)
            {
                sinTerm = -(sinTerm * square) / BoundInterval.Exact((2 * k) * (2 * k + 1));
                cosTerm = -(cosTerm * square) / BoundInterval.Exact((2 * k - 1) * (2 * k));
                sine += sinTerm; cosine += cosTerm;
            }
            // Taylor/Lagrange remainders, including the next zero coefficients:
            // degree82 sine => B^83/83!, degree81 cosine => B^82/82!.
            BoundInterval Remainder(int n)
            {
                var result = BoundInterval.Exact(1); var b = BoundInterval.Exact(x.AbsMax);
                for (int k = 1; k <= n; k++) result = result * b / BoundInterval.Exact(k);
                return new BoundInterval(-result.AbsMax, result.AbsMax);
            }
            BoundInterval Range(BoundInterval value) => new BoundInterval(Math.Max(-1, value.Lo), Math.Min(1, value.Hi));
            return (Range(sine + Remainder(83)), Range(cosine + Remainder(82)));
        }
    }
}
