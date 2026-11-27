using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Macad.Occt;
using Tube.Domain;

namespace Tube.Cad
{
    internal static class AssemblyVerifier
    {
        internal static void Require(bool condition, string message)
        { if (!condition) throw new CadException("JoinCorrespondenceFailure", message); }
        internal static string SupportFingerprint(Geom_Surface surface, TopLoc_Location location)
        {
            using (var face = new TopoDS_Face()) using (var builder = new BRep_Builder())
            { builder.MakeFace(face, surface, location, Precision.Confusion()); return PartitionTopology.Fingerprint(face); }
        }
        internal static AssemblyReport Verify(JoinedTube joined, CancellationToken cancellation = default)
        {
            cancellation.ThrowIfCancellationRequested();
            var input = joined.Input; var policy = input.Policy;
            if (input.IsDisposed) throw new ObjectDisposedException(nameof(UnbentTube));
            // Tolerance failure remains distinguishable even when the mutation also changes the fingerprint.
            var facts = SolidInspector.Inspect(joined.Shape);
            if (facts.MaxToleranceMm > policy.MaxWorkingLinearMm) throw new CadException("JoinToleranceExceeded", "Final entity tolerance exceeds the working guard.");
            Require(PartitionTopology.Fingerprint(joined.Shape) == joined.Fingerprint, "Final B-rep changed after assembly.");
            // P09 was fully verified at entry. Recheck all immutable native snapshots;
            // repeating its provisional sampling here adds no new P10 evidence.
            UnbendVerifier.Require(PartitionTopology.Fingerprint(input.Partition.Source) == input.Partition.SourceFingerprint, "Original source changed after assembly.");
            foreach (var piece in input.Pieces)
                UnbendVerifier.Require(PartitionTopology.Fingerprint(piece.Shape) == piece.OutputFingerprint && PartitionTopology.Fingerprint(piece.SourceRegion) == piece.SourceFingerprint, "P09 region or piece changed after assembly.");
            try { PartitionTopology.RequireClosedSolid(joined.Shape, facts); }
            catch (CadException error) { throw new CadException("JoinCorrespondenceFailure", "Final solid is not one connected exact-valid closed boundary: " + error.Message); }
            joined.VerifiedFacts = facts;
            var sewing = joined.Sewing;
            Require(Math.Abs(sewing.Tolerance() - policy.SewingToleranceMm) <= policy.RoundoffMm
                && Math.Abs(sewing.MinTolerance() - policy.NativeLinearResolutionMm) <= policy.RoundoffMm
                && Math.Abs(sewing.MaxTolerance() - policy.MaxWorkingLinearMm) <= policy.RoundoffMm
                && !sewing.SameParameterMode() && !sewing.LocalTolerancesMode() && !sewing.NonManifoldMode(), "Sewing settings differ from the explicit numerical policy.");
            Require(sewing.NbFreeEdges() == 0 && sewing.NbMultipleEdges() == 0 && sewing.NbDeletedFaces() == 0, "Sewing boundary diagnostics failed.");
            var actual = PartitionTopology.Items(joined.Shape, TopAbs_ShapeEnum.FACE); var faceRows = new List<AssemblyFaceReport>(); var regionRows = new List<AssemblyRegionReport>();
            var identity = new StationedTransform(Frame.Initial(Vec3.Zero, Vec3.ZAxis, 0, policy), 0);
            try
            {
                Require(actual.Count == joined.Exterior.Count && joined.Exterior.Select(r => r.FinalIndex).Distinct().Count() == actual.Count, "Final face ownership is incomplete.");
                foreach (var row in joined.Exterior)
                {
                    cancellation.ThrowIfCancellationRequested();
                    using (var expected = sewing.Modified(row.Copied)) Require(actual[row.FinalIndex].IsEqual(expected), "Final face no longer matches native history.");
                    VerifyFace(joined, row, actual[row.FinalIndex]);
                    faceRows.Add(new AssemblyFaceReport(row.Piece, row.PrefuseIndex, row.FinalIndex, row.SourceIndex, row.Payload,
                        BoundedGeometry.Count(row.Prefuse, TopAbs_ShapeEnum.WIRE), BoundedGeometry.Count(actual[row.FinalIndex], TopAbs_ShapeEnum.WIRE),
                        BoundedGeometry.Count(row.Prefuse, TopAbs_ShapeEnum.EDGE), BoundedGeometry.Count(actual[row.FinalIndex], TopAbs_ShapeEnum.EDGE)));
                }
                for (int p = 0; p < input.Pieces.Count; p++)
                {
                    cancellation.ThrowIfCancellationRequested();
                    var piece = input.Pieces[p]; var rows = joined.Exterior.Where(r => r.Piece == p).ToArray();
                    using (var before = SolidAssembler.Compound(rows.Select(r => r.Prefuse)))
                    using (var after = SolidAssembler.Compound(rows.Select(r => actual[r.FinalIndex])))
                    {
                        Require(PartitionTopology.Fingerprint(after) == PartitionTopology.Fingerprint(joined.Regions[p].Shape), "Exposed final region changed.");
                        var comparison = RegionComparator.Compare(before, after, identity, policy, cancellation); Comparison(comparison);
                        RegionComparison sourceComparison = null;
                        if (piece.Segment.Kind == CarrierSegmentKind.Line)
                        {
                            Require(rows.All(r => r.SourceIndex.HasValue), "Straight exterior lost its original source face identity.");
                            using (var source = BoundedGeometry.Faces(input.Partition.Source, rows.Select(r => r.SourceIndex.Value).ToArray()))
                                sourceComparison = RegionComparator.Compare(source, after, piece.SourceToStraight, policy, cancellation);
                            Comparison(sourceComparison);
                        }
                        regionRows.Add(new AssemblyRegionReport(p, piece.Segment.SourceSegmentIndex, comparison, sourceComparison));
                    }
                }
                var expectedSource = input.Partition.Report.SourceFaces.Where(f => input.Partition.Regions[f.SourceSegmentIndex].Kind == CarrierSegmentKind.Line).Select(f => f.SourceFaceIndex).OrderBy(i => i);
                Require(expectedSource.SequenceEqual(faceRows.Where(r => r.OriginalSourceFaceIndex.HasValue).Select(r => r.OriginalSourceFaceIndex.Value).OrderBy(i => i)), "Original straight/cut-wall source coverage changed.");
                RegionComparison boundary;
                using (var exterior = SolidAssembler.Compound(joined.Exterior.Select(r => r.Prefuse))) boundary = RegionComparator.Compare(exterior, joined.Shape, identity, policy, cancellation);
                Comparison(boundary);
                Require(PartitionTopology.Fingerprint(joined.Shape) == joined.Fingerprint, "Comparison mutated final geometry.");
                Require(PartitionTopology.Fingerprint(input.Partition.Source) == input.Partition.SourceFingerprint && input.Pieces.All(p => PartitionTopology.Fingerprint(p.Shape) == p.OutputFingerprint), "Assembly changed input geometry.");
                return new AssemblyReport(input.Report, joined.Fingerprint, facts.MaxToleranceMm, sewing.NbFreeEdges(), sewing.NbMultipleEdges(), sewing.NbDeletedFaces(), joined.RemovedCaps,
                    sewing.Tolerance(), sewing.MinTolerance(), sewing.MaxTolerance(), sewing.SameParameterMode(), sewing.LocalTolerancesMode(), sewing.NonManifoldMode(), faceRows, regionRows, boundary);
            }
            finally { PartitionTopology.Dispose(actual); }
        }
        private static void Comparison(RegionComparison comparison)
        {
            Require(comparison.Status != "Rejected", "Observed join displacement exceeds acceptance.");
            foreach (var side in new[] { comparison.Forward, comparison.Reverse }) Require(side.FaceCount == side.SampledFaceCount && side.EdgeOccurrenceCount == side.SampledEdgeOccurrenceCount, "Join comparison lacks face/edge observations.");
        }
        private static void VerifyFace(JoinedTube joined, AssemblyFace row, TopoDS_Shape output)
        {
            using (var face = output.ToFace()) using (var location = new TopLoc_Location()) using (var support = BRep_Tool.Surface(face, location))
                Require(support != null && support.Equals(row.Support) && location.IsEqual(row.Placement)
                    && SupportFingerprint(support, location) == row.SupportFingerprint, "Sewing changed a retained support surface or placement.");
            var beforeWires = PartitionTopology.Children(row.Copied); var afterWires = PartitionTopology.Children(output);
            try
            {
                Require(beforeWires.Count == afterWires.Count, "Sewing added or removed a trim loop.");
                foreach (var wire in beforeWires)
                {
                    using (var mappedWire = joined.Sewing.ModifiedSubShape(wire))
                        Require(afterWires.Count(w => w.IsEqual(mappedWire)) == 1, "Trim loop history is missing or ambiguous.");
                    var edges = PartitionTopology.Children(wire);
                    try
                    {
                        using (var mappedWire = joined.Sewing.ModifiedSubShape(wire))
                        {
                            var actual = PartitionTopology.Items(mappedWire, TopAbs_ShapeEnum.EDGE); var used = new HashSet<int>();
                            try
                            {
                                foreach (var edge in edges) using (var mapped = joined.Sewing.ModifiedSubShape(edge))
                                {
                                    var targets = PartitionTopology.Items(mapped, TopAbs_ShapeEnum.EDGE);
                                    try
                                    {
                                        Require(targets.Count > 0, "A retained trim edge has no final descendant.");
                                        foreach (var target in targets)
                                        {
                                            var hits = Enumerable.Range(0, actual.Count).Where(i => actual[i].IsEqual(target) && !used.Contains(i)).ToArray();
                                            Require(hits.Length == 1, "Trim edge lineage, orientation or coverage is ambiguous."); used.Add(hits[0]);
                                        }
                                    }
                                    finally { PartitionTopology.Dispose(targets); }
                                }
                                Require(used.Count == actual.Count, "Final trim contains unexplained edge occurrences.");
                            }
                            finally { PartitionTopology.Dispose(actual); }
                        }
                    }
                    finally { PartitionTopology.Dispose(edges); }
                }
            }
            finally { PartitionTopology.Dispose(beforeWires); PartitionTopology.Dispose(afterWires); }
            if (row.Payload) VerifyCutWall(joined, row, output);
        }
        private static string CurveFingerprint(TopoDS_Edge edge)
        {
            using (var location = new TopLoc_Location())
            {
                double first = 0, last = 0;
                using (var curve = BRep_Tool.Curve(edge, location, ref first, ref last))
                {
                    Require(curve != null, "Cut-wall edge has no 3D curve.");
                    using (var container = new TopoDS_Edge()) using (var builder = new BRep_Builder())
                    { builder.MakeEdge(container, curve, location, Precision.Confusion()); builder.Range(container, first, last, true); return PartitionTopology.Fingerprint(container); }
                }
            }
        }
        private static void VerifyCutWall(JoinedTube joined, AssemblyFace row, TopoDS_Shape output)
        {
            // Scope clearance keeps payload walls away from all internal caps.
            // Their complete trims must therefore remain one-to-one, without seam splitting.
            using (var original = row.Prefuse.ToFace()) using (var final = output.ToFace())
            {
                var before = PartitionTopology.Items(original, TopAbs_ShapeEnum.EDGE); var after = PartitionTopology.Items(final, TopAbs_ShapeEnum.EDGE);
                try
                {
                    Require(BoundedGeometry.Count(original, TopAbs_ShapeEnum.WIRE) == BoundedGeometry.Count(final, TopAbs_ShapeEnum.WIRE) && before.Count == after.Count, "Cut-wall loops or edge occurrences changed.");
                    for (int i = 0; i < before.Count; i++)
                        using (var copy = joined.Copiers[row.Piece].ModifiedShape(before[i]))
                        using (var occurrence = copy.Oriented(before[i].Orientation()))
                        using (var mapped = joined.Sewing.ModifiedSubShape(occurrence))
                        {
                            Require(mapped.ShapeType() == TopAbs_ShapeEnum.EDGE && after.Count(e => e.IsEqual(mapped)) == 1, "Cut-wall trim edge split, vanished or changed orientation.");
                            using (var a = before[i].ToEdge()) using (var b = mapped.ToEdge())
                            {
                                Require(CurveFingerprint(a) == CurveFingerprint(b), "Cut-wall bounded 3D trim coefficients changed.");
                                double f = 0, l = 0, g = 0, h = 0; bool storedA = false, storedB = false;
                                using (var p = BRep_Tool.CurveOnSurface(a, original, ref f, ref l, ref storedA))
                                using (var q = BRep_Tool.CurveOnSurface(b, final, ref g, ref h, ref storedB))
                                {
                                    // Exact stored coefficients/ranges, not floating point proximity.
                                    Require(p != null && q != null && f.Equals(g) && l.Equals(h) && (p.Equals(q) || PartitionCurveIdentity.Same(p, q)), "Cut-wall bounded pcurve representation changed.");
                                    Require(!storedA || storedB, "Stored cut-wall pcurve was lost.");
                                }
                            }
                        }
                }
                finally { PartitionTopology.Dispose(before); PartitionTopology.Dispose(after); }
            }
        }
    }
}
