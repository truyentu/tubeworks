using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using Macad.Occt;
using Tube.Cad;
using Tube.Testing;

namespace Tube.Checks
{
    internal static class PartitionChecks
    {
        private static string NativeText(TopoDS_Shape shape)
        { using (var writer = new StringWriter(CultureInfo.InvariantCulture)) { BRepTools.Write(shape, writer); return writer.ToString(); } }

        private static TopoDS_Shape Item(TopoDS_Shape shape, TopAbs_ShapeEnum type, int index)
        {
            using (var iterator = new TopExp_Explorer(shape, type, TopAbs_ShapeEnum.SHAPE))
                for (int i = 0; iterator.More(); iterator.Next(), i++) if (i == index) return iterator.Current();
            throw new InvalidOperationException("Missing test topology item");
        }
        private static void RemoveFace(TopoDS_Shape solid, int index)
        {
            using (var face = Item(solid, TopAbs_ShapeEnum.FACE, index))
            using (var shell = Item(solid, TopAbs_ShapeEnum.SHELL, 0))
            using (var builder = new BRep_Builder()) { shell.Free(true); builder.Remove(shell, face); }
        }
        private static int Count(TopoDS_Shape shape, TopAbs_ShapeEnum type)
        { int count = 0; using (var explorer = new TopExp_Explorer(shape, type, TopAbs_ShapeEnum.SHAPE)) for (; explorer.More(); explorer.Next()) count++; return count; }
        private static (double Volume, double EstimatedRelativeError) AdaptiveVolume(TopoDS_Shape shape, double epsilon)
        {
            using (var properties = new GProp_GProps())
            { var error = BRepGProp.VolumeProperties(shape, properties, epsilon, true, false); return (properties.Mass(), error); }
        }
        private static (double Volume, double EstimatedRelativeError) CommonPlaneVolume(TopoDS_Shape shape, double epsilon)
        {
            using (var properties = new GProp_GProps())
            {
                var error = BRepGProp.VolumePropertiesGK(shape, properties, new Pln(new Pnt(0, 0, 0), new Dir(0, 0, 1)), epsilon, true, true, false, false, false);
                Check.True(double.IsFinite(error) && error >= 0 && double.IsFinite(properties.Mass()), "Common-plane GK diagnostic completed");
                return (properties.Mass(), error);
            }
        }
        private static void Save(string name, PartitionedTube partition)
        {
            File.WriteAllText(Path.Combine(Program.Artifacts, name + ".partition.json"), JsonSerializer.Serialize(partition.Report));
            foreach (var region in partition.Regions)
                Check.True(BRepTools.Write(region.Shape, Path.Combine(Program.Artifacts, name + ".region-" + region.SourceSegmentIndex + ".brep")), "Local bent BREP saved");
        }
        private static void AssertPartition(TopoDS_Shape source, PartitionedTube partition, int count)
        {
            var report = partition.Report;
            Check.Equal(count, partition.Regions.Count, "One local solid per carrier segment");
            Check.True(report.CorrespondenceEstablished && !report.GeometryCertified && report.MaximumErrorUpperBoundMm == null, "Topology lineage is established without certifying accuracy");
            Check.Equal("Unverified", report.Status, "P08 retains unverified geometry");
            Check.Equal(SolidInspector.Inspect(source).FaceCount, report.SourceFaces.Count, "All full source faces accounted");
            Check.Equal(report.SourceFaces.Count, report.SourceFaces.Select(x => x.SourceFaceIndex).Distinct().Count(), "One assignment per source face");
            Check.Equal(count - 1, report.Caps.Count, "One shared cap per interface");
            foreach (var region in partition.Regions)
            {
                var facts = SolidInspector.Inspect(region.Shape);
                Check.True(facts.ExactValid && facts.Valid && facts.SolidCount == 1 && facts.VolumeMm3 > 0, "Each actual region is exact-valid and positive");
            }
            Check.True(report.RegionComparisons.All(x => x.Status == "Unverified" && x.Forward.FaceCount == x.Forward.SampledFaceCount
                && x.Reverse.FaceCount == x.Reverse.SampledFaceCount && x.MeasuredMaximumMm < 0.005), "Region external-face comparisons have two-way coverage");
            Check.True(report.ExteriorComparison.Status == "Unverified" && report.ExteriorComparison.MeasuredMaximumMm < 0.005, "Reconstructed exterior compared against source");
        }
        internal static void Add(IDictionary<string, Action> cases)
        {
            cases.Add("Partition.AllMaterialAccountedFor", () => ScopeChecks.Run(() =>
            {
                foreach (var name in new[] { "3dtube_ori.STEP", "3dtube_cut.STEP" }) using (var input = ScopeChecks.Import(name))
                {
                    var before = NativeText(input.Shape);
                    using (var partition = RegionPartitioner.Partition(input.Shape, CarrierChecks.Policy(input.Facts)))
                    {
                        AssertPartition(input.Shape, partition, 7);
                        Save(name, partition);
                        var volumes = new List<object>();
                        double commonSource = 0, commonSum = 0;
                        foreach (var epsilon in new[] { 1e-6, 1e-8 })
                        {
                            var source = AdaptiveVolume(input.Shape, epsilon);
                            var parts = partition.Regions.Select(x => AdaptiveVolume(x.Shape, epsilon)).ToArray();
                            volumes.Add(new { Epsilon = epsilon, SourceMm3 = source.Volume, SumMm3 = parts.Sum(x => x.Volume),
                                DifferenceMm3 = parts.Sum(x => x.Volume) - source.Volume, SourceEstimatedRelativeError = source.EstimatedRelativeError,
                                RegionEstimatedRelativeErrors = parts.Select(x => x.EstimatedRelativeError).ToArray() });
                            var gkSource = CommonPlaneVolume(input.Shape, epsilon);
                            var gkParts = partition.Regions.Select(x => CommonPlaneVolume(x.Shape, epsilon)).ToArray();
                            commonSource = gkSource.Volume; commonSum = gkParts.Sum(x => x.Volume);
                            volumes.Add(new { Method = "CommonPlaneGaussKronrod", Epsilon = epsilon, SourceMm3 = commonSource, SumMm3 = commonSum,
                                DifferenceMm3 = commonSum - commonSource, SourceEstimatedRelativeError = gkSource.EstimatedRelativeError,
                                RegionEstimatedRelativeErrors = gkParts.Select(x => x.EstimatedRelativeError).ToArray() });
                        }
                        File.WriteAllText(Path.Combine(Program.Artifacts, name + ".volume-diagnostic.json"), JsonSerializer.Serialize(new {
                            DefaultSourceMm3 = input.Facts.VolumeMm3, DefaultRegionSumMm3 = partition.Report.RegionVolumeSumMm3, Adaptive = volumes }));
                        Check.Near(commonSource, commonSum, 0.01, "Common-plane GK volume diagnostic; no geometry certificate");
                        Check.Equal(before, NativeText(input.Shape), "Input native topology/geometry/tolerances remain unchanged");
                    }
                }
            }));
            cases.Add("Partition.StraightCutFacesPreserved", () => ScopeChecks.Run(() =>
            {
                using (var input = ScopeChecks.Import("3dtube_cut.STEP"))
                using (var partition = RegionPartitioner.Partition(input.Shape, CarrierChecks.Policy(input.Facts)))
                {
                    var source = SurfaceSupportInventory.Extract(input.Shape);
                    var splines = source.Where(x => x.NativeType == "BSplineSurface").Select(x => x.FaceIndex).ToHashSet();
                    Check.Equal(5, splines.Count, "Real source has five spline cut walls");
                    var maps = partition.Report.SourceFaces.Where(x => splines.Contains(x.SourceFaceIndex)).ToArray();
                    Check.Equal(5, maps.Length, "No spline wall dropped");
                    Check.True(maps.All(x => x.Payload && x.SharedGeometry && x.WireCount > 0 && x.EdgeOccurrenceCount > 0
                        && partition.Regions[x.SourceSegmentIndex].Kind == Tube.Domain.CarrierSegmentKind.Line), "Complete spline faces/trim/curves retained on straights");
                    Check.Equal(21, partition.Report.SourceFaces.Count(x => x.Payload), "All payload, including ends and cuts, retained");
                }
            }));
            cases.Add("Partition.CloseLegNotCaptured", () => ScopeChecks.Run(() =>
            {
                using (var tube = CarrierFixtureBuilder.BentTube(20, Math.PI))
                using (var partition = RegionPartitioner.Partition(tube, CarrierChecks.Policy(SolidInspector.Inspect(tube))))
                {
                    AssertPartition(tube, partition, 3);
                    foreach (var region in partition.Report.Regions.Where(x => x.Kind == Tube.Domain.CarrierSegmentKind.Line))
                        Check.Near(33 * Math.PI * 100, region.VolumeMm3, 1e-5, "Each 100mm leg retained independently, outer gap6mm");
                    Save("close-legs", partition);
                }
            }));
            cases.Add("Partition.Bend180", () => ScopeChecks.Run(() =>
            {
                using (var tube = CarrierFixtureBuilder.BentTube(100, Math.PI))
                using (var partition = RegionPartitioner.Partition(tube, CarrierChecks.Policy(SolidInspector.Inspect(tube))))
                {
                    AssertPartition(tube, partition, 3);
                    Check.Near(33 * Math.PI * 100 * Math.PI, partition.Report.Regions.Single(x => x.Kind == Tube.Domain.CarrierSegmentKind.Arc).VolumeMm3, 1e-4, "Independent annulus area times CLR times pi");
                    Save("bend180", partition);
                }
            }));
            cases.Add("Partition.MajorBend225", () => ScopeChecks.Run(() =>
            {
                using (var tube = CarrierFixtureBuilder.BentTube(100, 1.25 * Math.PI))
                using (var partition = RegionPartitioner.Partition(tube, CarrierChecks.Policy(SolidInspector.Inspect(tube))))
                {
                    AssertPartition(tube, partition, 3);
                    Check.Near(33 * Math.PI * 100 * 1.25 * Math.PI, partition.Report.Regions.Single(x => x.Kind == Tube.Domain.CarrierSegmentKind.Arc).VolumeMm3, 1e-4, "Full major torus interval, no half-space truncation");
                    Save("bend225", partition);
                }
            }));
            cases.Add("Partition.NonplanarAndSameAxisRegions", () => ScopeChecks.Run(() =>
            {
                foreach (var sameAxis in new[] { false, true })
                using (var tube = sameAxis ? CarrierFixtureBuilder.SameAxisEnds() : CarrierFixtureBuilder.Nonplanar())
                using (var partition = RegionPartitioner.Partition(tube, CarrierChecks.Policy(SolidInspector.Inspect(tube))))
                {
                    AssertPartition(tube, partition, sameAxis ? 9 : 5);
                    Save(sameAxis ? "same-axis" : "nonplanar", partition);
                }
            }));
            cases.Add("Partition.StraightOnlyAndTrimMutationRejected", () => ScopeChecks.Run(() =>
            {
                using (var outerMaker = new BRepPrimAPI_MakeCylinder(17, 200)) using (var boreMaker = new BRepPrimAPI_MakeCylinder(16, 200))
                using (var outer = outerMaker.Shape()) using (var bore = boreMaker.Shape()) using (var cut = new BRepAlgoAPI_Cut(outer, bore))
                using (var tube = cut.Shape()) using (var drilled = ScopeChecks.Drill(tube, new Pnt(-30, 0, 100), new Dir(1, 0, 0), 3))
                using (var partition = RegionPartitioner.Partition(drilled, CarrierChecks.Policy(SolidInspector.Inspect(drilled))))
                {
                    AssertPartition(drilled, partition, 1);
                    var before = NativeText(drilled); var changed = false;
                    using (var faces = new TopExp_Explorer(partition.Regions[0].Shape, TopAbs_ShapeEnum.FACE, TopAbs_ShapeEnum.SHAPE))
                    for (; faces.More() && !changed; faces.Next()) using (var face = faces.Current())
                    {
                        if (Count(face, TopAbs_ShapeEnum.WIRE) < 2) continue;
                        using (var wire = Item(face, TopAbs_ShapeEnum.WIRE, 1)) using (var builder = new BRep_Builder()) { face.Free(true); builder.Remove(face, wire); }
                        changed = true;
                    }
                    Check.True(changed, "Independent drilled fixture supplies a removable trim loop");
                    Program.ExpectCode("PartitionCorrespondenceFailure", () => partition.Verify());
                    Check.Equal(before, NativeText(drilled), "Adversarial output trim mutation cannot alter source");
                }
            }));
            cases.Add("Partition.CutAtInterfaceRejected", () => ScopeChecks.Run(() =>
            {
                using (var tube = CarrierFixtureBuilder.BentTube(100, Math.PI / 2))
                using (var damaged = ScopeChecks.Drill(tube, new Pnt(-30, 0, 0), new Dir(1, 0, 0), 3))
                    Program.ExpectCode("DamagedAnnularInterface", () => { using (RegionPartitioner.Partition(damaged, CarrierChecks.Policy(SolidInspector.Inspect(damaged)))) { } });
            }));
            cases.Add("Partition.LostCutWallRejected", () => ScopeChecks.Run(() =>
            {
                using (var input = ScopeChecks.Import("3dtube_cut.STEP"))
                using (var partition = RegionPartitioner.Partition(input.Shape, CarrierChecks.Policy(input.Facts)))
                {
                    var row = partition.Report.SourceFaces.First(x => x.Payload);
                    RemoveFace(partition.Regions[row.SourceSegmentIndex].Shape, row.OutputFaceIndex);
                    Program.ExpectCode("PartitionCorrespondenceFailure", () => partition.Verify());
                }
            }));
            cases.Add("Partition.CachedPlanarPcurveMutationRejected", () => ScopeChecks.Run(() =>
            {
                using (var input = ScopeChecks.Import("3dtube_ori.STEP"))
                using (var partition = RegionPartitioner.Partition(input.Shape, CarrierChecks.Policy(input.Facts)))
                {
                    var row = partition.Report.SourceFaces.First(x => x.CachedPlanarPcurveOccurrences > 0);
                    var before = NativeText(input.Shape); var changed = false;
                    using (var item = Item(partition.Regions[row.SourceSegmentIndex].Shape, TopAbs_ShapeEnum.FACE, row.OutputFaceIndex))
                    using (var face = item.ToFace())
                    using (var edges = new TopExp_Explorer(face, TopAbs_ShapeEnum.EDGE, TopAbs_ShapeEnum.SHAPE))
                    for (; edges.More() && !changed; edges.Next()) using (var edgeShape = edges.Current()) using (var edge = edgeShape.ToEdge())
                    {
                        double first = 0, last = 0; bool stored = false;
                        using (var curve = BRep_Tool.CurveOnSurface(edge, face, ref first, ref last, ref stored))
                            if (stored && curve is Geom2d_Circle circle) { circle.SetRadius(circle.Radius() + 0.02); changed = true; }
                    }
                    Check.True(changed, "Original sample exercises native generated-to-stored planar circle pcurve");
                    Check.Equal(before, NativeText(input.Shape), "Mutating output's newly cached planar pcurve leaves original source untouched");
                    Program.ExpectCode("PartitionCorrespondenceFailure", () => partition.Verify());
                }
            }));
            cases.Add("Partition.ReversedCapRejected", () => ScopeChecks.Run(() =>
            {
                using (var tube = CarrierFixtureBuilder.BentTube(100, Math.PI / 2))
                using (var partition = RegionPartitioner.Partition(tube, CarrierChecks.Policy(SolidInspector.Inspect(tube))))
                {
                    var sourceIndices = partition.Report.SourceFaces.Where(x => x.SourceSegmentIndex == 0).Select(x => x.OutputFaceIndex).ToHashSet();
                    var capIndex = Enumerable.Range(0, SolidInspector.Inspect(partition.Regions[0].Shape).FaceCount).First(x => !sourceIndices.Contains(x));
                    using (var cap = Item(partition.Regions[0].Shape, TopAbs_ShapeEnum.FACE, capIndex))
                    using (var reverse = cap.Reversed()) using (var shell = Item(partition.Regions[0].Shape, TopAbs_ShapeEnum.SHELL, 0))
                    using (var builder = new BRep_Builder())
                    { shell.Free(true); builder.Remove(shell, cap); builder.Add(shell, reverse); }
                    Program.ExpectCode("PartitionCorrespondenceFailure", () => partition.Verify());
                }
            }));
            cases.Add("Partition.LostCapRejected", () => ScopeChecks.Run(() =>
            {
                using (var tube = CarrierFixtureBuilder.BentTube(100, Math.PI / 2))
                using (var partition = RegionPartitioner.Partition(tube, CarrierChecks.Policy(SolidInspector.Inspect(tube))))
                {
                    var originalIndices = partition.Report.SourceFaces.Where(x => x.SourceSegmentIndex == 0).Select(x => x.OutputFaceIndex).ToHashSet();
                    var capIndex = Enumerable.Range(0, SolidInspector.Inspect(partition.Regions[0].Shape).FaceCount).First(x => !originalIndices.Contains(x));
                    RemoveFace(partition.Regions[0].Shape, capIndex);
                    Program.ExpectCode("PartitionCorrespondenceFailure", () => partition.Verify());
                }
            }));
            cases.Add("Partition.ForeignFaceRejected", () => ScopeChecks.Run(() =>
            {
                using (var tube = CarrierFixtureBuilder.BentTube(100, Math.PI / 2))
                using (var partition = RegionPartitioner.Partition(tube, CarrierChecks.Policy(SolidInspector.Inspect(tube))))
                using (var shell = Item(partition.Regions[0].Shape, TopAbs_ShapeEnum.SHELL, 0))
                using (var foreign = Item(partition.Regions[2].Shape, TopAbs_ShapeEnum.FACE, 0))
                using (var builder = new BRep_Builder())
                {
                    shell.Free(true); // Deliberate adversarial fixture edit; native Add requires a free parent.
                    builder.Add(shell, foreign);
                    Program.ExpectCode("PartitionCorrespondenceFailure", () => partition.Verify());
                }
            }));
        }
    }
}
