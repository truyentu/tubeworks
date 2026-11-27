using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Macad.Occt;
using Tube.Cad;
using Tube.Testing;

namespace Tube.Checks
{
    internal static class ScopeChecks
    {
        internal static void Run(Action action) { using (var session = new CadSession()) session.Run(action); }
        internal static ImportedStep Import(string name) => StepGateway.ImportForProcessing(Path.Combine(Program.Root, "docs", name));
        internal static ImportedStep Import(string name, bool auditClosedReferences) => StepGateway.ImportForProcessing(Path.Combine(Program.Root, "docs", name), auditClosedReferences: auditClosedReferences);
        internal static TopoDS_Shape Drill(TopoDS_Shape shape, Pnt start, Dir axis, double radius)
        {
            using (var maker = new BRepPrimAPI_MakeCylinder(new Ax2(start, axis), radius, 60))
            using (var tool = maker.Shape()) using (var cut = new BRepAlgoAPI_Cut(shape, tool))
            { Check.True(cut.IsDone(), "Independent drill fixture built"); return cut.Shape(); }
        }
        internal static void Add(IDictionary<string, Action> cases)
        {
            cases.Add("Scope.SuppliedFaceOwnershipAndSplinePayload", () => Run(() =>
            {
                foreach (var name in new[] { "3dtube_ori.STEP", "3dtube_cut.STEP" }) using (var input = Import(name))
                {
                    var result = ScopeValidator.Validate(input.Shape, CarrierChecks.Policy(input.Facts));
                    Check.True(result.ScopeValidated && !result.GeometryCertified, "Scope only, no geometry certificate");
                    Check.Equal(input.Facts.FaceCount, result.FaceSegmentIndices.Count, "All faces assigned");
                    Check.True(result.FaceSegmentIndices.All(i => i >= 0 && i < result.Chain.Segments.Count), "No unowned faces");
                    if (name.Contains("cut")) Check.Equal(5, result.Chain.PayloadFaceIndices.Count(i => result.Chain.SourcePatches[i].NativeType == "BSplineSurface"), "All spline payload retained");
                    var after = SolidInspector.Inspect(input.Shape);
                    Check.Near(input.Facts.VolumeMm3, after.VolumeMm3, 1e-9, "Scope leaves input volume unchanged");
                    Check.True(after.ExactValid, "Scope leaves input exact-valid");
                    File.WriteAllText(Path.Combine(Program.Artifacts, name + ".scope.json"), System.Text.Json.JsonSerializer.Serialize(result));
                }
            }));
            cases.Add("Scope.StraightCutClearOfInterface", () => Run(() =>
            {
                using (var tube = CarrierFixtureBuilder.BentTube(100, Math.PI / 2))
                using (var shape = Drill(tube, new Pnt(-30, 0, -10), new Dir(1, 0, 0), 3))
                {
                    var result = ScopeValidator.Validate(shape, CarrierChecks.Policy(SolidInspector.Inspect(shape)));
                    Check.True(result.ScopeValidated, "Hole extends only to z=-7, clear of z=0 interface");
                }
            }));
            cases.Add("Scope.FeatureInBendRejected", () => Run(() =>
            {
                var c = 100 / Math.Sqrt(2);
                using (var tube = CarrierFixtureBuilder.BentTube(100, Math.PI / 2))
                using (var shape = Drill(tube, new Pnt(100 - c, -30, c), new Dir(0, 1, 0), 3))
                    Program.ExpectCode("FeatureInBend", () => ScopeValidator.Validate(shape, CarrierChecks.Policy(SolidInspector.Inspect(shape))));
            }));
            cases.Add("Scope.NumericalInterfaceClearanceGuard", () => Run(() =>
            {
                // Explicit coarse source-quality policy; do not inflate actual entity tolerances.
                var policy = Tube.Domain.NumericalPolicy.Create(0.001, 1e-7, 300, 34);
                using (var tube = CarrierFixtureBuilder.BentTube(100, Math.PI / 2))
                {
                    using (var clear = Drill(tube, new Pnt(-30, 0, -3.02), new Dir(1, 0, 0), 3))
                        Check.True(ScopeValidator.Validate(clear, policy).ScopeValidated, "0.02mm clearance exceeds0.008mm policy guard");
                    using (var near = Drill(tube, new Pnt(-30, 0, -3.002), new Dir(1, 0, 0), 3))
                        Program.ExpectCode("FeatureTouchesInterface", () => ScopeValidator.Validate(near, policy));
                }
            }));
            cases.Add("Scope.DamagedInterfaceRejected", () => Run(() =>
            {
                using (var tube = CarrierFixtureBuilder.BentTube(100, Math.PI / 2))
                using (var shape = Drill(tube, new Pnt(-30, 0, 0), new Dir(1, 0, 0), 3))
                    Program.ExpectCode("DamagedAnnularInterface", () => ScopeValidator.Validate(shape, CarrierChecks.Policy(SolidInspector.Inspect(shape))));
            }));
            cases.Add("Scope.MultipleBodiesAndSurfaceRejected", () => Run(() =>
            {
                using (var tube = CarrierFixtureBuilder.BentTube(100, Math.PI / 2))
                using (var other = CarrierFixtureBuilder.BentTube(100, Math.PI / 2))
                using (var compound = new TopoDS_Compound()) using (var builder = new BRep_Builder())
                {
                    var policy = CarrierChecks.Policy(SolidInspector.Inspect(tube));
                    builder.MakeCompound(compound); builder.Add(compound, tube); builder.Add(compound, other);
                    Program.ExpectCode("MultipleBodies", () => ScopeValidator.Validate(compound, policy));
                    using (var faces = new TopExp_Explorer(tube, TopAbs_ShapeEnum.FACE, TopAbs_ShapeEnum.SHAPE))
                    using (var face = faces.Current()) Program.ExpectCode("SurfaceOnly", () => ScopeValidator.Validate(face, policy));
                }
            }));
        }
    }
}
