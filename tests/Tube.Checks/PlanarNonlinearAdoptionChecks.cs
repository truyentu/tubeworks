using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Macad.Occt;
using Tube.Cad;
using Tube.Testing;

namespace Tube.Checks
{
    internal static class PlanarNonlinearAdoptionChecks
    {
        internal static void Add(IDictionary<string, Action> cases)
        {
            cases.Add("Validation.PlanarNonlinearSuppliedAndJoinedComplete", PlanarNonlinearSuppliedAndJoinedComplete);
            cases.Add("Validation.PlanarNonlinearRejectsExcessResidual", PlanarNonlinearRejectsExcessResidual);
        }

        private static void PlanarNonlinearSuppliedAndJoinedComplete()
        {
            var rawInputs = new (string Name, string FileName)[]
            {
                ("cut-raw", "3dtube_cut.STEP"),
                ("original-raw", "3dtube_ori.STEP")
            };

            int totalFaces = 0;
            int completeFaces = 0;
            int totalPlanar = 0;
            int completePlanar = 0;
            var failures = new List<string>();

            ScopeChecks.Run(() =>
            {
                foreach (var (name, fileName) in rawInputs)
                {
                    string path = Path.Combine(Program.Root, "docs", fileName);
                    using (var imported = StepGateway.Import(path))
                    using (var explorer = new TopExp_Explorer(imported.Shape, TopAbs_ShapeEnum.FACE, TopAbs_ShapeEnum.SHAPE))
                    {
                        int faceIndex = 0;
                        for (; explorer.More(); explorer.Next())
                        {
                            faceIndex++;
                            totalFaces++;
                            using (var face = explorer.Current().ToFace())
                            {
                                var cls = NonlinearMaterialAdoption.ClassifySurface(face);
                                if (cls.Kind == "Plane")
                                    totalPlanar++;

                                string sha256 = FaceHash(face);
                                var report = NonlinearMaterialAdoption.RepairFace(face, sha256, 0.005);
                                if (report.Complete && report.AcceptedRepairUpperMm.HasValue && report.AcceptedRepairUpperMm.Value <= 0.005)
                                {
                                    completeFaces++;
                                    if (cls.Kind == "Plane")
                                        completePlanar++;
                                }
                                else
                                {
                                    string edgeDetails = DescribeFaceEdges(face);
                                    string detail = string.Format(
                                        CultureInfo.InvariantCulture,
                                        "{0} Face {1} ({2}): reason={3} | {4}",
                                        name, faceIndex, cls.Kind, report.Reason ?? "incomplete", edgeDetails);
                                    Console.WriteLine("  [FAIL-RAW] " + detail);
                                    failures.Add(detail);
                                }
                            }
                        }
                    }
                }

                using (var imported = ScopeChecks.Import("3dtube_cut.STEP"))
                {
                    string sourceSha = ComputeFileSha256(imported.SourcePath);
                    var policy = CarrierChecks.Policy(imported.Facts);
                    using (var pieces = TubeUnbender.Unbend(imported.Shape, policy, sourceSha))
                    using (var joined = SolidAssembler.Join(pieces))
                    using (var repaired = RepairedSolidBuilder.Build(joined, policy.MaxWorkingLinearMm))
                    {
                        Check.Equal(43, repaired.FaceReports.Length, "Joined cut solid has 43 exterior faces.");
                        var joinedFaces = PartitionTopology.Items(joined.Shape, TopAbs_ShapeEnum.FACE);
                        try
                        {
                            for (int i = 0; i < repaired.FaceReports.Length; i++)
                            {
                                var r = repaired.FaceReports[i];
                                if (!r.Complete || !r.AcceptedRepairUpperMm.HasValue || r.AcceptedRepairUpperMm.Value > policy.MaxWorkingLinearMm)
                                {
                                    using (var f = joinedFaces[i].ToFace())
                                    {
                                        string detail = string.Format(
                                            CultureInfo.InvariantCulture,
                                            "joined Face {0} ({1}): reason={2} | {3}",
                                            i, r.SurfaceKind, r.Reason ?? "incomplete", DescribeFaceEdges(f));
                                        Console.WriteLine("  [FAIL-JOINED] " + detail);
                                        failures.Add(detail);
                                    }
                                }
                            }
                        }
                        finally
                        {
                            PartitionTopology.Dispose(joinedFaces);
                        }

                        int joinedComplete = repaired.FaceReports.Count(r => r.Complete && r.AcceptedRepairUpperMm.HasValue && r.AcceptedRepairUpperMm.Value <= policy.MaxWorkingLinearMm);
                        Check.Equal(43, joinedComplete, "All 43/43 faces on joined cut solid must be adopted within working tolerance.");
                        Check.Equal(43, repaired.SwappedCount, "RepairedSolidBuilder SwappedCount must be 43/43.");
                    }
                }
            });

            Check.Equal(10, totalPlanar, "Supplied raw STEP inputs contain 10 planar faces.");
            Check.Equal(10, completePlanar, "All 10/10 planar faces in raw STEP inputs must be adopted: " + string.Join(" || ", failures));
            Check.Equal(79, totalFaces, "Supplied raw STEP inputs contain 79 total faces.");
            Check.Equal(79, completeFaces, "All 79/79 faces in raw STEP inputs must be adopted.");
        }

        private static void PlanarNonlinearRejectsExcessResidual()
        {
            ScopeChecks.Run(() =>
            {
                // Construct a planar face with a circular wire whose 3D circle is lifted 0.02 mm off the plane (> 0.005 mm guard)
                var plane = new Geom_Plane(new Ax3(new Pnt(0, 0, 0), new Dir(0, 0, 1), new Dir(1, 0, 0)));
                var circle2d = new Geom2d_Circle(new Ax22d(new Pnt2d(0, 0), new Dir2d(1, 0), new Dir2d(0, 1)), 10.0);
                var offPlaneCircle3d = new Geom_Circle(new Ax2(new Pnt(0, 0, 0.02), new Dir(0, 0, 1), new Dir(1, 0, 0)), 10.0);

                using (var builder = new BRep_Builder())
                using (var v = new TopoDS_Vertex())
                using (var e = new TopoDS_Edge())
                using (var w = new TopoDS_Wire())
                using (var f = new TopoDS_Face())
                {
                    builder.MakeVertex(v, new Pnt(10, 0, 0.02), 0.025);
                    builder.MakeEdge(e, offPlaneCircle3d, 0.025);
                    builder.UpdateEdge(e, circle2d, plane, new TopLoc_Location(), 0.025);
                    builder.Range(e, 0.0, 2.0 * Math.PI, false);
                    using (var vf = v.Oriented(TopAbs_Orientation.FORWARD))
                    using (var vr = v.Oriented(TopAbs_Orientation.REVERSED))
                    {
                        builder.Add(e, vf);
                        builder.Add(e, vr);
                    }
                    builder.MakeWire(w);
                    builder.Add(w, e);
                    w.Closed(true);
                    builder.MakeFace(f, plane, 0.025);
                    builder.Add(f, w);

                    string sha256 = FaceHash(f);
                    var report = NonlinearMaterialAdoption.RepairFace(f, sha256, 0.005);
                    Check.True(!report.Complete, "Planar face with 0.02 mm off-plane circular curve must be rejected under 0.005 mm guard.");
                }
            });
        }

        private static string DescribeFaceEdges(TopoDS_Face face)
        {
            var parts = new List<string>();
            using (var loc = new TopLoc_Location())
            using (var surf = BRep_Tool.Surface(face, loc))
            using (var exp = new TopExp_Explorer(face, TopAbs_ShapeEnum.EDGE, TopAbs_ShapeEnum.SHAPE))
            {
                parts.Add($"locId={loc.IsIdentity()},surf={surf?.GetType().Name}");
                int idx = 0;
                for (; exp.More(); exp.Next())
                {
                    idx++;
                    using (var edge = exp.Current().ToEdge())
                    using (var eloc = new TopLoc_Location())
                    {
                        double f2 = 0, l2 = 0, f3 = 0, l3 = 0;
                        bool stored = false;
                        using (var c2 = BRep_Tool.CurveOnSurface(edge, face, ref f2, ref l2, ref stored))
                        using (var c3 = BRep_Tool.Curve(edge, eloc, ref f3, ref l3))
                        {
                            string c2Name = Unwrap2d(c2);
                            string c3Name = Unwrap3d(c3);
                            parts.Add($"e{idx}:{c2Name}[{f2:G6},{l2:G6},stored={stored}]/{c3Name}[{f3:G6},{l3:G6},eloc={eloc.IsIdentity()}]");
                        }
                    }
                }
            }
            return string.Join("; ", parts);
        }

        private static string Unwrap2d(Geom2d_Curve c)
        {
            if (c == null) return "null";
            if (c is Geom2d_TrimmedCurve tc)
            {
                using var b = tc.BasisCurve();
                return "Trim(" + Unwrap2d(b) + ")";
            }
            if (c is Geom2d_BSplineCurve bs)
                return $"BSpline2d(deg={bs.Degree()},poles={bs.NbPoles()},per={bs.IsPeriodic()},rat={bs.IsRational()})";
            return c.GetType().Name;
        }

        private static string Unwrap3d(Geom_Curve c)
        {
            if (c == null) return "null";
            if (c is Geom_TrimmedCurve tc)
            {
                using var b = tc.BasisCurve();
                return "Trim(" + Unwrap3d(b) + ")";
            }
            if (c is Geom_BSplineCurve bs)
                return $"BSpline3d(deg={bs.Degree()},poles={bs.NbPoles()},per={bs.IsPeriodic()},rat={bs.IsRational()})";
            return c.GetType().Name;
        }

        private static string FaceHash(TopoDS_Face face)
        {
            using (var writer = new StringWriter(CultureInfo.InvariantCulture))
            {
                BRepTools.Write(face, writer);
                return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(writer.ToString()))).ToLowerInvariant();
            }
        }

        private static string ComputeFileSha256(string path)
        {
            using (var stream = File.OpenRead(path))
                return Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
        }
    }
}
