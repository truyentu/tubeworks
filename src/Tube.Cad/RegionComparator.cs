using System;
using System.Collections.Generic;
using System.Threading;
using Macad.Occt;
using Tube.Domain;

namespace Tube.Cad
{
    public static class RegionComparator
    {
        // sourceToStraight is always source -> straight; output is brought back first.
        public static RegionComparison Compare(TopoDS_Shape sourceRegion, TopoDS_Shape outputRegion, StationedTransform sourceToStraight, NumericalPolicy policy, CancellationToken cancellation = default)
        {
            if (sourceToStraight == null || policy == null) throw new ArgumentNullException();
            cancellation.ThrowIfCancellationRequested();
            var precision = Math.Max(policy.NativeLinearResolutionMm, policy.RoundoffMm);
            using (var source = BoundedGeometry.Faces(sourceRegion))
            using (var inverseOutput = BoundedGeometry.InverseOutput(outputRegion, sourceToStraight))
            using (var output = BoundedGeometry.Faces(inverseOutput))
                return new RegionComparison(Measure(source, output, precision, cancellation), Measure(output, source, precision, cancellation), precision, policy.GeometryAcceptanceMm);
        }

        private static ProbeCoverage Measure(TopoDS_Shape source, TopoDS_Shape target, double precision, CancellationToken cancellation)
        {
            var probes = new List<Pnt>(256);
            int faces = 0, sampledFaces = 0, edges = 0, sampledEdges = 0, rejected = 0;

            using (var explorer = new TopExp_Explorer(source, TopAbs_ShapeEnum.FACE, TopAbs_ShapeEnum.SHAPE))
            {
                for (; explorer.More(); explorer.Next())
                {
                    cancellation.ThrowIfCancellationRequested();
                    using (var item = explorer.Current())
                    using (var face = item.ToFace())
                    using (var surface = new BRepAdaptor_Surface(face, true))
                    using (var faceDist = new BRepExtrema_DistShapeShape())
                    {
                        if (++faces > 4096) throw new CadException("UnsupportedComplexity", "Comparator face count exceeds4096.");
                        var u0 = surface.FirstUParameter(); var u1 = surface.LastUParameter();
                        var v0 = surface.FirstVParameter(); var v1 = surface.LastVParameter();
                        if (!double.IsFinite(u0) || !double.IsFinite(u1) || !double.IsFinite(v0) || !double.IsFinite(v1))
                            throw new CadException("UnresolvedComparison", "Finite trimmed parameter bounds required.");

                        faceDist.SetDeflection(precision);
                        faceDist.LoadS1(face);

                        bool sampled = false;
                        double du = u1 - u0, dv = v1 - v0;
                        double[] coarse = { 0.25, 0.5, 0.75 };
                        for (int iu = 0; iu < 3; iu++)
                        {
                            double uVal = u0 + du * coarse[iu];
                            for (int iv = 0; iv < 3; iv++)
                            {
                                var point = surface.Value(uVal, v0 + dv * coarse[iv]);
                                // Underlying UV rectangles can include holes/outside trim. Never count those as source material.
                                if (EvalDistance(point, faceDist) <= 2 * precision) { probes.Add(point); sampled = true; }
                                else rejected++;
                            }
                        }

                        // Small diagonal/sliver trims can miss every coarse UV grid point.
                        // Seek a bounded interior observation locally, never infer full coverage.
                        int[] densities = { 8, 16, 32 };
                        for (int dIdx = 0; dIdx < densities.Length && !sampled; dIdx++)
                        {
                            int density = densities[dIdx];
                            for (int i = 0; i < density && !sampled; i++)
                            {
                                double uVal = u0 + du * (i + 0.5) / density;
                                for (int j = 0; j < density && !sampled; j++)
                                {
                                    var point = surface.Value(uVal, v0 + dv * (j + 0.5) / density);
                                    if (EvalDistance(point, faceDist) <= 2 * precision) { probes.Add(point); sampled = true; }
                                    else rejected++;
                                }
                            }
                        }
                        if (sampled) sampledFaces++;
                    }
                }
            }

            using (var explorer = new TopExp_Explorer(source, TopAbs_ShapeEnum.EDGE, TopAbs_ShapeEnum.SHAPE))
            {
                for (; explorer.More(); explorer.Next())
                {
                    using (var item = explorer.Current())
                    using (var edge = item.ToEdge())
                    {
                        if (++edges > 65536) throw new CadException("UnsupportedComplexity", "Comparator edge occurrence count exceeds65536.");
                        if (BRep_Tool.Degenerated(edge)) continue;
                        using (var curve = new BRepAdaptor_Curve(edge))
                        {
                            var first = curve.FirstParameter(); var last = curve.LastParameter();
                            if (!double.IsFinite(first) || !double.IsFinite(last))
                                throw new CadException("UnresolvedComparison", "Finite edge bounds required.");
                            double span = last - first;
                            probes.Add(curve.Value(first));
                            probes.Add(curve.Value(first + 0.25 * span));
                            probes.Add(curve.Value(first + 0.5 * span));
                            probes.Add(curve.Value(first + 0.75 * span));
                            probes.Add(curve.Value(last));
                            sampledEdges++;
                        }
                    }
                }
            }

            if (probes.Count == 0) throw new CadException("UnresolvedComparison", "No bounded surface probes available.");

            double maximum = 0;
            var seenProbes = new HashSet<(long, long, long)>(probes.Count);
            using (var targetIndex = new TargetFaceIndex(target, precision))
            {
                for (int i = 0; i < probes.Count; i++)
                {
                    if ((i & 15) == 0) cancellation.ThrowIfCancellationRequested();
                    var p = probes[i];
                    var key = (
                        BitConverter.DoubleToInt64Bits(p.X),
                        BitConverter.DoubleToInt64Bits(p.Y),
                        BitConverter.DoubleToInt64Bits(p.Z));
                    if (!seenProbes.Add(key))
                        continue;
                    double d = targetIndex.Distance(p, maximum);
                    if (d > maximum) maximum = d;
                }
            }
            return new ProbeCoverage(faces, sampledFaces, edges, sampledEdges, probes.Count, rejected, maximum);
        }

        private static double EvalDistance(Pnt point, BRepExtrema_DistShapeShape loadedS1Extrema)
        {
            using (var maker = new BRepBuilderAPI_MakeVertex(point))
            using (var vertex = maker.Shape())
            {
                loadedS1Extrema.LoadS2(vertex);
                if (!loadedS1Extrema.Perform() || !loadedS1Extrema.IsDone() || loadedS1Extrema.NbSolution() == 0)
                    throw new CadException("UnresolvedComparison", "Native trimmed minimum-distance computation failed.");
                double val = loadedS1Extrema.Value();
                if (!double.IsFinite(val))
                    throw new CadException("UnresolvedComparison", "Native trimmed minimum-distance computation failed.");
                return val;
            }
        }

        private sealed class TargetFaceIndex : IDisposable
        {
            private enum SupportBoundKind : byte
            {
                None = 0,
                Plane = 1,
                Cylinder = 2
            }

            private struct FaceEnvelope
            {
                public double MinX, MinY, MinZ, MaxX, MaxY, MaxZ;
                public SupportBoundKind Kind;
                public double Ox, Oy, Oz;
                public double Dx, Dy, Dz;
                public double Radius;
                public double AnalyticPad;

                public double LowerBoundSq(Pnt p)
                {
                    double bx = p.X < MinX ? (MinX - p.X) : (p.X > MaxX ? (p.X - MaxX) : 0.0);
                    double by = p.Y < MinY ? (MinY - p.Y) : (p.Y > MaxY ? (p.Y - MaxY) : 0.0);
                    double bz = p.Z < MinZ ? (MinZ - p.Z) : (p.Z > MaxZ ? (p.Z - MaxZ) : 0.0);
                    double boxSq = bx * bx + by * by + bz * dz_fix(bz);

                    if (Kind == SupportBoundKind.Plane)
                    {
                        double signed = (p.X - Ox) * Dx + (p.Y - Oy) * Dy + (p.Z - Oz) * Dz;
                        double planeDist = Math.Abs(signed) - AnalyticPad;
                        if (planeDist > 0.0)
                        {
                            double planeSq = planeDist * planeDist;
                            if (planeSq > boxSq) boxSq = planeSq;
                        }
                    }
                    else if (Kind == SupportBoundKind.Cylinder)
                    {
                        double vx = p.X - Ox, vy = p.Y - Oy, vz = p.Z - Oz;
                        double axial = vx * Dx + vy * Dy + vz * Dz;
                        double rx = vx - axial * Dx, ry = vy - axial * Dy, rz = vz - axial * Dz;
                        double radial = Math.Sqrt(rx * rx + ry * ry + rz * rz);
                        double cylDist = Math.Abs(radial - Radius) - AnalyticPad;
                        if (cylDist > 0.0)
                        {
                            double cylSq = cylDist * cylDist;
                            if (cylSq > boxSq) boxSq = cylSq;
                        }
                    }
                    return boxSq;
                }

                private static double dz_fix(double v) => v;
            }

            private readonly List<TopoDS_Shape> faces;
            private readonly FaceEnvelope[] boxes;
            private readonly BRepExtrema_DistShapeShape[] solvers;
            private readonly BRepExtrema_DistShapeShape singleSolver;
            private readonly double precision;
            private int lastHitIndex;

            public TargetFaceIndex(TopoDS_Shape target, double precision)
            {
                this.precision = precision;
                faces = PartitionTopology.Items(target, TopAbs_ShapeEnum.FACE);
                try
                {
                    if (faces.Count <= 1)
                    {
                        singleSolver = new BRepExtrema_DistShapeShape();
                        singleSolver.SetDeflection(precision);
                        singleSolver.LoadS1(target);
                        return;
                    }

                    boxes = new FaceEnvelope[faces.Count];
                    solvers = new BRepExtrema_DistShapeShape[faces.Count];
                    for (int i = 0; i < faces.Count; i++)
                    {
                        var fShape = faces[i];
                        using (var box = new Bnd_Box())
                        {
                            BoundedGeometry.Enclose(fShape, box);
                            double x0 = 0, y0 = 0, z0 = 0, x1 = 0, y1 = 0, z1 = 0;
                            box.Get(ref x0, ref y0, ref z0, ref x1, ref y1, ref z1);
                            double maxTol = Math.Max(
                                BRep_Tool.MaxTolerance(fShape, TopAbs_ShapeEnum.FACE),
                                Math.Max(
                                    BRep_Tool.MaxTolerance(fShape, TopAbs_ShapeEnum.EDGE),
                                    BRep_Tool.MaxTolerance(fShape, TopAbs_ShapeEnum.VERTEX)));
                            double pad = (double.IsFinite(maxTol) && maxTol > 0 ? maxTol : 0.005) + 4.0 * precision;
                            var env = new FaceEnvelope
                            {
                                MinX = x0 - pad,
                                MinY = y0 - pad,
                                MinZ = z0 - pad,
                                MaxX = x1 + pad,
                                MaxY = y1 + pad,
                                MaxZ = z1 + pad,
                                AnalyticPad = pad + 1e-9
                            };

                            using (var face = fShape.ToFace())
                            using (var surf = new BRepAdaptor_Surface(face, false))
                            {
                                var st = surf.GetSurfaceType();
                                if (st == GeomAbs_SurfaceType.Plane)
                                {
                                    var pln = surf.Plane();
                                    var loc = pln.Location;
                                    var dir = pln.Axis.Direction;
                                    double nLen = Math.Sqrt(dir.X * dir.X + dir.Y * dir.Y + dir.Z * dir.Z);
                                    if (nLen > 0.5)
                                    {
                                        env.Kind = SupportBoundKind.Plane;
                                        env.Ox = loc.X; env.Oy = loc.Y; env.Oz = loc.Z;
                                        env.Dx = dir.X / nLen; env.Dy = dir.Y / nLen; env.Dz = dir.Z / nLen;
                                    }
                                }
                                else if (st == GeomAbs_SurfaceType.Cylinder)
                                {
                                    using (var cyl = surf.Cylinder())
                                    {
                                        var axis = cyl.Axis();
                                        var loc = axis.Location;
                                        var dir = axis.Direction;
                                        double aLen = Math.Sqrt(dir.X * dir.X + dir.Y * dir.Y + dir.Z * dir.Z);
                                        if (aLen > 0.5)
                                        {
                                            env.Kind = SupportBoundKind.Cylinder;
                                            env.Ox = loc.X; env.Oy = loc.Y; env.Oz = loc.Z;
                                            env.Dx = dir.X / aLen; env.Dy = dir.Y / aLen; env.Dz = dir.Z / aLen;
                                            env.Radius = cyl.Radius();
                                        }
                                    }
                                }
                            }

                            boxes[i] = env;
                        }
                    }
                }
                catch
                {
                    Dispose();
                    throw;
                }
            }

            public double Distance(Pnt point, double currentMax)
            {
                if (singleSolver != null)
                    return EvalDistance(point, singleSolver);

                using (var maker = new BRepBuilderAPI_MakeVertex(point))
                using (var vertex = maker.Shape())
                {
                    double best = double.PositiveInfinity;
                    double bestSq = double.PositiveInfinity;

                    int first = lastHitIndex;
                    if (boxes[first].LowerBoundSq(point) < bestSq)
                    {
                        double d = EvalFace(first, vertex);
                        best = d;
                        bestSq = d * d;
                        if (best <= currentMax)
                            return best;
                    }

                    int count = faces.Count;
                    for (int i = 0; i < count; i++)
                    {
                        if (i == first) continue;
                        if (boxes[i].LowerBoundSq(point) >= bestSq)
                            continue;
                        double d = EvalFace(i, vertex);
                        if (d < best)
                        {
                            best = d;
                            bestSq = d * d;
                            lastHitIndex = i;
                            if (best <= currentMax)
                                return best;
                        }
                    }

                    if (!double.IsFinite(best))
                        throw new CadException("UnresolvedComparison", "Native trimmed minimum-distance computation failed.");
                    return best;
                }
            }

            private double EvalFace(int index, TopoDS_Shape vertex)
            {
                var solver = solvers[index];
                if (solver == null)
                {
                    solver = new BRepExtrema_DistShapeShape();
                    solver.SetDeflection(precision);
                    solver.LoadS1(faces[index]);
                    solvers[index] = solver;
                }
                solver.LoadS2(vertex);
                if (!solver.Perform() || !solver.IsDone() || solver.NbSolution() == 0)
                    throw new CadException("UnresolvedComparison", "Native trimmed minimum-distance computation failed.");
                double val = solver.Value();
                if (!double.IsFinite(val))
                    throw new CadException("UnresolvedComparison", "Native trimmed minimum-distance computation failed.");
                return val;
            }

            public void Dispose()
            {
                singleSolver?.Dispose();
                if (solvers != null)
                {
                    for (int i = 0; i < solvers.Length; i++)
                        solvers[i]?.Dispose();
                }
                if (faces != null)
                    PartitionTopology.Dispose(faces);
            }
        }
    }
}
