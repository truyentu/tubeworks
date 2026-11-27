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
    internal static class SupportChecks
    {
        private static readonly NumericalPolicy Policy = NumericalPolicy.Create(0.0001, 1e-7, 1500, 34);

        internal static void Add(IDictionary<string, Action> cases)
        {
            cases.Add("Support.CutInventoryRetainsEveryFace", () => InSession(() =>
            {
                using (var input = StepGateway.ImportForProcessing(Path.Combine(Program.Root, "docs", "3dtube_cut.STEP")))
                {
                    var patches = SurfaceSupportInventory.Extract(input.Shape);
                    Check.Equal(49, patches.Count, "All cut input faces accounted for");
                    Check.Equal(49, patches.Select(x => x.FaceIndex).Distinct().Count(), "Unique local face identities");
                    Check.Equal(5, patches.Count(x => x.NativeType == "BSplineSurface" && x.Support == null), "Spline cuts remain represented");
                    Check.Equal(12, patches.Count(x => x.NativeType == "Torus"), "All bounded bend patches retained");
                    var groups = SurfaceSupportInventory.Group(patches, InputPolicy(input.Facts));
                    var cylinders = groups.Where(x => x.Support.Kind == AnalyticSupportKind.Cylinder).ToArray();
                    Check.Equal(8, cylinders.Count(x => Near(x.Support.RadiusMm, 16) || Near(x.Support.RadiusMm, 17)), "Four inner and four outer cylinder supports");
                    Check.True(cylinders.Any(x => Near(x.Support.RadiusMm, 7.75893022940018)), "Small cut cylinder remains represented");
                    Check.True(cylinders.Any(x => Near(x.Support.RadiusMm, 25)), "Notch cylinder remains represented");
                    var tori = groups.Where(x => x.Support.Kind == AnalyticSupportKind.Torus).ToArray();
                    Check.Equal(6, tori.Length, "Three inner and three outer torus supports");
                    Check.Equal(2, tori.Count(x => Near(x.Support.MajorRadiusMm, 100)), "First bend inner/outer CLR");
                    Check.Equal(4, tori.Count(x => Near(x.Support.MajorRadiusMm, 150)), "Other bend inner/outer CLR");
                    Check.True(tori.All(x => Near(x.Support.RadiusMm, 16) || Near(x.Support.RadiusMm, 17)), "Bend section radii");
                    Save("cut-supports.json", patches, groups);
                }
            }));
            cases.Add("Support.OriginalPeriodicPatchesShareSupport", () => InSession(() =>
            {
                using (var input = StepGateway.Import(Path.Combine(Program.Root, "docs", "3dtube_ori.STEP")))
                {
                    var patches = SurfaceSupportInventory.Extract(input.Shape);
                    var groups = SurfaceSupportInventory.Group(patches, InputPolicy(input.Facts));
                    Check.Equal(30, patches.Count, "Original face count");
                    Check.Equal(8, groups.Count(x => x.Support.Kind == AnalyticSupportKind.Cylinder), "Original cylinder supports");
                    Check.Equal(6, groups.Count(x => x.Support.Kind == AnalyticSupportKind.Torus), "Original torus supports");
                    Check.True(groups.All(x => x.FaceIndices.Count == 2), "Periodic split patches do not duplicate support groups");
                    Save("original-supports.json", patches, groups);
                }
            }));
            cases.Add("Support.LocatedTrimmedSurfacesUseWorldCoordinates", () => InSession(() =>
            {
                var axes = new Ax3(new Pnt(10, 20, 30), new Dir(0, 1, 0));
                using (var cylinder = new gp_Cylinder(axes, 17))
                using (var torus = new gp_Torus(axes, 100, 16))
                using (var cylinderFace = new BRepBuilderAPI_MakeFace(cylinder, 0, Math.PI, -5, 20))
                using (var torusFace = new BRepBuilderAPI_MakeFace(torus, 0, Math.PI / 2, 0, Math.PI))
                using (var c = cylinderFace.Shape())
                using (var t = torusFace.Shape())
                using (var compound = new TopoDS_Compound())
                using (var builder = new BRep_Builder())
                {
                    Check.True(cylinderFace.IsDone() && torusFace.IsDone(), "Bounded native fixture construction");
                    builder.MakeCompound(compound); builder.Add(compound, c); builder.Add(compound, t);
                    var patches = SurfaceSupportInventory.Extract(compound);
                    Check.Equal(2, patches.Count, "Bounded native fixture faces");
                    var cp = patches.Single(x => x.NativeType == "Cylinder");
                    var tp = patches.Single(x => x.NativeType == "Torus");
                    NearVector(new Vec3(10, 0, 30), cp.Support.Location);
                    NearVector(new Vec3(10, 20, 30), tp.Support.Location);
                    NearVector(Vec3.YAxis, cp.Support.Axis); NearVector(Vec3.YAxis, tp.Support.Axis);
                    Check.Near(17, cp.Support.RadiusMm, 1e-12, "Cylinder radius");
                    Check.Near(16, tp.Support.RadiusMm, 1e-12, "Torus minor radius");
                    Check.Near(100, tp.Support.MajorRadiusMm, 1e-12, "Torus major radius");
                    Check.Near(Math.PI, cp.UMax, 1e-12, "Restricted cylinder U");
                    Check.Near(-5, cp.VMin, 1e-12, "Restricted cylinder V start");
                    Check.Near(20, cp.VMax, 1e-12, "Restricted cylinder V end");
                    Check.Near(Math.PI / 2, tp.UMax, 1e-12, "Restricted torus U");
                    using (var placement = new TopLoc_Location(new Trsf(new Vec(50, -10, 5))))
                    using (var moved = compound.Moved(placement))
                    {
                        var placed = SurfaceSupportInventory.Extract(moved);
                        NearVector(new Vec3(60, 0, 35), placed.Single(x => x.NativeType == "Cylinder").Support.Location);
                        NearVector(new Vec3(60, 10, 35), placed.Single(x => x.NativeType == "Torus").Support.Location);
                        NearVector(new Vec3(10, 20, 30), tp.Support.Location);
                    }
                }
            }));
            cases.Add("Support.AxisSignAndOriginEquivalent", () =>
            {
                var patches = new[]
                {
                    Patch(0, new AnalyticSurfaceSupport(AnalyticSupportKind.Cylinder, new Vec3(10, 20, -100), Vec3.ZAxis, 17)),
                    Patch(1, new AnalyticSurfaceSupport(AnalyticSupportKind.Cylinder, new Vec3(10, 20, 100), -Vec3.ZAxis, 17)),
                    Patch(2, new AnalyticSurfaceSupport(AnalyticSupportKind.Torus, new Vec3(10, 20, 30), Vec3.ZAxis, 17, 100)),
                    Patch(3, new AnalyticSurfaceSupport(AnalyticSupportKind.Torus, new Vec3(10, 20, 30), -Vec3.ZAxis, 17, 100))
                };
                var groups = SurfaceSupportInventory.Group(patches, Policy);
                Check.Equal(2, groups.Count, "Unsigned equivalent analytic supports");
                Check.True(groups.All(x => x.FaceIndices.Count == 2), "Both patches retained in each group");
                NearVector(new Vec3(10, 20, 0), patches[0].Support.Location);
                NearVector(new Vec3(10, 20, 0), patches[1].Support.Location);
                NearVector(Vec3.ZAxis, patches[1].Support.Axis);
                Check.Equal(1, patches[1].FaceIndex, "Grouping cannot change source metadata");
            });
            cases.Add("Support.NearbyDistinctSupportsRemainSeparate", () =>
            {
                var patches = new[]
                {
                    Patch(0, new AnalyticSurfaceSupport(AnalyticSupportKind.Cylinder, Vec3.Zero, Vec3.ZAxis, 17)),
                    Patch(1, new AnalyticSurfaceSupport(AnalyticSupportKind.Cylinder, new Vec3(0.01, 0, 0), Vec3.ZAxis, 17)),
                    Patch(2, new AnalyticSurfaceSupport(AnalyticSupportKind.Torus, Vec3.Zero, Vec3.ZAxis, 17, 100)),
                    Patch(3, new AnalyticSurfaceSupport(AnalyticSupportKind.Torus, Vec3.Zero, Vec3.ZAxis, 17, 150)),
                    Patch(4, new AnalyticSurfaceSupport(AnalyticSupportKind.Torus, new Vec3(0.01, 0, 0), Vec3.ZAxis, 17, 100)),
                    Patch(5, new AnalyticSurfaceSupport(AnalyticSupportKind.Cylinder, Vec3.Zero, Vec3.XAxis, 17))
                };
                Check.Equal(6, SurfaceSupportInventory.Group(patches, Policy).Count, "Position, plane and CLR distinguish supports");
            });
            cases.Add("Support.ToleranceChainsAreAmbiguous", () =>
            {
                var patches = Enumerable.Range(0, 3).Select(i => Patch(i,
                    new AnalyticSurfaceSupport(AnalyticSupportKind.Cylinder, Vec3.Zero, Vec3.ZAxis, 17 + i * 0.75 * Policy.RecognizeLinearMm))).ToArray();
                foreach (var order in new[] { new[] { 0, 1, 2 }, new[] { 0, 2, 1 }, new[] { 1, 0, 2 }, new[] { 1, 2, 0 }, new[] { 2, 0, 1 }, new[] { 2, 1, 0 } })
                    Program.ExpectCode("AmbiguousSupportGrouping", () => SurfaceSupportInventory.Group(order.Select(i => patches[i]).ToArray(), Policy));
            });
            cases.Add("Support.GroupingResourceAndIdentityGuards", () =>
            {
                var support = new AnalyticSurfaceSupport(AnalyticSupportKind.Cylinder, Vec3.Zero, Vec3.ZAxis, 17);
                ExpectArgument(() => SurfaceSupportInventory.Group(new[] { Patch(0, support), Patch(0, support) }, Policy));
                ExpectArgument(() => SurfaceSupportInventory.Group(new[] { Patch(0, support) }, null));
                Program.ExpectCode("UnsupportedComplexity", () => SurfaceSupportInventory.Group(Enumerable.Range(0, 4097).Select(i => Patch(i, support)).ToArray(), Policy));
                ExpectArgument(() => new AnalyticSurfaceSupport(AnalyticSupportKind.Cylinder, Vec3.Zero, Vec3.Zero, 17));
                ExpectArgument(() => new AnalyticSurfaceSupport(AnalyticSupportKind.Cylinder, Vec3.Zero, Vec3.ZAxis, double.NaN));
                ExpectArgument(() => new AnalyticSurfaceSupport(AnalyticSupportKind.Torus, Vec3.Zero, Vec3.ZAxis, 17, 0));
                ExpectArgument(() => new SurfacePatch(0, "Cylinder", support, 1, 0, 0, 1));
                ExpectArgument(() => new SurfacePatch(0, "Cylinder", support, 0, double.PositiveInfinity, 0, 1));
            });
            cases.Add("Support.CutBoundedTopologyAccountsForAllUses", () => TopologySource("3dtube_cut.STEP", 49, 138, 276));
            cases.Add("Support.OriginalBoundedTopologyAccountsForAllUses", () => TopologySource("3dtube_ori.STEP", 30, 72, 144));
            cases.Add("Support.CoincidentSolidsKeepDistinctTopologyAndSeams", () => InSession(() =>
            {
                using (var a = new BRepPrimAPI_MakeCylinder(17, 200))
                using (var b = new BRepPrimAPI_MakeCylinder(17, 200))
                using (var sa = a.Shape())
                using (var sb = b.Shape())
                using (var compound = new TopoDS_Compound())
                using (var builder = new BRep_Builder())
                {
                    builder.MakeCompound(compound); builder.Add(compound, sa); builder.Add(compound, sb);
                    var snapshot = SurfaceTopologyInventory.Extract(compound);
                    Check.Equal(6, snapshot.Patches.Count, "Two independent identical cylinders have six faces");
                    Check.Equal(6, snapshot.Edges.Count, "Independent coincident edges must not merge");
                    Check.Equal(12, snapshot.Edges.Sum(x => x.Uses.Count), "Seam occurrences preserved");
                    Check.Equal(2, snapshot.Edges.Count(x => x.FaceIndices.Count == 1 && x.Uses.Count == 2), "Two seams each occur twice on their own face");
                    Check.True(snapshot.Edges.All(x => x.Uses.Count == 2), "Closed native cylinder edge uses");
                }
            }));
            cases.Add("Support.DegenerateSphereEdgesRemainAccounted", () => InSession(() =>
            {
                using (var maker = new BRepPrimAPI_MakeSphere(17))
                using (var shape = maker.Shape())
                {
                    var snapshot = SurfaceTopologyInventory.Extract(shape);
                    Check.Equal(1, snapshot.Patches.Count, "One spherical support face");
                    var degenerate = snapshot.Edges.Where(x => x.Degenerate).ToArray();
                    Check.Equal(2, degenerate.Length, "Both native polar edges retained");
                    Check.True(degenerate.All(x => x.Circle == null && !x.FirstParameter.HasValue && !x.StartPoint.HasValue), "No invented 3D curve for degenerate topology");
                    Check.True(snapshot.Edges.All(x => x.Uses.Count > 0), "Every native edge has occurrence evidence");
                }
            }));
        }

        private static void TopologySource(string name, int faces, int edges, int uses) => InSession(() =>
        {
            using (var input = StepGateway.ImportForProcessing(Path.Combine(Program.Root, "docs", name)))
            {
                var snapshot = SurfaceTopologyInventory.Extract(input.Shape);
                File.WriteAllText(Path.Combine(Program.Artifacts, name + ".topology.json"), System.Text.Json.JsonSerializer.Serialize(snapshot));
                Check.Equal(faces, snapshot.Patches.Count, "Every source face retained");
                Check.Equal(edges, snapshot.Edges.Count, "Independent STEP edge count");
                Check.Equal(uses, snapshot.Edges.Sum(x => x.Uses.Count), "Independent oriented edge count");
                Check.True(snapshot.Edges.All(x => x.Uses.Count == 2), "Closed manifold edge occurrence coverage");
                Check.Equal(edges, snapshot.Edges.Select(x => x.EdgeIndex).Distinct().Count(), "Unique native edge identity");
                var interfaces = snapshot.Edges.Where(edge => edge.FaceIndices.Select(i => snapshot.Patches[i].NativeType).Contains("Cylinder") &&
                    edge.FaceIndices.Select(i => snapshot.Patches[i].NativeType).Contains("Torus")).ToArray();
                Check.Equal(36, SourceInterfaceCount(name), "Independent pinned STEP boundary graph oracle");
                Check.Equal(SourceInterfaceCount(name), interfaces.Length, "Shared native boundaries agree with independently parsed source graph");
                foreach (var edge in interfaces)
                {
                    Check.True(edge.Circle != null, "Analytic circular tube interface boundary");
                    foreach (var face in edge.FaceIndices)
                        Check.Near(snapshot.Patches[face].Support.RadiusMm, edge.Circle.RadiusMm, 1e-9, "Native interface circle matches both incident section radii");
                }
                if (name.Contains("cut")) Check.Equal(5, snapshot.Patches.Count(x => x.NativeType == "BSplineSurface"), "Spline cut faces remain in topology snapshot");
            }
        });

        private static int SourceInterfaceCount(string name)
        {
            var document = StepDocument.Parse(File.ReadAllText(Path.Combine(Program.Root, "docs", name)));
            var adjacency = new Dictionary<int, HashSet<string>>();
            foreach (var face in document.Records.Values.Where(x => x.Components.ContainsKey("ADVANCED_FACE")))
            {
                var arguments = face.Components["ADVANCED_FACE"];
                var supportTypes = document.Records[arguments[2].Reference].Components.Keys;
                foreach (var boundReference in arguments[1].Items)
                {
                    var bound = document.Records[boundReference.Reference].Components.Values.Single();
                    var loop = document.Records[bound[1].Reference].Components["EDGE_LOOP"];
                    foreach (var orientedReference in loop[1].Items)
                    {
                        var oriented = document.Records[orientedReference.Reference].Components["ORIENTED_EDGE"];
                        var edgeId = oriented[3].Reference;
                        if (!adjacency.TryGetValue(edgeId, out var types)) adjacency.Add(edgeId, types = new HashSet<string>());
                        foreach (var type in supportTypes) types.Add(type);
                    }
                }
            }
            return adjacency.Values.Count(x => x.Contains("CYLINDRICAL_SURFACE") && x.Contains("TOROIDAL_SURFACE"));
        }

        private static SurfacePatch Patch(int index, AnalyticSurfaceSupport support) => new SurfacePatch(index, support.Kind.ToString(), support, 0, Math.PI, 0, 10);
        private static bool Near(double a, double b) => Math.Abs(a - b) <= 0.00001;
        private static void NearVector(Vec3 expected, Vec3 actual) => Check.Near(0, (actual - expected).Length, 1e-10, "World-space support coordinate");
        private static void InSession(Action action) { using (var session = new CadSession()) session.Run(action); }
        private static void ExpectArgument(Action action)
        {
            try { action(); } catch (ArgumentException) { return; }
            throw new InvalidOperationException("Expected invalid metadata/policy argument rejection");
        }
        private static NumericalPolicy InputPolicy(SolidFacts facts) => NumericalPolicy.Create(facts.MaxToleranceMm, facts.NativeLinearResolutionMm,
            new[] { Math.Abs(facts.MinX), Math.Abs(facts.MinY), Math.Abs(facts.MinZ), Math.Abs(facts.MaxX), Math.Abs(facts.MaxY), Math.Abs(facts.MaxZ) }.Max(), 34);
        private static void Save(string name, IReadOnlyList<SurfacePatch> patches, IReadOnlyList<AnalyticSupportGroup> groups)
            => File.WriteAllText(Path.Combine(Program.Artifacts, name), System.Text.Json.JsonSerializer.Serialize(new { patches, groups, scope = "Infinite support inventory only; not an ordered carrier or geometry certificate" }));
    }
}
