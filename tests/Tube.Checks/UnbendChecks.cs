using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using Macad.Occt;
using Tube.Cad;
using Tube.Domain;
using Tube.Testing;

namespace Tube.Checks
{
    internal static class UnbendChecks
    {
        private const double Total = 714.1592653589793;
        private static string Text(TopoDS_Shape shape) { using (var w = new StringWriter(CultureInfo.InvariantCulture)) { BRepTools.Write(shape, w); return w.ToString(); } }
        private static List<TopoDS_Shape> Faces(TopoDS_Shape s)
        { var items = new List<TopoDS_Shape>(); using (var e = new TopExp_Explorer(s, TopAbs_ShapeEnum.FACE, TopAbs_ShapeEnum.SHAPE)) for (; e.More(); e.Next()) items.Add(e.Current()); return items; }
        private static void Save(string name, UnbentTube result)
        {
            File.WriteAllText(Path.Combine(Program.Artifacts, name + ".unbend.json"), JsonSerializer.Serialize(result.Report));
            for (int i = 0; i < result.Pieces.Count; i++)
            {
                Check.True(BRepTools.Write(result.Pieces[i].Shape, Path.Combine(Program.Artifacts, name + ".piece-" + i + ".brep")), "Pre-fuse BREP saved");
                Check.True(BRepTools.Write(result.Pieces[i].SourceRegion, Path.Combine(Program.Artifacts, name + ".source-region-" + i + ".brep")), "Source region BREP saved for inverse validation");
            }
        }
        private static void AssertPieces(UnbentTube tube, int count)
        {
            Check.Equal(count, tube.Pieces.Count, "One pre-fuse solid per carrier segment");
            Check.True(!tube.Report.Joined && !tube.Report.GeometryCertified && tube.Report.MaximumErrorUpperBoundMm == null && tube.Report.Status == "Unverified", "No assembly/accuracy claim");
            foreach (var piece in tube.Pieces)
            {
                var facts = SolidInspector.Inspect(piece.Shape);
                Check.True(facts.ExactValid && facts.SolidCount == 1 && facts.VolumeMm3 > 0, "Exact-valid positive piece");
                var range = BoundedGeometry.Project(piece.Shape, Frame.Initial(Vec3.Zero, Vec3.ZAxis, 0, DatumChecks.Policy), DatumChecks.Policy);
                Check.Near(piece.Segment.StartStationMm, range.MinMm, DatumChecks.Policy.RecognizeLinearMm, "Piece starts at developed station");
                Check.Near(piece.Segment.EndStationMm, range.MaxMm, DatumChecks.Policy.RecognizeLinearMm, "Piece ends at developed station");
            }
            foreach (var p in tube.Report.Pieces.Where(x => x.Comparison != null))
            {
                Check.True(p.Comparison.Status == "Unverified" && p.Comparison.Forward.FaceCount == p.Comparison.Forward.SampledFaceCount
                    && p.Comparison.Reverse.FaceCount == p.Comparison.Reverse.SampledFaceCount && p.Comparison.MeasuredMaximumMm < 0.005, "Full-wall inverse comparison observations");
                Check.True(p.FaceMap.All(f => f.OriginalSourceFaceIndex.HasValue != f.PartitionCapIndex.HasValue), "Every rigid face identifies its original source face or partition cap");
                Check.True(p.SourceFaceIds.OrderBy(i => i).SequenceEqual(p.FaceMap.Where(f => f.OriginalSourceFaceIndex.HasValue).Select(f => f.OriginalSourceFaceIndex.Value).OrderBy(i => i)), "Original source IDs map exactly once to actual rigid output faces");
            }
        }
        // Oracle uses fixed source coordinates and numbers, never Frame/ToStraight.
        private static Pnt Oracle(Pnt p, int line, bool reverse = false, double offset = 0)
        {
            var x = 200 - p.Z;
            var y = line == 2 ? p.Y : 400 - p.X;
            var z = line == 2 ? 257.07963267948966 + p.X - 100 : 614.1592653589793 + p.Y - 100;
            if (reverse) { x = -x; z = Total - z; }
            return new Pnt(Math.Cos(offset) * x + Math.Sin(offset) * y, -Math.Sin(offset) * x + Math.Cos(offset) * y, z);
        }
        private static void Markers(UnbentTube tube, bool reverse, double offset)
        {
            // Physical cylindrical cut walls, not transformed coordinates alone.
            var expected = new[] { new Pnt(130, 0, 183), new Pnt(160, 17, 200), new Pnt(400, 130, 183), new Pnt(383, 160, 200) };
            int found = 0;
            foreach (var piece in tube.Pieces.Where(p => p.Segment.Kind == CarrierSegmentKind.Line))
            using (var e = new TopExp_Explorer(piece.Shape, TopAbs_ShapeEnum.FACE, TopAbs_ShapeEnum.SHAPE))
            for (; e.More(); e.Next()) using (var item = e.Current()) using (var face = item.ToFace()) using (var a = new BRepAdaptor_Surface(face, true))
            {
                if (a.GetSurfaceType() != GeomAbs_SurfaceType.Cylinder) continue;
                using var cylinder = a.Cylinder(); var radius = cylinder.Radius();
                if (Math.Abs(radius - 2) > 1e-6 && Math.Abs(radius - 1.5) > 1e-6) continue;
                var line = piece.Segment.StartStationMm < (reverse ? 200 : 400) ? (reverse ? 3 : 2) : (reverse ? 2 : 3);
                var index = (line == 2 ? 0 : 2) + (Math.Abs(radius - 2) < 1e-6 ? 0 : 1);
                var point = Oracle(expected[index], line, reverse, offset);
                var axis = cylinder.Axis(); var d = axis.Direction; var o = axis.Location;
                var v = new Vec(o, point); var t = new Vec(d.X, d.Y, d.Z);
                Check.True(v.Crossed(t).Magnitude() <= DatumChecks.Policy.RecognizeLinearMm, "Independent marker axis position/clocking after both bends");
                var radial = new Vec3(point.X, point.Y, 0).Normalize(1e-9);
                var projection = BoundedGeometry.Project(face, Frame.Initial(Vec3.Zero, radial, 0, DatumChecks.Policy), DatumChecks.Policy);
                Check.True(projection.MinMm > 15 && projection.MaxMm <= 17 + DatumChecks.Policy.RecognizeLinearMm, "Hole is on the correct single wall, no mirror/opposite-wall cut");
                found++;
            }
            Check.Equal(4, found, "All four one-sided asymmetric downstream marker walls present exactly once");
        }
        private static void FullWallOracle(UnbentTube tube)
        {
            int splineFaces = 0, bevelFaces = 0; var evidence = new List<object>();
            foreach (var piece in tube.Pieces.Where(p => p.Segment.Kind == CarrierSegmentKind.Line && p.Segment.StartStationMm > 1))
            {
                var line = piece.Segment.StartStationMm < 400 ? 2 : 3;
                var source = Faces(piece.SourceRegion); var output = Faces(piece.Shape);
                try
                {
                    foreach (var row in piece.FaceMap)
                    using (var sf = source[row.SourceFaceIndex].ToFace()) using (var of = output[row.OutputFaceIndex].ToFace())
                    using (var a = new BRepAdaptor_Surface(sf, true)) using (var b = new BRepAdaptor_Surface(of, true))
                    {
                        Check.Equal(a.GetSurfaceType(), b.GetSurfaceType(), "Cut support type preserved");
                        Check.Near(a.FirstUParameter(), b.FirstUParameter(), 1e-10, "Bounded U trim unchanged"); Check.Near(a.LastUParameter(), b.LastUParameter(), 1e-10, "Bounded U end unchanged");
                        Check.Near(a.FirstVParameter(), b.FirstVParameter(), 1e-10, "Bounded V trim unchanged"); Check.Near(a.LastVParameter(), b.LastVParameter(), 1e-10, "Bounded V end unchanged");
                        for (int i = 0; i < 3; i++)
                        {
                            var u = a.FirstUParameter() + (a.LastUParameter() - a.FirstUParameter()) * (i + 1) / 4;
                            var v = a.FirstVParameter() + (a.LastVParameter() - a.FirstVParameter()) * (3 - i) / 4;
                            Check.True(Oracle(a.Value(u, v), line).Distance(b.Value(u, v)) <= DatumChecks.Policy.RecognizeLinearMm, "Independent full surface map, including interior wall");
                        }
                        if (a.GetSurfaceType() == GeomAbs_SurfaceType.SurfaceOfExtrusion)
                        using (var ac = a.BasisCurve()) using (var bc = b.BasisCurve())
                        {
                            if (ac.GetCurveType() != GeomAbs_CurveType.BSplineCurve) continue;
                            using (var x = ac.BSpline()) using (var y = bc.BSpline())
                            {
                                Check.True(x.IsRational() && y.IsRational(), "Rational spline cut wall survives");
                                Check.Equal(x.NbPoles(), y.NbPoles(), "Complete spline control net retained");
                                var controls = new List<object>();
                                for (int i = 1; i <= x.NbPoles(); i++)
                                {
                                    var p = x.Pole(i); var expected = Oracle(p, line); var q = y.Pole(i);
                                    Check.True(expected.Distance(q) <= DatumChecks.Policy.RecognizeLinearMm, "Independent spline pole map"); Check.Near(x.Weight(i), y.Weight(i), 1e-12, "Rational weights unchanged");
                                    controls.Add(new { Source = new[] { p.X, p.Y, p.Z }, Expected = new[] { expected.X, expected.Y, expected.Z }, Actual = new[] { q.X, q.Y, q.Z }, SourceWeight = x.Weight(i), OutputWeight = y.Weight(i) });
                                }
                                evidence.Add(new { Line = line, row.SourceFaceIndex, row.OutputFaceIndex, Controls = controls, Trim = new[] { a.FirstUParameter(), a.LastUParameter(), a.FirstVParameter(), a.LastVParameter() } });
                                splineFaces++;
                            }
                        }
                        if (a.GetSurfaceType() == GeomAbs_SurfaceType.Plane)
                        { var n = a.Plane().Axis.Direction; if (Math.Abs(n.Z) > 0.1 && Math.Abs(n.Z) < 0.95) bevelFaces++; }
                    }
                }
                finally { foreach (var f in source) f.Dispose(); foreach (var f in output) f.Dispose(); }
            }
            Check.True(splineFaces >= 4, "Full-wall rational slot intersects inner and outer tube walls after each bend");
            Check.True(bevelFaces >= 2, "Downstream oblique cut walls survive");
            File.WriteAllText(Path.Combine(Program.Artifacts, "marked-full.spline-oracle.json"), JsonSerializer.Serialize(evidence));
        }
        private static void SuppliedSplineNets(UnbentTube tube)
        {
            int count = 0; var evidence = new List<object>();
            foreach (var piece in tube.Pieces.Where(p => p.Segment.Kind == CarrierSegmentKind.Line))
            {
                var source = Faces(piece.SourceRegion); var output = Faces(piece.Shape);
                var policy = CarrierChecks.Policy(SolidInspector.Inspect(piece.SourceRegion));
                try
                {
                    foreach (var row in piece.FaceMap)
                    using (var sf = source[row.SourceFaceIndex].ToFace()) using (var of = output[row.OutputFaceIndex].ToFace())
                    using (var a = new BRepAdaptor_Surface(sf, true)) using (var b = new BRepAdaptor_Surface(of, true))
                    {
                        if (a.GetSurfaceType() != GeomAbs_SurfaceType.BSplineSurface) continue;
                        using (var x = a.BSpline()) using (var y = b.BSpline())
                        {
                            Check.Equal(x.NbUPoles(), y.NbUPoles(), "Real spline U control count"); Check.Equal(x.NbVPoles(), y.NbVPoles(), "Real spline V control count");
                            Check.Equal(x.UDegree(), y.UDegree(), "Real spline U degree"); Check.Equal(x.VDegree(), y.VDegree(), "Real spline V degree");
                            Check.Equal(x.NbUKnots(), y.NbUKnots(), "Real spline U knot count"); Check.Equal(x.NbVKnots(), y.NbVKnots(), "Real spline V knot count");
                            var controls = new List<object>();
                            for (int u = 1; u <= x.NbUPoles(); u++) for (int v = 1; v <= x.NbVPoles(); v++)
                            {
                                var p = x.Pole(u, v); var q = y.Pole(u, v); var expected = piece.SourceToStraight.ToStraight(new Vec3(p.X, p.Y, p.Z));
                                Check.True(new Pnt(expected.X, expected.Y, expected.Z).Distance(q) <= policy.BaseMm, "Real spline control net rigid copy");
                                Check.Near(x.Weight(u, v), y.Weight(u, v), policy.RelativeFloor, "Real spline weight unchanged");
                                controls.Add(new { Source = new[] { p.X, p.Y, p.Z }, Output = new[] { q.X, q.Y, q.Z }, SourceWeight = x.Weight(u, v), OutputWeight = y.Weight(u, v) });
                            }
                            for (int i = 1; i <= x.NbUKnots(); i++) { Check.Near(x.UKnot(i), y.UKnot(i), policy.RelativeFloor, "Real spline U knot"); Check.Equal(x.UMultiplicity(i), y.UMultiplicity(i), "Real spline U multiplicity"); }
                            for (int i = 1; i <= x.NbVKnots(); i++) { Check.Near(x.VKnot(i), y.VKnot(i), policy.RelativeFloor, "Real spline V knot"); Check.Equal(x.VMultiplicity(i), y.VMultiplicity(i), "Real spline V multiplicity"); }
                            evidence.Add(new { piece.Segment.SourceSegmentIndex, row.SourceFaceIndex, row.OutputFaceIndex, Controls = controls }); count++;
                        }
                    }
                }
                finally { foreach (var f in source) f.Dispose(); foreach (var f in output) f.Dispose(); }
            }
            Check.Equal(5, count, "Every real B-spline cut wall/control net retained");
            File.WriteAllText(Path.Combine(Program.Artifacts, "3dtube_cut.STEP.spline-oracle.json"), JsonSerializer.Serialize(evidence));
        }
        internal static void Add(IDictionary<string, Action> cases)
        {
            cases.Add("Unbend.ExtrusionEnvelope", () => ScopeChecks.Run(() =>
            {
                using (var poles = new TColgp_Array1OfPnt(1, 4)) using (var weights = new TColStd_Array1OfReal(1, 4))
                using (var knots = new TColStd_Array1OfReal(1, 2)) using (var mult = new TColStd_Array1OfInteger(1, 2))
                {
                    for (int i = 0; i < 4; i++) { poles.SetValue(i + 1, new Pnt(0, new[] { -5.0, -5, 5, 5 }[i], new[] { 30.0, 40, 40, 30 }[i])); weights.SetValue(i + 1, i == 0 || i == 3 ? 1 : 2); }
                    knots.SetValue(1, 0); knots.SetValue(2, 1); mult.SetValue(1, 4); mult.SetValue(2, 4);
                    using (var curve = new Geom_BSplineCurve(poles, weights, knots, mult, 3, false)) using (var surface = new Geom_SurfaceOfLinearExtrusion(curve, new Dir(1, 0, 0)))
                    {
                    foreach (var end in new[] { 1.0, 0.25 })
                    using (var maker = new BRepBuilderAPI_MakeFace(surface, 0, end, 10, 20, 1e-7)) using (var face = maker.Shape())
                    {
                        var before = Text(face); var range = BoundedGeometry.Project(face, Frame.Initial(Vec3.Zero, Vec3.ZAxis, 0, DatumChecks.Policy), DatumChecks.Policy);
                        Check.Near(end > 0.5 ? 270.0 / 7 : 37.2, range.MaxMm, DatumChecks.Policy.RecognizeLinearMm, "Analytic rational extrusion peak respects trim");
                        Check.Near(30, range.MinMm, DatumChecks.Policy.RecognizeLinearMm, "Rational extrusion minimum"); Check.Equal(before, Text(face), "Enclosure conversion never changes source");
                    }
                    using (var maker = new BRepBuilderAPI_MakeFace(surface, -0.1, 1.1, 10, 20, 1e-7)) using (var face = maker.Shape())
                    {
                        bool rejected = false;
                        try { BoundedGeometry.Project(face, Frame.Initial(Vec3.Zero, Vec3.ZAxis, 0, DatumChecks.Policy), DatumChecks.Policy); }
                        catch (CadException error) { rejected = error.Code == "UnresolvedExtrema" && error.Message.Contains("continuation"); }
                        Check.True(rejected, "Extrusion continuation must reject before a converter can clamp source bounds");
                    }
                    }
                }
            }));
            cases.Add("Unbend.RigidStraightPreservesFullWallCut", () => ScopeChecks.Run(() =>
            {
                using (var shape = UnbendFixtureBuilder.Marked())
                {
                    Check.True(SolidInspector.Inspect(shape).ExactValid, "Independent marked fixture exact-valid");
                    var before = Text(shape);
                    using (var tube = TubeUnbender.Unbend(shape, CarrierChecks.Policy(SolidInspector.Inspect(shape)), DatumChecks.Hash))
                    { AssertPieces(tube, 5); FullWallOracle(tube); Markers(tube, false, 0); Save("marked-full", tube); tube.Verify(); }
                    Check.Equal(before, Text(shape), "Input geometry/trim/tolerances unchanged");
                }
            }));
            cases.Add("Unbend.NonPlanarFrameClocking", () => ScopeChecks.Run(() =>
            {
                using (var shape = UnbendFixtureBuilder.Marked(false)) using (var tube = TubeUnbender.Unbend(shape, CarrierChecks.Policy(SolidInspector.Inspect(shape)), DatumChecks.Hash))
                { Check.Near(Total, tube.Datum.TotalLengthMm, 1e-9, "Independent length"); Markers(tube, false, 0); AssertPieces(tube, 5); Save("marked", tube); }
            }));
            cases.Add("Unbend.ReverseStartEnd", () => ScopeChecks.Run(() =>
            {
                using (var shape = UnbendFixtureBuilder.Marked(false)) using (var tube = TubeUnbender.Unbend(shape, CarrierChecks.Policy(SolidInspector.Inspect(shape)), DatumChecks.Hash, "B"))
                { Check.Near(Total, tube.Datum.TotalLengthMm, 1e-9, "Reverse independent length"); Markers(tube, true, 0); AssertPieces(tube, 5); Save("marked-reverse", tube); }
            }));
            cases.Add("Unbend.OffsetClocking", () => ScopeChecks.Run(() =>
            {
                using (var shape = UnbendFixtureBuilder.Marked(false)) foreach (var end in new[] { "A", "B" })
                using (var tube = TubeUnbender.Unbend(shape, CarrierChecks.Policy(SolidInspector.Inspect(shape)), DatumChecks.Hash, end, Math.PI / 2))
                { Markers(tube, end == "B", Math.PI / 2); Check.Near(Total, tube.Datum.TotalLengthMm, 1e-9, "Offset does not change station"); Save("marked-offset-" + end, tube); }
            }));
            cases.Add("Unbend.CLRNotOuterRadiusLength", () => ScopeChecks.Run(() =>
            {
                foreach (var angle in new[] { Math.PI / 2, Math.PI, 1.25 * Math.PI })
                using (var shape = CarrierFixtureBuilder.BentTube(100, angle)) using (var tube = TubeUnbender.Unbend(shape, CarrierChecks.Policy(SolidInspector.Inspect(shape)), DatumChecks.Hash))
                { Check.Near(200 + 100 * angle, tube.Datum.TotalLengthMm, 1e-9, "Length uses CLR"); var arc = tube.Pieces.Single(p => p.Segment.Kind == CarrierSegmentKind.Arc); Check.Near(33 * Math.PI * 100 * angle, SolidInspector.Inspect(arc.Shape).VolumeMm3, 1e-5, "Independent annulus volume"); AssertPieces(tube, 3); }
            }));
            cases.Add("Unbend.CutOnlyInput", () => ScopeChecks.Run(() =>
            {
                foreach (var name in new[] { "3dtube_cut.STEP", "3dtube_ori.STEP" }) using (var input = ScopeChecks.Import(name))
                {
                    var hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(Path.Combine(Program.Root, "docs", name)))).ToLowerInvariant();
                    var before = Text(input.Shape);
                    using (var tube = TubeUnbender.Unbend(input.Shape, CarrierChecks.Policy(input.Facts), hash))
                    { AssertPieces(tube, 7); Check.Near(name.Contains("cut") ? 1474.6297119322462 : 1505.309592801548, tube.Datum.TotalLengthMm, 1e-7, "CutEnvelope length, no stock reconstruction"); Check.Equal(name.Contains("cut") ? 37 : 18, tube.Report.Pieces.Where(p => p.Kind == CarrierSegmentKind.Line).Sum(p => p.SourceFaceIds.Count), "All original straight faces including cut walls"); if (name.Contains("cut")) SuppliedSplineNets(tube); Save(name, tube); }
                    if (name == "3dtube_ori.STEP")
                    {
                        using (var rotated = TubeUnbender.Unbend(input.Shape, CarrierChecks.Policy(input.Facts), hash, "A", 15.0 * Math.PI / 180.0))
                            AssertPieces(rotated, 7);
                    }
                    Check.Equal(before, Text(input.Shape), "Supplied processing shape unchanged");
                }
            }));
            cases.Add("Unbend.ModifiedPieceRejected", () => ScopeChecks.Run(() =>
            {
                using (var shape = CarrierFixtureBuilder.BentTube(100, Math.PI / 2)) using (var tube = TubeUnbender.Unbend(shape, CarrierChecks.Policy(SolidInspector.Inspect(shape)), DatumChecks.Hash))
                using (var e = new TopExp_Explorer(tube.Pieces[0].Shape, TopAbs_ShapeEnum.SHELL, TopAbs_ShapeEnum.SHAPE)) using (var shell = e.Current())
                using (var f = new TopExp_Explorer(shell, TopAbs_ShapeEnum.FACE, TopAbs_ShapeEnum.SHAPE)) using (var face = f.Current()) using (var builder = new BRep_Builder())
                { shell.Free(true); builder.Remove(shell, face); Program.ExpectCode("UnbendCorrespondenceFailure", () => tube.Verify()); Check.True(SolidInspector.Inspect(shape).ExactValid, "Output edits cannot mutate source"); }
            }));
        }
    }
}
