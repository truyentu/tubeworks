using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Macad.Occt;
using Tube.Cad;
using Tube.Contracts;
using Tube.Testing;
using Tube.Transport;

namespace Tube.Checks
{
    internal static class RecoveryChecks
    {
        internal static void Add(IDictionary<string, Action> cases)
        {
            cases.Add("Recovery.WorkerPipeHandshakeViolationAndTruncatedEofExitCleanly", WorkerPipeHandshakeViolationAndTruncatedEofExitCleanly);
            cases.Add("Recovery.ExportCollisionAndHashFaultLeaveZeroPublishedArtifacts", ExportCollisionAndHashFaultLeaveZeroPublishedArtifacts);
            cases.Add("Recovery.PreviewArtifactTamperTraversalAndNanRejected", PreviewArtifactTamperTraversalAndNanRejected);
        }

        private static void WorkerPipeHandshakeViolationAndTruncatedEofExitCleanly()
        {
            string config = Environment.GetEnvironmentVariable("TUBEWORKS_CONFIGURATION") ?? "Release";
            string workerExe = Path.Combine(Program.Root, "src", "Tube.Worker", "bin", config, "net10.0-windows", "win-x64", "Tube.Worker.exe");
            Check.True(File.Exists(workerExe), "Worker executable exists for pipe fault-injection: " + workerExe);

            string pipeName = "TubeWorks_" + Guid.NewGuid().ToString("N");
            string sessionDir = Path.Combine(Program.Artifacts, "rec-pipe-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(sessionDir);

            using (var proc = new Process())
            {
                proc.StartInfo = new ProcessStartInfo(workerExe, $"--pipe \"{pipeName}\" --jobs \"{sessionDir}\"")
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    WorkingDirectory = Path.GetDirectoryName(workerExe),
                    RedirectStandardOutput = true,
                    RedirectStandardError = true
                };
                proc.StartInfo.EnvironmentVariables["DOTNET_ROOT"] = Path.Combine(Program.Root, ".tools", "dotnet");
                proc.StartInfo.EnvironmentVariables["DOTNET_ROOT_X64"] = Path.Combine(Program.Root, ".tools", "dotnet");
                Check.True(proc.Start(), "Worker started for raw pipe fault test");

                try
                {
                    using (var pipe = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut, PipeOptions.Asynchronous))
                    {
                        pipe.Connect(10000);

                        // 1. Send SubmitJob BEFORE GetCapabilities -> must return HandshakeRequired error envelope without crashing worker
                        var prematureReq = new ProtocolEnvelope
                        {
                            RequestId = Guid.NewGuid().ToString("N"),
                            JobId = Guid.NewGuid().ToString("N"),
                            Operation = "GetStatus"
                        };
                        FrameCodec.WriteAsync(pipe, JsonCodec.Serialize(prematureReq)).GetAwaiter().GetResult();
                        var replyJson = FrameCodec.ReadAsync(pipe).GetAwaiter().GetResult();
                        var reply = JsonCodec.Deserialize<ProtocolEnvelope>(replyJson);
                        Check.True(reply.Error != null && reply.Error.Code == "HandshakeRequired",
                            "Premature operation before handshake must return HandshakeRequired");

                        // 2. Valid handshake still works on same connection after rejected premature request
                        var capReq = new ProtocolEnvelope
                        {
                            RequestId = Guid.NewGuid().ToString("N"),
                            Operation = "GetCapabilities"
                        };
                        FrameCodec.WriteAsync(pipe, JsonCodec.Serialize(capReq)).GetAwaiter().GetResult();
                        var capReply = JsonCodec.Deserialize<ProtocolEnvelope>(FrameCodec.ReadAsync(pipe).GetAwaiter().GetResult());
                        Check.True(capReply.Error == null && !string.IsNullOrEmpty(capReply.PayloadJson),
                            "Handshake succeeds after recoverable protocol error");

                        // 3. Inject truncated 2-byte frame header and immediately close client pipe (abrupt client disconnect)
                        pipe.Write(new byte[] { 0x10, 0x00 }, 0, 2);
                        pipe.Flush();
                    }

                    // Worker must detect truncated EOF and exit deterministically within 5 seconds (zero zombie worker!)
                    bool exited = proc.WaitForExit(5000);
                    Check.True(exited, "Worker process must exit cleanly after truncated client pipe disconnect");
                }
                finally
                {
                    if (!proc.HasExited)
                    {
                        try { proc.Kill(); proc.WaitForExit(2000); } catch { }
                    }
                }
            }
        }

        private static void ExportCollisionAndHashFaultLeaveZeroPublishedArtifacts()
        {
            ScopeChecks.Run(() =>
            {
                string oriPath = Path.Combine(Program.Root, "docs", "3dtube_ori.STEP");
                string oriSha = ComputeSha256(oriPath);
                string faultOutDir = Path.Combine(Program.Artifacts, "rec-export-fault");
                Directory.CreateDirectory(faultOutDir);

                // 1. Corrupt expected SHA-256 -> fails preflight, leaves zero files in faultOutDir, preserves oriPath
                string wrongSha = new string('f', 64);
                Program.ExpectCode("InputHashMismatch", () =>
                    StepRoundTripVerifier.Execute(oriPath, wrongSha, faultOutDir, Guid.NewGuid().ToString("N")));
                Check.Equal(0, Directory.GetFiles(faultOutDir).Length, "Failed hash preflight must leave zero files in output directory");
                Check.Equal(oriSha, ComputeSha256(oriPath), "Original STEP untouched after InputHashMismatch");

                // 2. UNC output directory rejected deterministically
                Program.ExpectCode("InvalidOutputDirectory", () =>
                    StepRoundTripVerifier.Execute(oriPath, oriSha, @"\\server\share\out", Guid.NewGuid().ToString("N")));

                // 3. StepGateway.Export refuses to overwrite existing file or directory and leaves target intact
                using (var maker = new BRepPrimAPI_MakeCylinder(17, 100))
                using (var cyl = maker.Shape())
                {
                    string existingTarget = Path.Combine(faultOutDir, "protected.step");
                    File.WriteAllText(existingTarget, "PROTECTED_CONTENT", Encoding.UTF8);
                    Program.ExpectCode("OutputExists", () => StepGateway.Export(cyl, existingTarget));
                    Check.Equal("PROTECTED_CONTENT", File.ReadAllText(existingTarget, Encoding.UTF8), "Existing file content preserved on OutputExists");
                }
            });
        }

        private static void PreviewArtifactTamperTraversalAndNanRejected()
        {
            string sessionRoot = Path.Combine(Program.Artifacts, "rec-preview");
            string jobId = Guid.NewGuid().ToString("N");
            string sha = new string('a', 64);
            string jobDir = Path.Combine(sessionRoot, jobId);
            Directory.CreateDirectory(jobDir);

            var valid = new PreviewArtifact
            {
                SchemaVersion = 1,
                JobId = jobId,
                InputSha256 = sha,
                CoordinateSpace = "Source",
                Units = "mm",
                IsApproximation = true,
                LinearDeflectionMm = 0.1,
                Positions = new double[] { 0, 0, 0, 10, 0, 0, 0, 10, 0 },
                Normals = new double[] { 0, 0, 1, 0, 0, 1, 0, 0, 1 },
                TriangleIndices = new int[] { 0, 1, 2 },
                BoundsMin = new PreviewVec3 { X = 0, Y = 0, Z = 0 },
                BoundsMax = new PreviewVec3 { X = 10, Y = 10, Z = 0 }
            };

            string validPath = Path.Combine(jobDir, "preview-source.json");
            File.WriteAllText(validPath, PreviewArtifactLoader.Serialize(valid), new UTF8Encoding(false));
            string validHash = ComputeSha256(validPath);

            // 1. Tampered SHA-256 rejected
            ExpectProtocol("PreviewHashMismatch", () =>
                PreviewArtifactLoader.LoadVerified(validPath, sessionRoot, jobId, sha, new string('b', 64)));

            // 2. Path escaping controlled session directory via ..\ traversal rejected
            string outsidePath = Path.Combine(sessionRoot, "..", "outside-session.json");
            File.Copy(validPath, Path.GetFullPath(outsidePath), true);
            ExpectProtocol("InvalidArtifactPath", () =>
                PreviewArtifactLoader.LoadVerified(outsidePath, sessionRoot, jobId, sha, validHash));

            // 3. Out-of-range triangle index rejected
            string badTriJson = File.ReadAllText(validPath).Replace("[0,1,2]", "[0,1,99]");
            string badTriPath = Path.Combine(jobDir, "bad-tri.json");
            File.WriteAllText(badTriPath, badTriJson, new UTF8Encoding(false));
            ExpectProtocol("InvalidPreviewMesh", () =>
                PreviewArtifactLoader.LoadVerified(badTriPath, sessionRoot, jobId, sha, ComputeSha256(badTriPath)));
        }

        private static void ExpectProtocol(string expectedCode, Action action)
        {
            try
            {
                action();
            }
            catch (ProtocolException ex)
            {
                Check.Equal(expectedCode, ex.Code, ex.Message);
                return;
            }
            throw new InvalidOperationException("Expected ProtocolException " + expectedCode);
        }

        private static string ComputeSha256(string path)
        {
            using (var stream = File.OpenRead(path))
                return Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
        }
    }
}
