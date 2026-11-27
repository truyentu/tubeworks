using System;
using Macad.Occt;
using Tube.Domain;

namespace Tube.Cad
{
    // Finite binary64 inputs are exact reals. Every nontrivial operation expands
    // by one representable number on each side; never reuse kernel tolerances.
    internal readonly struct BoundInterval
    {
        internal double Lo { get; }
        internal double Hi { get; }
        internal BoundInterval(double lo, double hi)
        { if (!double.IsFinite(lo) || !double.IsFinite(hi) || lo > hi) throw new BoundUnavailable("Nonfinite or inverted interval."); Lo = lo; Hi = hi; }
        internal static BoundInterval Exact(double value) => new BoundInterval(value, value);
        internal static BoundInterval Hull(BoundInterval a, BoundInterval b) => new BoundInterval(Math.Min(a.Lo, b.Lo), Math.Max(a.Hi, b.Hi));
        internal bool Zero => Lo.Equals(0.0) && Hi.Equals(0.0);
        private static BoundInterval Rounded(double lo, double hi) => new BoundInterval(Math.BitDecrement(lo), Math.BitIncrement(hi));
        public static BoundInterval operator +(BoundInterval a, BoundInterval b) => a.Zero ? b : b.Zero ? a : Rounded(a.Lo + b.Lo, a.Hi + b.Hi);
        public static BoundInterval operator -(BoundInterval a) => new BoundInterval(-a.Hi, -a.Lo);
        public static BoundInterval operator -(BoundInterval a, BoundInterval b) => b.Zero ? a : a + -b;
        public static BoundInterval operator *(BoundInterval a, BoundInterval b)
        {
            if (a.Zero || b.Zero) return Exact(0);
            if (a.Lo.Equals(1.0) && a.Hi.Equals(1.0)) return b;
            if (b.Lo.Equals(1.0) && b.Hi.Equals(1.0)) return a;
            double x = a.Lo * b.Lo, y = a.Lo * b.Hi, z = a.Hi * b.Lo, w = a.Hi * b.Hi;
            return Rounded(Math.Min(Math.Min(x, y), Math.Min(z, w)), Math.Max(Math.Max(x, y), Math.Max(z, w)));
        }
        public static BoundInterval operator /(BoundInterval a, BoundInterval b)
        {
            if (b.Lo <= 0 && b.Hi >= 0) throw new BoundUnavailable("Interval division includes zero.");
            return a * Rounded(1 / b.Hi, 1 / b.Lo);
        }
        internal double AbsMax => Math.Max(Math.Abs(Lo), Math.Abs(Hi));
        internal double AbsMin => Lo <= 0 && Hi >= 0 ? 0 : Math.Min(Math.Abs(Lo), Math.Abs(Hi));
        internal BoundInterval Square()
        {
            if (Zero) return Exact(0);
            return new BoundInterval(Math.Max(0, Math.BitDecrement(AbsMin * AbsMin)), Math.BitIncrement(AbsMax * AbsMax));
        }
        internal BoundInterval Sqrt()
        { if (Lo < 0) throw new BoundUnavailable("Negative sqrt interval."); return new BoundInterval(Math.Max(0, Math.BitDecrement(Math.Sqrt(Lo))), Math.BitIncrement(Math.Sqrt(Hi))); }
    }
    internal sealed class BoundUnavailable : Exception { internal BoundUnavailable(string message) : base(message) { } }
    internal readonly struct BoundVector
    {
        internal BoundInterval X { get; }
        internal BoundInterval Y { get; }
        internal BoundInterval Z { get; }
        internal BoundVector(BoundInterval x, BoundInterval y, BoundInterval z) { X = x; Y = y; Z = z; }
        internal static BoundVector From(double x, double y, double z) => new BoundVector(BoundInterval.Exact(x), BoundInterval.Exact(y), BoundInterval.Exact(z));
        internal static BoundVector From(Pnt p) => From(p.X, p.Y, p.Z);
        internal static BoundVector From(Dir d) => From(d.X, d.Y, d.Z);
        internal static BoundVector From(Vec3 v) => From(v.X, v.Y, v.Z);
        public static BoundVector operator +(BoundVector a, BoundVector b) => new BoundVector(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
        public static BoundVector operator -(BoundVector a, BoundVector b) => new BoundVector(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
        public static BoundVector operator *(BoundVector a, BoundInterval b) => new BoundVector(a.X * b, a.Y * b, a.Z * b);
        internal BoundVector Unit(double minimum)
        {
            var length = Norm;
            if (length.Lo <= minimum) throw new BoundUnavailable("Vector normalization has no positive lower norm above its guard.");
            return new BoundVector(X / length, Y / length, Z / length);
        }
        internal BoundInterval Dot(BoundVector b) => X * b.X + Y * b.Y + Z * b.Z;
        internal BoundVector Cross(BoundVector b) => new BoundVector(Y * b.Z - Z * b.Y, Z * b.X - X * b.Z, X * b.Y - Y * b.X);
        internal BoundInterval Norm
        {
            get
            {
                var squared = X.Square() + Y.Square() + Z.Square();
                // Addition may round a zero lower endpoint down to a negative
                // subnormal. A sum of real squares is independently nonnegative.
                return new BoundInterval(Math.Max(0, squared.Lo), squared.Hi).Sqrt();
            }
        }
    }
    internal sealed class BoundPose
    {
        private readonly StationedTransform pose;
        internal BoundPose(StationedTransform value) { pose = value ?? throw new ArgumentNullException(nameof(value)); }
        internal BoundVector Vector(BoundVector p)
        {
            var f = pose.SourceFrame;
            return new BoundVector(p.Dot(BoundVector.From(f.R)), p.Dot(BoundVector.From(f.S)), p.Dot(BoundVector.From(f.T)));
        }
        internal BoundVector Point(BoundVector p) => Vector(p - BoundVector.From(pose.SourceFrame.Origin)) + BoundVector.From(0, 0, pose.StationMm);
    }
    internal readonly struct UvEnclosure
    {
        internal BoundInterval U { get; }
        internal BoundInterval V { get; }
        internal UvEnclosure(BoundInterval u, BoundInterval v) { U = u; V = v; }
        internal static UvEnclosure Hull(UvEnclosure a, UvEnclosure b) => new UvEnclosure(BoundInterval.Hull(a.U, b.U), BoundInterval.Hull(a.V, b.V));
    }
}
