using System;
using System.Collections.Generic;
using System.Linq;
using Macad.Occt;

namespace Tube.Cad
{
    /// <summary>
    /// Inventory of nonlinear faces for bounded repair eligibility analysis.
    /// Classifies faces by surface type and periodic properties.
    /// </summary>
    internal sealed class NonlinearFaceInfo
    {
        internal int FaceIndex { get; set; }
        internal GeomAbs_SurfaceType SurfaceType { get; set; }
        internal string SurfaceKind { get; set; }
        internal bool UPeriodic { get; set; }
        internal bool VPeriodic { get; set; }
        internal double? CylinderRadius { get; set; }
        internal double? TorusMajorRadius { get; set; }
        internal double? TorusMinorRadius { get; set; }
        internal int? BSplineDegreeU { get; set; }
        internal int? BSplineDegreeV { get; set; }
        internal string Reason { get; set; } // Why it's not repayable, if applicable
    }

    internal sealed class NonlinearInventoryReport
    {
        public int TotalFaces { get; set; }
        public int PlanarFaces { get; set; }
        public int CylinderFaces { get; set; }
        public int TorusFaces { get; set; }
        public int BSplineFaces { get; set; }
        public int OtherFaces { get; set; }
        public List<NonlinearFaceInfo> Details { get; } = new List<NonlinearFaceInfo>();
        public int CylindersWithGapRisk { get; set; }
        public int ToriWithGapRisk { get; set; }
        public int SplinesWithGapRisk { get; set; }
        public string Reason { get; set; }
    }

    /// <summary>
    /// Analyze supplied STEP inputs for nonlinear repair opportunities.
    /// </summary>
    internal static class NonlinearRepairInventory
    {
        /// <summary>
        /// Classify all faces in a solid by surface type and periodicity.
        /// </summary>
        internal static NonlinearInventoryReport Analyze(TopoDS_Shape shape)
        {
            var report = new NonlinearInventoryReport();
            if (shape == null || shape.IsNull()) return report;

            try
            {
                using (var explorer = new TopExp_Explorer(shape, TopAbs_ShapeEnum.FACE, TopAbs_ShapeEnum.SHAPE))
                {
                    for (; explorer.More(); explorer.Next())
                    {
                        using (var item = explorer.Current())
                        using (var face = item.ToFace())
                        {
                            AnalyzeFace(face, report);
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                report.Reason = $"Inventory failed: {ex.Message}";
            }

            report.TotalFaces = report.PlanarFaces + report.CylinderFaces + report.TorusFaces
                + report.BSplineFaces + report.OtherFaces;
            return report;
        }

        private static void AnalyzeFace(TopoDS_Face face, NonlinearInventoryReport report)
        {
            if (face.IsNull()) return;

            var info = new NonlinearFaceInfo
            {
                FaceIndex = report.Details.Count
            };

            try
            {
                using (var surface = new BRepAdaptor_Surface(face, true))
                {
                    var type = surface.GetSurfaceType();
                    info.SurfaceType = type;
                    info.UPeriodic = surface.IsUPeriodic();
                    info.VPeriodic = surface.IsVPeriodic();

                    switch (type)
                    {
                        case GeomAbs_SurfaceType.Plane:
                            info.SurfaceKind = "Plane";
                            report.PlanarFaces++;
                            break;

                        case GeomAbs_SurfaceType.Cylinder:
                            info.SurfaceKind = "Cylinder";
                            report.CylinderFaces++;
                            ClassifyCylinder(surface, info, report);
                            break;

                        case GeomAbs_SurfaceType.Torus:
                            info.SurfaceKind = "Torus";
                            report.TorusFaces++;
                            ClassifyTorus(surface, info, report);
                            break;

                        case GeomAbs_SurfaceType.BezierSurface:
                        case GeomAbs_SurfaceType.BSplineSurface:
                            info.SurfaceKind = type == GeomAbs_SurfaceType.BezierSurface ? "Bezier" : "BSpline";
                            report.BSplineFaces++;
                            ClassifyBSpline(surface, info, report);
                            break;

                        default:
                            info.SurfaceKind = type.ToString();
                            report.OtherFaces++;
                            info.Reason = $"Unsupported surface type: {type}";
                            break;
                    }
                }

                report.Details.Add(info);
            }
            catch (Exception ex)
            {
                info.SurfaceKind = "Error";
                info.Reason = $"Analysis failed: {ex.Message}";
                report.OtherFaces++;
                report.Details.Add(info);
            }
        }

        private static void ClassifyCylinder(BRepAdaptor_Surface surface, NonlinearFaceInfo info, NonlinearInventoryReport report)
        {
            try
            {
                using (var cylinder = surface.Cylinder())
                {
                    info.CylinderRadius = cylinder.Radius();
                    // Check if this cylinder might have gaps (U periodic suggests potential seam issue)
                    if (info.UPeriodic)
                    {
                        report.CylindersWithGapRisk++;
                        // U should be [0, 2π] for periodic cylinder
                        double uRange = surface.LastUParameter() - surface.FirstUParameter();
                        if (Math.Abs(uRange - 2 * Math.PI) > 1e-6)
                        {
                            info.Reason = $"Unexpected angular range: {uRange:F6} (expected ~{2 * Math.PI:F6})";
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                info.Reason = $"Cylinder classification failed: {ex.Message}";
            }
        }

        private static void ClassifyTorus(BRepAdaptor_Surface surface, NonlinearFaceInfo info, NonlinearInventoryReport report)
        {
            try
            {
                using (var torus = surface.Torus())
                {
                    info.TorusMajorRadius = torus.MajorRadius();
                    info.TorusMinorRadius = torus.MinorRadius();

                    // Check periodicity
                    bool uPeriodic = info.UPeriodic;
                    bool vPeriodic = info.VPeriodic;

                    if (uPeriodic || vPeriodic)
                    {
                        report.ToriWithGapRisk++;
                    }

                    if (!uPeriodic || !vPeriodic)
                    {
                        info.Reason = "Torus with restricted domain (not both U,V periodic)";
                    }
                }
            }
            catch (Exception ex)
            {
                info.Reason = $"Torus classification failed: {ex.Message}";
            }
        }

        private static void ClassifyBSpline(BRepAdaptor_Surface surface, NonlinearFaceInfo info, NonlinearInventoryReport report)
        {
            try
            {
                using (var surfaceGeom = BRep_Tool.Surface(new TopoDS_Face()))
                {
                    // BSpline analysis would require deeper inspection
                    // For now, mark as gap risk if any periodicity
                    if (info.UPeriodic || info.VPeriodic)
                    {
                        report.SplinesWithGapRisk++;
                    }

                    info.Reason = "B-spline analysis deferred to detailed inspection";
                }
            }
            catch (Exception ex)
            {
                info.Reason = $"B-spline classification failed: {ex.Message}";
            }
        }

        /// <summary>
        /// Generate human-readable inventory report.
        /// </summary>
        internal static string FormatReport(NonlinearInventoryReport report)
        {
            var lines = new List<string>
            {
                "=== Nonlinear Face Inventory ===",
                $"Total faces: {report.TotalFaces}",
                $"  Planar:     {report.PlanarFaces}",
                $"  Cylinder:   {report.CylinderFaces} (gap risk: {report.CylindersWithGapRisk})",
                $"  Torus:      {report.TorusFaces} (gap risk: {report.ToriWithGapRisk})",
                $"  B-spline:   {report.BSplineFaces} (gap risk: {report.SplinesWithGapRisk})",
                $"  Other:      {report.OtherFaces}",
                ""
            };

            // Group by surface kind
            var byKind = report.Details.GroupBy(d => d.SurfaceKind).OrderBy(g => g.Key);
            foreach (var group in byKind)
            {
                lines.Add($"{group.Key} faces:");
                foreach (var detail in group.OrderBy(d => d.FaceIndex))
                {
                    string periodic = "";
                    if (detail.UPeriodic || detail.VPeriodic)
                    {
                        periodic = $" [Periodic: U={detail.UPeriodic} V={detail.VPeriodic}]";
                    }

                    string info = "";
                    if (detail.CylinderRadius.HasValue)
                        info = $" R={detail.CylinderRadius:F4}";
                    if (detail.TorusMajorRadius.HasValue)
                        info = $" R={detail.TorusMajorRadius:F4} r={detail.TorusMinorRadius:F4}";

                    string reason = string.IsNullOrEmpty(detail.Reason) ? "" : $" [{detail.Reason}]";
                    lines.Add($"  Face {detail.FaceIndex}{info}{periodic}{reason}");
                }
            }

            return string.Join("\n", lines);
        }
    }
}
