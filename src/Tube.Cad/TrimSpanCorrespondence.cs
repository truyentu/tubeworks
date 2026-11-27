using System;
using System.Collections.Generic;
using System.Linq;
using Macad.Occt;

namespace Tube.Cad
{
    internal readonly struct TrimSpan
    {
        internal readonly TrimEdge A, B;
        internal readonly double First, Last;
        internal TrimSpan(TrimEdge a, TrimEdge b, double first, double last)
        { A = a; B = b; First = first; Last = last; }
    }
    internal readonly struct ManagedTrimSpan
    {
        internal readonly ManagedTrimEdge A, B;
        internal readonly double First, Last;
        internal ManagedTrimSpan(ManagedTrimEdge a, ManagedTrimEdge b, double first, double last)
        { A = a; B = b; First = first; Last = last; }
    }
    // Identity of restrictions, never a coefficient epsilon or a periodic-chart
    // change. The actual pcurve parameter is shared by both sides of each span.
    internal static class TrimSpanCorrespondence
    {
        internal static bool SameBase(Geom2d_Curve a, double af, double al, Geom2d_Curve b, double bf, double bl, int depth = 0)
        {
            if (a == null || b == null || depth > 16) return false;
            if (a is Geom2d_TrimmedCurve at)
            {
                if (af < at.FirstParameter() || al > at.LastParameter()) return false;
                using var basis = at.BasisCurve(); return SameBase(basis, af, al, b, bf, bl, depth + 1);
            }
            if (b is Geom2d_TrimmedCurve bt)
            {
                if (bf < bt.FirstParameter() || bl > bt.LastParameter()) return false;
                using var basis = bt.BasisCurve(); return SameBase(a, af, al, basis, bf, bl, depth + 1);
            }
            return PartitionCurveIdentity.Same(a, b);
        }
        internal static bool SameBase(ManagedPcurve a, double af, double al, ManagedPcurve b, double bf, double bl, int depth = 0)
        {
            if (a == null || b == null || depth > 16 || a.Kind == ManagedPcurveKind.MaxDepthExceeded || b.Kind == ManagedPcurveKind.MaxDepthExceeded) return false;
            if (a.Kind == ManagedPcurveKind.Trimmed)
            {
                if (af < a.WrapperFirst || al > a.WrapperLast) return false;
                return SameBase(a.Basis, af, al, b, bf, bl, depth + 1);
            }
            if (b.Kind == ManagedPcurveKind.Trimmed)
            {
                if (bf < b.WrapperFirst || bl > b.WrapperLast) return false;
                return SameBase(a, af, al, b.Basis, bf, bl, depth + 1);
            }
            return PartitionCurveIdentity.Same(a, b);
        }
        internal static List<ManagedTrimSpan> Match(ManagedFaceTrims a, ManagedFaceTrims b)
        {
            if (a.Loops.Length != b.Loops.Length || a.AllEdges.Length + b.AllEdges.Length > 4096)
                throw new BoundUnavailable("Exact restriction matching requires equal loop counts and at most4096edge occurrences.");
            var result = new List<ManagedTrimSpan>(); var used = new HashSet<int>(); long work = 0;
            foreach (var loop in a.Loops)
            {
                var matches = new List<(int index, List<ManagedTrimSpan> spans)>();
                for (int i = 0; i < b.Loops.Length; i++)
                {
                    if (used.Contains(i) || loop.Outer != b.Loops[i].Outer || loop.Orientation != b.Loops[i].Orientation) continue;
                    try { matches.Add((i, MatchLoop(loop, b.Loops[i], ref work))); }
                    catch (BoundUnavailable) { if (work > 1048576) throw; }
                }
                if (matches.Count != 1) throw new BoundUnavailable("Exact oriented restriction/interval coverage or unique loop correspondence unresolved.");
                used.Add(matches[0].index); result.AddRange(matches[0].spans);
            }
            if (used.Count != b.Loops.Length) throw new BoundUnavailable("Exact restrictions leave an uncovered target loop.");
            return result;
        }
        private static List<ManagedTrimSpan> MatchLoop(ManagedTrimLoop a, ManagedTrimLoop b, ref long work)
        {
            foreach (var e in a.Edges.Concat(b.Edges))
                if (!e.ProjectionAudited || !double.IsFinite(e.First) || !double.IsFinite(e.Last) || e.First >= e.Last
                    || e.EdgeOrientation != TopAbs_Orientation.FORWARD && e.EdgeOrientation != TopAbs_Orientation.REVERSED)
                    throw new BoundUnavailable("Exact restrictions require audited projections and finite positive oriented ranges.");
            var pendingA = new HashSet<ManagedTrimEdge>(a.Edges); var pendingB = new HashSet<ManagedTrimEdge>(b.Edges);
            var result = new List<ManagedTrimSpan>();
            while (pendingA.Count > 0)
            {
                var representative = pendingA.First();
                bool Equal(ManagedTrimEdge e) => e.EdgeOrientation == representative.EdgeOrientation
                    && SameBase(representative.Curve, representative.First, representative.Last, e.Curve, e.First, e.Last);
                work += pendingA.Count + pendingB.Count;
                if (work > 1048576) throw new BoundUnavailable("Exact restriction comparison work guard exceeded.");
                var groupA = pendingA.Where(Equal).ToArray(); var groupB = pendingB.Where(Equal).ToArray();
                if (groupA.Length == 0 || groupB.Length == 0) throw new BoundUnavailable("An oriented pcurve base has no exact restriction counterpart.");
                var ends = groupA.Concat(groupB).SelectMany(e => new[] { e.First, e.Last }).Distinct().OrderBy(t => t).ToArray();
                for (int k = 1; k < ends.Length; k++)
                {
                    double first = ends[k - 1], last = ends[k];
                    work += groupA.Length + groupB.Length;
                    if (work > 1048576) throw new BoundUnavailable("Exact restriction interval work guard exceeded.");
                    var source = groupA.Where(e => e.First <= first && e.Last >= last).ToArray();
                    var target = groupB.Where(e => e.First <= first && e.Last >= last).ToArray();
                    if (source.Length == 0 && target.Length == 0) continue;
                    if (source.Length != 1 || target.Length != 1) throw new BoundUnavailable("Exact restrictions contain a gap, duplicate or overlapping parameter interval.");
                    result.Add(new ManagedTrimSpan(source[0], target[0], first, last));
                }
                foreach (var edge in groupA) pendingA.Remove(edge);
                foreach (var edge in groupB) pendingB.Remove(edge);
            }
            if (pendingB.Count > 0 || result.Count == 0) throw new BoundUnavailable("Exact restrictions leave an uncovered target pcurve base.");
            return result;
        }
        internal static List<TrimSpan> Match(FaceTrims a, FaceTrims b)
        {
            if (a.Loops.Count != b.Loops.Count || a.Loops.Sum(l => l.Edges.Count) + b.Loops.Sum(l => l.Edges.Count) > 4096)
                throw new BoundUnavailable("Exact restriction matching requires equal loop counts and at most4096edge occurrences.");
            var result = new List<TrimSpan>(); var used = new HashSet<int>(); long work = 0;
            foreach (var loop in a.Loops)
            {
                var matches = new List<(int index, List<TrimSpan> spans)>();
                for (int i = 0; i < b.Loops.Count; i++)
                {
                    if (used.Contains(i) || loop.Outer != b.Loops[i].Outer || loop.Orientation != b.Loops[i].Orientation) continue;
                    try { matches.Add((i, MatchLoop(loop, b.Loops[i], ref work))); }
                    catch (BoundUnavailable) { if (work > 1048576) throw; }
                }
                if (matches.Count != 1) throw new BoundUnavailable("Exact oriented restriction/interval coverage or unique loop correspondence unresolved.");
                used.Add(matches[0].index); result.AddRange(matches[0].spans);
            }
            if (used.Count != b.Loops.Count) throw new BoundUnavailable("Exact restrictions leave an uncovered target loop.");
            return result;
        }
        private static List<TrimSpan> MatchLoop(TrimLoop a, TrimLoop b, ref long work)
        {
            foreach (var e in a.Edges.Concat(b.Edges))
                if (!e.ProjectionAudited || !double.IsFinite(e.First) || !double.IsFinite(e.Last) || e.First >= e.Last
                    || e.Edge.Orientation() != TopAbs_Orientation.FORWARD && e.Edge.Orientation() != TopAbs_Orientation.REVERSED)
                    throw new BoundUnavailable("Exact restrictions require audited projections and finite positive oriented ranges.");
            var pendingA = new HashSet<TrimEdge>(a.Edges); var pendingB = new HashSet<TrimEdge>(b.Edges);
            var result = new List<TrimSpan>();
            while (pendingA.Count > 0)
            {
                var representative = pendingA.First();
                bool Equal(TrimEdge e) => e.Edge.Orientation() == representative.Edge.Orientation()
                    && SameBase(representative.Curve, representative.First, representative.Last, e.Curve, e.First, e.Last);
                // Account comparisons explicitly; oversized inputs fail closed.
                work += pendingA.Count + pendingB.Count;
                if (work > 1048576) throw new BoundUnavailable("Exact restriction comparison work guard exceeded.");
                var groupA = pendingA.Where(Equal).ToArray(); var groupB = pendingB.Where(Equal).ToArray();
                if (groupA.Length == 0 || groupB.Length == 0) throw new BoundUnavailable("An oriented pcurve base has no exact restriction counterpart.");
                var ends = groupA.Concat(groupB).SelectMany(e => new[] { e.First, e.Last }).Distinct().OrderBy(t => t).ToArray();
                for (int k = 1; k < ends.Length; k++)
                {
                    double first = ends[k - 1], last = ends[k];
                    work += groupA.Length + groupB.Length;
                    if (work > 1048576) throw new BoundUnavailable("Exact restriction interval work guard exceeded.");
                    var source = groupA.Where(e => e.First <= first && e.Last >= last).ToArray();
                    var target = groupB.Where(e => e.First <= first && e.Last >= last).ToArray();
                    if (source.Length == 0 && target.Length == 0) continue;
                    if (source.Length != 1 || target.Length != 1) throw new BoundUnavailable("Exact restrictions contain a gap, duplicate or overlapping parameter interval.");
                    result.Add(new TrimSpan(source[0], target[0], first, last));
                }
                foreach (var edge in groupA) pendingA.Remove(edge);
                foreach (var edge in groupB) pendingB.Remove(edge);
            }
            if (pendingB.Count > 0 || result.Count == 0) throw new BoundUnavailable("Exact restrictions leave an uncovered target pcurve base.");
            return result;
        }
    }
}
