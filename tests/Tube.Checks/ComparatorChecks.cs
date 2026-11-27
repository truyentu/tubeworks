using System;
using System.Collections.Generic;
using System.IO;
using Macad.Occt;
using Tube.Cad;
using Tube.Domain;
using Tube.Testing;

namespace Tube.Checks
{
    internal static class ComparatorChecks
    {
        private static StationedTransform Identity => new StationedTransform(Frame.Initial(Vec3.Zero, Vec3.ZAxis, 0, DatumChecks.Policy), 0);
        private static TopoDS_Shape Plane(double z)
        { using (var maker = new BRepBuilderAPI_MakeFace(new Pln(new Pnt(0, 0, z), new Dir(0, 0, 1)), -10, 10, -10, 10)) return maker.Shape(); }
        internal static void Add(IDictionary<string, Action> cases)
        {
            cases.Add("Comparator.IdentityAndNormalOffsets", () => ScopeChecks.Run(() =>
            {
                using (var source = Plane(0)) foreach (var shift in new[] { 0.0, 0.02, 0.06 }) using (var output = Plane(shift))
                {
                    var result = RegionComparator.Compare(source, output, Identity, DatumChecks.Policy);
                    Check.Near(shift, result.MeasuredMaximumMm, 1e-6, "Independent plane displacement");
                    Check.Equal(shift > 0.05 ? "Rejected" : "Unverified", result.Status, "Known error or insufficient proof");
                    Check.True(result.MaximumErrorUpperBoundMm == null && !result.GeometryCertified, "Sampling never yields a global certificate");
                    Check.True(result.Forward.FaceCount == result.Forward.SampledFaceCount && result.Reverse.SampledFaceCount > 0, "Bidirectional face coverage recorded");
                    File.WriteAllText(Path.Combine(Program.Artifacts, "plane-" + shift.ToString(System.Globalization.CultureInfo.InvariantCulture) + ".comparison.json"), System.Text.Json.JsonSerializer.Serialize(result));
                }
            }));
            cases.Add("Comparator.NonidentityPoseUsesInverseOutput", () => ScopeChecks.Run(() =>
            {
                using (var source = Plane(34))
                {
                    var pose = new Trsf(); pose.SetValues(0, 1, 0, -20, 0, 0, 1, -30, 1, 0, 0, 90);
                    using (var transform = new BRepBuilderAPI_Transform(source, pose, true)) using (var output = transform.Shape())
                    {
                        var frame = new Frame(new Vec3(10, 20, 30), Vec3.YAxis, Vec3.ZAxis, Vec3.XAxis, DatumChecks.Policy);
                        var result = RegionComparator.Compare(source, output, new StationedTransform(frame, 100), DatumChecks.Policy);
                        Check.Near(0, result.MeasuredMaximumMm, 1e-6, "Output is inverse-transformed into source frame");
                        Check.Equal("Unverified", result.Status, "No global proof from pose test");
                    }
                }
            }));
            cases.Add("Comparator.DeletedHoleDetected", () => ScopeChecks.Run(() =>
            {
                using (var plain = Plane(0)) using (var hole = ScopeChecks.Drill(plain, new Pnt(0, 0, -30), new Dir(0, 0, 1), 2))
                {
                    var result = RegionComparator.Compare(hole, plain, Identity, DatumChecks.Policy);
                    Check.True(result.MeasuredMaximumMm > 1, "Reverse probe at deleted hole detects missing trim");
                    Check.Equal("Rejected", result.Status, "Hole deletion cannot pass");
                }
            }));
            cases.Add("Comparator.LocalizedSplineBetweenSamplesStaysUnverified", () => ScopeChecks.Run(() =>
            {
                using (var plain = DatumChecks.BumpFace(0, true)) using (var bump = DatumChecks.BumpFace(0.06, true))
                {
                    using (var face = bump.ToFace()) using (var surface = new BRepAdaptor_Surface(face, true))
                        Check.Near(0.06, surface.Value(0.125, 0.125).Z, 1e-12, "Independent between-grid maximum");
                    var result = RegionComparator.Compare(plain, bump, Identity, DatumChecks.Policy);
                    Check.True(!result.GeometryCertified && result.MaximumErrorUpperBoundMm == null, "Missed localized peak cannot become Verified");
                    Check.True(result.CoverageLimitations.Count > 0, "Explicit unresolved continuous coverage");
                    File.WriteAllText(Path.Combine(Program.Artifacts, "localized-spline.comparison.json"), System.Text.Json.JsonSerializer.Serialize(result));
                }
            }));
            cases.Add("Comparator.SuppliedSplineCutAp203RoundTrip", () => ScopeChecks.Run(() =>
            {
                using (var input = ScopeChecks.Import("3dtube_cut.STEP"))
                {
                    var path = Path.Combine(Program.Artifacts, "bent-cut-comparator-ap203.step");
                    StepGateway.Export(input.Shape, path);
                    using (var reloaded = StepGateway.ImportForProcessing(path))
                    {
                        var result = RegionComparator.Compare(input.Shape, reloaded.Shape, Identity, CarrierChecks.Policy(input.Facts));
                        Check.True(result.MeasuredMaximumMm < 0.005, "Observed bent-cut round-trip drift within working quality budget");
                        Check.Equal("Unverified", result.Status, "AP203/probe agreement does not certify continuous geometry");
                        Check.Equal(result.Forward.FaceCount, result.Forward.SampledFaceCount, "Every narrow source face needs an accepted interior probe");
                        Check.Equal(result.Reverse.FaceCount, result.Reverse.SampledFaceCount, "Every narrow output face needs an accepted interior probe");
                        File.WriteAllText(Path.Combine(Program.Artifacts, "bent-cut-ap203.comparison.json"), System.Text.Json.JsonSerializer.Serialize(result));
                    }
                }
            }));
        }
    }
}
