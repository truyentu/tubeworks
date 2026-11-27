using System;
using System.Numerics;
using Macad.Occt;

namespace Tube.Cad
{
    internal static class ExactPlanarProjection
    {
        // Generated planar pcurves are not automatically exact projections.
        // Audit line/conic coefficients with dyadic integers, without a tolerance.
        private readonly struct Dyadic
        {
            private readonly BigInteger n;
            private readonly int e;
            private Dyadic(BigInteger number, int exponent) { n = number; e = exponent; }
            internal static Dyadic From(double value)
            {
                if (!double.IsFinite(value)) throw new BoundUnavailable("Nonfinite projection coefficient.");
                long bits = BitConverter.DoubleToInt64Bits(value); int exponent = (int)((bits >> 52) & 2047);
                var number = new BigInteger(bits & 0x000fffffffffffffL);
                if (exponent != 0) number += BigInteger.One << 52;
                if (bits < 0) number = -number;
                return new Dyadic(number, exponent == 0 ? -1074 : exponent - 1075);
            }
            public static Dyadic operator +(Dyadic a, Dyadic b)
            { int e = Math.Min(a.e, b.e); return new Dyadic((a.n << (a.e - e)) + (b.n << (b.e - e)), e); }
            public static Dyadic operator -(Dyadic a, Dyadic b) => a + new Dyadic(-b.n, b.e);
            public static Dyadic operator *(Dyadic a, Dyadic b) => new Dyadic(a.n * b.n, a.e + b.e);
            internal bool Zero => n.IsZero;
        }
        private static bool Coefficient(double o, double x, double y, double u, double v, double target)
            => (Dyadic.From(o) + Dyadic.From(x) * Dyadic.From(u) + Dyadic.From(y) * Dyadic.From(v) - Dyadic.From(target)).Zero;
        private static bool VectorCoefficient(double x, double y, double u, double v, double r, double target, double s)
            => ((Dyadic.From(x) * Dyadic.From(u) + Dyadic.From(y) * Dyadic.From(v)) * Dyadic.From(r) - Dyadic.From(target) * Dyadic.From(s)).Zero;
        internal static bool Audit(Geom_Surface surface, Geom2d_Curve pcurve, TopoDS_Edge edge)
        {
            if (!(surface is Geom_Plane plane)) return false;
            double f = 0, l = 0;
            using (var loc = new TopLoc_Location()) using (var curve = BRep_Tool.Curve(edge, loc, ref f, ref l))
            {
                if (!loc.IsIdentity()) return false;
                var a = plane.Position();
                if (pcurve is Geom2d_Conic uvConic && curve is Geom_Conic conic)
                {
                    double r, s, ry, sy;
                    if (pcurve is Geom2d_Circle uc && curve is Geom_Circle c3) { r = ry = uc.Radius(); s = sy = c3.Radius(); }
                    else if (pcurve is Geom2d_Ellipse ue && curve is Geom_Ellipse e3)
                    { r = ue.MajorRadius(); ry = ue.MinorRadius(); s = e3.MajorRadius(); sy = e3.MinorRadius(); }
                    else return false;
                    var u = uvConic.XAxis(); var v = uvConic.YAxis(); var c = conic.Position();
                    var origin = a.Location; var px = a.XDirection; var py = a.YDirection;
                    bool Center(Pnt target) => Coefficient(origin.X, px.X, py.X, u.Location.X, u.Location.Y, target.X)
                        && Coefficient(origin.Y, px.Y, py.Y, u.Location.X, u.Location.Y, target.Y)
                        && Coefficient(origin.Z, px.Z, py.Z, u.Location.X, u.Location.Y, target.Z);
                    bool Vector(Dir2d uv, double radius, Dir target, double targetRadius)
                        => VectorCoefficient(px.X, py.X, uv.X, uv.Y, radius, target.X, targetRadius)
                        && VectorCoefficient(px.Y, py.Y, uv.X, uv.Y, radius, target.Y, targetRadius)
                        && VectorCoefficient(px.Z, py.Z, uv.X, uv.Y, radius, target.Z, targetRadius);
                    return Center(c.Location) && Vector(u.Direction, r, c.XDirection, s) && Vector(v.Direction, ry, c.YDirection, sy);
                }
                if (!(pcurve is Geom2d_Line line) || !(curve is Geom_Line line3)) return false;
                var uv = line.Position(); var b = line3.Position();
                var o = a.Location; var x = a.XDirection; var y = a.YDirection; var p = b.Location; var d = b.Direction;
                return Coefficient(o.X, x.X, y.X, uv.Location.X, uv.Location.Y, p.X)
                    && Coefficient(o.Y, x.Y, y.Y, uv.Location.X, uv.Location.Y, p.Y)
                    && Coefficient(o.Z, x.Z, y.Z, uv.Location.X, uv.Location.Y, p.Z)
                    && Coefficient(0, x.X, y.X, uv.Direction.X, uv.Direction.Y, d.X)
                    && Coefficient(0, x.Y, y.Y, uv.Direction.X, uv.Direction.Y, d.Y)
                    && Coefficient(0, x.Z, y.Z, uv.Direction.X, uv.Direction.Y, d.Z);
            }
        }
    }
}
