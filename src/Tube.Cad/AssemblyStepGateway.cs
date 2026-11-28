using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading;
using Macad.Occt;
using Macad.Occt.Helper;

namespace Tube.Cad
{
    public sealed class ExtractedAssemblySolid : IDisposable
    {
        public int SolidIndex { get; internal set; }
        public StepSolidNode Node { get; internal set; }
        public TopoDS_Shape WorldSolid { get; internal set; }
        public int PrototypeGroupIndex { get; internal set; }
        public Trsf OriginalPlacementTrsf { get; internal set; }
        public bool HasMirroredPlacement { get; internal set; }
        public int FaceCount { get; internal set; }

        public void Dispose()
        {
            WorldSolid?.Dispose();
            WorldSolid = null;
        }
    }

    public sealed class ImportedAssemblyStep : IDisposable
    {
        public string SourcePath { get; internal set; }
        public StepDocument Document { get; internal set; }
        public StepAssemblyProfile Profile { get; internal set; }
        public IReadOnlyList<ExtractedAssemblySolid> Solids { get; internal set; }

        public void Dispose()
        {
            if (Solids != null)
            {
                for (int i = 0; i < Solids.Count; i++)
                    Solids[i]?.Dispose();
                Solids = null;
            }
        }
    }

    public static class AssemblyStepGateway
    {
        // Must be called inside CadSession.Run.
        public static ImportedAssemblyStep ImportAssembly(string path, CancellationToken cancellation = default)
        {
            var source = Path.GetFullPath(path);
            var document = StepDocument.ParseFile(source, StepDocument.AssemblyMaxRecords);
            var profile = document.InspectAssemblyProfile();
            cancellation.ThrowIfCancellationRequested();

            NativeProfile.Configure();
            using (var reader = new StepReader())
            {
                if (!reader.ReadFromFile(source))
                    throw new CadException("InvalidStep", "OCCT STEP reader rejected the assembly STEP file.");

                using (var rootShape = reader.GetRootShape())
                {
                    if (rootShape == null || rootShape.IsNull())
                        throw new CadException("EmptyShape", "OCCT STEP reader produced an empty root shape.");

                    var rawSolids = PartitionTopology.Items(rootShape, TopAbs_ShapeEnum.SOLID);
                    if (rawSolids.Count == 0)
                    {
                        PartitionTopology.Dispose(rawSolids);
                        throw new CadException("SurfaceOnly", "STEP assembly transfer produced zero solids.");
                    }

                    var extracted = new List<ExtractedAssemblySolid>(rawSolids.Count);
                    var protoRepresentatives = new List<TopoDS_Shape>();
                    var protoLocalCentroids = new List<(double X, double Y, double Z)>();

                    try
                    {
                        var prototypeIds = new int[rawSolids.Count];
                        var trsfs = new Trsf[rawSolids.Count];
                        var mirrored = new bool[rawSolids.Count];

                        for (int i = 0; i < rawSolids.Count; i++)
                        {
                            cancellation.ThrowIfCancellationRequested();
                            var raw = rawSolids[i];
                            using var loc = raw.Location();
                            var trsf = loc.Transformation();
                            trsfs[i] = trsf;
                            mirrored[i] = trsf.IsNegative();

                            int foundProto = -1;
                            for (int p = 0; p < protoRepresentatives.Count; p++)
                            {
                                if (raw.IsPartner(protoRepresentatives[p]))
                                {
                                    foundProto = p;
                                    break;
                                }
                            }
                            if (foundProto < 0)
                            {
                                foundProto = protoRepresentatives.Count;
                                protoRepresentatives.Add(raw);
                                if (profile.IsHierarchicalAssembly)
                                {
                                    using var idLoc = new TopLoc_Location();
                                    using var unloc = raw.Located(idLoc);
                                    protoLocalCentroids.Add(ComputeVertexCentroid(unloc));
                                }
                            }
                            prototypeIds[i] = foundProto;
                        }

                        var worldSolids = new TopoDS_Shape[rawSolids.Count];
                        var faceCounts = new int[rawSolids.Count];
                        var worldCentroids = profile.IsHierarchicalAssembly ? new (double X, double Y, double Z)[rawSolids.Count] : null;

                        try
                        {
                            for (int i = 0; i < rawSolids.Count; i++)
                            {
                                cancellation.ThrowIfCancellationRequested();
                                var raw = rawSolids[i];
                                TopoDS_Shape world;
                                if (!AllLocationsIdentity(raw))
                                {
                                    using var idLoc = new TopLoc_Location();
                                    using var unlocated = raw.Located(idLoc);
                                    using var xform = new BRepBuilderAPI_Transform(unlocated, trsfs[i], true);
                                    if (!xform.IsDone())
                                        throw new CadException("AssemblyPlacementFailure", "Failed to bake world transform on solid index " + i);
                                    world = xform.Shape();
                                }
                                else
                                {
                                    world = raw;
                                    rawSolids[i] = null; // transfer ownership to worldSolids
                                }

                                worldSolids[i] = world;
                                faceCounts[i] = CountFaces(world);
                                if (worldCentroids != null)
                                    worldCentroids[i] = ComputeVertexCentroid(world);
                            }

                            var matchedNodes = MatchNodesToSolids(document, profile, prototypeIds, protoLocalCentroids, worldSolids, worldCentroids, faceCounts);

                            for (int i = 0; i < worldSolids.Length; i++)
                            {
                                var node = matchedNodes[i];
                                var ownedShape = worldSolids[i];
                                worldSolids[i] = null;
                                extracted.Add(new ExtractedAssemblySolid
                                {
                                    SolidIndex = i,
                                    Node = node,
                                    WorldSolid = ownedShape,
                                    PrototypeGroupIndex = prototypeIds[i],
                                    OriginalPlacementTrsf = trsfs[i],
                                    HasMirroredPlacement = mirrored[i],
                                    FaceCount = faceCounts[i]
                                });
                            }

                            return new ImportedAssemblyStep
                            {
                                SourcePath = source,
                                Document = document,
                                Profile = profile,
                                Solids = Array.AsReadOnly(extracted.ToArray())
                            };
                        }
                        catch
                        {
                            for (int i = 0; i < worldSolids.Length; i++)
                                worldSolids[i]?.Dispose();
                            throw;
                        }
                    }
                    catch
                    {
                        for (int i = 0; i < extracted.Count; i++)
                            extracted[i]?.Dispose();
                        throw;
                    }
                    finally
                    {
                        for (int i = 0; i < rawSolids.Count; i++)
                            rawSolids[i]?.Dispose();
                    }
                }
            }
        }

        private static StepSolidNode[] MatchNodesToSolids(
            StepDocument document,
            StepAssemblyProfile profile,
            int[] prototypeIds,
            List<(double X, double Y, double Z)> protoLocalCentroids,
            TopoDS_Shape[] worldSolids,
            (double X, double Y, double Z)[] worldCentroids,
            int[] faceCounts)
        {
            int n = faceCounts.Length;
            var result = new StepSolidNode[n];
            var nodes = profile.SolidNodes;

            if (nodes == null || nodes.Count == 0)
            {
                for (int i = 0; i < n; i++)
                    result[i] = CreateFallbackNode(i, faceCounts[i]);
                return result;
            }

            if (nodes.Count == n)
            {
                bool directMatch = true;
                for (int i = 0; i < n; i++)
                {
                    if (nodes[i].ExpectedFaceCount > 0 && nodes[i].ExpectedFaceCount != faceCounts[i])
                    {
                        directMatch = false;
                        break;
                    }
                    if (profile.IsHierarchicalAssembly && worldCentroids != null && prototypeIds[i] < protoLocalCentroids.Count)
                    {
                        var lc = protoLocalCentroids[prototypeIds[i]];
                        var trsf = nodes[i].OcctWorldTransform ?? nodes[i].WorldTransform;
                        var expectedWorld = trsf.TransformPoint(lc.X, lc.Y, lc.Z);
                        var wc = worldCentroids[i];
                        double dx = expectedWorld.X - wc.X, dy = expectedWorld.Y - wc.Y, dz = expectedWorld.Z - wc.Z;
                        if (dx * dx + dy * dy + dz * dz > 4.0) // > 2 mm centroid discrepancy
                        {
                            directMatch = false;
                            break;
                        }
                    }
                }

                if (directMatch)
                {
                    for (int i = 0; i < n; i++)
                    {
                        result[i] = CloneNodeWithIndex(nodes[i], i);
                    }
                    return result;
                }
            }

            // Compute OCCT world centroids lazily if not yet populated (e.g. flattened multi-body when nodes.Count != n)
            if (worldCentroids == null && worldSolids != null)
            {
                worldCentroids = new (double X, double Y, double Z)[n];
                for (int i = 0; i < n; i++)
                    worldCentroids[i] = worldSolids[i] != null ? ComputeVertexCentroid(worldSolids[i]) : (0.0, 0.0, 0.0);
            }

            // Compute Part 21 local centroids per unique MANIFOLD_SOLID_BREP entity lazily
            var part21LocalCache = new Dictionary<int, (bool Valid, (double X, double Y, double Z) Pt)>();
            var hasExpectedCentroid = new bool[nodes.Count];
            var expectedOcctWorld = new (double X, double Y, double Z)[nodes.Count];
            var expectedIsoWorld = new (double X, double Y, double Z)[nodes.Count];

            if (document != null)
            {
                for (int k = 0; k < nodes.Count; k++)
                {
                    var nd = nodes[k];
                    int msbId = nd.ManifoldSolidEntityId;
                    if (msbId <= 0) continue;
                    if (!part21LocalCache.TryGetValue(msbId, out var cachedLocal))
                    {
                        bool ok = document.TryComputeManifoldSolidLocalCentroidMm(msbId, nd.LocalLengthScaleToMm, out var lcPt);
                        cachedLocal = (ok, lcPt);
                        part21LocalCache[msbId] = cachedLocal;
                    }
                    if (cachedLocal.Valid)
                    {
                        hasExpectedCentroid[k] = true;
                        var isoTrsf = nd.WorldTransform ?? StepAssemblyTransform.Identity;
                        var occtTrsf = nd.OcctWorldTransform ?? isoTrsf;
                        expectedIsoWorld[k] = isoTrsf.TransformPoint(cachedLocal.Pt.X, cachedLocal.Pt.Y, cachedLocal.Pt.Z);
                        expectedOcctWorld[k] = occtTrsf.TransformPoint(cachedLocal.Pt.X, cachedLocal.Pt.Y, cachedLocal.Pt.Z);
                    }
                }
            }

            // Greedy spatial + topological assignment (handles both nodes.Count == n out-of-order AND nodes.Count != n partial transfer!)
            var usedNodes = new bool[nodes.Count];
            bool exactCountMatch = nodes.Count == n;

            for (int i = 0; i < n; i++)
            {
                int bestIdx = -1;
                int bestFaceDiff = int.MaxValue;
                double bestDistSq = double.PositiveInfinity;
                double bestScore = double.PositiveInfinity;

                for (int k = 0; k < nodes.Count; k++)
                {
                    if (usedNodes[k]) continue;
                    int faceDiff = (nodes[k].ExpectedFaceCount > 0 || nodes[k].ManifoldSolidEntityId > 0)
                        ? Math.Abs(nodes[k].ExpectedFaceCount - faceCounts[i])
                        : 0;
                    double distSq = 0.0;
                    if (worldCentroids != null)
                    {
                        var wc = worldCentroids[i];
                        if (hasExpectedCentroid[k])
                        {
                            var e1 = expectedOcctWorld[k];
                            double dx1 = e1.X - wc.X, dy1 = e1.Y - wc.Y, dz1 = e1.Z - wc.Z;
                            double d1 = dx1 * dx1 + dy1 * dy1 + dz1 * dz1;

                            var e2 = expectedIsoWorld[k];
                            double dx2 = e2.X - wc.X, dy2 = e2.Y - wc.Y, dz2 = e2.Z - wc.Z;
                            double d2 = dx2 * dx2 + dy2 * dy2 + dz2 * dz2;
                            distSq = d1 <= d2 ? d1 : d2;
                        }
                        else if (profile.IsHierarchicalAssembly && prototypeIds[i] < protoLocalCentroids.Count && nodes[k].ManifoldSolidEntityId <= 0)
                        {
                            var lc = protoLocalCentroids[prototypeIds[i]];
                            var trsf = nodes[k].OcctWorldTransform ?? nodes[k].WorldTransform;
                            var exp = trsf.TransformPoint(lc.X, lc.Y, lc.Z);
                            double dx = exp.X - wc.X, dy = exp.Y - wc.Y, dz = exp.Z - wc.Z;
                            distSq = dx * dx + dy * dy + dz * dz;
                        }
                        else if (document != null && nodes[k].ManifoldSolidEntityId > 0)
                        {
                            distSq = 1e8;
                        }
                    }

                    double score = faceDiff * 1e9 + distSq + Math.Abs(k - i) * 1e-3;
                    if (score < bestScore)
                    {
                        bestScore = score;
                        bestIdx = k;
                        bestFaceDiff = faceDiff;
                        bestDistSq = distSq;
                    }
                }

                bool acceptable = bestIdx >= 0 && (
                    exactCountMatch ||
                    (bestFaceDiff == 0 && (!hasExpectedCentroid[bestIdx] || bestDistSq <= 2500.0)) ||
                    (hasExpectedCentroid[bestIdx] && bestDistSq <= 64.0));

                if (acceptable)
                {
                    usedNodes[bestIdx] = true;
                    result[i] = CloneNodeWithIndex(nodes[bestIdx], i);
                }
                else
                {
                    result[i] = CreateFallbackNode(i, faceCounts[i]);
                }
            }
            return result;
        }

        private static StepSolidNode CloneNodeWithIndex(StepSolidNode src, int solidIndex) => new StepSolidNode
        {
            SolidIndex = solidIndex,
            ManifoldSolidEntityId = src.ManifoldSolidEntityId,
            ProductDefinitionEntityId = src.ProductDefinitionEntityId,
            RawStepName = src.RawStepName,
            AssemblyPath = src.AssemblyPath,
            CleanPartName = src.CleanPartName,
            InstanceTag = src.InstanceTag,
            ExpectedFaceCount = src.ExpectedFaceCount,
            WorldTransform = src.WorldTransform,
            OcctWorldTransform = src.OcctWorldTransform,
            LocalLengthScaleToMm = src.LocalLengthScaleToMm
        };

        private static StepSolidNode CreateFallbackNode(int index, int faceCount)
        {
            string tag = "Body_" + (index + 1).ToString("D3", CultureInfo.InvariantCulture);
            return new StepSolidNode
            {
                SolidIndex = index,
                RawStepName = string.Empty,
                AssemblyPath = tag,
                CleanPartName = tag,
                InstanceTag = tag,
                ExpectedFaceCount = faceCount,
                WorldTransform = StepAssemblyTransform.Identity
            };
        }

        private static bool AllLocationsIdentity(TopoDS_Shape shape)
        {
            using (var rootLoc = shape.Location())
            {
                if (!rootLoc.IsIdentity())
                    return false;
            }
            foreach (var type in new[] { TopAbs_ShapeEnum.FACE, TopAbs_ShapeEnum.EDGE, TopAbs_ShapeEnum.VERTEX })
            {
                using (var exp = new TopExp_Explorer(shape, type, TopAbs_ShapeEnum.SHAPE))
                {
                    for (; exp.More(); exp.Next())
                    {
                        using var cur = exp.Current();
                        using var loc = cur.Location();
                        if (!loc.IsIdentity())
                            return false;
                    }
                }
            }
            return true;
        }

        private static int CountFaces(TopoDS_Shape shape)
        {
            int count = 0;
            using (var exp = new TopExp_Explorer(shape, TopAbs_ShapeEnum.FACE, TopAbs_ShapeEnum.SHAPE))
                for (; exp.More(); exp.Next()) count++;
            return count;
        }

        private static (double X, double Y, double Z) ComputeVertexCentroid(TopoDS_Shape shape)
        {
            double sx = 0, sy = 0, sz = 0;
            int n = 0;
            using (var map = new TopTools_IndexedMapOfShape())
            using (var exp = new TopExp_Explorer(shape, TopAbs_ShapeEnum.VERTEX, TopAbs_ShapeEnum.SHAPE))
            {
                for (; exp.More(); exp.Next())
                {
                    using var vShape = exp.Current();
                    int prev = map.Size();
                    map.Add(vShape);
                    if (map.Size() == prev) continue;
                    using var vertex = vShape.ToVertex();
                    var p = BRep_Tool.Pnt(vertex);
                    sx += p.X; sy += p.Y; sz += p.Z;
                    n++;
                }
            }
            return n > 0 ? (sx / n, sy / n, sz / n) : (0.0, 0.0, 0.0);
        }
    }
}
