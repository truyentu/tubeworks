using System;
using System.Collections.Generic;
using System.Globalization;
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
    internal static class JoinChecks
    {
        private static string Text(TopoDS_Shape s) { using (var w = new StringWriter(CultureInfo.InvariantCulture)) { BRepTools.Write(s, w); return w.ToString(); } }
        private static string SourceHash(ImportedStep input) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(input.SourcePath))).ToLowerInvariant();
        private static TopoDS_Shape Item(TopoDS_Shape s, TopAbs_ShapeEnum type, int i = 0)
        { using (var e = new TopExp_Explorer(s, type, TopAbs_ShapeEnum.SHAPE)) for (; e.More(); e.Next(), i--) if (i == 0) return e.Current(); throw new InvalidOperationException("Missing native item"); }
        private static void Save(string name, JoinedTube joined)
        {
            File.WriteAllText(Path.Combine(Program.Artifacts, name + ".join.json"), JsonSerializer.Serialize(joined.Report));
            Check.True(BRepTools.Write(joined.Shape, Path.Combine(Program.Artifacts, name + ".joined.brep")), "Joined diagnostic BREP");
            for (int i = 0; i < joined.Regions.Count; i++) Check.True(BRepTools.Write(joined.Regions[i].Shape, Path.Combine(Program.Artifacts, name + ".final-region-" + i + ".brep")), "Actual final region");
        }
        private static void AssertJoined(JoinedTube joined, double length)
        {
            var facts = SolidInspector.Inspect(joined.Shape);
            Check.True(facts.Valid && facts.ExactValid && facts.SolidCount == 1 && facts.VolumeMm3 > 0, "One exact-valid positive final solid");
            Check.True(joined.Report.Joined && !joined.Report.GeometryCertified && joined.Report.MaximumErrorUpperBoundMm == null && joined.Report.Status == "Unverified", "Assembly is provisional");
            Check.Equal(0, joined.Report.FreeEdges, "No sewing free edges"); Check.Equal(0, joined.Report.MultipleEdges, "No nonmanifold sewing edges"); Check.Equal(0, joined.Report.DeletedFaces, "No face removed by sewing");
            var topology = SurfaceTopologyInventory.Extract(joined.Shape);
            Check.True(topology.Edges.All(e => e.Uses.Count == 2 && e.Uses[0].Orientation != e.Uses[1].Orientation), "Actual boundary uses every edge twice with opposite orientation");
            var range = BoundedGeometry.Project(joined.Shape, Frame.Initial(Vec3.Zero, Vec3.ZAxis, 0, DatumChecks.Policy), DatumChecks.Policy);
            Check.Near(0, range.MinMm, DatumChecks.Policy.RecognizeLinearMm, "Start datum plane"); Check.Near(length, range.MaxMm, DatumChecks.Policy.RecognizeLinearMm, "Developed length");
            foreach (var r in joined.Report.Regions)
                foreach (var comparison in new[] { r.BeforeAfterComparison, r.SourceComparison }.Where(c => c != null))
                    Check.True(comparison.Status == "Unverified" && comparison.Forward.FaceCount == comparison.Forward.SampledFaceCount && comparison.Reverse.FaceCount == comparison.Reverse.SampledFaceCount
                        && comparison.Forward.EdgeOccurrenceCount == comparison.Forward.SampledEdgeOccurrenceCount && comparison.Reverse.EdgeOccurrenceCount == comparison.Reverse.SampledEdgeOccurrenceCount, "Full two-way final-region observations");
        }
        private static void Markers(TopoDS_Shape shape, bool reverse, double offset)
        {
            var expected = new[] { new Pnt(17, 0, 287.07963267948966), new Pnt(0, 17, 317.07963267948966), new Pnt(17, 0, 644.1592653589793), new Pnt(0, 17, 674.1592653589793) };
            var seen = new HashSet<int>();
            using (var e = new TopExp_Explorer(shape, TopAbs_ShapeEnum.FACE, TopAbs_ShapeEnum.SHAPE)) for (; e.More(); e.Next())
                using (var s = e.Current()) using (var f = s.ToFace()) using (var a = new BRepAdaptor_Surface(f, true))
                {
                    if (a.GetSurfaceType() != GeomAbs_SurfaceType.Cylinder) continue;
                    using (var c = a.Cylinder())
                    {
                        if (Math.Abs(c.Radius() - 2) > 1e-6 && Math.Abs(c.Radius() - 1.5) > 1e-6) continue;
                        var axis = c.Axis(); var o = axis.Location; var d = axis.Direction; int match = -1;
                        for (int i = 0; i < 4; i++)
                        {
                            var x = reverse ? -expected[i].X : expected[i].X; var y = expected[i].Y; var z = reverse ? 714.1592653589793 - expected[i].Z : expected[i].Z;
                            var p = new Pnt(Math.Cos(offset) * x + Math.Sin(offset) * y, -Math.Sin(offset) * x + Math.Cos(offset) * y, z);
                            if (new Vec(o, p).Crossed(new Vec(d.X, d.Y, d.Z)).Magnitude() > DatumChecks.Policy.RecognizeLinearMm) continue;
                            Check.Equal(-1, match, "Unique independent marker axis"); match = i;
                            var radial = new Vec3(p.X, p.Y, 0).Normalize(1e-9);
                            var bounds = BoundedGeometry.Project(f, Frame.Initial(Vec3.Zero, radial, 0, DatumChecks.Policy), DatumChecks.Policy);
                            Check.True(bounds.MinMm > 15 && bounds.MaxMm <= 17 + DatumChecks.Policy.RecognizeLinearMm, "Final marker remains on correct single wall");
                        }
                        Check.True(match >= 0 && seen.Add(match), "Every actual final marker maps exactly once");
                    }
                }
            Check.Equal(4, seen.Count, "All physical markers preserved after join");
        }
        internal static void Add(IDictionary<string, Action> cases)
        {
            cases.Add("Join.OneConnectedValidSolid", () => ScopeChecks.Run(() =>
            {
                foreach (var name in new[] { "3dtube_cut.STEP", "3dtube_ori.STEP" }) using (var input = ScopeChecks.Import(name))
                {
                    var before = Text(input.Shape);
                    using (var pieces = TubeUnbender.Unbend(input.Shape, CarrierChecks.Policy(input.Facts), SourceHash(input)))
                    {
                        var snapshots = pieces.Pieces.Select(p => Text(p.Shape)).ToArray();
                        using (var joined = SolidAssembler.Join(pieces))
                        {
                            AssertJoined(joined, pieces.Datum.TotalLengthMm); Check.Equal(name.Contains("cut") ? 43 : 24, joined.Report.Faces.Count, "All exterior faces accounted");
                            Check.Equal(12, joined.Report.RemovedInternalCaps, "Exactly six opposite internal cap pairs removed"); Save(name, joined);
                            Check.Equal(name.Contains("cut") ? 37 : 18, joined.Report.Faces.Count(f => f.OriginalSourceFaceIndex.HasValue), "Every original straight face has final lineage");
                        }
                        Check.True(snapshots.SequenceEqual(pieces.Pieces.Select(p => Text(p.Shape))), "Join cannot mutate P09 pieces");
                    }
                    Check.Equal(before, Text(input.Shape), "Join cannot mutate input processing BREP");
                }
            }));
            cases.Add("Join.NoOpenBoundary", () => ScopeChecks.Run(() =>
            {
                foreach (var angle in new[] { Math.PI / 2, Math.PI, 1.25 * Math.PI }) using (var shape = CarrierFixtureBuilder.BentTube(100, angle))
                using (var pieces = TubeUnbender.Unbend(shape, CarrierChecks.Policy(SolidInspector.Inspect(shape)), DatumChecks.Hash))
                {
                    var before = pieces.Pieces.Select(p => Text(p.Shape)).ToArray();
                    try
                    {
                        using (var joined = SolidAssembler.Join(pieces))
                        { AssertJoined(joined, 200 + 100 * angle); Check.Near(33 * Math.PI * (200 + 100 * angle), SolidInspector.Inspect(joined.Shape).VolumeMm3, DatumChecks.Policy.RecognizeLinearMm * 200, "Independent analytic fixture volume"); }
                    }
                    catch { for (int i = 0; i < pieces.Pieces.Count; i++) { File.WriteAllText(Path.Combine(Program.Artifacts, "piece-" + i + ".before.brep"), before[i]); File.WriteAllText(Path.Combine(Program.Artifacts, "piece-" + i + ".after.brep"), Text(pieces.Pieces[i].Shape)); } throw; }
                }
            }));
            cases.Add("Join.NoCutWallLoss", () => ScopeChecks.Run(() =>
            {
                using (var input = ScopeChecks.Import("3dtube_cut.STEP")) using (var pieces = TubeUnbender.Unbend(input.Shape, CarrierChecks.Policy(input.Facts), SourceHash(input))) using (var joined = SolidAssembler.Join(pieces))
                {
                    var splines = SurfaceSupportInventory.Extract(input.Shape).Where(p => p.NativeType == "BSplineSurface").Select(p => p.FaceIndex).ToHashSet();
                    var rows = joined.Report.Faces.Where(f => f.OriginalSourceFaceIndex.HasValue && splines.Contains(f.OriginalSourceFaceIndex.Value)).ToArray();
                    Check.Equal(5, rows.Length, "All five actual spline walls retain final ownership");
                    foreach (var row in rows)
                    {
                        using (var pref = Item(pieces.Pieces[row.PieceIndex].Shape, TopAbs_ShapeEnum.FACE, row.PrefuseFaceIndex)) using (var actual = Item(joined.Shape, TopAbs_ShapeEnum.FACE, row.FinalFaceIndex))
                        using (var a = pref.ToFace()) using (var b = actual.ToFace()) using (var sa = new BRepAdaptor_Surface(a, true)) using (var sb = new BRepAdaptor_Surface(b, true))
                        using (var x = sa.BSpline()) using (var y = sb.BSpline())
                        {
                            Check.Equal(x.NbUPoles(), y.NbUPoles(), "U poles"); Check.Equal(x.NbVPoles(), y.NbVPoles(), "V poles");
                            for (int u = 1; u <= x.NbUPoles(); u++) for (int v = 1; v <= x.NbVPoles(); v++)
                            { Check.True(x.Pole(u, v).Distance(y.Pole(u, v)) <= DatumChecks.Policy.RecognizeLinearMm, "Spline control net unchanged by join"); Check.Near(x.Weight(u, v), y.Weight(u, v), DatumChecks.Policy.RelativeFloor, "Spline weights unchanged"); }
                        }
                    }
                }
            }));
            cases.Add("Join.MarkedReverseOffset", () => ScopeChecks.Run(() =>
            {
                using (var shape = UnbendFixtureBuilder.Marked()) foreach (var end in new[] { "A", "B" })
                    using (var pieces = TubeUnbender.Unbend(shape, CarrierChecks.Policy(SolidInspector.Inspect(shape)), DatumChecks.Hash, end, Math.PI / 2)) using (var joined = SolidAssembler.Join(pieces))
                    { AssertJoined(joined, 714.1592653589793); Markers(joined.Shape, end == "B", Math.PI / 2); Save("marked-" + end, joined); }
            }));
            cases.Add("Join.FailureDoesNotPublish", () => ScopeChecks.Run(() =>
            {
                using (var shape = CarrierFixtureBuilder.BentTube(100, Math.PI / 2)) using (var pieces = TubeUnbender.Unbend(shape, CarrierChecks.Policy(SolidInspector.Inspect(shape)), DatumChecks.Hash))
                using (var shell = Item(pieces.Pieces[0].Shape, TopAbs_ShapeEnum.SHELL)) using (var face = Item(shell, TopAbs_ShapeEnum.FACE)) using (var builder = new BRep_Builder())
                { shell.Free(true); builder.Remove(shell, face); Program.ExpectCode("UnbendCorrespondenceFailure", () => { using (var bad = SolidAssembler.Join(pieces)) throw new InvalidOperationException("Invalid input accepted"); }); Check.True(!Directory.EnumerateFiles(Program.Artifacts, "*.step", SearchOption.AllDirectories).Any(), "Join never publishes STEP"); }
            }));
            cases.Add("Join.HealingOutsideBudgetFails", () => ScopeChecks.Run(() =>
            {
                using (var shape = CarrierFixtureBuilder.BentTube(100, Math.PI / 2)) using (var pieces = TubeUnbender.Unbend(shape, CarrierChecks.Policy(SolidInspector.Inspect(shape)), DatumChecks.Hash)) using (var joined = SolidAssembler.Join(pieces))
                using (var s = Item(joined.Shape, TopAbs_ShapeEnum.FACE)) using (var f = s.ToFace()) using (var builder = new BRep_Builder())
                { builder.UpdateFace(f, 0.006); Program.ExpectCode("JoinToleranceExceeded", () => joined.Verify()); Check.True(SolidInspector.Inspect(shape).MaxToleranceMm < 0.005, "Source tolerance unchanged"); }
            }));
            cases.Add("Join.ModifiedFinalCutWallRejected", () => ScopeChecks.Run(() =>
            {
                using (var shape = UnbendFixtureBuilder.Marked(false)) using (var pieces = TubeUnbender.Unbend(shape, CarrierChecks.Policy(SolidInspector.Inspect(shape)), DatumChecks.Hash)) using (var joined = SolidAssembler.Join(pieces))
                using (var shell = Item(joined.Shape, TopAbs_ShapeEnum.SHELL)) using (var face = Item(joined.Shape, TopAbs_ShapeEnum.FACE, joined.Report.Faces.First(f => f.Payload).FinalFaceIndex)) using (var builder = new BRep_Builder())
                { shell.Free(true); builder.Remove(shell, face); Program.ExpectCode("JoinCorrespondenceFailure", () => joined.Verify()); Check.True(SolidInspector.Inspect(shape).ExactValid, "Candidate mutation isolated from input"); }
            }));
            cases.Add("Join.SourceMutationRejected", () => ScopeChecks.Run(() =>
            {
                using (var shape = CarrierFixtureBuilder.BentTube(100, Math.PI / 2)) using (var pieces = TubeUnbender.Unbend(shape, CarrierChecks.Policy(SolidInspector.Inspect(shape)), DatumChecks.Hash)) using (var joined = SolidAssembler.Join(pieces))
                using (var s = Item(shape, TopAbs_ShapeEnum.FACE)) using (var f = s.ToFace()) using (var builder = new BRep_Builder())
                { builder.UpdateFace(f, 0.002); Program.ExpectCode("UnbendCorrespondenceFailure", () => joined.Verify()); Check.True(SolidInspector.Inspect(joined.Shape).MaxToleranceMm < 0.002, "Final deep copy isolated from source mutation"); }
            }));
            cases.Add("Join.DisposedParentRejected", () => ScopeChecks.Run(() =>
            {
                using (var shape = CarrierFixtureBuilder.BentTube(100, Math.PI / 2))
                using (var pieces = TubeUnbender.Unbend(shape, CarrierChecks.Policy(SolidInspector.Inspect(shape)), DatumChecks.Hash))
                using (var joined = SolidAssembler.Join(pieces))
                {
                    pieces.Dispose();
                    try { joined.Verify(); }
                    catch (ObjectDisposedException) { return; }
                    throw new InvalidOperationException("Borrowed P09 lifetime must be checked before native access.");
                }
            }));
        }
    }
}
