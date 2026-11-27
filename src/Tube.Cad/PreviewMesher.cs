using System;
using System.Collections.Generic;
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
                                srcSegOwners.Add(srcSegIdx);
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
            artifact.Markers = new[]
            {
                new PreviewMarker
                {
                    Id = "A",
                    Selected = datum.StartEndId == "A",
                    Position = ToVec(datum.EndA.Marker),
                    OutwardTangent = ToVec(datum.EndA.OutwardTangent)
                },
                new PreviewMarker
                {
                    Id = "B",
                    Selected = datum.StartEndId == "B",
                    Position = ToVec(datum.EndB.Marker),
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
    }
}
