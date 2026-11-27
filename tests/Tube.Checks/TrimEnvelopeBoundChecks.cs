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
    internal static class TrimEnvelopeBoundChecks
    {
        private static void Unavailable(Action action, string message)
        {
            bool unavailable = false;
            try { action(); } catch (BoundUnavailable) { unavailable = true; }
            Check.True(unavailable, message);
        }
        internal static void Add(IDictionary<string, Action> cases)
        {
            cases.Add("Validation.PlanarProjectionResiduals", () => ScopeChecks.Run(() =>
            {
                using var plane = new Geom_Plane(new Pln(new Pnt(0, 0, 0), new Dir(0, 0, 1)));
                using var uvLine = new Geom2d_Line(new Pnt2d(0, 0), new Dir2d(1, 0));
                using var line = new Geom_Line(new Pnt(0, 0, 0.06), new Dir(1, 0, 0));
                double upper = PlanarProjectionBounds.Upper(plane, uvLine, line, new BoundInterval(-100, 100));
                Check.True(upper >= 0.06 && upper < 0.060000001, "Full line projection residual includes independent normal offset");
                using var uvCircle = new Geom2d_Circle(new Ax2d(new Pnt2d(0, 0), new Dir2d(1, 0)), 17);
                using var circle = new Geom_Circle(new Ax2(new Pnt(0, 0, 0.02), new Dir(0, 0, 1)), 17);
                upper = PlanarProjectionBounds.Upper(plane, uvCircle, circle, new BoundInterval(0, 2 * Math.PI));
                Check.True(upper >= 0.02 && upper < 0.020000001, "Conic coefficient bound covers all angles");
                using var uvPoles = new TColgp_Array1OfPnt2d(1, 3);
                using var poles = new TColgp_Array1OfPnt(1, 3);
                using var weights = new TColStd_Array1OfReal(1, 3);
                for (int i = 1; i <= 3; i++)
                { uvPoles.SetValue(i, new Pnt2d(i, i == 2 ? 5 : 0)); poles.SetValue(i, new Pnt(i, i == 2 ? 5 : 0, 0.03)); weights.SetValue(i, i == 2 ? 2 : 1); }
                using var uvSpline = new Geom2d_BezierCurve(uvPoles, weights);
                using var spline = new Geom_BezierCurve(poles, weights);
                upper = PlanarProjectionBounds.Upper(plane, uvSpline, spline, new BoundInterval(0, 1));
                Check.True(upper >= 0.03 && upper < 0.030000001, "Equal positive rational basis bounds every point by maximum pole residual");
                weights.SetValue(2, 3);
                using var changed = new Geom_BezierCurve(poles, weights);
                Unavailable(() => PlanarProjectionBounds.Upper(plane, uvSpline, changed, new BoundInterval(0, 1)), "Changed rational denominator cannot reuse equal-basis bound");
                Unavailable(() => PlanarProjectionBounds.Upper(plane, uvCircle, line, new BoundInterval(0, 1)), "Unmatched projection families have no sample fallback");
            }));
            cases.Add("Validation.DirectionalEnclosures", () => ScopeChecks.Run(() =>
            {
                using var planeMaker = new BRepBuilderAPI_MakeFace(new Pln(new Pnt(0, 0, 5), new Dir(0, 0, 1)), -10, 10, -20, 20);
                using var plane = planeMaker.Shape();
                var flat = DirectionalBounds.Project(plane, Vec3.Zero, Vec3.ZAxis);
                Check.True(flat.Minimum.Lo <= 5 && flat.Minimum.Hi >= 5 && flat.Maximum.Lo <= 5 && flat.Maximum.Hi >= 5, "Finite plane independent extrema");
                Check.True(flat.Maximum.Hi - flat.Maximum.Lo < 1e-10, "Witness and enclosure agree on a flat plane");
                using var maker = new BRepPrimAPI_MakeCylinder(17, 200);
                using var cylinder = maker.Shape();
                var faces = PartitionTopology.Items(cylinder, TopAbs_ShapeEnum.FACE);
                try
                {
                    var ids = Enumerable.Range(0, faces.Count).Where(i => { using var face = faces[i].ToFace(); using var surface = BRep_Tool.Surface(face); return surface is Geom_CylindricalSurface; }).ToArray();
                    var axial = DirectionalBounds.Project(cylinder, Vec3.Zero, Vec3.ZAxis, ids);
                    Check.True(axial.Minimum.Lo <= 0 && axial.Minimum.Hi >= 0 && axial.Maximum.Lo <= 200 && axial.Maximum.Hi >= 200, "Full cylindrical wall axial extrema");
                    Check.True(axial.Maximum.Hi - axial.Maximum.Lo < 1e-9, "Circle radial coefficients vanish along the axis");
                }
                finally { PartitionTopology.Dispose(faces); }
            }));
            cases.Add("Validation.EnvelopeHiddenPeak", () => ScopeChecks.Run(() =>
            {
                using var face = DatumChecks.BumpFace(0.4);
                var bound = DirectionalBounds.Project(face, Vec3.Zero, Vec3.ZAxis);
                Check.True(bound.Maximum.Lo <= 0.4 && bound.Maximum.Hi >= 0.4, "Interior peak between zero-height boundary vertices is enclosed");
                var error = bound.MaximumError(0);
                Check.Equal("Unverified", new ValidationMetric("EndEnvelope", "hidden-peak", error.Lo, error.Hi, "continuous enclosure versus nominal").Status, "Zero witness does not certify zero maximum");
            }));
            cases.Add("Validation.EnvelopeTrimmedMaximum", () => ScopeChecks.Run(() =>
            {
                using var face = DatumChecks.BumpFace(0.4, false, 0.25);
                var bound = DirectionalBounds.Project(face, Vec3.Zero, Vec3.ZAxis);
                // 1.6 * B1^2(.25)^2 = .225. The full-support maximum .4 is excluded.
                Check.True(bound.Maximum.Lo <= 0.225 + 1e-14 && bound.Maximum.Hi >= 0.225, "Trimmed face true maximum is included");
                var error = bound.MaximumError(0.4);
                Check.True(new ValidationMetric("EndEnvelope", "excluded-support-peak", error.Lo, error.Hi, "restricted surface enclosure").Status != "Verified", "The trimmed-out full-support maximum cannot be accepted as the material extremum");
            }));
            cases.Add("Validation.EnvelopeUnsupported", () => ScopeChecks.Run(() =>
            {
                using var maker = new BRepBuilderAPI_MakeFace(new Pln(new Pnt(0, 0, 5), new Dir(0, 0, 1)), -10, 10, -20, 20);
                using var plane = maker.Shape();
                var transform = new Trsf(); transform.SetTranslation(new Vec(1, 2, 3));
                using var location = new TopLoc_Location(transform); using var located = plane.Located(location);
                Unavailable(() => DirectionalBounds.Project(located, Vec3.Zero, Vec3.ZAxis), "Unaudited location arithmetic fails closed");
                Unavailable(() => DirectionalBounds.Project(plane, Vec3.Zero, Vec3.ZAxis, new[] { 999 }), "Every requested face index must exist");
                Unavailable(() => DirectionalBounds.Project(plane, Vec3.Zero, Vec3.Zero), "Zero direction is not a terminal axis");
            }));
            cases.Add("Validation.ProjectionConicRadiusChange", () => ScopeChecks.Run(() =>
            {
                using var plane = new Geom_Plane(new Pln(new Pnt(0, 0, 0), new Dir(0, 0, 1)));
                using var uv = new Geom2d_Circle(new Ax2d(new Pnt2d(0, 0), new Dir2d(1, 0)), 17.02);
                using var curve = new Geom_Circle(new Ax2(new Pnt(0, 0, 0), new Dir(0, 0, 1)), 17);
                double upper = PlanarProjectionBounds.Upper(plane, uv, curve, new BoundInterval(0, 2 * Math.PI));
                Check.True(upper >= 0.02 && upper < 0.040000001, "Conic coefficient residual encloses distinct radii without declaring them equal");
            }));
            cases.Add("Validation.EnvelopeBoundedConicWitness", () => ScopeChecks.Run(() =>
            {
                using var maker = new BRepPrimAPI_MakeCylinder(17, 200, Math.PI / 2);
                using var shape = maker.Shape();
                var faces = PartitionTopology.Items(shape, TopAbs_ShapeEnum.FACE);
                try
                {
                    var ids = Enumerable.Range(0, faces.Count).Where(i => { using var face = faces[i].ToFace(); using var surface = BRep_Tool.Surface(face); return surface is Geom_CylindricalSurface; }).ToArray();
                    var bound = DirectionalBounds.Project(shape, Vec3.Zero, new Vec3(-1, -1, 0), ids);
                    double minimum = -17 * Math.Sqrt(2);
                    Check.True(bound.Minimum.Lo <= minimum && bound.Minimum.Hi >= minimum, "Quarter circle minimum between endpoints included");
                    Check.True(bound.Maximum.Lo <= -17 && bound.Maximum.Hi >= -17, "Excluded full-circle maximum must not enter the quarter-circle enclosure");
                    Check.True(bound.Minimum.Hi - bound.Minimum.Lo < 0.01 && bound.Maximum.Hi - bound.Maximum.Lo < 0.01, "Bounded conic domains and actual curve witnesses tighten both extrema");
                }
                finally { PartitionTopology.Dispose(faces); }
            }));
            cases.Add("Validation.ExactPlanarConicProjection", () => ScopeChecks.Run(() =>
            {
                using var plane = new Geom_Plane(new Pln(new Pnt(0, 0, 0), new Dir(0, 0, 1)));
                using var uv = new Geom2d_Circle(new Ax2d(new Pnt2d(0, 0), new Dir2d(1, 0)), 17);
                using var curve = new Geom_Circle(new Ax2(new Pnt(0, 0, 0), new Dir(0, 0, 1)), 17);
                using var maker = new BRepBuilderAPI_MakeEdge(curve, 0, Math.PI);
                using var edge = maker.Edge();
                Check.True(ExactPlanarProjection.Audit(plane, uv, edge), "Exact dyadic lifted conic coefficients establish generated projection identity");
                using var changed = new Geom2d_Circle(new Ax2d(new Pnt2d(0, 0), new Dir2d(1, 0)), Math.BitIncrement(17));
                Check.True(!ExactPlanarProjection.Audit(plane, changed, edge), "One ULP radius difference must remain inexact");
                var transform = new Trsf(); transform.SetTranslation(new Vec(0, 0, 1));
                using var location = new TopLoc_Location(transform); using var located = edge.Located(location); using var locatedEdge = located.ToEdge();
                Check.True(!ExactPlanarProjection.Audit(plane, uv, locatedEdge), "Exact coefficient audit cannot ignore native edge location");
            }));
            cases.Add("Validation.ProjectionRangeAndLocation", () => ScopeChecks.Run(() =>
            {
                using var plane = new Geom_Plane(new Pln(new Pnt(0, 0, 0), new Dir(0, 0, 1)));
                using var uv = new Geom2d_Line(new Pnt2d(0, 0), new Dir2d(1, 0));
                using var curve = new Geom_Line(new Pnt(0, 0, 0.06), new Dir(1, 0, 0));
                using var maker = new BRepBuilderAPI_MakeEdge(curve, -1, 1); using var edge = maker.Edge();
                Unavailable(() => PlanarProjectionBounds.EdgeUpper(plane, uv, edge, 0, 1), "Different 2D/3D edge ranges require separate correspondence");
                var transform = new Trsf(); transform.SetTranslation(new Vec(0, 0, 1));
                using var location = new TopLoc_Location(transform); using var located = edge.Located(location); using var locatedEdge = located.ToEdge();
                Unavailable(() => PlanarProjectionBounds.EdgeUpper(plane, uv, locatedEdge, -1, 1), "Residual proof must audit the entire native location chain");
            }));
            cases.Add("Validation.EnvelopeSplineCurveWitness", () => ScopeChecks.Run(() =>
            {
                using var poles = new TColgp_Array1OfPnt(1, 3);
                poles.SetValue(1, new Pnt(0, 0, 0)); poles.SetValue(2, new Pnt(5, 0, 0.8)); poles.SetValue(3, new Pnt(10, 0, 0));
                using var curve = new Geom_BezierCurve(poles);
                var net = ControlNet.Curve(curve);
                BoundInterval Height(Pnt p) => BoundInterval.Exact(p.Z);
                var whole = ScalarSplineBounds.Project(net, new BoundInterval(0, 1), Height);
                Check.True(whole.Range.Hi >= 0.4 && whole.MaximumWitness.HasValue && whole.MaximumWitness <= 0.4, "Certified interior curve witness and full-range upper enclose the independent Bezier peak");
                Check.True(whole.Range.Hi - whole.MaximumWitness.Value < 0.005, "Refinement closes the hull-to-witness gap");
                var trimmed = ScalarSplineBounds.Project(net, new BoundInterval(0, 0.25), Height);
                Check.True(trimmed.Range.Hi >= 0.3 && trimmed.MaximumWitness <= 0.3 && trimmed.Range.Hi - trimmed.MaximumWitness.Value < 0.005, "Trimmed-out spline maximum cannot leak into the bounded curve enclosure");
                var restricted = ScalarSplineBounds.Project(net, new BoundInterval(0, 0.25), Height, false);
                Check.True(restricted.Range.Hi >= 0.3 && restricted.Range.Hi < 0.300000001, "Restricted Bernstein control hull removes parameter dependency without nested refinement");
                using var weights = new TColStd_Array1OfReal(1, 3);
                weights.SetValue(1, 1); weights.SetValue(2, 2); weights.SetValue(3, 1);
                using var rational = new Geom_BezierCurve(poles, weights);
                var rationalBound = ScalarSplineBounds.Project(ControlNet.Curve(rational), new BoundInterval(0, 1), Height);
                Check.True(rationalBound.Range.Hi >= 8.0 / 15 && rationalBound.MaximumWitness <= 8.0 / 15 && rationalBound.Range.Hi - rationalBound.MaximumWitness.Value < 0.005, "Positive rational basis uses its bounded denominator");
                Unavailable(() => ScalarSplineBounds.Project(ControlNet.Curve(rational), new BoundInterval(-1, 1), Height), "Unresolved continued rational denominator cannot supply an envelope bound");
            }));
            cases.Add("Validation.SingleLineEnvelopeBounds", () => ScopeChecks.Run(() =>
            {
                using var outerMaker = new BRepPrimAPI_MakeCylinder(17, 200); using var innerMaker = new BRepPrimAPI_MakeCylinder(16, 200);
                using var outer = outerMaker.Shape(); using var inner = innerMaker.Shape(); using var cut = new BRepAlgoAPI_Cut(outer, inner); using var tube = cut.Shape();
                var datum = DatumResolver.Resolve(tube, CarrierChecks.Policy(SolidInspector.Inspect(tube)), DatumChecks.Hash);
                var rows = CutEnvelopeBoundVerifier.Verify(tube, datum);
                Check.True(rows.Count == 2 && rows.All(m => m.Status == "Verified" && m.UpperBoundMm < 1e-8), "Single straight tube bounds both physical terminals with a minimum and a maximum");
                Check.True(rows.Any(m => m.Method.Contains("minimum")) && rows.Any(m => m.Method.Contains("maximum")), "Opposite terminals sharing source index zero are distinguished");
                var a = datum.EndA;
                var shifted = new TerminalEnvelope(a.Id, a.SourceSegmentIndex, a.Marker, a.OutwardTangent,
                    new DirectionalRange(a.Projection.MinMm + 0.06, a.Projection.MaxMm + 0.06, a.Projection.NumericalResolutionMm));
                var changed = new DatumResult(datum.Scope, shifted, datum.EndB, datum.StartEndId, datum.SourceSha256, datum.AngularOffsetRad, datum.UsedFullPrecisionTieBreak, datum.Segments);
                Check.True(CutEnvelopeBoundVerifier.Verify(tube, changed).Any(m => m.Region == "terminal/A" && m.Status == "Failed" && m.LowerBoundMm > 0.05), "Independent enclosure rejects a 0.06mm nominal terminal mutation");
            }));
            cases.Add("Validation.EnvelopeTrimmedRuledSurface", () => ScopeChecks.Run(() =>
            {
                using var poles = new TColgp_Array2OfPnt(1, 3, 1, 2);
                for (int i = 1; i <= 3; i++) for (int j = 1; j <= 2; j++)
                    poles.SetValue(i, j, new Pnt(5 * (i - 1), 10 * (j - 1), (i == 2 ? 0.8 : 0) + 0.01 * (j - 1)));
                using var surface = new Geom_BezierSurface(poles);
                using var maker = new BRepBuilderAPI_MakeFace(surface, 0, 0.25, 0.2, 0.8, 1e-7); using var face = maker.Shape();
                var bound = DirectionalBounds.Project(face, Vec3.Zero, Vec3.ZAxis);
                Check.True(bound.Maximum.Lo <= 0.308 + 1e-12 && bound.Maximum.Hi >= 0.308 - 1e-12, "Independent trimmed ruled-patch maximum is enclosed (native stored-vertex rounding included)");
                Check.True(bound.Maximum.Hi - bound.Maximum.Lo < 0.01, "Tensor bound uses the actual restricted curved and linear parameters");
            }));
            cases.Add("Validation.EnvelopeSuppliedTerminals", () => ScopeChecks.Run(() =>
            {
                foreach (string name in new[] { "3dtube_cut.STEP", "3dtube_ori.STEP" }) using (var input = ScopeChecks.Import(name))
                {
                    var datum = DatumResolver.Resolve(input.Shape, CarrierChecks.Policy(input.Facts), DatumChecks.Hash);
                    var rows = CutEnvelopeBoundVerifier.Verify(input.Shape, datum);
                    File.WriteAllText(Path.Combine(Program.Artifacts, name + ".terminals.json"), JsonSerializer.Serialize(rows));
                    Check.True(rows.Count == 2 && rows.All(m => m.Status == "Verified"), "Both supplied source-terminal scalar extrema must have a sub-0.05mm conditional bound: " + name);
                }
            }));
            cases.Add("Validation.EnvelopeInteriorCrease", () => ScopeChecks.Run(() =>
            {
                using var poles = new TColgp_Array2OfPnt(1, 3, 1, 3);
                for (int i = 1; i <= 3; i++) for (int j = 1; j <= 3; j++)
                    poles.SetValue(i, j, new Pnt(5 * (i - 1), 5 * (j - 1), i == 2 && j == 2 ? 0.8 : 0));
                using var uKnots = new TColStd_Array1OfReal(1, 2); using var uMults = new TColStd_Array1OfInteger(1, 2);
                uKnots.SetValue(1, 0); uKnots.SetValue(2, 1); uMults.SetValue(1, 3); uMults.SetValue(2, 3);
                using var vKnots = new TColStd_Array1OfReal(1, 3); using var vMults = new TColStd_Array1OfInteger(1, 3);
                vKnots.SetValue(1, 0); vKnots.SetValue(2, 0.5); vKnots.SetValue(3, 1); vMults.SetValue(1, 2); vMults.SetValue(2, 1); vMults.SetValue(3, 2);
                using var surface = new Geom_BSplineSurface(poles, uKnots, vKnots, uMults, vMults, 2, 1, false, false);
                using var maker = new BRepBuilderAPI_MakeFace(surface, 0, 1, 0, 1, 1e-7); using var face = maker.Shape();
                var bound = DirectionalBounds.Project(face, Vec3.Zero, Vec3.ZAxis);
                Check.True(bound.Maximum.Hi >= 0.4, "A degree-one axis with multiple spans can have a hidden interior crease maximum");
                var error = bound.MaximumError(0);
                Check.True(new ValidationMetric("EndEnvelope", "interior-crease", error.Lo, error.Hi, "full support enclosure").Status != "Verified", "The single-span ruled boundary theorem must not apply across an interior knot");
            }));
            cases.Add("Validation.SplineSpanCentering", () => ScopeChecks.Run(() =>
            {
                using var poles = new TColgp_Array1OfPnt(1, 21);
                using var knots = new TColStd_Array1OfReal(1, 21); using var mults = new TColStd_Array1OfInteger(1, 21);
                for (int i = 1; i <= 21; i++)
                { poles.SetValue(i, new Pnt(i - 1, 0, 100 + i - 1)); knots.SetValue(i, i - 1); mults.SetValue(i, i == 1 || i == 21 ? 2 : 1); }
                using var curve = new Geom_BSplineCurve(poles, knots, mults, 1, false);
                var bound = ScalarSplineBounds.Project(ControlNet.Curve(curve), new BoundInterval(10.5, 10.6), p => BoundInterval.Exact(p.Z), false);
                Check.True(bound.Range.Lo <= 110.5 && bound.Range.Hi >= 110.6, "Independent h(t)=100+t oracle");
                Check.True(bound.Range.Lo > 110.5 - 1e-9 && bound.Range.Hi < 110.6 + 1e-9, "A knot-local center removes whole-curve offset dependency without extra subdivision");
            }));
            cases.Add("Validation.TrimEnvelopeSupplied", () => ScopeChecks.Run(() =>
            {
                foreach (var name in new[] { "3dtube_cut.STEP", "3dtube_ori.STEP" }) using (var input = ScopeChecks.Import(name))
                {
                    string hash = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(input.SourcePath))).ToLowerInvariant();
                    using var pieces = TubeUnbender.Unbend(input.Shape, CarrierChecks.Policy(input.Facts), hash);
                    using var joined = SolidAssembler.Join(pieces);
                    var report = GeometryVerifier.Verify(joined);
                    File.WriteAllText(Path.Combine(Program.Artifacts, name + ".p11c.json"), JsonSerializer.Serialize(report));
                    Check.True(report.Metrics.Count(m => m.Kind == "EndEnvelope" && m.Region.StartsWith("terminal/", StringComparison.Ordinal)) == 2, "Both actual terminal portions have independent enclosure rows");
                    Check.True(report.Metrics.Where(m => m.Kind == "EndEnvelope").All(m => m.Status == "Verified"), "Actual assembled job retains the conditional sub-0.05mm terminal bounds");
                    if (name.Contains("cut"))
                    {
                        var residuals = report.Metrics.Where(m => m.Region.Contains("/assembly/projection-source-")).ToArray();
                        Check.Equal(0, residuals.Length, "P11E explicitly stores transported source planar pcurves; no generated assembly-source pcurve remains");
                        Check.True(report.Metrics.Any(m => m.Region == "piece-0/final-13/assembly/trim" && m.Status == "Verified"), "Stored exact source trim identity now proves this material domain independently of projection residuals");
                        Check.True(report.Metrics.Any(m => m.Region == "piece-0/final-13/assembly/surface" && m.Status == "Verified" && m.UpperBoundMm.HasValue), "The matched material support still needs its own continuous bound");
                    }
                    Check.Equal("Unverified", report.Status, "No finite end-to-end error from conditional local bounds");
                    Check.True(report.MaximumErrorUpperBoundMm == null && !report.GeometryCertified, "No accuracy certificate or publishable STEP");
                    foreach (string kind in new[] { "Section", "CarrierReference", "InputReference", "ErrorBudget" })
                        Check.True(report.Metrics.Any(m => m.Kind == kind && m.Status == "Unverified"), "Separate uncertainty retained: " + kind);
                }
            }));
        }
    }
}
