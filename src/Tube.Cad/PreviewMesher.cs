using System;
using System.Collections.Generic;
using System.Threading;
using Macad.Occt;
using Macad.Occt.Helper;
using Tube.Contracts;
using Tube.Domain;

namespace Tube.Cad
{
    internal sealed class CachedSourceMesh
    {
        internal double[] Positions { get; }
        internal double[] Normals { get; }
        internal int[] TriangleIndices { get; }
        internal int[] TriangleSourceSegmentIndices { get; }
        internal PreviewVec3 BoundsMin { get; }
        internal PreviewVec3 BoundsMax { get; }

        internal CachedSourceMesh(
            double[] positions,
            double[] normals,
            int[] triangleIndices,
            int[] triangleSourceSegmentIndices,
            PreviewVec3 boundsMin,
            PreviewVec3 boundsMax)
        {
            Positions = positions;
            Normals = normals;
            TriangleIndices = triangleIndices;
            TriangleSourceSegmentIndices = triangleSourceSegmentIndices;
            BoundsMin = boundsMin;
            BoundsMax = boundsMax;
        }
    }

    public static class PreviewMesher
    {
        public const double DefaultLinearDeflectionMm = 0.1;
        public const int MaxGhostNonTubeTriangles = 35_000;

        public static PreviewArtifact BuildAssemblyContextPreview(
            AssemblySessionCache.CachedAssemblyEntry asmEntry,
            string jobId,
            string inputSha256,
            CancellationToken cancellation = default)
        {
            if (asmEntry == null) throw new ArgumentNullException(nameof(asmEntry));
            var baseMesh = asmEntry.BaseContextMesh;
            if (baseMesh == null)
            {
                baseMesh = BuildCachedAssemblyContextMesh(asmEntry, cancellation);
                asmEntry.BaseContextMesh = baseMesh;
            }

            var artifact = new PreviewArtifact
            {
                SchemaVersion = 1,
                JobId = jobId,
                InputSha256 = inputSha256.ToLowerInvariant(),
                CoordinateSpace = "AssemblyContext",
                Units = "mm",
                IsApproximation = true,
                LinearDeflectionMm = DefaultLinearDeflectionMm,
                Positions = baseMesh.Positions,
                Normals = baseMesh.Normals,
                TriangleIndices = baseMesh.TriangleIndices,
                TriangleSolidIndices = baseMesh.TriangleSolidIndices,
                BoundsMin = new PreviewVec3 { X = baseMesh.BoundsMin.X, Y = baseMesh.BoundsMin.Y, Z = baseMesh.BoundsMin.Z },
                BoundsMax = new PreviewVec3 { X = baseMesh.BoundsMax.X, Y = baseMesh.BoundsMax.Y, Z = baseMesh.BoundsMax.Z }
            };
            artifact.Validate(jobId, inputSha256);
            return artifact;
        }

        public static PreviewArtifact BuildSourcePreview(TopoDS_Shape sourceShape, string jobId, string inputSha256, DatumResult datum = null)
        {
            if (datum != null)
            {
                var baseMesh = BuildBaseSourceMesh(sourceShape, datum.Scope);
                return MaterializeSourcePreview(baseMesh, jobId, inputSha256, datum);
            }

            var artifact = BuildMeshCore(sourceShape, jobId, inputSha256, "Source");
            artifact.Validate(jobId, inputSha256);
            return artifact;
        }

        internal static CachedSourceMesh BuildBaseSourceMesh(TopoDS_Shape shape, ScopeResult scope)
        {
            if (shape == null || shape.IsNull())
                throw new ArgumentNullException(nameof(shape));
            if (scope == null)
                throw new ArgumentNullException(nameof(scope));

            int segmentCount = scope.Chain.Segments.Count;
            var faceOwners = scope.FaceSegmentIndices;

            var posList = new List<double>(4096);
            var normList = new List<double>(4096);
            var cleanIndices = new List<int>(4096);
            var srcSegOwners = new List<int>(1536);
            double minX = double.PositiveInfinity, minY = double.PositiveInfinity, minZ = double.PositiveInfinity;
            double maxX = double.NegativeInfinity, maxY = double.NegativeInfinity, maxZ = double.NegativeInfinity;

            using (var copier = new BRepBuilderAPI_Copy(shape, true, false))
            {
                if (!copier.IsDone())
                    throw new CadException("PreviewMeshCopyFailed", "Independent copy before preview tessellation failed.");
                using (var copy = copier.Shape())
                {
                    // Single connected-solid tessellation pass (getNormals: false avoids wasted whole-shape normal allocation
                    // while populating conformant shared-edge Poly_Triangulation on every face of copy).
                    var checkMesh = TriangulationHelper.GetTriangulation(copy, false);
                    if (checkMesh == null || checkMesh.Vertices == null || checkMesh.Indices == null || checkMesh.Vertices.Length < 3 || checkMesh.Indices.Length < 3)
                        throw new CadException("PreviewMeshFailed", "OCCT triangulation returned an empty or incomplete mesh.");

                    var segCompounds = new TopoDS_Compound[segmentCount];
                    var segFaceCounts = new int[segmentCount];
                    try
                    {
                        using (var builder = new BRep_Builder())
                        using (var explorer = new TopExp_Explorer(copy, TopAbs_ShapeEnum.FACE, TopAbs_ShapeEnum.SHAPE))
                        {
                            int faceIdx = 0;
                            for (; explorer.More(); explorer.Next(), faceIdx++)
                            {
                                int srcSegIdx = faceIdx < faceOwners.Count ? faceOwners[faceIdx] : -1;
                                if (srcSegIdx < 0 || srcSegIdx >= segmentCount)
                                    continue;
                                if (segCompounds[srcSegIdx] == null)
                                {
                                    var cmp = new TopoDS_Compound();
                                    builder.MakeCompound(cmp);
                                    segCompounds[srcSegIdx] = cmp;
                                }
                                using (var fShape = explorer.Current())
                                {
                                    builder.Add(segCompounds[srcSegIdx], fShape);
                                    segFaceCounts[srcSegIdx]++;
                                }
                            }
                        }

                        for (int srcSegIdx = 0; srcSegIdx < segmentCount; srcSegIdx++)
                        {
                            if (segFaceCounts[srcSegIdx] == 0 || segCompounds[srcSegIdx] == null)
                                continue;

                            var segMesh = TriangulationHelper.GetTriangulation(segCompounds[srcSegIdx], true);
                            if (segMesh?.Vertices == null || segMesh.Indices == null || segMesh.Vertices.Length < 3 || segMesh.Indices.Length < 3)
                                continue;

                            int vertexBase = posList.Count / 3;
                            var rawVerts = segMesh.Vertices;
                            var rawNorms = segMesh.Normals;
                            var rawIdx = segMesh.Indices;
                            int segVertCount = rawVerts.Length;

                            for (int v = 0; v < segVertCount; v++)
                            {
                                var p = rawVerts[v];
                                posList.Add(p.X);
                                posList.Add(p.Y);
                                posList.Add(p.Z);
                                if (p.X < minX) minX = p.X;
                                if (p.Y < minY) minY = p.Y;
                                if (p.Z < minZ) minZ = p.Z;
                                if (p.X > maxX) maxX = p.X;
                                if (p.Y > maxY) maxY = p.Y;
                                if (p.Z > maxZ) maxZ = p.Z;

                                double nx = 0.0, ny = 0.0, nz = 0.0;
                                if (rawNorms != null && v < rawNorms.Length)
                                {
                                    var n = rawNorms[v];
                                    double len = Math.Sqrt(n.X * n.X + n.Y * n.Y + n.Z * n.Z);
                                    if (double.IsFinite(len) && len > 1e-6)
                                    {
                                        nx = n.X / len;
                                        ny = n.Y / len;
                                        nz = n.Z / len;
                                    }
                                }
                                normList.Add(nx);
                                normList.Add(ny);
                                normList.Add(nz);
                            }

                            int lastSegIdx = segmentCount - 1;
                            bool isClosedSplitSeg0 = srcSegIdx == 0 && scope.Chain.ClosedLoopSplitPoint.HasValue;
                            Vec3 splitPt = isClosedSplitSeg0 ? scope.Chain.ClosedLoopSplitPoint.Value : default;
                            Vec3 splitDir = isClosedSplitSeg0 ? scope.Chain.Segments[0].StartTangent : default;

                            for (int t = 0; t + 2 < rawIdx.Length; t += 3)
                            {
                                int l0 = rawIdx[t];
                                int l1 = rawIdx[t + 1];
                                int l2 = rawIdx[t + 2];
                                if (l0 < 0 || l0 >= segVertCount || l1 < 0 || l1 >= segVertCount || l2 < 0 || l2 >= segVertCount)
                                    continue;
                                if (l0 == l1 || l1 == l2 || l2 == l0)
                                    continue;
                                cleanIndices.Add(vertexBase + l0);
                                cleanIndices.Add(vertexBase + l1);
                                cleanIndices.Add(vertexBase + l2);

                                int ownerSeg = srcSegIdx;
                                if (isClosedSplitSeg0)
                                {
                                    var p0 = rawVerts[l0];
                                    var p1 = rawVerts[l1];
                                    var p2 = rawVerts[l2];
                                    var centroid = new Vec3((p0.X + p1.X + p2.X) / 3.0, (p0.Y + p1.Y + p2.Y) / 3.0, (p0.Z + p1.Z + p2.Z) / 3.0);
                                    if ((centroid - splitPt).Dot(splitDir) < 0.0)
                                        ownerSeg = lastSegIdx;
                                }
                                srcSegOwners.Add(ownerSeg);
                            }
                        }
                    }
                    finally
                    {
                        for (int i = 0; i < segCompounds.Length; i++)
                            segCompounds[i]?.Dispose();
                    }
                }
            }

            if (cleanIndices.Count < 3)
                throw new CadException("PreviewMeshFailed", "No non-degenerate triangles survived segmented preview extraction.");

            var positions = posList.ToArray();
            var normals = normList.ToArray();
            for (int t = 0; t + 2 < cleanIndices.Count; t += 3)
            {
                FillFallbackNormalIfZero(positions, normals, cleanIndices[t], cleanIndices[t + 1], cleanIndices[t + 2]);
            }

            int totalVertCount = positions.Length / 3;
            for (int v = 0; v < totalVertCount; v++)
            {
                double nx = normals[v * 3], ny = normals[v * 3 + 1], nz = normals[v * 3 + 2];
                if (nx * nx + ny * ny + nz * nz <= 1e-12)
                {
                    normals[v * 3] = 0;
                    normals[v * 3 + 1] = 0;
                    normals[v * 3 + 2] = 1;
                }
            }

            return new CachedSourceMesh(
                positions,
                normals,
                cleanIndices.ToArray(),
                srcSegOwners.ToArray(),
                new PreviewVec3 { X = minX, Y = minY, Z = minZ },
                new PreviewVec3 { X = maxX, Y = maxY, Z = maxZ });
        }

        internal static PreviewArtifact MaterializeSourcePreview(CachedSourceMesh baseMesh, string jobId, string inputSha256, DatumResult datum)
        {
            if (baseMesh == null) throw new ArgumentNullException(nameof(baseMesh));
            if (datum == null) throw new ArgumentNullException(nameof(datum));

            int segCount = datum.Scope.Chain.Segments.Count;
            var posBySrcSeg = new int[segCount];
            for (int s = 0; s < segCount; s++)
                posBySrcSeg[s] = -1;
            for (int pos = 0; pos < datum.Segments.Count; pos++)
                posBySrcSeg[datum.Segments[pos].SourceSegmentIndex] = pos;

            var srcOwners = baseMesh.TriangleSourceSegmentIndices;
            var mappedOwners = new int[srcOwners.Length];
            for (int t = 0; t < srcOwners.Length; t++)
            {
                int src = srcOwners[t];
                mappedOwners[t] = (src >= 0 && src < segCount) ? posBySrcSeg[src] : -1;
            }

            var artifact = new PreviewArtifact
            {
                SchemaVersion = 1,
                JobId = jobId,
                InputSha256 = inputSha256.ToLowerInvariant(),
                CoordinateSpace = "Source",
                Units = "mm",
                IsApproximation = true,
                LinearDeflectionMm = DefaultLinearDeflectionMm,
                Positions = baseMesh.Positions,
                Normals = baseMesh.Normals,
                TriangleIndices = baseMesh.TriangleIndices,
                TriangleSegmentIndices = mappedOwners,
                BoundsMin = new PreviewVec3 { X = baseMesh.BoundsMin.X, Y = baseMesh.BoundsMin.Y, Z = baseMesh.BoundsMin.Z },
                BoundsMax = new PreviewVec3 { X = baseMesh.BoundsMax.X, Y = baseMesh.BoundsMax.Y, Z = baseMesh.BoundsMax.Z }
            };

            AttachSourceOverlays(artifact, datum);
            artifact.Validate(jobId, inputSha256);
            return artifact;
        }

        public static PreviewArtifact BuildStraightPreview(TopoDS_Shape straightShape, string jobId, string inputSha256, DatumResult datum = null)
        {
            var artifact = BuildMeshCore(straightShape, jobId, inputSha256, "Straight");
            if (datum != null)
                AttachStraightOverlays(artifact, datum);
            artifact.Validate(jobId, inputSha256);
            return artifact;
        }

        private static PreviewArtifact BuildMeshCore(TopoDS_Shape shape, string jobId, string inputSha256, string space)
        {
            if (shape == null || shape.IsNull())
                throw new ArgumentNullException(nameof(shape));

            TriangulationData mesh;
            using (var copier = new BRepBuilderAPI_Copy(shape, true, false))
            {
                if (!copier.IsDone())
                    throw new CadException("PreviewMeshCopyFailed", "Independent copy before preview tessellation failed.");
                using (var copy = copier.Shape())
                {
                    mesh = TriangulationHelper.GetTriangulation(copy, true);
                }
            }

            if (mesh == null || mesh.Vertices == null || mesh.Indices == null || mesh.Vertices.Length < 3 || mesh.Indices.Length < 3)
                throw new CadException("PreviewMeshFailed", "OCCT triangulation returned an empty or incomplete mesh.");

            var rawVertices = mesh.Vertices;
            var rawNormals = mesh.Normals;
            var rawIndices = mesh.Indices;
            int vertexCount = rawVertices.Length;

            var positions = new double[vertexCount * 3];
            var normals = new double[vertexCount * 3];
            double minX = double.PositiveInfinity, minY = double.PositiveInfinity, minZ = double.PositiveInfinity;
            double maxX = double.NegativeInfinity, maxY = double.NegativeInfinity, maxZ = double.NegativeInfinity;

            for (int v = 0; v < vertexCount; v++)
            {
                var p = rawVertices[v];
                positions[v * 3] = p.X;
                positions[v * 3 + 1] = p.Y;
                positions[v * 3 + 2] = p.Z;
                if (p.X < minX) minX = p.X;
                if (p.Y < minY) minY = p.Y;
                if (p.Z < minZ) minZ = p.Z;
                if (p.X > maxX) maxX = p.X;
                if (p.Y > maxY) maxY = p.Y;
                if (p.Z > maxZ) maxZ = p.Z;

                if (rawNormals != null && v < rawNormals.Length)
                {
                    var n = rawNormals[v];
                    double len = Math.Sqrt(n.X * n.X + n.Y * n.Y + n.Z * n.Z);
                    if (double.IsFinite(len) && len > 1e-6)
                    {
                        normals[v * 3] = n.X / len;
                        normals[v * 3 + 1] = n.Y / len;
                        normals[v * 3 + 2] = n.Z / len;
                    }
                }
            }

            var cleanIndices = new List<int>(rawIndices.Length);
            for (int t = 0; t + 2 < rawIndices.Length; t += 3)
            {
                int i0 = rawIndices[t];
                int i1 = rawIndices[t + 1];
                int i2 = rawIndices[t + 2];
                if (i0 < 0 || i0 >= vertexCount || i1 < 0 || i1 >= vertexCount || i2 < 0 || i2 >= vertexCount)
                    continue;
                if (i0 == i1 || i1 == i2 || i2 == i0)
                    continue;
                cleanIndices.Add(i0);
                cleanIndices.Add(i1);
                cleanIndices.Add(i2);

                FillFallbackNormalIfZero(positions, normals, i0, i1, i2);
            }

            if (cleanIndices.Count < 3)
                throw new CadException("PreviewMeshFailed", "No non-degenerate triangles survived preview extraction.");

            for (int v = 0; v < vertexCount; v++)
            {
                double nx = normals[v * 3], ny = normals[v * 3 + 1], nz = normals[v * 3 + 2];
                if (nx * nx + ny * ny + nz * nz <= 1e-12)
                {
                    normals[v * 3] = 0;
                    normals[v * 3 + 1] = 0;
                    normals[v * 3 + 2] = 1;
                }
            }

            return new PreviewArtifact
            {
                SchemaVersion = 1,
                JobId = jobId,
                InputSha256 = inputSha256.ToLowerInvariant(),
                CoordinateSpace = space,
                Units = "mm",
                IsApproximation = true,
                LinearDeflectionMm = DefaultLinearDeflectionMm,
                Positions = positions,
                Normals = normals,
                TriangleIndices = cleanIndices.ToArray(),
                BoundsMin = new PreviewVec3 { X = minX, Y = minY, Z = minZ },
                BoundsMax = new PreviewVec3 { X = maxX, Y = maxY, Z = maxZ }
            };
        }

        private static void FillFallbackNormalIfZero(double[] positions, double[] normals, int i0, int i1, int i2)
        {
            double ax = positions[i1 * 3] - positions[i0 * 3];
            double ay = positions[i1 * 3 + 1] - positions[i0 * 3 + 1];
            double az = positions[i1 * 3 + 2] - positions[i0 * 3 + 2];
            double bx = positions[i2 * 3] - positions[i0 * 3];
            double by = positions[i2 * 3 + 1] - positions[i0 * 3 + 1];
            double bz = positions[i2 * 3 + 2] - positions[i0 * 3 + 2];
            double cx = ay * bz - az * by;
            double cy = az * bx - ax * bz;
            double cz = ax * by - ay * bx;
            double len = Math.Sqrt(cx * cx + cy * cy + cz * cz);
            double fnx = len > 1e-9 ? cx / len : 0.0;
            double fny = len > 1e-9 ? cy / len : 0.0;
            double fnz = len > 1e-9 ? cz / len : 1.0;

            int[] verts = { i0, i1, i2 };
            for (int k = 0; k < 3; k++)
            {
                int v = verts[k];
                double nx = normals[v * 3], ny = normals[v * 3 + 1], nz = normals[v * 3 + 2];
                if (nx * nx + ny * ny + nz * nz <= 1e-12)
                {
                    normals[v * 3] = fnx;
                    normals[v * 3 + 1] = fny;
                    normals[v * 3 + 2] = fnz;
                }
            }
        }

        private static void AttachSourceOverlays(PreviewArtifact artifact, DatumResult datum)
        {
            var posA = datum.EndA.Marker;
            var posB = datum.EndB.Marker;
            if (datum.Scope.Chain.IsClosedLoopSplit)
            {
                double sepA = Math.Min(4.0, 0.25 * Math.Max(1.0, datum.EndA.Projection.MaxMm));
                double sepB = Math.Min(4.0, 0.25 * Math.Max(1.0, datum.EndB.Projection.MaxMm));
                posA = posA - datum.EndA.OutwardTangent * sepA;
                posB = posB - datum.EndB.OutwardTangent * sepB;
            }

            artifact.Markers = new[]
            {
                new PreviewMarker
                {
                    Id = "A",
                    Selected = datum.StartEndId == "A",
                    Position = ToVec(posA),
                    OutwardTangent = ToVec(datum.EndA.OutwardTangent)
                },
                new PreviewMarker
                {
                    Id = "B",
                    Selected = datum.StartEndId == "B",
                    Position = ToVec(posB),
                    OutwardTangent = ToVec(datum.EndB.OutwardTangent)
                }
            };

            var f0 = datum.Segments[0].StartFrame;
            double triadScale = Math.Max(15.0, datum.Scope.Chain.OuterDiameterMm * 0.8);
            artifact.InitialTriad = new PreviewTriad
            {
                Origin = ToVec(f0.Origin),
                AxisR = ToVec(f0.R),
                AxisS = ToVec(f0.S),
                AxisT = ToVec(f0.T),
                ScaleMm = triadScale
            };

            var polylines = new List<PreviewPolyline>(datum.Segments.Count);
            for (int pos = 0; pos < datum.Segments.Count; pos++)
            {
                var dseg = datum.Segments[pos];
                if (dseg.Kind == CarrierSegmentKind.Line)
                {
                    polylines.Add(new PreviewPolyline
                    {
                        Kind = "CenterlineLine",
                        SegmentIndex = pos,
                        Points = new[] { dseg.Start.X, dseg.Start.Y, dseg.Start.Z, dseg.End.X, dseg.End.Y, dseg.End.Z }
                    });
                }
                else
                {
                    var cseg = datum.Scope.Chain.Segments[dseg.SourceSegmentIndex];
                    var center = cseg.Center.Value;
                    var axis = cseg.BendAxis.Value;
                    double absAngle = Math.Abs(cseg.SignedAngleRad.Value);
                    var r0 = dseg.Start - center;
                    var candidatePos = center + RotateAroundAxis(r0, axis, absAngle);
                    var candidateNeg = center + RotateAroundAxis(r0, axis, -absAngle);
                    double signedAngle = (candidatePos - dseg.End).Length <= (candidateNeg - dseg.End).Length ? absAngle : -absAngle;

                    const int steps = 24;
                    var pts = new double[(steps + 1) * 3];
                    pts[0] = dseg.Start.X; pts[1] = dseg.Start.Y; pts[2] = dseg.Start.Z;
                    for (int k = 1; k < steps; k++)
                    {
                        var p = center + RotateAroundAxis(r0, axis, signedAngle * k / steps);
                        pts[k * 3] = p.X;
                        pts[k * 3 + 1] = p.Y;
                        pts[k * 3 + 2] = p.Z;
                    }
                    pts[steps * 3] = dseg.End.X; pts[steps * 3 + 1] = dseg.End.Y; pts[steps * 3 + 2] = dseg.End.Z;

                    polylines.Add(new PreviewPolyline
                    {
                        Kind = "CenterlineArc",
                        SegmentIndex = pos,
                        Points = pts
                    });
                }
            }
            artifact.Centerline = polylines.ToArray();
        }

        private static void AttachStraightOverlays(PreviewArtifact artifact, DatumResult datum)
        {
            double totalZ = datum.TotalLengthMm;
            bool startIsA = datum.StartEndId == "A";
            artifact.Markers = new[]
            {
                new PreviewMarker
                {
                    Id = "A",
                    Selected = startIsA,
                    Position = new PreviewVec3 { X = 0, Y = 0, Z = startIsA ? 0.0 : totalZ },
                    OutwardTangent = new PreviewVec3 { X = 0, Y = 0, Z = startIsA ? -1.0 : 1.0 }
                },
                new PreviewMarker
                {
                    Id = "B",
                    Selected = !startIsA,
                    Position = new PreviewVec3 { X = 0, Y = 0, Z = startIsA ? totalZ : 0.0 },
                    OutwardTangent = new PreviewVec3 { X = 0, Y = 0, Z = startIsA ? 1.0 : -1.0 }
                }
            };

            double triadScale = Math.Max(15.0, datum.Scope.Chain.OuterDiameterMm * 0.8);
            artifact.InitialTriad = new PreviewTriad
            {
                Origin = new PreviewVec3 { X = 0, Y = 0, Z = 0 },
                AxisR = new PreviewVec3 { X = 1, Y = 0, Z = 0 },
                AxisS = new PreviewVec3 { X = 0, Y = 1, Z = 0 },
                AxisT = new PreviewVec3 { X = 0, Y = 0, Z = 1 },
                ScaleMm = triadScale
            };

            var polylines = new List<PreviewPolyline>(datum.Segments.Count);
            for (int pos = 0; pos < datum.Segments.Count; pos++)
            {
                var dseg = datum.Segments[pos];
                polylines.Add(new PreviewPolyline
                {
                    Kind = dseg.Kind == CarrierSegmentKind.Line ? "CenterlineLine" : "CenterlineArc",
                    SegmentIndex = pos,
                    Points = new[] { 0.0, 0.0, dseg.StartStationMm, 0.0, 0.0, dseg.EndStationMm }
                });
            }
            artifact.Centerline = polylines.ToArray();
        }

        private static Vec3 RotateAroundAxis(Vec3 v, Vec3 axis, double angleRad)
        {
            var k = axis.Normalize(1e-12);
            double cos = Math.Cos(angleRad);
            double sin = Math.Sin(angleRad);
            return v * cos + k.Cross(v) * sin + k * (k.Dot(v) * (1.0 - cos));
        }

        private static PreviewVec3 ToVec(Vec3 v) => new PreviewVec3 { X = v.X, Y = v.Y, Z = v.Z };

        private readonly struct GridCellKey : IEquatable<GridCellKey>
        {
            public readonly long Ix, Iy, Iz;
            public GridCellKey(long ix, long iy, long iz) { Ix = ix; Iy = iy; Iz = iz; }
            public bool Equals(GridCellKey other) => Ix == other.Ix && Iy == other.Iy && Iz == other.Iz;
            public override bool Equals(object obj) => obj is GridCellKey other && Equals(other);
            public override int GetHashCode()
            {
                unchecked
                {
                    long h = Ix * 73856093L ^ Iy * 19349663L ^ Iz * 83492791L;
                    return (int)(h ^ (h >> 32));
                }
            }
        }

        private readonly struct ClusteredTriKey : IEquatable<ClusteredTriKey>
        {
            public readonly int A, B, C;
            public ClusteredTriKey(int i0, int i1, int i2)
            {
                // Canonical sorted vertex triple so folded/duplicate cluster triangles collapse cleanly
                if (i0 > i1) { int t = i0; i0 = i1; i1 = t; }
                if (i1 > i2) { int t = i1; i1 = i2; i2 = t; }
                if (i0 > i1) { int t = i0; i0 = i1; i1 = t; }
                A = i0; B = i1; C = i2;
            }
            public bool Equals(ClusteredTriKey other) => A == other.A && B == other.B && C == other.C;
            public override bool Equals(object obj) => obj is ClusteredTriKey other && Equals(other);
            public override int GetHashCode()
            {
                unchecked
                {
                    int h = A;
                    h = (h * 397) ^ B;
                    h = (h * 397) ^ C;
                    return h;
                }
            }
        }

        private static CachedAssemblyContextMesh BuildCachedAssemblyContextMesh(
            AssemblySessionCache.CachedAssemblyEntry asmEntry,
            CancellationToken cancellation)
        {
            var solids = asmEntry.Solids;
            var items = asmEntry.Manifest.Items;

            var tubePos = new List<double>(16384);
            var tubeNorm = new List<double>(16384);
            var tubeTris = new List<int>(16384);
            var tubeOwners = new List<int>(5460);

            var ghostRawPos = new List<double>(65536);
            var ghostRawNorm = new List<double>(65536);
            var ghostRawTris = new List<int>(65536);
            var ghostRawOwners = new List<int>(21845);

            double minX = double.PositiveInfinity, minY = double.PositiveInfinity, minZ = double.PositiveInfinity;
            double maxX = double.NegativeInfinity, maxY = double.NegativeInfinity, maxZ = double.NegativeInfinity;
            double ghostMinX = double.PositiveInfinity, ghostMinY = double.PositiveInfinity, ghostMinZ = double.PositiveInfinity;
            double ghostMaxX = double.NegativeInfinity, ghostMaxY = double.NegativeInfinity, ghostMaxZ = double.NegativeInfinity;

            // Prototype triangulation cache so repeated TShape instances (fasteners/bearings in NAUO assemblies) tessellate once!
            var protoMeshes = new Dictionary<int, (TriangulationData Mesh, Trsf BaseTrsf)>();

            for (int i = 0; i < solids.Count; i++)
            {
                cancellation.ThrowIfCancellationRequested();
                var ext = solids[i];
                bool isHollowTube = i < items.Length && items[i].IsHollowTube;

                TriangulationData protoMesh;
                Trsf deltaTrsf;
                bool hasDelta = false;
                bool flipWinding = false;

                if (protoMeshes.TryGetValue(ext.PrototypeGroupIndex, out var cachedProto))
                {
                    protoMesh = cachedProto.Mesh;
                    var invBase = cachedProto.BaseTrsf.Inverted();
                    deltaTrsf = ext.OriginalPlacementTrsf.Multiplied(invBase);
                    hasDelta = true;
                    flipWinding = deltaTrsf.IsNegative();
                }
                else
                {
                    using (var copier = new BRepBuilderAPI_Copy(ext.WorldSolid, true, false))
                    {
                        if (!copier.IsDone())
                            continue;
                        using var copy = copier.Shape();
                        protoMesh = TriangulationHelper.GetTriangulation(copy, true);
                    }
                    if (protoMesh?.Vertices == null || protoMesh.Indices == null || protoMesh.Vertices.Length < 3 || protoMesh.Indices.Length < 3)
                        continue;
                    protoMeshes[ext.PrototypeGroupIndex] = (protoMesh, ext.OriginalPlacementTrsf);
                    deltaTrsf = default;
                }

                var targetPos = isHollowTube ? tubePos : ghostRawPos;
                var targetNorm = isHollowTube ? tubeNorm : ghostRawNorm;
                var targetTris = isHollowTube ? tubeTris : ghostRawTris;
                var targetOwners = isHollowTube ? tubeOwners : ghostRawOwners;

                int vertexBase = targetPos.Count / 3;
                var rawV = protoMesh.Vertices;
                var rawN = protoMesh.Normals;
                var rawI = protoMesh.Indices;
                int vCount = rawV.Length;

                for (int v = 0; v < vCount; v++)
                {
                    var p = hasDelta ? rawV[v].Transformed(deltaTrsf) : rawV[v];
                    targetPos.Add(p.X);
                    targetPos.Add(p.Y);
                    targetPos.Add(p.Z);

                    if (p.X < minX) minX = p.X;
                    if (p.Y < minY) minY = p.Y;
                    if (p.Z < minZ) minZ = p.Z;
                    if (p.X > maxX) maxX = p.X;
                    if (p.Y > maxY) maxY = p.Y;
                    if (p.Z > maxZ) maxZ = p.Z;

                    if (!isHollowTube)
                    {
                        if (p.X < ghostMinX) ghostMinX = p.X;
                        if (p.Y < ghostMinY) ghostMinY = p.Y;
                        if (p.Z < ghostMinZ) ghostMinZ = p.Z;
                        if (p.X > ghostMaxX) ghostMaxX = p.X;
                        if (p.Y > ghostMaxY) ghostMaxY = p.Y;
                        if (p.Z > ghostMaxZ) ghostMaxZ = p.Z;
                    }

                    double nx = 0.0, ny = 0.0, nz = 0.0;
                    if (rawN != null && v < rawN.Length)
                    {
                        var nr = rawN[v];
                        var dirVec = new Vec(nr.X, nr.Y, nr.Z);
                        if (hasDelta)
                            dirVec = dirVec.Transformed(deltaTrsf);
                        if (flipWinding)
                            dirVec = dirVec.Reversed();
                        double len = Math.Sqrt(dirVec.X * dirVec.X + dirVec.Y * dirVec.Y + dirVec.Z * dirVec.Z);
                        if (double.IsFinite(len) && len > 1e-6)
                        {
                            nx = dirVec.X / len;
                            ny = dirVec.Y / len;
                            nz = dirVec.Z / len;
                        }
                    }
                    targetNorm.Add(nx);
                    targetNorm.Add(ny);
                    targetNorm.Add(nz);
                }

                for (int t = 0; t + 2 < rawI.Length; t += 3)
                {
                    int l0 = rawI[t];
                    int l1 = flipWinding ? rawI[t + 2] : rawI[t + 1];
                    int l2 = flipWinding ? rawI[t + 1] : rawI[t + 2];
                    if (l0 < 0 || l0 >= vCount || l1 < 0 || l1 >= vCount || l2 < 0 || l2 >= vCount)
                        continue;
                    if (l0 == l1 || l1 == l2 || l2 == l0)
                        continue;
                    targetTris.Add(vertexBase + l0);
                    targetTris.Add(vertexBase + l1);
                    targetTris.Add(vertexBase + l2);
                    targetOwners.Add(i);
                }
            }

            // Target-Budget Adaptive Rossignac-Borrel Grid Clustering on Ghost (NonTube + Warning) mesh:
            // Hard guarantee: surviving Ghost triangle count <= MaxGhostNonTubeTriangles (35,000)!
            double[] finalGhostPos;
            double[] finalGhostNorm;
            int[] finalGhostTris;
            int[] finalGhostOwners;

            int rawGhostTriCount = ghostRawOwners.Count;
            if (rawGhostTriCount <= MaxGhostNonTubeTriangles)
            {
                finalGhostPos = ghostRawPos.ToArray();
                finalGhostNorm = ghostRawNorm.ToArray();
                finalGhostTris = ghostRawTris.ToArray();
                finalGhostOwners = ghostRawOwners.ToArray();
            }
            else
            {
                double gdx = Math.Max(1.0, ghostMaxX - ghostMinX);
                double gdy = Math.Max(1.0, ghostMaxY - ghostMinY);
                double gdz = Math.Max(1.0, ghostMaxZ - ghostMinZ);
                double ghostDiag = Math.Sqrt(gdx * gdx + gdy * gdy + gdz * gdz);
                double cellMm = Math.Max(ghostDiag / 160.0, 2.5);

                finalGhostPos = Array.Empty<double>();
                finalGhostNorm = Array.Empty<double>();
                finalGhostTris = Array.Empty<int>();
                finalGhostOwners = Array.Empty<int>();

                for (int iter = 0; iter < 18; iter++)
                {
                    cancellation.ThrowIfCancellationRequested();
                    ClusterGhostMeshPass(
                        ghostRawPos,
                        ghostRawNorm,
                        ghostRawTris,
                        ghostRawOwners,
                        ghostMinX,
                        ghostMinY,
                        ghostMinZ,
                        cellMm,
                        out finalGhostPos,
                        out finalGhostNorm,
                        out finalGhostTris,
                        out finalGhostOwners);

                    if (finalGhostOwners.Length <= MaxGhostNonTubeTriangles)
                        break;
                    cellMm *= 1.55;
                }

                // Safety fallback if extreme cell size collapsed 100% of triangles on a 0-tube assembly
                if (tubeOwners.Count == 0 && finalGhostOwners.Length == 0 && rawGhostTriCount > 0)
                {
                    finalGhostPos = new[]
                    {
                        ghostRawPos[ghostRawTris[0] * 3], ghostRawPos[ghostRawTris[0] * 3 + 1], ghostRawPos[ghostRawTris[0] * 3 + 2],
                        ghostRawPos[ghostRawTris[1] * 3], ghostRawPos[ghostRawTris[1] * 3 + 1], ghostRawPos[ghostRawTris[1] * 3 + 2],
                        ghostRawPos[ghostRawTris[2] * 3], ghostRawPos[ghostRawTris[2] * 3 + 1], ghostRawPos[ghostRawTris[2] * 3 + 2]
                    };
                    finalGhostNorm = new[] { 0.0, 0.0, 1.0, 0.0, 0.0, 1.0, 0.0, 0.0, 1.0 };
                    finalGhostTris = new[] { 0, 1, 2 };
                    finalGhostOwners = new[] { ghostRawOwners[0] };
                }
            }

            // Merge selectable tube mesh + clustered ghost mesh into one validated AssemblyContext PreviewArtifact
            int tubeVertCount = tubePos.Count / 3;
            int ghostVertCount = finalGhostPos.Length / 3;
            int totalVerts = tubeVertCount + ghostVertCount;
            int totalTris = tubeOwners.Count + finalGhostOwners.Length;

            if (totalTris == 0)
                throw new CadException("PreviewMeshFailed", "Assembly context preview produced zero triangles.");

            var mergedPos = new double[totalVerts * 3];
            var mergedNorm = new double[totalVerts * 3];
            var mergedTris = new int[totalTris * 3];
            var mergedOwners = new int[totalTris];

            tubePos.CopyTo(mergedPos, 0);
            tubeNorm.CopyTo(mergedNorm, 0);
            Array.Copy(finalGhostPos, 0, mergedPos, tubePos.Count, finalGhostPos.Length);
            Array.Copy(finalGhostNorm, 0, mergedNorm, tubeNorm.Count, finalGhostNorm.Length);

            tubeTris.CopyTo(mergedTris, 0);
            tubeOwners.CopyTo(mergedOwners, 0);
            int triOffset = tubeTris.Count;
            for (int k = 0; k < finalGhostTris.Length; k++)
                mergedTris[triOffset + k] = tubeVertCount + finalGhostTris[k];
            Array.Copy(finalGhostOwners, 0, mergedOwners, tubeOwners.Count, finalGhostOwners.Length);

            for (int t = 0; t + 2 < mergedTris.Length; t += 3)
            {
                FillFallbackNormalIfZero(mergedPos, mergedNorm, mergedTris[t], mergedTris[t + 1], mergedTris[t + 2]);
            }
            for (int v = 0; v < totalVerts; v++)
            {
                double nx = mergedNorm[v * 3], ny = mergedNorm[v * 3 + 1], nz = mergedNorm[v * 3 + 2];
                double lenSq = nx * nx + ny * ny + nz * nz;
                if (!double.IsFinite(lenSq) || lenSq <= 1e-12)
                {
                    mergedNorm[v * 3] = 0.0;
                    mergedNorm[v * 3 + 1] = 0.0;
                    mergedNorm[v * 3 + 2] = 1.0;
                }
                else if (Math.Abs(lenSq - 1.0) > 1e-3)
                {
                    double inv = 1.0 / Math.Sqrt(lenSq);
                    mergedNorm[v * 3] *= inv;
                    mergedNorm[v * 3 + 1] *= inv;
                    mergedNorm[v * 3 + 2] *= inv;
                }
            }

            return new CachedAssemblyContextMesh(
                mergedPos,
                mergedNorm,
                mergedTris,
                mergedOwners,
                new PreviewVec3 { X = minX, Y = minY, Z = minZ },
                new PreviewVec3 { X = maxX, Y = maxY, Z = maxZ },
                selectableTubeTriangleCount: tubeOwners.Count,
                ghostNonTubeTriangleCount: finalGhostOwners.Length);
        }

        private static void ClusterGhostMeshPass(
            List<double> rawPos,
            List<double> rawNorm,
            List<int> rawTris,
            List<int> rawOwners,
            double originX,
            double originY,
            double originZ,
            double cellMm,
            out double[] outPos,
            out double[] outNorm,
            out int[] outTris,
            out int[] outOwners)
        {
            double invCell = 1.0 / cellMm;
            int rawVertCount = rawPos.Count / 3;
            var vMap = new int[rawVertCount];
            var cellToCluster = new Dictionary<GridCellKey, int>(Math.Min(rawVertCount, 65536));

            var sumX = new List<double>(16384);
            var sumY = new List<double>(16384);
            var sumZ = new List<double>(16384);
            var sumNx = new List<double>(16384);
            var sumNy = new List<double>(16384);
            var sumNz = new List<double>(16384);
            var counts = new List<int>(16384);

            for (int v = 0; v < rawVertCount; v++)
            {
                double px = rawPos[v * 3];
                double py = rawPos[v * 3 + 1];
                double pz = rawPos[v * 3 + 2];
                var key = new GridCellKey(
                    (long)Math.Floor((px - originX) * invCell),
                    (long)Math.Floor((py - originY) * invCell),
                    (long)Math.Floor((pz - originZ) * invCell));

                if (!cellToCluster.TryGetValue(key, out int cIdx))
                {
                    cIdx = counts.Count;
                    cellToCluster[key] = cIdx;
                    sumX.Add(px);
                    sumY.Add(py);
                    sumZ.Add(pz);
                    sumNx.Add(rawNorm[v * 3]);
                    sumNy.Add(rawNorm[v * 3 + 1]);
                    sumNz.Add(rawNorm[v * 3 + 2]);
                    counts.Add(1);
                }
                else
                {
                    sumX[cIdx] += px;
                    sumY[cIdx] += py;
                    sumZ[cIdx] += pz;
                    sumNx[cIdx] += rawNorm[v * 3];
                    sumNy[cIdx] += rawNorm[v * 3 + 1];
                    sumNz[cIdx] += rawNorm[v * 3 + 2];
                    counts[cIdx]++;
                }
                vMap[v] = cIdx;
            }

            int clusterCount = counts.Count;
            var survTris = new List<int>(Math.Min(rawTris.Count, 120000));
            var survOwners = new List<int>(Math.Min(rawOwners.Count, 40000));
            var seenTris = new HashSet<ClusteredTriKey>();

            // Compact only referenced clusters so zero orphan vertices are serialized into JSON
            var compactMap = new int[clusterCount];
            for (int c = 0; c < clusterCount; c++)
                compactMap[c] = -1;

            var compactPos = new List<double>(16384);
            var compactNorm = new List<double>(16384);

            int GetCompactVertex(int cIdx)
            {
                int mapped = compactMap[cIdx];
                if (mapped >= 0) return mapped;
                mapped = compactPos.Count / 3;
                compactMap[cIdx] = mapped;
                double invN = 1.0 / counts[cIdx];
                compactPos.Add(sumX[cIdx] * invN);
                compactPos.Add(sumY[cIdx] * invN);
                compactPos.Add(sumZ[cIdx] * invN);

                double nx = sumNx[cIdx], ny = sumNy[cIdx], nz = sumNz[cIdx];
                double len = Math.Sqrt(nx * nx + ny * ny + nz * nz);
                if (double.IsFinite(len) && len > 1e-6)
                {
                    compactNorm.Add(nx / len);
                    compactNorm.Add(ny / len);
                    compactNorm.Add(nz / len);
                }
                else
                {
                    compactNorm.Add(0.0);
                    compactNorm.Add(0.0);
                    compactNorm.Add(0.0);
                }
                return mapped;
            }

            int triCount = rawOwners.Count;
            for (int t = 0; t < triCount; t++)
            {
                int c0 = vMap[rawTris[t * 3]];
                int c1 = vMap[rawTris[t * 3 + 1]];
                int c2 = vMap[rawTris[t * 3 + 2]];
                if (c0 == c1 || c1 == c2 || c0 == c2)
                    continue;
                if (!seenTris.Add(new ClusteredTriKey(c0, c1, c2)))
                    continue;

                int n0 = GetCompactVertex(c0);
                int n1 = GetCompactVertex(c1);
                int n2 = GetCompactVertex(c2);
                survTris.Add(n0);
                survTris.Add(n1);
                survTris.Add(n2);
                survOwners.Add(rawOwners[t]);
            }

            outPos = compactPos.ToArray();
            outNorm = compactNorm.ToArray();
            outTris = survTris.ToArray();
            outOwners = survOwners.ToArray();
        }
    }
}
