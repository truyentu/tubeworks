using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Macad.Occt;
using Tube.Domain;

namespace Tube.Cad
{
    public static class BoundedFaceComparer
    {
        public static BoundedFaceComparison Compare(TopoDS_Face source, TopoDS_Face output, StationedTransform sourceToStraight, string region = "face", string kind = "Boundary")
        {
            if (source == null || output == null || sourceToStraight == null) throw new ArgumentNullException();
            var srcSnap = ManagedFaceSnapshot.Capture(source);
            var outSnap = ManagedFaceSnapshot.Capture(output);
            return CompareManaged(srcSnap, outSnap, sourceToStraight, region, kind);
        }

        internal static BoundedFaceComparison CompareManaged(
            ManagedFaceSnapshot source,
            ManagedFaceSnapshot output,
            StationedTransform sourceToStraight,
            string region = "face",
            string kind = "Boundary",
            CancellationToken cancellation = default)
        {
            if (source == null || output == null || sourceToStraight == null) throw new ArgumentNullException();
            cancellation.ThrowIfCancellationRequested();
            var rows = new List<ValidationMetric>();
            var pose = new BoundPose(sourceToStraight);
            if (!source.IsExactValid || !output.IsExactValid || source.Orientation != output.Orientation)
                return new BoundedFaceComparison(new[] { new ValidationMetric("Correspondence", region, 0, 0, "Actual face validity/orientation", "Invalid or oppositely oriented paired face.", true) });

            try
            {
                if (!source.HasIdentitySurface || !output.HasIdentitySurface || source.Surface == null || output.Surface == null)
                    throw new BoundUnavailable("Nonidentity native support placement/absent surface: exact location-chain arithmetic not implemented.");

                var a = source.Surface;
                var b = output.Surface;
                var at = source.RequireTrims();
                var bt = output.RequireTrims();

                AddProjectionRows(rows, at, a, region + "/projection-source-");
                AddProjectionRows(rows, bt, b, region + "/projection-output-");
                if (at.Loops.Length != bt.Loops.Length)
                    return new BoundedFaceComparison(new[] { new ValidationMetric("Correspondence", region, 0, 0, "Required oriented trim-loop correspondence", "Required trim loop added or removed.", true) });

                List<(ManagedTrimEdge a, ManagedTrimEdge b)> pairs = null;
                List<ManagedTrimSpan> spans = null;
                List<ManagedAffineTrimSpan> affine = null;
                string trimReason = null;

                try { pairs = at.Match(bt); }
                catch (BoundUnavailable e) { trimReason = e.Message; }
                if (pairs == null)
                    try { spans = TrimSpanCorrespondence.Match(at, bt); trimReason = null; }
                    catch (BoundUnavailable e) { trimReason += " Exact restriction fallback: " + e.Message; }
                if (pairs == null && spans == null)
                    try { affine = AffineTrimCorrespondence.Match(at, bt); trimReason = null; }
                    catch (BoundUnavailable e) { trimReason += " Affine restriction fallback: " + e.Message; }

                rows.Add(new ValidationMetric("Correspondence", region + "/trim", 0, pairs == null && spans == null && affine == null ? (double?)null : 0,
                    affine != null ? "Exact dyadic axis-line coordinate coverage and effective orientation; unchanged bases elsewhere; same UV chart and unique outer/inner loops"
                    : spans == null ? "Exact oriented UV-loop coefficients, ranges and outer-wire identity" : "Exact unwrapped pcurve bases and complete oriented restriction intervals; unique outer/inner loop correspondence", trimReason));

                if (pairs == null && spans == null && affine == null)
                {
                    cancellation.ThrowIfCancellationRequested();
                    void Closure(ManagedFaceSnapshot face, string side)
                    {
                        var audit = TrimClosureAudit.Analyze(face);
                        rows.Add(new ValidationMetric("TrimClosure", region + "/closure-" + side, 0, audit.MaxConnectorUpperMm,
                            "Continuous lifted virtual UV connector length; complete oriented wire coverage; no material/repair bound", audit.Reason));
                        rows.Add(new ValidationMetric("TrimClosure", region + "/closure-" + side + "/vertex-residual", 0, audit.MaxVertexResidualUpperMm,
                            "Independent pcurve endpoint image versus shared stored vertex; no full-curve/material/repair bound", audit.Reason));
                    }
                    Closure(source, "source");
                    Closure(output, "output");

                    var reference = TrimReferenceCycles.Compare(source, output, sourceToStraight);
                    rows.Add(new ValidationMetric("TrimReferenceDomain", region + "/reference-uv", 0, reference.ReferenceUvIdentityUpper,
                        "Exact per-loop directed-cycle equality after virtual closure; identical nonzero-winding UV reference domains only", reference.Reason));
                    rows.Add(new ValidationMetric("TrimReferenceDomain", region + "/reference-surface", 0, reference.ReferenceMaterialUpperMm,
                        "Two-way support displacement on the identical closed winding reference domain; excludes native material and3Dtrims", reference.Reason ?? reference.SupportBoundReason));
                    rows.Add(new ValidationMetric("TrimReferenceCost", region + "/reference-native-cost", 0, null,
                        "Native toleranced BREP material versus explicit virtual closed winding reference remains unbounded",
                        "Exact reference-cycle equality does not prove a native material-domain adoption or repair cost."));

                    var residual = TrimReferenceBounds.Compare(source, output, sourceToStraight, cancellation);
                    rows.Add(new ValidationMetric("TrimReferenceBound", region + "/reference-bounded", 0, residual.ReferenceMaterialUpperMm,
                        "Exact polygonal winding-difference cover; complete material-segment winding/separation certificates on both sides; outward support and Lipschitz bounds; excludes native cost",
                        residual.Reason));
                    rows.AddRange(ReferenceBudget(region, residual.ReferenceMaterialUpperMm));
                }

                double lower = 0;
                // A lower bound never comes from point-to-point parameter displacement.
                try { lower = Math.Max(PlaneWitness.Lower(a, at, pose, b, false), PlaneWitness.Lower(b, bt, pose, a, true)); }
                catch (BoundUnavailable) { /* No supported separation witness; zero remains a valid lower bound. */ }

                try
                {
                    if (pairs == null && spans == null && affine == null) throw new BoundUnavailable("Two-way trimmed-domain correspondence unresolved: " + trimReason);
                    var upper = RepresentationBounds.Surface(a, b, at.Box, pose);
                    if (lower > upper) throw new BoundUnavailable("Inconsistent independently derived lower/upper bounds.");
                    rows.Add(new ValidationMetric(kind, region + "/surface", lower, upper, "Two-way matched-domain analytic/positive control-net bound; outward binary64 arithmetic"));
                }
                catch (BoundUnavailable e) { rows.Add(new ValidationMetric(kind, region + "/surface", lower, null, "Continuous face bound unavailable", e.Message)); }

                try
                {
                    if (pairs == null && spans == null && affine == null) throw new BoundUnavailable("No complete trim pairing.");
                    double upper = 0;
                    if (spans != null) upper = TrimSpanBounds.Upper(spans, pose);
                    if (affine != null) upper = AffineTrimBounds.Upper(affine, pose);
                    if (pairs != null)
                    {
                        foreach (var pair in pairs)
                        {
                            if (!pair.a.EdgeLocationIsIdentity || !pair.b.EdgeLocationIsIdentity
                                || !pair.a.Curve3dFirst.Equals(pair.b.Curve3dFirst) || !pair.a.Curve3dLast.Equals(pair.b.Curve3dLast))
                                throw new BoundUnavailable("3Dtrim placement or parameter range differs.");
                            upper = Math.Max(upper, RepresentationBounds.Curve(pair.a.Curve3d, pair.b.Curve3d, new BoundInterval(pair.a.Curve3dFirst, pair.a.Curve3dLast), pose));
                            upper = Math.Max(upper, VertexUpper(pair.a, pair.b, true, pose));
                            upper = Math.Max(upper, VertexUpper(pair.a, pair.b, false, pose));
                        }
                    }
                    rows.Add(new ValidationMetric("Boundary", region + "/3d-trims", 0, upper, affine != null
                        ? "Exact coordinate-mapped3Dline/circle coefficients and both-way stored split-endpoint bounds; unchanged restrictions elsewhere; outward arithmetic"
                        : "Two-way matched bounded3Dcurves and stored endpoint vertices; outward coefficient/control-net bounds"));
                }
                catch (BoundUnavailable e) { rows.Add(new ValidationMetric("Boundary", region + "/3d-trims", 0, null, "Continuous3Dtrim bound unavailable", e.Message)); }
            }
            catch (BoundUnavailable e) { rows.Add(new ValidationMetric(kind, region, 0, null, "Continuous representation bound unavailable", e.Message)); }
            return new BoundedFaceComparison(rows);
        }

        private static void AddProjectionRows(List<ValidationMetric> rows, ManagedFaceTrims trims, ManagedSurface surface, string prefix)
        {
            int index = 0;
            foreach (var edge in trims.AllEdges)
            {
                int current = index++;
                if (edge.ProjectionStored) continue;
                try
                {
                    double upper = PlanarProjectionBounds.EdgeUpper(surface, edge);
                    rows.Add(new ValidationMetric("Boundary", prefix + current, 0, upper,
                        "Generated planar pcurve lift versus stored 3D curve: full parameter-corresponded coefficient/control-net residual; does not prove trimmed-domain correspondence"));
                }
                catch (BoundUnavailable e)
                { rows.Add(new ValidationMetric("Boundary", prefix + current, 0, null, "Generated planar projection residual unavailable; domain remains unresolved", e.Message)); }
            }
        }

        private static double VertexUpper(ManagedTrimEdge a, ManagedTrimEdge b, bool first, BoundPose pose)
        {
            bool hasA = first ? a.HasFirstVertex : a.HasLastVertex;
            bool hasB = first ? b.HasFirstVertex : b.HasLastVertex;
            if (!hasA || !hasB) throw new BoundUnavailable("Trim endpoint vertex missing.");
            bool locA = first ? a.FirstVertexIdentityLocation : a.LastVertexIdentityLocation;
            bool locB = first ? b.FirstVertexIdentityLocation : b.LastVertexIdentityLocation;
            if (!locA || !locB) throw new BoundUnavailable("Vertex location-chain arithmetic not audited.");
            var pA = first ? a.FirstVertexPnt : a.LastVertexPnt;
            var pB = first ? b.FirstVertexPnt : b.LastVertexPnt;
            return (pose.Point(BoundVector.From(pA)) - BoundVector.From(pB)).Norm.Hi;
        }
        private static IEnumerable<ValidationMetric> ReferenceBudget(string region, double? displacement)
        {
            string prefix = region + "/reference-budget/";
            var stages = new[]
            {
                new ErrorBudgetStage("source-adoption", prefix + "source-native", prefix + "source-winding", null, 1,
                    "Source native material versus explicit closed winding reference has no adoption bound"),
                new ErrorBudgetStage("reference-change", prefix + "source-winding", prefix + "output-winding", displacement, 1,
                    "Independent two-way closed-reference displacement in the common output coordinate frame"),
                new ErrorBudgetStage("output-adoption", prefix + "output-winding", prefix + "output-native", null, 1,
                    "Output closed winding reference versus native material has no adoption bound")
            };
            foreach (var stage in stages)
                yield return new ValidationMetric("TrimReferenceBudget", prefix + stage.Id, 0, stage.UpperBoundMm,
                    "Separate local reference path: " + stage.SourceReference + " -> " + stage.TargetReference,
                    stage.UpperBoundMm.HasValue ? null : stage.Evidence);
            var path = ErrorBudgetComposer.Compose(new ErrorBudgetPath(prefix + "path", stages[0].SourceReference, stages[2].TargetReference, stages));
            yield return new ValidationMetric("TrimReferenceBudget", path.Region, path.LowerBoundMm, path.UpperBoundMm, path.Method, path.Reason);
        }
    }
    internal sealed class TrimEdge : IDisposable
    {
        internal TopoDS_Edge Edge;
        internal Geom2d_Curve Curve;
        internal double First, Last;
        internal bool ProjectionAudited;
        internal bool ProjectionStored;
        internal UvEnclosure Box;
        public void Dispose() { Curve?.Dispose(); Edge?.Dispose(); }
    }
    internal sealed class TrimLoop
    {
        internal bool Outer;
        internal TopAbs_Orientation Orientation;
        internal readonly List<TrimEdge> Edges = new List<TrimEdge>();
    }
    internal sealed class FaceTrims : IDisposable
    {
        internal readonly List<TrimLoop> Loops = new List<TrimLoop>();
        internal UvEnclosure Box;
        internal FaceTrims(TopoDS_Face face, Geom_Surface surface)
        {
            var wires = PartitionTopology.Children(face); int count = 0;
            try
            {
                using (var outer = BRepTools.OuterWire(face))
                foreach (var wire in wires)
                {
                    if (wire.ShapeType() != TopAbs_ShapeEnum.WIRE || Loops.Count >= 4096) throw new BoundUnavailable("Unsupported face children/complexity.");
                    var loop = new TrimLoop { Outer = wire.IsSame(outer), Orientation = wire.Orientation() }; Loops.Add(loop);
                    var edges = PartitionTopology.Children(wire);
                    try
                    {
                        foreach (var shape in edges)
                        {
                            if (++count > 65536 || shape.ShapeType() != TopAbs_ShapeEnum.EDGE) throw new BoundUnavailable("Unsupported trim children/complexity.");
                            var edge = new TrimEdge { Edge = shape.ToEdge() }; loop.Edges.Add(edge); bool stored = false;
                            edge.Curve = BRep_Tool.CurveOnSurface(edge.Edge, face, ref edge.First, ref edge.Last, ref stored);
                            edge.ProjectionStored = stored;
                            edge.ProjectionAudited = stored || ExactPlanarProjection.Audit(surface, edge.Curve, edge.Edge);
                            edge.Box = RepresentationBounds.Pcurve(edge.Curve, edge.First, edge.Last);
                            Box = count == 1 ? edge.Box : UvEnclosure.Hull(Box, edge.Box);
                        }
                    }
                    finally { PartitionTopology.Dispose(edges); }
                    if (loop.Edges.Count == 0) throw new BoundUnavailable("Empty trim loop.");
                }
                if (Loops.Count == 0 || Loops.Count(l => l.Outer) != 1) throw new BoundUnavailable("No unique outer trim loop.");
            }
            catch { Dispose(); throw; }
            finally { PartitionTopology.Dispose(wires); }
        }
        internal List<(TrimEdge a, TrimEdge b)> Match(FaceTrims other)
        {
            var result = new List<(TrimEdge a, TrimEdge b)>(); var used = new HashSet<int>();
            foreach (var loop in Loops)
            {
                var matches = new List<(int i, List<(TrimEdge a, TrimEdge b)> pairs)>();
                for (int i = 0; i < other.Loops.Count; i++) if (!used.Contains(i))
                {
                    var target = other.Loops[i];
                    if (loop.Outer != target.Outer || loop.Orientation != target.Orientation || loop.Edges.Count != target.Edges.Count) continue;
                    var pairs = new List<(TrimEdge a, TrimEdge b)>(); var seen = new HashSet<int>(); bool valid = true;
                    foreach (var edge in loop.Edges)
                    {
                        if (!edge.ProjectionAudited) { valid = false; break; }
                        var hits = Enumerable.Range(0, target.Edges.Count).Where(j => !seen.Contains(j) && target.Edges[j].ProjectionAudited
                            && edge.Edge.Orientation() == target.Edges[j].Edge.Orientation()
                            && edge.First.Equals(target.Edges[j].First) && edge.Last.Equals(target.Edges[j].Last)
                            && PartitionCurveIdentity.Same(edge.Curve, target.Edges[j].Curve)).ToArray();
                        if (hits.Length != 1) { valid = false; break; }
                        seen.Add(hits[0]); pairs.Add((edge, target.Edges[hits[0]]));
                    }
                    if (valid) matches.Add((i, pairs));
                }
                if (matches.Count != 1) throw new BoundUnavailable("Oriented pcurve coefficients/ranges, generated projection or unique loop pairing unresolved.");
                used.Add(matches[0].i); result.AddRange(matches[0].pairs);
            }
            if (used.Count != other.Loops.Count) throw new BoundUnavailable("Uncovered target trim loop.");
            return result;
        }
        internal bool UnitRectangle()
        {
            if (Loops.Count != 1 || Loops[0].Edges.Count != 4) return false;
            var sides = new HashSet<string>();
            foreach (var e in Loops[0].Edges)
            {
                if (!e.ProjectionAudited || !(e.Curve is Geom2d_Line line) || !e.First.Equals(0.0) || !e.Last.Equals(1.0)) return false;
                var a = line.Position(); var p = a.Location; var d = a.Direction;
                if (d.X.Equals(1.0) && d.Y.Equals(0.0) && p.X.Equals(0.0) && (p.Y.Equals(0.0) || p.Y.Equals(1.0))) sides.Add("v" + p.Y);
                else if (d.X.Equals(0.0) && d.Y.Equals(1.0) && p.Y.Equals(0.0) && (p.X.Equals(0.0) || p.X.Equals(1.0))) sides.Add("u" + p.X);
                else return false;
            }
            return sides.Count == 4;
        }
        public void Dispose() { foreach (var loop in Loops) foreach (var edge in loop.Edges) edge.Dispose(); Loops.Clear(); }
    }
}
