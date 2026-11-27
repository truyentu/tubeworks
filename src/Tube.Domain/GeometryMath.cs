using System;

namespace Tube.Domain
{
    public readonly struct Vec3
    {
        public double X { get; }
        public double Y { get; }
        public double Z { get; }
        public Vec3(double x, double y, double z) { NumericalPolicy.RequireFinite(x); NumericalPolicy.RequireFinite(y); NumericalPolicy.RequireFinite(z); X = x; Y = y; Z = z; }
        public static Vec3 Zero => new Vec3(0, 0, 0);
        public static Vec3 XAxis => new Vec3(1, 0, 0);
        public static Vec3 YAxis => new Vec3(0, 1, 0);
        public static Vec3 ZAxis => new Vec3(0, 0, 1);
        public static Vec3 operator +(Vec3 a, Vec3 b) => new Vec3(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
        public static Vec3 operator -(Vec3 a, Vec3 b) => new Vec3(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
        public static Vec3 operator -(Vec3 a) => a * -1;
        public static Vec3 operator *(Vec3 a, double factor) { NumericalPolicy.RequireFinite(factor); return new Vec3(a.X * factor, a.Y * factor, a.Z * factor); }
        public double Dot(Vec3 other) { var value = X * other.X + Y * other.Y + Z * other.Z; NumericalPolicy.RequireFinite(value); return value; }
        public Vec3 Cross(Vec3 other) => new Vec3(Y * other.Z - Z * other.Y, Z * other.X - X * other.Z, X * other.Y - Y * other.X);
        public double Length
        {
            get
            {
                var scale = Math.Max(Math.Abs(X), Math.Max(Math.Abs(Y), Math.Abs(Z)));
                if (scale <= 0) return 0;
                var value = scale * Math.Sqrt((X / scale) * (X / scale) + (Y / scale) * (Y / scale) + (Z / scale) * (Z / scale));
                NumericalPolicy.RequireFinite(value); return value;
            }
        }
        // minimumMagnitude must be expressed in the same units as this vector's components.
        public Vec3 Normalize(double minimumMagnitude)
        {
            NumericalPolicy.RequireFinite(minimumMagnitude);
            if (minimumMagnitude < 0 || Length <= minimumMagnitude) throw new ArgumentException("Cannot normalize a zero or unresolved vector.");
            return this * (1 / Length);
        }
        public static Vec3 Rotate(Vec3 vector, Vec3 axis, double angleRad, NumericalPolicy policy)
        {
            if (policy == null) throw new ArgumentNullException(nameof(policy));
            NumericalPolicy.RequireFinite(angleRad); var k = axis.Normalize(policy.RelativeFloor);
            var cosine = Math.Cos(angleRad); var sine = Math.Sin(angleRad);
            return vector * cosine + k.Cross(vector) * sine + k * (k.Dot(vector) * (1 - cosine));
        }
    }
    public sealed class Frame
    {
        public Vec3 Origin { get; }
        public Vec3 R { get; }
        public Vec3 S { get; }
        public Vec3 T { get; }
        public Frame(Vec3 origin, Vec3 r, Vec3 s, Vec3 t, NumericalPolicy policy)
        {
            if (policy == null) throw new ArgumentNullException(nameof(policy));
            var tolerance = 128 * policy.RelativeFloor;
            if (Math.Abs(r.Length - 1) > tolerance || Math.Abs(s.Length - 1) > tolerance || Math.Abs(t.Length - 1) > tolerance || Math.Abs(r.Dot(s)) > tolerance || Math.Abs(s.Dot(t)) > tolerance || Math.Abs(t.Dot(r)) > tolerance || Math.Abs(r.Cross(s).Dot(t) - 1) > tolerance) throw new ArgumentException("Frame axes must form a right-handed orthonormal basis.");
            Origin = origin; R = r; S = s; T = t;
        }
        public static Frame Initial(Vec3 origin, Vec3 tangent, double angularOffsetRad, NumericalPolicy policy)
        {
            if (policy == null) throw new ArgumentNullException(nameof(policy));
            NumericalPolicy.RequireFinite(angularOffsetRad);
            var t = tangent.Normalize(policy.RelativeFloor);
            var projection = Vec3.ZAxis - t * Vec3.ZAxis.Dot(t);
            if (projection.Length < policy.ReferenceProjectionFloor) projection = Vec3.XAxis - t * Vec3.XAxis.Dot(t);
            var r = projection.Normalize(policy.RelativeFloor); var s = t.Cross(r).Normalize(policy.RelativeFloor);
            var c = Math.Cos(angularOffsetRad); var sin = Math.Sin(angularOffsetRad);
            return new Frame(origin, r * c + s * sin, s * c - r * sin, t, policy);
        }
        public Frame At(Vec3 origin, NumericalPolicy policy) => new Frame(origin, R, S, T, policy);
        public Frame AroundArc(Vec3 center, Vec3 axis, double signedAngleRad, NumericalPolicy policy)
        {
            var k = axis.Normalize(policy.RelativeFloor); var radial = Origin - center;
            GeometryMath.BendLength(radial.Length, signedAngleRad);
            if (Math.Abs(radial.Dot(k)) > policy.RecognizeLinearMm) throw new ArgumentException("Arc start is outside its plane.");
            var radialUnit = radial.Normalize(policy.BaseMm);
            var expectedTangent = k.Cross(radialUnit).Normalize(policy.RelativeFloor) * Math.Sign(signedAngleRad);
            if ((expectedTangent - T).Length > 2 * Math.Sin(policy.RecognizeAngularRad / 2) + 128 * policy.RelativeFloor) throw new ArgumentException("Frame tangent is inconsistent with signed arc traversal.");
            return new Frame(center + Vec3.Rotate(radial, k, signedAngleRad, policy), Vec3.Rotate(R, k, signedAngleRad, policy), Vec3.Rotate(S, k, signedAngleRad, policy), Vec3.Rotate(T, k, signedAngleRad, policy), policy);
        }
    }
    public sealed class StationedTransform
    {
        public Frame SourceFrame { get; }
        public double StationMm { get; }
        public StationedTransform(Frame sourceFrame, double stationMm)
        {
            NumericalPolicy.RequireFinite(stationMm);
            if (stationMm < 0) throw new ArgumentOutOfRangeException(nameof(stationMm));
            SourceFrame = sourceFrame ?? throw new ArgumentNullException(nameof(sourceFrame)); StationMm = stationMm;
        }
        public Vec3 ToStraight(Vec3 source)
        {
            var q = source - SourceFrame.Origin;
            return new Vec3(q.Dot(SourceFrame.R), q.Dot(SourceFrame.S), q.Dot(SourceFrame.T) + StationMm);
        }
        public Vec3 ToSource(Vec3 straight) => SourceFrame.Origin + SourceFrame.R * straight.X + SourceFrame.S * straight.Y + SourceFrame.T * (straight.Z - StationMm);
    }
    public static class GeometryMath
    {
        public static double AdvanceLineStation(double currentStationMm, double lineLengthMm)
        {
            NumericalPolicy.RequireFinite(currentStationMm); NumericalPolicy.RequireFinite(lineLengthMm);
            if (currentStationMm < 0 || lineLengthMm <= 0) throw new ArgumentOutOfRangeException(nameof(lineLengthMm), "Expected nonnegative station and positive line length.");
            var next = currentStationMm + lineLengthMm; NumericalPolicy.RequireFinite(next); return next;
        }
        public static double AdvanceBendStation(double currentStationMm, double radiusMm, double signedAngleRad) => AdvanceLineStation(currentStationMm, BendLength(radiusMm, signedAngleRad));
        public static double BendLength(double radiusMm, double signedAngleRad)
        {
            NumericalPolicy.RequireFinite(radiusMm); NumericalPolicy.RequireFinite(signedAngleRad);
            if (radiusMm <= 0 || Math.Abs(signedAngleRad) <= 64 * NumericalPolicy.MachineEpsilon || Math.Abs(signedAngleRad) >= 2 * Math.PI) throw new ArgumentException("Expected positive CLR and a nonzero arc smaller than a full circle.");
            var result = radiusMm * Math.Abs(signedAngleRad); NumericalPolicy.RequireFinite(result); return result;
        }
    }
}
