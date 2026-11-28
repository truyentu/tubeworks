using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Macad.Occt;
using Tube.Domain;

namespace Tube.Cad
{
    internal sealed class DirectionalEnclosure
    {
        internal BoundInterval Minimum { get; }
        internal BoundInterval Maximum { get; }
        internal DirectionalEnclosure(BoundInterval minimum, BoundInterval maximum)
        { Minimum = minimum; Maximum = maximum; }
        internal BoundInterval MaximumError(double nominal) => Error(Maximum, nominal);
        internal static BoundInterval Error(BoundInterval extrema, double nominal)
        {
            var delta = extrema - BoundInterval.Exact(nominal);
            return new BoundInterval(delta.AbsMin, delta.AbsMax);
        }
    }
    internal static class DirectionalBounds
    {
        private static BoundInterval I(double x) => BoundInterval.Exact(x);
        internal struct DeferredCylinder
        {
            public Ax3 Position;
            public double Radius;
            public UvEnclosure FastBox;
            public ManagedFaceTrims Trims;
        }

        internal struct DeferredSplineSurface
        {
            public ControlNet Net;
            public BoundInterval[] Fallbacks;
            public ManagedFaceTrims Trims;
        }

        internal struct DeferredSplineCurve
        {
            public ControlNet Net;
            public BoundInterval Range;
            public BoundInterval[] Fallbacks;
        }

        private enum DeferredItemKind : byte
        {
            Cylinder,
            SplineSurface,
            SplineCurve
        }

        private struct AxisContribution
        {
            public bool HasRange;
            public BoundInterval Range;
            public double? MinWitness;
            public double? MaxWitness;
        }

        private sealed class DeferredWorkItem
        {
            public DeferredItemKind Kind;
            public DirectionalAxesSnapshot Owner;
            public DeferredCylinder Cylinder;
            public DeferredSplineSurface Surface;
            public DeferredSplineCurve Curve;
        }

        internal sealed class DirectionalAxesSnapshot
        {
            internal int AxisCount;
            internal BoundVector Origin;
            internal BoundVector[] Directions;
            internal BoundInterval?[] InitialHulls;
            internal double[] InitialMinWitness;
            internal double[] InitialMaxWitness;
            internal DeferredCylinder[] DeferredCylinders;
            internal DeferredSplineSurface[] DeferredSurfaces;
            internal DeferredSplineCurve[] DeferredCurves;
        }

        internal static DirectionalEnclosure[] ProjectAxes(
            TopoDS_Shape shape,
            Vec3 origin,
            IReadOnlyList<Vec3> directions,
            bool preverifiedExactValid = false,
            CancellationToken cancellation = default)
        {
            var snapshot = CaptureAxesSnapshot(shape, origin, directions, preverifiedExactValid, cancellation);
            return EvaluateSnapshot(snapshot, cancellation);
        }

        internal static (DirectionalEnclosure[] First, DirectionalEnclosure[] Second) ProjectAxesPair(
            TopoDS_Shape firstShape,
            bool firstPreverifiedExactValid,
            TopoDS_Shape secondShape,
            bool secondPreverifiedExactValid,
            Vec3 origin,
            IReadOnlyList<Vec3> directions,
            CancellationToken cancellation = default)
        {
            // Phase 1: Single-threaded OCCT extraction inside CadSession.Run
            var firstSnapshot = CaptureAxesSnapshot(firstShape, origin, directions, firstPreverifiedExactValid, cancellation);
            var secondSnapshot = CaptureAxesSnapshot(secondShape, origin, directions, secondPreverifiedExactValid, cancellation);

            // Phase 2: Pure-managed parallel evaluation across both snapshots
            var firstWork = BuildActiveWorkItems(firstSnapshot);
            var secondWork = BuildActiveWorkItems(secondSnapshot);
            int firstCount = firstWork.Count;
            var combined = new List<DeferredWorkItem>(firstCount + secondWork.Count);
            combined.AddRange(firstWork);
            combined.AddRange(secondWork);

            var evaluated = ParallelIntervalExecutor.Execute(
                combined,
                (item, _, ct) => EvaluateWorkItem(item, ct),
                cancellation);

            var firstResult = MergeSnapshotResults(firstSnapshot, evaluated, 0, firstCount);
            var secondResult = MergeSnapshotResults(secondSnapshot, evaluated, firstCount, secondWork.Count);
            return (firstResult, secondResult);
        }

        internal static DirectionalAxesSnapshot CaptureAxesSnapshot(
            TopoDS_Shape shape,
            Vec3 origin,
            IReadOnlyList<Vec3> directions,
            bool preverifiedExactValid = false,
            CancellationToken cancellation = default)
        {
            if (directions == null || directions.Count == 0)
                throw new ArgumentException("At least one direction required.", nameof(directions));
            cancellation.ThrowIfCancellationRequested();
            int axisCount = directions.Count;
            var o = BoundVector.From(origin);
            var ds = new BoundVector[axisCount];
            for (int a = 0; a < axisCount; a++)
            {
                ds[a] = BoundVector.From(directions[a]);
                if (ds[a].Norm.Lo <= 0) throw new BoundUnavailable("Finite nonzero directional axis required.");
            }

            var faces = PartitionTopology.Items(shape, TopAbs_ShapeEnum.FACE);
            try
            {
                if (faces.Count == 0 || faces.Count > 4096)
                    throw new BoundUnavailable("Complete selected face coverage/complexity unresolved.");

                var hulls = new BoundInterval?[axisCount];
                var minWitness = new double[axisCount];
                var maxWitness = new double[axisCount];
                for (int a = 0; a < axisCount; a++)
                {
                    minWitness[a] = double.PositiveInfinity;
                    maxWitness[a] = double.NegativeInfinity;
                }

                void Include(int a, BoundInterval value) =>
                    hulls[a] = hulls[a].HasValue ? BoundInterval.Hull(hulls[a].Value, value) : value;

                var deferredCylinders = new List<DeferredCylinder>();
                var deferredSurfaces = new List<DeferredSplineSurface>();
                var deferredCurves = new List<DeferredSplineCurve>();

                using var seenEdges = new TopTools_IndexedMapOfShape();
                int uniqueEdgeCount = 0;

                for (int i = 0; i < faces.Count; i++)
                {
                    cancellation.ThrowIfCancellationRequested();
                    using var face = faces[i].ToFace();
                    using var location = new TopLoc_Location();
                    using var surface = BRep_Tool.Surface(face, location);
                    if (!preverifiedExactValid)
                    {
                        using var valid = new BRepCheck_Analyzer(face, true, false, true);
                        if (!valid.IsValid())
                            throw new BoundUnavailable("Directional enclosure requires an exact-valid face and audited identity support location.");
                    }
                    if (!location.IsIdentity() || surface == null)
                        throw new BoundUnavailable("Directional enclosure requires an exact-valid face and audited identity support location.");

                    using var trims = new FaceTrims(face, surface);
                    if (!(surface is Geom_Plane) && trims.Loops.SelectMany(l => l.Edges).Any(e => !e.ProjectionAudited))
                        throw new BoundUnavailable("Generated trim domain has no exact projection audit; residual alone cannot establish its UV enclosure.");

                    if (surface is Geom_Plane || surface is Geom_SurfaceOfLinearExtrusion)
                    {
                        for (int a = 0; a < axisCount; a++)
                        {
                            var support = Surface(surface, trims, o, ds[a]);
                            Include(a, support.Range);
                            if (support.MinimumWitness.HasValue) minWitness[a] = Math.Min(minWitness[a], support.MinimumWitness.Value);
                            if (support.MaximumWitness.HasValue) maxWitness[a] = Math.Max(maxWitness[a], support.MaximumWitness.Value);
                        }
                    }
                    else if (surface is Geom_CylindricalSurface cyl)
                    {
                        deferredCylinders.Add(new DeferredCylinder
                        {
                            Position = cyl.Position(),
                            Radius = cyl.Radius(),
                            FastBox = trims.Box,
                            Trims = ManagedFaceTrims.FromFaceTrims2d(trims)
                        });
                    }
                    else
                    {
                        var surfaceNet = ControlNet.Surface(surface);
                        if (RuledBoundaryBounds.Supports(surfaceNet, trims.Box))
                        {
                            for (int a = 0; a < axisCount; a++)
                            {
                                var dir = ds[a];
                                var support = RuledBoundaryBounds.Project(surfaceNet, trims, p => Point(p, o, dir));
                                Include(a, support.Range);
                                if (support.MinimumWitness.HasValue) minWitness[a] = Math.Min(minWitness[a], support.MinimumWitness.Value);
                                if (support.MaximumWitness.HasValue) maxWitness[a] = Math.Max(maxWitness[a], support.MaximumWitness.Value);
                            }
                        }
                        else
                        {
                            var fallbacks = new BoundInterval[axisCount];
                            for (int a = 0; a < axisCount; a++)
                                fallbacks[a] = Net(surfaceNet, trims.Box, o, ds[a]);
                            deferredSurfaces.Add(new DeferredSplineSurface
                            {
                                Net = surfaceNet,
                                Fallbacks = fallbacks,
                                Trims = ManagedFaceTrims.FromFaceTrims2d(trims)
                            });
                        }
                    }

                    foreach (var edge in trims.Loops.SelectMany(l => l.Edges))
                    {
                        int edgeMapIdx = seenEdges.Add(edge.Edge);
                        if (edgeMapIdx <= uniqueEdgeCount)
                            continue;
                        uniqueEdgeCount = edgeMapIdx;

                        double first = 0, last = 0;
                        using var edgeLocation = new TopLoc_Location();
                        using var curve = BRep_Tool.Curve(edge.Edge, edgeLocation, ref first, ref last);
                        if (!edgeLocation.IsIdentity()) throw new BoundUnavailable("3D edge location arithmetic not audited.");
                        var range = new BoundInterval(first, last);

                        using var va = TopExp.FirstVertex(edge.Edge, false);
                        using var vb = TopExp.LastVertex(edge.Edge, false);
                        if (va == null || va.IsNull() || vb == null || vb.IsNull())
                            throw new BoundUnavailable("Stored vertex witness missing.");
                        using var lva = va.Location();
                        using var lvb = vb.Location();
                        if (!lva.IsIdentity() || !lvb.IsIdentity())
                            throw new BoundUnavailable("Stored vertex location arithmetic not audited.");
                        var pntA = BRep_Tool.Pnt(va);
                        var pntB = BRep_Tool.Pnt(vb);

                        ClassifyOrProjectCurveAxes(curve, range, o, ds, out var immediateBounds, out var deferredSplineCurve);
                        for (int a = 0; a < axisCount; a++)
                        {
                            if (immediateBounds != null)
                            {
                                var projected = immediateBounds[a];
                                Include(a, projected.Range);
                                if (projected.MinimumWitness.HasValue) minWitness[a] = Math.Min(minWitness[a], projected.MinimumWitness.Value);
                                if (projected.MaximumWitness.HasValue) maxWitness[a] = Math.Max(maxWitness[a], projected.MaximumWitness.Value);
                            }

                            var valA = Point(pntA, o, ds[a]); Include(a, valA);
                            minWitness[a] = Math.Min(minWitness[a], valA.Hi); maxWitness[a] = Math.Max(maxWitness[a], valA.Lo);
                            var valB = Point(pntB, o, ds[a]); Include(a, valB);
                            minWitness[a] = Math.Min(minWitness[a], valB.Hi); maxWitness[a] = Math.Max(maxWitness[a], valB.Lo);
                        }

                        if (deferredSplineCurve.HasValue)
                            deferredCurves.Add(deferredSplineCurve.Value);
                    }
                }

                return new DirectionalAxesSnapshot
                {
                    AxisCount = axisCount,
                    Origin = o,
                    Directions = ds,
                    InitialHulls = hulls,
                    InitialMinWitness = minWitness,
                    InitialMaxWitness = maxWitness,
                    DeferredCylinders = deferredCylinders.ToArray(),
                    DeferredSurfaces = deferredSurfaces.ToArray(),
                    DeferredCurves = deferredCurves.ToArray()
                };
            }
            finally { PartitionTopology.Dispose(faces); }
        }

        internal static DirectionalEnclosure[] EvaluateSnapshot(DirectionalAxesSnapshot snapshot, CancellationToken cancellation = default)
        {
            var workItems = BuildActiveWorkItems(snapshot);
            var evaluated = ParallelIntervalExecutor.Execute(
                workItems,
                (item, _, ct) => EvaluateWorkItem(item, ct),
                cancellation);
            return MergeSnapshotResults(snapshot, evaluated, 0, evaluated.Length);
        }

        private static List<DeferredWorkItem> BuildActiveWorkItems(DirectionalAxesSnapshot snapshot)
        {
            int axisCount = snapshot.AxisCount;
            var initialHulls = snapshot.InitialHulls;
            var initialMinW = snapshot.InitialMinWitness;
            var initialMaxW = snapshot.InitialMaxWitness;
            var o = snapshot.Origin;
            var ds = snapshot.Directions;

            var items = new List<DeferredWorkItem>(
                snapshot.DeferredCylinders.Length + snapshot.DeferredSurfaces.Length + snapshot.DeferredCurves.Length);

            for (int cIdx = 0; cIdx < snapshot.DeferredCylinders.Length; cIdx++)
            {
                var cyl = snapshot.DeferredCylinders[cIdx];
                bool anyOutside = false;
                for (int a = 0; a < axisCount; a++)
                {
                    var fastRange = CylinderRange(cyl.Position, cyl.Radius, cyl.FastBox, o, ds[a]);
                    if (!initialHulls[a].HasValue || fastRange.Lo < initialHulls[a].Value.Lo || fastRange.Hi > initialHulls[a].Value.Hi)
                    {
                        anyOutside = true;
                        break;
                    }
                }
                if (anyOutside)
                {
                    items.Add(new DeferredWorkItem
                    {
                        Kind = DeferredItemKind.Cylinder,
                        Owner = snapshot,
                        Cylinder = cyl
                    });
                }
            }

            for (int sIdx = 0; sIdx < snapshot.DeferredSurfaces.Length; sIdx++)
            {
                var surf = snapshot.DeferredSurfaces[sIdx];
                bool anyOutside = false;
                for (int a = 0; a < axisCount; a++)
                {
                    var fb = surf.Fallbacks[a];
                    if (!initialHulls[a].HasValue || fb.Lo < initialHulls[a].Value.Lo || fb.Hi > initialHulls[a].Value.Hi)
                    {
                        anyOutside = true;
                        break;
                    }
                }
                if (anyOutside)
                {
                    items.Add(new DeferredWorkItem
                    {
                        Kind = DeferredItemKind.SplineSurface,
                        Owner = snapshot,
                        Surface = surf
                    });
                }
            }

            for (int eIdx = 0; eIdx < snapshot.DeferredCurves.Length; eIdx++)
            {
                var crv = snapshot.DeferredCurves[eIdx];
                bool anyOutside = false;
                for (int a = 0; a < axisCount; a++)
                {
                    var fb = crv.Fallbacks[a];
                    if (!initialHulls[a].HasValue ||
                        fb.Lo < initialHulls[a].Value.Lo ||
                        fb.Hi > initialHulls[a].Value.Hi ||
                        fb.Lo < initialMinW[a] + 1e-6 ||
                        fb.Hi > initialMaxW[a] - 1e-6)
                    {
                        anyOutside = true;
                        break;
                    }
                }
                if (anyOutside)
                {
                    items.Add(new DeferredWorkItem
                    {
                        Kind = DeferredItemKind.SplineCurve,
                        Owner = snapshot,
                        Curve = crv
                    });
                }
            }

            return items;
        }

        private static AxisContribution[] EvaluateWorkItem(DeferredWorkItem item, CancellationToken cancellation)
        {
            cancellation.ThrowIfCancellationRequested();
            var snap = item.Owner;
            int axisCount = snap.AxisCount;
            var o = snap.Origin;
            var ds = snap.Directions;
            var initialHulls = snap.InitialHulls;
            var initialMinW = snap.InitialMinWitness;
            var initialMaxW = snap.InitialMaxWitness;
            var contribs = new AxisContribution[axisCount];

            if (item.Kind == DeferredItemKind.Cylinder)
            {
                var cyl = item.Cylinder;
                var refinedUv = RefinedBox(cyl.Trims);
                for (int a = 0; a < axisCount; a++)
                {
                    var fb = CylinderRange(cyl.Position, cyl.Radius, refinedUv, o, ds[a]);
                    if (initialHulls[a].HasValue &&
                        fb.Lo >= initialHulls[a].Value.Lo &&
                        fb.Hi <= initialHulls[a].Value.Hi &&
                        fb.Lo >= initialMinW[a] + 1e-6 &&
                        fb.Hi <= initialMaxW[a] - 1e-6)
                    {
                        contribs[a] = new AxisContribution
                        {
                            HasRange = true,
                            Range = fb
                        };
                        continue;
                    }

                    cancellation.ThrowIfCancellationRequested();
                    var projected = ProjectCylinderRuled(cyl.Position, cyl.Radius, cyl.Trims, fb, o, ds[a]);
                    contribs[a] = new AxisContribution
                    {
                        HasRange = true,
                        Range = projected.Range,
                        MinWitness = projected.MinimumWitness,
                        MaxWitness = projected.MaximumWitness
                    };
                }
                return contribs;
            }

            if (item.Kind == DeferredItemKind.SplineSurface)
            {
                var surf = item.Surface;
                UvEnclosure? refinedUv = null;
                for (int a = 0; a < axisCount; a++)
                {
                    var fb = surf.Fallbacks[a];
                    if (initialHulls[a].HasValue && fb.Lo >= initialHulls[a].Value.Lo && fb.Hi <= initialHulls[a].Value.Hi)
                        continue;

                    cancellation.ThrowIfCancellationRequested();
                    BoundInterval chosen;
                    try
                    {
                        refinedUv ??= RefinedBox(surf.Trims);
                        var dir = ds[a];
                        var refined = ScalarSurfaceBounds.Project(surf.Net, refinedUv.Value, p => Point(p, o, dir));
                        chosen = new BoundInterval(Math.Max(fb.Lo, refined.Lo), Math.Min(fb.Hi, refined.Hi));
                    }
                    catch (BoundUnavailable)
                    {
                        chosen = fb;
                    }

                    contribs[a] = new AxisContribution
                    {
                        HasRange = true,
                        Range = chosen
                    };
                }
                return contribs;
            }

            var crv = item.Curve;
            for (int a = 0; a < axisCount; a++)
            {
                var fb = crv.Fallbacks[a];
                if (initialHulls[a].HasValue &&
                    fb.Lo >= initialHulls[a].Value.Lo &&
                    fb.Hi <= initialHulls[a].Value.Hi &&
                    fb.Lo >= initialMinW[a] + 1e-6 &&
                    fb.Hi <= initialMaxW[a] - 1e-6)
                {
                    continue;
                }

                cancellation.ThrowIfCancellationRequested();
                var dir = ds[a];
                var projected = ScalarSplineBounds.Project(crv.Net, crv.Range, p => Point(p, o, dir));
                contribs[a] = new AxisContribution
                {
                    HasRange = true,
                    Range = projected.Range,
                    MinWitness = projected.MinimumWitness,
                    MaxWitness = projected.MaximumWitness
                };
            }
            return contribs;
        }

        private static DirectionalEnclosure[] MergeSnapshotResults(
            DirectionalAxesSnapshot snapshot,
            AxisContribution[][] evaluated,
            int offset,
            int count)
        {
            int axisCount = snapshot.AxisCount;
            var hulls = (BoundInterval?[])snapshot.InitialHulls.Clone();
            var minWitness = (double[])snapshot.InitialMinWitness.Clone();
            var maxWitness = (double[])snapshot.InitialMaxWitness.Clone();

            for (int idx = 0; idx < count; idx++)
            {
                var itemContribs = evaluated[offset + idx];
                for (int a = 0; a < axisCount; a++)
                {
                    var c = itemContribs[a];
                    if (!c.HasRange)
                        continue;
                    hulls[a] = hulls[a].HasValue ? BoundInterval.Hull(hulls[a].Value, c.Range) : c.Range;
                    if (c.MinWitness.HasValue) minWitness[a] = Math.Min(minWitness[a], c.MinWitness.Value);
                    if (c.MaxWitness.HasValue) maxWitness[a] = Math.Max(maxWitness[a], c.MaxWitness.Value);
                }
            }

            var results = new DirectionalEnclosure[axisCount];
            for (int a = 0; a < axisCount; a++)
            {
                if (!hulls[a].HasValue || !double.IsFinite(minWitness[a]) || !double.IsFinite(maxWitness[a]))
                    throw new BoundUnavailable("No complete support enclosure and actual vertex witnesses.");
                results[a] = new DirectionalEnclosure(
                    new BoundInterval(hulls[a].Value.Lo, minWitness[a]),
                    new BoundInterval(maxWitness[a], hulls[a].Value.Hi));
            }
            return results;
        }

        private static readonly BoundInterval TwoPi = new BoundInterval(
            Math.BitDecrement(2.0 * Math.PI),
            Math.BitIncrement(2.0 * Math.PI));

        private static BoundInterval CylinderRange(Ax3 a, double radius, UvEnclosure uv, BoundVector o, BoundVector d)
        {
            var angular = ScalarCurveBounds.Conic(I(0), I(radius) * Axis(a.XDirection, d), I(radius) * Axis(a.YDirection, d), uv.U);
            return Point(a.Location, o, d) + angular.Range + Axis(a.Direction, d) * uv.V;
        }

        private static ScalarCurveBound ProjectCylinderRuled(
            Ax3 a,
            double radius,
            ManagedFaceTrims trims,
            BoundInterval coarse,
            BoundVector o,
            BoundVector d)
        {
            var kx = Axis(a.XDirection, d);
            var ky = Axis(a.YDirection, d);
            var kz = Axis(a.Direction, d);
            if ((kx.AbsMax <= 1e-12 && ky.AbsMax <= 1e-12) || kz.AbsMin <= 1e-12)
                return new ScalarCurveBound(coarse);

            try
            {
                if (trims == null || trims.Loops == null || trims.Loops.Length == 0)
                    return new ScalarCurveBound(coarse);

                var baseOffset = Point(a.Location, o, d);
                var cosWeight = I(radius) * kx;
                var sinWeight = I(radius) * ky;

                BoundInterval EvalUv(UvEnclosure uv)
                {
                    var angular = ScalarCurveBounds.Conic(I(0), cosWeight, sinWeight, uv.U);
                    return baseOffset + angular.Range + kz * uv.V;
                }

                UvEnclosure EdgeUv(ManagedTrimEdge edge, BoundInterval parameter) =>
                    new UvEnclosure(
                        Pcurve(edge.Curve, parameter, I(0), I(1), I(0), 0, false),
                        Pcurve(edge.Curve, parameter, I(0), I(0), I(1), 0, false));

                double minWitness = double.PositiveInfinity;
                double maxWitness = double.NegativeInfinity;
                BoundInterval? hull = null;
                void IncludeHull(BoundInterval v) => hull = hull.HasValue ? BoundInterval.Hull(hull.Value, v) : v;

                for (int lIdx = 0; lIdx < trims.Loops.Length; lIdx++)
                {
                    var edges = trims.Loops[lIdx].Edges;
                    int m = edges.Length;
                    if (m == 0 || m > 64)
                        return new ScalarCurveBound(coarse);

                    var starts = new UvEnclosure[m];
                    var ends = new UvEnclosure[m];
                    for (int i = 0; i < m; i++)
                    {
                        var e = edges[i];
                        if (!e.ProjectionAudited || !double.IsFinite(e.First) || !double.IsFinite(e.Last) || e.First >= e.Last)
                            return new ScalarCurveBound(coarse);
                        if (e.EdgeOrientation != TopAbs_Orientation.FORWARD && e.EdgeOrientation != TopAbs_Orientation.REVERSED)
                            return new ScalarCurveBound(coarse);
                        var uvFirst = EdgeUv(e, I(e.First));
                        var uvLast = EdgeUv(e, I(e.Last));
                        bool forward = e.EdgeOrientation == TopAbs_Orientation.FORWARD;
                        starts[i] = forward ? uvFirst : uvLast;
                        ends[i] = forward ? uvLast : uvFirst;
                    }

                    if (!EncloseLoopConnectors(starts, ends, EvalUv, ref hull))
                        return new ScalarCurveBound(coarse);
                }

                int evaluations = 0;
                var pending = new PriorityQueue<(ManagedTrimEdge edge, BoundInterval parameter, BoundInterval value), double>();

                void Witness(ManagedTrimEdge edge, double parameter)
                {
                    var pt = EvalUv(EdgeUv(edge, I(parameter)));
                    minWitness = Math.Min(minWitness, pt.Hi);
                    maxWitness = Math.Max(maxWitness, pt.Lo);
                }

                void Add(ManagedTrimEdge edge, BoundInterval parameter)
                {
                    double middle = parameter.Lo + (parameter.Hi - parameter.Lo) * 0.5;
                    Witness(edge, middle);
                    var value = EvalUv(EdgeUv(edge, parameter));
                    evaluations++;
                    double gap = Math.Max(minWitness - value.Lo, value.Hi - maxWitness);
                    pending.Enqueue((edge, parameter, value), -gap);
                }

                for (int lIdx = 0; lIdx < trims.Loops.Length; lIdx++)
                {
                    var edges = trims.Loops[lIdx].Edges;
                    for (int eIdx = 0; eIdx < edges.Length; eIdx++)
                    {
                        var edge = edges[eIdx];
                        Witness(edge, edge.First);
                        Witness(edge, edge.Last);
                        Add(edge, new BoundInterval(edge.First, edge.Last));
                    }
                }

                while (pending.TryDequeue(out var node, out _))
                {
                    var t = node.parameter;
                    double middle = t.Lo + (t.Hi - t.Lo) * 0.5;
                    var value = node.value;
                    bool loose = value.Lo < minWitness - 0.001 || value.Hi > maxWitness + 0.001;
                    if (evaluations + 2 <= 1023 && loose && middle > t.Lo && middle < t.Hi)
                    {
                        Add(node.edge, new BoundInterval(t.Lo, middle));
                        Add(node.edge, new BoundInterval(middle, t.Hi));
                    }
                    else
                    {
                        IncludeHull(value);
                    }
                }

                if (!hull.HasValue || !double.IsFinite(minWitness) || !double.IsFinite(maxWitness))
                    return new ScalarCurveBound(coarse);

                var clamped = new BoundInterval(
                    Math.Max(coarse.Lo, hull.Value.Lo),
                    Math.Min(coarse.Hi, hull.Value.Hi));
                if (clamped.Lo > clamped.Hi || minWitness < clamped.Lo || maxWitness > clamped.Hi)
                    return new ScalarCurveBound(coarse);

                return new ScalarCurveBound(clamped, minWitness, maxWitness);
            }
            catch (BoundUnavailable)
            {
                return new ScalarCurveBound(coarse);
            }
        }

        private static ScalarCurveBound ProjectCylinderRuled(
            Ax3 a,
            double radius,
            FaceTrims trims,
            BoundInterval coarse,
            BoundVector o,
            BoundVector d)
        {
            var kx = Axis(a.XDirection, d);
            var ky = Axis(a.YDirection, d);
            var kz = Axis(a.Direction, d);
            if ((kx.AbsMax <= 1e-12 && ky.AbsMax <= 1e-12) || kz.AbsMin <= 1e-12)
                return new ScalarCurveBound(coarse);

            try
            {
                if (trims == null || trims.Loops == null || trims.Loops.Count == 0)
                    return new ScalarCurveBound(coarse);

                var baseOffset = Point(a.Location, o, d);
                var cosWeight = I(radius) * kx;
                var sinWeight = I(radius) * ky;

                BoundInterval EvalUv(UvEnclosure uv)
                {
                    var angular = ScalarCurveBounds.Conic(I(0), cosWeight, sinWeight, uv.U);
                    return baseOffset + angular.Range + kz * uv.V;
                }

                UvEnclosure EdgeUv(TrimEdge edge, BoundInterval parameter) =>
                    new UvEnclosure(
                        Pcurve(edge.Curve, parameter, I(0), I(1), I(0), 0, false),
                        Pcurve(edge.Curve, parameter, I(0), I(0), I(1), 0, false));

                double minWitness = double.PositiveInfinity;
                double maxWitness = double.NegativeInfinity;
                BoundInterval? hull = null;
                void IncludeHull(BoundInterval v) => hull = hull.HasValue ? BoundInterval.Hull(hull.Value, v) : v;

                for (int lIdx = 0; lIdx < trims.Loops.Count; lIdx++)
                {
                    var edges = trims.Loops[lIdx].Edges;
                    int m = edges.Count;
                    if (m == 0 || m > 64)
                        return new ScalarCurveBound(coarse);

                    var starts = new UvEnclosure[m];
                    var ends = new UvEnclosure[m];
                    for (int i = 0; i < m; i++)
                    {
                        var e = edges[i];
                        if (e.Edge == null || !e.ProjectionAudited || !double.IsFinite(e.First) || !double.IsFinite(e.Last) || e.First >= e.Last)
                            return new ScalarCurveBound(coarse);
                        var orient = e.Edge.Orientation();
                        if (orient != TopAbs_Orientation.FORWARD && orient != TopAbs_Orientation.REVERSED)
                            return new ScalarCurveBound(coarse);
                        var uvFirst = EdgeUv(e, I(e.First));
                        var uvLast = EdgeUv(e, I(e.Last));
                        bool forward = orient == TopAbs_Orientation.FORWARD;
                        starts[i] = forward ? uvFirst : uvLast;
                        ends[i] = forward ? uvLast : uvFirst;
                    }

                    if (!EncloseLoopConnectors(starts, ends, EvalUv, ref hull))
                        return new ScalarCurveBound(coarse);
                }

                int evaluations = 0;
                var pending = new PriorityQueue<(TrimEdge edge, BoundInterval parameter, BoundInterval value), double>();

                void Witness(TrimEdge edge, double parameter)
                {
                    var pt = EvalUv(EdgeUv(edge, I(parameter)));
                    minWitness = Math.Min(minWitness, pt.Hi);
                    maxWitness = Math.Max(maxWitness, pt.Lo);
                }

                void Add(TrimEdge edge, BoundInterval parameter)
                {
                    double middle = parameter.Lo + (parameter.Hi - parameter.Lo) * 0.5;
                    Witness(edge, middle);
                    var value = EvalUv(EdgeUv(edge, parameter));
                    evaluations++;
                    double gap = Math.Max(minWitness - value.Lo, value.Hi - maxWitness);
                    pending.Enqueue((edge, parameter, value), -gap);
                }

                for (int lIdx = 0; lIdx < trims.Loops.Count; lIdx++)
                {
                    var edges = trims.Loops[lIdx].Edges;
                    for (int eIdx = 0; eIdx < edges.Count; eIdx++)
                    {
                        var edge = edges[eIdx];
                        Witness(edge, edge.First);
                        Witness(edge, edge.Last);
                        Add(edge, new BoundInterval(edge.First, edge.Last));
                    }
                }

                while (pending.TryDequeue(out var node, out _))
                {
                    var t = node.parameter;
                    double middle = t.Lo + (t.Hi - t.Lo) * 0.5;
                    var value = node.value;
                    bool loose = value.Lo < minWitness - 0.001 || value.Hi > maxWitness + 0.001;
                    if (evaluations + 2 <= 1023 && loose && middle > t.Lo && middle < t.Hi)
                    {
                        Add(node.edge, new BoundInterval(t.Lo, middle));
                        Add(node.edge, new BoundInterval(middle, t.Hi));
                    }
                    else
                    {
                        IncludeHull(value);
                    }
                }

                if (!hull.HasValue || !double.IsFinite(minWitness) || !double.IsFinite(maxWitness))
                    return new ScalarCurveBound(coarse);

                var clamped = new BoundInterval(
                    Math.Max(coarse.Lo, hull.Value.Lo),
                    Math.Min(coarse.Hi, hull.Value.Hi));
                if (clamped.Lo > clamped.Hi || minWitness < clamped.Lo || maxWitness > clamped.Hi)
                    return new ScalarCurveBound(coarse);

                return new ScalarCurveBound(clamped, minWitness, maxWitness);
            }
            catch (BoundUnavailable)
            {
                return new ScalarCurveBound(coarse);
            }
        }

        private static bool EncloseLoopConnectors(
            UvEnclosure[] starts,
            UvEnclosure[] ends,
            Func<UvEnclosure, BoundInterval> evalUv,
            ref BoundInterval? hull)
        {
            int m = starts.Length;
            const double maxGapUv = 1e-2;
            var used = new bool[m];

            for (int i = 0; i < m; i++)
            {
                var endUv = ends[i];
                double endMidU = (endUv.U.Lo + endUv.U.Hi) * 0.5;
                double endMidV = (endUv.V.Lo + endUv.V.Hi) * 0.5;

                int bestJ = -1;
                double bestDist = double.PositiveInfinity;
                UvEnclosure bestShiftedStart = default;

                for (int pass = 0; pass < 2 && bestJ < 0; pass++)
                {
                    for (int step = 0; step < m; step++)
                    {
                        int j = (i + 1 + step) % m;
                        if (used[j]) continue;

                        var startUv = starts[j];
                        double startMidU = (startUv.U.Lo + startUv.U.Hi) * 0.5;
                        double startMidV = (startUv.V.Lo + startUv.V.Hi) * 0.5;

                        BoundInterval shiftedU;
                        if (pass == 0)
                        {
                            shiftedU = startUv.U;
                        }
                        else
                        {
                            double k = Math.Round((endMidU - startMidU) / (2.0 * Math.PI));
                            if (k == 0.0 || Math.Abs(k) > 16.0) continue;
                            shiftedU = startUv.U + TwoPi * I(k);
                        }

                        double shiftedMidU = (shiftedU.Lo + shiftedU.Hi) * 0.5;
                        double du = Math.Abs(endMidU - shiftedMidU);
                        double dv = Math.Abs(endMidV - startMidV);
                        if (du <= maxGapUv && dv <= maxGapUv)
                        {
                            double dist = du + dv;
                            if (dist < bestDist)
                            {
                                bestDist = dist;
                                bestJ = j;
                                bestShiftedStart = new UvEnclosure(shiftedU, startUv.V);
                            }
                        }
                    }
                }

                if (bestJ < 0)
                    return false;

                used[bestJ] = true;
                var connectorBox = UvEnclosure.Hull(endUv, bestShiftedStart);
                if (connectorBox.U.Hi - connectorBox.U.Lo > maxGapUv * 2.0 ||
                    connectorBox.V.Hi - connectorBox.V.Lo > maxGapUv * 2.0)
                {
                    return false;
                }

                var val = evalUv(connectorBox);
                hull = hull.HasValue ? BoundInterval.Hull(hull.Value, val) : val;
            }

            return true;
        }

        // Exact real stored direction, not an independently recognized unit axis.
        internal static DirectionalEnclosure Project(TopoDS_Shape shape, Vec3 origin, Vec3 direction, IEnumerable<int> selectedFaces = null)
        {
            var o = BoundVector.From(origin); var d = BoundVector.From(direction);
            if (d.Norm.Lo <= 0) throw new BoundUnavailable("Finite nonzero directional axis required.");
            var ids = selectedFaces?.ToArray(); var selected = ids == null ? null : new HashSet<int>(ids);
            if (ids != null && (ids.Length == 0 || ids.Any(i => i < 0) || ids.Length != selected.Count))
                throw new BoundUnavailable("A nonempty unique selected-face index set is required.");
            var faces = PartitionTopology.Items(shape, TopAbs_ShapeEnum.FACE);
            try
            {
                if (faces.Count == 0 || faces.Count > 4096 || selected != null && selected.Any(i => i >= faces.Count))
                    throw new BoundUnavailable("Complete selected face coverage/complexity unresolved.");
                BoundInterval? hull = null;
                double minWitness = double.PositiveInfinity, maxWitness = double.NegativeInfinity;
                void Include(BoundInterval value) => hull = hull.HasValue ? BoundInterval.Hull(hull.Value, value) : value;
                for (int i = 0; i < faces.Count; i++) if (selected == null || selected.Contains(i))
                using (var face = faces[i].ToFace()) using (var location = new TopLoc_Location())
                using (var surface = BRep_Tool.Surface(face, location))
                using (var valid = new BRepCheck_Analyzer(face, true, false, true))
                {
                    if (!valid.IsValid() || !location.IsIdentity() || surface == null)
                        throw new BoundUnavailable("Directional enclosure requires an exact-valid face and audited identity support location.");
                    using var trims = new FaceTrims(face, surface);
                    if (!(surface is Geom_Plane) && trims.Loops.SelectMany(l => l.Edges).Any(e => !e.ProjectionAudited))
                        throw new BoundUnavailable("Generated trim domain has no exact projection audit; residual alone cannot establish its UV enclosure.");
                    var support = Surface(surface, trims, o, d); Include(support.Range);
                    if (support.MinimumWitness.HasValue) minWitness = Math.Min(minWitness, support.MinimumWitness.Value);
                    if (support.MaximumWitness.HasValue) maxWitness = Math.Max(maxWitness, support.MaximumWitness.Value);
                    foreach (var edge in trims.Loops.SelectMany(l => l.Edges))
                    {
                        double first = 0, last = 0;
                        using var edgeLocation = new TopLoc_Location();
                        using var curve = BRep_Tool.Curve(edge.Edge, edgeLocation, ref first, ref last);
                        if (!edgeLocation.IsIdentity()) throw new BoundUnavailable("3D edge location arithmetic not audited.");
                        var projected = Curve(curve, new BoundInterval(first, last), o, d);
                        Include(projected.Range);
                        if (projected.MinimumWitness.HasValue) minWitness = Math.Min(minWitness, projected.MinimumWitness.Value);
                        if (projected.MaximumWitness.HasValue) maxWitness = Math.Max(maxWitness, projected.MaximumWitness.Value);
                        using var a = TopExp.FirstVertex(edge.Edge, false); using var b = TopExp.LastVertex(edge.Edge, false);
                        foreach (var vertex in new[] { a, b })
                        {
                            if (vertex == null || vertex.IsNull()) throw new BoundUnavailable("Stored vertex witness missing.");
                            using var vertexLocation = vertex.Location();
                            if (!vertexLocation.IsIdentity()) throw new BoundUnavailable("Stored vertex location arithmetic not audited.");
                            var value = Point(BRep_Tool.Pnt(vertex), o, d); Include(value);
                            minWitness = Math.Min(minWitness, value.Hi); maxWitness = Math.Max(maxWitness, value.Lo);
                        }
                    }
                }
                if (!hull.HasValue || !double.IsFinite(minWitness) || !double.IsFinite(maxWitness))
                    throw new BoundUnavailable("No complete support enclosure and actual vertex witnesses.");
                return new DirectionalEnclosure(new BoundInterval(hull.Value.Lo, minWitness), new BoundInterval(maxWitness, hull.Value.Hi));
            }
            finally { PartitionTopology.Dispose(faces); }
        }
        private static BoundInterval Point(Pnt p, BoundVector o, BoundVector d) => (BoundVector.From(p) - o).Dot(d);
        private static BoundInterval Axis(Dir axis, BoundVector d) => BoundVector.From(axis).Dot(d);
        private static ScalarCurveBound Surface(Geom_Surface surface, FaceTrims trims, BoundVector o, BoundVector d)
        {
            if (surface is Geom_Plane p)
            {
                var a = p.Position();
                // A linear functional has no strict interior extremum on a
                // bounded planar domain. All boundary loops enclose both ends.
                BoundInterval? hull = null;
                foreach (var edge in trims.Loops.SelectMany(l => l.Edges))
                {
                    var value = Pcurve(edge.Curve, new BoundInterval(edge.First, edge.Last), Point(a.Location, o, d), Axis(a.XDirection, d), Axis(a.YDirection, d));
                    if (!edge.ProjectionAudited)
                    {
                        // Extrema need a boundary enclosure, not a two-face
                        // material-domain homeomorphism. Include both the returned
                        // plane lift and the exact projection of its 3D curve.
                        double residual = PlanarProjectionBounds.EdgeUpper(surface, edge.Curve, edge.Edge, edge.First, edge.Last);
                        double first = 0, last = 0;
                        using var location = new TopLoc_Location(); using var curve = BRep_Tool.Curve(edge.Edge, location, ref first, ref last);
                        if (!location.IsIdentity()) throw new BoundUnavailable("Generated planar boundary location not audited.");
                        var boundary = Curve(curve, new BoundInterval(first, last), o, d).Range;
                        double padding = (I(residual) * d.Norm).Hi;
                        value = BoundInterval.Hull(value, boundary + new BoundInterval(-padding, padding));
                    }
                    hull = hull.HasValue ? BoundInterval.Hull(hull.Value, value) : value;
                }
                return new ScalarCurveBound(hull ?? throw new BoundUnavailable("Planar boundary enclosure missing."));
            }
            var uv = trims.Box;
            if (surface is Geom_CylindricalSurface c)
            {
                uv = RefinedBox(trims);
                var a = c.Position();
                var coarse = CylinderRange(a, c.Radius(), uv, o, d);
                return ProjectCylinderRuled(a, c.Radius(), trims, coarse, o, d);
            }
            if (surface is Geom_SurfaceOfLinearExtrusion e)
            { using var curve = e.BasisCurve(); return new ScalarCurveBound(Curve(curve, uv.U, o, d).Range + Axis(e.Direction(), d) * uv.V); }
            var net = ControlNet.Surface(surface);
            if (RuledBoundaryBounds.Supports(net, trims.Box)) return RuledBoundaryBounds.Project(net, trims, p => Point(p, o, d));
            var fallback = Net(net, uv, o, d);
            try
            {
                var refined = ScalarSurfaceBounds.Project(net, RefinedBox(trims), p => Point(p, o, d));
                return new ScalarCurveBound(new BoundInterval(Math.Max(fallback.Lo, refined.Lo), Math.Min(fallback.Hi, refined.Hi)));
            }
            catch (BoundUnavailable) { return new ScalarCurveBound(fallback); } // Proven full-support hull, never sampling.
        }
        internal static ScalarCurveBound Curve(Geom_Curve curve, BoundInterval range, BoundVector o, BoundVector d, int depth = 0)
        {
            if (curve == null || depth > 8) throw new BoundUnavailable("Absent/recursive directional curve representation.");
            if (curve is Geom_TrimmedCurve t)
            { using var basis = t.BasisCurve(); return Curve(basis, range, o, d, depth + 1); }
            if (curve is Geom_Line l)
            { var a = l.Position(); return ScalarCurveBounds.Line(Point(a.Location, o, d), Axis(a.Direction, d), range); }
            if (curve is Geom_Conic c)
            {
                double rx, ry;
                if (curve is Geom_Circle circle) rx = ry = circle.Radius();
                else if (curve is Geom_Ellipse ellipse) { rx = ellipse.MajorRadius(); ry = ellipse.MinorRadius(); }
                else throw new BoundUnavailable("Unbounded directional conic family not audited.");
                var a = c.Position();
                return ScalarCurveBounds.Conic(Point(a.Location, o, d), I(rx) * Axis(a.XDirection, d), I(ry) * Axis(a.YDirection, d), range);
            }
            return ScalarSplineBounds.Project(ControlNet.Curve(curve), range, p => Point(p, o, d));
        }
        internal static ScalarCurveBound Curve(ManagedCurve3d curve, BoundInterval range, BoundVector o, BoundVector d, int depth = 0)
        {
            if (curve == null || depth > 8 || curve.Kind == ManagedCurve3dKind.MaxDepthExceeded)
                throw new BoundUnavailable("Absent/recursive directional curve representation.");
            if (curve.Kind == ManagedCurve3dKind.Trimmed)
                return Curve(curve.Basis, range, o, d, depth + 1);
            if (curve.Kind == ManagedCurve3dKind.Line)
            {
                var a = curve.LinePosition;
                return ScalarCurveBounds.Line(Point(a.Location, o, d), Axis(a.Direction, d), range);
            }
            if (curve.Kind == ManagedCurve3dKind.Circle || curve.Kind == ManagedCurve3dKind.Ellipse || curve.Kind == ManagedCurve3dKind.OtherConic)
            {
                if (curve.Kind == ManagedCurve3dKind.OtherConic)
                    throw new BoundUnavailable("Unbounded directional conic family not audited.");
                var a = curve.ConicPosition;
                return ScalarCurveBounds.Conic(Point(a.Location, o, d), I(curve.MajorRadius) * Axis(a.XDirection, d), I(curve.MinorRadius) * Axis(a.YDirection, d), range);
            }
            return ScalarSplineBounds.Project(curve.RequireControlNet(), range, p => Point(p, o, d));
        }
        private static void ClassifyOrProjectCurveAxes(
            Geom_Curve curve,
            BoundInterval range,
            BoundVector o,
            BoundVector[] ds,
            out ScalarCurveBound[] immediateBounds,
            out DeferredSplineCurve? deferredSpline,
            int depth = 0)
        {
            if (curve == null || depth > 8) throw new BoundUnavailable("Absent/recursive directional curve representation.");
            if (curve is Geom_TrimmedCurve t)
            {
                using var basis = t.BasisCurve();
                ClassifyOrProjectCurveAxes(basis, range, o, ds, out immediateBounds, out deferredSpline, depth + 1);
                return;
            }
            if (curve is Geom_Line || curve is Geom_Conic)
            {
                immediateBounds = new ScalarCurveBound[ds.Length];
                for (int a = 0; a < ds.Length; a++)
                    immediateBounds[a] = Curve(curve, range, o, ds[a]);
                deferredSpline = null;
                return;
            }
            var net = ControlNet.Curve(curve);
            var fallbacks = ValidateCurveSplineAndComputeFallbacks(net, range, o, ds);
            immediateBounds = null;
            deferredSpline = new DeferredSplineCurve
            {
                Net = net,
                Range = range,
                Fallbacks = fallbacks
            };
        }

        private static BoundInterval[] ValidateCurveSplineAndComputeFallbacks(ControlNet net, BoundInterval range, BoundVector o, BoundVector[] ds)
        {
            int degree = net.UDegree, count = net.Nu;
            if (net.Nv != 1 || degree < 1 || degree > 25 || count > 65536)
                throw new BoundUnavailable("Audited scalar curve spline degree/control-net guard exceeded.");

            int flatCount = 0;
            double firstNatural = 0, lastNatural = 0;
            int activeSpans = 0;
            if (net.UKnots == null)
            {
                if (count != degree + 1) throw new BoundUnavailable("Invalid scalar Bezier net.");
                flatCount = 2 * (degree + 1);
                firstNatural = 0.0;
                lastNatural = 1.0;
                if (Math.Max(range.Lo, 0.0) <= Math.Min(range.Hi, 1.0)) activeSpans = 1;
            }
            else
            {
                if (net.UKnots.Length != net.UMults.Length || net.UMults[0] != degree + 1 || net.UMults[net.UMults.Length - 1] != degree + 1)
                    throw new BoundUnavailable("Scalar spline refinement requires clamped end knots.");
                for (int i = 0; i < net.UKnots.Length; i++)
                {
                    int maximum = i == 0 || i == net.UKnots.Length - 1 ? degree + 1 : degree;
                    if (!double.IsFinite(net.UKnots[i]) || (i > 0 && net.UKnots[i] <= net.UKnots[i - 1]) || net.UMults[i] < 1 || net.UMults[i] > maximum)
                        throw new BoundUnavailable("Invalid/discontinuous scalar spline knot vector.");
                    if (flatCount + net.UMults[i] > 131072)
                        throw new BoundUnavailable("Scalar flat knot complexity exceeded.");
                    flatCount += net.UMults[i];
                    if (i > 0 && Math.Max(range.Lo, net.UKnots[i - 1]) <= Math.Min(range.Hi, net.UKnots[i]))
                        activeSpans++;
                }
                firstNatural = net.UKnots[0];
                lastNatural = net.UKnots[net.UKnots.Length - 1];
            }

            if (flatCount != count + degree + 1 || !firstNatural.Equals(net.U0) || !lastNatural.Equals(net.U1))
                throw new BoundUnavailable("Scalar natural and flattened knot domains disagree.");

            int totalPending = activeSpans + (range.Lo < net.U0 ? 1 : 0) + (range.Hi > net.U1 ? 1 : 0);
            if (totalPending == 0 || totalPending > 4096)
                throw new BoundUnavailable("Scalar spline span coverage/complexity unresolved.");

            double minWeight = double.PositiveInfinity, maxWeight = 0;
            for (int i = 0; i < count; i++)
            {
                double w = net.Weights[i, 0];
                if (!double.IsFinite(w) || w <= 0)
                    throw new BoundUnavailable("Positive finite scalar spline weights required.");
                minWeight = Math.Min(minWeight, w);
                maxWeight = Math.Max(maxWeight, w);
            }

            bool continued = range.Lo < net.U0 || range.Hi > net.U1;
            double contFactor = continued ? SplineContinuation.AxisFactor(range, net.U0, net.U1, degree, count, net.UKnots, net.UMults) : 1.0;

            var fallbacks = new BoundInterval[ds.Length];
            for (int a = 0; a < ds.Length; a++)
            {
                var d = ds[a];
                BoundInterval? poleHull = null;
                for (int i = 0; i < count; i++)
                {
                    var val = Point(net.Poles[i, 0], o, d);
                    poleHull = poleHull.HasValue ? BoundInterval.Hull(poleHull.Value, val) : val;
                }
                var fb = poleHull.Value;
                if (continued)
                {
                    double center = fb.Lo;
                    double upper = SplineContinuation.ErrorUpper((fb - I(center)).AbsMax, minWeight, maxWeight, contFactor, 1);
                    fb = I(center) + new BoundInterval(-upper, upper);
                }
                fallbacks[a] = fb;
            }
            return fallbacks;
        }

        private static UvEnclosure RefinedBox(ManagedFaceTrims trims)
        {
            UvEnclosure? box = null;
            for (int pass = 0; pass < 2; pass++)
            {
                bool wantOuter = pass == 0;
                for (int lIdx = 0; lIdx < trims.Loops.Length; lIdx++)
                {
                    var loop = trims.Loops[lIdx];
                    if (loop.Outer != wantOuter) continue;
                    for (int eIdx = 0; eIdx < loop.Edges.Length; eIdx++)
                    {
                        var edge = loop.Edges[eIdx];
                        if (box.HasValue &&
                            edge.Box.U.Lo >= box.Value.U.Lo &&
                            edge.Box.U.Hi <= box.Value.U.Hi &&
                            edge.Box.V.Lo >= box.Value.V.Lo &&
                            edge.Box.V.Hi <= box.Value.V.Hi)
                        {
                            continue;
                        }
                        var range = new BoundInterval(edge.First, edge.Last);
                        var next = RefinedUvEdge(edge.Curve, range);
                        box = box.HasValue ? UvEnclosure.Hull(box.Value, next) : next;
                    }
                }
            }
            return box ?? throw new BoundUnavailable("Refined boundary UV enclosure missing.");
        }
        private static UvEnclosure RefinedUvEdge(ManagedPcurve curve, BoundInterval range, int depth = 0)
        {
            if (curve == null || depth > 8 || curve.Kind == ManagedPcurveKind.MaxDepthExceeded)
                throw new BoundUnavailable("Absent/recursive scalar pcurve representation.");
            if (curve.Kind == ManagedPcurveKind.Trimmed)
                return RefinedUvEdge(curve.Basis, range, depth + 1);
            if (curve.Kind == ManagedPcurveKind.Line || curve.Kind == ManagedPcurveKind.Circle || curve.Kind == ManagedPcurveKind.Ellipse
                || curve.Kind == ManagedPcurveKind.Hyperbola || curve.Kind == ManagedPcurveKind.Parabola || curve.Kind == ManagedPcurveKind.OtherConic)
                return new UvEnclosure(Pcurve(curve, range, I(0), I(1), I(0)), Pcurve(curve, range, I(0), I(0), I(1)));
            var net = curve.RequireControlNet();
            var uRange = ScalarSplineBounds.Project(net, range, p => I(0) + I(1) * I(p.X) + I(0) * I(p.Y), true).Range;
            var vRange = ScalarSplineBounds.Project(net, range, p => I(0) + I(0) * I(p.X) + I(1) * I(p.Y), true).Range;
            return new UvEnclosure(uRange, vRange);
        }
        private static UvEnclosure RefinedBox(FaceTrims trims)
        {
            UvEnclosure? box = null;
            // Visit outer loop first so interior cut-hole spline pcurves already enclosed by the outer boundary skip subdivision.
            for (int pass = 0; pass < 2; pass++)
            {
                bool wantOuter = pass == 0;
                for (int lIdx = 0; lIdx < trims.Loops.Count; lIdx++)
                {
                    var loop = trims.Loops[lIdx];
                    if (loop.Outer != wantOuter) continue;
                    for (int eIdx = 0; eIdx < loop.Edges.Count; eIdx++)
                    {
                        var edge = loop.Edges[eIdx];
                        if (box.HasValue &&
                            edge.Box.U.Lo >= box.Value.U.Lo &&
                            edge.Box.U.Hi <= box.Value.U.Hi &&
                            edge.Box.V.Lo >= box.Value.V.Lo &&
                            edge.Box.V.Hi <= box.Value.V.Hi)
                        {
                            continue;
                        }
                        var range = new BoundInterval(edge.First, edge.Last);
                        var next = RefinedUvEdge(edge.Curve, range);
                        box = box.HasValue ? UvEnclosure.Hull(box.Value, next) : next;
                    }
                }
            }
            return box ?? throw new BoundUnavailable("Refined boundary UV enclosure missing.");
        }
        private static UvEnclosure RefinedUvEdge(Geom2d_Curve curve, BoundInterval range, int depth = 0)
        {
            if (curve == null || depth > 8) throw new BoundUnavailable("Absent/recursive scalar pcurve representation.");
            if (curve is Geom2d_TrimmedCurve t)
            {
                using var basis = t.BasisCurve();
                return RefinedUvEdge(basis, range, depth + 1);
            }
            if (curve is Geom2d_Line || curve is Geom2d_Conic)
                return new UvEnclosure(Pcurve(curve, range, I(0), I(1), I(0)), Pcurve(curve, range, I(0), I(0), I(1)));
            var net = ControlNet.Pcurve(curve);
            var uRange = ScalarSplineBounds.Project(net, range, p => I(0) + I(1) * I(p.X) + I(0) * I(p.Y), true).Range;
            var vRange = ScalarSplineBounds.Project(net, range, p => I(0) + I(0) * I(p.X) + I(1) * I(p.Y), true).Range;
            return new UvEnclosure(uRange, vRange);
        }
        internal static BoundInterval Pcurve(Geom2d_Curve curve, BoundInterval range, BoundInterval offset, BoundInterval x, BoundInterval y, int depth = 0, bool refineSpline = true)
        {
            if (curve == null || depth > 8) throw new BoundUnavailable("Absent/recursive scalar pcurve representation.");
            if (curve is Geom2d_TrimmedCurve t)
            { using var basis = t.BasisCurve(); return Pcurve(basis, range, offset, x, y, depth + 1, refineSpline); }
            if (curve is Geom2d_Line l)
            { var a = l.Position(); return ScalarCurveBounds.Line(offset + x * I(a.Location.X) + y * I(a.Location.Y), x * I(a.Direction.X) + y * I(a.Direction.Y), range).Range; }
            if (curve is Geom2d_Conic c)
            {
                double rx, ry;
                if (curve is Geom2d_Circle circle) rx = ry = circle.Radius();
                else if (curve is Geom2d_Ellipse ellipse) { rx = ellipse.MajorRadius(); ry = ellipse.MinorRadius(); }
                else throw new BoundUnavailable("Unbounded scalar pcurve conic family.");
                var a = c.XAxis(); var b = c.YAxis();
                return ScalarCurveBounds.Conic(offset + x * I(a.Location.X) + y * I(a.Location.Y),
                    I(rx) * (x * I(a.Direction.X) + y * I(a.Direction.Y)), I(ry) * (x * I(b.Direction.X) + y * I(b.Direction.Y)), range).Range;
            }
            return ScalarSplineBounds.Project(ControlNet.Pcurve(curve), range, p => offset + x * I(p.X) + y * I(p.Y), refineSpline).Range;
        }
        internal static BoundInterval Pcurve(ManagedPcurve curve, BoundInterval range, BoundInterval offset, BoundInterval x, BoundInterval y, int depth = 0, bool refineSpline = true)
        {
            if (curve == null || depth > 8 || curve.Kind == ManagedPcurveKind.MaxDepthExceeded)
                throw new BoundUnavailable("Absent/recursive scalar pcurve representation.");
            if (curve.Kind == ManagedPcurveKind.Trimmed)
                return Pcurve(curve.Basis, range, offset, x, y, depth + 1, refineSpline);
            if (curve.Kind == ManagedPcurveKind.Line)
            {
                var a = curve.LinePosition;
                return ScalarCurveBounds.Line(offset + x * I(a.Location.X) + y * I(a.Location.Y), x * I(a.Direction.X) + y * I(a.Direction.Y), range).Range;
            }
            if (curve.Kind == ManagedPcurveKind.Circle || curve.Kind == ManagedPcurveKind.Ellipse
                || curve.Kind == ManagedPcurveKind.Hyperbola || curve.Kind == ManagedPcurveKind.Parabola
                || curve.Kind == ManagedPcurveKind.OtherConic)
            {
                if (curve.Kind != ManagedPcurveKind.Circle && curve.Kind != ManagedPcurveKind.Ellipse)
                    throw new BoundUnavailable("Unbounded scalar pcurve conic family.");
                var a = curve.ConicXAxis; var b = curve.ConicYAxis;
                return ScalarCurveBounds.Conic(
                    offset + x * I(a.Location.X) + y * I(a.Location.Y),
                    I(curve.MajorRadius) * (x * I(a.Direction.X) + y * I(a.Direction.Y)),
                    I(curve.MinorRadius) * (x * I(b.Direction.X) + y * I(b.Direction.Y)),
                    range).Range;
            }
            return ScalarSplineBounds.Project(curve.RequireControlNet(), range, p => offset + x * I(p.X) + y * I(p.Y), refineSpline).Range;
        }
        private static BoundInterval Net(ControlNet n, UvEnclosure uv, BoundVector o, BoundVector d)
        {
            BoundInterval? hull = null;
            double minWeight = double.PositiveInfinity, maxWeight = 0;
            for (int i = 0; i < n.Nu; i++) for (int j = 0; j < n.Nv; j++)
            {
                double w = n.Weights[i, j];
                if (!double.IsFinite(w) || w <= 0) throw new BoundUnavailable("Positive finite directional spline weights required.");
                minWeight = Math.Min(minWeight, w); maxWeight = Math.Max(maxWeight, w);
                var value = Point(n.Poles[i, j], o, d);
                hull = hull.HasValue ? BoundInterval.Hull(hull.Value, value) : value;
            }
            if (!hull.HasValue) throw new BoundUnavailable("Empty directional control net.");
            if (uv.U.Lo >= n.U0 && uv.U.Hi <= n.U1 && uv.V.Lo >= n.V0 && uv.V.Hi <= n.V1) return hull.Value;
            var uf = SplineContinuation.AxisFactor(uv.U, n.U0, n.U1, n.UDegree, n.Nu, n.UKnots, n.UMults);
            var vf = n.Nv == 1 ? 1 : SplineContinuation.AxisFactor(uv.V, n.V0, n.V1, n.VDegree, n.Nv, n.VKnots, n.VMults);
            // Centering keeps the signed continuation enclosure useful for data
            // far from the global origin; no native spline conversion is used.
            double center = hull.Value.Lo;
            double radius = (hull.Value - I(center)).AbsMax;
            double upper = SplineContinuation.ErrorUpper(radius, minWeight, maxWeight, uf, vf);
            return I(center) + new BoundInterval(-upper, upper);
        }
    }
}
