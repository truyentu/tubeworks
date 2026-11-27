using System;
using System.Collections.Generic;
using System.Linq;
using Macad.Occt;

namespace Tube.Cad
{
    internal sealed class AffineTrimSide
    {
        internal readonly TrimEdge Edge;
        // Axis0: unchanged basis/shared parameter;1:horizontal UV;2:vertical UV.
        internal readonly int Axis, Sign, Orientation;
        internal readonly double Constant;
        internal readonly ExactTrimParameter Origin, First, Last;
        internal AffineTrimSide(TrimEdge edge)
        {
            Edge = edge;
            int axis = 0, sign = 1; double constant = 0; ExactTrimParameter origin = default;
            void Inspect(Geom2d_Curve curve, int depth)
            {
                if (curve == null || depth > 16) throw new BoundUnavailable("Absent/recursive affine trim basis.");
                if (curve is Geom2d_TrimmedCurve t)
                {
                    if (edge.First < t.FirstParameter() || edge.Last > t.LastParameter()) throw new BoundUnavailable("Affine trim wrapper does not contain its actual range.");
                    using var basis = t.BasisCurve(); Inspect(basis, depth + 1); return;
                }
                if (!(curve is Geom2d_Line line)) return;
                var p = line.Position();
                if (p.Direction.Y.Equals(0.0) && Math.Abs(p.Direction.X).Equals(1.0))
                { axis = 1; sign = (int)p.Direction.X; constant = p.Location.Y; origin = ExactTrimParameter.From(p.Location.X); }
                else if (p.Direction.X.Equals(0.0) && Math.Abs(p.Direction.Y).Equals(1.0))
                { axis = 2; sign = (int)p.Direction.Y; constant = p.Location.X; origin = ExactTrimParameter.From(p.Location.Y); }
            }
            Inspect(edge.Curve, 0); Axis = axis; Sign = sign; Constant = constant; Origin = origin;
            var first = Coordinate(edge.First); var last = Coordinate(edge.Last);
            First = first.CompareTo(last) < 0 ? first : last; Last = first.CompareTo(last) < 0 ? last : first;
            Orientation = (edge.Edge.Orientation() == TopAbs_Orientation.FORWARD ? 1 : -1) * Sign;
        }
        internal ExactTrimParameter Coordinate(double t) => Origin + ExactTrimParameter.From(t).Signed(Sign);
        internal ExactTrimParameter Parameter(ExactTrimParameter q) => (q - Origin).Signed(Sign);
        internal bool Same(AffineTrimSide other) => Axis == other.Axis && Orientation == other.Orientation
            && (Axis == 0 ? TrimSpanCorrespondence.SameBase(Edge.Curve, Edge.First, Edge.Last, other.Edge.Curve, other.Edge.First, other.Edge.Last)
                : Constant.Equals(other.Constant));
    }
    internal readonly struct AffineTrimSpan
    {
        internal readonly AffineTrimSide A, B;
        internal readonly ExactTrimParameter First, Last;
        internal AffineTrimSpan(AffineTrimSide a, AffineTrimSide b, ExactTrimParameter first, ExactTrimParameter last)
        { A = a; B = b; First = first; Last = last; }
    }
    internal sealed class ManagedAffineTrimSide
    {
        internal readonly ManagedTrimEdge Edge;
        internal readonly int Axis, Sign, Orientation;
        internal readonly double Constant;
        internal readonly ExactTrimParameter Origin, First, Last;
        internal ManagedAffineTrimSide(ManagedTrimEdge edge)
        {
            Edge = edge;
            int axis = 0, sign = 1; double constant = 0; ExactTrimParameter origin = default;
            void Inspect(ManagedPcurve curve, int depth)
            {
                if (curve == null || depth > 16 || curve.Kind == ManagedPcurveKind.MaxDepthExceeded)
                    throw new BoundUnavailable("Absent/recursive affine trim basis.");
                if (curve.Kind == ManagedPcurveKind.Trimmed)
                {
                    if (edge.First < curve.WrapperFirst || edge.Last > curve.WrapperLast)
                        throw new BoundUnavailable("Affine trim wrapper does not contain its actual range.");
                    Inspect(curve.Basis, depth + 1); return;
                }
                if (curve.Kind != ManagedPcurveKind.Line) return;
                var p = curve.LinePosition;
                if (p.Direction.Y.Equals(0.0) && Math.Abs(p.Direction.X).Equals(1.0))
                { axis = 1; sign = (int)p.Direction.X; constant = p.Location.Y; origin = ExactTrimParameter.From(p.Location.X); }
                else if (p.Direction.X.Equals(0.0) && Math.Abs(p.Direction.Y).Equals(1.0))
                { axis = 2; sign = (int)p.Direction.Y; constant = p.Location.X; origin = ExactTrimParameter.From(p.Location.Y); }
            }
            Inspect(edge.Curve, 0); Axis = axis; Sign = sign; Constant = constant; Origin = origin;
            var first = Coordinate(edge.First); var last = Coordinate(edge.Last);
            First = first.CompareTo(last) < 0 ? first : last; Last = first.CompareTo(last) < 0 ? last : first;
            Orientation = (edge.EdgeOrientation == TopAbs_Orientation.FORWARD ? 1 : -1) * Sign;
        }
        internal ExactTrimParameter Coordinate(double t) => Origin + ExactTrimParameter.From(t).Signed(Sign);
        internal ExactTrimParameter Parameter(ExactTrimParameter q) => (q - Origin).Signed(Sign);
        internal bool Same(ManagedAffineTrimSide other) => Axis == other.Axis && Orientation == other.Orientation
            && (Axis == 0 ? TrimSpanCorrespondence.SameBase(Edge.Curve, Edge.First, Edge.Last, other.Edge.Curve, other.Edge.First, other.Edge.Last)
                : Constant.Equals(other.Constant));
    }
    internal readonly struct ManagedAffineTrimSpan
    {
        internal readonly ManagedAffineTrimSide A, B;
        internal readonly ExactTrimParameter First, Last;
        internal ManagedAffineTrimSpan(ManagedAffineTrimSide a, ManagedAffineTrimSide b, ExactTrimParameter first, ExactTrimParameter last)
        { A = a; B = b; First = first; Last = last; }
    }
    internal static class AffineTrimCorrespondence
    {
        internal static List<AffineTrimSpan> Match(FaceTrims a, FaceTrims b)
        {
            if (a.Loops.Count != b.Loops.Count || a.Loops.Sum(l => l.Edges.Count) + b.Loops.Sum(l => l.Edges.Count) > 4096)
                throw new BoundUnavailable("Affine correspondence requires equal loop counts and at most4096edge occurrences.");
            var result = new List<AffineTrimSpan>(); var used = new HashSet<int>(); long work = 0;
            foreach (var loop in a.Loops)
            {
                var matches = new List<(int index, List<AffineTrimSpan> spans)>(); string reason = null;
                for (int i = 0; i < b.Loops.Count; i++)
                {
                    var target = b.Loops[i];
                    if (used.Contains(i) || loop.Outer != target.Outer || loop.Orientation != target.Orientation) continue;
                    try { matches.Add((i, MatchLoop(loop, target, ref work))); }
                    catch (BoundUnavailable e) { reason ??= e.Message; if (work > 1048576) throw; }
                }
                if (matches.Count != 1) throw new BoundUnavailable("Exact affine loop correspondence unresolved: " + (reason ?? "no unique role/orientation counterpart"));
                used.Add(matches[0].index); result.AddRange(matches[0].spans);
            }
            if (used.Count != b.Loops.Count) throw new BoundUnavailable("Affine correspondence leaves an uncovered target loop.");
            return result;
        }
        private static List<AffineTrimSpan> MatchLoop(TrimLoop a, TrimLoop b, ref long work)
        {
            foreach (var e in a.Edges.Concat(b.Edges))
                if (!e.ProjectionAudited || !double.IsFinite(e.First) || !double.IsFinite(e.Last) || e.First >= e.Last
                    || e.Edge.Orientation() != TopAbs_Orientation.FORWARD && e.Edge.Orientation() != TopAbs_Orientation.REVERSED)
                    throw new BoundUnavailable("Affine restrictions require audited projections and finite positive oriented ranges.");
            var pendingA = new HashSet<AffineTrimSide>(a.Edges.Select(e => new AffineTrimSide(e)));
            var pendingB = new HashSet<AffineTrimSide>(b.Edges.Select(e => new AffineTrimSide(e)));
            var result = new List<AffineTrimSpan>();
            while (pendingA.Count > 0)
            {
                var representative = pendingA.First(); work += pendingA.Count + pendingB.Count;
                if (work > 1048576) throw new BoundUnavailable("Affine trim comparison work guard exceeded.");
                var aa = pendingA.Where(representative.Same).ToArray(); var bb = pendingB.Where(representative.Same).ToArray();
                if (bb.Length == 0) throw new BoundUnavailable("No exact oriented affine base/chart counterpart; changed coefficient, seam, chart or unsupported reparameterization.");
                var ends = aa.Concat(bb).SelectMany(e => new[] { e.First, e.Last }).Distinct().OrderBy(t => t).ToArray();
                for (int k = 1; k < ends.Length; k++)
                {
                    var f = ends[k - 1]; var l = ends[k]; work += aa.Length + bb.Length;
                    if (work > 1048576) throw new BoundUnavailable("Affine trim interval work guard exceeded.");
                    bool Covers(AffineTrimSide e) => e.First.CompareTo(f) <= 0 && e.Last.CompareTo(l) >= 0;
                    var x = aa.Where(Covers).ToArray(); var y = bb.Where(Covers).ToArray();
                    if (x.Length == 0 && y.Length == 0) continue;
                    if (x.Length != 1 || y.Length != 1) throw new BoundUnavailable("Exact affine coverage gap/overlap: source=" + x.Length + ",target=" + y.Length + ",q=[" + f + "," + l + "]; no epsilon closure.");
                    result.Add(new AffineTrimSpan(x[0], y[0], f, l));
                }
                foreach (var e in aa) pendingA.Remove(e); foreach (var e in bb) pendingB.Remove(e);
            }
            if (pendingB.Count > 0 || result.Count == 0) throw new BoundUnavailable("Affine restrictions leave an uncovered target base.");
            return result;
        }
        internal static List<ManagedAffineTrimSpan> Match(ManagedFaceTrims a, ManagedFaceTrims b)
        {
            if (a.Loops.Length != b.Loops.Length || a.AllEdges.Length + b.AllEdges.Length > 4096)
                throw new BoundUnavailable("Affine correspondence requires equal loop counts and at most4096edge occurrences.");
            var result = new List<ManagedAffineTrimSpan>(); var used = new HashSet<int>(); long work = 0;
            foreach (var loop in a.Loops)
            {
                var matches = new List<(int index, List<ManagedAffineTrimSpan> spans)>(); string reason = null;
                for (int i = 0; i < b.Loops.Length; i++)
                {
                    var target = b.Loops[i];
                    if (used.Contains(i) || loop.Outer != target.Outer || loop.Orientation != target.Orientation) continue;
                    try { matches.Add((i, MatchLoop(loop, target, ref work))); }
                    catch (BoundUnavailable e) { reason ??= e.Message; if (work > 1048576) throw; }
                }
                if (matches.Count != 1) throw new BoundUnavailable("Exact affine loop correspondence unresolved: " + (reason ?? "no unique role/orientation counterpart"));
                used.Add(matches[0].index); result.AddRange(matches[0].spans);
            }
            if (used.Count != b.Loops.Length) throw new BoundUnavailable("Affine correspondence leaves an uncovered target loop.");
            return result;
        }
        private static List<ManagedAffineTrimSpan> MatchLoop(ManagedTrimLoop a, ManagedTrimLoop b, ref long work)
        {
            foreach (var e in a.Edges.Concat(b.Edges))
                if (!e.ProjectionAudited || !double.IsFinite(e.First) || !double.IsFinite(e.Last) || e.First >= e.Last
                    || e.EdgeOrientation != TopAbs_Orientation.FORWARD && e.EdgeOrientation != TopAbs_Orientation.REVERSED)
                    throw new BoundUnavailable("Affine restrictions require audited projections and finite positive oriented ranges.");
            var pendingA = new HashSet<ManagedAffineTrimSide>(a.Edges.Select(e => new ManagedAffineTrimSide(e)));
            var pendingB = new HashSet<ManagedAffineTrimSide>(b.Edges.Select(e => new ManagedAffineTrimSide(e)));
            var result = new List<ManagedAffineTrimSpan>();
            while (pendingA.Count > 0)
            {
                var representative = pendingA.First(); work += pendingA.Count + pendingB.Count;
                if (work > 1048576) throw new BoundUnavailable("Affine trim comparison work guard exceeded.");
                var aa = pendingA.Where(representative.Same).ToArray(); var bb = pendingB.Where(representative.Same).ToArray();
                if (bb.Length == 0) throw new BoundUnavailable("No exact oriented affine base/chart counterpart; changed coefficient, seam, chart or unsupported reparameterization.");
                var ends = aa.Concat(bb).SelectMany(e => new[] { e.First, e.Last }).Distinct().OrderBy(t => t).ToArray();
                for (int k = 1; k < ends.Length; k++)
                {
                    var f = ends[k - 1]; var l = ends[k]; work += aa.Length + bb.Length;
                    if (work > 1048576) throw new BoundUnavailable("Affine trim interval work guard exceeded.");
                    bool Covers(ManagedAffineTrimSide e) => e.First.CompareTo(f) <= 0 && e.Last.CompareTo(l) >= 0;
                    var x = aa.Where(Covers).ToArray(); var y = bb.Where(Covers).ToArray();
                    if (x.Length == 0 && y.Length == 0) continue;
                    if (x.Length != 1 || y.Length != 1) throw new BoundUnavailable("Exact affine coverage gap/overlap: source=" + x.Length + ",target=" + y.Length + ",q=[" + f + "," + l + "]; no epsilon closure.");
                    result.Add(new ManagedAffineTrimSpan(x[0], y[0], f, l));
                }
                foreach (var e in aa) pendingA.Remove(e); foreach (var e in bb) pendingB.Remove(e);
            }
            if (pendingB.Count > 0 || result.Count == 0) throw new BoundUnavailable("Affine restrictions leave an uncovered target base.");
            return result;
        }
    }
}
