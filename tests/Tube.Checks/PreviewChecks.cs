using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using Tube.Cad;
using Tube.Contracts;
using Tube.Domain;
using Tube.Testing;
using Tube.Transport;

namespace Tube.Checks
{
    internal static class PreviewChecks
    {
        internal static void Add(IDictionary<string, Action> cases)
        {
            cases.Add("Preview.ContractValidationRejectsInvalidMeshAndStaleIdentity", () =>
            {
                var jobId = Guid.NewGuid().ToString("N");
                var sha = new string('b', 64);
                PreviewArtifact Valid() => new PreviewArtifact
                {
                    SchemaVersion = 1,
                    JobId = jobId,
                    InputSha256 = sha,
                    CoordinateSpace = "Straight",
                    Units = "mm",
                    IsApproximation = true,
                    LinearDeflectionMm = 0.1,
                    Positions = new double[] { 0, 0, 0, 10, 0, 0, 0, 10, 0 },
                    Normals = new double[] { 0, 0, 1, 0, 0, 1, 0, 0, 1 },
                    TriangleIndices = new int[] { 0, 1, 2 },
                    BoundsMin = new PreviewVec3 { X = 0, Y = 0, Z = 0 },
                    BoundsMax = new PreviewVec3 { X = 10, Y = 10, Z = 0 },
                    Markers = new[]
                    {
                        new PreviewMarker { Id = "A", Selected = true, Position = new PreviewVec3 { X = 0, Y = 0, Z = 0 }, OutwardTangent = new PreviewVec3 { X = 0, Y = 0, Z = -1 } },
                        new PreviewMarker { Id = "B", Selected = false, Position = new PreviewVec3 { X = 0, Y = 0, Z = 100 }, OutwardTangent = new PreviewVec3 { X = 0, Y = 0, Z = 1 } }
                    },
                    InitialTriad = new PreviewTriad
                    {
                        Origin = new PreviewVec3 { X = 0, Y = 0, Z = 0 },
                        AxisR = new PreviewVec3 { X = 1, Y = 0, Z = 0 },
                        AxisS = new PreviewVec3 { X = 0, Y = 1, Z = 0 },
                        AxisT = new PreviewVec3 { X = 0, Y = 0, Z = 1 },
                        ScaleMm = 25.0
                    },
                    Centerline = new[]
                    {
                        new PreviewPolyline { Kind = "CenterlineLine", SegmentIndex = 0, Points = new double[] { 0, 0, 0, 0, 0, 100 } }
                    }
                };

                var ok = Valid();
                ok.Validate(jobId, sha);

                ExpectProtocolFailure(() => { var bad = Valid(); bad.TriangleIndices = new[] { 0, 1, 3 }; bad.Validate(jobId, sha); });
                ExpectProtocolFailure(() => { var bad = Valid(); bad.TriangleIndices = new[] { -1, 1, 2 }; bad.Validate(jobId, sha); });
                ExpectProtocolFailure(() => { var bad = Valid(); bad.TriangleIndices = new[] { 0, 0, 2 }; bad.Validate(jobId, sha); });
                ExpectProtocolFailure(() => { var bad = Valid(); bad.Positions[0] = double.NaN; bad.Validate(jobId, sha); });
                ExpectProtocolFailure(() => { var bad = Valid(); bad.Normals[2] = 0; bad.Validate(jobId, sha); });
                ExpectProtocolFailure(() => { var bad = Valid(); bad.Units = "inch"; bad.Validate(jobId, sha); });
                ExpectProtocolFailure(() => { var bad = Valid(); bad.IsApproximation = false; bad.Validate(jobId, sha); });
                ExpectProtocolFailure(() => { var bad = Valid(); bad.Validate(Guid.NewGuid().ToString("N"), sha); });
                ExpectProtocolFailure(() => { var bad = Valid(); bad.Validate(jobId, new string('c', 64)); });
                ExpectProtocolFailure(() => { var bad = Valid(); bad.TriangleSegmentIndices = new[] { 0, 1 }; bad.Validate(jobId, sha); });
                ExpectProtocolFailure(() => { var bad = Valid(); bad.TriangleSegmentIndices = new[] { -2 }; bad.Validate(jobId, sha); });

                var sandbox = Path.Combine(Program.Artifacts, "preview-loader-" + Guid.NewGuid().ToString("N"));
                var jobDir = Path.Combine(sandbox, jobId);
                Directory.CreateDirectory(jobDir);
                var validPath = Path.Combine(jobDir, "preview-straight.json");
                File.WriteAllText(validPath, JsonCodec.Serialize(ok), new UTF8Encoding(false));
                string actualFileSha;
                using (var stream = File.OpenRead(validPath))
                    actualFileSha = Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();

                var loaded = PreviewArtifactLoader.LoadVerified(validPath, sandbox, jobId, sha, actualFileSha);
                Check.Equal(1, loaded.TriangleIndices.Length / 3, "Loaded triangle count");

                var outsidePath = Path.Combine(Program.Artifacts, "outside-preview-" + Guid.NewGuid().ToString("N") + ".json");
                File.WriteAllText(outsidePath, JsonCodec.Serialize(ok), new UTF8Encoding(false));
                ExpectProtocolFailure(() => PreviewArtifactLoader.LoadVerified(outsidePath, sandbox, jobId, sha, actualFileSha));
                ExpectProtocolFailure(() => PreviewArtifactLoader.LoadVerified("\\\\server\\share\\preview.json", sandbox, jobId, sha, actualFileSha));
                ExpectProtocolFailure(() => PreviewArtifactLoader.LoadVerified(validPath, sandbox, jobId, sha, new string('0', 64)));

                void WriteAndExpectInvalid(string fileName, string rawJson)
                {
                    var p = Path.Combine(jobDir, fileName);
                    File.WriteAllText(p, rawJson, new UTF8Encoding(false));
                    ExpectProtocolFailure(() => PreviewArtifactLoader.LoadVerified(p, sandbox, jobId, sha));
                }

                WriteAndExpectInvalid("empty-obj.json", "{}");
                WriteAndExpectInvalid("trailing.json", PreviewArtifactLoader.Serialize(ok) + " {}");
                WriteAndExpectInvalid("bad-comma.json", "{\"SchemaVersion\":1,}");
                var deepNesting = "{\"Extra\":" + new string('[', 70) + "0" + new string(']', 70) + "}";
                WriteAndExpectInvalid("deep.json", deepNesting);

                var sciJson = PreviewArtifactLoader.Serialize(ok)
                    .Replace("\"LinearDeflectionMm\":0.1", "\"UnknownMeta\":{\"Tag\":\"a\\\"b\\\\c\\uD83D\\uDE00\",\"Vals\":[1,-2,true,null,1.7976931348623157E+308,4.9406564584124654E-324]},\"LinearDeflectionMm\":1e-1");
                var sciPath = Path.Combine(jobDir, "sci-preview.json");
                File.WriteAllText(sciPath, sciJson, new UTF8Encoding(false));
                var sciLoaded = PreviewArtifactLoader.LoadVerified(sciPath, sandbox, jobId, sha);
                Check.Near(0.1, sciLoaded.LinearDeflectionMm, 1e-12, "Scientific notation, surrogate pair and extreme float skip in PreviewArtifactLoader");

                // Unpaired UTF-16 surrogate escapes and RFC 8259 leading-zero numbers must fail closed
                WriteAndExpectInvalid("lone-high-surrogate.json", PreviewArtifactLoader.Serialize(ok).Replace("\"Units\":\"mm\"", "\"Extra\":\"\\uD83D\",\"Units\":\"mm\""));
                WriteAndExpectInvalid("bad-surrogate-pair.json", PreviewArtifactLoader.Serialize(ok).Replace("\"Units\":\"mm\"", "\"Extra\":\"\\uD83D\\u0041\",\"Units\":\"mm\""));
                WriteAndExpectInvalid("lone-low-surrogate.json", PreviewArtifactLoader.Serialize(ok).Replace("\"Units\":\"mm\"", "\"Extra\":\"\\uDE00\",\"Units\":\"mm\""));
                WriteAndExpectInvalid("leading-zero-int.json", PreviewArtifactLoader.Serialize(ok).Replace("\"SchemaVersion\":1", "\"SchemaVersion\":01"));
                WriteAndExpectInvalid("leading-zero-float.json", PreviewArtifactLoader.Serialize(ok).Replace("\"LinearDeflectionMm\":0.1", "\"LinearDeflectionMm\":00.1"));
                ExpectProtocolFailure(() => { var bad = Valid(); bad.Units = "mm\uD800"; PreviewArtifactLoader.Serialize(bad); });

                // Overflowing bounding-box spans and overflowing collinear triad axes must fail PreviewArtifact.Validate
                ExpectProtocolFailure(() =>
                {
                    var bad = Valid();
                    bad.BoundsMin = new PreviewVec3 { X = -double.MaxValue, Y = 0, Z = 0 };
                    bad.BoundsMax = new PreviewVec3 { X = double.MaxValue, Y = 10, Z = 10 };
                    bad.Validate(jobId, sha);
                });
                ExpectProtocolFailure(() =>
                {
                    var bad = Valid();
                    bad.InitialTriad.AxisR = new PreviewVec3 { X = 1e200, Y = 1e200, Z = 0 };
                    bad.InitialTriad.AxisS = new PreviewVec3 { X = 1e200, Y = 1e200, Z = 0 };
                    bad.Validate(jobId, sha);
                });
            });

            cases.Add("Preview.SourceAndStraightMeshesPreserveBRepFingerprints", () => ScopeChecks.Run(() =>
            {
                var jobId = Guid.NewGuid().ToString("N");
                using (var imported = ScopeChecks.Import("3dtube_cut.STEP"))
                {
                    var sourceSha = Sha256File(imported.SourcePath);
                    var beforeSourceFp = PartitionTopology.Fingerprint(imported.Shape);
                    using (var pieces = TubeUnbender.Unbend(imported.Shape, CarrierChecks.Policy(imported.Facts), sourceSha, "A", 0))
                    using (var joined = SolidAssembler.Join(pieces))
                    {
                        var beforeJoinedFp = PartitionTopology.Fingerprint(joined.Shape);

                        var sourcePreview = PreviewMesher.BuildSourcePreview(imported.Shape, jobId, sourceSha, pieces.Datum);
                        var straightPreview = PreviewMesher.BuildStraightPreview(joined.Shape, jobId, sourceSha, pieces.Datum);

                        Check.Equal(beforeSourceFp, PartitionTopology.Fingerprint(imported.Shape), "Source B-rep fingerprint unchanged after meshing");
                        Check.Equal(beforeJoinedFp, PartitionTopology.Fingerprint(joined.Shape), "Joined B-rep fingerprint unchanged after meshing");

                        sourcePreview.Validate(jobId, sourceSha);
                        straightPreview.Validate(jobId, sourceSha);

                        Check.Equal("Source", sourcePreview.CoordinateSpace, "Source coordinate space");
                        Check.Equal("Straight", straightPreview.CoordinateSpace, "Straight coordinate space");
                        Check.True(sourcePreview.TriangleIndices.Length >= 300, "Source mesh has triangles");
                        Check.True(straightPreview.TriangleIndices.Length >= 300, "Straight mesh has triangles");
                        Check.Equal(2, sourcePreview.Markers.Length, "Source markers A and B");
                        Check.Equal(2, straightPreview.Markers.Length, "Straight markers A and B");
                        Check.Equal(7, sourcePreview.Centerline.Length, "Source centerline has 7 carrier segments");
                        Check.Equal(7, straightPreview.Centerline.Length, "Straight centerline has 7 carrier segments");
                        Check.True(sourcePreview.TriangleSegmentIndices != null &&
                                   sourcePreview.TriangleSegmentIndices.Length == sourcePreview.TriangleIndices.Length / 3,
                            "Source preview carries exact B-rep TriangleSegmentIndices for every triangle");
                        for (int segIdx = 0; segIdx < 7; segIdx++)
                        {
                            Check.True(Array.IndexOf(sourcePreview.TriangleSegmentIndices, segIdx) >= 0,
                                "Source preview TriangleSegmentIndices covers segment " + segIdx);
                        }

                        Check.Near(0.0, straightPreview.BoundsMin.Z, 0.25, "Straight tube starts at Z=0");
                        Check.Near(pieces.Datum.TotalLengthMm, straightPreview.BoundsMax.Z, 0.25, "Straight tube ends at developed length");
                        Check.True(straightPreview.BoundsMin.X >= -17.25 && straightPreview.BoundsMax.X <= 17.25, "Straight X bounds match OD 34");
                        Check.True(straightPreview.BoundsMin.Y >= -17.25 && straightPreview.BoundsMax.Y <= 17.25, "Straight Y bounds match OD 34");

                        var triad = straightPreview.InitialTriad;
                        var crossZ = triad.AxisR.X * triad.AxisS.Y - triad.AxisR.Y * triad.AxisS.X;
                        Check.Near(1.0, crossZ * triad.AxisT.Z, 1e-9, "Right-handed straight triad");

                        var sessionDir = Path.Combine(Program.Artifacts, "prv-rt");
                        var jobDir = Path.Combine(sessionDir, jobId);
                        Directory.CreateDirectory(jobDir);
                        var sourceFilePath = Path.Combine(jobDir, "preview-source.json");
                        var filePath = Path.Combine(jobDir, "preview-straight.json");
                        File.WriteAllText(sourceFilePath, PreviewArtifactLoader.Serialize(sourcePreview), new UTF8Encoding(false));
                        File.WriteAllText(filePath, PreviewArtifactLoader.Serialize(straightPreview), new UTF8Encoding(false));
                        var reloadedSource = PreviewArtifactLoader.LoadVerified(sourceFilePath, sessionDir, jobId, sourceSha);
                        var reloaded = PreviewArtifactLoader.LoadVerified(filePath, sessionDir, jobId, sourceSha);
                        Check.Equal(sourcePreview.TriangleIndices.Length, reloadedSource.TriangleIndices.Length, "Reloaded curved bent triangle index count");
                        Check.Equal(straightPreview.TriangleIndices.Length, reloaded.TriangleIndices.Length, "Reloaded straight triangle index count");
                    }
                }
            }));
        }

        private static void ExpectProtocolFailure(Action action)
        {
            try { action(); }
            catch (ProtocolException) { return; }
            throw new InvalidOperationException("Expected ProtocolException.");
        }

        private static string Sha256File(string path)
        {
            using (var stream = File.OpenRead(path))
                return Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
        }
    }
}
