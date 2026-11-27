using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Macad.Occt;
using Tube.Domain;

namespace Tube.Cad
{
    internal static class UnbendVerifier
    {
        internal static void Require(bool value, string message)
        { if (!value) throw new CadException("UnbendCorrespondenceFailure", message); }
        internal static UnbendReport Verify(UnbentTube tube, CancellationToken cancellation = default)
        {
            cancellation.ThrowIfCancellationRequested();
            var partition = tube.Partition; var policy = tube.Policy; var datum = tube.Datum; var chain = datum.Scope.Chain;
            Require(PartitionTopology.Fingerprint(partition.Source) == partition.SourceFingerprint, "Original processing source changed.");
            Require(tube.Pieces.Count == datum.Segments.Count, "Pre-fuse segment coverage changed.");
            var rows = new List<UnbendPieceReport>(); int capUses = 0;
            for (int position = 0; position < tube.Pieces.Count; position++)
            {
                cancellation.ThrowIfCancellationRequested();
                var piece = tube.Pieces[position]; var segment = datum.Segments[position];
                Require(ReferenceEquals(piece.Segment, segment), "Piece traversal order differs from datum.");
                Require(PartitionTopology.Fingerprint(piece.SourceRegion) == piece.SourceFingerprint, "Partition region changed after unbend.");
                Require(PartitionTopology.Fingerprint(piece.Shape) == piece.OutputFingerprint, "Pre-fuse geometry changed after construction.");
                var facts = PartitionTopology.RequireClosedSolid(piece.Shape);
                Require(facts.MaxToleranceMm <= policy.MaxWorkingLinearMm, "Piece exceeds working tolerance guard.");
                RegionComparison comparison = null; double[] forward = null, inverse = null;
                if (segment.Kind == CarrierSegmentKind.Line)
                {
                    var sourceFaces = PartitionTopology.Items(piece.SourceRegion, TopAbs_ShapeEnum.FACE);
                    var actualFaces = PartitionTopology.Items(piece.Shape, TopAbs_ShapeEnum.FACE);
                    var map = new List<UnbendFaceMap>(); var used = new HashSet<int>();
                    try
                    {
                        Require(sourceFaces.Count == actualFaces.Count, "Whole straight lost or gained faces.");
                        for (int s = 0; s < sourceFaces.Count; s++) using (var expected = piece.MappedOccurrence(sourceFaces[s]))
                        {
                            var targets = Enumerable.Range(0, actualFaces.Count).Where(i => actualFaces[i].IsEqual(expected)).ToArray();
                            Require(targets.Length == 1 && used.Add(targets[0]), "Full straight face map is missing, repeated or misoriented.");
                            var target = targets[0]; VerifyTree(piece, sourceFaces[s], actualFaces[target], policy);
                            VerifyFaceGeometry(sourceFaces[s], actualFaces[target], policy);
                            var original = partition.Report.SourceFaces.SingleOrDefault(f => f.SourceSegmentIndex == segment.SourceSegmentIndex && f.OutputFaceIndex == s);
                            int? capIndex = null;
                            if (original == null)
                            {
                                var caps = Enumerable.Range(0, partition.CapFaces.Count).Where(k => sourceFaces[s].IsSame(partition.CapFaces[k])).ToArray();
                                Require(caps.Length == 1, "Rigid face has no unique original face or partition cap identity."); capIndex = caps[0];
                            }
                            map.Add(new UnbendFaceMap(s, target, original?.SourceFaceIndex, capIndex));
                        }
                        piece.FaceMap = Array.AsReadOnly(map.ToArray());
                    }
                    finally { PartitionTopology.Dispose(sourceFaces); PartitionTopology.Dispose(actualFaces); }
                    var matrix = RigidMatrix.Forward(segment.StraightTransform); forward = RigidMatrix.Values(matrix); inverse = RigidMatrix.Values(matrix.Inverted());
                    comparison = RegionComparator.Compare(piece.SourceRegion, piece.Shape, segment.StraightTransform, policy, cancellation);
                    Require(comparison.Status != "Rejected", "Observed rigid piece error exceeds acceptance.");
                    foreach (var side in new[] { comparison.Forward, comparison.Reverse })
                        Require(side.FaceCount == side.SampledFaceCount && side.EdgeOccurrenceCount == side.SampledEdgeOccurrenceCount, "Rigid comparison lacks face or edge observations.");
                    var reverse = datum.Segments[0].SourceSegmentIndex != 0;
                    for (int k = 0; k < partition.CapFaces.Count; k++)
                    {
                        var index = segment.SourceSegmentIndex;
                        if (k != index && k != index - 1) continue;
                        // source cap k is end of segment k, start of segment k+1.
                        var isStart = reverse ? k == index : k == index - 1;
                        var originals = PartitionTopology.Items(piece.SourceRegion, TopAbs_ShapeEnum.FACE);
                        try
                        {
                            var local = originals.Single(f => f.IsSame(partition.CapFaces[k]));
                            using (var cap = piece.MappedOccurrence(local))
                                VerifyAnnularCap(cap, isStart ? segment.StartStationMm : segment.EndStationMm, isStart ? -1 : 1, chain, policy);
                            capUses++;
                        }
                        finally { PartitionTopology.Dispose(originals); }
                    }
                }
                else
                {
                    VerifyReplacement(piece.Shape, segment, chain, policy); capUses += 2;
                }
                rows.Add(new UnbendPieceReport(segment, partition.Report.SourceFaces.Where(f => f.SourceSegmentIndex == segment.SourceSegmentIndex).Select(f => f.SourceFaceIndex),
                    piece.FaceMap, forward, inverse, piece.OutputFingerprint, comparison, facts.VolumeMm3));
            }
            Require(capUses == 2 * (tube.Pieces.Count - 1), "Interface pairs are not completely accounted.");
            Require(PartitionTopology.Fingerprint(partition.Source) == partition.SourceFingerprint, "Verification changed original source.");
            foreach (var piece in tube.Pieces)
                Require(PartitionTopology.Fingerprint(piece.SourceRegion) == piece.SourceFingerprint && PartitionTopology.Fingerprint(piece.Shape) == piece.OutputFingerprint, "Verification modified a region.");
            return new UnbendReport(datum.SourceSha256, partition.SourceFingerprint, datum.StartEndId, datum.AngularOffsetRad, datum.TotalLengthMm,
                chain.OuterDiameterMm, chain.InnerDiameterMm, rows, capUses / 2);
        }
        private static void VerifyTree(UnbendPiece piece, TopoDS_Shape source, TopoDS_Shape output, NumericalPolicy policy)
        {
            using (var expected = piece.MappedOccurrence(source)) Require(output.IsEqual(expected) && !source.IsSame(output), "Ordered topology history, orientation or independent copy lost.");
            if (source.ShapeType() == TopAbs_ShapeEnum.VERTEX)
            using (var a = source.ToVertex()) using (var b = output.ToVertex())
            {
                var p = BRep_Tool.Pnt(a); var q = piece.SourceToStraight.ToStraight(new Vec3(p.X, p.Y, p.Z));
                Require(new Pnt(q.X, q.Y, q.Z).Distance(BRep_Tool.Pnt(b)) <= policy.BaseMm, "Vertex not transformed with the straight pose.");
                Require(Math.Abs(BRep_Tool.Tolerance(a) - BRep_Tool.Tolerance(b)) <= policy.RoundoffMm, "Vertex tolerance changed.");
            }
            var children = PartitionTopology.Children(source); var actual = PartitionTopology.Children(output);
            try
            {
                Require(children.Count == actual.Count, "Ordered wire/edge/vertex occurrence count changed.");
                for (int i = 0; i < children.Count; i++) VerifyTree(piece, children[i], actual[i], policy);
            }
            finally { PartitionTopology.Dispose(children); PartitionTopology.Dispose(actual); }
        }
        private static void Parameter(double a, double b, NumericalPolicy policy)
        { Require(double.IsFinite(a) && double.IsFinite(b) && Math.Abs(a - b) <= 128 * policy.RelativeFloor * Math.Max(1, Math.Max(Math.Abs(a), Math.Abs(b))), "Trim parameter changed in unit rigid transform."); }
        private static void VerifyFaceGeometry(TopoDS_Shape source, TopoDS_Shape output, NumericalPolicy policy)
        {
            using (var a = source.ToFace()) using (var b = output.ToFace())
            using (var aa = new BRepAdaptor_Surface(a, true)) using (var bb = new BRepAdaptor_Surface(b, true))
            using (var al = new TopLoc_Location()) using (var bl = new TopLoc_Location())
            {
                using (var sa = BRep_Tool.Surface(a, al)) using (var sb = BRep_Tool.Surface(b, bl)) Require(sa != null && sb != null && !sa.Equals(sb), "Output support geometry was not independently copied.");
                Require(aa.GetSurfaceType() == bb.GetSurfaceType(), "Rigid copy changed surface representation type.");
                Require(Math.Abs(BRep_Tool.Tolerance(a) - BRep_Tool.Tolerance(b)) <= policy.RoundoffMm, "Face tolerance changed.");
                Parameter(aa.FirstUParameter(), bb.FirstUParameter(), policy); Parameter(aa.LastUParameter(), bb.LastUParameter(), policy);
                Parameter(aa.FirstVParameter(), bb.FirstVParameter(), policy); Parameter(aa.LastVParameter(), bb.LastVParameter(), policy);
                var edges = PartitionTopology.Items(a, TopAbs_ShapeEnum.EDGE); var actual = PartitionTopology.Items(b, TopAbs_ShapeEnum.EDGE);
                try
                {
                    Require(edges.Count == actual.Count, "Cut-wall edge occurrences changed.");
                    for (int i = 0; i < edges.Count; i++) using (var x = edges[i].ToEdge()) using (var y = actual[i].ToEdge())
                    {
                        Require(BRep_Tool.SameRange(x) == BRep_Tool.SameRange(y) && BRep_Tool.SameParameter(x) == BRep_Tool.SameParameter(y)
                            && BRep_Tool.Degenerated(x) == BRep_Tool.Degenerated(y) && Math.Abs(BRep_Tool.Tolerance(x) - BRep_Tool.Tolerance(y)) <= policy.RoundoffMm, "Edge metadata changed.");
                        double f = 0, l = 0, g = 0, h = 0; bool storedA = false, storedB = false;
                        using (var ca = BRep_Tool.Curve(x, al, ref f, ref l)) using (var cb = BRep_Tool.Curve(y, bl, ref g, ref h))
                        { Require((ca == null && cb == null) || (ca != null && cb != null && !ca.Equals(cb) && ca.GetType() == cb.GetType()), "3D trim curve copy lost."); Parameter(f, g, policy); Parameter(l, h, policy); }
                        using (var ca = BRep_Tool.CurveOnSurface(x, a, ref f, ref l, ref storedA)) using (var cb = BRep_Tool.CurveOnSurface(y, b, ref g, ref h, ref storedB))
                        {
                            Require(ca != null && cb != null, "Missing bounded pcurve."); Parameter(f, g, policy); Parameter(l, h, policy);
                            if (aa.GetSurfaceType() == GeomAbs_SurfaceType.Plane)
                                Require(storedB && f.Equals(g) && l.Equals(h) && !ca.Equals(cb) && PartitionCurveIdentity.Same(ca, cb), "Planar UV trim identity or independent stored transport was lost.");
                            else
                                Require(SameBoundedPcurve(ca, cb, f, l, policy), "Stored nonplanar trim representation changed: " + ca.GetType().Name + " / " + cb.GetType().Name
                                    + FormattableString.Invariant($"; range {f:R}..{l:R}; deltas {ca.Value(f).Distance(cb.Value(f)):R}, {ca.Value((f+l)/2).Distance(cb.Value((f+l)/2)):R}, {ca.Value(l).Distance(cb.Value(l)):R}"));
                        }
                    }
                }
                finally { PartitionTopology.Dispose(edges); PartitionTopology.Dispose(actual); }
            }
        }
        private static bool SameBoundedPcurve(Geom2d_Curve a, Geom2d_Curve b, double first, double last, NumericalPolicy policy, int depth = 0)
        {
            if (depth > 16) return false;
            // NewCurve2d explicitly unwraps Geom2d_TrimmedCurve before SameRange.
            // The edge's bounded interval was checked independently above.
            if (a is Geom2d_TrimmedCurve ta)
            {
                var guard = 128 * policy.RelativeFloor * Math.Max(1, Math.Max(Math.Abs(first), Math.Abs(last)));
                if (ta.FirstParameter() > first + guard || ta.LastParameter() < last - guard) return false;
                using (var basis = ta.BasisCurve()) return SameBoundedPcurve(basis, b, first, last, policy, depth + 1);
            }
            if (b is Geom2d_TrimmedCurve tb)
            {
                var guard = 128 * policy.RelativeFloor * Math.Max(1, Math.Max(Math.Abs(first), Math.Abs(last)));
                if (tb.FirstParameter() > first + guard || tb.LastParameter() < last - guard) return false;
                using (var basis = tb.BasisCurve()) return SameBoundedPcurve(a, basis, first, last, policy, depth + 1);
            }
            if (a.Equals(b) || PartitionCurveIdentity.Same(a, b))
                return true;
            if (a is Geom2d_Line la && b is Geom2d_Line lb)
            {
                var pa = la.Position();
                var pb = lb.Position();
                return NearScalar(pa.Location.X, pb.Location.X, policy) &&
                       NearScalar(pa.Location.Y, pb.Location.Y, policy) &&
                       NearScalar(pa.Direction.X, pb.Direction.X, policy) &&
                       NearScalar(pa.Direction.Y, pb.Direction.Y, policy);
            }
            if (a is Geom2d_Circle ca2 && b is Geom2d_Circle cb2)
            {
                var xa = ca2.XAxis(); var xb = cb2.XAxis();
                var ya = ca2.YAxis(); var yb = cb2.YAxis();
                return NearScalar(ca2.Radius(), cb2.Radius(), policy) &&
                       NearScalar(xa.Location.X, xb.Location.X, policy) && NearScalar(xa.Location.Y, xb.Location.Y, policy) &&
                       NearScalar(xa.Direction.X, xb.Direction.X, policy) && NearScalar(xa.Direction.Y, xb.Direction.Y, policy) &&
                       NearScalar(ya.Direction.X, yb.Direction.X, policy) && NearScalar(ya.Direction.Y, yb.Direction.Y, policy);
            }
            if (a is Geom2d_BSplineCurve sa && b is Geom2d_BSplineCurve sb)
                return SameSameRangeBSpline(sa, sb, policy);
            return false;
        }
        private static bool NearScalar(double x, double y, NumericalPolicy policy) =>
            double.IsFinite(x) && double.IsFinite(y) &&
            Math.Abs(x - y) <= 128 * policy.RelativeFloor * Math.Max(1.0, Math.Max(Math.Abs(x), Math.Abs(y)));
        private static bool SameSameRangeBSpline(Geom2d_BSplineCurve a, Geom2d_BSplineCurve b, NumericalPolicy policy)
        {
            if (a.Degree() != b.Degree() || a.IsPeriodic() != b.IsPeriodic() || a.IsRational() != b.IsRational() ||
                a.NbPoles() != b.NbPoles() || a.NbKnots() != b.NbKnots() || a.NbPoles() > 65536 || a.NbKnots() > 65536)
                return false;
            for (int i = 1; i <= a.NbPoles(); i++)
            {
                var pa = a.Pole(i);
                var pb = b.Pole(i);
                if (!NearScalar(pa.X, pb.X, policy) || !NearScalar(pa.Y, pb.Y, policy) || !NearScalar(a.Weight(i), b.Weight(i), policy))
                    return false;
            }
            for (int i = 1; i <= a.NbKnots(); i++)
            {
                if (a.Multiplicity(i) != b.Multiplicity(i) || !NearScalar(a.Knot(i), b.Knot(i), policy))
                    return false;
            }
            return true;
        }
        private static void VerifyReplacement(TopoDS_Shape shape, DatumSegment segment, CarrierChain chain, NumericalPolicy policy)
        {
            int start = 0, end = 0, inner = 0, outer = 0;
            var faces = PartitionTopology.Items(shape, TopAbs_ShapeEnum.FACE);
            try
            {
                Require(faces.Count == 4, "Replacement must be exactly two cylindrical walls and two annular caps.");
                foreach (var item in faces) using (var face = item.ToFace()) using (var surface = new BRepAdaptor_Surface(face, true))
                {
                    if (surface.GetSurfaceType() == GeomAbs_SurfaceType.Plane)
                    {
                        var z = surface.Plane().Location.Z;
                        if (Math.Abs(z - segment.StartStationMm) <= policy.RecognizeLinearMm) { VerifyAnnularCap(item, segment.StartStationMm, -1, chain, policy); start++; }
                        else { VerifyAnnularCap(item, segment.EndStationMm, 1, chain, policy); end++; }
                    }
                    else
                    {
                        Require(surface.GetSurfaceType() == GeomAbs_SurfaceType.Cylinder, "Unexpected replacement surface.");
                        using var cylinder = surface.Cylinder(); var axis = cylinder.Axis();
                        Require(Math.Abs(axis.Location.X) <= policy.BaseMm && Math.Abs(axis.Location.Y) <= policy.BaseMm
                            && Math.Abs(Math.Abs(axis.Direction.Z) - 1) <= policy.RelativeFloor, "Replacement cylinder is not centered on +Z axis.");
                        if (Math.Abs(cylinder.Radius() - chain.InnerDiameterMm / 2) <= policy.BaseMm) inner++;
                        else { Require(Math.Abs(cylinder.Radius() - chain.OuterDiameterMm / 2) <= policy.BaseMm, "Replacement radius changed."); outer++; }
                    }
                }
                Require(start == 1 && end == 1 && inner == 1 && outer == 1, "Replacement annulus coverage changed.");
            }
            finally { PartitionTopology.Dispose(faces); }
        }
        private static void VerifyAnnularCap(TopoDS_Shape item, double station, int normalSign, CarrierChain chain, NumericalPolicy policy)
        {
            using (var face = item.ToFace()) using (var surface = new BRepAdaptor_Surface(face, true))
            {
                Require(surface.GetSurfaceType() == GeomAbs_SurfaceType.Plane, "Interface cap is not planar.");
                var plane = surface.Plane(); var n = plane.Axis.Direction; var sign = face.Orientation() == TopAbs_Orientation.REVERSED ? -1 : 1;
                Require(Math.Abs(plane.Location.Z - station) <= policy.RecognizeLinearMm && Math.Abs(n.X) <= policy.RecognizeAngularRad
                    && Math.Abs(n.Y) <= policy.RecognizeAngularRad && n.Z * sign * normalSign > 1 - 128 * policy.RelativeFloor, "Cap station or outward normal does not match its neighbor.");
                var wires = PartitionTopology.Children(face); int inner = 0, outer = 0;
                try
                {
                    Require(wires.Count == 2, "Interface is not a complete two-wire annulus.");
                    foreach (var itemWire in wires) using (var wire = itemWire.ToWire())
                    using (var e = new TopExp_Explorer(wire, TopAbs_ShapeEnum.EDGE, TopAbs_ShapeEnum.SHAPE))
                    {
                        Require(BRep_Tool.IsClosed(wire), "Interface ring is open.");
                        for (; e.More(); e.Next()) using (var edgeItem = e.Current()) using (var edge = edgeItem.ToEdge()) using (var curve = new BRepAdaptor_Curve(edge))
                        {
                            Require(curve.GetCurveType() == GeomAbs_CurveType.Circle, "Interface ring contains a non-circular trim.");
                            using var circle = curve.Circle(); var p = circle.Location();
                            Require(new Pnt(0, 0, station).Distance(p) <= policy.RecognizeLinearMm, "Interface circle center does not match output station.");
                            if (Math.Abs(circle.Radius() - chain.InnerDiameterMm / 2) <= policy.BaseMm) inner++;
                            else { Require(Math.Abs(circle.Radius() - chain.OuterDiameterMm / 2) <= policy.BaseMm, "Interface ring radius changed."); outer++; }
                        }
                    }
                    Require(inner > 0 && outer > 0, "Missing inner/outer interface rings.");
                    var area = PartitionTopology.CapArea(item); var expected = Math.PI / 4 * (chain.OuterDiameterMm * chain.OuterDiameterMm - chain.InnerDiameterMm * chain.InnerDiameterMm);
                    Require(Math.Abs(area - expected) <= Math.PI * (chain.OuterDiameterMm + chain.InnerDiameterMm) * policy.RecognizeLinearMm, "Interface domain is not the complete annulus.");
                }
                finally { PartitionTopology.Dispose(wires); }
            }
        }
    }
}
