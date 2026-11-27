using System;
using System.Collections.Generic;
using System.Linq;
using Macad.Occt;

namespace Tube.Cad
{
    internal sealed class TrimClosureConnection
    {
        public int LoopIndex { get; set; }
        public int OccurrenceIndex { get; set; }
        public bool Outer { get; set; }
        public bool? ExactLineEndpointsCoincident { get; set; }
        public double UGapUpper { get; set; }
        public double VGapUpper { get; set; }
        public double ImageChordUpperMm { get; set; }
        public double ConnectorUpperMm { get; set; }
        public double VertexResidualUpperMm { get; set; }
    }
    internal sealed class TrimClosureReport
    {
        public string MethodVersion => "p11f-trim-closure-1";
        public string ReferenceScope => "Stored oriented pcurve endpoints and virtual unreduced-UV connectors; excludes material semantics, full curve residual and repair/reference cost";
        public string UUnit { get; internal set; }
        public string VUnit { get; internal set; }
        public bool Complete { get; internal set; }
        public string Reason { get; internal set; }
        public int Loops { get; internal set; }
        public int EdgeOccurrences { get; internal set; }
        public int SeamOccurrences { get; internal set; }
        public double? MaxConnectorUpperMm { get; internal set; }
        public double? TotalConnectorUpperMm { get; internal set; }
        public double? MaxVertexResidualUpperMm { get; internal set; }
        public double? MaterialUpperBoundMm => null;
        public double? ReferenceCostUpperBoundMm => null;
        public bool RepairApplied => false;
        public List<TrimClosureConnection> Connections { get; } = new List<TrimClosureConnection>();
    }
    internal static class TrimClosureAudit
    {
        private static BoundInterval I(double x) => BoundInterval.Exact(x);
        private sealed class Endpoint
        {
            internal UvEnclosure Uv;
            internal ExactTrimParameter? U, V;
        }
        internal static TrimClosureReport Analyze(TopoDS_Face face)
        {
            var result = new TrimClosureReport();
            var wires = PartitionTopology.Children(face);
            try
            {
                using var location = new TopLoc_Location(); using var surface = BRep_Tool.Surface(face, location);
                if (!location.IsIdentity() || !(surface is Geom_Plane || surface is Geom_CylindricalSurface || surface is Geom_ToroidalSurface))
                    throw new BoundUnavailable("Closure audit supports identity-placed plane/cylinder/torus representations only.");
                result.UUnit = surface is Geom_Plane ? "mm" : "rad";
                result.VUnit = surface is Geom_ToroidalSurface ? "rad" : "mm";
                if (wires.Count == 0 || wires.Count > 4096) throw new BoundUnavailable("Closure audit wire coverage/work guard.");
                using var outer = BRepTools.OuterWire(face);
                if (wires.Count(w => w.IsSame(outer)) != 1) throw new BoundUnavailable("Closure audit requires a unique native outer wire.");
                double max = 0, maxVertex = 0; var total = I(0);
                foreach (var item in wires)
                {
                    if (item.ShapeType() != TopAbs_ShapeEnum.WIRE) throw new BoundUnavailable("Unexpected non-wire face child.");
                    int loop = result.Loops++; bool isOuter = item.IsSame(outer);
                    using var wire = item.ToWire(); var children = PartitionTopology.Children(wire);
                    var ordered = new List<TopoDS_Edge>();
                    try
                    {
                        if (children.Count == 0 || result.EdgeOccurrences + children.Count > 4096) throw new BoundUnavailable("Closure audit edge coverage/work guard.");
                        var used = new HashSet<int>();
                        using (var explorer = new BRepTools_WireExplorer(wire, face))
                        for (; explorer.More(); explorer.Next())
                        {
                            if (ordered.Count >= children.Count) throw new BoundUnavailable("Repeated/incomplete closure traversal.");
                            var edge = explorer.Current(); ordered.Add(edge);
                            var hits = Enumerable.Range(0, children.Count).Where(i => !used.Contains(i) && edge.IsEqual(children[i])).ToArray();
                            if (hits.Length != 1) throw new BoundUnavailable("Closure traversal lacks a unique oriented child occurrence.");
                            used.Add(hits[0]);
                            TrimSpanBounds.RequireEndpointCoverage(edge);
                            if (BRep_Tool.Degenerated(edge) || edge.Orientation() != TopAbs_Orientation.FORWARD && edge.Orientation() != TopAbs_Orientation.REVERSED)
                                throw new BoundUnavailable("Degenerate or unoriented closure edge.");
                            if (BRep_Tool.IsClosed(edge, face)) result.SeamOccurrences++;
                        }
                        if (used.Count != children.Count) throw new BoundUnavailable("Wire explorer omitted edge occurrences; no partial closure proof.");
                        result.EdgeOccurrences += ordered.Count;
                        for (int i = 0; i < ordered.Count; i++)
                        {
                            var a = ordered[i]; var b = ordered[(i + 1) % ordered.Count];
                            using var end = TopExp.LastVertex(a, true); using var start = TopExp.FirstVertex(b, true);
                            if (end == null || start == null || end.IsNull() || start.IsNull() || !end.IsSame(start))
                                throw new BoundUnavailable("Wire endpoints do not close at the identical native vertex.");
                            using var vertexLocation = end.Location();
                            if (!vertexLocation.IsIdentity()) throw new BoundUnavailable("Closure vertex location arithmetic unaudited.");
                            var p = Point(a, face, false); var q = Point(b, face, true);
                            var x = Lift(surface, p.Uv); var y = Lift(surface, q.Uv); var vertex = BoundVector.From(BRep_Tool.Pnt(end));
                            double cost = ConnectorUpper(surface, p.Uv, q.Uv);
                            double residual = Math.Max((x - vertex).Norm.Hi, (y - vertex).Norm.Hi);
                            result.Connections.Add(new TrimClosureConnection {
                                LoopIndex = loop, OccurrenceIndex = i, Outer = isOuter,
                                ExactLineEndpointsCoincident = p.U.HasValue && q.U.HasValue ? p.U.Value.Equals(q.U.Value) && p.V.Value.Equals(q.V.Value) : (bool?)null,
                                UGapUpper = (p.Uv.U - q.Uv.U).AbsMax, VGapUpper = (p.Uv.V - q.Uv.V).AbsMax,
                                ImageChordUpperMm = (x - y).Norm.Hi, ConnectorUpperMm = cost, VertexResidualUpperMm = residual });
                            max = Math.Max(max, cost); maxVertex = Math.Max(maxVertex, residual); total += I(cost);
                        }
                    }
                    finally { foreach (var edge in ordered) edge.Dispose(); PartitionTopology.Dispose(children); }
                }
                result.Complete = true; result.MaxConnectorUpperMm = max; result.TotalConnectorUpperMm = total.Hi; result.MaxVertexResidualUpperMm = maxVertex;
            }
            catch (BoundUnavailable e) { result.Reason = e.Message; }
            finally { PartitionTopology.Dispose(wires); }
            return result;
        }
        private static Endpoint Point(TopoDS_Edge edge, TopoDS_Face face, bool first)
        {
            double f = 0, l = 0; bool stored = false;
            using var curve = BRep_Tool.CurveOnSurface(edge, face, ref f, ref l, ref stored);
            if (!stored || curve == null || !double.IsFinite(f) || !double.IsFinite(l) || f >= l)
                throw new BoundUnavailable("Closure audit requires a stored finite positive pcurve range.");
            bool forward = edge.Orientation() == TopAbs_Orientation.FORWARD;
            double parameter = first == forward ? f : l;
            return Evaluate(curve, parameter);
        }
        private static Endpoint Evaluate(Geom2d_Curve curve, double parameter, int depth = 0)
        {
            if (depth > 16) throw new BoundUnavailable("Recursive closure pcurve wrapper.");
            if (curve is Geom2d_TrimmedCurve t)
            {
                if (parameter < t.FirstParameter() || parameter > t.LastParameter()) throw new BoundUnavailable("Closure endpoint outside stored pcurve wrapper.");
                using var basis = t.BasisCurve(); return Evaluate(basis, parameter, depth + 1);
            }
            if (curve is Geom2d_Line line)
            {
                var a = line.Position(); var exactParameter = ExactTrimParameter.From(parameter);
                var u = ExactTrimParameter.From(a.Location.X) + ExactTrimParameter.From(a.Direction.X) * exactParameter;
                var v = ExactTrimParameter.From(a.Location.Y) + ExactTrimParameter.From(a.Direction.Y) * exactParameter;
                return new Endpoint { U = u, V = v, Uv = new UvEnclosure(u.Enclose(), v.Enclose()) };
            }
            if (curve is Geom2d_BezierCurve && (parameter < 0 || parameter > 1)) throw new BoundUnavailable("Closure Bezier endpoint continuation unsupported.");
            if (curve is Geom2d_BSplineCurve spline && (spline.IsPeriodic() || parameter < spline.Knot(spline.FirstUKnotIndex()) || parameter > spline.Knot(spline.LastUKnotIndex())))
                throw new BoundUnavailable("Closure periodic/continued spline endpoint unsupported.");
            var range = I(parameter);
            return new Endpoint { Uv = new UvEnclosure(DirectionalBounds.Pcurve(curve, range, I(0), I(1), I(0), refineSpline: false),
                DirectionalBounds.Pcurve(curve, range, I(0), I(0), I(1), refineSpline: false)) };
        }
        private static BoundVector Lift(Geom_Surface surface, UvEnclosure uv)
        {
            if (surface is Geom_Plane plane)
            { var a = plane.Position(); return BoundVector.From(a.Location) + BoundVector.From(a.XDirection) * uv.U + BoundVector.From(a.YDirection) * uv.V; }
            if (surface is Geom_CylindricalSurface cylinder)
            {
                var a = cylinder.Position(); var trig = IntervalTrig.SinCosPhase(uv.U);
                return BoundVector.From(a.Location) + (BoundVector.From(a.XDirection) * trig.Cos + BoundVector.From(a.YDirection) * trig.Sin) * I(cylinder.Radius()) + BoundVector.From(a.Direction) * uv.V;
            }
            if (surface is Geom_ToroidalSurface torus)
            {
                var a = torus.Position(); var u = IntervalTrig.SinCosPhase(uv.U); var v = IntervalTrig.SinCosPhase(uv.V);
                return BoundVector.From(a.Location) + (BoundVector.From(a.XDirection) * u.Cos + BoundVector.From(a.YDirection) * u.Sin) * (I(torus.MajorRadius()) + I(torus.MinorRadius()) * v.Cos)
                    + BoundVector.From(a.Direction) * I(torus.MinorRadius()) * v.Sin;
            }
            throw new BoundUnavailable("Unsupported closure support lift.");
        }
        internal static double ConnectorUpper(Geom_Surface surface, UvEnclosure p, UvEnclosure q)
        {
            var du = I((p.U - q.U).AbsMax); var dv = I((p.V - q.V).AbsMax);
            if (surface is Geom_Plane plane)
            { var a = plane.Position(); return (BoundVector.From(a.XDirection).Norm * du + BoundVector.From(a.YDirection).Norm * dv).Hi; }
            if (surface is Geom_CylindricalSurface cylinder)
            { var a = cylinder.Position(); return (I(cylinder.Radius()) * (BoundVector.From(a.XDirection).Norm + BoundVector.From(a.YDirection).Norm) * du + BoundVector.From(a.Direction).Norm * dv).Hi; }
            if (surface is Geom_ToroidalSurface torus)
            {
                var a = torus.Position(); var xy = BoundVector.From(a.XDirection).Norm + BoundVector.From(a.YDirection).Norm;
                return ((I(torus.MajorRadius()) + I(torus.MinorRadius())) * xy * du + I(torus.MinorRadius()) * (xy + BoundVector.From(a.Direction).Norm) * dv).Hi;
            }
            throw new BoundUnavailable("Unsupported closure connector derivative bound.");
        }
        internal static TrimClosureReport Analyze(ManagedFaceSnapshot face)
        {
            var result = new TrimClosureReport();
            try
            {
                if (!face.HasIdentitySurface || face.Surface == null
                    || (face.Surface.Kind != ManagedSurfaceKind.Plane && face.Surface.Kind != ManagedSurfaceKind.Cylinder && face.Surface.Kind != ManagedSurfaceKind.Torus))
                    throw new BoundUnavailable("Closure audit supports identity-placed plane/cylinder/torus representations only.");
                result.UUnit = face.Surface.Kind == ManagedSurfaceKind.Plane ? "mm" : "rad";
                result.VUnit = face.Surface.Kind == ManagedSurfaceKind.Torus ? "rad" : "mm";
                if (face.RawWireCount == 0 || face.RawWireCount > 4096) throw new BoundUnavailable("Closure audit wire coverage/work guard.");
                if (face.UniqueOuterWireCount != 1) throw new BoundUnavailable("Closure audit requires a unique native outer wire.");
                double max = 0, maxVertex = 0; var total = I(0);
                foreach (var wire in face.Wires)
                {
                    if (!wire.IsWireShape) throw new BoundUnavailable("Unexpected non-wire face child.");
                    int loop = result.Loops++; bool isOuter = wire.IsOuter;
                    if (wire.ChildrenCount == 0 || result.EdgeOccurrences + wire.ChildrenCount > 4096)
                        throw new BoundUnavailable("Closure audit edge coverage/work guard.");
                    var ordered = new List<ManagedExplorerStep>(wire.ChildrenCount);
                    var used = new HashSet<int>();
                    foreach (var step in wire.Steps)
                    {
                        if (ordered.Count >= wire.ChildrenCount) throw new BoundUnavailable("Repeated/incomplete closure traversal.");
                        ordered.Add(step);
                        var hits = step.MatchingChildIndices.Where(i => !used.Contains(i)).ToArray();
                        if (hits.Length != 1) throw new BoundUnavailable("Closure traversal lacks a unique oriented child occurrence.");
                        used.Add(hits[0]);
                        var edge = step.RequireEdge();
                        edge.RequireEndpointCoverage();
                        if (edge.IsDegenerated || edge.EdgeOrientation != TopAbs_Orientation.FORWARD && edge.EdgeOrientation != TopAbs_Orientation.REVERSED)
                            throw new BoundUnavailable("Degenerate or unoriented closure edge.");
                        if (edge.IsClosedOnFace) result.SeamOccurrences++;
                    }
                    if (used.Count != wire.ChildrenCount) throw new BoundUnavailable("Wire explorer omitted edge occurrences; no partial closure proof.");
                    result.EdgeOccurrences += ordered.Count;
                    for (int i = 0; i < ordered.Count; i++)
                    {
                        var a = ordered[i]; var b = ordered[(i + 1) % ordered.Count];
                        if (a.OrientedLastVertexId <= 0 || b.OrientedFirstVertexId <= 0 || a.OrientedLastVertexId != b.OrientedFirstVertexId)
                            throw new BoundUnavailable("Wire endpoints do not close at the identical native vertex.");
                        if (!a.OrientedLastVertexIdentityLoc) throw new BoundUnavailable("Closure vertex location arithmetic unaudited.");
                        var p = Point(a.RequireEdge(), false); var q = Point(b.RequireEdge(), true);
                        var x = Lift(face.Surface, p.Uv); var y = Lift(face.Surface, q.Uv); var vertex = BoundVector.From(a.OrientedLastVertexPnt);
                        double cost = ConnectorUpper(face.Surface, p.Uv, q.Uv);
                        double residual = Math.Max((x - vertex).Norm.Hi, (y - vertex).Norm.Hi);
                        result.Connections.Add(new TrimClosureConnection
                        {
                            LoopIndex = loop,
                            OccurrenceIndex = i,
                            Outer = isOuter,
                            ExactLineEndpointsCoincident = p.U.HasValue && q.U.HasValue ? p.U.Value.Equals(q.U.Value) && p.V.Value.Equals(q.V.Value) : (bool?)null,
                            UGapUpper = (p.Uv.U - q.Uv.U).AbsMax,
                            VGapUpper = (p.Uv.V - q.Uv.V).AbsMax,
                            ImageChordUpperMm = (x - y).Norm.Hi,
                            ConnectorUpperMm = cost,
                            VertexResidualUpperMm = residual
                        });
                        max = Math.Max(max, cost); maxVertex = Math.Max(maxVertex, residual); total += I(cost);
                    }
                }
                result.Complete = true; result.MaxConnectorUpperMm = max; result.TotalConnectorUpperMm = total.Hi; result.MaxVertexResidualUpperMm = maxVertex;
            }
            catch (BoundUnavailable e) { result.Reason = e.Message; }
            return result;
        }
        private static Endpoint Point(ManagedTrimEdge edge, bool first)
        {
            if (!edge.ProjectionStored || edge.Curve == null || !double.IsFinite(edge.First) || !double.IsFinite(edge.Last) || edge.First >= edge.Last)
                throw new BoundUnavailable("Closure audit requires a stored finite positive pcurve range.");
            bool forward = edge.EdgeOrientation == TopAbs_Orientation.FORWARD;
            double parameter = first == forward ? edge.First : edge.Last;
            return Evaluate(edge.Curve, parameter);
        }
        private static Endpoint Evaluate(ManagedPcurve curve, double parameter, int depth = 0)
        {
            if (depth > 16 || curve.Kind == ManagedPcurveKind.MaxDepthExceeded) throw new BoundUnavailable("Recursive closure pcurve wrapper.");
            if (curve.Kind == ManagedPcurveKind.Trimmed)
            {
                if (parameter < curve.WrapperFirst || parameter > curve.WrapperLast) throw new BoundUnavailable("Closure endpoint outside stored pcurve wrapper.");
                return Evaluate(curve.Basis, parameter, depth + 1);
            }
            if (curve.Kind == ManagedPcurveKind.Line)
            {
                var a = curve.LinePosition; var exactParameter = ExactTrimParameter.From(parameter);
                var u = ExactTrimParameter.From(a.Location.X) + ExactTrimParameter.From(a.Direction.X) * exactParameter;
                var v = ExactTrimParameter.From(a.Location.Y) + ExactTrimParameter.From(a.Direction.Y) * exactParameter;
                return new Endpoint { U = u, V = v, Uv = new UvEnclosure(u.Enclose(), v.Enclose()) };
            }
            if (curve.Kind == ManagedPcurveKind.Bezier && (parameter < 0 || parameter > 1))
                throw new BoundUnavailable("Closure Bezier endpoint continuation unsupported.");
            if (curve.Kind == ManagedPcurveKind.BSpline && (curve.IsPeriodic || parameter < curve.FirstKnot || parameter > curve.LastKnot))
                throw new BoundUnavailable("Closure periodic/continued spline endpoint unsupported.");
            var range = I(parameter);
            return new Endpoint
            {
                Uv = new UvEnclosure(
                    DirectionalBounds.Pcurve(curve, range, I(0), I(1), I(0), refineSpline: false),
                    DirectionalBounds.Pcurve(curve, range, I(0), I(0), I(1), refineSpline: false))
            };
        }
        private static BoundVector Lift(ManagedSurface surface, UvEnclosure uv)
        {
            if (surface.Kind == ManagedSurfaceKind.Plane)
            { var a = surface.Position; return BoundVector.From(a.Location) + BoundVector.From(a.XDirection) * uv.U + BoundVector.From(a.YDirection) * uv.V; }
            if (surface.Kind == ManagedSurfaceKind.Cylinder)
            {
                var a = surface.Position; var trig = IntervalTrig.SinCosPhase(uv.U);
                return BoundVector.From(a.Location) + (BoundVector.From(a.XDirection) * trig.Cos + BoundVector.From(a.YDirection) * trig.Sin) * I(surface.Radius) + BoundVector.From(a.Direction) * uv.V;
            }
            if (surface.Kind == ManagedSurfaceKind.Torus)
            {
                var a = surface.Position; var u = IntervalTrig.SinCosPhase(uv.U); var v = IntervalTrig.SinCosPhase(uv.V);
                return BoundVector.From(a.Location) + (BoundVector.From(a.XDirection) * u.Cos + BoundVector.From(a.YDirection) * u.Sin) * (I(surface.MajorRadius) + I(surface.MinorRadius) * v.Cos)
                    + BoundVector.From(a.Direction) * I(surface.MinorRadius) * v.Sin;
            }
            throw new BoundUnavailable("Unsupported closure support lift.");
        }
        internal static double ConnectorUpper(ManagedSurface surface, UvEnclosure p, UvEnclosure q)
        {
            var du = I((p.U - q.U).AbsMax); var dv = I((p.V - q.V).AbsMax);
            if (surface.Kind == ManagedSurfaceKind.Plane)
            { var a = surface.Position; return (BoundVector.From(a.XDirection).Norm * du + BoundVector.From(a.YDirection).Norm * dv).Hi; }
            if (surface.Kind == ManagedSurfaceKind.Cylinder)
            { var a = surface.Position; return (I(surface.Radius) * (BoundVector.From(a.XDirection).Norm + BoundVector.From(a.YDirection).Norm) * du + BoundVector.From(a.Direction).Norm * dv).Hi; }
            if (surface.Kind == ManagedSurfaceKind.Torus)
            {
                var a = surface.Position; var xy = BoundVector.From(a.XDirection).Norm + BoundVector.From(a.YDirection).Norm;
                return ((I(surface.MajorRadius) + I(surface.MinorRadius)) * xy * du + I(surface.MinorRadius) * (xy + BoundVector.From(a.Direction).Norm) * dv).Hi;
            }
            throw new BoundUnavailable("Unsupported closure connector derivative bound.");
        }
    }
}
