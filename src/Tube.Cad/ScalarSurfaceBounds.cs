using System;
using Macad.Occt;

namespace Tube.Cad
{
    internal static class ScalarSurfaceBounds
    {
        private static BoundInterval I(double value) => BoundInterval.Exact(value);
        internal static BoundInterval Project(ControlNet net, UvEnclosure uv, Func<Pnt, BoundInterval> project, bool refineRows = true)
        {
            bool varyU = net.UDegree >= net.VDegree;
            int count = varyU ? net.Nu : net.Nv, rows = varyU ? net.Nv : net.Nu;
            if (rows < 2 || rows > 128 || (long)rows * count > 4096) throw new BoundUnavailable("Tensor scalar refinement complexity guard exceeded.");
            var variable = varyU ? uv.U : uv.V; var other = varyU ? uv.V : uv.U;
            var rowBounds = new BoundInterval[rows]; BoundInterval? hull = null;
            double minWeight = double.PositiveInfinity, maxWeight = 0;
            bool commonPattern = true;
            ControlNet Basis(bool u, int n) => new ControlNet
            {
                Poles = new Pnt[n, 1], Weights = new double[n, 1],
                UDegree = u ? net.UDegree : net.VDegree, UKnots = u ? net.UKnots : net.VKnots,
                UMults = u ? net.UMults : net.VMults, U0 = u ? net.U0 : net.V0, U1 = u ? net.U1 : net.V1,
                CachedUFlatKnots = u ? net.CachedUFlatKnots : net.CachedVFlatKnots
            };
            for (int j = 0; j < rows; j++)
            {
                var row = Basis(varyU, count);
                for (int i = 0; i < count; i++)
                {
                    int u = varyU ? i : j, v = varyU ? j : i;
                    double w = net.Weights[u, v];
                    row.Poles[i, 0] = net.Poles[u, v]; row.Weights[i, 0] = w;
                    minWeight = Math.Min(minWeight, w); maxWeight = Math.Max(maxWeight, w);
                    if (!w.Equals(net.Weights[varyU ? i : 0, varyU ? 0 : i])) commonPattern = false;
                }
                rowBounds[j] = ScalarSplineBounds.Project(row, variable, project, refineRows).Range;
                hull = hull.HasValue ? BoundInterval.Hull(hull.Value, rowBounds[j]) : rowBounds[j];
            }
            var transverse = Basis(!varyU, rows);
            if (commonPattern)
            {
                // Every row has the same rational denominator W(variable).
                // It cancels, leaving the transverse polynomial spline of the
                // row functions. Interval row coefficients enclose all variable
                // parameters. Do not use its artificial point witnesses.
                for (int i = 0; i < rows; i++) transverse.Weights[i, 0] = 1;
                // Subdividing the transverse parameter cannot remove uncertainty
                // already present in the interval row coefficients. The caller
                // refines the UV domain when it needs a tighter enclosure.
                return ScalarSplineBounds.ProjectValues(transverse, other, rowBounds, false).Range;
            }
            if (other.Lo >= transverse.U0 && other.Hi <= transverse.U1) return hull.Value;
            // With nonseparable weights the row denominators become positive
            // weights for each fixed variable parameter. Bound them uniformly
            // before applying the signed transverse continuation inequality.
            var varBasis = Basis(varyU, count);
            double factor = SplineContinuation.AxisFactor(variable, varBasis.U0, varBasis.U1, varBasis.UDegree, count, varBasis.UKnots, varBasis.UMults);
            var margin = (I(maxWeight) - I(minWeight)) * (I(factor) - I(1)) * I(0.5);
            double lowerWeight = (I(minWeight) - margin).Lo, upperWeight = (I(maxWeight) + margin).Hi;
            if (lowerWeight <= 0) throw new BoundUnavailable("Tensor row denominator not proven positive.");
            double otherFactor = SplineContinuation.AxisFactor(other, transverse.U0, transverse.U1, transverse.UDegree, rows, transverse.UKnots, transverse.UMults);
            double center = hull.Value.Lo;
            double upper = SplineContinuation.ErrorUpper((hull.Value - I(center)).AbsMax, lowerWeight, upperWeight, otherFactor, 1);
            return I(center) + new BoundInterval(-upper, upper);
        }
    }
}
