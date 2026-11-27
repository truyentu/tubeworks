using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Text.Json;
using System.Globalization;
using System.Security.Cryptography;
using Macad.Occt;
using Tube.Cad;
using Tube.Domain;
using Tube.Testing;

namespace Tube.Checks
{
    internal static partial class ValidationChecks
    {
        private static StationedTransform Identity => new StationedTransform(Frame.Initial(Vec3.Zero, Vec3.ZAxis, 0, DatumChecks.Policy), 0);
        private static TopoDS_Shape Plane(double z, double u0 = -10, double u1 = 10)
        { using (var m = new BRepBuilderAPI_MakeFace(new Pln(new Pnt(0, 0, z), new Dir(0, 0, 1)), u0, u1, -10, 10)) return m.Shape(); }
        private static BoundedFaceComparison Compare(TopoDS_Shape a, TopoDS_Shape b, StationedTransform pose = null)
        { using (var x = a.ToFace()) using (var y = b.ToFace()) return BoundedFaceComparer.Compare(x, y, pose ?? Identity); }
        private static void Save(string name, object result) => File.WriteAllText(Path.Combine(Program.Artifacts, name + ".bounded.json"), JsonSerializer.Serialize(result));
        private static TopoDS_Face FaceAt(TopoDS_Shape shape, int index = 0)
        {
            using (var e = new TopExp_Explorer(shape, TopAbs_ShapeEnum.FACE, TopAbs_ShapeEnum.SHAPE))
                for (; e.More(); e.Next(), index--) if (index == 0) using (var item = e.Current()) return item.ToFace();
            throw new InvalidOperationException("Missing face");
        }
        private static string Text(TopoDS_Shape shape) { using (var w = new StringWriter(CultureInfo.InvariantCulture)) { BRepTools.Write(shape, w); return w.ToString(); } }
        private static TopoDS_Shape Rational(double z, bool differentWeights = false)
        {
            using (var poles = new TColgp_Array2OfPnt(1, 3, 1, 3)) using (var weights = new TColStd_Array2OfReal(1, 3, 1, 3))
            using (var knots = new TColStd_Array1OfReal(1, 2)) using (var mults = new TColStd_Array1OfInteger(1, 2))
            {
                for (int u = 1; u <= 3; u++) for (int v = 1; v <= 3; v++)
                { poles.SetValue(u, v, new Pnt(5 * (u - 1), 5 * (v - 1), z)); weights.SetValue(u, v, u == 2 && v == 2 ? (differentWeights ? 3 : 2) : 1); }
                knots.SetValue(1, 0); knots.SetValue(2, 1); mults.SetValue(1, 3); mults.SetValue(2, 3);
                using (var s = new Geom_BSplineSurface(poles, weights, knots, knots, mults, mults, 2, 2, false, false))
                using (var m = new BRepBuilderAPI_MakeFace(s, 0, 1, 0, 1, 1e-7)) return m.Shape();
            }
        }
        internal static void Add(IDictionary<string, Action> cases)
        {
            cases.Add("Validation.ArithmeticAndContinuationOracles", () =>
            {
                var sum = BoundInterval.Exact(1e16) + BoundInterval.Exact(1);
                Check.True(sum.Lo < 1e16 && sum.Hi > 1e16, "Interval contains real10000000000000001 lost by nearest rounding");
                var norm = BoundVector.From(3, 4, 0).Norm;
                Check.True(norm.Lo <= 5 && norm.Hi >= 5, "Independent3-4-5norm oracle");
                double subnormal = BitConverter.Int64BitsToDouble(2);
                Check.True((subnormal / 2).Equals(double.Epsilon), "Runtime preserves IEEE subnormals required by interval arithmetic");
                var underflow = BoundInterval.Exact(double.Epsilon) * BoundInterval.Exact(0.5);
                Check.True(underflow.Lo <= 0 && underflow.Hi >= double.Epsilon, "Encloses real half-min-subnormal");
                bool overflow = false, zero = false;
                try { var unused = BoundInterval.Exact(double.MaxValue) * BoundInterval.Exact(2); } catch (BoundUnavailable) { overflow = true; }
                try { var unused = BoundInterval.Exact(1) / new BoundInterval(-1, 1); } catch (BoundUnavailable) { zero = true; }
                Check.True(overflow && zero, "Unsupported arithmetic fails closed");
                var factor = SplineContinuation.AxisFactor(new BoundInterval(2, 2), 0, 1, 2, 3, null, null);
                Check.True(factor >= 9 && factor < 9.000001, "Atu2 quadratic Bernstein basis is(1,-4,4), total absolute mass9");
                var upper = SplineContinuation.ErrorUpper(0.02, 1, 1, factor, 1);
                Check.True(upper >= 0.08 && upper < 0.181, "Polynomial with only last pole0.02 reaches0.08 outside domain");
                bool pole = false;
                try { SplineContinuation.ErrorUpper(0.02, 1, 2, 3, 1); } catch (BoundUnavailable) { pole = true; }
                Check.True(pole, "Linear rational denominator1+u may vanish atu-1; no finite proof");
            });
            cases.Add("Validation.IntervalVerdicts", () =>
            {
                Check.Equal("Verified", new ValidationMetric("Boundary", "plane", 0, 0.02, "proof").Status, "Upper bound below target");
                Check.Equal("Verified", new ValidationMetric("Boundary", "plane", 0, 0.05, "proof").Status, "Closed acceptance limit");
                Check.Equal("Failed", new ValidationMetric("Boundary", "plane", 0.06, 0.07, "proof").Status, "Proven lower exceeds target");
                Check.Equal("Unverified", new ValidationMetric("Boundary", "plane", 0.049, 0.051, "proof").Status, "Straddling interval");
                Check.Equal("Unverified", new ValidationMetric("Boundary", "plane", 0, null, "none").Status, "No upper bound");
                Check.Equal("Failed", new ValidationMetric("Topology", "solid", 0, 0, "check", mandatoryFailure: true).Status, "Mandatory failure dominates tiny distance");
                foreach (var bad in new[] { -1.0, double.NaN, double.PositiveInfinity })
                {
                    bool rejected = false;
                    try { new ValidationMetric("Boundary", "plane", 0, bad, "proof"); } catch (ArgumentException) { rejected = true; }
                    Check.True(rejected, "Invalid bound rejected");
                }
                bool inverted = false;
                try { new ValidationMetric("Boundary", "plane", 0.03, 0.02, "proof"); } catch (ArgumentException) { inverted = true; }
                Check.True(inverted, "Inverted interval rejected");
            });
            cases.Add("Validation.RequiredMetrics", () =>
            {
                Check.True(GeometryVerification.RequiredKinds.Contains("CarrierReference") && GeometryVerification.RequiredKinds.Contains("DatumPose"), "Conditional datum arithmetic cannot hide source recognition or whole-pose uncertainty");
                var all = GeometryVerification.RequiredKinds.Select(k => new ValidationMetric(k, "job", 0, 0.001, "proof")).ToList();
                var verified = new GeometryVerification(all);
                Check.Equal("Verified", verified.Status, "Every required pre-export metric bounded");
                Check.True(!verified.GeometryCertified, "No end-to-end STEP certificate before P12");
                Check.Near(0.001, verified.MaximumErrorUpperBoundMm.Value, 1e-15, "Aggregate maximum");
                Check.Equal("Unverified", new GeometryVerification(all.Skip(1)).Status, "Missing required kind");
                Check.Equal("Unverified", new GeometryVerification(Array.Empty<ValidationMetric>()).Status, "Empty report cannot pass");
                all.Add(new ValidationMetric("CutWalls", "spline", 0, null, "unsupported"));
                var unresolved = new GeometryVerification(all);
                Check.Equal("Unverified", unresolved.Status, "One unresolved wall blocks whole report");
                Check.True(unresolved.MaximumErrorUpperBoundMm == null, "No finite job bound hides uncertainty");
                all.Add(new ValidationMetric("Topology", "shell", 0, 0, "invalid", mandatoryFailure: true));
                Check.Equal("Failed", new GeometryVerification(all).Status, "Mandatory failure wins over missing proof");
            });
            cases.Add("Validation.ComposedBudgetRequired", () =>
            {
                Check.True(GeometryVerification.RequiredKinds.Contains("ErrorBudget"), "Stage metrics need a separate composed error budget");
                var stages = GeometryVerification.RequiredKinds.Where(k => k != "ErrorBudget").Select(k => new ValidationMetric(k, "job", 0, 0.03, "local stage bound")).ToArray();
                var missing = new GeometryVerification(stages);
                Check.Equal("Unverified", missing.Status, "Every stage below0.05does not establish the composed total");
                Check.True(missing.MaximumErrorUpperBoundMm == null, "No max-of-stage-bounds masquerades as total bound");
                var unresolved = new GeometryVerification(stages.Concat(new[] { new ValidationMetric("ErrorBudget", "composed", 0, 0.06, "two sequential0.03stage errors") }));
                Check.Equal("Unverified", unresolved.Status, "Composed0.06upper blocks acceptance even though every stage passes");
                Check.Near(0.06, unresolved.MaximumErrorUpperBoundMm.Value, 1e-15, "Only explicitly composed budget is the job upper");
                var tight = new GeometryVerification(stages.Concat(new[] { new ValidationMetric("ErrorBudget", "composed", 0, 0.04, "independent full path proof") }));
                Check.Equal("Verified", tight.Status, "Explicit complete-path budget under target");
                Check.Near(0.04, tight.MaximumErrorUpperBoundMm.Value, 1e-15, "Composed bound retained even when larger than each stage");
            });
            cases.Add("Validation.PlanesContinuous", () => ScopeChecks.Run(() =>
            {
                using (var source = Plane(0)) foreach (var shift in new[] { 0.0, 0.02, 0.06 }) using (var output = Plane(shift))
                {
                    var result = Compare(source, output); Save("plane-" + shift, result);
                    Check.Equal(shift > 0.05 ? "Failed" : "Verified", result.Status, "Continuous normal-offset verdict");
                    Check.True(result.UpperBoundMm.HasValue && result.UpperBoundMm.Value >= shift && result.UpperBoundMm.Value < shift + 1e-10, "Outward-rounded full-domain upper bound");
                    Check.True(result.LowerBoundMm <= shift && result.LowerBoundMm >= Math.Max(0, shift - 1e-10), "Plane-separation lower bound");
                }
            }));
            cases.Add("Validation.RigidPoseContinuous", () => ScopeChecks.Run(() =>
            {
                using (var source = Plane(34))
                {
                    var matrix = new Trsf(); matrix.SetValues(0, 1, 0, -20, 0, 0, 1, -30, 1, 0, 0, 90);
                    using (var t = new BRepBuilderAPI_Transform(source, matrix, true)) using (var output = t.Shape())
                    {
                        var frame = new Frame(new Vec3(10, 20, 30), Vec3.YAxis, Vec3.ZAxis, Vec3.XAxis, DatumChecks.Policy);
                        var result = Compare(source, output, new StationedTransform(frame, 100)); Save("rigid-pose", result);
                        Check.Equal("Verified", result.Status, "Proper nonidentity pose bounds same continuous geometry");
                        Check.True(result.UpperBoundMm < 1e-9, "Zero rigid displacement bounded with rounding");
                    }
                }
            }));
            cases.Add("Validation.LocalizedSplineLowerBound", () => ScopeChecks.Run(() =>
            {
                using (var plain = DatumChecks.BumpFace(0, true)) using (var bump = DatumChecks.BumpFace(0.06, true))
                {
                    var result = Compare(plain, bump); Save("localized-bump", result);
                    Check.Equal("Failed", result.Status, "Proven interior separation catches missed0.06peak");
                    Check.True(result.LowerBoundMm > 0.059999 && result.LowerBoundMm <= 0.060001, "Lower bound from interval Bezier point to plane");
                    Check.True(result.UpperBoundMm > 0.06, "Control hull upper includes hidden peak");
                }
            }));
            cases.Add("Validation.TrimDomainRequired", () => ScopeChecks.Run(() =>
            {
                using (var a = Plane(0)) using (var shifted = Plane(0, -9, 11)) using (var reverse = a.Reversed())
                {
                    Check.Equal("Unverified", Compare(a, shifted).Status, "Different UV domains cannot use support-only proof");
                    Check.Equal("Failed", Compare(a, reverse).Status, "Reversed oriented face fails mandatory correspondence");
                    using (var copy = new BRepBuilderAPI_Copy(a, true, false)) using (var b = copy.Shape())
                    using (var iterator = new TopoDS_Iterator(b, true, true)) using (var wire = iterator.Value()) using (var reversedWire = wire.Reversed()) using (var builder = new BRep_Builder())
                    {
                        b.Free(true); builder.Remove(b, wire); builder.Add(b, reversedWire);
                        var result = Compare(a, b); Save("reversed-loop", result);
                        Check.True(result.Status != "Verified", "Reversing only an outer loop cannot reuse trimmed-domain proof");
                    }
                }
                using (var a = DatumChecks.BumpFace(0.02)) using (var b = DatumChecks.BumpFace(0.02, false, 0.25))
                    Check.Equal("Unverified", Compare(a, b).Status, "Identical spline support but different bounded trim cannot pass");
            }));
            cases.Add("Validation.NearLimitAndUnsupportedPlacement", () => ScopeChecks.Run(() =>
            {
                using (var a = Plane(0)) using (var edge = Plane(0.05))
                {
                    var near = Compare(a, edge); Save("acceptance-boundary", near);
                    Check.Equal("Unverified", near.Status, "Outward rounding straddles exact requested limit");
                    var t = new Trsf(); t.SetTranslation(new Vec(0, 0, 0.02));
                    using (var m = new BRepBuilderAPI_Transform(a, t, false)) using (var placed = m.Shape())
                    {
                        var result = Compare(a, placed); Save("native-placement", result);
                        Check.Equal("Unverified", result.Status, "Unaudited native location composition never silently certifies");
                        Check.True(result.Metrics.Any(r => r.Reason != null && r.Reason.Contains("placement")), "Placement limitation identifies missing proof");
                    }
                }
            }));
            cases.Add("Validation.RationalBasisAndWeights", () => ScopeChecks.Run(() =>
            {
                using (var a = Rational(0)) using (var b = Rational(0.02)) using (var mismatch = Rational(0, true))
                {
                    var result = Compare(a, b); Save("rational-shift", result);
                    Check.Equal("Verified", result.Status, "Equal positive rational basis permits convex combination proof");
                    Check.True(result.UpperBoundMm >= 0.02 && result.UpperBoundMm < 0.020001, "Full rational control net displacement");
                    Check.Equal("Unverified", Compare(a, mismatch).Status, "Changed weights cannot reuse normalized basis proof");
                }
            }));
            cases.Add("Validation.SplineContinuationBound", () => ScopeChecks.Run(() =>
            {
                using (var input = ScopeChecks.Import("3dtube_cut.STEP"))
                using (var a = FaceAt(input.Shape, 47)) using (var copy = new BRepBuilderAPI_Copy(a, true, false)) using (var b = copy.Shape())
                {
                    var result = Compare(a, b); Save("spline-continuation", result);
                    Check.Equal("Verified", result.Status, "Matched polynomial continuation needs signed basis bound, not clamped source trim");
                    Check.True(result.UpperBoundMm < 1e-9, "Finite bound includes entire continued domain");
                }
            }));
            cases.Add("Validation.VertexGeometryIncluded", () => ScopeChecks.Run(() =>
            {
                using (var a = Plane(0)) using (var copy = new BRepBuilderAPI_Copy(a, true, false)) using (var b = copy.Shape())
                using (var e = new TopExp_Explorer(b, TopAbs_ShapeEnum.VERTEX, TopAbs_ShapeEnum.SHAPE)) using (var item = e.Current()) using (var v = item.ToVertex()) using (var builder = new BRep_Builder())
                {
                    var p = BRep_Tool.Pnt(v); builder.UpdateVertex(v, new Pnt(p.X, p.Y, 0.002), 0.003);
                    var result = Compare(a, b); Save("vertex-offset", result);
                    Check.Equal("Verified", result.Status, "Small vertex displacement remains bounded");
                    Check.True(result.UpperBoundMm >= 0.002 && result.UpperBoundMm < 0.002001, "Stored vertex points participate, independently of edge-curve agreement");
                }
            }));
            cases.Add("Validation.MissingHoleSameFaceCount", () => ScopeChecks.Run(() =>
            {
                using (var plain = Plane(0)) using (var hole = ScopeChecks.Drill(plain, new Pnt(0, 0, -30), new Dir(0, 0, 1), 2))
                using (var a = FaceAt(hole)) using (var b = FaceAt(plain))
                {
                    var result = BoundedFaceComparer.Compare(a, b, Identity); Save("missing-hole", result);
                    Check.Equal("Failed", result.Status, "Lost inner loop fails required feature correspondence");
                }
            }));
            cases.Add("Validation.FinalSuppliedBounds", () => ScopeChecks.Run(() =>
            {
                foreach (var name in new[] { "3dtube_cut.STEP", "3dtube_ori.STEP" }) using (var input = ScopeChecks.Import(name))
                {
                    var hash = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(input.SourcePath))).ToLowerInvariant(); var source = Text(input.Shape);
                    using (var pieces = TubeUnbender.Unbend(input.Shape, CarrierChecks.Policy(input.Facts), hash)) using (var joined = SolidAssembler.Join(pieces))
                    {
                        var before = Text(joined.Shape); var result = GeometryVerifier.Verify(joined); Save(name, result);
                        CylindricalTrimChecks.CheckSupplied(result, name);
                        Check.Equal("Unverified", result.Status, "Unbounded station/datum/clocking uncertainty blocks full job");
                        Check.Equal(0, result.MissingKinds.Count, "Every mandatory kind explicitly present");
                        Check.Equal(hash, result.SourceSha256, "Bounded report preserves actual input identity");
                        Check.True(result.Metrics.All(m => m.Status != "Failed"), "Nominal actual final output does not fail");
                        Check.True(result.Metrics.Any(m => m.Kind == "Topology" && m.Status == "Verified"), "Independent actual solid validation");
                        Check.True(result.Metrics.Any(m => m.Kind == "Replacements"), "Every replaced bend participates");
                        Check.True(result.Metrics.Any(m => m.Kind == "CarrierReference" && m.Status == "Unverified"), "Source carrier recognition remains an explicit mandatory uncertainty");
                        Check.True(result.Metrics.Where(m => m.Kind == "Stations" || m.Kind == "Clocking" || m.Kind == "DatumPose").All(m => m.Status == "Verified"), "Supplied datum arithmetic independently bounded with stated conditional reference");
                        Check.True(!result.GeometryCertified && result.MaximumErrorUpperBoundMm == null, "No end-to-end or unresolved-job certificate");
                        var splines = SurfaceSupportInventory.Extract(input.Shape).Where(p => p.NativeType == "BSplineSurface").Select(p => p.FaceIndex).ToHashSet();
                        int verified = 0;
                        foreach (var row in joined.Report.Faces.Where(r => r.OriginalSourceFaceIndex.HasValue && splines.Contains(r.OriginalSourceFaceIndex.Value)))
                        using (var a = FaceAt(input.Shape, row.OriginalSourceFaceIndex.Value)) using (var b = FaceAt(joined.Shape, row.FinalFaceIndex))
                        {
                            var pair = BoundedFaceComparer.Compare(a, b, pieces.Pieces[row.PieceIndex].SourceToStraight, "spline-" + row.OriginalSourceFaceIndex, "CutWalls"); Save(name + "-spline-" + row.OriginalSourceFaceIndex, pair);
                            Check.True(pair.Metrics.Any(m => m.Kind == "CutWalls" && m.UpperBoundMm.HasValue && m.Status == "Verified"), "Actual supplied spline wall receives continuous trimmed surface upper bound"); verified++;
                        }
                        Check.Equal(name.Contains("cut") ? 5 : 0, verified, "All source spline walls accounted");
                        Check.Equal(before, Text(joined.Shape), "Bound verification cannot mutate final output");
                    }
                    Check.Equal(source, Text(input.Shape), "Bound verification cannot mutate source");
                }
            }));
            cases.Add("Validation.InvalidFinalShellFails", () => ScopeChecks.Run(() =>
            {
                using (var shape = CarrierFixtureBuilder.BentTube(100, Math.PI / 2))
                using (var pieces = TubeUnbender.Unbend(shape, CarrierChecks.Policy(SolidInspector.Inspect(shape)), DatumChecks.Hash)) using (var joined = SolidAssembler.Join(pieces))
                using (var e = new TopExp_Explorer(joined.Shape, TopAbs_ShapeEnum.SHELL, TopAbs_ShapeEnum.SHAPE)) using (var shell = e.Current()) using (var face = FaceAt(joined.Shape)) using (var builder = new BRep_Builder())
                {
                    shell.Free(true); builder.Remove(shell, face);
                    var result = GeometryVerifier.Verify(joined); Save("invalid-shell", result);
                    Check.Equal("Failed", result.Status, "Mandatory invalid shell wins regardless of near-zero surviving distances");
                    Check.True(result.Metrics.Any(m => m.Kind == "Topology" && m.Status == "Failed"), "Actual topology failure is explicit");
                }
            }));
            cases.Add("Validation.ReferenceMutationRejected", () => ScopeChecks.Run(() =>
            {
                using (var shape = CarrierFixtureBuilder.BentTube(100, Math.PI / 2))
                using (var pieces = TubeUnbender.Unbend(shape, CarrierChecks.Policy(SolidInspector.Inspect(shape)), DatumChecks.Hash)) using (var joined = SolidAssembler.Join(pieces))
                using (var face = FaceAt(shape)) using (var builder = new BRep_Builder())
                {
                    builder.UpdateFace(face, 0.002);
                    var result = GeometryVerifier.Verify(joined); Save("changed-reference", result);
                    Check.Equal("Failed", result.Status, "Changed native reference cannot keep the previous input/report identity");
                    Check.True(result.Metrics.Any(m => m.Kind == "Correspondence" && m.Status == "Failed"), "Reference snapshot failure distinguished from topology failure");
                }
            }));
        }
    }
}
