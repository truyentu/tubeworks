using System;
using System.Collections.Generic;
using Macad.Occt;

namespace Tube.Cad
{
    internal static class PlaneWitness
    {
        // If reverse=false: T(source) -> output plane; otherwise output -> T(source plane).
        internal static double Lower(Geom_Surface candidate, FaceTrims trims, BoundPose pose, Geom_Surface target, bool reverse)
        {
            if (!Plane(target, out var origin, out var x, out var y)) return 0;
            if (reverse) { origin = pose.Point(origin); x = pose.Vector(x); y = pose.Vector(y); }
            var normal = x.Cross(y); var norm = normal.Norm; if (norm.Lo <= 0) return 0;
            double lower = 0;
            foreach (var point in Points(candidate, trims))
            {
                var p = reverse ? point : pose.Point(point);
                var signed = (p - origin).Dot(normal);
                lower = Math.Max(lower, Math.Max(0, (BoundInterval.Exact(signed.AbsMin) / norm).Lo));
            }
            return lower;
        }
        private static bool Plane(Geom_Surface s, out BoundVector o, out BoundVector x, out BoundVector y)
        {
            o = x = y = default;
            if (s is Geom_Plane p) { var a = p.Position(); o = BoundVector.From(a.Location); x = BoundVector.From(a.XDirection); y = BoundVector.From(a.YDirection); return true; }
            if (!(s is Geom_BezierSurface) && !(s is Geom_BSplineSurface)) return false;
            var n = ControlNet.Surface(s); double z = n.Poles[0, 0].Z;
            for (int i = 0; i < n.Nu; i++) for (int j = 0; j < n.Nv; j++)
                if (!n.Poles[i, j].Z.Equals(z) || !double.IsFinite(n.Weights[i, j]) || n.Weights[i, j] <= 0) return false;
            o = BoundVector.From(0, 0, z); x = BoundVector.From(1, 0, 0); y = BoundVector.From(0, 1, 0); return true;
        }
        private static IEnumerable<BoundVector> Points(Geom_Surface s, FaceTrims trims)
        {
            if (s is Geom_Plane p)
            {
                var a = p.Position();
                foreach (var loop in trims.Loops) foreach (var edge in loop.Edges)
                    if (edge.ProjectionAudited && edge.Curve is Geom2d_Line line)
                    {
                        var b = line.Position(); var u = BoundInterval.Exact(b.Location.X) + BoundInterval.Exact(b.Direction.X) * BoundInterval.Exact(edge.First);
                        var v = BoundInterval.Exact(b.Location.Y) + BoundInterval.Exact(b.Direction.Y) * BoundInterval.Exact(edge.First);
                        yield return BoundVector.From(a.Location) + BoundVector.From(a.XDirection) * u + BoundVector.From(a.YDirection) * v;
                    }
            }
            if (s is Geom_BezierSurface && trims.UnitRectangle())
            {
                var net = ControlNet.Surface(s);
                // Dyadic constants have exact complements. This finite witness set
                // supplies only a lower bound; continuous coverage comes from the hull.
                foreach (var u in new[] { 0.0, 0.125, 0.5, 0.875, 1.0 }) foreach (var v in new[] { 0.0, 0.125, 0.5, 0.875, 1.0 })
                    yield return net.EvaluateBezier(u, v);
            }
        }
        internal static double Lower(ManagedSurface candidate, ManagedFaceTrims trims, BoundPose pose, ManagedSurface target, bool reverse)
        {
            if (!Plane(target, out var origin, out var x, out var y)) return 0;
            if (reverse) { origin = pose.Point(origin); x = pose.Vector(x); y = pose.Vector(y); }
            var normal = x.Cross(y); var norm = normal.Norm; if (norm.Lo <= 0) return 0;
            double lower = 0;
            foreach (var point in Points(candidate, trims))
            {
                var p = reverse ? point : pose.Point(point);
                var signed = (p - origin).Dot(normal);
                lower = Math.Max(lower, Math.Max(0, (BoundInterval.Exact(signed.AbsMin) / norm).Lo));
            }
            return lower;
        }
        private static bool Plane(ManagedSurface s, out BoundVector o, out BoundVector x, out BoundVector y)
        {
            o = x = y = default;
            if (s.Kind == ManagedSurfaceKind.Plane)
            { var a = s.Position; o = BoundVector.From(a.Location); x = BoundVector.From(a.XDirection); y = BoundVector.From(a.YDirection); return true; }
            if (s.Kind != ManagedSurfaceKind.BezierSurface && s.Kind != ManagedSurfaceKind.BSplineSurface) return false;
            var n = s.RequireControlNet(); double z = n.Poles[0, 0].Z;
            for (int i = 0; i < n.Nu; i++) for (int j = 0; j < n.Nv; j++)
                if (!n.Poles[i, j].Z.Equals(z) || !double.IsFinite(n.Weights[i, j]) || n.Weights[i, j] <= 0) return false;
            o = BoundVector.From(0, 0, z); x = BoundVector.From(1, 0, 0); y = BoundVector.From(0, 1, 0); return true;
        }
        private static IEnumerable<BoundVector> Points(ManagedSurface s, ManagedFaceTrims trims)
        {
            if (s.Kind == ManagedSurfaceKind.Plane)
            {
                var a = s.Position;
                foreach (var loop in trims.Loops) foreach (var edge in loop.Edges)
                    if (edge.ProjectionAudited && edge.Curve.Kind == ManagedPcurveKind.Line)
                    {
                        var b = edge.Curve.LinePosition;
                        var u = BoundInterval.Exact(b.Location.X) + BoundInterval.Exact(b.Direction.X) * BoundInterval.Exact(edge.First);
                        var v = BoundInterval.Exact(b.Location.Y) + BoundInterval.Exact(b.Direction.Y) * BoundInterval.Exact(edge.First);
                        yield return BoundVector.From(a.Location) + BoundVector.From(a.XDirection) * u + BoundVector.From(a.YDirection) * v;
                    }
            }
            if (s.Kind == ManagedSurfaceKind.BezierSurface && trims.UnitRectangle())
            {
                var net = s.RequireControlNet();
                foreach (var u in new[] { 0.0, 0.125, 0.5, 0.875, 1.0 }) foreach (var v in new[] { 0.0, 0.125, 0.5, 0.875, 1.0 })
                    yield return net.EvaluateBezier(u, v);
            }
        }
    }
}
