using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Text.Json;
using System.Security.Cryptography;
using Macad.Occt;
using Tube.Cad;
using Tube.Domain;
using Tube.Testing;

namespace Tube.Checks
{
    internal static class TrimReferenceBudgetChecks
    {
        private static StationedTransform Identity => new StationedTransform(Frame.Initial(Vec3.Zero, Vec3.ZAxis, 0, DatumChecks.Policy), 0);
        private static TopoDS_Face Rectangle(bool split, bool wrapped = false, double shift = 0)
        {
            using var plane = new Geom_Plane(new Pln(new Pnt(0, 0, 0), new Dir(0, 0, 1)));
            using var location = new TopLoc_Location();
            using var builder = new BRep_Builder();
            using var wireMaker = new BRepBuilderAPI_MakeWire();
            void Edge(double x, double y, double dx, double dy, double first, double last, bool wrap)
            {
                using var curve = new Geom_Line(new Pnt(x + shift, y, 0), new Dir(dx, dy, 0));
                using var pcurve = new Geom2d_Line(new Pnt2d(x + shift, y), new Dir2d(dx, dy));
                using var maker = new BRepBuilderAPI_MakeEdge(curve, first, last);
                using var edge = maker.Edge();
                if (wrap)
                {
                    using var restriction = new Geom2d_TrimmedCurve(pcurve, first, last);
                    builder.UpdateEdge(edge, restriction, plane, location, 1e-7);
                }
                else builder.UpdateEdge(edge, pcurve, plane, location, 1e-7);
                wireMaker.Add(edge);
            }
            Edge(0, 0, 1, 0, 0, split ? 4 : 8, wrapped);
            if (split) Edge(0, 0, 1, 0, 4, 8, wrapped);
            Edge(8, 0, 0, 1, 0, 6, wrapped);
            Edge(8, 6, -1, 0, 0, 8, wrapped);
            Edge(0, 6, 0, -1, 0, 6, wrapped);
            using var wire = wireMaker.Wire();
            using var faceMaker = new BRepBuilderAPI_MakeFace(plane, wire, true);
            return faceMaker.Face();
        }
        internal static void Add(IDictionary<string, Action> cases)
        {
            cases.Add("Validation.TrimExactSegmentation", () => ScopeChecks.Run(() =>
            {
                using var a = Rectangle(false);
                using var b = Rectangle(true);
                using var av = new BRepCheck_Analyzer(a, true, false, true);
                using var bv = new BRepCheck_Analyzer(b, true, false, true);
                Check.True(av.IsValid() && bv.IsValid(), "Both independently constructed segmented fixtures are exact-valid");
                var report = BoundedFaceComparer.Compare(a, b, Identity);
                Check.Equal("Verified", report.Status, "Exact oriented subdivision preserves complete material-domain and 3D trace coverage");
                Check.True(report.UpperBoundMm < 1e-10, "Exact split has a tight continuous bound");
            }));
            cases.Add("Validation.TrimExactRestrictions", () => ScopeChecks.Run(() =>
            {
                using var a = Rectangle(false);
                using var b = Rectangle(false, true);
                var report = BoundedFaceComparer.Compare(a, b, Identity);
                Check.Equal("Verified", report.Status, "A bounded wrapper preserves its exact base over the actual range");
                using var changed = Rectangle(true, true, 0.06);
                Check.True(BoundedFaceComparer.Compare(a, changed, Identity).Status != "Verified", "Segmentation never hides a changed UV domain");
            }));
            cases.Add("Validation.TrimRestrictionGuards", () => ScopeChecks.Run(() =>
            {
                void Reject(Action<FaceTrims> change, string message)
                {
                    using var a = Rectangle(false); using var b = Rectangle(true, true);
                    using var sa = BRep_Tool.Surface(a); using var sb = BRep_Tool.Surface(b);
                    using var at = new FaceTrims(a, sa); using var bt = new FaceTrims(b, sb);
                    change(bt); bool unavailable = false;
                    try { TrimSpanCorrespondence.Match(at, bt); } catch (BoundUnavailable) { unavailable = true; }
                    Check.True(unavailable, message);
                }
                Reject(t => t.Loops[0].Edges[1].First = Math.BitIncrement(4), "A one-ULP uncovered interval rejects; no tolerance epsilon");
                Reject(t => t.Loops[0].Edges[1].First = Math.BitDecrement(4), "A one-ULP overlap rejects");
                Reject(t => t.Loops[0].Edges[0].Edge.Reverse(), "Changed edge orientation rejects");
                Reject(t => t.Loops[0].Orientation = TopAbs_Orientation.REVERSED, "Changed loop orientation rejects");
                Reject(t => t.Loops[0].Outer = false, "Changed outer-wire role rejects");
                Reject(t => t.Loops[0].Edges[0].ProjectionAudited = false, "A finite projection residual cannot replace an exact audit");
                Reject(t => t.Loops[0].Edges[0].First = -1, "Wrapper range containment is mandatory");
            }));
            cases.Add("Validation.TrimSplitVertexBounds", () => ScopeChecks.Run(() =>
            {
                using var a = Rectangle(false); using var b = Rectangle(true, true);
                var vertices = PartitionTopology.Items(b, TopAbs_ShapeEnum.VERTEX);
                try
                {
                    using var builder = new BRep_Builder();
                    foreach (var item in vertices)
                    {
                        using var vertex = item.ToVertex(); var p = BRep_Tool.Pnt(vertex);
                        if (p.X.Equals(4.0) && p.Y.Equals(0.0)) builder.UpdateVertex(vertex, new Pnt(4, 0, 0.002), 0.003);
                    }
                    var report = BoundedFaceComparer.Compare(a, b, Identity);
                    Check.Equal("Verified", report.Status, "A displaced new interior split vertex stays bounded against the full opposite curve");
                    Check.True(report.UpperBoundMm >= 0.002 && report.UpperBoundMm < 0.002001, "The split vertex is not silently compared only with old endpoints or omitted");
                }
                finally { PartitionTopology.Dispose(vertices); }
            }));
            cases.Add("Validation.TrimInternalVertexGuard", () => ScopeChecks.Run(() =>
            {
                using var a = Rectangle(false); using var b = Rectangle(true, true);
                using var sa = BRep_Tool.Surface(a); using var sb = BRep_Tool.Surface(b);
                using var at = new FaceTrims(a, sa); using var bt = new FaceTrims(b, sb);
                using var vertexMaker = new BRepBuilderAPI_MakeVertex(new Pnt(2, 0, 0.1)); using var vertex = vertexMaker.Vertex();
                using var interior = vertex.Oriented(TopAbs_Orientation.INTERNAL); using var builder = new BRep_Builder();
                at.Loops[0].Edges[0].Edge.Free(true); builder.Add(at.Loops[0].Edges[0].Edge, interior);
                var spans = TrimSpanCorrespondence.Match(at, bt); bool unavailable = false;
                try { TrimSpanBounds.Upper(spans, new BoundPose(Identity)); } catch (BoundUnavailable) { unavailable = true; }
                Check.True(unavailable, "Additional stored interior vertices cannot be omitted from full boundary coverage");
            }));
            cases.Add("Validation.NormalizationReferenceSeparation", () => ScopeChecks.Run(() =>
            {
                using var input = StepGateway.Import(Path.Combine(Program.Root, "docs", "3dtube_cut.STEP"));
                string source = PartitionTopology.Fingerprint(input.Shape);
                using var normalized = PcurveNormalizer.Normalize(input.Shape);
                File.WriteAllText(Path.Combine(Program.Artifacts, "cut.normalization-reference.json"), JsonSerializer.Serialize(normalized.Report));
                Check.True(normalized.Report.PcurveRebuilds > 0, "Real cut normalization changes pcurves");
                using var json = JsonDocument.Parse(JsonSerializer.Serialize(normalized.Report));
                Check.True(json.RootElement.TryGetProperty("ReferenceVerification", out var audit) && audit.ValueKind == JsonValueKind.Object,
                    "Normalization must retain separate bounded source/processing representation evidence");
                var metrics = audit.GetProperty("Metrics").EnumerateArray().ToArray();
                Check.Equal(49, metrics.Count(m => m.GetProperty("Kind").GetString() == "NormalizationSupport"), "Every source support accounted");
                Check.True(metrics.Where(m => m.GetProperty("Kind").GetString() == "NormalizationSupport" || m.GetProperty("Kind").GetString() == "Normalization3D")
                    .All(m => m.GetProperty("UpperBoundMm").ValueKind == JsonValueKind.Number && m.GetProperty("UpperBoundMm").GetDouble() < 1e-8), "Unchanged supports/3D curves have independent full-domain bounds");
                Check.True(metrics.Any(m => m.GetProperty("Kind").GetString() == "InputReference" && m.GetProperty("UpperBoundMm").ValueKind == JsonValueKind.Null),
                    "3D copy evidence does not certify raw STEP translation or changed material trims");
                Check.Equal(source, PartitionTopology.Fingerprint(input.Shape), "Audit/normalization leave raw input unchanged");
            }));
            cases.Add("Validation.TorusReferenceBound", () => ScopeChecks.Run(() =>
            {
                using var a = new Geom_ToroidalSurface(new Ax3(new Pnt(0, 0, 0), new Dir(0, 0, 1)), 100, 17);
                using var b = new Geom_ToroidalSurface(new Ax3(new Pnt(0, 0, 0.02), new Dir(0, 0, 1)), 100, 17);
                double upper = RepresentationBounds.Surface(a, b, new UvEnclosure(new BoundInterval(0, 7), new BoundInterval(-1, 8)), new BoundPose(Identity));
                Check.True(upper >= 0.02 && upper < 0.020000001, "Complete torus support coefficient bound includes an independent normal translation");
            }));
            cases.Add("Validation.SequentialBudgetComposition", () =>
            {
                ErrorBudgetStage Stage(string id, string a, string b, double? error, double growth = 1) => new ErrorBudgetStage(id, a, b, error, growth, "Independent fixture bounded displacement and growth");
                ErrorBudgetPath Path(params ErrorBudgetStage[] stages) => new ErrorBudgetPath("region", "raw", "out", stages);
                var sum = ErrorBudgetComposer.Compose(Path(Stage("first", "raw", "mid", 0.03), Stage("second", "mid", "out", 0.03)));
                Check.True(sum.UpperBoundMm >= 0.06 && sum.UpperBoundMm < 0.060000001 && sum.Status == "Unverified", "Sequential0.03+0.03bounds cannot be accepted via max");
                var growth = ErrorBudgetComposer.Compose(Path(Stage("first", "raw", "mid", 0.03), Stage("second", "mid", "out", 0.01, 2)));
                Check.True(growth.UpperBoundMm >= 0.07 && growth.UpperBoundMm < 0.070000001, "Later map Lipschitz factor multiplies accumulated uncertainty");
                Check.True(!ErrorBudgetComposer.Compose(Path(Stage("first", "raw", "mid", null), Stage("second", "mid", "out", 0))).UpperBoundMm.HasValue, "Missing stage upper remains null");
                Check.True(!ErrorBudgetComposer.Compose(Path(Stage("first", "raw", "wrong", 0), Stage("second", "mid", "out", 0))).UpperBoundMm.HasValue, "Incompatible references cannot compose");
                Check.True(!ErrorBudgetComposer.Compose(Path(Stage("same", "raw", "mid", 0), Stage("same", "mid", "out", 0))).UpperBoundMm.HasValue, "Duplicate stage identity is ambiguous");
                Check.True(!ErrorBudgetComposer.Compose(Path()).UpperBoundMm.HasValue, "Empty evidence is not zero error");
                Check.True(!ErrorBudgetComposer.Compose(Path(new ErrorBudgetStage("unknown-growth", "raw", "out", 0, null, "No map sensitivity proof"))).UpperBoundMm.HasValue, "A missing Lipschitz bound is never guessed as one");
                var p = new ErrorBudgetPath("a", "raw", "out", new[] { Stage("a", "raw", "out", 0.02) });
                var q = new ErrorBudgetPath("b", "raw", "out", new[] { Stage("b", "raw", "out", 0.03) });
                var covered = ErrorBudgetComposer.CoveredPaths(new[] { p, q }, new[] { "a", "b" });
                Check.True(covered.UpperBoundMm >= 0.03 && covered.UpperBoundMm < 0.030000001, "Alternative covered regions use max after per-path composition");
                Check.True(!ErrorBudgetComposer.CoveredPaths(new[] { p }, new[] { "a", "b" }).UpperBoundMm.HasValue, "A missing required region prevents whole-path coverage");
            });
            cases.Add("Validation.SourceCarrierSupportBounds", () => ScopeChecks.Run(() =>
            {
                using var shape = CarrierFixtureBuilder.BentTube(100, Math.PI / 2);
                var chain = CarrierRecognizer.Recognize(shape, CarrierChecks.Policy(SolidInspector.Inspect(shape)));
                var rows = SourceCarrierSupportVerifier.Verify(shape, chain);
                int count = chain.Segments.Sum(s => s.InnerFaceIndices.Count + s.OuterFaceIndices.Count);
                var supported = rows.Where(m => m.Region.StartsWith("source-support/segment-", StringComparison.Ordinal)).ToArray();
                Check.Equal(count, supported.Length, "Every inner/outer source carrier support participates");
                Check.True(supported.All(m => m.Status == "Verified" && m.UpperBoundMm < 1e-8), "Native cylinder/torus coefficient maps are independently enclosed");
                Check.True(rows.Any(m => m.Kind == "CarrierReference" && !m.UpperBoundMm.HasValue), "Local support bounds do not prove sweep/interface/marker completeness");
                var changed = new CarrierChain(chain.InnerDiameterMm / 2, chain.OuterDiameterMm / 2 + 0.06, chain.Segments, chain.Interfaces, chain.SourcePatches, chain.PayloadFaceIndices);
                var mutation = SourceCarrierSupportVerifier.Verify(shape, changed);
                Check.True(mutation.Any(m => m.Region.StartsWith("source-support/segment-", StringComparison.Ordinal) && m.UpperBoundMm >= 0.06 && m.Status != "Verified"), "A changed nominal outer section cannot reuse the source support bound");
            }));
            cases.Add("Validation.TrimReferencePipeline", () => ScopeChecks.Run(() =>
            {
                using var input = ScopeChecks.Import("3dtube_cut.STEP");
                string hash = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(input.SourcePath))).ToLowerInvariant();
                using var pieces = TubeUnbender.Unbend(input.Shape, CarrierChecks.Policy(input.Facts), hash);
                using var joined = SolidAssembler.Join(pieces);
                var report = GeometryVerifier.Verify(joined, input.ReferenceVerification);
                File.WriteAllText(Path.Combine(Program.Artifacts, "cut.p11d.json"), JsonSerializer.Serialize(report));
                Check.True(report.Metrics.Any(m => m.Kind == "NormalizationSupport" && m.UpperBoundMm.HasValue), "Bound source normalization evidence survives integration");
                Check.Equal(5, report.Metrics.Count(m => m.Region.StartsWith("budget/stage/", StringComparison.Ordinal)), "Every mandatory path stage has an explicit obligation row");
                Check.True(report.Metrics.Any(m => m.Region == "budget/job-path" && !m.UpperBoundMm.HasValue), "Incomplete sequential path cannot acquire a global upper");
                Check.True(report.Status == "Unverified" && !report.GeometryCertified && !report.MaximumErrorUpperBoundMm.HasValue, "Nominal scoped evidence does not certify the job");
                using var otherMaker = new BRepPrimAPI_MakeCylinder(17, 10); using var other = otherMaker.Shape();
                var wrong = GeometryVerifier.Verify(joined, NormalizationReferenceVerification.Identity(other));
                Check.Equal("Failed", wrong.Status, "An audit for a foreign native reference is rejected before comparison");
            }));
        }
    }
}
