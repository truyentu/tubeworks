using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Macad.Occt;
using Tube.Domain;

namespace Tube.Cad
{
    internal static class PartitionVerifier
    {
        private static void Require(bool condition, string detail) { if (!condition) throw PartitionTopology.Failure(detail); }
        internal static PartitionReport Verify(PartitionedTube tube, CancellationToken cancellation = default)
        {
            cancellation.ThrowIfCancellationRequested();
            Require(PartitionTopology.Fingerprint(tube.Source) == tube.SourceFingerprint, "Source B-rep changed since partition started.");
            var rows = new List<PartitionFaceCorrespondence>(); var regions = new List<PartitionRegionReport>();
            var comparisons = new List<RegionComparison>(); var caps = new List<PartitionCapReport>();
            var counts = new int[tube.SourceFaces.Count]; var capUses = new int[tube.CapFaces.Count];
            var exterior = new List<TopoDS_Shape>();
            var identity = new StationedTransform(Frame.Initial(Vec3.Zero, Vec3.ZAxis, 0, tube.Policy), 0);
            try
            {
                for (int segment = 0; segment < tube.NativeRegions.Count; segment++)
                {
                    cancellation.ThrowIfCancellationRequested();
                    var region = tube.NativeRegions[segment]; var actual = PartitionTopology.Items(region.Shape, TopAbs_ShapeEnum.FACE);
                    var retained = new List<TopoDS_Shape>(); var sourceIds = new List<int>();
                    try
                    {
                        for (int output = 0; output < actual.Count; output++)
                        {
                            var face = actual[output]; var original = -1;
                            for (int f = 0; f < tube.SourceFaces.Count; f++) using (var mapped = tube.Copier.ModifiedShape(tube.SourceFaces[f]))
                                if (face.IsSame(mapped)) { Require(original < 0, "Ambiguous copy lineage."); original = f; }
                            if (original >= 0)
                            {
                                Require(tube.Scope.FaceSegmentIndices[original] == segment && ++counts[original] == 1, "A source face is duplicated or assigned to a different region.");
                                var cached = VerifyFace(tube, tube.SourceFaces[original], face);
                                rows.Add(new PartitionFaceCorrespondence(original, segment, output, tube.Scope.Chain.PayloadFaceIndices.Contains(original),
                                    BoundedGeometry.Count(face, TopAbs_ShapeEnum.WIRE), BoundedGeometry.Count(face, TopAbs_ShapeEnum.EDGE), cached));
                                retained.Add(face.Oriented(face.Orientation())); exterior.Add(face.Oriented(face.Orientation())); sourceIds.Add(original);
                            }
                            else
                            {
                                var cap = -1;
                                for (int k = 0; k < tube.CapFaces.Count; k++) if (face.IsSame(tube.CapFaces[k])) { Require(cap < 0, "Ambiguous cap identity."); cap = k; }
                                Require(cap >= 0 && (segment == cap || segment == cap + 1), "Unexplained or foreign output face.");
                                using (var expected = segment == cap ? tube.CapFaces[cap].Oriented(TopAbs_Orientation.FORWARD) : tube.CapFaces[cap].Reversed())
                                    Require(face.IsEqual(expected), "Interface cap is not used with the expected opposite orientation/location.");
                                capUses[cap]++;
                            }
                        }
                        var expectedCount = tube.Scope.FaceSegmentIndices.Count(i => i == segment);
                        var expectedCaps = (segment > 0 ? 1 : 0) + (segment < tube.CapFaces.Count ? 1 : 0);
                        Require(sourceIds.Count == expectedCount && actual.Count == expectedCount + expectedCaps, "Region has missing source faces or caps.");
                        var facts = PartitionTopology.RequireClosedSolid(region.Shape);
                        Require(facts.MaxToleranceMm <= tube.Policy.MaxWorkingLinearMm, "Region entity tolerance exceeds the numerical working guard.");
                        regions.Add(new PartitionRegionReport(tube.Id + ":" + segment, segment, region.Kind, sourceIds, actual.Count, facts.VolumeMm3));
                        using (var sourceFaces = BoundedGeometry.Faces(tube.Source, sourceIds))
                        using (var outputFaces = Compound(retained))
                        {
                            var comparison = RegionComparator.Compare(sourceFaces, outputFaces, identity, tube.Policy, cancellation);
                            RequireComparison(comparison); comparisons.Add(comparison);
                        }
                    }
                    finally { PartitionTopology.Dispose(retained); PartitionTopology.Dispose(actual); }
                }
                Require(counts.All(c => c == 1) && capUses.All(c => c == 2), "Partition does not account for every source face and paired cap.");
                for (int k = 0; k < tube.CapFaces.Count; k++) caps.Add(VerifyCap(tube, k));
                using (var reconstructed = PartitionTopology.Solid(exterior))
                {
                    PartitionTopology.RequireClosedSolid(reconstructed);
                    var comparison = RegionComparator.Compare(tube.Source, reconstructed, identity, tube.Policy, cancellation); RequireComparison(comparison);
                    Require(PartitionTopology.Fingerprint(tube.Source) == tube.SourceFingerprint, "Partition verification modified source geometry.");
                    var sourceFacts = tube.KnownSourceFacts ?? SolidInspector.Inspect(tube.Source);
                    tube.KnownSourceFacts = sourceFacts;
                    return new PartitionReport(tube.Id, tube.SourceFingerprint, rows.OrderBy(x => x.SourceFaceIndex), caps, regions, comparisons,
                        comparison, sourceFacts.VolumeMm3);
                }
            }
            finally { PartitionTopology.Dispose(exterior); }
        }
        private static TopoDS_Shape Compound(IEnumerable<TopoDS_Shape> faces)
        {
            var compound = new TopoDS_Compound();
            try { using (var builder = new BRep_Builder()) { builder.MakeCompound(compound); foreach (var face in faces) builder.Add(compound, face); } return compound; }
            catch { compound.Dispose(); throw; }
        }
        private static void RequireComparison(RegionComparison comparison)
        {
            Require(comparison.Status != "Rejected", "Observed partition geometry displacement exceeds acceptance.");
            foreach (var side in new[] { comparison.Forward, comparison.Reverse })
                Require(side.FaceCount == side.SampledFaceCount && side.EdgeOccurrenceCount == side.SampledEdgeOccurrenceCount, "Partition comparison lacks face/edge observations.");
        }
        private static int VerifyFace(PartitionedTube tube, TopoDS_Shape original, TopoDS_Shape output)
        {
            int cached = 0;
            using (var expected = tube.MappedOccurrence(original)) Require(expected.IsEqual(output) && !original.IsSame(output), "Source face copy lost orientation/location or topology independence.");
            using (var sourceFace = original.ToFace()) using (var outputFace = output.ToFace())
            using (var aLoc = new TopLoc_Location()) using (var bLoc = new TopLoc_Location())
            using (var a = BRep_Tool.Surface(sourceFace, aLoc)) using (var b = BRep_Tool.Surface(outputFace, bLoc))
            {
                Require(a != null && b != null && a.Equals(b) && aLoc.IsEqual(bLoc), "Source support surface was replaced or relocated.");
                // Equality here means identical stored representation, not a floating geometry proximity test.
                Require(BRep_Tool.Tolerance(sourceFace).Equals(BRep_Tool.Tolerance(outputFace)), "Source face tolerance changed.");
                var sourceWires = PartitionTopology.Children(sourceFace); var outputWires = PartitionTopology.Children(outputFace);
                try
                {
                    Require(sourceWires.Count == outputWires.Count, "Source trim loop was removed or added.");
                    for (int w = 0; w < sourceWires.Count; w++)
                    {
                        using (var expectedWire = tube.MappedOccurrence(sourceWires[w])) Require(expectedWire.IsEqual(outputWires[w]), "Ordered source wire correspondence changed.");
                        var sourceEdges = PartitionTopology.Children(sourceWires[w]); var outputEdges = PartitionTopology.Children(outputWires[w]);
                        try
                        {
                            Require(sourceEdges.Count == outputEdges.Count, "Source trim edge occurrence was removed or added.");
                            using (var wire = outputWires[w].ToWire()) using (var traversal = new BRepTools_WireExplorer(wire, outputFace))
                            { int seen = 0; for (; traversal.More(); traversal.Next()) seen++; Require(seen == outputEdges.Count, "Output trim wire does not traverse all its edge occurrences."); }
                            for (int e = 0; e < sourceEdges.Count; e++) cached += VerifyEdge(tube, sourceEdges[e], outputEdges[e], sourceFace, outputFace);
                        }
                        finally { PartitionTopology.Dispose(sourceEdges); PartitionTopology.Dispose(outputEdges); }
                    }
                }
                finally { PartitionTopology.Dispose(sourceWires); PartitionTopology.Dispose(outputWires); }
            }
            return cached;
        }
        private static int VerifyEdge(PartitionedTube tube, TopoDS_Shape original, TopoDS_Shape output, TopoDS_Face sourceFace, TopoDS_Face outputFace)
        {
            int cached = 0;
            using (var expected = tube.MappedOccurrence(original)) Require(expected.IsEqual(output) && !original.IsSame(output), "Ordered trim edge lineage/orientation changed.");
            using (var source = original.ToEdge()) using (var target = output.ToEdge())
            using (var aLoc = new TopLoc_Location()) using (var bLoc = new TopLoc_Location())
            {
                double aFirst = 0, aLast = 0, bFirst = 0, bLast = 0;
                using (var a = BRep_Tool.Curve(source, aLoc, ref aFirst, ref aLast))
                using (var b = BRep_Tool.Curve(target, bLoc, ref bFirst, ref bLast))
                    Require(((a == null && b == null) || (a != null && b != null && a.Equals(b))) && aLoc.IsEqual(bLoc)
                        && aFirst.Equals(bFirst) && aLast.Equals(bLast), "Trim 3D curve or bounded parameters changed.");
                Require(BRep_Tool.Tolerance(source).Equals(BRep_Tool.Tolerance(target)) && BRep_Tool.Degenerated(source) == BRep_Tool.Degenerated(target)
                    && BRep_Tool.SameParameter(source) == BRep_Tool.SameParameter(target) && BRep_Tool.SameRange(source) == BRep_Tool.SameRange(target), "Source edge metadata changed.");
                bool aStored = false, bStored = false;
                using (var a = BRep_Tool.CurveOnSurface(source, sourceFace, ref aFirst, ref aLast, ref aStored))
                using (var b = BRep_Tool.CurveOnSurface(target, outputFace, ref bFirst, ref bLast, ref bStored))
                {
                    Require(a != null && b != null && aFirst.Equals(bFirst) && aLast.Equals(bLast), "Bounded source pcurve correspondence changed.");
                    if (aStored) Require(bStored && a.Equals(b), "Stored trim pcurve geometry was replaced.");
                    else
                    {
                        using (var surface = new BRepAdaptor_Surface(sourceFace, true))
                            Require(surface.GetSurfaceType() == GeomAbs_SurfaceType.Plane && PartitionCurveIdentity.Same(a, b), "Generated planar pcurve representation changed or is unaudited.");
                        if (bStored) cached = 1;
                    }
                }
                var vertices = PartitionTopology.Children(source); var actual = PartitionTopology.Children(target);
                try
                {
                    Require(vertices.Count == actual.Count, "Trim vertex count changed.");
                    for (int v = 0; v < vertices.Count; v++)
                    {
                        using (var expected = tube.MappedOccurrence(vertices[v])) Require(expected.IsEqual(actual[v]), "Ordered trim vertex lineage/orientation changed.");
                        using (var a = vertices[v].ToVertex()) using (var b = actual[v].ToVertex())
                        {
                            var pa = BRep_Tool.Pnt(a); var pb = BRep_Tool.Pnt(b);
                            Require(pa.X.Equals(pb.X) && pa.Y.Equals(pb.Y) && pa.Z.Equals(pb.Z) && BRep_Tool.Tolerance(a).Equals(BRep_Tool.Tolerance(b)), "Trim vertex geometry/tolerance changed.");
                        }
                    }
                }
                finally { PartitionTopology.Dispose(vertices); PartitionTopology.Dispose(actual); }
            }
            return cached;
        }
        private static PartitionCapReport VerifyCap(PartitionedTube tube, int index)
        {
            var cap = tube.CapFaces[index]; var ring = tube.Scope.Chain.Interfaces[index];
            var normal = tube.Scope.Chain.Segments[index].EndTangent;
            using (var surface = new BRepAdaptor_Surface(cap, true))
            {
                Require(surface.GetSurfaceType() == GeomAbs_SurfaceType.Plane, "Cap is not planar.");
                Vec3 Point(double u, double v) { var p = surface.Value(u, v); return new Vec3(p.X, p.Y, p.Z); }
                var origin = Point(0, 0); var actualNormal = (Point(1, 0) - origin).Cross(Point(0, 1) - origin).Normalize(tube.Policy.BaseMm);
                Require((normal - actualNormal).Length <= 2 * Math.Sin(tube.Policy.RecognizeAngularRad / 2) + 128 * tube.Policy.RelativeFloor
                    && Math.Abs((origin - ring.Center).Dot(normal)) <= tube.Policy.RecognizeLinearMm, "Cap plane/frame disagrees with source interface.");
            }
            var wires = PartitionTopology.Children(cap);
            try
            {
                Require(wires.Count == 2, "Annular cap must contain the exact two native rings.");
                var rings = new[] { ring.OuterEdgeIndices, ring.InnerEdgeIndices };
                for (int w = 0; w < 2; w++)
                {
                    var edges = PartitionTopology.Children(wires[w]);
                    try
                    {
                        Require(edges.Count == rings[w].Count, "Cap ring edge coverage changed.");
                        foreach (var source in rings[w]) using (var expected = tube.Copier.ModifiedShape(tube.SourceEdges[source]))
                            Require(edges.Count(e => e.IsSame(expected)) == 1, "Cap ring does not use each exact source boundary edge once.");
                        using (var wire = wires[w].ToWire()) Require(BRep_Tool.IsClosed(wire), "Cap ring is open.");
                    }
                    finally { PartitionTopology.Dispose(edges); }
                }
            }
            finally { PartitionTopology.Dispose(wires); }
            var area = PartitionTopology.CapArea(cap); var chain = tube.Scope.Chain;
            var expectedArea = Math.PI / 4 * (chain.OuterDiameterMm * chain.OuterDiameterMm - chain.InnerDiameterMm * chain.InnerDiameterMm);
            var guard = Math.PI * (chain.OuterDiameterMm + chain.InnerDiameterMm) * tube.Policy.RecognizeLinearMm;
            Require(double.IsFinite(area) && area > 0 && Math.Abs(area - expectedArea) <= guard, "Cap domain is not the expected positive annulus.");
            return new PartitionCapReport(index, ring, area);
        }
    }
}
