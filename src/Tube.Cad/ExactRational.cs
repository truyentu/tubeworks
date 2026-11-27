using System;
using System.Numerics;

namespace Tube.Cad
{
    // Exact field arithmetic for finite stored coefficients. Default is zero.
    internal readonly struct ExactRational : IEquatable<ExactRational>, IComparable<ExactRational>
    {
        private readonly BigInteger n, d;
        // >= 0 when D == 2^pow2Exp (note: default struct has d == 0 -> D == 1 == 2^0, pow2Exp == 0); -1 when D has an odd prime factor.
        private readonly int pow2Exp;

        private BigInteger D => d.IsZero ? BigInteger.One : d;
        private bool IsDyadic => pow2Exp >= 0;
        internal bool IsZero => n.IsZero;

        private ExactRational(BigInteger reducedN, BigInteger reducedD, int knownPow2Exp)
        {
            if (reducedN.GetBitLength() > 16384 || reducedD.GetBitLength() > 16384)
                throw new BoundUnavailable("Exact rational16384bit work guard.");
            if (reducedN.IsZero)
            {
                n = BigInteger.Zero;
                d = BigInteger.One;
                pow2Exp = 0;
                return;
            }
            n = reducedN;
            d = reducedD;
            pow2Exp = knownPow2Exp;
        }

        private ExactRational(BigInteger numerator, BigInteger denominator)
        {
            if (denominator.IsZero) throw new BoundUnavailable("Exact rational zero denominator.");
            if (numerator.GetBitLength() > 16384 || denominator.GetBitLength() > 16384)
                throw new BoundUnavailable("Exact rational16384bit work guard.");
            if (numerator.IsZero)
            {
                n = BigInteger.Zero;
                d = BigInteger.One;
                pow2Exp = 0;
                return;
            }
            if (denominator.Sign < 0) { numerator = -numerator; denominator = -denominator; }
            if (denominator.IsOne)
            {
                n = numerator;
                d = BigInteger.One;
                pow2Exp = 0;
                return;
            }
            if (denominator.IsPowerOfTwo)
            {
                int exp = (int)denominator.GetBitLength() - 1;
                int tz = CountTrailingZeroBitsUpTo(numerator, exp);
                n = tz > 0 ? (numerator >> tz) : numerator;
                pow2Exp = exp - tz;
                d = pow2Exp == 0 ? BigInteger.One : (tz > 0 ? (BigInteger.One << pow2Exp) : denominator);
                return;
            }
            var divisor = BigInteger.GreatestCommonDivisor(numerator, denominator);
            if (!divisor.IsOne)
            {
                numerator /= divisor;
                denominator /= divisor;
            }
            n = numerator;
            d = denominator;
            pow2Exp = denominator.IsOne ? 0 : (denominator.IsPowerOfTwo ? (int)denominator.GetBitLength() - 1 : -1);
        }

        private static ExactRational FromDyadic(BigInteger numerator, int exp)
        {
            if (exp > 16383)
                throw new BoundUnavailable("Exact rational16384bit work guard.");
            if (numerator.IsZero)
                return default;
            if (exp == 0)
                return new ExactRational(numerator, BigInteger.One, 0);
            int tz = CountTrailingZeroBitsUpTo(numerator, exp);
            BigInteger redN = tz > 0 ? (numerator >> tz) : numerator;
            int redExp = exp - tz;
            BigInteger redD = redExp == 0 ? BigInteger.One : (BigInteger.One << redExp);
            return new ExactRational(redN, redD, redExp);
        }

        private static int CountTrailingZeroBitsUpTo(BigInteger value, int maxBits)
        {
            if (maxBits <= 0 || value.IsEven == false)
                return 0;
            BigInteger mag = BigInteger.Abs(value);
            int count = 0;
            while (count < maxBits && mag.IsEven)
            {
                // Extract low 64 bits via bitwise mask
                ulong low = (ulong)(mag & ulong.MaxValue);
                if (low == 0UL)
                {
                    int step = Math.Min(64, maxBits - count);
                    mag >>= step;
                    count += step;
                }
                else
                {
                    int tz = BitOperations.TrailingZeroCount(low);
                    int step = Math.Min(tz, maxBits - count);
                    mag >>= step;
                    count += step;
                    break;
                }
            }
            return count;
        }

        internal static ExactRational From(double value)
        {
            if (!double.IsFinite(value)) throw new BoundUnavailable("Nonfinite exact rational input.");
            if (value == 0.0) return default;
            long bits = BitConverter.DoubleToInt64Bits(value);
            int exponent = (int)((bits >> 52) & 2047);
            ulong mag = (ulong)(bits & 0x000fffffffffffffL);
            if (exponent != 0) mag |= 1UL << 52;
            int shift = exponent == 0 ? -1074 : exponent - 1075;
            int tz = BitOperations.TrailingZeroCount(mag);
            mag >>= tz;
            shift += tz;
            BigInteger signedMag = bits < 0 ? -(BigInteger)mag : (BigInteger)mag;
            if (shift >= 0)
                return new ExactRational(signedMag << shift, BigInteger.One, 0);
            int denomExp = -shift;
            return new ExactRational(signedMag, BigInteger.One << denomExp, denomExp);
        }

        public static ExactRational operator +(ExactRational a, ExactRational b)
        {
            if (a.n.IsZero) return b;
            if (b.n.IsZero) return a;
            if (a.IsDyadic && b.IsDyadic)
            {
                int ka = a.pow2Exp, kb = b.pow2Exp;
                if (ka == kb)
                    return FromDyadic(a.n + b.n, ka);
                if (ka < kb)
                {
                    int shift = kb - ka;
                    if (a.n.GetBitLength() + shift > 16385)
                        throw new BoundUnavailable("Exact rational16384bit work guard.");
                    return FromDyadic((a.n << shift) + b.n, kb);
                }
                else
                {
                    int shift = ka - kb;
                    if (b.n.GetBitLength() + shift > 16385)
                        throw new BoundUnavailable("Exact rational16384bit work guard.");
                    return FromDyadic(a.n + (b.n << shift), ka);
                }
            }
            var da = a.D;
            var db = b.D;
            if (da.Equals(db))
                return new ExactRational(a.n + b.n, da);
            return new ExactRational(a.n * db + b.n * da, da * db);
        }

        public static ExactRational operator -(ExactRational a) =>
            a.n.IsZero ? default : new ExactRational(-a.n, a.D, a.pow2Exp);

        public static ExactRational operator -(ExactRational a, ExactRational b) => a + (-b);

        public static ExactRational operator *(ExactRational a, ExactRational b)
        {
            if (a.n.IsZero || b.n.IsZero) return default;
            if (a.IsDyadic && b.IsDyadic)
            {
                int sumExp = a.pow2Exp + b.pow2Exp;
                if (sumExp > 16383)
                    throw new BoundUnavailable("Exact rational16384bit work guard.");
                var prod = a.n * b.n;
                if (prod.GetBitLength() > 16384)
                    throw new BoundUnavailable("Exact rational16384bit work guard.");
                return FromDyadic(prod, sumExp);
            }
            return new ExactRational(a.n * b.n, a.D * b.D);
        }

        public static ExactRational operator /(ExactRational a, ExactRational b)
        {
            if (b.n.IsZero) throw new BoundUnavailable("Exact rational zero denominator.");
            if (a.n.IsZero) return default;
            return new ExactRational(a.n * b.D, a.D * b.n);
        }

        public int CompareTo(ExactRational other)
        {
            int sa = n.Sign, sb = other.n.Sign;
            if (sa != sb) return sa.CompareTo(sb);
            if (sa == 0) return 0;
            if (IsDyadic && other.IsDyadic)
            {
                int ka = pow2Exp, kb = other.pow2Exp;
                if (ka == kb) return n.CompareTo(other.n);
                return ka < kb ? (n << (kb - ka)).CompareTo(other.n) : n.CompareTo(other.n << (ka - kb));
            }
            var da = D;
            var db = other.D;
            if (da.Equals(db)) return n.CompareTo(other.n);
            return (n * db).CompareTo(other.n * da);
        }

        public bool Equals(ExactRational other) => n.Equals(other.n) && D.Equals(other.D);
        public override bool Equals(object other) => other is ExactRational r && Equals(r);
        public override int GetHashCode() => HashCode.Combine(n, D);
        public override string ToString() => n.ToString() + "/" + D.ToString();

        internal BoundInterval Enclose()
        {
            if (n.IsZero) return BoundInterval.Exact(0);
            var denom = D;
            var magnitude = BigInteger.Abs(n);
            int sn = Math.Max(0, (int)magnitude.GetBitLength() - 53), sd = Math.Max(0, (int)denom.GetBitLength() - 53);
            double estimate = Math.ScaleB((double)(magnitude >> sn) / (double)(denom >> sd), sn - sd);
            if (!double.IsFinite(estimate)) throw new BoundUnavailable("Exact rational not enclosed by finite binary64.");
            if (n.Sign < 0) estimate = -estimate;
            double lo = estimate, hi = estimate;
            for (int i = 0; i < 16; i++)
            {
                bool below = From(lo).CompareTo(this) <= 0, above = From(hi).CompareTo(this) >= 0;
                if (below && above) return new BoundInterval(lo, hi);
                if (!below) lo = Math.BitDecrement(lo);
                if (!above) hi = Math.BitIncrement(hi);
                if (!double.IsFinite(lo) || !double.IsFinite(hi)) break;
            }
            throw new BoundUnavailable("Exact rational outward conversion work guard.");
        }
    }

    internal readonly struct ExactUv : IEquatable<ExactUv>
    {
        internal readonly ExactRational U, V;
        internal ExactUv(ExactRational u, ExactRational v) { U = u; V = v; }
        internal static ExactUv From(double u, double v) => new ExactUv(ExactRational.From(u), ExactRational.From(v));
        public static ExactUv operator +(ExactUv a, ExactUv b) => new ExactUv(a.U + b.U, a.V + b.V);
        public static ExactUv operator -(ExactUv a, ExactUv b) => new ExactUv(a.U - b.U, a.V - b.V);
        public static ExactUv operator *(ExactUv a, ExactRational t) => new ExactUv(a.U * t, a.V * t);
        internal ExactRational Cross(ExactUv b) => U * b.V - V * b.U;
        public bool Equals(ExactUv b) => U.Equals(b.U) && V.Equals(b.V);
        public override bool Equals(object b) => b is ExactUv p && Equals(p);
        public override int GetHashCode() => HashCode.Combine(U, V);
    }
}
