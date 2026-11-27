using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Macad.Occt;

namespace Tube.Cad
{
    internal static class PlanarNativeExact
    {
        private static BoundInterval I(double x) => BoundInterval.Exact(x);

        internal static bool TryAdopt(TopoDS_Face source, out double costMm, out string reason)
        {
            if (TryAdopt(source, new string('0', 64), 0.005, out var report, out reason))
            {
                costMm = report.AcceptedRepairUpperMm ?? 0.0;
                return true;
            }
            costMm = 0.0;
            return false;
        }

        internal static bool TryAdopt(
            TopoDS_Face source,
            string sourceSha256,
            double maximumRepairMm,
            out NativeRepairReport report,
            out string reason)
        {
            report = null;
            reason = null;

            if (source == null || source.IsNull())
            {
                reason = "Null face";
                return false;
            }

            if (!double.IsFinite(maximumRepairMm) || maximumRepairMm < 0)
            {
                reason = "Invalid maximum planar adoption guard";
                return false;
            }

            if (source.Orientation() != TopAbs_Orientation.FORWARD &&
                source.Orientation() != TopAbs_Orientation.REVERSED)
            {
                reason = "Unoriented planar face";
                return false;
            }

            string beforeFingerprint = PartitionTopology.Fingerprint(source);
            var wires = PartitionTopology.Children(source);
            try
            {
                using var location = new TopLoc_Location();
                using var support = BRep_Tool.Surface(source, location);

                if (!location.IsIdentity())
                {
                    reason = "Planar face with non-identity location (placement arithmetic not audited)";
                    return false;
                }

                if (!(support is Geom_Plane plane))
                {
                    reason = "Not a planar surface";
                    return false;
                }

                if (wires.Count == 0 || wires.Count > 4096)
                {
                    reason = "Planar wire coverage/work guard";
                    return false;
                }

                using var outer = BRepTools.OuterWire(source);
                if (wires.Count(w => w.IsSame(outer)) != 1)
                {
                    reason = "Planar adoption requires a unique outer wire";
                    return false;
                }

                int loopCount = 0;
                int edgeOccurrences = 0;
                int generatedOccurrences = 0;
                double maxConnectorMm = 0.0;
                double maxVertexResidualMm = 0.0;
                double maxCurveLiftMm = 0.0;

                foreach (var item in wires)
                {
                    if (item.ShapeType() != TopAbs_ShapeEnum.WIRE)
                    {
                        reason = "Unexpected non-wire child on planar face";
                        return false;
                    }

                    loopCount++;
                    using var wire = item.ToWire();
                    var children = PartitionTopology.Children(wire);
                    var ordered = new List<TopoDS_Edge>();
                    try
                    {
                        if (children.Count == 0 || edgeOccurrences + children.Count > 4096)
                        {
                            reason = "Planar loop edge coverage/work guard";
                            return false;
                        }

                        var used = new HashSet<int>();
                        using (var explorer = new BRepTools_WireExplorer(wire, source))
                        {
                            for (; explorer.More(); explorer.Next())
                            {
                                if (ordered.Count >= children.Count)
                                {
                                    reason = "Repeated traversal in planar wire explorer";
                                    return false;
                                }
                                var edge = explorer.Current();
                                ordered.Add(edge);
                                var hits = Enumerable.Range(0, children.Count)
                                    .Where(idx => !used.Contains(idx) && edge.IsEqual(children[idx]))
                                    .ToArray();
                                if (hits.Length != 1)
                                {
                                    reason = "Planar wire traversal lacks unique oriented child occurrence";
                                    return false;
                                }
                                used.Add(hits[0]);
                                TrimSpanBounds.RequireEndpointCoverage(edge);
                                if (BRep_Tool.Degenerated(edge) ||
                                    (edge.Orientation() != TopAbs_Orientation.FORWARD && edge.Orientation() != TopAbs_Orientation.REVERSED))
                                {
                                    reason = "Degenerate or unoriented planar trim edge";
                                    return false;
                                }
                            }
                        }

                        if (used.Count != children.Count)
                        {
                            reason = "Planar wire explorer omitted edge occurrences";
                            return false;
                        }

                        edgeOccurrences += ordered.Count;

                        for (int i = 0; i < ordered.Count; i++)
                        {
                            var edge = ordered[i];
                            double f = 0, l = 0;
                            bool stored = false;
                            using var pcurve = BRep_Tool.CurveOnSurface(edge, source, ref f, ref l, ref stored);
                            if (pcurve == null || !double.IsFinite(f) || !double.IsFinite(l) || f >= l)
                            {
                                reason = "Planar trim edge lacks finite increasing pcurve range";
                                return false;
                            }
                            if (!stored)
                                generatedOccurrences++;

                            double edgeLiftMm = BoundEdgeLiftUpper(plane, pcurve, edge, f, l);
                            maxCurveLiftMm = Math.Max(maxCurveLiftMm, edgeLiftMm);

                            var nextEdge = ordered[(i + 1) % ordered.Count];
                            using var endVertex = TopExp.LastVertex(edge, true);
                            using var startVertex = TopExp.FirstVertex(nextEdge, true);
                            if (endVertex == null || startVertex == null || endVertex.IsNull() || startVertex.IsNull() || !endVertex.IsSame(startVertex))
                            {
                                reason = "Planar wire endpoints do not close at identical native vertex";
                                return false;
                            }
                            using var vertexLoc = endVertex.Location();
                            if (!vertexLoc.IsIdentity())
                            {
                                reason = "Planar vertex location arithmetic not audited";
                                return false;
                            }

                            double nf = 0, nl = 0;
                            bool nStored = false;
                            using var nextPcurve = BRep_Tool.CurveOnSurface(nextEdge, source, ref nf, ref nl, ref nStored);
                            if (nextPcurve == null || !double.IsFinite(nf) || !double.IsFinite(nl) || nf >= nl)
                            {
                                reason = "Next planar trim edge lacks finite increasing pcurve range";
                                return false;
                            }

                            bool aForward = edge.Orientation() == TopAbs_Orientation.FORWARD;
                            bool bForward = nextEdge.Orientation() == TopAbs_Orientation.FORWARD;
                            var pUv = EvaluateEndpointUv(pcurve, aForward ? l : f);
                            var qUv = EvaluateEndpointUv(nextPcurve, bForward ? nf : nl);

                            double connectorMm = TrimClosureAudit.ConnectorUpper(plane, pUv, qUv);
                            var vertex3d = BoundVector.From(BRep_Tool.Pnt(endVertex));
                            var liftedP = LiftPlane(plane, pUv);
                            var liftedQ = LiftPlane(plane, qUv);
                            double vertexResidualMm = Math.Max((liftedP - vertex3d).Norm.Hi, (liftedQ - vertex3d).Norm.Hi);

                            maxConnectorMm = Math.Max(maxConnectorMm, connectorMm);
                            maxVertexResidualMm = Math.Max(maxVertexResidualMm, vertexResidualMm);
                        }
                    }
                    finally
                    {
                        foreach (var edge in ordered)
                            edge.Dispose();
                        PartitionTopology.Dispose(children);
                    }
                }

                double totalUpperMm = Math.Max(maxCurveLiftMm, Math.Max(maxConnectorMm, maxVertexResidualMm));
                if (!double.IsFinite(totalUpperMm) || totalUpperMm > maximumRepairMm)
                {
                    reason = string.Format(
                        CultureInfo.InvariantCulture,
                        "Planar boundary/projection upper bound {0:F6} mm exceeds maximum guard {1:F6} mm",
                        totalUpperMm,
                        maximumRepairMm);
                    return false;
                }

                string afterFingerprint = PartitionTopology.Fingerprint(source);
                if (afterFingerprint != beforeFingerprint)
                {
                    reason = "Planar adoption check mutated source face";
                    return false;
                }

                bool exactZero = totalUpperMm == 0.0;
                report = new NativeRepairReport
                {
                    Contract = exactZero ? "NativeExact-1" : "NativeBoundedPlanarClosure-1",
                    ReferenceScope = exactZero
                        ? "Direct acceptance of planar geometry with verified exact closure and 3D curve lift"
                        : "Single native planar face with interval-audited wire closure, vertex residual and full-curve 3D lift (Line/Conic/Bezier/BSpline)",
                    Complete = true,
                    Reason = exactZero
                        ? "Planar face with exact wire closure and zero lift residual adopted unchanged"
                        : string.Format(CultureInfo.InvariantCulture, "Planar face adopted within outward bound {0:F6} mm", totalUpperMm),
                    SurfaceKind = "Plane",
                    UPeriodic = false,
                    VPeriodic = false,
                    SourceSha256 = sourceSha256,
                    SourceFingerprint = beforeFingerprint,
                    CandidateFingerprint = afterFingerprint,
                    Loops = loopCount,
                    EdgeOccurrences = edgeOccurrences,
                    GeneratedSourceOccurrences = generatedOccurrences,
                    SourceUnchanged = true,
                    MaterialUpperMm = totalUpperMm,
                    CurveUpperMm = maxCurveLiftMm,
                    VertexUpperMm = maxVertexResidualMm,
                    SourceProjectionLiftUpperMm = maxCurveLiftMm,
                    CandidateProjectionLiftUpperMm = maxCurveLiftMm,
                    AcceptedRepairUpperMm = totalUpperMm
                };
                return true;
            }
            catch (BoundUnavailable e)
            {
                reason = "Bound unavailable: " + e.Message;
                return false;
            }
            catch (Exception e)
            {
                reason = "Exception during planar adoption check: " + e.Message;
                return false;
            }
            finally
            {
                PartitionTopology.Dispose(wires);
            }
        }

        private static double BoundEdgeLiftUpper(Geom_Plane plane, Geom2d_Curve pcurve, TopoDS_Edge edge, double first, double last)
        {
            try
            {
                return PlanarProjectionBounds.EdgeUpper(plane, pcurve, edge, first, last);
            }
            catch (BoundUnavailable ex) when (ex.Message.Contains("weights", StringComparison.OrdinalIgnoreCase))
            {
                return BoundUnequalWeightRationalSplineLift(plane, pcurve, edge, first, last);
            }
        }

        private static double BoundUnequalWeightRationalSplineLift(Geom_Plane plane, Geom2d_Curve pcurve, TopoDS_Edge edge, double first, double last)
        {
            double f3 = 0, l3 = 0;
            using var loc = new TopLoc_Location();
            using var curve3d = BRep_Tool.Curve(edge, loc, ref f3, ref l3);
            if (!loc.IsIdentity() || !f3.Equals(first) || !l3.Equals(last))
                throw new BoundUnavailable("Planar spline fallback requires identity 3D placement and identical parameter range.");

            var c2 = Unwrap2d(pcurve);
            var c3 = Unwrap3d(curve3d);
            try
            {
                var n3 = ControlNet.Curve(c3);
                int count, degree;
                Func<int, Pnt2d> pole2;
                Func<int, double> weight2;
                if (c2 is Geom2d_BezierCurve bz2 && c3 is Geom_BezierCurve)
                {
                    if (first < 0.0 || last > 1.0)
                        throw new BoundUnavailable("Planar rational Bezier continuation outside [0,1] unsupported.");
                    count = bz2.NbPoles();
                    degree = bz2.Degree();
                    pole2 = bz2.Pole;
                    weight2 = bz2.Weight;
                }
                else if (c2 is Geom2d_BSplineCurve bs2 && c3 is Geom_BSplineCurve)
                {
                    if (bs2.IsPeriodic() || bs2.NbKnots() != n3.UKnots.Length || first < n3.U0 || last > n3.U1)
                        throw new BoundUnavailable("Planar rational B-spline basis or domain mismatch.");
                    for (int i = 0; i < n3.UKnots.Length; i++)
                    {
                        if (!bs2.Knot(i + 1).Equals(n3.UKnots[i]) || bs2.Multiplicity(i + 1) != n3.UMults[i])
                            throw new BoundUnavailable("Planar rational B-spline knot or multiplicity differs.");
                    }
                    count = bs2.NbPoles();
                    degree = bs2.Degree();
                    pole2 = bs2.Pole;
                    weight2 = bs2.Weight;
                }
                else
                {
                    throw new BoundUnavailable("Unsupported unequal-weight spline pair.");
                }

                if (count != n3.Nu || degree != n3.UDegree || count < 1)
                    throw new BoundUnavailable("Planar rational spline pole count or degree differs.");

                var ax = plane.Position();
                var q0 = BoundVector.From(n3.Poles[0, 0]);
                double w2Min = double.PositiveInfinity;
                double maxWeightedDelta = 0.0;
                double maxWeightDiff = 0.0;
                double maxRadius3d = 0.0;

                for (int i = 0; i < count; i++)
                {
                    double w2 = weight2(i + 1);
                    double w3 = n3.Weights[i, 0];
                    if (!double.IsFinite(w2) || w2 <= 0 || !double.IsFinite(w3) || w3 <= 0)
                        throw new BoundUnavailable("Positive finite spline weights required.");
                    w2Min = Math.Min(w2Min, w2);
                    var p2 = pole2(i + 1);
                    var lifted = BoundVector.From(ax.Location) + BoundVector.From(ax.XDirection) * I(p2.X) + BoundVector.From(ax.YDirection) * I(p2.Y);
                    var q = BoundVector.From(n3.Poles[i, 0]);
                    var dLift = lifted - q0;
                    var dQ = q - q0;
                    maxWeightedDelta = Math.Max(maxWeightedDelta, (dLift * I(w2) - dQ * I(w3)).Norm.Hi);
                    maxWeightDiff = Math.Max(maxWeightDiff, (I(w2) - I(w3)).AbsMax);
                    maxRadius3d = Math.Max(maxRadius3d, dQ.Norm.Hi);
                }

                var numerator = I(maxWeightedDelta) + I(maxWeightDiff) * I(maxRadius3d);
                return (numerator / I(w2Min)).Hi;
            }
            finally
            {
                if (!ReferenceEquals(c2, pcurve)) c2?.Dispose();
                if (!ReferenceEquals(c3, curve3d)) c3?.Dispose();
            }
        }

        private static Geom2d_Curve Unwrap2d(Geom2d_Curve curve, int depth = 0)
        {
            if (curve == null || depth > 8) throw new BoundUnavailable("Recursive or absent 2D curve wrapper.");
            if (curve is Geom2d_TrimmedCurve tc)
            {
                var basis = tc.BasisCurve();
                if (basis is Geom2d_TrimmedCurve)
                {
                    try { return Unwrap2d(basis, depth + 1); }
                    finally { basis.Dispose(); }
                }
                return basis;
            }
            return curve;
        }

        private static Geom_Curve Unwrap3d(Geom_Curve curve, int depth = 0)
        {
            if (curve == null || depth > 8) throw new BoundUnavailable("Recursive or absent 3D curve wrapper.");
            if (curve is Geom_TrimmedCurve tc)
            {
                var basis = tc.BasisCurve();
                if (basis is Geom_TrimmedCurve)
                {
                    try { return Unwrap3d(basis, depth + 1); }
                    finally { basis.Dispose(); }
                }
                return basis;
            }
            return curve;
        }

        private static UvEnclosure EvaluateEndpointUv(Geom2d_Curve curve, double parameter, int depth = 0)
        {
            if (curve == null || depth > 16)
                throw new BoundUnavailable("Recursive or absent planar pcurve endpoint.");
            if (curve is Geom2d_TrimmedCurve trimmed)
            {
                if (parameter < trimmed.FirstParameter() || parameter > trimmed.LastParameter())
                    throw new BoundUnavailable("Planar endpoint outside trimmed pcurve range.");
                using var basis = trimmed.BasisCurve();
                return EvaluateEndpointUv(basis, parameter, depth + 1);
            }
            if (curve is Geom2d_Line line)
            {
                var a = line.Position();
                var t = ExactTrimParameter.From(parameter);
                var u = ExactTrimParameter.From(a.Location.X) + ExactTrimParameter.From(a.Direction.X) * t;
                var v = ExactTrimParameter.From(a.Location.Y) + ExactTrimParameter.From(a.Direction.Y) * t;
                return new UvEnclosure(u.Enclose(), v.Enclose());
            }
            if (curve is Geom2d_BezierCurve && (parameter < 0.0 || parameter > 1.0))
                throw new BoundUnavailable("Planar Bezier endpoint continuation unsupported.");
            if (curve is Geom2d_BSplineCurve spline &&
                (spline.IsPeriodic() || parameter < spline.Knot(spline.FirstUKnotIndex()) || parameter > spline.Knot(spline.LastUKnotIndex())))
            {
                throw new BoundUnavailable("Planar periodic or continued B-spline endpoint unsupported.");
            }

            var range = I(parameter);
            return new UvEnclosure(
                DirectionalBounds.Pcurve(curve, range, I(0), I(1), I(0), refineSpline: false),
                DirectionalBounds.Pcurve(curve, range, I(0), I(0), I(1), refineSpline: false));
        }

        private static BoundVector LiftPlane(Geom_Plane plane, UvEnclosure uv)
        {
            var a = plane.Position();
            return BoundVector.From(a.Location) + BoundVector.From(a.XDirection) * uv.U + BoundVector.From(a.YDirection) * uv.V;
        }
    }
}
