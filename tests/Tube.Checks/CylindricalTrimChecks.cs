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
    internal static class CylindricalTrimChecks
    {
        private static StationedTransform Identity => new StationedTransform(Frame.Initial(Vec3.Zero, Vec3.ZAxis, 0, DatumChecks.Policy), 0);

        // Independently build the same cylindrical patch with different native
        // curve origins, traversal signs and split points. Never copy a face.
        internal static TopoDS_Face Patch(bool rebase, bool hole = false, double displacement = 0, bool wrapped = false)
        {
            using var surface = new Geom_CylindricalSurface(new Ax3(new Pnt(0, 0, displacement), new Dir(0, 0, 1)), 17);
            using var builder = new BRep_Builder(); using var location = new TopLoc_Location();
            TopoDS_Wire Wire(double u0, double u1, double v0, double v1, bool changed)
            {
                using var maker = new BRepBuilderAPI_MakeWire();
                void Edge(bool angular, double constant, double origin, int sign, double first, double last, bool reverse)
                {
                    using var uv = new Geom2d_Line(angular ? new Pnt2d(origin, constant) : new Pnt2d(constant, origin),
                        angular ? new Dir2d(sign, 0) : new Dir2d(0, sign));
                    using Geom_Curve curve = angular
                        ? new Geom_Circle(new Ax2(new Pnt(0, 0, constant + displacement), new Dir(0, 0, sign), new Dir(Math.Cos(origin), Math.Sin(origin), 0)), 17)
                        : new Geom_Line(new Pnt(17 * Math.Cos(constant), 17 * Math.Sin(constant), origin + displacement), new Dir(0, 0, sign));
                    using var restriction = wrapped ? new Geom_TrimmedCurve(curve, first, last) : null;
                    using var uvRestriction = wrapped ? new Geom2d_TrimmedCurve(uv, first, last) : null;
                    using var edgeMaker = new BRepBuilderAPI_MakeEdge(restriction ?? curve, first, last); using var edge = edgeMaker.Edge();
                    builder.UpdateEdge(edge, uvRestriction ?? (Geom2d_Curve)uv, surface, location, 1e-7);
                    using var occurrence = edge.Oriented(reverse ? TopAbs_Orientation.REVERSED : TopAbs_Orientation.FORWARD);
                    using var oriented = occurrence.ToEdge(); maker.Add(oriented);
                }
                if (!changed)
                {
                    Edge(true, v0, 0, 1, u0, u1, false);
                    Edge(false, u1, 0, 1, v0, v1, false);
                    Edge(true, v1, 0, 1, u0, u1, true);
                    Edge(false, u0, 0, 1, v0, v1, true);
                }
                else
                {
                    double mid = (u0 + u1) / 2;
                    Edge(true, v0, u1, -1, u1 - mid, u1 - u0, true);
                    Edge(true, v0, u1, -1, 0, u1 - mid, true);
                    Edge(false, u1, v1, -1, 0, v1 - v0, true);
                    Edge(true, v1, u1, -1, 0, u1 - u0, false);
                    Edge(false, u0, v1, -1, 0, v1 - v0, false);
                }
                return maker.Wire();
            }
            using var outer = Wire(0, 4, 0, 8, rebase);
            using var faceMaker = new BRepBuilderAPI_MakeFace(surface, outer, true);
            if (hole)
            {
                using var inner = Wire(1, 2, 3, 5, false); using var reversed = inner.Reversed(); using var wire = reversed.ToWire();
                faceMaker.Add(wire);
            }
            return faceMaker.Face();
        }

        internal static void Add(IDictionary<string, Action> cases)
        {
            cases.Add("Validation.CylinderExactParameterArithmetic", () =>
            {
                var tiny = ExactTrimParameter.From(double.Epsilon);
                var one = ExactTrimParameter.From(1);
                var exact = one + tiny;
                Check.True(exact.CompareTo(one) > 0 && !exact.Equals(one), "A discarded binary64 low bit must still affect exact coverage");
                Check.True((exact - one).Equals(tiny), "Large/small endpoint subtraction is exact");
                foreach (var value in new[] { exact, -exact, tiny, -tiny, ExactTrimParameter.From(1e300) + tiny })
                {
                    var interval = value.Enclose();
                    Check.True(ExactTrimParameter.From(interval.Lo).CompareTo(value) <= 0 && ExactTrimParameter.From(interval.Hi).CompareTo(value) >= 0,
                        "Outward conversion encloses the exact dyadic endpoint, including subnormals and extreme scales");
                }
            });
            cases.Add("Validation.CylinderAffineRestrictions", () => ScopeChecks.Run(() =>
            {
                foreach (bool hole in new[] { false, true })
                foreach (bool wrapped in new[] { false, true })
                {
                    using var a = Patch(false, hole); using var b = Patch(true, hole, wrapped: wrapped);
                    using var av = new BRepCheck_Analyzer(a, true, false, true); using var bv = new BRepCheck_Analyzer(b, true, false, true);
                    Check.True(av.IsValid() && bv.IsValid(), "Independent cylindrical fixtures, including the inner loop, must be exact-valid");
                    var report = BoundedFaceComparer.Compare(a, b, Identity);
                    File.WriteAllText(Path.Combine(Program.Artifacts, "cylinder-affine-" + hole + "-wrapped-" + wrapped + ".json"), JsonSerializer.Serialize(report));
                    Check.Equal("Verified", report.Status, "Exact coordinate coverage must support rebased, reversed and split cylindrical pcurves");
                    Check.True(report.UpperBoundMm < 1e-9, "Mapped circles/lines retain a tight full boundary bound");
                    var frame = new Frame(new Vec3(3, 5, 7), Vec3.YAxis, Vec3.ZAxis, Vec3.XAxis, DatumChecks.Policy);
                    var pose = new StationedTransform(frame, 11);
                    using var transformed = new BRepBuilderAPI_Transform(b, RigidMatrix.Forward(pose), true, false);
                    using var shape = transformed.Shape(); using var target = shape.ToFace();
                    var rotated = BoundedFaceComparer.Compare(a, target, pose);
                    Check.True(rotated.Status == "Verified" && rotated.UpperBoundMm < 1e-9, "Mapped3Dline/circle and vertex bounds honor rotation, source origin and developed station");
                }
            }));
            cases.Add("Validation.CylinderAffineGuards", () => ScopeChecks.Run(() =>
            {
                void Reject(Action<FaceTrims> change, string message)
                {
                    using var a = Patch(false); using var b = Patch(true);
                    using var sa = BRep_Tool.Surface(a); using var sb = BRep_Tool.Surface(b);
                    using var at = new FaceTrims(a, sa); using var bt = new FaceTrims(b, sb);
                    change(bt); bool unavailable = false;
                    try { AffineTrimCorrespondence.Match(at, bt); } catch (BoundUnavailable) { unavailable = true; }
                    Check.True(unavailable, message);
                }
                Reject(t => t.Loops[0].Edges[1].Last = Math.BitDecrement(2), "One-ULP uncovered coordinate interval rejects");
                Reject(t => t.Loops[0].Edges[1].Last = Math.BitIncrement(2), "One-ULP duplicate coordinate coverage rejects");
                Reject(t => t.Loops[0].Edges[0].Edge.Reverse(), "Effective traversal direction must agree after parameter reversal");
                Reject(t => t.Loops[0].Orientation = TopAbs_Orientation.REVERSED, "Changed loop orientation rejects");
                Reject(t => t.Loops[0].Outer = false, "Changed outer-wire role rejects");
                Reject(t => t.Loops[0].Edges[0].ProjectionAudited = false, "Unaudited projections cannot establish material correspondence");
                Reject(t => t.Loops[0].Edges[0].Curve.Translate(new Vec2d(0, 0.001)), "A shifted coordinate-line support rejects");
                Reject(t => t.Loops[0].Edges[2].Curve.Translate(new Vec2d(2 * Math.PI, 0)), "Seam coordinates must not be reduced modulo a rounded2pi");
                Reject(t =>
                {
                    var edge = t.Loops[0].Edges[0];
                    var wrapper = new Geom2d_TrimmedCurve(edge.Curve, 2, 3);
                    edge.Curve.Dispose(); edge.Curve = wrapper;
                }, "Trimmed wrappers must contain the entire represented edge range");
                using var withHole = Patch(false, true); using var noHole = Patch(true);
                Check.Equal("Failed", BoundedFaceComparer.Compare(withHole, noHole, Identity).Status, "Dropping an unchanged inner loop cannot preserve a cutout");
            }));
            cases.Add("Validation.CylinderAffineBoundaryBounds", () => ScopeChecks.Run(() =>
            {
                using var a = Patch(false); using var b = Patch(true);
                var vertices = PartitionTopology.Items(b, TopAbs_ShapeEnum.VERTEX);
                try
                {
                    using var builder = new BRep_Builder(); int moved = 0;
                    foreach (var item in vertices)
                    {
                        using var vertex = item.ToVertex(); var p = BRep_Tool.Pnt(vertex);
                        if (Math.Abs(p.X - 17 * Math.Cos(2)) < 1e-9 && Math.Abs(p.Z) < 1e-9)
                        { builder.UpdateVertex(vertex, new Pnt(p.X, p.Y, 0.002), 0.003); moved++; }
                    }
                    Check.True(moved > 0, "Displace the new split vertex, not an original whole-edge endpoint");
                    var report = BoundedFaceComparer.Compare(a, b, Identity);
                    Check.Equal("Verified", report.Status, "Small split-vertex displacement has an independent finite bound");
                    Check.True(report.UpperBoundMm >= 0.002 && report.UpperBoundMm < 0.002001, "Every split vertex participates in the3Dupper");
                }
                finally { PartitionTopology.Dispose(vertices); }
                using var shifted = Patch(true, false, 0.06);
                var shift = BoundedFaceComparer.Compare(a, shifted, Identity);
                Check.True(shift.Status != "Verified" && shift.UpperBoundMm >= 0.06, "Exact UV correspondence cannot hide an independently translated3Dface");
                using var c = Patch(true); using var sa = BRep_Tool.Surface(a); using var sc = BRep_Tool.Surface(c);
                using var at = new FaceTrims(a, sa); using var ct = new FaceTrims(c, sc);
                var spans = AffineTrimCorrespondence.Match(at, ct);
                double first = 0, last = 0;
                using var curve = BRep_Tool.Curve(ct.Loops[0].Edges[0].Edge, ref first, ref last);
                curve.Translate(new Vec(0, 0, 0.06));
                Check.True(AffineTrimBounds.Upper(spans, new BoundPose(Identity)) >= 0.06, "Direct curve bound must independently detect changed3Dgeometry despite exact UV traces");
                using var interiorMaker = new BRepBuilderAPI_MakeVertex(new Pnt(0, 0, 1)); using var interior = interiorMaker.Vertex();
                using var occurrence = interior.Oriented(TopAbs_Orientation.INTERNAL); using var builder2 = new BRep_Builder();
                ct.Loops[0].Edges[0].Edge.Free(true); builder2.Add(ct.Loops[0].Edges[0].Edge, occurrence);
                bool rejected = false;
                try { AffineTrimBounds.Upper(spans, new BoundPose(Identity)); } catch (BoundUnavailable) { rejected = true; }
                Check.True(rejected, "Unexplained internal stored vertices cannot be omitted");
                using var rangeFace = Patch(true); using var sr = BRep_Tool.Surface(rangeFace); using var rt = new FaceTrims(rangeFace, sr);
                var rangeSpans = AffineTrimCorrespondence.Match(at, rt);
                var rangeEdge = rt.Loops[0].Edges[0];
                builder2.Range(rangeEdge.Edge, rangeEdge.First + 0.001, rangeEdge.Last, true);
                rejected = false;
                try { AffineTrimBounds.Upper(rangeSpans, new BoundPose(Identity)); } catch (BoundUnavailable) { rejected = true; }
                Check.True(rejected, "Native3Dand pcurve ranges must agree before applying an affine map");
            }));
        }

        internal static void CheckSupplied(GeometryVerification result, string name)
        {
            Check.Equal("p11-representation-10", result.MethodVersion, "Changed comparator mathematics has an explicit version");
            var trims = result.Metrics.Where(m => m.Kind == "Correspondence" && m.Region.EndsWith("/trim", StringComparison.Ordinal)).ToArray();
            var unresolved = trims.Where(m => m.Status != "Verified").ToArray();
            Check.True(unresolved.Length > 0 && unresolved.All(m => m.UpperBoundMm == null && m.Reason.Contains("Affine restriction fallback:")),
                "Real nonidentical material domains stay unresolved with an explicit affine rejection reason");
            int prior = name.Contains("cut") ? 54 : 14;
            Check.True(trims.Count(m => m.Status == "Verified") >= prior, "Existing exact correspondence cannot regress");
            File.WriteAllText(Path.Combine(Program.Artifacts, name + ".cylinder-rejections.json"), JsonSerializer.Serialize(new
            {
                result.MethodVersion, total = trims.Length, verified = trims.Count(m => m.Status == "Verified"), unresolved
            }));
        }
    }
}
