using System;
using System.Collections.Generic;
using System.Linq;
using Macad.Occt;

namespace Tube.Cad
{
    internal static class RuledBoundaryBounds
    {
        private static BoundInterval I(double value) => BoundInterval.Exact(value);
        internal static bool Supports(ControlNet n, UvEnclosure uv)
        {
            bool oneU = n.UDegree == 1 && n.Nu == 2 && (n.UKnots == null || n.UKnots.Length == 2);
            bool oneV = n.VDegree == 1 && n.Nv == 2 && (n.VKnots == null || n.VKnots.Length == 2);
            return (oneU || oneV) && uv.U.Lo >= n.U0 && uv.U.Hi <= n.U1 && uv.V.Lo >= n.V0 && uv.V.Hi <= n.V1;
        }
        internal static ScalarCurveBound Project(ControlNet n, FaceTrims trims, Func<Pnt, BoundInterval> project)
        {
            if (!Supports(n, trims.Box)) throw new BoundUnavailable("Single-span ruled surface/natural trim domain not established.");
            double minWitness = double.PositiveInfinity, maxWitness = double.NegativeInfinity;
            BoundInterval? hull = null; int evaluations = 0;
            var pending = new PriorityQueue<(TrimEdge edge, BoundInterval parameter, BoundInterval value), double>();
            BoundInterval Enclose(TrimEdge edge, BoundInterval parameter)
            {
                var uv = new UvEnclosure(DirectionalBounds.Pcurve(edge.Curve, parameter, I(0), I(1), I(0), 0, false),
                    DirectionalBounds.Pcurve(edge.Curve, parameter, I(0), I(0), I(1), 0, false));
                return ScalarSurfaceBounds.Project(n, uv, project, false);
            }
            void Witness(TrimEdge edge, double parameter)
            {
                // A point on an audited trim pcurve belongs to the surface
                // boundary. A support-grid point would not establish that.
                var point = Enclose(edge, I(parameter));
                minWitness = Math.Min(minWitness, point.Hi); maxWitness = Math.Max(maxWitness, point.Lo);
            }
            void Add(TrimEdge edge, BoundInterval parameter)
            {
                double middle = parameter.Lo + (parameter.Hi - parameter.Lo) * 0.5;
                Witness(edge, middle); var value = Enclose(edge, parameter); evaluations++;
                double gap = Math.Max(minWitness - value.Lo, value.Hi - maxWitness);
                pending.Enqueue((edge, parameter, value), -gap);
            }
            foreach (var edge in trims.Loops.SelectMany(l => l.Edges))
            {
                if (!edge.ProjectionAudited) throw new BoundUnavailable("Ruled boundary requires an audited stored pcurve.");
                Witness(edge, edge.First); Witness(edge, edge.Last);
                Add(edge, new BoundInterval(edge.First, edge.Last));
            }
            // Refine the largest outstanding extremum uncertainty across every
            // edge. DFS can spend the entire budget on one edge and leave later
            // edges at their original support hull. Pending cells are all kept.
            while (pending.TryDequeue(out var node, out _))
            {
                var t = node.parameter; double middle = t.Lo + (t.Hi - t.Lo) * 0.5; var value = node.value;
                bool loose = value.Lo < minWitness - 0.001 || value.Hi > maxWitness + 0.001;
                if (evaluations + 2 <= 8191 && loose && middle > t.Lo && middle < t.Hi)
                { Add(node.edge, new BoundInterval(t.Lo, middle)); Add(node.edge, new BoundInterval(middle, t.Hi)); }
                else hull = hull.HasValue ? BoundInterval.Hull(hull.Value, value) : value;
            }
            if (!hull.HasValue || !double.IsFinite(minWitness) || !double.IsFinite(maxWitness)) throw new BoundUnavailable("Incomplete ruled boundary enclosure/witnesses.");
            return new ScalarCurveBound(hull.Value, minWitness, maxWitness);
        }
    }
}
