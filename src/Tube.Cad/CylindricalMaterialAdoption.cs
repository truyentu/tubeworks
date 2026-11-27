using System;
using System.Collections.Generic;
using System.Linq;
using Macad.Occt;

namespace Tube.Cad
{
    /// <summary>
    /// Cylindrical native face repair: weld angular gaps on periodic (U,V) domain,
    /// construct an independently owned candidate face, and bound material change.
    /// P11J Section 2 implementation slice.
    /// </summary>
    internal static class CylindricalMaterialAdoption
    {
        internal sealed class CylindricalFaceReport
        {
            public string Contract => "AcceptedRepairCylindricalClosure-1";
            public string ReferenceScope => "Single repaired cylindrical face against explicit accepted source reference; excludes raw native adoption, STEP transfer and whole-job acceptance";
            public bool Complete { get; internal set; }
            public string Reason { get; internal set; }
            public string SourceSha256 { get; internal set; }
            public string SourceFingerprint { get; internal set; }
            public string CandidateFingerprint { get; internal set; }
            public double CylinderRadius { get; internal set; }
            public bool UPeriodic { get; internal set; }
            public int Loops { get; internal set; }
            public int EdgeOccurrences { get; internal set; }
            public int WeldedGaps { get; internal set; }
            public double? MaterialUpperMm { get; internal set; }
            public double? CurveUpperMm { get; internal set; }
            public double? VertexUpperMm { get; internal set; }
            public bool SourceUnchanged { get; internal set; }
            public double? AcceptedRepairUpperMm { get; internal set; }
            public double? OriginalNativeAdoptionUpperMm => null;
            public bool GeometryCertified => false;
        }

        internal sealed class CylindricalFaceResult : IDisposable
        {
            internal TopoDS_Face Shape { get; set; }
            internal CylindricalFaceReport Report { get; } = new CylindricalFaceReport();
            public void Dispose() { Shape?.Dispose(); Shape = null; }
        }

        /// <summary>
        /// Attempt bounded repair of a cylindrical face with angular gap.
        /// Phase 1: extract radius, detect seam crossings with proper wrap detection.
        /// Phase 2 (next slice): weld gaps, build candidate, verify bounds.
        /// </summary>
        internal static CylindricalFaceResult RepairCylindrical(
            TopoDS_Face source, string sourceSha256, double maximumRepairMm = 0.005)
        {
            if (source == null || source.IsNull()) throw new ArgumentNullException(nameof(source));
            if (sourceSha256 == null || sourceSha256.Length != 64)
                throw new ArgumentException("Actual source SHA-256 required.", nameof(sourceSha256));
            if (!double.IsFinite(maximumRepairMm) || maximumRepairMm <= 0 || maximumRepairMm > 0.005)
                throw new ArgumentOutOfRangeException(nameof(maximumRepairMm));

            var result = new CylindricalFaceResult();
            var report = result.Report;
            var work = new ReferenceWork();
            report.SourceSha256 = sourceSha256;
            report.SourceFingerprint = PartitionTopology.Fingerprint(source);

            try
            {
                // 1. Extract cylindrical surface
                using var location = new TopLoc_Location();
                using var surface = BRep_Tool.Surface(source, location);
                if (!location.IsIdentity()) throw new BoundUnavailable("Cylindrical face placement unaudited.");
                if (!(surface is Geom_CylindricalSurface cylinder))
                    throw new BoundUnavailable("Face is not cylindrical.");

                report.CylinderRadius = cylinder.Radius();
                report.UPeriodic = true;

                // 2. Read trim cycles
                using var trims = new FaceTrims(source, surface);
                var loops = TrimReferenceCycles.Read(source, trims, ref work.Value);

                // 3. Analyze each loop: detect actual seam crossings
                int totalEdges = 0;
                int seamCrossings = 0;
                double maxSeamArcGap = 0.0;

                foreach (var loop in loops)
                {
                    totalEdges += loop.Ordered.Count;

                    // Extract (U,V) of all edge endpoints in order
                    var uvPoints = new List<(double U, double V)>();
                    foreach (var edge in loop.Ordered)
                    {
                        double first = edge.First, last = edge.Last;
                        using var pcurve = BRep_Tool.CurveOnSurface(edge.Edge, cylinder, new TopLoc_Location(), ref first, ref last);
                        if (pcurve == null) continue;

                        bool forward = edge.Edge.Orientation() == TopAbs_Orientation.FORWARD;
                        double p1 = forward ? first : last;
                        double p2 = forward ? last : first;

                        var uv1 = pcurve.Value(p1);
                        var uv2 = pcurve.Value(p2);
                        uvPoints.Add((uv1.X, uv1.Y));
                    }

                    if (uvPoints.Count < 3) continue;

                    // Check for seam crossings: look for large U jumps between consecutive points
                    for (int i = 0; i < uvPoints.Count; i++)
                    {
                        int j = (i + 1) % uvPoints.Count;
                        double u1 = uvPoints[i].U;
                        double u2 = uvPoints[j].U;

                        // Normalize U to [0, 2π)
                        u1 = ((u1 % (2 * Math.PI)) + 2 * Math.PI) % (2 * Math.PI);
                        u2 = ((u2 % (2 * Math.PI)) + 2 * Math.PI) % (2 * Math.PI);

                        double gap = Math.Abs(u2 - u1);
                        // Handle wrap-around: if gap > π, actual gap is 2π - gap
                        if (gap > Math.PI) gap = 2 * Math.PI - gap;

                        // A real seam crossing shows up as points near U=0 and U=2π
                        bool nearSeam1 = u1 < 0.01 || u1 > (2 * Math.PI - 0.01);
                        bool nearSeam2 = u2 < 0.01 || u2 > (2 * Math.PI - 0.01);
                        bool bothSeam = nearSeam1 && nearSeam2;
                        bool oppositeSides = (u1 < Math.PI && u2 > Math.PI) || (u1 > Math.PI && u2 < Math.PI);

                        // Seam crossing: points on opposite sides of U=π with large gap
                        if (oppositeSides && gap > 0.1)
                        {
                            seamCrossings++;
                            maxSeamArcGap = Math.Max(maxSeamArcGap, gap * report.CylinderRadius);
                        }
                    }
                }

                report.Loops = loops.Count;
                report.EdgeOccurrences = totalEdges;
                report.WeldedGaps = seamCrossings;

                // 4. Return with analysis
                if (seamCrossings == 0)
                {
                    // No gaps - this face might be directly adoptable (NativeExact route)
                    throw new BoundUnavailable(
                        $"Cylindrical face analyzed: R={report.CylinderRadius:F4}mm, {loops.Count} loops, {totalEdges} edges, " +
                        $"0 seam crossings. May be NativeExact candidate; AcceptedRepair pending.");
                }
                else
                {
                    throw new BoundUnavailable(
                        $"Cylindrical analysis: R={report.CylinderRadius:F4}mm, {loops.Count} loops, {totalEdges} edges, " +
                        $"{seamCrossings} seam crossings, max arc gap={maxSeamArcGap:F6} mm. Welding Phase 2 pending.");
                }
            }
            catch (BoundUnavailable ex)
            {
                report.Reason = ex.Message;
                report.Complete = false;
            }
            catch (Exception ex)
            {
                report.Reason = $"Cylindrical repair failed: {ex.Message}";
                report.Complete = false;
            }

            return result;
        }

        /// <summary>
        /// Extract (U,V) coordinates from a trim edge on cylindrical surface.
        /// </summary>
        internal static (double U, double V) ExtractUV(
            TopoDS_Edge edge, Geom_CylindricalSurface cylinder, double first, double last)
        {
            // Get pcurve on surface
            using var location = new TopLoc_Location();
            using var pcurve = BRep_Tool.CurveOnSurface(edge, cylinder, location, ref first, ref last);
            if (pcurve == null) throw new BoundUnavailable("Missing pcurve on cylindrical surface.");

            // Evaluate at midpoint
            double midParam = (first + last) / 2.0;
            var uv = pcurve.Value(midParam);
            return (uv.X, uv.Y);
        }

        /// <summary>
        /// Compute angular gap between two U coordinates (handles periodic wrap).
        /// </summary>
        internal static double AngularGap(double u1, double u2)
        {
            double gap = Math.Abs(u2 - u1);
            // Handle periodic wrap (2π period)
            if (gap > Math.PI) gap = 2 * Math.PI - gap;
            return gap;
        }

        /// <summary>
        /// Weld two angular positions by computing rational midpoint.
        /// </summary>
        internal static (ExactRational U, ExactRational V) WeldMidpoint(
            ExactRational u1, ExactRational v1, ExactRational u2, ExactRational v2)
        {
            // Exact rational midpoint
            var uMid = (u1 + u2) * ExactRational.From(0.5);
            var vMid = (v1 + v2) * ExactRational.From(0.5);
            return (uMid, vMid);
        }
    }
}
