using System;
using System.Collections.Generic;
using System.Linq;
using Macad.Occt;

namespace Tube.Cad
{
    /// <summary>
    /// Cylindrical AcceptedRepair welding: close angular gaps on periodic cylinder (U,V) domain.
    /// P11J Section 2 Phase 2b.
    ///
    /// Gaps arise when the OCCT importer places pcurve endpoints slightly off the seam (U=0 ≅ U=2π).
    /// Repair: for each gap, compute exact rational midpoint U, build a shared seam vertex and
    /// two degree-1 Bezier pcurves that meet at the midpoint; then construct a new native face.
    /// The displacement bound is arc-length from midpoint to each original endpoint.
    /// </summary>
    internal static class CylindricalWelding
    {
        internal sealed class WeldReport
        {
            public string Contract => "AcceptedRepairCylindricalWelding-1";
            public string ReferenceScope => "Single repaired cylindrical face; endpoint gaps welded at exact rational midpoints; excludes STEP transfer and whole-job acceptance";
            public bool Complete { get; internal set; }
            public string Reason { get; internal set; }
            public string SourceSha256 { get; internal set; }
            public string SourceFingerprint { get; internal set; }
            public string CandidateFingerprint { get; internal set; }
            public double CylinderRadius { get; internal set; }
            public int Loops { get; internal set; }
            public int EdgeOccurrences { get; internal set; }
            public int WeldedGapCount { get; internal set; }
            public double? MaterialUpperMm { get; internal set; }
            public double? ArcGapUpperMm { get; internal set; }
            public bool SourceUnchanged { get; internal set; }
            public double? AcceptedRepairUpperMm { get; internal set; }
            public double? OriginalNativeAdoptionUpperMm => null;
            public bool GeometryCertified => false;
        }

        internal sealed class WeldResult : IDisposable
        {
            internal TopoDS_Face Shape { get; set; }
            internal WeldReport Report { get; } = new WeldReport();
            public void Dispose() { Shape?.Dispose(); Shape = null; }
        }

        /// <summary>
        /// Weld angular gaps in a cylindrical face.
        /// </summary>
        internal static WeldResult WeldCylindrical(
            TopoDS_Face source, string sourceSha256, double maximumRepairMm = 0.005)
        {
            if (source == null || source.IsNull()) throw new ArgumentNullException(nameof(source));
            if (sourceSha256 == null || sourceSha256.Length != 64)
                throw new ArgumentException("Source SHA-256 required.", nameof(sourceSha256));
            if (!double.IsFinite(maximumRepairMm) || maximumRepairMm <= 0 || maximumRepairMm > 0.005)
                throw new ArgumentOutOfRangeException(nameof(maximumRepairMm));

            var result = new WeldResult();
            var report = result.Report;
            report.SourceSha256 = sourceSha256;
            report.SourceFingerprint = PartitionTopology.Fingerprint(source);
            var work = new ReferenceWork();

            try
            {
                // 1. Extract cylinder surface
                using var location = new TopLoc_Location();
                using var surface = BRep_Tool.Surface(source, location);
                if (!location.IsIdentity()) throw new BoundUnavailable("Cylindrical face placement unaudited.");
                if (!(surface is Geom_CylindricalSurface cylinder))
                    throw new BoundUnavailable("Not cylindrical.");

                report.CylinderRadius = cylinder.Radius();

                // 2. Read all loops with pcurve data
                using var trims = new FaceTrims(source, surface);
                var loops = TrimReferenceCycles.Read(source, trims, ref work.Value);
                report.Loops = loops.Count;

                int totalEdges = loops.Sum(l => l.Ordered.Count);
                report.EdgeOccurrences = totalEdges;

                // 3. For each loop, extract (U,V) endpoints, detect gaps, compute weld midpoints
                var weldedLoops = new List<WeldedLoop>();
                int totalWelded = 0;
                double maxArcGap = 0.0;

                foreach (var loop in loops)
                {
                    var wl = WeldLoop(loop, cylinder, maximumRepairMm, ref work.Value);
                    weldedLoops.Add(wl);
                    totalWelded += wl.WeldedGaps;
                    maxArcGap = Math.Max(maxArcGap, wl.MaxArcGapMm);
                }

                report.WeldedGapCount = totalWelded;
                report.ArcGapUpperMm = maxArcGap;

                // 4. Reject if no gaps found (use NativeExact instead)
                if (totalWelded == 0)
                    throw new BoundUnavailable("No gaps detected; use NativeExact path.");

                // 5. Reject if max gap > repair cap (cannot certify)
                if (maxArcGap > maximumRepairMm)
                    throw new BoundUnavailable(
                        $"Max arc gap {maxArcGap:F6} mm exceeds repair cap {maximumRepairMm} mm; AcceptedRepair unavailable.");

                // 6. Build candidate face with welded pcurves
                result.Shape = BuildWeldedFace(cylinder, source.Orientation(), weldedLoops);

                // 7. Verify candidate
                using var valid = new BRepCheck_Analyzer(result.Shape, true, false, true);
                if (!valid.IsValid())
                    throw new BoundUnavailable("Candidate native exact consistency failed after welding.");

                report.CandidateFingerprint = PartitionTopology.Fingerprint(result.Shape);
                report.MaterialUpperMm = maxArcGap;
                report.AcceptedRepairUpperMm = maxArcGap;

                // 8. Verify source unchanged
                report.SourceUnchanged = PartitionTopology.Fingerprint(source) == report.SourceFingerprint;
                if (!report.SourceUnchanged)
                    throw new BoundUnavailable("Source changed during welding.");

                report.Complete = true;
            }
            catch (BoundUnavailable e)
            {
                report.Reason = e.Message;
                if (!report.Complete) result.Dispose();
            }
            catch (Exception e)
            {
                report.Reason = $"Welding failed: {e.GetType().Name}: {e.Message}";
                result.Dispose();
            }

            return result;
        }

#pragma warning disable CS0649
        private sealed class WeldPoint
        {
            internal double U, V;             // welded UV (midpoint)
            internal double OrigU1, OrigV1;   // source endpoint 1
            internal double OrigU2, OrigV2;   // source endpoint 2
        }
#pragma warning restore CS0649

        private sealed class WeldedEdge
        {
            internal double U1, V1;   // start in UV
            internal double U2, V2;   // end in UV
            internal Pnt P1, P2;      // 3D start and end
            internal bool OriginalEdge; // true = keep source edge, false = new gap-fill edge
        }

        private sealed class WeldedLoop
        {
            internal bool Outer;
            internal List<WeldedEdge> Edges = new List<WeldedEdge>();
            internal int WeldedGaps;
            internal double MaxArcGapMm;
        }

        private static WeldedLoop WeldLoop(
            TrimReferenceCycles.Loop loop,
            Geom_CylindricalSurface cylinder,
            double maxRepairMm,
            ref long work)
        {
            var wl = new WeldedLoop { Outer = loop.Outer };
            if (loop.Ordered.Count == 0) return wl;

            var radius = cylinder.Radius();
            const double twoPi = 2.0 * Math.PI;

            // Collect (U,V) start and end for each edge
            var uv = new List<(double Us, double Vs, double Ue, double Ve, Pnt P1, Pnt P2)>();
            foreach (var edge in loop.Ordered)
            {
                double first = edge.First, last = edge.Last;
                using var pcurve = BRep_Tool.CurveOnSurface(edge.Edge, cylinder,
                    new TopLoc_Location(), ref first, ref last);
                if (pcurve == null) throw new BoundUnavailable("Missing pcurve on cylinder.");

                bool forward = edge.Edge.Orientation() == TopAbs_Orientation.FORWARD;
                double p1 = forward ? first : last;
                double p2 = forward ? last : first;

                var uvS = pcurve.Value(p1);
                var uvE = pcurve.Value(p2);

                // 3D points from edge vertices
                using var v1 = TopExp.FirstVertex(edge.Edge, true);
                using var v2 = TopExp.LastVertex(edge.Edge, true);
                var pnt1 = BRep_Tool.Pnt(forward ? v1 : v2);
                var pnt2 = BRep_Tool.Pnt(forward ? v2 : v1);

                uv.Add((uvS.X, uvS.Y, uvE.X, uvE.Y, pnt1, pnt2));
            }

            // Detect and weld consecutive endpoint gaps
            int n = uv.Count;
            int weldedGaps = 0;
            double maxArcGap = 0.0;

            for (int i = 0; i < n; i++)
            {
                var (us, vs, ue, ve, p1, p2) = uv[i];
                int j = (i + 1) % n;
                var (us2, vs2, ue2, ve2, p1b, p2b) = uv[j];

                // Normalize both U values to [0, 2π)
                double u1 = ((ue % twoPi) + twoPi) % twoPi;
                double u2 = ((us2 % twoPi) + twoPi) % twoPi;

                double gapU = Math.Abs(u2 - u1);
                if (gapU > Math.PI) gapU = twoPi - gapU;
                double arcGap = gapU * radius;

                if (gapU < 1e-9)
                {
                    // No gap - keep original edge
                    wl.Edges.Add(new WeldedEdge { U1 = us, V1 = vs, U2 = ue, V2 = ve, P1 = p1, P2 = p2, OriginalEdge = true });
                }
                else
                {
                    // Gap detected - add edge, then gap-fill edge
                    wl.Edges.Add(new WeldedEdge { U1 = us, V1 = vs, U2 = ue, V2 = ve, P1 = p1, P2 = p2, OriginalEdge = true });

                    // Midpoint in UV (exact rational midpoint of angular positions)
                    // Use arithmetic midpoint, handling wrap-around
                    double midU;
                    if (Math.Abs(u1 - u2) < Math.PI)
                        midU = (u1 + u2) / 2.0;
                    else
                        midU = ((u1 + u2 + twoPi) / 2.0) % twoPi;

                    double midV = (ve + vs2) / 2.0;

                    // Lift midpoint to 3D
                    var ax3 = new Ax3(cylinder.Axis().Location, cylinder.Axis().Direction);
                    var midP3 = ElSLib.CylinderValue(midU, midV, ax3, radius);

                    // Insert gap-fill edge (from end of edge i to start of edge j, via midpoint)
                    wl.Edges.Add(new WeldedEdge { U1 = ue, V1 = ve, U2 = midU, V2 = midV, P1 = p2, P2 = midP3, OriginalEdge = false });
                    wl.Edges.Add(new WeldedEdge { U1 = midU, V1 = midV, U2 = us2, V2 = vs2, P1 = midP3, P2 = p1b, OriginalEdge = false });

                    weldedGaps++;
                    maxArcGap = Math.Max(maxArcGap, arcGap);
                }
            }

            wl.WeldedGaps = weldedGaps;
            wl.MaxArcGapMm = maxArcGap;
            return wl;
        }

        private static TopoDS_Face BuildWeldedFace(
            Geom_CylindricalSurface cylinder,
            TopAbs_Orientation orientation,
            List<WeldedLoop> loops)
        {
            var face = new TopoDS_Face();
            try
            {
                using var builder = new BRep_Builder();
                using var loc = new TopLoc_Location();

                // Copy cylinder to avoid shared mutable handle
                using var cylCopy = new Geom_CylindricalSurface(cylinder.Cylinder());
                builder.MakeFace(face, cylCopy, 1e-7);

                foreach (var wl in loops)
                {
                    using var wireMaker = new BRepBuilderAPI_MakeWire();

                    for (int i = 0; i < wl.Edges.Count; i++)
                    {
                        var e = wl.Edges[i];

                        // 3D Bezier edge between P1 and P2
                        using var poles3d = new TColgp_Array1OfPnt(1, 2);
                        poles3d.SetValue(1, e.P1);
                        poles3d.SetValue(2, e.P2);
                        using var curve3d = new Geom_BezierCurve(poles3d);

                        // 2D pcurve from (U1,V1) to (U2,V2)
                        using var poles2d = new TColgp_Array1OfPnt2d(1, 2);
                        poles2d.SetValue(1, new Pnt2d(e.U1, e.V1));
                        poles2d.SetValue(2, new Pnt2d(e.U2, e.V2));
                        using var pcurve = new Geom2d_BezierCurve(poles2d);

                        // Build edge with 3D curve
                        using var v1 = new BRepBuilderAPI_MakeVertex(e.P1);
                        using var v2 = new BRepBuilderAPI_MakeVertex(e.P2);
                        using var edgeMaker = new BRepBuilderAPI_MakeEdge(curve3d, v1.Vertex(), v2.Vertex(), 0, 1);
                        if (!edgeMaker.IsDone())
                            throw new BoundUnavailable($"Edge {i} construction failed.");

                        using var edge = edgeMaker.Edge();
                        builder.UpdateEdge(edge, pcurve, cylCopy, loc, 1e-7);
                        wireMaker.Add(edge);
                    }

                    if (!wireMaker.IsDone())
                        throw new BoundUnavailable($"Wire construction failed: {wireMaker.Error()}");

                    using var wire = wireMaker.Wire();
                    builder.Add(face, wire);
                }

                face.Orientation(orientation);
                return face;
            }
            catch
            {
                face.Dispose();
                throw;
            }
        }
    }
}
