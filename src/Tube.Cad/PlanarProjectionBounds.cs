using System;
using Macad.Occt;

namespace Tube.Cad
{
    // Parameter-corresponded curve residual only. This never establishes a
    // homeomorphism of trimmed domains and must not set ProjectionAudited.
    internal static class PlanarProjectionBounds
    {
        private static BoundInterval I(double x) => BoundInterval.Exact(x);
        private static BoundVector Lift(Ax3 a, double u, double v, bool point)
            => (point ? BoundVector.From(a.Location) : BoundVector.From(0, 0, 0))
                + BoundVector.From(a.XDirection) * I(u) + BoundVector.From(a.YDirection) * I(v);
        internal static double EdgeUpper(Geom_Surface surface, Geom2d_Curve pcurve, TopoDS_Edge edge, double first, double last)
        {
            double f = 0, l = 0;
            using var location = new TopLoc_Location();
            using var curve = BRep_Tool.Curve(edge, location, ref f, ref l);
            if (!location.IsIdentity() || !f.Equals(first) || !l.Equals(last))
                throw new BoundUnavailable("Generated projection has an unaudited 3D location or parameter range.");
            return Upper(surface, pcurve, curve, new BoundInterval(first, last));
        }
        internal static double Upper(Geom_Surface surface, Geom2d_Curve uv, Geom_Curve curve, BoundInterval range, int depth = 0)
        {
            if (!(surface is Geom_Plane plane) || uv == null || curve == null || depth > 8)
                throw new BoundUnavailable("Planar projection requires finite supported plane/curve representations.");
            if (uv is Geom2d_TrimmedCurve ut)
            { using var basis = ut.BasisCurve(); return Upper(surface, basis, curve, range, depth + 1); }
            if (curve is Geom_TrimmedCurve ct)
            { using var basis = ct.BasisCurve(); return Upper(surface, uv, basis, range, depth + 1); }
            var a = plane.Position();
            if (uv is Geom2d_Line ul && curve is Geom_Line cl)
            {
                var u = ul.Position(); var c = cl.Position();
                var origin = (Lift(a, u.Location.X, u.Location.Y, true) - BoundVector.From(c.Location)).Norm;
                var direction = (Lift(a, u.Direction.X, u.Direction.Y, false) - BoundVector.From(c.Direction)).Norm;
                return (origin + I(range.AbsMax) * direction).Hi;
            }
            if (uv is Geom2d_Conic uc && curve is Geom_Conic cc)
            {
                double rx, ry, sx, sy;
                if (uv is Geom2d_Circle ur && curve is Geom_Circle cr) { rx = ry = ur.Radius(); sx = sy = cr.Radius(); }
                else if (uv is Geom2d_Ellipse ue && curve is Geom_Ellipse ce)
                { rx = ue.MajorRadius(); ry = ue.MinorRadius(); sx = ce.MajorRadius(); sy = ce.MinorRadius(); }
                else throw new BoundUnavailable("Projection conic families differ.");
                var x = uc.XAxis(); var y = uc.YAxis(); var c = cc.Position();
                return ((Lift(a, x.Location.X, x.Location.Y, true) - BoundVector.From(c.Location)).Norm
                    + (Lift(a, x.Direction.X, x.Direction.Y, false) * I(rx) - BoundVector.From(c.XDirection) * I(sx)).Norm
                    + (Lift(a, y.Direction.X, y.Direction.Y, false) * I(ry) - BoundVector.From(c.YDirection) * I(sy)).Norm).Hi;
            }
            var n = ControlNet.Curve(curve);
            int count, degree; Func<int, Pnt2d> pole; Func<int, double> weight;
            if (uv is Geom2d_BezierCurve bz && curve is Geom_BezierCurve)
            { count = bz.NbPoles(); degree = bz.Degree(); pole = bz.Pole; weight = bz.Weight; }
            else if (uv is Geom2d_BSplineCurve bs && curve is Geom_BSplineCurve)
            {
                if (bs.IsPeriodic() || bs.NbKnots() != n.UKnots.Length) throw new BoundUnavailable("Projection spline knot/periodic basis differs.");
                for (int i = 0; i < n.UKnots.Length; i++)
                    if (!bs.Knot(i + 1).Equals(n.UKnots[i]) || bs.Multiplicity(i + 1) != n.UMults[i])
                        throw new BoundUnavailable("Projection spline knot or multiplicity differs.");
                count = bs.NbPoles(); degree = bs.Degree(); pole = bs.Pole; weight = bs.Weight;
            }
            else throw new BoundUnavailable("Unsupported matched planar projection curve families.");
            if (count != n.Nu || degree != n.UDegree) throw new BoundUnavailable("Projection spline dimensions/degrees differ.");
            double upper = 0, minWeight = double.PositiveInfinity, maxWeight = 0;
            for (int i = 0; i < count; i++)
            {
                double w = weight(i + 1);
                if (!double.IsFinite(w) || w <= 0 || !w.Equals(n.Weights[i, 0])) throw new BoundUnavailable("Projection requires exactly equal positive spline weights.");
                minWeight = Math.Min(minWeight, w); maxWeight = Math.Max(maxWeight, w);
                var p = pole(i + 1);
                upper = Math.Max(upper, (Lift(a, p.X, p.Y, true) - BoundVector.From(n.Poles[i, 0])).Norm.Hi);
            }
            var factor = SplineContinuation.AxisFactor(range, n.U0, n.U1, n.UDegree, n.Nu, n.UKnots, n.UMults);
            return factor.Equals(1.0) ? upper : SplineContinuation.ErrorUpper(upper, minWeight, maxWeight, factor, 1);
        }
        internal static double EdgeUpper(ManagedSurface surface, ManagedTrimEdge edge)
        {
            if (!edge.EdgeLocationIsIdentity || !edge.Curve3dFirst.Equals(edge.First) || !edge.Curve3dLast.Equals(edge.Last))
                throw new BoundUnavailable("Generated projection has an unaudited 3D location or parameter range.");
            return Upper(surface, edge.Curve, edge.Curve3d, new BoundInterval(edge.First, edge.Last));
        }
        internal static double Upper(ManagedSurface surface, ManagedPcurve uv, ManagedCurve3d curve, BoundInterval range, int depth = 0)
        {
            if (surface == null || surface.Kind != ManagedSurfaceKind.Plane || uv == null || curve == null || depth > 8
                || uv.Kind == ManagedPcurveKind.MaxDepthExceeded || curve.Kind == ManagedCurve3dKind.MaxDepthExceeded)
                throw new BoundUnavailable("Planar projection requires finite supported plane/curve representations.");
            if (uv.Kind == ManagedPcurveKind.Trimmed)
                return Upper(surface, uv.Basis, curve, range, depth + 1);
            if (curve.Kind == ManagedCurve3dKind.Trimmed)
                return Upper(surface, uv, curve.Basis, range, depth + 1);
            var a = surface.Position;
            if (uv.Kind == ManagedPcurveKind.Line && curve.Kind == ManagedCurve3dKind.Line)
            {
                var u = uv.LinePosition; var c = curve.LinePosition;
                var origin = (Lift(a, u.Location.X, u.Location.Y, true) - BoundVector.From(c.Location)).Norm;
                var direction = (Lift(a, u.Direction.X, u.Direction.Y, false) - BoundVector.From(c.Direction)).Norm;
                return (origin + I(range.AbsMax) * direction).Hi;
            }
            bool uvIsConic = uv.Kind == ManagedPcurveKind.Circle || uv.Kind == ManagedPcurveKind.Ellipse
                || uv.Kind == ManagedPcurveKind.Hyperbola || uv.Kind == ManagedPcurveKind.Parabola || uv.Kind == ManagedPcurveKind.OtherConic;
            bool curveIsConic = curve.Kind == ManagedCurve3dKind.Circle || curve.Kind == ManagedCurve3dKind.Ellipse || curve.Kind == ManagedCurve3dKind.OtherConic;
            if (uvIsConic && curveIsConic)
            {
                double rx, ry, sx, sy;
                if (uv.Kind == ManagedPcurveKind.Circle && curve.Kind == ManagedCurve3dKind.Circle)
                { rx = ry = uv.MajorRadius; sx = sy = curve.MajorRadius; }
                else if (uv.Kind == ManagedPcurveKind.Ellipse && curve.Kind == ManagedCurve3dKind.Ellipse)
                { rx = uv.MajorRadius; ry = uv.MinorRadius; sx = curve.MajorRadius; sy = curve.MinorRadius; }
                else throw new BoundUnavailable("Projection conic families differ.");
                var x = uv.ConicXAxis; var y = uv.ConicYAxis; var c = curve.ConicPosition;
                return ((Lift(a, x.Location.X, x.Location.Y, true) - BoundVector.From(c.Location)).Norm
                    + (Lift(a, x.Direction.X, x.Direction.Y, false) * I(rx) - BoundVector.From(c.XDirection) * I(sx)).Norm
                    + (Lift(a, y.Direction.X, y.Direction.Y, false) * I(ry) - BoundVector.From(c.YDirection) * I(sy)).Norm).Hi;
            }
            var n = curve.RequireControlNet();
            int count, degree;
            if (uv.Kind == ManagedPcurveKind.Bezier && curve.Kind == ManagedCurve3dKind.Bezier)
            { count = uv.RawPoleCount; degree = uv.Degree; }
            else if (uv.Kind == ManagedPcurveKind.BSpline && curve.Kind == ManagedCurve3dKind.BSpline)
            {
                if (uv.IsPeriodic || uv.RawKnotCount != n.UKnots.Length || uv.RawKnots == null)
                    throw new BoundUnavailable("Projection spline knot/periodic basis differs.");
                for (int i = 0; i < n.UKnots.Length; i++)
                    if (!uv.RawKnots[i].Equals(n.UKnots[i]) || uv.RawMults[i] != n.UMults[i])
                        throw new BoundUnavailable("Projection spline knot or multiplicity differs.");
                count = uv.RawPoleCount; degree = uv.Degree;
            }
            else throw new BoundUnavailable("Unsupported matched planar projection curve families.");
            if (count != n.Nu || degree != n.UDegree || uv.RawPoles == null || uv.RawWeights == null)
                throw new BoundUnavailable("Projection spline dimensions/degrees differ.");
            double upper = 0, minWeight = double.PositiveInfinity, maxWeight = 0;
            for (int i = 0; i < count; i++)
            {
                double w = uv.RawWeights[i];
                if (!double.IsFinite(w) || w <= 0 || !w.Equals(n.Weights[i, 0]))
                    throw new BoundUnavailable("Projection requires exactly equal positive spline weights.");
                minWeight = Math.Min(minWeight, w); maxWeight = Math.Max(maxWeight, w);
                var p = uv.RawPoles[i];
                upper = Math.Max(upper, (Lift(a, p.X, p.Y, true) - BoundVector.From(n.Poles[i, 0])).Norm.Hi);
            }
            var factor = SplineContinuation.AxisFactor(range, n.U0, n.U1, n.UDegree, n.Nu, n.UKnots, n.UMults);
            return factor.Equals(1.0) ? upper : SplineContinuation.ErrorUpper(upper, minWeight, maxWeight, factor, 1);
        }
    }
}
