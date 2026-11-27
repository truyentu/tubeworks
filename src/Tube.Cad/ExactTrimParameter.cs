using System;
using System.Numerics;

namespace Tube.Cad
{
    // Exact dyadic arithmetic for correspondence decisions. Never round a
    // coordinate endpoint before testing interval coverage.
    internal readonly struct ExactTrimParameter : IComparable<ExactTrimParameter>, IEquatable<ExactTrimParameter>
    {
        private readonly BigInteger n;
        private readonly int e;
        private ExactTrimParameter(BigInteger value, int exponent)
        {
            if (value.IsZero) { n = BigInteger.Zero; e = 0; return; }
            while (value.IsEven) { value >>= 1; exponent++; }
            n = value; e = exponent;
        }
        internal static ExactTrimParameter From(double value)
        {
            if (!double.IsFinite(value)) throw new BoundUnavailable("Nonfinite affine trim endpoint.");
            long bits = BitConverter.DoubleToInt64Bits(value); int exponent = (int)((bits >> 52) & 2047);
            var number = new BigInteger(bits & 0x000fffffffffffffL);
            if (exponent != 0) number += BigInteger.One << 52;
            return new ExactTrimParameter(bits < 0 ? -number : number, exponent == 0 ? -1074 : exponent - 1075);
        }
        public static ExactTrimParameter operator +(ExactTrimParameter a, ExactTrimParameter b)
        { int exponent = Math.Min(a.e, b.e); return new ExactTrimParameter((a.n << (a.e - exponent)) + (b.n << (b.e - exponent)), exponent); }
        public static ExactTrimParameter operator -(ExactTrimParameter a, ExactTrimParameter b) => a + -b;
        public static ExactTrimParameter operator -(ExactTrimParameter a) => new ExactTrimParameter(-a.n, a.e);
        public static ExactTrimParameter operator *(ExactTrimParameter a, ExactTrimParameter b) => new ExactTrimParameter(a.n * b.n, checked(a.e + b.e));
        internal ExactTrimParameter Signed(int sign) => sign == 1 ? this : sign == -1 ? -this : throw new ArgumentOutOfRangeException(nameof(sign));
        public int CompareTo(ExactTrimParameter b)
        { int exponent = Math.Min(e, b.e); return (n << (e - exponent)).CompareTo(b.n << (b.e - exponent)); }
        public bool Equals(ExactTrimParameter b) => n.Equals(b.n) && e == b.e;
        public override bool Equals(object value) => value is ExactTrimParameter b && Equals(b);
        public override int GetHashCode() => HashCode.Combine(n, e);
        public override string ToString() => n.ToString() + "*2^" + e;
        internal BoundInterval Enclose()
        {
            if (n.IsZero) return BoundInterval.Exact(0);
            var magnitude = BigInteger.Abs(n); int shift = Math.Max(0, checked((int)magnitude.GetBitLength()) - 53);
            var low = magnitude >> shift;
            double lo = Math.ScaleB((double)low, e + shift);
            double hi = Math.ScaleB((double)(shift == 0 ? low : low + 1), e + shift);
            // ScaleB can round at the subnormal boundary. Expand, rather than
            // assuming a cast through a large BigInteger was correctly scaled.
            lo = Math.BitDecrement(lo); hi = Math.BitIncrement(hi);
            return n.Sign > 0 ? new BoundInterval(lo, hi) : new BoundInterval(-hi, -lo);
        }
        internal double ExactDouble()
        {
            int shift = Math.Max(0, checked((int)BigInteger.Abs(n).GetBitLength()) - 53);
            double value = Math.ScaleB((double)(n >> shift), e + shift);
            if (!double.IsFinite(value) || !From(value).Equals(this)) throw new BoundUnavailable("Nonrepresentable shared trim parameter.");
            return value;
        }
    }
}
