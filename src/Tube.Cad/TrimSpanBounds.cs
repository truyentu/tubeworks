using System;
using System.Collections.Generic;
using System.Linq;
using Macad.Occt;

namespace Tube.Cad
{
    internal static class TrimSpanBounds
    {
        internal static double Upper(IEnumerable<TrimSpan> spans, BoundPose pose)
        {
            double upper = 0;
            foreach (var span in spans)
            {
                RequireEndpointCoverage(span.A.Edge); RequireEndpointCoverage(span.B.Edge);
                double af = 0, al = 0, bf = 0, bl = 0;
                using var aLocation = new TopLoc_Location(); using var bLocation = new TopLoc_Location();
                using var a = BRep_Tool.Curve(span.A.Edge, aLocation, ref af, ref al);
                using var b = BRep_Tool.Curve(span.B.Edge, bLocation, ref bf, ref bl);
                if (a == null || b == null || !aLocation.IsIdentity() || !bLocation.IsIdentity()
                    || !af.Equals(span.A.First) || !al.Equals(span.A.Last) || !bf.Equals(span.B.First) || !bl.Equals(span.B.Last))
                    throw new BoundUnavailable("Complete exact trim span coverage requires identical pcurve/3Dcurve ranges and audited placements.");
                var range = new BoundInterval(span.First, span.Last);
                upper = Math.Max(upper, Curve(a, b, range, pose));
                // A new split vertex is an interior boundary point on the other
                // side, not a corresponding old vertex. Bound both directions.
                if (span.First.Equals(span.A.First)) upper = Math.Max(upper, Vertex(span.A, true, b, span.First, pose, false));
                if (span.Last.Equals(span.A.Last)) upper = Math.Max(upper, Vertex(span.A, false, b, span.Last, pose, false));
                if (span.First.Equals(span.B.First)) upper = Math.Max(upper, Vertex(span.B, true, a, span.First, pose, true));
                if (span.Last.Equals(span.B.Last)) upper = Math.Max(upper, Vertex(span.B, false, a, span.Last, pose, true));
            }
            return upper;
        }
        internal static void RequireEndpointCoverage(TopoDS_Edge edge)
        {
            var children = PartitionTopology.Children(edge);
            try
            {
                using var first = TopExp.FirstVertex(edge, false); using var last = TopExp.LastVertex(edge, false);
                if (children.Count != 2 || first == null || last == null || first.IsNull() || last.IsNull()
                    || children.Any(v => v.ShapeType() != TopAbs_ShapeEnum.VERTEX || v.Orientation() != TopAbs_Orientation.FORWARD && v.Orientation() != TopAbs_Orientation.REVERSED
                        || !v.IsSame(first) && !v.IsSame(last)))
                    throw new BoundUnavailable("Trim span stored-vertex coverage supports only two endpoint occurrences; interior or unexplained vertices require a separate bound.");
            }
            finally { PartitionTopology.Dispose(children); }
        }
        private static double Curve(Geom_Curve a, Geom_Curve b, BoundInterval range, BoundPose pose, int depth = 0)
        {
            if (depth > 16) throw new BoundUnavailable("Recursive3Dtrim restriction.");
            if (a is Geom_TrimmedCurve at)
            {
                if (range.Lo < at.FirstParameter() || range.Hi > at.LastParameter()) throw new BoundUnavailable("3Dtrim wrapper does not contain the span.");
                using var basis = at.BasisCurve(); return Curve(basis, b, range, pose, depth + 1);
            }
            if (b is Geom_TrimmedCurve bt)
            {
                if (range.Lo < bt.FirstParameter() || range.Hi > bt.LastParameter()) throw new BoundUnavailable("3Dtrim wrapper does not contain the span.");
                using var basis = bt.BasisCurve(); return Curve(a, basis, range, pose, depth + 1);
            }
            return RepresentationBounds.Curve(a, b, range, pose);
        }
        private static double Vertex(TrimEdge edge, bool first, Geom_Curve other, double parameter, BoundPose pose, bool reverse)
        {
            using var vertex = first ? TopExp.FirstVertex(edge.Edge, false) : TopExp.LastVertex(edge.Edge, false);
            if (vertex == null || vertex.IsNull()) throw new BoundUnavailable("Trim span endpoint vertex missing.");
            using var location = vertex.Location();
            if (!location.IsIdentity()) throw new BoundUnavailable("Trim span vertex location arithmetic unaudited.");
            var point = BoundVector.From(BRep_Tool.Pnt(vertex));
            var zero = BoundVector.From(0, 0, 0); var t = BoundInterval.Exact(parameter);
            var target = new BoundVector(DirectionalBounds.Curve(other, t, zero, BoundVector.From(1, 0, 0)).Range,
                DirectionalBounds.Curve(other, t, zero, BoundVector.From(0, 1, 0)).Range,
                DirectionalBounds.Curve(other, t, zero, BoundVector.From(0, 0, 1)).Range);
            return (reverse ? point - pose.Point(target) : pose.Point(point) - target).Norm.Hi;
        }
        internal static double Upper(IEnumerable<ManagedTrimSpan> spans, BoundPose pose)
        {
            double upper = 0;
            foreach (var span in spans)
            {
                span.A.RequireEndpointCoverage(); span.B.RequireEndpointCoverage();
                var a = span.A.Curve3d; var b = span.B.Curve3d;
                if (a == null || b == null || !span.A.EdgeLocationIsIdentity || !span.B.EdgeLocationIsIdentity
                    || !span.A.Curve3dFirst.Equals(span.A.First) || !span.A.Curve3dLast.Equals(span.A.Last)
                    || !span.B.Curve3dFirst.Equals(span.B.First) || !span.B.Curve3dLast.Equals(span.B.Last))
                    throw new BoundUnavailable("Complete exact trim span coverage requires identical pcurve/3Dcurve ranges and audited placements.");
                var range = new BoundInterval(span.First, span.Last);
                upper = Math.Max(upper, Curve(a, b, range, pose));
                if (span.First.Equals(span.A.First)) upper = Math.Max(upper, Vertex(span.A, true, b, span.First, pose, false));
                if (span.Last.Equals(span.A.Last)) upper = Math.Max(upper, Vertex(span.A, false, b, span.Last, pose, false));
                if (span.First.Equals(span.B.First)) upper = Math.Max(upper, Vertex(span.B, true, a, span.First, pose, true));
                if (span.Last.Equals(span.B.Last)) upper = Math.Max(upper, Vertex(span.B, false, a, span.Last, pose, true));
            }
            return upper;
        }
        private static double Curve(ManagedCurve3d a, ManagedCurve3d b, BoundInterval range, BoundPose pose, int depth = 0)
        {
            if (depth > 16 || a.Kind == ManagedCurve3dKind.MaxDepthExceeded || b.Kind == ManagedCurve3dKind.MaxDepthExceeded)
                throw new BoundUnavailable("Recursive3Dtrim restriction.");
            if (a.Kind == ManagedCurve3dKind.Trimmed)
            {
                if (range.Lo < a.WrapperFirst || range.Hi > a.WrapperLast) throw new BoundUnavailable("3Dtrim wrapper does not contain the span.");
                return Curve(a.Basis, b, range, pose, depth + 1);
            }
            if (b.Kind == ManagedCurve3dKind.Trimmed)
            {
                if (range.Lo < b.WrapperFirst || range.Hi > b.WrapperLast) throw new BoundUnavailable("3Dtrim wrapper does not contain the span.");
                return Curve(a, b.Basis, range, pose, depth + 1);
            }
            return RepresentationBounds.Curve(a, b, range, pose);
        }
        private static double Vertex(ManagedTrimEdge edge, bool first, ManagedCurve3d other, double parameter, BoundPose pose, bool reverse)
        {
            bool hasV = first ? edge.HasFirstVertex : edge.HasLastVertex;
            if (!hasV) throw new BoundUnavailable("Trim span endpoint vertex missing.");
            bool idLoc = first ? edge.FirstVertexIdentityLocation : edge.LastVertexIdentityLocation;
            if (!idLoc) throw new BoundUnavailable("Trim span vertex location arithmetic unaudited.");
            var point = BoundVector.From(first ? edge.FirstVertexPnt : edge.LastVertexPnt);
            var zero = BoundVector.From(0, 0, 0); var t = BoundInterval.Exact(parameter);
            var target = new BoundVector(
                DirectionalBounds.Curve(other, t, zero, BoundVector.From(1, 0, 0)).Range,
                DirectionalBounds.Curve(other, t, zero, BoundVector.From(0, 1, 0)).Range,
                DirectionalBounds.Curve(other, t, zero, BoundVector.From(0, 0, 1)).Range);
            return (reverse ? point - pose.Point(target) : pose.Point(point) - target).Norm.Hi;
        }
    }
}
