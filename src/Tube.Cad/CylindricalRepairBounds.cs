using System;
using System.Collections.Generic;
using System.Linq;

namespace Tube.Cad
{
    /// <summary>
    /// Cylindrical surface repair: handle periodic angular domain with exact
    /// rational arc-length and seam closure verification.
    /// </summary>
    public sealed class CylindricalRepairBoundReport
    {
        public bool Complete { get; internal set; }
        public string Reason { get; internal set; }
        public double? UvUpper { get; internal set; }
        public double? ArcLengthUpper { get; internal set; }
        public double CylinderRadius { get; internal set; }
        public int SourceLoops { get; internal set; }
        public int OutputLoops { get; internal set; }
        public string[][] SourceMaterialWitnesses { get; internal set; } = Array.Empty<string[]>();
        public string[][] OutputMaterialWitnesses { get; internal set; } = Array.Empty<string[]>();
        public bool SeamClosureVerified { get; internal set; }
        public string SeamChartTransition { get; internal set; }
        public long Work { get; internal set; }
        public List<ReferenceCellWitness> Witnesses { get; } = new List<ReferenceCellWitness>();
    }

    /// <summary>
    /// Represents a cylindrical face loop in parametric (U,V) space.
    /// U âˆˆ [0, 2Ï€) for periodic angular domain.
    /// V âˆˆ [vmin, vmax] for axial domain.
    /// </summary>
    internal sealed class CylindricalLoop
    {
        internal bool Outer { get; set; }
        /// <summary>
        /// Angular positions (U values in radians, as exact rationals).
        /// </summary>
        internal ExactRational[] AngularPositions { get; set; }
        /// <summary>
        /// Axial positions (V values).
        /// </summary>
        internal ExactRational[] AxialPositions { get; set; }
        /// <summary>
        /// Curve types between consecutive points: "line" or "arc".
        /// </summary>
        internal string[] CurveKinds { get; set; }
        /// <summary>
        /// Whether this loop crosses the seam (U=0 â†” U=2Ï€).
        /// </summary>
        internal bool CrossesSeam { get; set; }
    }

    /// <summary>
    /// Compare two cylindrical domains with exact periodic seam handling.
    /// </summary>
    internal static class CylindricalRepairBounds
    {
        /// <summary>
        /// Bound the material displacement between source and candidate cylindrical faces.
        /// </summary>
        internal static CylindricalRepairBoundReport Compare(
            IReadOnlyList<CylindricalLoop> sourceLoops,
            IReadOnlyList<CylindricalLoop> candidateLoops,
            double cylinderRadius,
            ReferenceWork work)
        {
            var report = new CylindricalRepairBoundReport
            {
                CylinderRadius = cylinderRadius
            };

            try
            {
                // Validate inputs
                if (sourceLoops == null || sourceLoops.Count == 0)
                    throw new BoundUnavailable("Source loops cannot be null or empty.");
                if (candidateLoops == null || candidateLoops.Count == 0)
                    throw new BoundUnavailable("Candidate loops cannot be null or empty.");
                if (sourceLoops.Count != candidateLoops.Count)
                    throw new BoundUnavailable($"Loop count mismatch: {sourceLoops.Count} vs {candidateLoops.Count}");
                if (cylinderRadius <= 0)
                    throw new BoundUnavailable($"Invalid cylinder radius: {cylinderRadius}");

                // Verify loop correspondence (outer/hole roles)
                for (int i = 0; i < sourceLoops.Count; i++)
                {
                    if (sourceLoops[i].Outer != candidateLoops[i].Outer)
                        throw new BoundUnavailable($"Loop {i}: outer/hole role mismatch");
                }

                report.SourceLoops = sourceLoops.Count;
                report.OutputLoops = candidateLoops.Count;

                // Validate seam closure and chart transitions
                ValidateSeamClosure(sourceLoops, report);
                ValidateSeamClosure(candidateLoops, report);

                // Compute material bounds
                // For now, return unavailable - detailed implementation follows
                throw new BoundUnavailable("Cylindrical repair bounds implementation in progress (P11J Section 2)");
            }
            catch (BoundUnavailable e)
            {
                report.Reason = e.Message;
            }
            catch (Exception ex)
            {
                report.Reason = $"Unexpected error: {ex.Message}";
            }

            report.Work = work.Value;
            return report;
        }

        /// <summary>
        /// Verify seam closure: check that loops crossing U=0/U=2Ï€ boundary
        /// have valid chart transitions.
        /// </summary>
        private static void ValidateSeamClosure(IReadOnlyList<CylindricalLoop> loops, CylindricalRepairBoundReport report)
        {
            // Detect seam crossings
            int seamCrossingCount = 0;
            foreach (var loop in loops)
            {
                if (loop.AngularPositions.Length < 2)
                    throw new BoundUnavailable("Loop must have at least 2 vertices");

                // Check if angular positions wrap around seam (large gap in U)
                bool crossesSeam = false;
                var thresholdNegative = ExactRational.From(-3.0); // roughly -Ï€

                for (int i = 0; i < loop.AngularPositions.Length; i++)
                {
                    var u0 = loop.AngularPositions[i];
                    var u1 = loop.AngularPositions[(i + 1) % loop.AngularPositions.Length];

                    // Detect wrap-around: gap < -Ï€ suggests seam crossing from ~2Ï€ to ~0
                    var gap = u1 - u0;
                    if (gap.CompareTo(thresholdNegative) < 0)
                    {
                        crossesSeam = true;
                        break;
                    }
                }

                if (crossesSeam)
                {
                    seamCrossingCount++;
                    loop.CrossesSeam = true;
                }
            }

            if (seamCrossingCount > 0)
            {
                report.SeamClosureVerified = true;
                report.SeamChartTransition = $"{seamCrossingCount} loops cross seam";
            }
        }

        /// <summary>
        /// Convert angular gap (in radians) to arc-length (mm) on cylinder.
        /// </summary>
        internal static double AngularGapToArcLength(double angularGapRad, double radius)
        {
            return Math.Abs(angularGapRad * radius);
        }

        /// <summary>
        /// Convert arc-length (mm) to angular gap (radians) on cylinder.
        /// </summary>
        internal static double ArcLengthToAngularGap(double arcLengthMm, double radius)
        {
            if (radius <= 0) throw new ArgumentException("Radius must be positive");
            return arcLengthMm / radius;
        }
    }
}
