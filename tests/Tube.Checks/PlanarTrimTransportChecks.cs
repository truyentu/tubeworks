using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using Macad.Occt;
using Tube.Cad;
using Tube.Domain;
using Tube.Testing;

namespace Tube.Checks
{
    internal static class PlanarTrimTransportChecks
    {
        internal static void Add(IDictionary<string, Action> cases)
        {
            cases.Add("Validation.PlanarTrimTransportGuards", () => ScopeChecks.Run(() =>
            {
                using var maker = new BRepBuilderAPI_MakeFace(new Pln(new Pnt(0, 0, 0), new Dir(0, 0, 1)), 0, 8, 0, 6);
                using var source = maker.Shape(); string before = PartitionTopology.Fingerprint(source);
                var translation = new Trsf(); translation.SetTranslation(new Vec(1, 2, 3));
                using var history = new BRepBuilderAPI_Transform(source, translation, true, false);
                using var output = history.Shape();
                Program.ExpectCode("UnbendCorrespondenceFailure", () => PlanarTrimTransport.Preserve(source, source, history));
                using (var otherMaker = new BRepBuilderAPI_MakeFace(new Pln(new Pnt(0, 0, 1), new Dir(0, 0, 1)), 0, 8, 0, 6))
                using (var other = otherMaker.Shape())
                using (var otherHistory = new BRepBuilderAPI_Transform(other, translation, true, false))
                {
                    Program.ExpectCode("UnbendCorrespondenceFailure", () => PlanarTrimTransport.Preserve(source, output, otherHistory));
                    using var otherOutput = otherHistory.Shape();
                    Program.ExpectCode("UnbendCorrespondenceFailure", () => PlanarTrimTransport.Preserve(source, otherOutput, otherHistory));
                }
                using (var rangeHistory = new BRepBuilderAPI_Transform(source, translation, true, false))
                using (var rangeOutput = rangeHistory.Shape())
                {
                    var edges = PartitionTopology.Items(rangeOutput, TopAbs_ShapeEnum.EDGE);
                    try
                    {
                        using var edge = edges[0].ToEdge(); double first = 0, last = 0;
                        using var curve = BRep_Tool.Curve(edge, ref first, ref last);
                        using var builder = new BRep_Builder(); builder.Range(edge, first + 0.001, last, true);
                        Program.ExpectCode("UnbendCorrespondenceFailure", () => PlanarTrimTransport.Preserve(source, rangeOutput, rangeHistory));
                    }
                    finally { PartitionTopology.Dispose(edges); }
                }
                PlanarTrimTransport.Preserve(source, output, history);
                using var valid = new BRepCheck_Analyzer(output, true, false, true);
                Check.True(valid.IsValid(), "Stored planar transport remains exact-valid");
                using var face = output.ToFace(); var outputEdges = PartitionTopology.Items(face, TopAbs_ShapeEnum.EDGE);
                try
                {
                    using var edge = outputEdges[0].ToEdge(); double first = 0, last = 0; bool stored = false;
                    using var curve = BRep_Tool.CurveOnSurface(edge, face, ref first, ref last, ref stored);
                    Check.True(stored, "Positive transport stores the exact independent pcurve");
                    curve.Translate(new Vec2d(0.1, 0));
                    Check.Equal(before, PartitionTopology.Fingerprint(source), "Native output-pcurve mutation cannot reach the original");
                }
                finally { PartitionTopology.Dispose(outputEdges); }
            }));
            cases.Add("Validation.PlanarRigidTrimIdentity", () => ScopeChecks.Run(() =>
            {
                using var input = ScopeChecks.Import("3dtube_cut.STEP");
                string before = PartitionTopology.Fingerprint(input.Shape);
                string hash = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(input.SourcePath))).ToLowerInvariant();
                using var pieces = TubeUnbender.Unbend(input.Shape, CarrierChecks.Policy(input.Facts), hash);
                var source = PartitionTopology.Items(input.Shape, TopAbs_ShapeEnum.FACE);
                var mismatches = new List<string>(); int checkedEdges = 0;
                try
                {
                    foreach (var piece in pieces.Pieces.Where(p => p.Segment.Kind == CarrierSegmentKind.Line))
                    {
                        var output = PartitionTopology.Items(piece.Shape, TopAbs_ShapeEnum.FACE);
                        try
                        {
                            foreach (var map in piece.FaceMap.Where(m => m.OriginalSourceFaceIndex.HasValue))
                            {
                                using var a = source[map.OriginalSourceFaceIndex.Value].ToFace();
                                using var b = output[map.OutputFaceIndex].ToFace();
                                using var surface = BRep_Tool.Surface(a);
                                if (!(surface is Geom_Plane)) continue;
                                var aa = PartitionTopology.Items(a, TopAbs_ShapeEnum.EDGE);
                                var bb = PartitionTopology.Items(b, TopAbs_ShapeEnum.EDGE);
                                try
                                {
                                    Check.Equal(aa.Count, bb.Count, "Planar edge occurrences preserved");
                                    for (int i = 0; i < aa.Count; i++)
                                    {
                                        using var x = aa[i].ToEdge(); using var y = bb[i].ToEdge();
                                        double af = 0, al = 0, bf = 0, bl = 0; bool ast = false, bst = false;
                                        using var ac = BRep_Tool.CurveOnSurface(x, a, ref af, ref al, ref ast);
                                        using var bc = BRep_Tool.CurveOnSurface(y, b, ref bf, ref bl, ref bst);
                                        checkedEdges++;
                                        if (!bst || ac == null || bc == null || ac.Equals(bc) || !af.Equals(bf) || !al.Equals(bl) || !PartitionCurveIdentity.Same(ac, bc))
                                            mismatches.Add("source-" + map.OriginalSourceFaceIndex.Value + "/edge-" + i + ": stored=" + bst);
                                    }
                                }
                                finally { PartitionTopology.Dispose(aa); PartitionTopology.Dispose(bb); }
                            }
                        }
                        finally { PartitionTopology.Dispose(output); }
                    }
                }
                finally { PartitionTopology.Dispose(source); }
                File.WriteAllText(Path.Combine(Program.Artifacts, "cut.planar-transport.json"), JsonSerializer.Serialize(new { checkedEdges, mismatches }));
                Check.True(checkedEdges > 0, "Actual supplied planar trim occurrences checked");
                Check.Equal(before, PartitionTopology.Fingerprint(input.Shape), "Planar transport leaves processing input unchanged");
                Check.Equal(0, mismatches.Count, "Rigid output must retain independent exact stored source planar pcurves: " + string.Join("; ", mismatches.Take(4)));
            }));
            cases.Add("Validation.SuppliedPlanarCorrespondence", () => ScopeChecks.Run(() =>
            {
                using var input = ScopeChecks.Import("3dtube_cut.STEP");
                string hash = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(input.SourcePath))).ToLowerInvariant();
                using var pieces = TubeUnbender.Unbend(input.Shape, CarrierChecks.Policy(input.Facts), hash);
                using var joined = SolidAssembler.Join(pieces);
                var source = PartitionTopology.Items(input.Shape, TopAbs_ShapeEnum.FACE);
                var output = PartitionTopology.Items(joined.Shape, TopAbs_ShapeEnum.FACE);
                var unresolved = new List<string>(); int checkedPairs = 0;
                var identity = new StationedTransform(Frame.Initial(Vec3.Zero, Vec3.ZAxis, 0, CarrierChecks.Policy(input.Facts)), 0);
                try
                {
                    foreach (var row in joined.Exterior)
                    {
                        using var before = row.Prefuse.ToFace(); using var after = output[row.FinalIndex].ToFace();
                        using var surface = BRep_Tool.Surface(before);
                        if (!(surface is Geom_Plane)) continue;
                        var assembly = BoundedFaceComparer.Compare(before, after, identity);
                        checkedPairs++; if (assembly.Status != "Verified") unresolved.Add("final-" + row.FinalIndex + "/assembly");
                        if (row.SourceIndex.HasValue)
                        {
                            using var original = source[row.SourceIndex.Value].ToFace();
                            var originalComparison = BoundedFaceComparer.Compare(original, after, pieces.Pieces[row.Piece].SourceToStraight);
                            checkedPairs++; if (originalComparison.Status != "Verified") unresolved.Add("final-" + row.FinalIndex + "/source-" + row.SourceIndex.Value);
                        }
                    }
                    var report = GeometryVerifier.Verify(joined, input.ReferenceVerification);
                    File.WriteAllText(Path.Combine(Program.Artifacts, "cut.p11e.json"), JsonSerializer.Serialize(report));
                    File.WriteAllText(Path.Combine(Program.Artifacts, "cut.planar-pairs.json"), JsonSerializer.Serialize(new { checkedPairs, unresolved }));
                    Check.True(report.Status == "Unverified" && !report.GeometryCertified && !report.MaximumErrorUpperBoundMm.HasValue, "Unresolved stages retain the full-job guard");
                    Check.True(checkedPairs > 0, "Actual planar pairs covered");
                    Check.Equal(0, unresolved.Count, "Every supplied planar pair must have a continuous bound: " + string.Join("; ", unresolved));
                }
                finally { PartitionTopology.Dispose(source); PartitionTopology.Dispose(output); }
            }));
        }
    }
}
