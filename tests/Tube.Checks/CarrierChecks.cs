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
    internal static class CarrierChecks
    {
        internal static void Add(IDictionary<string, Action> cases)
        {
            cases.Add("Carrier.CutOnlyRecognizesFourLinesThreeArcs", () => Source("3dtube_cut.STEP", (chain, input) =>
            {
                Check.Equal(7, chain.Segments.Count, "Four straight regions and three bends");
                Check.Equal(6, chain.Interfaces.Count, "Six paired physical interfaces");
                Check.Near(34, chain.OuterDiameterMm, 1e-9, "Recognized OD");
                Check.Near(32, chain.InnerDiameterMm, 1e-9, "Recognized ID");
                Check.Equal(49, chain.SourcePatches.Count, "Every source patch retained");
                Check.True(chain.Segments.Select((x, i) => x.Kind == (i % 2 == 0 ? CarrierSegmentKind.Line : CarrierSegmentKind.Arc)).All(x => x), "Alternating ordered chain");
                Check.True(chain.Segments[0].Start == null && chain.Segments[6].End == null, "No invented stock ends");
                Check.True(!chain.Segments[0].LengthMm.HasValue && !chain.Segments[6].LengthMm.HasValue, "Terminal length waits for CutEnvelope");
                Check.True(!chain.GeometryCertified && !chain.ScopeValidated && !chain.TerminalDatumResolved, "Recognition keeps downstream gates explicit");
                var ownership = chain.Segments.SelectMany(x => x.InnerFaceIndices.Concat(x.OuterFaceIndices)).Concat(chain.PayloadFaceIndices).ToArray();
                Check.Equal(49, ownership.Distinct().Count(), "Every source face accounted");
                Check.Equal(49, ownership.Length, "No duplicated face ownership");
            }));
            cases.Add("Carrier.MatchesRoundedReferenceRadiiAngles", () => Source("3dtube_cut.STEP", (chain, input) =>
            {
                var arcs = chain.Segments.Where(x => x.Kind == CarrierSegmentKind.Arc).ToArray();
                var radii = new[] { 100.0, 150.0, 150.0 };
                var angles = new[] { 48.43246608059652, 70.0, 89.25944831343769 };
                for (int i = 0; i < 3; i++)
                {
                    Check.Near(radii[i], arcs[i].RadiusMm.Value, 1e-8, "Independent CLR oracle");
                    Check.Near(angles[i], Math.Abs(arcs[i].SignedAngleRad.Value) * 180 / Math.PI, 1e-5, "Independent bend-angle oracle");
                }
            }));
            cases.Add("Carrier.SplitPeriodicFacesEquivalent", () => InSession(() =>
            {
                using (var original = Import("3dtube_ori.STEP"))
                using (var cut = Import("3dtube_cut.STEP"))
                {
                    var a = CarrierRecognizer.Recognize(original.Shape, Policy(original.Facts));
                    var b = CarrierRecognizer.Recognize(cut.Shape, Policy(cut.Facts));
                    Compare(a, b);
                }
            }));
            cases.Add("Carrier.CutCylinderNotCarrier", () => Source("3dtube_cut.STEP", (chain, input) =>
            {
                var carrierFaces = chain.Segments.SelectMany(x => x.InnerFaceIndices.Concat(x.OuterFaceIndices)).ToHashSet();
                Check.True(chain.SourcePatches.Where(x => carrierFaces.Contains(x.FaceIndex)).All(x => x.Support != null && (Near(x.Support.RadiusMm, 16) || Near(x.Support.RadiusMm, 17))), "Section radii constrained by paired chain");
                Check.True(chain.PayloadFaceIndices.Any(i => chain.SourcePatches[i].Support != null && Near(chain.SourcePatches[i].Support.RadiusMm, 25)), "Notch cylinder retained as payload");
            }));
            cases.Add("Carrier.BSplineCutAllowed", () => Source("3dtube_cut.STEP", (chain, input) =>
                Check.Equal(5, chain.PayloadFaceIndices.Count(i => chain.SourcePatches[i].NativeType == "BSplineSurface"), "All five spline faces remain payload")));
            cases.Add("Carrier.RingUnionDetectsGapAndDuplicate", () =>
            {
                var full = AngularCoverage.Analyze(new[] { new AngularSpan(0, Math.PI), new AngularSpan(Math.PI, Math.PI) }, 1e-9);
                Check.True(full.GapRad < 1e-12 && full.OverlapRad < 1e-12, "Two exact half arcs cover one circle");
                var broken = AngularCoverage.Analyze(new[] { new AngularSpan(0, Math.PI), new AngularSpan(0, Math.PI) }, 1e-9);
                Check.Near(Math.PI, broken.GapRad, 1e-12, "Duplicate cannot hide missing half");
                Check.Near(Math.PI, broken.OverlapRad, 1e-12, "Overlapping half detected independently");
                var reversed = AngularCoverage.Analyze(new[] { new AngularSpan(Math.PI / 2, -Math.PI), new AngularSpan(Math.PI / 2, Math.PI) }, 1e-9);
                Check.True(reversed.GapRad < 1e-12 && reversed.OverlapRad < 1e-12, "Signed wrapped spans cover once");
            });
            cases.Add("Carrier.OppositeSemicirclesDoNotCorrespond", () => InSession(() =>
            {
                CarrierRegion Read(double start, double end, double minor)
                {
                    using (var torus = new gp_Torus(new Ax3(new Pnt(0, 0, 0), new Dir(0, 0, 1)), 100, minor))
                    using (var maker = new BRepBuilderAPI_MakeFace(torus, start, end, 0, 2 * Math.PI))
                    using (var face = maker.Shape())
                    {
                        var policy = NumericalPolicy.Create(1e-7, 1e-7, 200, 34);
                        return CarrierRegions.Build(CarrierObservationReader.Read(face, policy), policy).Single();
                    }
                }
                var inner = Read(0, Math.PI, 16);
                var opposite = Read(Math.PI, 2 * Math.PI, 17);
                var corresponding = Read(0, Math.PI, 17);
                var policy = NumericalPolicy.Create(1e-7, 1e-7, 200, 34);
                Check.True(!CarrierRegions.CenterlinesCorrespond(inner, opposite, policy), "Same circle, endpoints and angle cannot equate opposite semicircles");
                Check.True(CarrierRegions.CenterlinesCorrespond(inner, corresponding, policy), "Different section radii share the same occupied centerline arc");
            }));
            cases.Add("Carrier.BoundedCoaxialRegionsRemainSeparate", () => InSession(() =>
            {
                using (var support = new gp_Cylinder(new Ax3(new Pnt(0, 0, 0), new Dir(0, 0, 1)), 17))
                using (var a = new BRepBuilderAPI_MakeFace(support, 0, Math.PI, 0, 100))
                using (var b = new BRepBuilderAPI_MakeFace(support, Math.PI, 2 * Math.PI, 0, 100))
                using (var c = new BRepBuilderAPI_MakeFace(support, 0, Math.PI, 200, 300))
                using (var sa = a.Shape()) using (var sb = b.Shape()) using (var sc = c.Shape())
                using (var compound = new TopoDS_Compound()) using (var builder = new BRep_Builder())
                {
                    builder.MakeCompound(compound); builder.Add(compound, sa); builder.Add(compound, sb); builder.Add(compound, sc);
                    var policy = NumericalPolicy.Create(1e-7, 1e-7, 300, 34);
                    var regions = CarrierRegions.Build(CarrierObservationReader.Read(compound, policy), policy);
                    Check.Equal(2, regions.Count, "Resolved axial gap separates physical regions on one infinite support");
                    Check.Equal(2, regions[0].FaceIndices.Count, "Split U patches share the first region");
                }
            }));
            cases.Add("Carrier.NativeQuarterHalfAndLargeBends", () => InSession(() =>
            {
                foreach (var degrees in new[] { 90.0, 180.0, 225.0 })
                using (var shape = CarrierFixtureBuilder.BentTube(100, degrees * Math.PI / 180))
                {
                    var facts = SolidInspector.Inspect(shape);
                    Check.True(facts.Valid && facts.ExactValid && facts.SolidCount == 1, "Independent fixture must be one exact-valid hollow solid");
                    Check.Near(Math.PI * 33 * (200 + 100 * degrees * Math.PI / 180), facts.VolumeMm3, 0.01, "Analytical native fixture volume");
                    var chain = CarrierRecognizer.Recognize(shape, Policy(facts));
                    SaveFixture("bend-" + degrees, facts, chain, new { clrMm = 100, sweepDegrees = degrees, radiusOuterMm = 17, radiusInnerMm = 16, terminalLineLengthMm = 100 });
                    Check.Equal(3, chain.Segments.Count, "Two lines and one bend");
                    Check.Near(degrees, Math.Abs(chain.Segments[1].SignedAngleRad.Value) * 180 / Math.PI, 1e-6, "Actual bounded sweep, including large/half turn");
                }
            }));
            cases.Add("Carrier.SplitTorusUIntervalsMergeAndSeparate", () => InSession(() =>
            {
                using (var torus = new gp_Torus(new Ax3(new Pnt(0, 0, 0), new Dir(0, 0, 1)), 100, 17))
                using (var a = new BRepBuilderAPI_MakeFace(torus, 0, Math.PI / 4, 0, 2 * Math.PI))
                using (var b = new BRepBuilderAPI_MakeFace(torus, Math.PI / 4, Math.PI / 2, 0, 2 * Math.PI))
                using (var c = new BRepBuilderAPI_MakeFace(torus, Math.PI, 1.5 * Math.PI, 0, 2 * Math.PI))
                using (var sa = a.Shape()) using (var sb = b.Shape()) using (var sc = c.Shape())
                using (var compound = new TopoDS_Compound()) using (var builder = new BRep_Builder())
                {
                    builder.MakeCompound(compound); builder.Add(compound, sa); builder.Add(compound, sb); builder.Add(compound, sc);
                    var policy = NumericalPolicy.Create(1e-7, 1e-7, 200, 34);
                    var regions = CarrierRegions.Build(CarrierObservationReader.Read(compound, policy), policy);
                    Check.Equal(2, regions.Count, "Separate bounded arcs on one infinite torus");
                    Check.True(regions.All(x => Near(x.Width, Math.PI / 2)), "U-split patches merge into quarter arcs");
                    Check.Equal(1, regions.Count(x => x.FaceIndices.Count == 2), "Touching U patches share one bounded region");
                    Check.Equal(1, regions.Count(x => x.FaceIndices.Count == 1), "Separated U patch remains its own region");
                    Check.Equal("0,1,2", string.Join(",", regions.SelectMany(x => x.FaceIndices).OrderBy(x => x)), "All three bounded patches accounted exactly once");
                }
            }));
            cases.Add("Carrier.NativeSameAxisTerminalRegionsStayDistinct", () => InSession(() =>
            {
                using (var shape = CarrierFixtureBuilder.SameAxisEnds())
                {
                    var facts = SolidInspector.Inspect(shape);
                    Check.True(facts.Valid && facts.ExactValid && facts.SolidCount == 1, "Independent same-axis fixture is one exact-valid solid");
                    Check.Near(Math.PI * 33 * (700 + 200 * Math.PI), facts.VolumeMm3, 0.01, "Independent nine-portion analytical volume");
                    var chain = CarrierRecognizer.Recognize(shape, Policy(facts));
                    Check.Equal(9, chain.Segments.Count, "Five bounded line regions and four bends");
                    Check.Equal(8, chain.Interfaces.Count, "Same-axis ends do not merge into one graph node");
                    var first = chain.SourcePatches[chain.Segments[0].InnerFaceIndices[0]].Support;
                    var last = chain.SourcePatches[chain.Segments[8].InnerFaceIndices[0]].Support;
                    Check.Near(0, (first.Location - last.Location).Length, 1e-8, "Both terminal lines share the same infinite support axis");
                    Check.Near(1, Math.Abs(first.Axis.Dot(last.Axis)), 1e-12, "Same unsigned infinite support direction");
                    SaveFixture("same-axis-ends", facts, chain, new { clrMm = 100, bendCount = 4, eachSweepDegrees = 90, lineLengthsMm = new[] { 100, 100, 300, 100, 100 } });
                }
            }));
            cases.Add("Carrier.ReverseTraversalKeepsGeometry", () => InSession(() =>
            {
                using (var input = Import("3dtube_cut.STEP"))
                {
                    var policy = Policy(input.Facts);
                    var forward = CarrierRecognizer.Recognize(input.Shape, policy);
                    var reverse = CarrierRecognizer.Recognize(input.Shape, policy, true);
                    Check.Equal(forward.Segments.Count, reverse.Segments.Count, "Same chain under reverse traversal");
                    for (int i = 0; i < forward.Segments.Count; i++)
                    {
                        var a = forward.Segments[i]; var b = reverse.Segments[reverse.Segments.Count - 1 - i];
                        Check.Equal(string.Join(",", a.InnerFaceIndices), string.Join(",", b.InnerFaceIndices), "Face ownership independent of traversal");
                        Check.Near(0, (a.StartTangent + b.EndTangent).Length, 1e-9, "Reverse traversal changes tangent direction");
                        if (a.SignedAngleRad.HasValue) Check.Near(a.SignedAngleRad.Value, -b.SignedAngleRad.Value, 1e-9, "Signed arc reversal");
                    }
                }
            }));
            cases.Add("Carrier.NativeCloseLegAndNonplanar", () => InSession(() =>
            {
                using (var close = CarrierFixtureBuilder.BentTube(20, Math.PI))
                {
                    var facts = SolidInspector.Inspect(close);
                    Check.True(facts.Valid && facts.ExactValid && facts.SolidCount == 1, "Close-leg fixture validity");
                    Check.Equal(3, CarrierRecognizer.Recognize(close, Policy(facts)).Segments.Count, "6mm leg clearance does not create false links");
                    SaveFixture("close-leg", facts, CarrierRecognizer.Recognize(close, Policy(facts)), new { clrMm = 20, sweepDegrees = 180, freeLegGapMm = 6 });
                }
                using (var nonplanar = CarrierFixtureBuilder.Nonplanar())
                {
                    var facts = SolidInspector.Inspect(nonplanar);
                    Check.True(facts.Valid && facts.ExactValid && facts.SolidCount == 1, "Nonplanar fixture validity");
                    var chain = CarrierRecognizer.Recognize(nonplanar, Policy(facts));
                    SaveFixture("nonplanar", facts, chain, new { firstBendCenter = new[] { 100, 0, 0 }, secondBendCenter = new[] { 200, 100, 100 }, clrMm = 100, sweepDegrees = 90 });
                    Check.Equal(5, chain.Segments.Count, "Two perpendicular bends form a five-region chain");
                    Check.True(chain.Segments.Where(x => x.Kind == CarrierSegmentKind.Arc).All(x => Near(Math.Abs(x.SignedAngleRad.Value), Math.PI / 2)), "Independent nonplanar quarter-bend oracles");
                }
            }));
            cases.Add("Carrier.DamagedInterfaceRejected", () => InSession(() =>
            {
                using (var tube = CarrierFixtureBuilder.BentTube(100, Math.PI / 2))
                using (var drill = new BRepPrimAPI_MakeCylinder(new Ax2(new Pnt(-30, 0, 0), new Dir(1, 0, 0)), 5, 60))
                using (var cutter = drill.Shape()) using (var cut = new BRepAlgoAPI_Cut(tube, cutter)) using (var shape = cut.Shape())
                {
                    var facts = SolidInspector.Inspect(shape);
                    Check.True(facts.Valid && facts.ExactValid && facts.SolidCount == 1, "Damaged interface fixture remains a solid");
                    Program.ExpectCode("DamagedAnnularInterface", () => CarrierRecognizer.Recognize(shape, Policy(facts)));
                }
            }));
            cases.Add("Carrier.StraightTubeAndAmbiguousSteppedBore", () => InSession(() =>
            {
                using (var outerMaker = new BRepPrimAPI_MakeCylinder(17, 200))
                using (var innerMaker = new BRepPrimAPI_MakeCylinder(16, 200))
                using (var outer = outerMaker.Shape()) using (var bore = innerMaker.Shape())
                using (var cut = new BRepAlgoAPI_Cut(outer, bore)) using (var straight = cut.Shape())
                {
                    var facts = SolidInspector.Inspect(straight);
                    var chain = CarrierRecognizer.Recognize(straight, Policy(facts));
                    Check.Equal(1, chain.Segments.Count, "A straight tube remains one bounded line region");
                    Check.Equal(0, chain.Interfaces.Count, "Straight tube has no bend interfaces");
                    Program.ExpectCode("CarrierNotFound", () => CarrierRecognizer.Recognize(outer, Policy(SolidInspector.Inspect(outer))));
                    using (var largerBore = new BRepPrimAPI_MakeCylinder(new Ax2(new Pnt(0, 0, 100), new Dir(0, 0, 1)), 16.5, 100))
                    using (var cutter = largerBore.Shape()) using (var stepCut = new BRepAlgoAPI_Cut(straight, cutter)) using (var stepped = stepCut.Shape())
                    {
                        var stepFacts = SolidInspector.Inspect(stepped);
                        Check.True(stepFacts.Valid && stepFacts.ExactValid && stepFacts.SolidCount == 1, "Stepped bore is one exact-valid solid");
                        Program.ExpectCode("AmbiguousCarrier", () => CarrierRecognizer.Recognize(stepped, Policy(stepFacts)));
                    }
                }
            }));
            cases.Add("Carrier.TangentsAndInputGeometryRemainUnchanged", () => Source("3dtube_cut.STEP", (chain, input) =>
            {
                foreach (var segment in chain.Segments)
                {
                    Check.Near(1, segment.StartTangent.Length, 2e-14, "Unit start tangent");
                    Check.Near(1, segment.EndTangent.Length, 2e-14, "Unit end tangent");
                }
                var after = SolidInspector.Inspect(input.Shape);
                Check.True(after.ExactValid, "Input remains exact-valid after recognition");
                Check.Equal(input.Facts.FaceCount, after.FaceCount, "Input faces unchanged");
                Check.Near(input.Facts.VolumeMm3, after.VolumeMm3, 1e-9, "Input volume unchanged");
                Check.Near(input.Facts.MaxToleranceMm, after.MaxToleranceMm, 1e-12, "Recognition does not inflate tolerances");
            }));
        }

        private static bool Near(double a, double b) => Math.Abs(a - b) < 1e-5;
        private static void SaveFixture(string name, SolidFacts facts, CarrierChain chain, object recipe) =>
            File.WriteAllText(Path.Combine(Program.Artifacts, name + ".carrier-fixture.json"), System.Text.Json.JsonSerializer.Serialize(new
            { generator = "Native Macad4.4.2193/OCCT7.9.1 primitives + Fuse/Cut", recipe, facts, chain, certificate = "Unverified" }));
        private static ImportedStep Import(string name) => StepGateway.ImportForProcessing(Path.Combine(Program.Root, "docs", name));
        private static void InSession(Action action) { using (var session = new CadSession()) session.Run(action); }
        internal static NumericalPolicy Policy(SolidFacts facts) => NumericalPolicy.Create(facts.MaxToleranceMm, facts.NativeLinearResolutionMm,
            new[] { Math.Abs(facts.MinX), Math.Abs(facts.MaxX), Math.Abs(facts.MinY), Math.Abs(facts.MaxY), Math.Abs(facts.MinZ), Math.Abs(facts.MaxZ) }.Max(), 34);
        private static void Source(string name, Action<CarrierChain, ImportedStep> assert) => InSession(() =>
        {
            using (var input = Import(name))
            {
                var chain = CarrierRecognizer.Recognize(input.Shape, Policy(input.Facts));
                File.WriteAllText(Path.Combine(Program.Artifacts, name + ".carrier.json"), System.Text.Json.JsonSerializer.Serialize(chain));
                assert(chain, input);
            }
        });
        private static void Compare(CarrierChain a, CarrierChain b)
        {
            Check.Equal(a.Segments.Count, b.Segments.Count, "Source/cut carrier region count");
            for (int i = 0; i < a.Segments.Count; i++)
            {
                var x = a.Segments[i]; var y = b.Segments[i];
                Check.Equal(x.Kind, y.Kind, "Source/cut ordered kind");
                if (x.Start.HasValue && y.Start.HasValue) Check.Near(0, (x.Start.Value - y.Start.Value).Length, 1e-8, "Source/cut shared interface");
                if (x.SignedAngleRad.HasValue) Check.Near(x.SignedAngleRad.Value, y.SignedAngleRad.Value, 1e-9, "Source/cut signed bend angle");
            }
        }
    }
}
