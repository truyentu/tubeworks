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
    internal static class ReferenceCycleChecks
    {
        private static StationedTransform Identity => new StationedTransform(Frame.Initial(Vec3.Zero, Vec3.ZAxis, 0, DatumChecks.Policy), 0);
        private static void Unavailable(Action action, string message)
        {
            bool rejected = false; try { action(); } catch (BoundUnavailable) { rejected = true; }
            Check.True(rejected, message);
        }
        private static void ShiftBottom(TopoDS_Face face, double u, double v)
        {
            using var surface = BRep_Tool.Surface(face); using var trims = new FaceTrims(face, surface);
            using var line = new Geom2d_Line(new Pnt2d(u, v), new Dir2d(1, 0));
            using var builder = new BRep_Builder(); var edge = trims.Loops[0].Edges[0].Edge;
            builder.UpdateEdge(edge, line, face, BRep_Tool.Tolerance(edge));
        }
        internal static void Add(IDictionary<string, Action> cases)
        {
            cases.Add("Validation.ReferenceRationalAnchors", () =>
            {
                var one = ExactRational.From(1); var third = one / ExactRational.From(3);
                Check.Equal("1/3", third.ToString(), "Reduction retains a non-dyadic rational");
                Check.Equal("-1/3", (one / ExactRational.From(-3)).ToString(), "Denominator sign is canonical");
                Check.Equal("0/1", (third * ExactRational.From(3) - one).ToString(), "Exact field cancellation");
                Check.True(default(ExactRational).Equals(ExactRational.From(-0.0)), "Default and signed zero are the exact additive identity");
                var anchors = new List<object>();
                void Anchor(string name, ExactRational value)
                {
                    var enclosure = value.Enclose();
                    Check.True(ExactRational.From(enclosure.Lo).CompareTo(value) <= 0 && ExactRational.From(enclosure.Hi).CompareTo(value) >= 0,
                        "Outward conversion encloses exact stored arithmetic: " + name);
                    anchors.Add(new { name, rational = value.ToString(), lo = enclosure.Lo, hi = enclosure.Hi });
                }
                Anchor("third", third); Anchor("negative-third", -third);
                Anchor("low-bit-sum", ExactRational.From(1e16) + one);
                Anchor("half-min-subnormal", ExactRational.From(double.Epsilon) / ExactRational.From(2));
                Anchor("negative-half-min-subnormal", -ExactRational.From(double.Epsilon) / ExactRational.From(2));
                Anchor("min-subnormal", ExactRational.From(double.Epsilon)); Anchor("max-finite", ExactRational.From(double.MaxValue));
                Anchor("tiny-third", ExactRational.From(Math.ScaleB(1, -1022)) / ExactRational.From(3));
                Unavailable(() => ExactRational.From(double.NaN), "Nonfinite rational rejects");
                Unavailable(() => { var value = one / default(ExactRational); }, "Exact division by zero rejects");
                Unavailable(() => (ExactRational.From(double.MaxValue) * ExactRational.From(2)).Enclose(), "No finite enclosure of an overflowing rational");
                Unavailable(() => { var value = ExactRational.From(2); for (int i = 0; i < 15; i++) value *= value; }, "Exact integer work guard is bounded");
                File.WriteAllText(Path.Combine(Program.Artifacts, "reference-rational-anchors.json"), JsonSerializer.Serialize(anchors));
            });
            cases.Add("Validation.ReferenceExactSplineEndpoints", () => ScopeChecks.Run(() =>
            {
                using var poles = new TColgp_Array1OfPnt2d(1, 3); using var weights = new TColStd_Array1OfReal(1, 3);
                poles.SetValue(1, new Pnt2d(0, 0)); poles.SetValue(2, new Pnt2d(2, 4)); poles.SetValue(3, new Pnt2d(4, 0));
                weights.SetValue(1, 1); weights.SetValue(2, 2); weights.SetValue(3, 1);
                using var bezier = new Geom2d_BezierCurve(poles, weights);
                using var knots = new TColStd_Array1OfReal(1, 2); using var mults = new TColStd_Array1OfInteger(1, 2);
                knots.SetValue(1, 0); knots.SetValue(2, 1); mults.SetValue(1, 3); mults.SetValue(2, 3);
                using var bspline = new Geom2d_BSplineCurve(poles, weights, knots, mults, 2, false);
                var anchors = new List<object>();
                void Anchor(Geom2d_Curve curve, string kind, double t, string u, string v)
                {
                    var p = ExactUvEndpoint.Evaluate(curve, t);
                    Check.Equal(u, p.U.ToString(), "Independent exact homogeneous endpoint U");
                    Check.Equal(v, p.V.ToString(), "Independent exact homogeneous endpoint V");
                    anchors.Add(new { kind, t, u = p.U.ToString(), v = p.V.ToString() });
                }
                foreach (var curve in new Geom2d_Curve[] { bezier, bspline })
                {
                    string kind = curve.GetType().Name;
                    Anchor(curve, kind, 0, "0/1", "0/1"); Anchor(curve, kind, 1, "4/1", "0/1");
                    Anchor(curve, kind, 0.25, "14/11", "24/11"); Anchor(curve, kind, 0.5, "2/1", "8/3");
                    Anchor(curve, kind, 0.75, "30/11", "24/11");
                }
                using var interiorKnots = new TColStd_Array1OfReal(1, 3); using var interiorMults = new TColStd_Array1OfInteger(1, 3);
                for (int i = 1; i <= 3; i++) { interiorKnots.SetValue(i, (i - 1) * 0.5); interiorMults.SetValue(i, i == 2 ? 1 : 2); }
                using var piecewise = new Geom2d_BSplineCurve(poles, weights, interiorKnots, interiorMults, 1, false);
                Anchor(piecewise, "piecewise-linear", 0.25, "4/3", "8/3");
                Anchor(piecewise, "piecewise-linear", 0.5, "2/1", "4/1");
                Anchor(piecewise, "piecewise-linear", 0.75, "8/3", "8/3");
                using var wrapper = new Geom2d_TrimmedCurve(bezier, 0.25, 0.75);
                Anchor(wrapper, "wrapper", 0.5, "2/1", "8/3");
                Unavailable(() => ExactUvEndpoint.Evaluate(wrapper, 0), "Wrapper cannot extend represented domain");
                Unavailable(() => ExactUvEndpoint.Evaluate(bezier, Math.BitIncrement(1)), "Natural domain cannot extend");
                using var circle = new Geom2d_Circle(new Ax2d(new Pnt2d(0, 0), new Dir2d(1, 0)), 1);
                Unavailable(() => ExactUvEndpoint.Evaluate(circle, 0.25), "Unsupported transcendental endpoint cannot be rounded into a proof");
                using var two = new TColgp_Array1OfPnt2d(1, 2); two.SetValue(1, new Pnt2d(0, 0)); two.SetValue(2, new Pnt2d(1, 1));
                using var openKnots = new TColStd_Array1OfReal(1, 4); using var openMults = new TColStd_Array1OfInteger(1, 4);
                for (int i = 1; i <= 4; i++) { openKnots.SetValue(i, i - 2); openMults.SetValue(i, 1); }
                using var nonclamped = new Geom2d_BSplineCurve(two, openKnots, openMults, 1, false);
                Unavailable(() => ExactUvEndpoint.Evaluate(nonclamped, 0.5), "Nonclamped spline fails closed");
                using var periodic = new Geom2d_BSplineCurve(poles, weights, openKnots, openMults, 1, true);
                Unavailable(() => ExactUvEndpoint.Evaluate(periodic, 0.5), "Periodic spline fails closed");
                piecewise.SetPole(3, new Pnt2d(double.NaN, 0));
                Unavailable(() => ExactUvEndpoint.Evaluate(piecewise, 0), "The entire nonlinear curve must have finite poles, including poles outside the endpoint span");
                File.WriteAllText(Path.Combine(Program.Artifacts, "reference-spline-anchors.json"), JsonSerializer.Serialize(anchors));
            }));
            cases.Add("Validation.ReferenceCycleCollinearClosure", () => ScopeChecks.Run(() =>
            {
                using var a = CylindricalTrimChecks.Patch(false);
                using var b = CylindricalTrimChecks.Patch(false);
                using var surface = BRep_Tool.Surface(b); using var trims = new FaceTrims(b, surface);
                var edge = trims.Loops[0].Edges[0];
                using var line = new Geom2d_Line(new Pnt2d(Math.ScaleB(1, -40), 0), new Dir2d(1, 0));
                using var builder = new BRep_Builder(); builder.UpdateEdge(edge.Edge, line, b, BRep_Tool.Tolerance(edge.Edge));
                using var valid = new BRepCheck_Analyzer(b, true, false, true);
                Check.True(valid.IsValid(), "Collinear pcurve endpoint discrepancies reproduce an exact-valid toleranced face");
                var before = PartitionTopology.Fingerprint(b);
                var result = BoundedFaceComparer.Compare(a, b, Identity);
                Check.True(result.Status == "Unverified" && result.Metrics.Single(m => m.Region.EndsWith("/trim", StringComparison.Ordinal)).UpperBoundMm == null,
                    "Virtual closed reference equality cannot silently establish native-reference cost");
                var domains = result.Metrics.Where(m => m.Kind == "TrimReferenceDomain").ToArray();
                Check.True(domains.Length == 2 && domains.All(m => m.Status == "Verified" && m.UpperBoundMm < 1e-9),
                    "Exact collinear connector cancellation must prove the closed reference winding domain and its mapped support bound");
                Check.True(result.Metrics.Single(m => m.Kind == "TrimReferenceCost").UpperBoundMm == null,
                    "Native-reference cost is a separate unresolved obligation");
                Check.Equal(before, PartitionTopology.Fingerprint(b), "Reference cycle proof cannot repair or modify native geometry");
                File.WriteAllText(Path.Combine(Program.Artifacts, "reference-cycle-collinear.json"), JsonSerializer.Serialize(result));
            }));
            cases.Add("Validation.ReferenceCycleGuards", () => ScopeChecks.Run(() =>
            {
                using var a = CylindricalTrimChecks.Patch(false);
                var reports = new List<object>();
                void Reject(TopoDS_Face b, string name)
                {
                    string before = PartitionTopology.Fingerprint(b); var report = TrimReferenceCycles.Compare(a, b, Identity);
                    Check.True(!report.Complete && report.ReferenceUvIdentityUpper == null && report.ReferenceMaterialUpperMm == null, name);
                    Check.Equal(before, PartitionTopology.Fingerprint(b), "Negative proof is read-only"); reports.Add(new { name, report });
                }
                foreach (double gap in new[] { Math.ScaleB(1, -50), Math.BitIncrement(0) })
                using (var sliver = CylindricalTrimChecks.Patch(false)) { ShiftBottom(sliver, 0, gap); Reject(sliver, "Tiny perpendicular sliver cannot use a coefficient epsilon"); }
                using (var shifted = CylindricalTrimChecks.Patch(false))
                {
                    using var surface = BRep_Tool.Surface(shifted); using var trims = new FaceTrims(shifted, surface);
                    foreach (var edge in trims.Loops.SelectMany(l => l.Edges)) edge.Curve.Translate(new Vec2d(2 * Math.PI, 0));
                    Reject(shifted, "Unwrapped seam shift cannot be reduced modulo rounded2pi");
                }
                using (var hole = CylindricalTrimChecks.Patch(false, true)) Reject(hole, "Additional or missing hole rejects");
                using (var b = CylindricalTrimChecks.Patch(false))
                {
                    using var reversedShape = b.Reversed(); using var reversed = reversedShape.ToFace(); Reject(reversed, "Reversed face rejects");
                    var trsf = new Trsf(); trsf.SetTranslation(new Vec(1, 2, 3));
                    using var location = new TopLoc_Location(trsf); using var locatedShape = b.Located(location); using var located = locatedShape.ToFace();
                    Reject(located, "Unaudited support placement rejects");
                    using var wire = BRepTools.OuterWire(b); var edges = PartitionTopology.Children(wire);
                    try
                    {
                        using var builder = new BRep_Builder(); using var wrong = edges[0].Reversed(); wire.Free(true);
                        builder.Remove(wire, edges[0]); builder.Add(wire, wrong); Reject(b, "Wrong occurrence traversal rejects");
                    }
                    finally { PartitionTopology.Dispose(edges); }
                }
                using (var b = CylindricalTrimChecks.Patch(false))
                {
                    using var wire = BRepTools.OuterWire(b); var edges = PartitionTopology.Children(wire);
                    try { using var builder = new BRep_Builder(); wire.Free(true); builder.Add(wire, edges[0]); Reject(b, "Duplicate oriented traversal cannot disappear"); }
                    finally { PartitionTopology.Dispose(edges); }
                }
                File.WriteAllText(Path.Combine(Program.Artifacts, "reference-cycle-guards.json"), JsonSerializer.Serialize(reports));
            }));
            cases.Add("Validation.ReferenceCycleSupportAndSplits", () => ScopeChecks.Run(() =>
            {
                var reports = new List<object>();
                foreach (bool hole in new[] { false, true }) foreach (bool wrapped in new[] { false, true })
                {
                    using var a = CylindricalTrimChecks.Patch(false, hole, 0, wrapped);
                    using var b = CylindricalTrimChecks.Patch(true, hole, 0.06, wrapped);
                    string before = PartitionTopology.Fingerprint(b); var report = TrimReferenceCycles.Compare(a, b, Identity);
                    Check.True(report.Complete && report.ReferenceUvIdentityUpper == 0, "Signed cycles handle independently rebased/reversed/split edges and holes");
                    Check.True(report.ReferenceMaterialUpperMm >= 0.06 && report.ReferenceMaterialUpperMm < 0.060000001,
                        "UV identity must not hide an independently displaced support");
                    Check.True(report.NativeReferenceCostUpperMm == null && !report.GeometryCertified && !report.RepairApplied, "Reference bound cannot certify native geometry");
                    Check.Equal(before, PartitionTopology.Fingerprint(b), "Support comparison is read-only"); reports.Add(new { hole, wrapped, report });
                }
                File.WriteAllText(Path.Combine(Program.Artifacts, "reference-cycle-support.json"), JsonSerializer.Serialize(reports));
            }));
            cases.Add("Validation.ReferenceCycleSuppliedDomains", () => ScopeChecks.Run(() =>
            {
                string path = Path.Combine(Program.Root, "docs", "3dtube_cut.STEP");
                string hash = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))).ToLowerInvariant();
                using var raw = StepGateway.Import(path); using var input = StepGateway.ImportForProcessing(path);
                string rf = PartitionTopology.Fingerprint(raw.Shape), pf = PartitionTopology.Fingerprint(input.Shape);
                Check.True(input.ReferenceVerification.SourceFingerprint == rf && input.ReferenceVerification.ProcessingFingerprint == pf, "Raw and processing representations are independently bound");
                using var pieces = TubeUnbender.Unbend(input.Shape, CarrierChecks.Policy(input.Facts), hash); using var joined = SolidAssembler.Join(pieces);
                string jf = PartitionTopology.Fingerprint(joined.Shape); var result = GeometryVerifier.Verify(joined);
                var trims = result.Metrics.Where(m => m.Kind == "Correspondence" && m.Region.EndsWith("/trim", StringComparison.Ordinal)).ToArray();
                Check.True(trims.Length == 80 && trims.Count(m => m.Status == "Verified") == 54, "Native trim obligations remain54/80");
                var reference = result.Metrics.Where(m => m.Kind == "TrimReferenceDomain").ToArray();
                var costs = result.Metrics.Where(m => m.Kind == "TrimReferenceCost").ToArray();
                Check.True(reference.Length == 52 && reference.Count(m => m.Status == "Verified") == 16, "Eight closed reference pairs have separate UV and support proofs;18do not");
                Check.True(costs.Length == 26 && costs.All(m => m.UpperBoundMm == null), "No native-reference adoption cost has been proved");
                Check.True(!result.GeometryCertified && result.MaximumErrorUpperBoundMm == null && result.Status == "Unverified", "Reference domains cannot certify the full job");
                var rawFaces = PartitionTopology.Items(raw.Shape, TopAbs_ShapeEnum.FACE); var processingFaces = PartitionTopology.Items(input.Shape, TopAbs_ShapeEnum.FACE);
                var normalization = new List<object>(); int normalizationPairs = 0, normalizationProved = 0;
                try
                {
                    foreach (var metric in input.ReferenceVerification.Metrics.Where(m => m.Kind == "NormalizationTrim" && !m.UpperBoundMm.HasValue))
                    {
                        int index = int.Parse(metric.Region.Substring("normalization/face-".Length));
                        using var a = rawFaces[index].ToFace(); using var b = processingFaces[index].ToFace();
                        var report = TrimReferenceCycles.Compare(a, b, Identity); normalizationPairs++;
                        if (report.Complete) normalizationProved++;
                        Check.True(report.NativeReferenceCostUpperMm == null && !report.GeometryCertified, "Raw normalization cannot borrow a native-reference bound");
                        normalization.Add(new { index, report });
                    }
                }
                finally { PartitionTopology.Dispose(rawFaces); PartitionTopology.Dispose(processingFaces); }
                Check.True(normalizationPairs == 33 && normalizationProved == 0, "All33normalization pairs remain distinct exact reference cycles or lack stored pcurves");
                Check.True(rf == PartitionTopology.Fingerprint(raw.Shape) && pf == PartitionTopology.Fingerprint(input.Shape) && jf == PartitionTopology.Fingerprint(joined.Shape), "Whole supplied survey is read-only");
                File.WriteAllText(Path.Combine(Program.Artifacts, "reference-cycle-supplied.json"), JsonSerializer.Serialize(new { sourceSha256 = hash,
                    rawFingerprint = rf, processingFingerprint = pf, finalFingerprint = jf, reference, costs, normalization,
                    nativeTrimPairs = 80, nativeTrimProved = 54, referencePairsProved = 8, normalizationPairs, normalizationProved,
                    wholeJobUpperMm = result.MaximumErrorUpperBoundMm, geometryCertified = result.GeometryCertified }));
            }));
        }
    }
}
