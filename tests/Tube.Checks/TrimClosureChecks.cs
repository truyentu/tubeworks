using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Macad.Occt;
using Tube.Cad;
using Tube.Domain;
using Tube.Testing;

namespace Tube.Checks
{
    internal static class TrimClosureChecks
    {
        private static StationedTransform Identity => new StationedTransform(Frame.Initial(Vec3.Zero, Vec3.ZAxis, 0, DatumChecks.Policy), 0);

        internal static void Add(IDictionary<string, Action> cases)
        {
            cases.Add("Validation.TrimClosureExactProducts", () =>
            {
                var one = ExactTrimParameter.From(1); var tiny = ExactTrimParameter.From(double.Epsilon);
                Check.True(((one + tiny) * (one - tiny)).Equals(one - tiny * tiny), "Dyadic products retain bits below the binary64 subnormal range");
                Check.True((ExactTrimParameter.From(-1e200) * ExactTrimParameter.From(1e-200)).CompareTo(ExactTrimParameter.From(0)) < 0, "Scale/sign retained without a floating intermediate");
            });
            cases.Add("Validation.TrimClosureBoundsAndGuards", () => ScopeChecks.Run(() =>
            {
                using var shape = CylindricalTrimChecks.Patch(false, true);
                var report = TrimClosureAudit.Analyze(shape);
                Check.True(report.Complete && report.Connections.Count == 8 && report.MaxConnectorUpperMm < 1e-9,
                    "Every outer and inner occurrence participates in closure audit");
                Check.True(report.MaterialUpperBoundMm == null && report.ReferenceCostUpperBoundMm == null && !report.RepairApplied,
                    "Bounded virtual connectors do not establish a material/reference error bound");
                using var surface = BRep_Tool.Surface(shape); using var trims = new FaceTrims(shape, surface);
                using var first = TopExp.FirstVertex(trims.Loops[0].Edges[0].Edge, false);
                var p = BRep_Tool.Pnt(first); using var builder = new BRep_Builder();
                builder.UpdateVertex(first, new Pnt(p.X, p.Y, p.Z + 0.002), 0.003);
                var moved = TrimClosureAudit.Analyze(shape);
                Check.True(moved.Complete && moved.MaxVertexResidualUpperMm >= 0.002 && moved.MaxVertexResidualUpperMm < 0.002001,
                    "Independent stored vertex residual cannot be hidden by closed UV endpoints");
                using var pointMaker = new BRepBuilderAPI_MakeVertex(new Pnt(1, 2, 3)); using var point = pointMaker.Vertex();
                using var internalVertex = point.Oriented(TopAbs_Orientation.INTERNAL);
                trims.Loops[0].Edges[0].Edge.Free(true); builder.Add(trims.Loops[0].Edges[0].Edge, internalVertex);
                var unsupported = TrimClosureAudit.Analyze(shape);
                Check.True(!unsupported.Complete && unsupported.MaxConnectorUpperMm == null && unsupported.Reason != null,
                    "Incomplete/unexplained vertex coverage fails closed");
                using var a = CylindricalTrimChecks.Patch(false); using var b = CylindricalTrimChecks.Patch(true);
                using var sa = BRep_Tool.Surface(a); using var sb = BRep_Tool.Surface(b);
                using var at = new FaceTrims(a, sa); using var bt = new FaceTrims(b, sb);
                var reportA = TrimClosureAudit.Analyze(a); var reportB = TrimClosureAudit.Analyze(b);
                Check.True(reportA.Complete && reportB.Complete, "Reversed/split traversal is audited independently");
                // The full unwrapped UV connector must remain visible, even if
                // the two endpoint images happen to coincide periodically.
                var length = TrimClosureAudit.ConnectorUpper((Geom_CylindricalSurface)sa,
                    new UvEnclosure(BoundInterval.Exact(0), BoundInterval.Exact(0)),
                    new UvEnclosure(BoundInterval.Exact(2 * Math.PI), BoundInterval.Exact(0)));
                Check.True(length > 100, "No modulo can turn a full chart traversal into zero connector cost");
            }));
            cases.Add("Validation.TrimClosureTopologyGuards", () => ScopeChecks.Run(() =>
            {
                using var builder = new BRep_Builder();
                using (var face = CylindricalTrimChecks.Patch(false))
                {
                    var transform = new Trsf(); transform.SetTranslation(new Vec(1, 2, 3));
                    using var location = new TopLoc_Location(transform); using var locatedShape = face.Located(location); using var located = locatedShape.ToFace();
                    var unavailable = TrimClosureAudit.Analyze(located);
                    Check.True(!unavailable.Complete && unavailable.MaxConnectorUpperMm == null && unavailable.Reason.Contains("identity"), "Nonidentity support placement fails closed");
                    using var wire = BRepTools.OuterWire(face); var children = PartitionTopology.Children(wire);
                    try
                    {
                        using var reversed = children[0].Reversed(); wire.Free(true); builder.Remove(wire, children[0]); builder.Add(wire, reversed);
                        var badTraversal = TrimClosureAudit.Analyze(face);
                        Check.True(!badTraversal.Complete && badTraversal.MaxConnectorUpperMm == null, "Wrong edge orientation cannot produce a partial wire proof");
                    }
                    finally { PartitionTopology.Dispose(children); }
                }
                using (var displaced = CylindricalTrimChecks.Patch(false))
                using (var surface = BRep_Tool.Surface(displaced))
                {
                    surface.Translate(new Vec(0, 0, 0.003));
                    var report = TrimClosureAudit.Analyze(displaced);
                    Check.True(report.Complete && report.MaxVertexResidualUpperMm >= 0.003 && report.MaxVertexResidualUpperMm < 0.003001,
                        "Closed UV traces cannot hide an independently displaced support");
                    Check.True(report.UUnit == "rad" && report.VUnit == "mm", "Cylinder parameter dimensions are explicit");
                }
                using (var unsupportedShape = DatumChecks.BumpFace(0.01))
                using (var unsupported = unsupportedShape.ToFace())
                {
                    var report = TrimClosureAudit.Analyze(unsupported);
                    Check.True(!report.Complete && report.MaxVertexResidualUpperMm == null && report.MaterialUpperBoundMm == null,
                        "Unsupported support cannot invent closure or material bounds");
                }
                using var withHole = CylindricalTrimChecks.Patch(false, true); using var noHole = CylindricalTrimChecks.Patch(false);
                Check.True(TrimClosureAudit.Analyze(withHole).Complete && TrimClosureAudit.Analyze(noHole).Complete,
                    "Each independently closed representation can have a closure audit");
                Check.Equal("Failed", BoundedFaceComparer.Compare(withHole, noHole, Identity).Status, "Closure cannot hide a missing cutout loop");
                using var plane = new Geom_Plane(new Pln(new Pnt(0, 0, 0), new Dir(0, 0, 1)));
                var zero = new UvEnclosure(BoundInterval.Exact(0), BoundInterval.Exact(0));
                var end = new UvEnclosure(BoundInterval.Exact(3), BoundInterval.Exact(4));
                Check.True(TrimClosureAudit.ConnectorUpper(plane, zero, end) >= 5, "Plane connector bound contains the independent 3-4-5 chord");
            }));
            cases.Add("Validation.TrimClosureSeparateFromMaterial", () => ScopeChecks.Run(() =>
            {
                using var a = CylindricalTrimChecks.Patch(false);
                using var b = CylindricalTrimChecks.Patch(false);
                using var surface = BRep_Tool.Surface(b); using var trims = new FaceTrims(b, surface);
                var edge = trims.Loops[0].Edges[0];
                using var line = new Geom2d_Line(new Pnt2d(0, 1e-12), new Dir2d(1, 0));
                using var builder = new BRep_Builder(); builder.UpdateEdge(edge.Edge, line, b, BRep_Tool.Tolerance(edge.Edge));
                using var valid = new BRepCheck_Analyzer(b, true, false, true);
                Check.True(valid.IsValid(), "Tiny UV endpoint discrepancy reproduces toleranced exact-valid face behavior");
                var before = PartitionTopology.Fingerprint(b);
                var result = BoundedFaceComparer.Compare(a, b, Identity);
                File.WriteAllText(Path.Combine(Program.Artifacts, "closure-separate-from-material.json"), JsonSerializer.Serialize(result));
                Check.True(result.Status == "Unverified" && result.Metrics.Single(m => m.Region.EndsWith("/trim", StringComparison.Ordinal)).UpperBoundMm == null,
                    "Closure diagnostics cannot establish unproved material correspondence");
                var closure = result.Metrics.Where(m => m.Kind == "TrimClosure").ToArray();
                Check.True(closure.Length == 4 && closure.All(m => m.UpperBoundMm.HasValue && m.UpperBoundMm < 1e-8),
                    "Unresolved material comparison needs independent source/target closure and endpoint bounds");
                Check.True(closure.Any(m => m.Region.EndsWith("closure-output", StringComparison.Ordinal) && m.UpperBoundMm >= 1e-12),
                    "Continuous connector bound includes the actual UV gap");
                Check.Equal(before, PartitionTopology.Fingerprint(b), "Read-only audit cannot close or repair native geometry");
            }));
        }
    }
}
