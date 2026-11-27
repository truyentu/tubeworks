using System;
using System.Collections.Generic;
using System.Linq;

namespace Tube.Cad
{
    /// <summary>
    /// B-spline surface repair: handle bounded control-net perturbation with
    /// exact rational derivative bounds and knot vector verification.
    /// </summary>
    public sealed class SplineRepairBoundReport
    {
        public bool Complete { get; internal set; }
        public string Reason { get; internal set; }
        public double? UvUpper { get; internal set; }
        public double? ControlNetPerturbationUpper { get; internal set; }
        public int DegreeU { get; internal set; }
        public int DegreeV { get; internal set; }
        public int ControlPointCountU { get; internal set; }
        public int ControlPointCountV { get; internal set; }
        public bool KnotVectorPreserved { get; internal set; }
        public bool WeightsPreserved { get; internal set; }
        public string[][] SourceMaterialWitnesses { get; internal set; } = Array.Empty<string[]>();
        public string[][] OutputMaterialWitnesses { get; internal set; } = Array.Empty<string[]>();
        public long Work { get; internal set; }
        public List<ReferenceCellWitness> Witnesses { get; } = new List<ReferenceCellWitness>();
    }

    /// <summary>
    /// Represents a B-spline surface in parametric (U,V) space with control net.
    /// </summary>
    internal sealed class BSplineSurface
    {
        /// <summary>
        /// U degree (typically 3 for cubic).
        /// </summary>
        internal int DegreeU { get; set; }
        /// <summary>
        /// V degree (typically 3 for cubic).
        /// </summary>
        internal int DegreeV { get; set; }
        /// <summary>
        /// Knot vector in U direction (exact rationals).
        /// </summary>
        internal ExactRational[] KnotsU { get; set; }
        /// <summary>
        /// Knot vector in V direction (exact rationals).
        /// </summary>
        internal ExactRational[] KnotsV { get; set; }
        /// <summary>
        /// Control points: (U count) Ã— (V count) grid.
        /// Each point is [X, Y, Z] coordinates.
        /// </summary>
        internal double[][][] ControlPoints { get; set; }
        /// <summary>
        /// Weights for rational B-spline (1.0 for non-rational).
        /// </summary>
        internal double[][] Weights { get; set; }
    }

    /// <summary>
    /// Compare two B-spline surfaces with bounded control-net perturbation.
    /// </summary>
    internal static class SplineRepairBounds
    {
        /// <summary>
        /// Bound the material displacement between source and candidate B-spline faces.
        /// </summary>
        internal static SplineRepairBoundReport Compare(
            BSplineSurface sourceSurface,
            BSplineSurface candidateSurface,
            ReferenceWork work)
        {
            var report = new SplineRepairBoundReport();

            try
            {
                // Validate inputs
                if (sourceSurface == null || candidateSurface == null)
                    throw new BoundUnavailable("Source and candidate surfaces cannot be null.");

                if (sourceSurface.DegreeU != candidateSurface.DegreeU ||
                    sourceSurface.DegreeV != candidateSurface.DegreeV)
                    throw new BoundUnavailable("Degree mismatch: candidate must preserve B-spline degree");

                if (sourceSurface.ControlPoints.Length != candidateSurface.ControlPoints.Length ||
                    sourceSurface.ControlPoints[0].Length != candidateSurface.ControlPoints[0].Length)
                    throw new BoundUnavailable("Control point grid size mismatch");

                report.DegreeU = sourceSurface.DegreeU;
                report.DegreeV = sourceSurface.DegreeV;
                report.ControlPointCountU = sourceSurface.ControlPoints.Length;
                report.ControlPointCountV = sourceSurface.ControlPoints[0].Length;

                // Verify knot vectors are preserved (exact)
                ValidateKnotVectors(sourceSurface, candidateSurface, report);

                // Verify weights are preserved (for rational B-spline)
                ValidateWeights(sourceSurface, candidateSurface, report);

                if (!report.KnotVectorPreserved)
                    throw new BoundUnavailable("Knot vectors must be preserved exactly");

                if (!report.WeightsPreserved)
                    throw new BoundUnavailable("Weights must be preserved exactly");

                // Bound control-net perturbation
                double controlNetPerturbation = ComputeControlNetPerturbationBound(
                    sourceSurface, candidateSurface);
                report.ControlNetPerturbationUpper = controlNetPerturbation;

                // Cap at 0.005 mm per face
                if (controlNetPerturbation > 0.005)
                    throw new BoundUnavailable(
                        $"Control-net perturbation {controlNetPerturbation:F6} mm exceeds 0.005 mm cap");

                // Compute surface displacement bounds
                // For now, return unavailable - detailed implementation follows
                throw new BoundUnavailable("B-spline material bounds implementation in progress (P11J Section 4)");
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
        /// Verify that knot vectors are preserved exactly between source and candidate.
        /// </summary>
        private static void ValidateKnotVectors(
            BSplineSurface source, BSplineSurface candidate, SplineRepairBoundReport report)
        {
            if (source.KnotsU.Length != candidate.KnotsU.Length ||
                source.KnotsV.Length != candidate.KnotsV.Length)
            {
                report.KnotVectorPreserved = false;
                return;
            }

            // Check U knots
            for (int i = 0; i < source.KnotsU.Length; i++)
            {
                if (!source.KnotsU[i].Equals(candidate.KnotsU[i]))
                {
                    report.KnotVectorPreserved = false;
                    return;
                }
            }

            // Check V knots
            for (int i = 0; i < source.KnotsV.Length; i++)
            {
                if (!source.KnotsV[i].Equals(candidate.KnotsV[i]))
                {
                    report.KnotVectorPreserved = false;
                    return;
                }
            }

            report.KnotVectorPreserved = true;
        }

        /// <summary>
        /// Verify that weights are preserved (for rational B-spline).
        /// </summary>
        private static void ValidateWeights(
            BSplineSurface source, BSplineSurface candidate, SplineRepairBoundReport report)
        {
            if (source.Weights == null && candidate.Weights == null)
            {
                report.WeightsPreserved = true;
                return;
            }

            if ((source.Weights == null) != (candidate.Weights == null))
            {
                report.WeightsPreserved = false;
                return;
            }

            // Check weights match
            for (int i = 0; i < source.Weights.Length; i++)
            {
                for (int j = 0; j < source.Weights[i].Length; j++)
                {
                    if (Math.Abs(source.Weights[i][j] - candidate.Weights[i][j]) > 1e-15)
                    {
                        report.WeightsPreserved = false;
                        return;
                    }
                }
            }

            report.WeightsPreserved = true;
        }

        /// <summary>
        /// Compute Hausdorff distance between control nets.
        /// This is an upper bound for the surface displacement.
        /// </summary>
        private static double ComputeControlNetPerturbationBound(
            BSplineSurface source, BSplineSurface candidate)
        {
            double maxDistance = 0.0;

            for (int i = 0; i < source.ControlPoints.Length; i++)
            {
                for (int j = 0; j < source.ControlPoints[i].Length; j++)
                {
                    var sourcePoint = source.ControlPoints[i][j];
                    var candidatePoint = candidate.ControlPoints[i][j];

                    // Compute 3D Euclidean distance
                    double dx = sourcePoint[0] - candidatePoint[0];
                    double dy = sourcePoint[1] - candidatePoint[1];
                    double dz = sourcePoint[2] - candidatePoint[2];
                    double distance = Math.Sqrt(dx * dx + dy * dy + dz * dz);

                    maxDistance = Math.Max(maxDistance, distance);
                }
            }

            return maxDistance;
        }

        /// <summary>
        /// Compute derivative bounds via rational B-spline basis.
        /// Used to verify Lipschitz continuity.
        /// </summary>
        internal static double ComputeDerivativeBound(
            BSplineSurface surface, int derivativeOrderU, int derivativeOrderV)
        {
            // Simplified: use degree and control-net spread as heuristic
            // Full implementation requires evaluating basis function derivatives
            if (derivativeOrderU > surface.DegreeU || derivativeOrderV > surface.DegreeV)
                return 0.0; // Zero derivative for order > degree

            // Rough estimate: derivative â‰ˆ degree! * max_control_net_span
            double span = MaxControlNetSpan(surface);
            double factorial = FactorialDouble(surface.DegreeU + surface.DegreeV);
            return factorial * span;
        }

        private static double MaxControlNetSpan(BSplineSurface surface)
        {
            double maxX = double.MinValue, minX = double.MaxValue;
            double maxY = double.MinValue, minY = double.MaxValue;
            double maxZ = double.MinValue, minZ = double.MaxValue;

            foreach (var row in surface.ControlPoints)
            {
                foreach (var point in row)
                {
                    minX = Math.Min(minX, point[0]);
                    maxX = Math.Max(maxX, point[0]);
                    minY = Math.Min(minY, point[1]);
                    maxY = Math.Max(maxY, point[1]);
                    minZ = Math.Min(minZ, point[2]);
                    maxZ = Math.Max(maxZ, point[2]);
                }
            }

            double spanX = maxX - minX;
            double spanY = maxY - minY;
            double spanZ = maxZ - minZ;
            return Math.Max(spanX, Math.Max(spanY, spanZ));
        }

        private static double FactorialDouble(int n)
        {
            double result = 1.0;
            for (int i = 2; i <= n; i++)
                result *= i;
            return result;
        }
    }
}
