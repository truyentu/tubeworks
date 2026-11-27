using System;
using System.Collections.Generic;
using System.Linq;
using Macad.Occt;
using Tube.Domain;

namespace Tube.Cad
{
    internal sealed class TrimReferenceCycleReport
    {
        public string MethodVersion => "p11g-exact-reference-cycle-1";
        public string ReferenceScope => "Closure of nonzero-winding UV set of stored oriented pcurves with exact straight endpoint connectors; excludes native material,3Dtrims and reference cost";
        public bool Complete { get; internal set; }
        public string Reason { get; internal set; }
        public int SourceLoops { get; internal set; }
        public int OutputLoops { get; internal set; }
        public int MatchedLoops { get; internal set; }
        public int SourceOccurrences { get; internal set; }
        public int OutputOccurrences { get; internal set; }
        public int SourceNonzeroConnectors { get; internal set; }
        public int OutputNonzeroConnectors { get; internal set; }
        public long Work { get; internal set; }
        public double? ReferenceUvIdentityUpper => Complete ? 0 : (double?)null;
        public double? ReferenceMaterialUpperMm { get; internal set; }
        public string SupportBoundReason { get; internal set; }
        public double? NativeReferenceCostUpperMm => null;
        public bool RepairApplied => false;
        public bool GeometryCertified => false;
    }
    internal static class TrimReferenceCycles
    {
        internal sealed class Segment
        {
            internal ExactUv A, B;
            internal int DifferenceSign;
        }
        internal sealed class Arc
        {
            internal TrimEdge Edge;
            internal int Direction;
        }
        internal sealed class Loop
        {
            internal bool Outer;
            internal TopAbs_Orientation Orientation;
            internal readonly List<Segment> Lines = new List<Segment>();
            internal readonly List<Arc> Arcs = new List<Arc>();
            internal readonly List<TrimEdge> Ordered = new List<TrimEdge>();
            internal int NonzeroConnectors, Occurrences;
        }
        internal sealed class ManagedArc
        {
            internal ManagedTrimEdge Edge;
            internal int Direction;
        }
        internal sealed class ManagedLoop
        {
            internal bool Outer;
            internal TopAbs_Orientation Orientation;
            internal readonly List<Segment> Lines = new List<Segment>();
            internal readonly List<ManagedArc> Arcs = new List<ManagedArc>();
            internal readonly List<ManagedTrimEdge> Ordered = new List<ManagedTrimEdge>();
            internal int NonzeroConnectors, Occurrences;
        }
        internal static void Charge(ref long work, long amount = 1)
        { work += amount; if (work > 1048576) throw new BoundUnavailable("Exact reference cycle comparison work guard."); }
        internal static TrimReferenceCycleReport Compare(TopoDS_Face source, TopoDS_Face output, StationedTransform transform)
        {
            var report = new TrimReferenceCycleReport(); long work = 0;
            try
            {
                if (source.Orientation() != output.Orientation()) throw new BoundUnavailable("Reference cycle face orientation differs.");
                using var al = new TopLoc_Location(); using var bl = new TopLoc_Location();
                using var a = BRep_Tool.Surface(source, al); using var b = BRep_Tool.Surface(output, bl);
                if (!al.IsIdentity() || !bl.IsIdentity()) throw new BoundUnavailable("Reference cycle support placement unaudited.");
                using var at = new FaceTrims(source, a); using var bt = new FaceTrims(output, b);
                var aa = Read(source, at, ref work); var bb = Read(output, bt, ref work);
                report.SourceLoops = aa.Count; report.OutputLoops = bb.Count;
                report.SourceOccurrences = aa.Sum(x => x.Occurrences); report.OutputOccurrences = bb.Sum(x => x.Occurrences);
                report.SourceNonzeroConnectors = aa.Sum(x => x.NonzeroConnectors); report.OutputNonzeroConnectors = bb.Sum(x => x.NonzeroConnectors);
                if (aa.Count != bb.Count) throw new BoundUnavailable("Reference cycle loop count differs; no missing-hole equivalence.");
                var used = new HashSet<int>();
                foreach (var loop in aa)
                {
                    var matches = new List<int>(); string reason = null;
                    for (int i = 0; i < bb.Count; i++)
                    {
                        Charge(ref work);
                        if (used.Contains(i) || loop.Outer != bb[i].Outer || loop.Orientation != bb[i].Orientation) continue;
                        try { Equal(loop, bb[i], ref work); matches.Add(i); }
                        catch (BoundUnavailable e) { reason ??= e.Message; if (work > 1048576) throw; }
                    }
                    if (matches.Count != 1) throw new BoundUnavailable("Exact closed reference loop not uniquely matched: " + (reason ?? "role/orientation/ambiguity"));
                    used.Add(matches[0]); report.MatchedLoops++;
                }
                if (used.Count != bb.Count) throw new BoundUnavailable("Uncovered reference output loop.");
                report.Complete = true;
                try
                {
                    report.ReferenceMaterialUpperMm = RepresentationBounds.Surface(a, b, UvEnclosure.Hull(at.Box, bt.Box), new BoundPose(transform));
                }
                catch (BoundUnavailable e) { report.SupportBoundReason = e.Message; }
            }
            catch (BoundUnavailable e) { report.Reason = e.Message; }
            report.Work = work; return report;
        }
        internal static List<Loop> Read(TopoDS_Face face, FaceTrims trims, ref long work, bool allowGeneratedPlanarReference = false)
        {
            var result = new List<Loop>(); var wires = PartitionTopology.Children(face); int total = 0;
            try
            {
                if (wires.Count != trims.Loops.Count || wires.Count == 0 || wires.Count > 4096) throw new BoundUnavailable("Reference wire coverage/work guard.");
                using var outer = BRepTools.OuterWire(face);
                foreach (var child in wires)
                {
                    if (child.ShapeType() != TopAbs_ShapeEnum.WIRE) throw new BoundUnavailable("Non-wire reference face child.");
                    using var wire = child.ToWire(); var children = PartitionTopology.Children(wire);
                    var ordered = new List<TrimEdge>(); var used = new HashSet<int>();
                    var loop = new Loop { Outer = child.IsSame(outer), Orientation = child.Orientation() };
                    try
                    {
                        if (children.Count == 0 || (total += children.Count) > 4096) throw new BoundUnavailable("Reference edge occurrence guard.");
                        using (var explorer = new BRepTools_WireExplorer(wire, face))
                        for (; explorer.More(); explorer.Next())
                        {
                            Charge(ref work, children.Count);
                            using var edge = explorer.Current();
                            var hits = Enumerable.Range(0, children.Count).Where(i => !used.Contains(i) && edge.IsEqual(children[i])).ToArray();
                            if (hits.Length != 1) throw new BoundUnavailable("Reference traversal lacks unique oriented occurrence.");
                            used.Add(hits[0]);
                            var candidates = trims.Loops.SelectMany(l => l.Edges).Where(e => e.Edge.IsEqual(edge)).ToArray();
                            if (candidates.Length != 1) throw new BoundUnavailable("Ambiguous reference pcurve occurrence.");
                            var trim = candidates[0];
                            TrimSpanBounds.RequireEndpointCoverage(edge);
                            if (!trim.ProjectionStored && !allowGeneratedPlanarReference || !double.IsFinite(trim.First) || !double.IsFinite(trim.Last) || trim.First >= trim.Last || BRep_Tool.Degenerated(edge)
                                || edge.Orientation() != TopAbs_Orientation.FORWARD && edge.Orientation() != TopAbs_Orientation.REVERSED)
                                throw new BoundUnavailable("Reference requires stored finite positive oriented pcurve restrictions.");
                            ordered.Add(trim);
                        }
                        if (used.Count != children.Count) throw new BoundUnavailable("Incomplete reference wire traversal.");
                        var starts = new List<ExactUv>(); var ends = new List<ExactUv>();
                        foreach (var trim in ordered)
                        {
                            bool forward = trim.Edge.Orientation() == TopAbs_Orientation.FORWARD;
                            var first = ExactUvEndpoint.Evaluate(trim.Curve, trim.First); var last = ExactUvEndpoint.Evaluate(trim.Curve, trim.Last);
                            starts.Add(forward ? first : last); ends.Add(forward ? last : first);
                            if (IsLine(trim.Curve)) loop.Lines.Add(new Segment { A = starts.Last(), B = ends.Last() });
                            else loop.Arcs.Add(new Arc { Edge = trim, Direction = forward ? 1 : -1 });
                        }
                        for (int i = 0; i < ordered.Count; i++)
                        {
                            int next = (i + 1) % ordered.Count;
                            using var end = TopExp.LastVertex(ordered[i].Edge, true); using var start = TopExp.FirstVertex(ordered[next].Edge, true);
                            if (end == null || start == null || end.IsNull() || start.IsNull() || !end.IsSame(start)) throw new BoundUnavailable("Reference topology has no identical shared closure vertex.");
                            if (!ends[i].Equals(starts[next])) { loop.Lines.Add(new Segment { A = ends[i], B = starts[next] }); loop.NonzeroConnectors++; }
                        }
                        loop.Occurrences = ordered.Count; result.Add(loop);
                        loop.Ordered.AddRange(ordered);
                    }
                    finally { PartitionTopology.Dispose(children); }
                }
                if (result.Count(l => l.Outer) != 1) throw new BoundUnavailable("Reference requires unique outer loop.");
            }
            finally { PartitionTopology.Dispose(wires); }
            return result;
        }
        private static bool IsLine(Geom2d_Curve curve, int depth = 0)
        {
            if (depth > 16) throw new BoundUnavailable("Recursive reference basis.");
            if (curve is Geom2d_TrimmedCurve wrapper) { using var basis = wrapper.BasisCurve(); return IsLine(basis, depth + 1); }
            return curve is Geom2d_Line;
        }
        private static void Equal(Loop a, Loop b, ref long work)
        {
            RequireSameNonlinear(a, b, ref work);
            EqualLines(a,b,ref work);
        }
        internal static void RequireSameNonlinear(Loop a, Loop b, ref long work)
        {
            var pending = a.Arcs.Select(x => (arc: x, sign: 1)).Concat(b.Arcs.Select(x => (arc: x, sign: -1))).ToList();
            while (pending.Count > 0)
            {
                var seed = pending[0].arc.Edge; Charge(ref work, pending.Count);
                var group = pending.Where(x => TrimSpanCorrespondence.SameBase(seed.Curve, seed.First, seed.Last, x.arc.Edge.Curve, x.arc.Edge.First, x.arc.Edge.Last)).ToList();
                if (group.Count == 0) throw new BoundUnavailable("Exact nonlinear reference basis cannot establish its own identity.");
                var ends = group.SelectMany(x => new[] { x.arc.Edge.First, x.arc.Edge.Last }).Distinct().OrderBy(x => x).ToArray();
                for (int i = 1; i < ends.Length; i++)
                {
                    Charge(ref work, group.Count);
                    if (group.Where(x => x.arc.Edge.First <= ends[i - 1] && x.arc.Edge.Last >= ends[i]).Sum(x => x.sign * x.arc.Direction) != 0)
                        throw new BoundUnavailable("Nonzero exact nonlinear reference-cycle coverage.");
                }
                foreach (var x in group) pending.Remove(x);
            }
        }
        private static void EqualLines(Loop a, Loop b, ref long work)
        {
            var lines = a.Lines.Select(x => new Segment { A = x.A, B = x.B, DifferenceSign = 1 })
                .Concat(b.Lines.Select(x => new Segment { A = x.A, B = x.B, DifferenceSign = -1 })).Where(x => !x.A.Equals(x.B)).ToList();
            while (lines.Count > 0)
            {
                var seed = lines[0]; var delta = seed.B - seed.A; Charge(ref work, lines.Count);
                var group = lines.Where(x => delta.Cross(x.B - x.A).IsZero && delta.Cross(x.A - seed.A).IsZero).ToList();
                bool u = !delta.U.IsZero; ExactRational Q(ExactUv point) => u ? point.U : point.V;
                var intervals = group.Select(x => { var f = Q(x.A); var l = Q(x.B); int direction = f.CompareTo(l);
                    return (first: direction < 0 ? f : l, last: direction < 0 ? l : f, sign: -direction * x.DifferenceSign); }).ToArray();
                var ends = intervals.SelectMany(x => new[] { x.first, x.last }).Distinct().OrderBy(x => x).ToArray();
                for (int i = 1; i < ends.Length; i++)
                {
                    Charge(ref work, intervals.Length);
                    int coverage = intervals.Where(x => x.first.CompareTo(ends[i - 1]) <= 0 && x.last.CompareTo(ends[i]) >= 0).Sum(x => x.sign);
                    if (coverage != 0) throw new BoundUnavailable("Nonzero exact linear reference-cycle coverage; changed chart/base, sliver or winding.");
                }
                foreach (var x in group) lines.Remove(x);
            }
        }
        internal static TrimReferenceCycleReport Compare(ManagedFaceSnapshot source, ManagedFaceSnapshot output, StationedTransform transform)
        {
            var report = new TrimReferenceCycleReport(); long work = 0;
            try
            {
                if (source.Orientation != output.Orientation) throw new BoundUnavailable("Reference cycle face orientation differs.");
                if (!source.HasIdentitySurface || !output.HasIdentitySurface) throw new BoundUnavailable("Reference cycle support placement unaudited.");
                var at = source.RequireTrims(); var bt = output.RequireTrims();
                var aa = Read(source, at, ref work); var bb = Read(output, bt, ref work);
                report.SourceLoops = aa.Count; report.OutputLoops = bb.Count;
                report.SourceOccurrences = aa.Sum(x => x.Occurrences); report.OutputOccurrences = bb.Sum(x => x.Occurrences);
                report.SourceNonzeroConnectors = aa.Sum(x => x.NonzeroConnectors); report.OutputNonzeroConnectors = bb.Sum(x => x.NonzeroConnectors);
                if (aa.Count != bb.Count) throw new BoundUnavailable("Reference cycle loop count differs; no missing-hole equivalence.");
                var used = new HashSet<int>();
                foreach (var loop in aa)
                {
                    var matches = new List<int>(); string reason = null;
                    for (int i = 0; i < bb.Count; i++)
                    {
                        Charge(ref work);
                        if (used.Contains(i) || loop.Outer != bb[i].Outer || loop.Orientation != bb[i].Orientation) continue;
                        try { Equal(loop, bb[i], ref work); matches.Add(i); }
                        catch (BoundUnavailable e) { reason ??= e.Message; if (work > 1048576) throw; }
                    }
                    if (matches.Count != 1) throw new BoundUnavailable("Exact closed reference loop not uniquely matched: " + (reason ?? "role/orientation/ambiguity"));
                    used.Add(matches[0]); report.MatchedLoops++;
                }
                if (used.Count != bb.Count) throw new BoundUnavailable("Uncovered reference output loop.");
                report.Complete = true;
                try
                {
                    report.ReferenceMaterialUpperMm = RepresentationBounds.Surface(source.Surface, output.Surface, UvEnclosure.Hull(at.Box, bt.Box), new BoundPose(transform));
                }
                catch (BoundUnavailable e) { report.SupportBoundReason = e.Message; }
            }
            catch (BoundUnavailable e) { report.Reason = e.Message; }
            report.Work = work; return report;
        }
        internal static List<ManagedLoop> Read(ManagedFaceSnapshot face, ManagedFaceTrims trims, ref long work, bool allowGeneratedPlanarReference = false)
        {
            var result = new List<ManagedLoop>(); int total = 0;
            if (face.RawWireCount != trims.Loops.Length || face.RawWireCount == 0 || face.RawWireCount > 4096)
                throw new BoundUnavailable("Reference wire coverage/work guard.");
            foreach (var wire in face.Wires)
            {
                if (!wire.IsWireShape) throw new BoundUnavailable("Non-wire reference face child.");
                if (wire.ChildrenCount == 0 || (total += wire.ChildrenCount) > 4096)
                    throw new BoundUnavailable("Reference edge occurrence guard.");
                var ordered = new List<ManagedTrimEdge>(wire.ChildrenCount);
                var orderedSteps = new List<ManagedExplorerStep>(wire.ChildrenCount);
                var used = new HashSet<int>();
                var loop = new ManagedLoop { Outer = wire.IsOuter, Orientation = wire.Orientation };
                foreach (var step in wire.Steps)
                {
                    Charge(ref work, wire.ChildrenCount);
                    var hits = step.MatchingChildIndices.Where(i => !used.Contains(i)).ToArray();
                    if (hits.Length != 1) throw new BoundUnavailable("Reference traversal lacks unique oriented occurrence.");
                    used.Add(hits[0]);
                    if (step.MatchingTrimEdgeIndices.Length != 1) throw new BoundUnavailable("Ambiguous reference pcurve occurrence.");
                    var trim = trims.AllEdges[step.MatchingTrimEdgeIndices[0]];
                    trim.RequireEndpointCoverage();
                    if (!trim.ProjectionStored && !allowGeneratedPlanarReference || !double.IsFinite(trim.First) || !double.IsFinite(trim.Last) || trim.First >= trim.Last || trim.IsDegenerated
                        || trim.EdgeOrientation != TopAbs_Orientation.FORWARD && trim.EdgeOrientation != TopAbs_Orientation.REVERSED)
                        throw new BoundUnavailable("Reference requires stored finite positive oriented pcurve restrictions.");
                    ordered.Add(trim);
                    orderedSteps.Add(step);
                }
                if (used.Count != wire.ChildrenCount) throw new BoundUnavailable("Incomplete reference wire traversal.");
                var starts = new List<ExactUv>(ordered.Count); var ends = new List<ExactUv>(ordered.Count);
                foreach (var trim in ordered)
                {
                    bool forward = trim.EdgeOrientation == TopAbs_Orientation.FORWARD;
                    var first = trim.EvaluateExactEndpoint(trim.First); var last = trim.EvaluateExactEndpoint(trim.Last);
                    starts.Add(forward ? first : last); ends.Add(forward ? last : first);
                    if (IsLine(trim.Curve)) loop.Lines.Add(new Segment { A = starts.Last(), B = ends.Last() });
                    else loop.Arcs.Add(new ManagedArc { Edge = trim, Direction = forward ? 1 : -1 });
                }
                for (int i = 0; i < ordered.Count; i++)
                {
                    int next = (i + 1) % ordered.Count;
                    if (orderedSteps[i].OrientedLastVertexId <= 0 || orderedSteps[next].OrientedFirstVertexId <= 0
                        || orderedSteps[i].OrientedLastVertexId != orderedSteps[next].OrientedFirstVertexId)
                        throw new BoundUnavailable("Reference topology has no identical shared closure vertex.");
                    if (!ends[i].Equals(starts[next])) { loop.Lines.Add(new Segment { A = ends[i], B = starts[next] }); loop.NonzeroConnectors++; }
                }
                loop.Occurrences = ordered.Count; result.Add(loop);
                loop.Ordered.AddRange(ordered);
            }
            if (result.Count(l => l.Outer) != 1) throw new BoundUnavailable("Reference requires unique outer loop.");
            return result;
        }
        private static bool IsLine(ManagedPcurve curve, int depth = 0)
        {
            if (depth > 16 || curve.Kind == ManagedPcurveKind.MaxDepthExceeded) throw new BoundUnavailable("Recursive reference basis.");
            if (curve.Kind == ManagedPcurveKind.Trimmed) return IsLine(curve.Basis, depth + 1);
            return curve.Kind == ManagedPcurveKind.Line;
        }
        private static void Equal(ManagedLoop a, ManagedLoop b, ref long work)
        {
            RequireSameNonlinear(a, b, ref work);
            EqualLinesCore(a.Lines, b.Lines, ref work);
        }
        internal static void RequireSameNonlinear(ManagedLoop a, ManagedLoop b, ref long work)
        {
            var pending = a.Arcs.Select(x => (arc: x, sign: 1)).Concat(b.Arcs.Select(x => (arc: x, sign: -1))).ToList();
            while (pending.Count > 0)
            {
                var seed = pending[0].arc.Edge; Charge(ref work, pending.Count);
                var group = pending.Where(x => TrimSpanCorrespondence.SameBase(seed.Curve, seed.First, seed.Last, x.arc.Edge.Curve, x.arc.Edge.First, x.arc.Edge.Last)).ToList();
                if (group.Count == 0) throw new BoundUnavailable("Exact nonlinear reference basis cannot establish its own identity.");
                var ends = group.SelectMany(x => new[] { x.arc.Edge.First, x.arc.Edge.Last }).Distinct().OrderBy(x => x).ToArray();
                for (int i = 1; i < ends.Length; i++)
                {
                    Charge(ref work, group.Count);
                    if (group.Where(x => x.arc.Edge.First <= ends[i - 1] && x.arc.Edge.Last >= ends[i]).Sum(x => x.sign * x.arc.Direction) != 0)
                        throw new BoundUnavailable("Nonzero exact nonlinear reference-cycle coverage.");
                }
                foreach (var x in group) pending.Remove(x);
            }
        }
        private static void EqualLinesCore(List<Segment> aLines, List<Segment> bLines, ref long work)
        {
            var lines = aLines.Select(x => new Segment { A = x.A, B = x.B, DifferenceSign = 1 })
                .Concat(bLines.Select(x => new Segment { A = x.A, B = x.B, DifferenceSign = -1 })).Where(x => !x.A.Equals(x.B)).ToList();
            while (lines.Count > 0)
            {
                var seed = lines[0]; var delta = seed.B - seed.A; Charge(ref work, lines.Count);
                var group = lines.Where(x => delta.Cross(x.B - x.A).IsZero && delta.Cross(x.A - seed.A).IsZero).ToList();
                bool u = !delta.U.IsZero; ExactRational Q(ExactUv point) => u ? point.U : point.V;
                var intervals = group.Select(x => { var f = Q(x.A); var l = Q(x.B); int direction = f.CompareTo(l);
                    return (first: direction < 0 ? f : l, last: direction < 0 ? l : f, sign: -direction * x.DifferenceSign); }).ToArray();
                var ends = intervals.SelectMany(x => new[] { x.first, x.last }).Distinct().OrderBy(x => x).ToArray();
                for (int i = 1; i < ends.Length; i++)
                {
                    Charge(ref work, intervals.Length);
                    int coverage = intervals.Where(x => x.first.CompareTo(ends[i - 1]) <= 0 && x.last.CompareTo(ends[i]) >= 0).Sum(x => x.sign);
                    if (coverage != 0) throw new BoundUnavailable("Nonzero exact linear reference-cycle coverage; changed chart/base, sliver or winding.");
                }
                foreach (var x in group) lines.Remove(x);
            }
        }
    }
}
