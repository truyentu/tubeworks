using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Macad.Occt;
using Tube.Domain;

namespace Tube.Cad
{
    public sealed class UnbendPiece
    {
        // Borrowed native handles. Read-only; lifetime belongs to UnbentTube.
        public TopoDS_Shape Shape { get; }
        public TopoDS_Shape SourceRegion { get; }
        public DatumSegment Segment { get; }
        public StationedTransform SourceToStraight => Segment.StraightTransform;
        public IReadOnlyList<UnbendFaceMap> FaceMap { get; internal set; } = Array.Empty<UnbendFaceMap>();
        internal BRepBuilderAPI_Transform History;
        internal string SourceFingerprint, OutputFingerprint;
        internal UnbendPiece(TopoDS_Shape shape, TopoDS_Shape source, DatumSegment segment, BRepBuilderAPI_Transform history)
        { Shape = shape; SourceRegion = source; Segment = segment; History = history; SourceFingerprint = PartitionTopology.Fingerprint(source); }
        internal TopoDS_Shape MappedOccurrence(TopoDS_Shape source)
        { using (var mapped = History.ModifiedShape(source)) return mapped.Oriented(source.Orientation()); }
        internal void Dispose() { Shape.Dispose(); History?.Dispose(); }
    }
    public sealed class UnbentTube : IDisposable
    {
        internal readonly List<UnbendPiece> NativePieces = new List<UnbendPiece>();
        internal PartitionedTube Partition;
        internal NumericalPolicy Policy;
        private bool disposed;
        internal bool IsDisposed => disposed;
        public IReadOnlyList<UnbendPiece> Pieces => NativePieces.AsReadOnly();
        public DatumResult Datum { get; internal set; }
        public UnbendReport Report { get; internal set; }
        public PartitionReport PartitionReport => Partition.Report;
        internal UnbentTube() { }
        public UnbendReport Verify()
        { if (disposed) throw new ObjectDisposedException(nameof(UnbentTube)); return UnbendVerifier.Verify(this); }
        internal bool HasUnchangedVerifiedSnapshots()
        {
            if (disposed || Report == null || Partition == null) return false;
            if (PartitionTopology.Fingerprint(Partition.Source) != Partition.SourceFingerprint) return false;
            for (int i = 0; i < NativePieces.Count; i++)
            {
                var p = NativePieces[i];
                if (PartitionTopology.Fingerprint(p.Shape) != p.OutputFingerprint ||
                    PartitionTopology.Fingerprint(p.SourceRegion) != p.SourceFingerprint)
                    return false;
            }
            return true;
        }
        public void Dispose()
        { if (disposed) return; disposed = true; foreach (var piece in NativePieces) piece.Dispose(); Partition?.Dispose(); }
    }
    public static class TubeUnbender
    {
        public static UnbentTube Unbend(TopoDS_Shape source, NumericalPolicy policy, string sourceSha256, string startEndId = "A", double angularOffsetRad = 0, CancellationToken cancellation = default)
            => UnbendCore(source, policy, sourceSha256, startEndId, angularOffsetRad, null, null, cancellation);

        internal static UnbentTube UnbendCore(
            TopoDS_Shape source,
            NumericalPolicy policy,
            string sourceSha256,
            string startEndId,
            double angularOffsetRad,
            DatumResult precomputedDatum,
            SolidFacts knownSourceFacts,
            CancellationToken cancellation = default)
        {
            var tube = new UnbentTube { Policy = policy };
            try
            {
                cancellation.ThrowIfCancellationRequested();
                tube.Datum = precomputedDatum ?? DatumResolver.Resolve(source, policy, sourceSha256, startEndId, angularOffsetRad);
                tube.Partition = RegionPartitioner.PartitionCore(source, policy, tube.Datum.Scope, knownSourceFacts, cancellation);
                UnbendVerifier.Require(tube.Datum.Scope.FaceSegmentIndices.SequenceEqual(tube.Partition.Scope.FaceSegmentIndices), "Fresh datum and partition disagree on source ownership.");
                foreach (var segment in tube.Datum.Segments)
                {
                    cancellation.ThrowIfCancellationRequested();
                    var region = tube.Partition.Regions.Single(r => r.SourceSegmentIndex == segment.SourceSegmentIndex);
                    UnbendVerifier.Require(region.Kind == segment.Kind, "Datum and partition kinds differ.");
                    BRepBuilderAPI_Transform history = null; TopoDS_Shape output = null;
                    try
                    {
                        if (segment.Kind == CarrierSegmentKind.Line)
                        {
                            var trsf = RigidMatrix.Forward(segment.StraightTransform);
                            history = new BRepBuilderAPI_Transform(region.Shape, trsf, true, false);
                            UnbendVerifier.Require(history.IsDone(), "Whole-straight transform failed."); output = history.Shape();
                            PlanarTrimTransport.Preserve(region.Shape, output, history);
                        }
                        else output = Annulus(tube.Datum.Scope.Chain, segment, policy);
                        var piece = new UnbendPiece(output, region.Shape, segment, history);
                        tube.NativePieces.Add(piece); output = null; history = null;
                        piece.OutputFingerprint = PartitionTopology.Fingerprint(piece.Shape);
                    }
                    finally { output?.Dispose(); history?.Dispose(); }
                }
                tube.Report = UnbendVerifier.Verify(tube, cancellation); return tube;
            }
            catch { tube.Dispose(); throw; }
        }
        private static TopoDS_Shape Annulus(CarrierChain chain, DatumSegment segment, NumericalPolicy policy)
        {
            var placement = new Ax2(new Pnt(0, 0, segment.StartStationMm), new Dir(0, 0, 1));
            using (var outerCurve = new Geom_Circle(placement, chain.OuterDiameterMm / 2))
            using (var innerCurve = new Geom_Circle(placement, chain.InnerDiameterMm / 2))
            using (var outerMaker = new BRepBuilderAPI_MakeEdge(outerCurve)) using (var innerMaker = new BRepBuilderAPI_MakeEdge(innerCurve))
            using (var outerEdge = outerMaker.Edge()) using (var innerEdge = innerMaker.Edge())
            using (var outerWireMaker = new BRepBuilderAPI_MakeWire(outerEdge)) using (var innerWireMaker = new BRepBuilderAPI_MakeWire(innerEdge))
            using (var outer = outerWireMaker.Wire()) using (var inner = innerWireMaker.Wire()) using (var reversed = inner.Reversed()) using (var hole = reversed.ToWire())
            using (var faceMaker = new BRepBuilderAPI_MakeFace(new Pln(new Pnt(0, 0, segment.StartStationMm), new Dir(0, 0, 1)), outer, true))
            {
                faceMaker.Add(hole); UnbendVerifier.Require(faceMaker.IsDone(), "Annulus face creation failed.");
                using (var face = faceMaker.Shape()) using (var prism = new BRepPrimAPI_MakePrism(face, new Vec(0, 0, segment.LengthMm), true, true))
                { UnbendVerifier.Require(prism.IsDone(), "Straight bend replacement failed."); return prism.Shape(); }
            }
        }
    }
    internal static class RigidMatrix
    {
        internal static Trsf Forward(StationedTransform pose)
        {
            var f = pose.SourceFrame; var r = f.R; var s = f.S; var t = f.T; var o = f.Origin; var matrix = new Trsf();
            matrix.SetValues(r.X, r.Y, r.Z, -r.Dot(o), s.X, s.Y, s.Z, -s.Dot(o), t.X, t.Y, t.Z, pose.StationMm - t.Dot(o));
            UnbendVerifier.Require(!matrix.IsNegative() && Math.Abs(matrix.ScaleFactor() - 1) <= 128 * NumericalPolicy.MachineEpsilon, "Expected a proper unit rigid transform.");
            matrix.SetScaleFactor(1.0);
            return matrix;
        }
        internal static double[] Values(Trsf matrix)
        { var values = new double[12]; for (int i = 0; i < 3; i++) for (int j = 0; j < 4; j++) values[i * 4 + j] = matrix.Value(i + 1, j + 1); return values; }
    }
}
