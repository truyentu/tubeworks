using System;
using Macad.Occt;

namespace Tube.Cad
{
    internal sealed class ControlNet
    {
        internal Pnt[,] Poles;
        internal double[,] Weights;
        internal int UDegree, VDegree;
        internal bool URational, VRational;
        internal double[] UKnots, VKnots;
        internal int[] UMults, VMults;
        internal double U0, U1, V0, V1;
        internal double[] CachedUFlatKnots, CachedVFlatKnots;
        internal int Nu => Poles.GetLength(0);
        internal int Nv => Poles.GetLength(1);
        internal void PrecomputeFlatKnotsIfValid()
        {
            CachedUFlatKnots ??= TryBuildClampedFlatKnots(UDegree, Nu, U0, U1, UKnots, UMults);
            if (Nv > 1)
                CachedVFlatKnots ??= TryBuildClampedFlatKnots(VDegree, Nv, V0, V1, VKnots, VMults);
        }
        internal static double[] TryBuildClampedFlatKnots(int degree, int count, double first, double last, double[] knots, int[] mults)
        {
            if (degree < 1 || degree > 25 || count < 2 || count > 65536)
                return null;
            if (knots == null)
            {
                if (mults != null || count != degree + 1 || !first.Equals(0.0) || !last.Equals(1.0))
                    return null;
                var bezierFlat = new double[2 * (degree + 1)];
                for (int i = degree + 1; i < bezierFlat.Length; i++) bezierFlat[i] = 1.0;
                return bezierFlat;
            }
            if (mults == null || knots.Length != mults.Length || knots.Length < 2
                || mults[0] != degree + 1 || mults[mults.Length - 1] != degree + 1)
                return null;
            int total = 0;
            for (int i = 0; i < knots.Length; i++)
            {
                int maxMult = i == 0 || i == knots.Length - 1 ? degree + 1 : degree;
                if (!double.IsFinite(knots[i]) || (i > 0 && knots[i] <= knots[i - 1]) || mults[i] < 1 || mults[i] > maxMult)
                    return null;
                total += mults[i];
                if (total > 131072)
                    return null;
            }
            if (total != count + degree + 1)
                return null;
            var flat = new double[total];
            int pos = 0;
            for (int i = 0; i < knots.Length; i++)
                for (int j = 0; j < mults[i]; j++)
                    flat[pos++] = knots[i];
            if (!flat[degree].Equals(first) || !flat[count].Equals(last))
                return null;
            return flat;
        }
        private static ControlNet Allocate(int u, int v)
        {
            if (u < 1 || v < 1 || (long)u * v > 65536) throw new BoundUnavailable("Control net exceeds65536poles.");
            return new ControlNet { Poles = new Pnt[u, v], Weights = new double[u, v] };
        }
        internal static ControlNet Surface(Geom_Surface s)
        {
            if (s is Geom_BezierSurface z)
            {
                var n = Allocate(z.NbUPoles(), z.NbVPoles()); n.UDegree = z.UDegree(); n.VDegree = z.VDegree(); n.U1 = n.V1 = 1; n.URational = z.IsURational(); n.VRational = z.IsVRational();
                for (int i = 0; i < n.Nu; i++) for (int j = 0; j < n.Nv; j++) { n.Poles[i, j] = z.Pole(i + 1, j + 1); n.Weights[i, j] = z.Weight(i + 1, j + 1); }
                n.PrecomputeFlatKnotsIfValid();
                return n;
            }
            if (s is Geom_BSplineSurface b)
            {
                if (b.IsUPeriodic() || b.IsVPeriodic()) throw new BoundUnavailable("Periodic spline basis not audited.");
                var n = Allocate(b.NbUPoles(), b.NbVPoles()); n.UDegree = b.UDegree(); n.VDegree = b.VDegree(); n.URational = b.IsURational(); n.VRational = b.IsVRational();
                Knots(b.NbUKnots(), b.UKnot, b.UMultiplicity, out n.UKnots, out n.UMults);
                Knots(b.NbVKnots(), b.VKnot, b.VMultiplicity, out n.VKnots, out n.VMults);
                n.U0 = b.UKnot(b.FirstUKnotIndex()); n.U1 = b.UKnot(b.LastUKnotIndex());
                n.V0 = b.VKnot(b.FirstVKnotIndex()); n.V1 = b.VKnot(b.LastVKnotIndex());
                for (int i = 0; i < n.Nu; i++) for (int j = 0; j < n.Nv; j++) { n.Poles[i, j] = b.Pole(i + 1, j + 1); n.Weights[i, j] = b.Weight(i + 1, j + 1); }
                n.PrecomputeFlatKnotsIfValid();
                return n;
            }
            throw new BoundUnavailable("Unsupported spline surface representation: " + s.GetType().Name);
        }
        internal static ControlNet Curve(Geom_Curve c)
        {
            if (c is Geom_BezierCurve z)
            {
                var n = Allocate(z.NbPoles(), 1); n.UDegree = z.Degree(); n.U1 = 1; n.URational = z.IsRational();
                for (int i = 0; i < n.Nu; i++) { n.Poles[i, 0] = z.Pole(i + 1); n.Weights[i, 0] = z.Weight(i + 1); }
                n.PrecomputeFlatKnotsIfValid();
                return n;
            }
            if (c is Geom_BSplineCurve b)
            {
                if (b.IsPeriodic()) throw new BoundUnavailable("Periodic3Dspline trim not audited.");
                var n = Allocate(b.NbPoles(), 1); n.UDegree = b.Degree(); n.URational = b.IsRational();
                Knots(b.NbKnots(), b.Knot, b.Multiplicity, out n.UKnots, out n.UMults);
                n.U0 = b.Knot(b.FirstUKnotIndex()); n.U1 = b.Knot(b.LastUKnotIndex());
                for (int i = 0; i < n.Nu; i++) { n.Poles[i, 0] = b.Pole(i + 1); n.Weights[i, 0] = b.Weight(i + 1); }
                n.PrecomputeFlatKnotsIfValid();
                return n;
            }
            throw new BoundUnavailable("Unsupported3Dcurve representation: " + c.GetType().Name);
        }
        private static void Knots(int count, Func<int, double> knot, Func<int, int> multiplicity, out double[] knots, out int[] mults)
        {
            if (count < 2 || count > 65536) throw new BoundUnavailable("Invalid/oversized knot vector.");
            knots = new double[count]; mults = new int[count];
            for (int i = 0; i < count; i++) { knots[i] = knot(i + 1); mults[i] = multiplicity(i + 1); }
        }
        internal static ControlNet Pcurve(Geom2d_Curve c)
        {
            ControlNet n; Func<int, Pnt2d> pole; Func<int, double> weight;
            if (c is Geom2d_BezierCurve z)
            { n = Allocate(z.NbPoles(), 1); n.UDegree = z.Degree(); n.U1 = 1; pole = z.Pole; weight = z.Weight; }
            else if (c is Geom2d_BSplineCurve b)
            {
                if (b.IsPeriodic()) throw new BoundUnavailable("Periodic scalar pcurve basis not audited.");
                n = Allocate(b.NbPoles(), 1); n.UDegree = b.Degree();
                Knots(b.NbKnots(), b.Knot, b.Multiplicity, out n.UKnots, out n.UMults);
                n.U0 = b.Knot(b.FirstUKnotIndex()); n.U1 = b.Knot(b.LastUKnotIndex()); pole = b.Pole; weight = b.Weight;
            }
            else throw new BoundUnavailable("Unsupported scalar pcurve control net.");
            for (int i = 0; i < n.Nu; i++)
            { var p = pole(i + 1); n.Poles[i, 0] = new Pnt(p.X, p.Y, 0); n.Weights[i, 0] = weight(i + 1); }
            n.PrecomputeFlatKnotsIfValid();
            return n;
        }
        internal void Domain(UvEnclosure uv)
        { if (uv.U.Lo < U0 || uv.U.Hi > U1 || uv.V.Lo < V0 || uv.V.Hi > V1) throw new BoundUnavailable(FormattableString.Invariant($"Trim enclosure U[{uv.U.Lo:R},{uv.U.Hi:R}] V[{uv.V.Lo:R},{uv.V.Hi:R}] extends outside natural domain U[{U0:R},{U1:R}] V[{V0:R},{V1:R}].")); }
        internal static bool Same<T>(T[] a, T[] b)
        {
            if (a == null || b == null) return a == null && b == null;
            if (a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++) if (!a[i].Equals(b[i])) return false; return true;
        }
        internal double Upper(ControlNet other, BoundPose pose, UvEnclosure uv)
        {
            if (Nu != other.Nu || Nv != other.Nv || UDegree != other.UDegree || VDegree != other.VDegree || URational != other.URational || VRational != other.VRational
                || !Same(UKnots, other.UKnots) || !Same(VKnots, other.VKnots) || !Same(UMults, other.UMults) || !Same(VMults, other.VMults))
                throw new BoundUnavailable("Spline degrees, knots, multiplicities or dimensions differ.");
            double max = 0, minWeight = double.PositiveInfinity, maxWeight = 0;
            for (int i = 0; i < Nu; i++) for (int j = 0; j < Nv; j++)
            {
                double w = Weights[i, j];
                if (!double.IsFinite(w) || w <= 0 || !w.Equals(other.Weights[i, j])) throw new BoundUnavailable("Positive exactly equal spline weights required.");
                minWeight = Math.Min(minWeight, w); maxWeight = Math.Max(maxWeight, w);
                max = Math.Max(max, (pose.Point(BoundVector.From(Poles[i, j])) - BoundVector.From(other.Poles[i, j])).Norm.Hi);
            }
            if (uv.U.Lo >= U0 && uv.U.Hi <= U1 && uv.V.Lo >= V0 && uv.V.Hi <= V1) return max;
            var uf = SplineContinuation.AxisFactor(uv.U, U0, U1, UDegree, Nu, UKnots, UMults);
            var vf = SplineContinuation.AxisFactor(uv.V, V0, V1, VDegree, Nv, VKnots, VMults);
            return SplineContinuation.ErrorUpper(max, minWeight, maxWeight, uf, vf);
        }
        internal BoundVector EvaluateBezier(double u, double v)
        {
            if (UKnots != null || VKnots != null) throw new BoundUnavailable("Bezier witness only.");
            var rows = new BoundVector[Nv]; var den = new BoundInterval[Nv];
            for (int j = 0; j < Nv; j++)
            {
                var p = new BoundVector[Nu]; var w = new BoundInterval[Nu];
                for (int i = 0; i < Nu; i++)
                {
                    if (Weights[i, j] <= 0) throw new BoundUnavailable("Nonpositive Bezier weight.");
                    w[i] = BoundInterval.Exact(Weights[i, j]); p[i] = BoundVector.From(Poles[i, j]) * w[i];
                }
                for (int k = Nu - 1; k > 0; k--) for (int i = 0; i < k; i++)
                { p[i] = p[i] * BoundInterval.Exact(1 - u) + p[i + 1] * BoundInterval.Exact(u); w[i] = w[i] * BoundInterval.Exact(1 - u) + w[i + 1] * BoundInterval.Exact(u); }
                rows[j] = p[0]; den[j] = w[0];
            }
            for (int k = Nv - 1; k > 0; k--) for (int j = 0; j < k; j++)
            { rows[j] = rows[j] * BoundInterval.Exact(1 - v) + rows[j + 1] * BoundInterval.Exact(v); den[j] = den[j] * BoundInterval.Exact(1 - v) + den[j + 1] * BoundInterval.Exact(v); }
            return new BoundVector(rows[0].X / den[0], rows[0].Y / den[0], rows[0].Z / den[0]);
        }
    }
    internal static class RepresentationBounds
    {
        private static BoundInterval I(double x) => BoundInterval.Exact(x);
        private static double Sum(params double[] values)
        { var sum = I(0); foreach (var v in values) sum += I(v); return sum.Hi; }
        private static double Scale(double a, double b) => (I(a) * I(b)).Hi;
        internal static double Surface(Geom_Surface a, Geom_Surface b, UvEnclosure uv, BoundPose pose)
        {
            if (a.GetType() != b.GetType()) throw new BoundUnavailable("Surface parameterizations/types differ.");
            if (a is Geom_Plane pa && b is Geom_Plane pb) return Analytic(pa.Position(), pb.Position(), uv, pose, false, 0, 0);
            if (a is Geom_CylindricalSurface ca && b is Geom_CylindricalSurface cb) return Analytic(ca.Position(), cb.Position(), uv, pose, true, ca.Radius(), cb.Radius());
            if (a is Geom_ToroidalSurface ta && b is Geom_ToroidalSurface tb)
            {
                var torusA = ta.Position(); var torusB = tb.Position();
                double Axis(Dir p, Dir q, double r, double s) => (pose.Vector(BoundVector.From(p) * I(r)) - BoundVector.From(q) * I(s)).Norm.Hi;
                // Torus polynomial in cos(u),sin(u),cos(v),sin(v), each <=1.
                return Sum((pose.Point(BoundVector.From(torusA.Location)) - BoundVector.From(torusB.Location)).Norm.Hi,
                    Axis(torusA.XDirection, torusB.XDirection, ta.MajorRadius(), tb.MajorRadius()), Axis(torusA.YDirection, torusB.YDirection, ta.MajorRadius(), tb.MajorRadius()),
                    Axis(torusA.XDirection, torusB.XDirection, ta.MinorRadius(), tb.MinorRadius()), Axis(torusA.YDirection, torusB.YDirection, ta.MinorRadius(), tb.MinorRadius()),
                    Axis(torusA.Direction, torusB.Direction, ta.MinorRadius(), tb.MinorRadius()));
            }
            if (a is Geom_SurfaceOfLinearExtrusion ea && b is Geom_SurfaceOfLinearExtrusion eb)
                using (var ac = ea.BasisCurve()) using (var bc = eb.BasisCurve())
                    return Sum(Curve(ac, bc, uv.U, pose), Scale(uv.V.AbsMax, (pose.Vector(BoundVector.From(ea.Direction())) - BoundVector.From(eb.Direction())).Norm.Hi));
            var x = ControlNet.Surface(a); var y = ControlNet.Surface(b); return x.Upper(y, pose, uv);
        }
        internal static double Surface(ManagedSurface a, ManagedSurface b, UvEnclosure uv, BoundPose pose)
        {
            if (a.ClrType != b.ClrType) throw new BoundUnavailable("Surface parameterizations/types differ.");
            if (a.Kind == ManagedSurfaceKind.Plane) return Analytic(a.Position, b.Position, uv, pose, false, 0, 0);
            if (a.Kind == ManagedSurfaceKind.Cylinder) return Analytic(a.Position, b.Position, uv, pose, true, a.Radius, b.Radius);
            if (a.Kind == ManagedSurfaceKind.Torus)
            {
                var torusA = a.Position; var torusB = b.Position;
                double Axis(Dir p, Dir q, double r, double s) => (pose.Vector(BoundVector.From(p) * I(r)) - BoundVector.From(q) * I(s)).Norm.Hi;
                return Sum((pose.Point(BoundVector.From(torusA.Location)) - BoundVector.From(torusB.Location)).Norm.Hi,
                    Axis(torusA.XDirection, torusB.XDirection, a.MajorRadius, b.MajorRadius), Axis(torusA.YDirection, torusB.YDirection, a.MajorRadius, b.MajorRadius),
                    Axis(torusA.XDirection, torusB.XDirection, a.MinorRadius, b.MinorRadius), Axis(torusA.YDirection, torusB.YDirection, a.MinorRadius, b.MinorRadius),
                    Axis(torusA.Direction, torusB.Direction, a.MinorRadius, b.MinorRadius));
            }
            if (a.Kind == ManagedSurfaceKind.LinearExtrusion)
                return Sum(Curve(a.ExtrusionBasis, b.ExtrusionBasis, uv.U, pose), Scale(uv.V.AbsMax, (pose.Vector(BoundVector.From(a.ExtrusionDirection)) - BoundVector.From(b.ExtrusionDirection)).Norm.Hi));
            return a.RequireControlNet().Upper(b.RequireControlNet(), pose, uv);
        }
        private static double Analytic(Ax3 a, Ax3 b, UvEnclosure uv, BoundPose pose, bool cylinder, double ar, double br)
        {
            var origin = (pose.Point(BoundVector.From(a.Location)) - BoundVector.From(b.Location)).Norm.Hi;
            var dx = (pose.Vector(BoundVector.From(a.XDirection) * I(cylinder ? ar : 1)) - BoundVector.From(b.XDirection) * I(cylinder ? br : 1)).Norm.Hi;
            var dy = (pose.Vector(BoundVector.From(a.YDirection) * I(cylinder ? ar : 1)) - BoundVector.From(b.YDirection) * I(cylinder ? br : 1)).Norm.Hi;
            if (!cylinder) return Sum(origin, Scale(uv.U.AbsMax, dx), Scale(uv.V.AbsMax, dy));
            var dz = (pose.Vector(BoundVector.From(a.Direction)) - BoundVector.From(b.Direction)).Norm.Hi;
            return Sum(origin, dx, dy, Scale(uv.V.AbsMax, dz));
        }
        internal static double Curve(Geom_Curve a, Geom_Curve b, BoundInterval range, BoundPose pose, int depth = 0)
        {
            if (a == null || b == null || depth > 8 || a.GetType() != b.GetType()) throw new BoundUnavailable("Unmatched/absent3Dtrim curve representation.");
            if (a is Geom_TrimmedCurve ta && b is Geom_TrimmedCurve tb)
            {
                if (!ta.FirstParameter().Equals(tb.FirstParameter()) || !ta.LastParameter().Equals(tb.LastParameter())) throw new BoundUnavailable("Trimmed3Dcurve basis domains differ.");
                using (var x = ta.BasisCurve()) using (var y = tb.BasisCurve()) return Curve(x, y, range, pose, depth + 1);
            }
            if (a is Geom_Line la && b is Geom_Line lb)
                return Sum((pose.Point(BoundVector.From(la.Position().Location)) - BoundVector.From(lb.Position().Location)).Norm.Hi,
                    Scale(range.AbsMax, (pose.Vector(BoundVector.From(la.Position().Direction)) - BoundVector.From(lb.Position().Direction)).Norm.Hi));
            if (a is Geom_Conic xa && b is Geom_Conic xb)
            {
                double ax, ay, bx, by;
                if (a is Geom_Circle ca && b is Geom_Circle cb) { ax = ay = ca.Radius(); bx = by = cb.Radius(); }
                else if (a is Geom_Ellipse ea && b is Geom_Ellipse eb) { ax = ea.MajorRadius(); ay = ea.MinorRadius(); bx = eb.MajorRadius(); by = eb.MinorRadius(); }
                else throw new BoundUnavailable("Unbounded3Dconic representation not audited.");
                var pa = xa.Position(); var pb = xb.Position();
                return Sum((pose.Point(BoundVector.From(pa.Location)) - BoundVector.From(pb.Location)).Norm.Hi,
                    (pose.Vector(BoundVector.From(pa.XDirection) * I(ax)) - BoundVector.From(pb.XDirection) * I(bx)).Norm.Hi,
                    (pose.Vector(BoundVector.From(pa.YDirection) * I(ay)) - BoundVector.From(pb.YDirection) * I(by)).Norm.Hi);
            }
            var n = ControlNet.Curve(a); var m = ControlNet.Curve(b);
            var uv = new UvEnclosure(range, I(0)); return n.Upper(m, pose, uv);
        }
        internal static double Curve(ManagedCurve3d a, ManagedCurve3d b, BoundInterval range, BoundPose pose, int depth = 0)
        {
            if (a == null || b == null || depth > 8 || a.ClrType != b.ClrType) throw new BoundUnavailable("Unmatched/absent3Dtrim curve representation.");
            if (a.Kind == ManagedCurve3dKind.Trimmed)
            {
                if (!a.WrapperFirst.Equals(b.WrapperFirst) || !a.WrapperLast.Equals(b.WrapperLast)) throw new BoundUnavailable("Trimmed3Dcurve basis domains differ.");
                return Curve(a.Basis, b.Basis, range, pose, depth + 1);
            }
            if (a.Kind == ManagedCurve3dKind.Line)
                return Sum((pose.Point(BoundVector.From(a.LinePosition.Location)) - BoundVector.From(b.LinePosition.Location)).Norm.Hi,
                    Scale(range.AbsMax, (pose.Vector(BoundVector.From(a.LinePosition.Direction)) - BoundVector.From(b.LinePosition.Direction)).Norm.Hi));
            if (a.Kind == ManagedCurve3dKind.Circle || a.Kind == ManagedCurve3dKind.Ellipse || a.Kind == ManagedCurve3dKind.OtherConic)
            {
                if (a.Kind == ManagedCurve3dKind.OtherConic) throw new BoundUnavailable("Unbounded3Dconic representation not audited.");
                var pa = a.ConicPosition; var pb = b.ConicPosition;
                return Sum((pose.Point(BoundVector.From(pa.Location)) - BoundVector.From(pb.Location)).Norm.Hi,
                    (pose.Vector(BoundVector.From(pa.XDirection) * I(a.MajorRadius)) - BoundVector.From(pb.XDirection) * I(b.MajorRadius)).Norm.Hi,
                    (pose.Vector(BoundVector.From(pa.YDirection) * I(a.MinorRadius)) - BoundVector.From(pb.YDirection) * I(b.MinorRadius)).Norm.Hi);
            }
            var uv = new UvEnclosure(range, I(0));
            return a.RequireControlNet().Upper(b.RequireControlNet(), pose, uv);
        }
        internal static UvEnclosure Pcurve(Geom2d_Curve c, double first, double last, int depth = 0)
        {
            if (c == null || depth > 8) throw new BoundUnavailable("Absent/recursive pcurve.");
            var t = new BoundInterval(first, last);
            if (c is Geom2d_TrimmedCurve tr) using (var basis = tr.BasisCurve()) return Pcurve(basis, first, last, depth + 1);
            if (c is Geom2d_Line l)
            {
                var p = l.Position();
                return new UvEnclosure(I(p.Location.X) + I(p.Direction.X) * t, I(p.Location.Y) + I(p.Direction.Y) * t);
            }
            if (c is Geom2d_Conic conic)
            {
                double rx, ry;
                if (c is Geom2d_Circle circle) rx = ry = circle.Radius();
                else if (c is Geom2d_Ellipse ellipse) { rx = ellipse.MajorRadius(); ry = ellipse.MinorRadius(); }
                else throw new BoundUnavailable("Unbounded pcurve conic enclosure unavailable.");
                var x = conic.XAxis(); var y = conic.YAxis(); var unit = new BoundInterval(-1, 1);
                return new UvEnclosure(I(x.Location.X) + I(rx) * I(x.Direction.X) * unit + I(ry) * I(y.Direction.X) * unit,
                    I(x.Location.Y) + I(rx) * I(x.Direction.Y) * unit + I(ry) * I(y.Direction.Y) * unit);
            }
            int count; Func<int, Pnt2d> pole; Func<int, double> weight;
            if (c is Geom2d_BezierCurve z) { if (first < 0 || last > 1) throw new BoundUnavailable("Bezier pcurve continuation."); count = z.NbPoles(); pole = z.Pole; weight = z.Weight; }
            else if (c is Geom2d_BSplineCurve s)
            {
                if (s.IsPeriodic() || first < s.Knot(s.FirstUKnotIndex()) || last > s.Knot(s.LastUKnotIndex())) throw new BoundUnavailable("Periodic/continued spline pcurve.");
                count = s.NbPoles(); pole = s.Pole; weight = s.Weight;
            }
            else throw new BoundUnavailable("Unsupported pcurve enclosure: " + c.GetType().Name);
            if (count < 1 || count > 65536) throw new BoundUnavailable("Pcurve control net too large.");
            UvEnclosure result = default;
            for (int i = 1; i <= count; i++)
            {
                if (!double.IsFinite(weight(i)) || weight(i) <= 0) throw new BoundUnavailable("Positive pcurve weights required.");
                var p = pole(i); var next = new UvEnclosure(I(p.X), I(p.Y)); result = i == 1 ? next : UvEnclosure.Hull(result, next);
            }
            return result;
        }
    }
}
