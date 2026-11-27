using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Macad.Occt;
using Tube.Cad;
using Tube.Domain;
using Tube.Testing;

namespace Tube.Checks
{
    internal static class DatumChecks
    {
        internal const string Hash = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";
        internal static NumericalPolicy Policy => NumericalPolicy.Create(1e-7, 1e-7, 500, 34);
        internal static TopoDS_Shape BumpFace(double peak, bool localized = false, double trim = 1)
        {
            var degree = localized ? 8 : 2;
            var peakBasis = localized ? Math.Pow(7.0 / 8, 7) : 0.5;
            using (var poles = new TColgp_Array2OfPnt(1, degree + 1, 1, degree + 1))
            {
                for (int i = 0; i <= degree; i++) for (int j = 0; j <= degree; j++)
                    poles.SetValue(i + 1, j + 1, new Pnt(10.0 * i / degree, 10.0 * j / degree, i == 1 && j == 1 ? peak / (peakBasis * peakBasis) : 0));
                using (var surface = new Geom_BezierSurface(poles))
                using (var face = new BRepBuilderAPI_MakeFace(surface, 0, trim, 0, trim, 1e-7)) return face.Shape();
            }
        }
        internal static void Add(IDictionary<string, Action> cases)
        {
            cases.Add("Datum.SurfaceInteriorAndTrimmedExtrema", () => ScopeChecks.Run(() =>
            {
                var frame = Frame.Initial(Vec3.Zero, Vec3.ZAxis, 0, Policy);
                using (var face = BumpFace(10))
                {
                    using (var nativeFace = face.ToFace()) using (var surface = new BRepAdaptor_Surface(nativeFace, true))
                    {
                        var directPeak = surface.Value(0.5, 0.5);
                        File.WriteAllText(Path.Combine(Program.Artifacts, "bezier-extrema-diagnostic.json"), System.Text.Json.JsonSerializer.Serialize(new
                        { centerZ = directPeak.Z, u0 = surface.FirstUParameter(), u1 = surface.LastUParameter(), v0 = surface.FirstVParameter(), v1 = surface.LastVParameter() }));
                        Check.Near(10, directPeak.Z, 1e-12, "Native surface confirms analytical interior peak");
                    }
                    var range = BoundedGeometry.Project(face, frame, Policy);
                    Check.Near(10, range.MaxMm, 1e-5, "Interior maximum, all boundary vertices are z=0");
                    Check.Near(0, range.MinMm, 1e-5, "Surface boundary minimum");
                    Check.True(range.MaximumErrorBoundMm == null, "Kernel resolution is not formal proof");
                }
                using (var trimmed = BumpFace(10, false, 0.25))
                    Check.Near(5.625, BoundedGeometry.Project(trimmed, frame, Policy).MaxMm, 1e-5, "Excluded underlying surface peak must not become terminal datum");
            }));
            cases.Add("Datum.CircleExtremumBetweenVertices", () => ScopeChecks.Run(() =>
            {
                using (var maker = new BRepPrimAPI_MakeCylinder(17, 200)) using (var shape = maker.Shape())
                {
                    var range = BoundedGeometry.Project(shape, Frame.Initial(Vec3.Zero, Vec3.XAxis, 0, Policy), Policy);
                    Check.Near(-17, range.MinMm, 1e-5, "Circle minimum is not a seam vertex");
                    Check.Near(17, range.MaxMm, 1e-5, "Circle maximum");
                }
            }));
            cases.Add("Datum.SplineContinuationControlNetEnclosure", () => ScopeChecks.Run(() =>
            {
                using (var poles = new TColgp_Array2OfPnt(1, 2, 1, 2))
                {
                    poles.SetValue(1, 1, new Pnt(0, 0, 0)); poles.SetValue(1, 2, new Pnt(0, 10, 0));
                    poles.SetValue(2, 1, new Pnt(10, 0, 10)); poles.SetValue(2, 2, new Pnt(10, 10, 10));
                    using (var bezier = new Geom_BezierSurface(poles)) using (var spline = GeomConvert.SurfaceToBSplineSurface(bezier))
                    using (var maker = new BRepBuilderAPI_MakeFace(spline, -0.1, 1.1, 0, 1, 1e-7)) using (var face = maker.Shape())
                    {
                        var range = BoundedGeometry.Project(face, Frame.Initial(Vec3.Zero, Vec3.ZAxis, 0, Policy), Policy);
                        Check.Near(-1, range.MinMm, 1e-5, "Continuation before first knot remains geometry");
                        Check.Near(11, range.MaxMm, 1e-5, "Continuation beyond last knot must be enclosed");
                    }
                }
            }));
            cases.Add("Datum.NativeLengthFramesAndReverse", () => ScopeChecks.Run(() =>
            {
                using (var tube = CarrierFixtureBuilder.BentTube(100, Math.PI / 2))
                {
                    var policy = CarrierChecks.Policy(SolidInspector.Inspect(tube));
                    var a = DatumResolver.Resolve(tube, policy, Hash);
                    var b = DatumResolver.Resolve(tube, policy, Hash, "B", 0.3);
                    Check.Near(200 + 50 * Math.PI, a.TotalLengthMm, 1e-5, "Independent native quarter-bend length");
                    Check.Near(a.TotalLengthMm, b.TotalLengthMm, 1e-6, "Reversed length is unchanged");
                    Check.Near(0, (a.EndA.Marker - b.EndA.Marker).Length, 1e-7, "Stable A marker");
                    Check.Near(0, (a.Segments[0].Start - b.Segments.Last().End).Length, 1e-7, "Reverse endpoint correspondence");
                    foreach (var segment in a.Segments.Concat(b.Segments))
                        Check.Near(1, segment.StartFrame.R.Cross(segment.StartFrame.S).Dot(segment.StartFrame.T), 1e-12, "Proper frame");
                    Check.True(a.TerminalDatumResolved && !a.GeometryCertified, "Resolved kernel datum is not certified unbend");
                    Program.ExpectCode("SourceHashMismatch", () => a.RequireSourceHash(new string('f', 64)));
                    File.WriteAllText(Path.Combine(Program.Artifacts, "quarter.datum.json"), System.Text.Json.JsonSerializer.Serialize(a));
                }
                using (var nonplanar = CarrierFixtureBuilder.Nonplanar())
                {
                    var result = DatumResolver.Resolve(nonplanar, CarrierChecks.Policy(SolidInspector.Inspect(nonplanar)), Hash);
                    Check.Near(300 + 100 * Math.PI, result.TotalLengthMm, 1e-5, "Independent nonplanar developed length");
                }
            }));
            cases.Add("Datum.StraightTubeTwoEnvelopes", () => ScopeChecks.Run(() =>
            {
                using (var outerMaker = new BRepPrimAPI_MakeCylinder(17, 200)) using (var boreMaker = new BRepPrimAPI_MakeCylinder(16, 200))
                using (var outer = outerMaker.Shape()) using (var bore = boreMaker.Shape()) using (var cut = new BRepAlgoAPI_Cut(outer, bore)) using (var shape = cut.Shape())
                {
                    var result = DatumResolver.Resolve(shape, CarrierChecks.Policy(SolidInspector.Inspect(shape)), Hash);
                    Check.Equal(1, result.Segments.Count, "Straight-only datum");
                    Check.Near(200, result.TotalLengthMm, 1e-5, "Full straight length");
                    Check.Near(0, result.EndA.Marker.Z, 1e-5, "Envelope A"); Check.Near(200, result.EndB.Marker.Z, 1e-5, "Envelope B");
                }
            }));
            cases.Add("Datum.RoundedTerminalBeyondBoundaryVertices", () => ScopeChecks.Run(() =>
            {
                using (var outerMaker = new BRepPrimAPI_MakeCylinder(17, 100)) using (var boreMaker = new BRepPrimAPI_MakeCylinder(16, 100))
                using (var outer = outerMaker.Shape()) using (var bore = boreMaker.Shape()) using (var cut = new BRepAlgoAPI_Cut(outer, bore)) using (var tube = cut.Shape())
                using (var capMaker = new BRepPrimAPI_MakeTorus(new Ax2(new Pnt(0, 0, 100), new Dir(0, 0, 1)), 16.5, 0.5))
                using (var cap = capMaker.Shape()) using (var fuse = new BRepAlgoAPI_Fuse(tube, cap)) using (var shape = fuse.Shape())
                {
                    var facts = SolidInspector.Inspect(shape); Check.True(facts.ExactValid && facts.SolidCount == 1, "Independent rounded-cap tube fixture");
                    double vertexMax = double.NegativeInfinity;
                    using (var explorer = new TopExp_Explorer(shape, TopAbs_ShapeEnum.VERTEX, TopAbs_ShapeEnum.SHAPE))
                    for (; explorer.More(); explorer.Next()) using (var item = explorer.Current()) using (var vertex = item.ToVertex()) vertexMax = Math.Max(vertexMax, BRep_Tool.Pnt(vertex).Z);
                    var result = DatumResolver.Resolve(shape, CarrierChecks.Policy(facts), Hash);
                    Check.Near(100.5, result.EndB.Marker.Z, 1e-5, "Full terminal portion reaches torus crown");
                    Check.True(result.EndB.Marker.Z - vertexMax > 0.49, "Vertex-only extrema would miss terminal crown");
                    Check.Near(100.5, result.TotalLengthMm, 1e-5, "CutEnvelope length includes complete rounded terminal material");
                    File.WriteAllText(Path.Combine(Program.Artifacts, "rounded-terminal.datum.json"), System.Text.Json.JsonSerializer.Serialize(new { facts, vertexMax, result }));
                }
            }));
            cases.Add("Datum.SuppliedOriginalOracleAndCutEnvelope", () => ScopeChecks.Run(() =>
            {
                foreach (var name in new[] { "3dtube_ori.STEP", "3dtube_cut.STEP" }) using (var input = ScopeChecks.Import(name))
                {
                    var realHash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(Path.Combine(Program.Root, "docs", name)))).ToLowerInvariant();
                    var result = DatumResolver.Resolve(input.Shape, CarrierChecks.Policy(input.Facts), realHash);
                    Check.True(result.TotalLengthMm > 0 && result.Segments.All(x => x.LengthMm > 0), "Finite resolved lengths");
                    if (name.Contains("ori")) Check.Near(1505.309593, result.TotalLengthMm, 1e-5, "Independent rounded original length oracle");
                    File.WriteAllText(Path.Combine(Program.Artifacts, name + ".datum.json"), System.Text.Json.JsonSerializer.Serialize(result));
                }
            }));
            cases.Add("Datum.ReloadedCutRetainsEndpointsAndSourceIdentity", () => ScopeChecks.Run(() =>
            {
                var path = Path.Combine(Program.Root, "docs", "3dtube_cut.STEP");
                var hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(path))).ToLowerInvariant();
                using (var first = ScopeChecks.Import("3dtube_cut.STEP")) using (var second = ScopeChecks.Import("3dtube_cut.STEP"))
                {
                    var policy = CarrierChecks.Policy(first.Facts);
                    var a = DatumResolver.Resolve(first.Shape, policy, hash);
                    var reverse = DatumResolver.Resolve(second.Shape, policy, hash, "B", 0.2);
                    a.RequireSourceHash(hash.ToUpperInvariant());
                    Check.Near(0, (a.EndA.Marker - reverse.EndA.Marker).Length, 1e-7, "Fresh import retains A label");
                    Check.Near(0, (a.EndB.Marker - reverse.EndB.Marker).Length, 1e-7, "Fresh import retains B label");
                    Check.Near(a.TotalLengthMm, reverse.TotalLengthMm, 1e-7, "Reverse cut datum length");
                    Check.Near(0, (a.Segments[0].Start - reverse.Segments.Last().End).Length, 1e-7, "Reverse physical endpoint");
                    Check.Near(0, reverse.Segments[0].StartStationMm, 1e-12, "Selected B begins at station0");
                }
            }));
        }
    }
}
