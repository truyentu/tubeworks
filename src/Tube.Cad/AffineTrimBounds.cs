using System;
using System.Collections.Generic;
using Macad.Occt;

namespace Tube.Cad
{
    internal static class AffineTrimBounds
    {
        private static BoundInterval I(double x) => BoundInterval.Exact(x);
        private static BoundInterval Range(ExactTrimParameter first, ExactTrimParameter last)
            => BoundInterval.Hull(first.Enclose(), last.Enclose());
        internal static double Upper(IEnumerable<AffineTrimSpan> spans, BoundPose pose)
        {
            double upper = 0;
            foreach (var span in spans)
            {
                if (span.A.Axis == 0)
                {
                    upper = Math.Max(upper, TrimSpanBounds.Upper(new[] { new TrimSpan(span.A.Edge, span.B.Edge, span.First.ExactDouble(), span.Last.ExactDouble()) }, pose));
                    continue;
                }
                TrimSpanBounds.RequireEndpointCoverage(span.A.Edge.Edge); TrimSpanBounds.RequireEndpointCoverage(span.B.Edge.Edge);
                double af = 0, al = 0, bf = 0, bl = 0;
                using var aLocation = new TopLoc_Location(); using var bLocation = new TopLoc_Location();
                using var a = BRep_Tool.Curve(span.A.Edge.Edge, aLocation, ref af, ref al);
                using var b = BRep_Tool.Curve(span.B.Edge.Edge, bLocation, ref bf, ref bl);
                if (a == null || b == null || !aLocation.IsIdentity() || !bLocation.IsIdentity()
                    || !af.Equals(span.A.Edge.First) || !al.Equals(span.A.Edge.Last) || !bf.Equals(span.B.Edge.First) || !bl.Equals(span.B.Edge.Last))
                    throw new BoundUnavailable("Affine3Dtrim requires identical native/pcurve edge ranges and audited identity placements.");
                var q = Range(span.First, span.Last);
                upper = Math.Max(upper, Curves(a, b, span.A, span.B, q, pose));
                void Endpoints(AffineTrimSide side, AffineTrimSide other, Geom_Curve target, bool reverse)
                {
                    foreach (bool first in new[] { true, false })
                    {
                        var endpoint = side.Coordinate(first ? side.Edge.First : side.Edge.Last);
                        if (!endpoint.Equals(span.First) && !endpoint.Equals(span.Last)) continue;
                        using var vertex = first ? TopExp.FirstVertex(side.Edge.Edge, false) : TopExp.LastVertex(side.Edge.Edge, false);
                        if (vertex == null || vertex.IsNull()) throw new BoundUnavailable("Affine trim endpoint vertex missing.");
                        using var location = vertex.Location();
                        if (!location.IsIdentity()) throw new BoundUnavailable("Affine trim vertex placement unaudited.");
                        var parameter = other.Parameter(endpoint);
                        var range = parameter.Enclose(); var zero = BoundVector.From(0, 0, 0);
                        var targetPoint = new BoundVector(Evaluate(target, other, range, zero, BoundVector.From(1, 0, 0)),
                            Evaluate(target, other, range, zero, BoundVector.From(0, 1, 0)), Evaluate(target, other, range, zero, BoundVector.From(0, 0, 1)));
                        var point = BoundVector.From(BRep_Tool.Pnt(vertex));
                        upper = Math.Max(upper, (reverse ? point - pose.Point(targetPoint) : pose.Point(point) - targetPoint).Norm.Hi);
                    }
                }
                Endpoints(span.A, span.B, b, false); Endpoints(span.B, span.A, a, true);
            }
            return upper;
        }
        private static BoundInterval Evaluate(Geom_Curve curve, AffineTrimSide side, BoundInterval parameter, BoundVector origin, BoundVector direction, int depth = 0)
        {
            if (depth > 16) throw new BoundUnavailable("Recursive affine3Dtrim wrapper.");
            if (curve is Geom_TrimmedCurve t)
            {
                RequireWrapper(t, side);
                using var basis = t.BasisCurve(); return Evaluate(basis, side, parameter, origin, direction, depth + 1);
            }
            return DirectionalBounds.Curve(curve, parameter, origin, direction).Range;
        }
        private static void RequireWrapper(Geom_TrimmedCurve t, AffineTrimSide side)
        {
            if (side.Edge.First < t.FirstParameter() || side.Edge.Last > t.LastParameter())
                throw new BoundUnavailable("Affine3Dtrim wrapper does not contain its actual native range.");
        }
        private static double Curves(Geom_Curve a, Geom_Curve b, AffineTrimSide sa, AffineTrimSide sb, BoundInterval q, BoundPose pose, int depth = 0)
        {
            if (depth > 16) throw new BoundUnavailable("Recursive affine3Dtrim wrapper.");
            if (a is Geom_TrimmedCurve at)
            { RequireWrapper(at, sa); using var basis = at.BasisCurve(); return Curves(basis, b, sa, sb, q, pose, depth + 1); }
            if (b is Geom_TrimmedCurve bt)
            { RequireWrapper(bt, sb); using var basis = bt.BasisCurve(); return Curves(a, basis, sa, sb, q, pose, depth + 1); }
            if (a is Geom_Line la && b is Geom_Line lb)
            {
                var pa = la.Position(); var pb = lb.Position();
                var da = BoundVector.From(pa.Direction) * I(sa.Sign); var db = BoundVector.From(pb.Direction) * I(sb.Sign);
                var oa = BoundVector.From(pa.Location) - da * sa.Origin.Enclose(); var ob = BoundVector.From(pb.Location) - db * sb.Origin.Enclose();
                return ((pose.Point(oa) - ob).Norm + I(q.AbsMax) * (pose.Vector(da) - db).Norm).Hi;
            }
            if (a is Geom_Circle ca && b is Geom_Circle cb)
            {
                (BoundVector cosine, BoundVector sine) Coefficients(Geom_Circle c, AffineTrimSide side)
                {
                    var p = c.Position(); var trig = IntervalTrig.SinCosPhase((-side.Origin.Signed(side.Sign)).Enclose());
                    var x = BoundVector.From(p.XDirection) * I(c.Radius()); var y = BoundVector.From(p.YDirection) * I(c.Radius());
                    return (x * trig.Cos + y * trig.Sin, (y * trig.Cos - x * trig.Sin) * I(side.Sign));
                }
                var x = Coefficients(ca, sa); var y = Coefficients(cb, sb);
                return ((pose.Point(BoundVector.From(ca.Position().Location)) - BoundVector.From(cb.Position().Location)).Norm
                    + (pose.Vector(x.cosine) - y.cosine).Norm + (pose.Vector(x.sine) - y.sine).Norm).Hi;
            }
            throw new BoundUnavailable("Affine3Dtrim mapped bounds support matching line/circle families only.");
        }
        internal static double Upper(IEnumerable<ManagedAffineTrimSpan> spans, BoundPose pose)
        {
            double upper = 0;
            foreach (var span in spans)
            {
                if (span.A.Axis == 0)
                {
                    upper = Math.Max(upper, TrimSpanBounds.Upper(new[] { new ManagedTrimSpan(span.A.Edge, span.B.Edge, span.First.ExactDouble(), span.Last.ExactDouble()) }, pose));
                    continue;
                }
                span.A.Edge.RequireEndpointCoverage(); span.B.Edge.RequireEndpointCoverage();
                var a = span.A.Edge.Curve3d; var b = span.B.Edge.Curve3d;
                if (a == null || b == null || !span.A.Edge.EdgeLocationIsIdentity || !span.B.Edge.EdgeLocationIsIdentity
                    || !span.A.Edge.Curve3dFirst.Equals(span.A.Edge.First) || !span.A.Edge.Curve3dLast.Equals(span.A.Edge.Last)
                    || !span.B.Edge.Curve3dFirst.Equals(span.B.Edge.First) || !span.B.Edge.Curve3dLast.Equals(span.B.Edge.Last))
                    throw new BoundUnavailable("Affine3Dtrim requires identical native/pcurve edge ranges and audited identity placements.");
                var q = Range(span.First, span.Last);
                upper = Math.Max(upper, Curves(a, b, span.A, span.B, q, pose));
                void Endpoints(ManagedAffineTrimSide side, ManagedAffineTrimSide other, ManagedCurve3d target, bool reverse)
                {
                    foreach (bool first in new[] { true, false })
                    {
                        var endpoint = side.Coordinate(first ? side.Edge.First : side.Edge.Last);
                        if (!endpoint.Equals(span.First) && !endpoint.Equals(span.Last)) continue;
                        bool hasV = first ? side.Edge.HasFirstVertex : side.Edge.HasLastVertex;
                        if (!hasV) throw new BoundUnavailable("Affine trim endpoint vertex missing.");
                        bool idLoc = first ? side.Edge.FirstVertexIdentityLocation : side.Edge.LastVertexIdentityLocation;
                        if (!idLoc) throw new BoundUnavailable("Affine trim vertex placement unaudited.");
                        var parameter = other.Parameter(endpoint);
                        var range = parameter.Enclose(); var zero = BoundVector.From(0, 0, 0);
                        var targetPoint = new BoundVector(
                            Evaluate(target, other, range, zero, BoundVector.From(1, 0, 0)),
                            Evaluate(target, other, range, zero, BoundVector.From(0, 1, 0)),
                            Evaluate(target, other, range, zero, BoundVector.From(0, 0, 1)));
                        var point = BoundVector.From(first ? side.Edge.FirstVertexPnt : side.Edge.LastVertexPnt);
                        upper = Math.Max(upper, (reverse ? point - pose.Point(targetPoint) : pose.Point(point) - targetPoint).Norm.Hi);
                    }
                }
                Endpoints(span.A, span.B, b, false); Endpoints(span.B, span.A, a, true);
            }
            return upper;
        }
        private static BoundInterval Evaluate(ManagedCurve3d curve, ManagedAffineTrimSide side, BoundInterval parameter, BoundVector origin, BoundVector direction, int depth = 0)
        {
            if (depth > 16 || curve.Kind == ManagedCurve3dKind.MaxDepthExceeded) throw new BoundUnavailable("Recursive affine3Dtrim wrapper.");
            if (curve.Kind == ManagedCurve3dKind.Trimmed)
            {
                RequireWrapper(curve, side);
                return Evaluate(curve.Basis, side, parameter, origin, direction, depth + 1);
            }
            return DirectionalBounds.Curve(curve, parameter, origin, direction).Range;
        }
        private static void RequireWrapper(ManagedCurve3d t, ManagedAffineTrimSide side)
        {
            if (side.Edge.First < t.WrapperFirst || side.Edge.Last > t.WrapperLast)
                throw new BoundUnavailable("Affine3Dtrim wrapper does not contain its actual native range.");
        }
        private static double Curves(ManagedCurve3d a, ManagedCurve3d b, ManagedAffineTrimSide sa, ManagedAffineTrimSide sb, BoundInterval q, BoundPose pose, int depth = 0)
        {
            if (depth > 16 || a.Kind == ManagedCurve3dKind.MaxDepthExceeded || b.Kind == ManagedCurve3dKind.MaxDepthExceeded)
                throw new BoundUnavailable("Recursive affine3Dtrim wrapper.");
            if (a.Kind == ManagedCurve3dKind.Trimmed)
            { RequireWrapper(a, sa); return Curves(a.Basis, b, sa, sb, q, pose, depth + 1); }
            if (b.Kind == ManagedCurve3dKind.Trimmed)
            { RequireWrapper(b, sb); return Curves(a, b.Basis, sa, sb, q, pose, depth + 1); }
            if (a.Kind == ManagedCurve3dKind.Line && b.Kind == ManagedCurve3dKind.Line)
            {
                var pa = a.LinePosition; var pb = b.LinePosition;
                var da = BoundVector.From(pa.Direction) * I(sa.Sign); var db = BoundVector.From(pb.Direction) * I(sb.Sign);
                var oa = BoundVector.From(pa.Location) - da * sa.Origin.Enclose(); var ob = BoundVector.From(pb.Location) - db * sb.Origin.Enclose();
                return ((pose.Point(oa) - ob).Norm + I(q.AbsMax) * (pose.Vector(da) - db).Norm).Hi;
            }
            if (a.Kind == ManagedCurve3dKind.Circle && b.Kind == ManagedCurve3dKind.Circle)
            {
                (BoundVector cosine, BoundVector sine) Coefficients(ManagedCurve3d c, ManagedAffineTrimSide side)
                {
                    var p = c.ConicPosition; var trig = IntervalTrig.SinCosPhase((-side.Origin.Signed(side.Sign)).Enclose());
                    var x = BoundVector.From(p.XDirection) * I(c.MajorRadius); var y = BoundVector.From(p.YDirection) * I(c.MajorRadius);
                    return (x * trig.Cos + y * trig.Sin, (y * trig.Cos - x * trig.Sin) * I(side.Sign));
                }
                var x = Coefficients(a, sa); var y = Coefficients(b, sb);
                return ((pose.Point(BoundVector.From(a.ConicPosition.Location)) - BoundVector.From(b.ConicPosition.Location)).Norm
                    + (pose.Vector(x.cosine) - y.cosine).Norm + (pose.Vector(x.sine) - y.sine).Norm).Hi;
            }
            throw new BoundUnavailable("Affine3Dtrim mapped bounds support matching line/circle families only.");
        }
    }
}
