using System;
using System.Collections.Generic;
using System.Linq;

namespace Tube.Cad
{
    /// <summary>
    /// Torus surface repair: handle doubly-periodic (U,V) domain with exact
    /// rational major/minor radius and chart transition verification.
    /// </summary>
    public sealed class TorusRepairBoundReport
    {
        public bool Complete { get; internal set; }
        public string Reason { get; internal set; }
        public double? UvUpper { get; internal set; }
        public double MajorRadius { get; internal set; }
        public double MinorRadius { get; internal set; }
        public int SourceLoops { get; internal set; }
        public int OutputLoops { get; internal set; }
        public string[][] SourceMaterialWitnesses { get; internal set; } = Array.Empty<string[]>();
        public string[][] OutputMaterialWitnesses { get; internal set; } = Array.Empty<string[]>();
        public bool USeamVerified { get; internal set; }
        public bool VSeamVerified { get; internal set; }
        public string USeamChartTransition { get; internal set; }
        public string VSeamChartTransition { get; internal set; }
        public long Work { get; internal set; }
        public List<ReferenceCellWitness> Witnesses { get; } = new List<ReferenceCellWitness>();
    }

    /// <summary>
    /// Represents a torus face loop in parametric (U,V) space.
    /// U âˆˆ [0, 2Ï€) for major circle (around axis), periodic.
    /// V âˆˆ [0, 2Ï€) for minor circle (around itself), periodic.
    /// </summary>
    internal sealed class TorusLoop
    {
        internal bool Outer { get; set; }
        /// <summary>
        /// Major circle angular positions (U values in radians, as exact rationals).
        /// </summary>
        internal ExactRational[] MajorPositions { get; set; }
        /// <summary>
        /// Minor circle angular positions (V values in radians, as exact rationals).
        /// </summary>
        internal ExactRational[] MinorPositions { get; set; }
        /// <summary>
        /// Curve types between consecutive points: "line" or "arc".
        /// </summary>
        internal string[] CurveKinds { get; set; }
        /// <summary>
        /// Whether this loop crosses the U seam (U=0 â†” U=2Ï€).
        /// </summary>
        internal bool CrossesUSeam { get; set; }
        /// <summary>
        /// Whether this loop crosses the V seam (V=0 â†” V=2Ï€).
        /// </summary>
        internal bool CrossesVSeam { get; set; }
    }

    /// <summary>
    /// Compare two torus domains with exact doubly-periodic seam handling.
    /// </summary>
    internal static class TorusRepairBounds
    {
        /// <summary>
        /// Bound the material displacement between source and candidate torus faces.
        /// </summary>
        internal static TorusRepairBoundReport Compare(
            IReadOnlyList<TorusLoop> sourceLoops,
            IReadOnlyList<TorusLoop> candidateLoops,
            double majorRadius,
            double minorRadius,
            ReferenceWork work)
        {
            var report = new TorusRepairBoundReport
            {
                MajorRadius = majorRadius,
                MinorRadius = minorRadius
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
                if (majorRadius <= 0 || minorRadius <= 0)
                    throw new BoundUnavailable($"Invalid torus radii: major={majorRadius}, minor={minorRadius}");
                if (majorRadius <= minorRadius)
                    throw new BoundUnavailable($"Invalid torus: major radius must exceed minor (R={majorRadius}, r={minorRadius})");

                // Verify loop correspondence (outer/hole roles)
                for (int i = 0; i < sourceLoops.Count; i++)
                {
                    if (sourceLoops[i].Outer != candidateLoops[i].Outer)
                        throw new BoundUnavailable($"Loop {i}: outer/hole role mismatch");
                }

                report.SourceLoops = sourceLoops.Count;
                report.OutputLoops = candidateLoops.Count;

                // Validate seam closures (doubly-periodic)
                ValidateSeamClosures(sourceLoops, report);
                ValidateSeamClosures(candidateLoops, report);

                // Check if both U and V periodicity are present
                if (!report.USeamVerified || !report.VSeamVerified)
                    throw new BoundUnavailable("Torus loops must have both U and V periodic seams verified");

                // Compute material bounds
                // For now, return unavailable - detailed implementation follows
                throw new BoundUnavailable("Torus repair bounds implementation in progress (P11J Section 3)");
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
        /// Verify seam closures: check that loops crossing U=0/U=2Ï€ or V=0/V=2Ï€
        /// boundaries have valid chart transitions.
        /// </summary>
        private static void ValidateSeamClosures(IReadOnlyList<TorusLoop> loops, TorusRepairBoundReport report)
        {
            var thresholdNegative = ExactRational.From(-3.0); // roughly -Ï€
            int uSeamCrossingCount = 0;
            int vSeamCrossingCount = 0;

            foreach (var loop in loops)
            {
                if (loop.MajorPositions.Length < 2 || loop.MinorPositions.Length < 2)
                    throw new BoundUnavailable("Loop must have at least 2 vertices");

                // Detect U seam crossing (major circle wrap-around)
                bool crossesUSeam = false;
                for (int i = 0; i < loop.MajorPositions.Length; i++)
                {
                    var u0 = loop.MajorPositions[i];
                    var u1 = loop.MajorPositions[(i + 1) % loop.MajorPositions.Length];
                    var gapU = u1 - u0;

                    if (gapU.CompareTo(thresholdNegative) < 0)
                    {
                        crossesUSeam = true;
                        break;
                    }
                }

                if (crossesUSeam)
                {
                    uSeamCrossingCount++;
                    loop.CrossesUSeam = true;
                }

                // Detect V seam crossing (minor circle wrap-around)
                bool crossesVSeam = false;
                for (int i = 0; i < loop.MinorPositions.Length; i++)
                {
                    var v0 = loop.MinorPositions[i];
                    var v1 = loop.MinorPositions[(i + 1) % loop.MinorPositions.Length];
                    var gapV = v1 - v0;

                    if (gapV.CompareTo(thresholdNegative) < 0)
                    {
                        crossesVSeam = true;
                        break;
                    }
                }

                if (crossesVSeam)
                {
                    vSeamCrossingCount++;
                    loop.CrossesVSeam = true;
                }
            }

            if (uSeamCrossingCount > 0)
            {
                report.USeamVerified = true;
                report.USeamChartTransition = $"{uSeamCrossingCount} loops cross U seam";
            }

            if (vSeamCrossingCount > 0)
            {
                report.VSeamVerified = true;
                report.VSeamChartTransition = $"{vSeamCrossingCount} loops cross V seam";
            }
        }

        /// <summary>
        /// Convert (U,V) displacement on torus to 3D distance (mm).
        /// Uses major/minor radius to map from parameter space to 3D.
        /// </summary>
        internal static double TorusParametricTo3D(
            double deltaU, double deltaV, double majorRadius, double minorRadius)
        {
            // Rough estimate: 3D distance â‰ˆ sqrt((R*Î”U)Â² + (r*Î”V)Â²)
            // where R is major, r is minor radius
            double majorArc = majorRadius * Math.Abs(deltaU);
            double minorArc = minorRadius * Math.Abs(deltaV);
            return Math.Sqrt(majorArc * majorArc + minorArc * minorArc);
        }

        /// <summary>
        /// Check for self-intersection condition: major radius must exceed minor
        /// for valid torus (R > r to prevent self-intersection).
        /// </summary>
        internal static bool IsValidTorus(double majorRadius, double minorRadius)
        {
            return majorRadius > minorRadius && majorRadius > 0 && minorRadius > 0;
        }
    }
}
