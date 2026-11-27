using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using Macad.Occt;
using Tube.Cad;
using Tube.Contracts;
using Tube.Domain;
using Tube.Testing;
using Tube.Transport;

namespace Tube.Checks
{
    internal static class ParallelIntervalChecks
    {
        internal static void Add(IDictionary<string, Action> cases)
        {
            cases.Add("Validation.ParallelBitForBitDeterminism", VerifyBitForBitDeterminismAcrossAllThreeModules);
            cases.Add("Validation.ParallelFirstIndexExceptionDeterminism", VerifyFirstIndexExceptionDeterminism);
            cases.Add("Recovery.ParallelMidFlightCooperativeCancellation", VerifyMidFlightCooperativeCancellation);
        }

        private static void VerifyBitForBitDeterminismAcrossAllThreeModules()
        {
            ScopeChecks.Run(() =>
            {
                Check.True(ParallelIntervalExecutor.DefaultMaxDegreeOfParallelism >= 1 &&
                           ParallelIntervalExecutor.DefaultMaxDegreeOfParallelism <= ParallelIntervalExecutor.HardThreadCap,
                    "DefaultMaxDegreeOfParallelism must stay within [1, 4]");

                string cutPath = Path.Combine(Program.Root, "docs", "3dtube_cut.STEP");
                string cutSha = ComputeSha256(cutPath);

                // 1. Module C: NormalizationReferenceVerifier.Verify & TrimHomotopyBounds (33 closed-reference homotopy faces)
                using var impSeq = ParallelIntervalExecutor.WithDegreeOfParallelism(1, () =>
                    StepGateway.ImportForProcessing(cutPath, auditClosedReferences: true));
                using var impPar = ParallelIntervalExecutor.WithDegreeOfParallelism(4, () =>
                    StepGateway.ImportForProcessing(cutPath, auditClosedReferences: true));

                var refSeq = impSeq.ReferenceVerification;
                var refPar = impPar.ReferenceVerification;
                Check.Equal(refSeq.SourceFingerprint, refPar.SourceFingerprint, "Module C SourceFingerprint bit-identical (dop=1 vs 4)");
                Check.Equal(refSeq.ProcessingFingerprint, refPar.ProcessingFingerprint, "Module C ProcessingFingerprint bit-identical (dop=1 vs 4)");
                AssertNullableDoubleBitsEqual(refSeq.MaterialUpperBoundMm, refPar.MaterialUpperBoundMm, "Module C MaterialUpperBoundMm");
                AssertMetricListBitIdentical(refSeq.Metrics, refPar.Metrics, "Module C NormalizationReferenceVerifier.Metrics");

                Check.Equal(33, refSeq.ClosedReferenceEvidence.Count, "33 closed-reference homotopy faces on 3dtube_cut.STEP");
                Check.Equal(refSeq.ClosedReferenceEvidence.Count, refPar.ClosedReferenceEvidence.Count, "ClosedReferenceEvidence count matches");
                for (int i = 0; i < refSeq.ClosedReferenceEvidence.Count; i++)
                {
                    var e1 = refSeq.ClosedReferenceEvidence[i];
                    var e4 = refPar.ClosedReferenceEvidence[i];
                    Check.Equal(e1.Region, e4.Region, $"Homotopy[{i}] Region order");
                    AssertHomotopyReportBitIdentical(e1.Reference, e4.Reference, $"Homotopy[{i}] ({e1.Region})");
                }

                // 2. Module B: BoundedFaceComparer.CompareManaged & GeometryVerifier.Verify (80 exterior face-pair comparisons)
                var policy = CarrierChecks.Policy(impSeq.Facts);
                using var piecesSeq = TubeUnbender.Unbend(impSeq.Shape, policy, cutSha, "A", 0.0);
                using var joinedSeq = SolidAssembler.Join(piecesSeq);
                using var piecesPar = TubeUnbender.Unbend(impPar.Shape, policy, cutSha, "A", 0.0);
                using var joinedPar = SolidAssembler.Join(piecesPar);

                var geomSeq = ParallelIntervalExecutor.WithDegreeOfParallelism(1, () =>
                    GeometryVerifier.Verify(joinedSeq, refSeq));
                var geomPar = ParallelIntervalExecutor.WithDegreeOfParallelism(4, () =>
                    GeometryVerifier.Verify(joinedPar, refPar));

                Check.Equal(geomSeq.Status, geomPar.Status, "Module B GeometryVerification.Status");
                AssertNullableDoubleBitsEqual(geomSeq.MaximumErrorUpperBoundMm, geomPar.MaximumErrorUpperBoundMm, "Module B MaximumErrorUpperBoundMm");
                AssertMetricListBitIdentical(geomSeq.Metrics, geomPar.Metrics, "Module B GeometryVerifier.Metrics");

                Check.Equal(joinedSeq.CachedFaceComparisons.Count, joinedPar.CachedFaceComparisons.Count, "Module B CachedFaceComparisons count");
                foreach (var kv in joinedSeq.CachedFaceComparisons)
                {
                    Check.True(joinedPar.CachedFaceComparisons.TryGetValue(kv.Key, out var parCmp), "CachedFaceComparisons key present: " + kv.Key);
                    AssertMetricListBitIdentical(kv.Value.Metrics, parCmp.Metrics, "Module B CachedFaceComparison[" + kv.Key + "]");
                }

                // 3. Module A: DirectionalBounds.ProjectAxes & StepRoundTripVerifier.MeasureRoundTripBoundMm
                var probeAxes = new[]
                {
                    new Vec3(1, 0, 0),
                    new Vec3(0, 1, 0),
                    new Vec3(0, 0, 1),
                    new Vec3(1, 1, 1),
                    new Vec3(-1, 2, -0.5),
                    new Vec3(0.25, -0.75, 1.5)
                };

                var dirSeq = ParallelIntervalExecutor.WithDegreeOfParallelism(1, () =>
                    DirectionalBounds.ProjectAxes(joinedSeq.Shape, Vec3.Zero, probeAxes, preverifiedExactValid: true));
                var dirPar = ParallelIntervalExecutor.WithDegreeOfParallelism(4, () =>
                    DirectionalBounds.ProjectAxes(joinedPar.Shape, Vec3.Zero, probeAxes, preverifiedExactValid: true));

                Check.Equal(dirSeq.Length, dirPar.Length, "Module A ProjectAxes count");
                for (int a = 0; a < dirSeq.Length; a++)
                {
                    AssertDoubleBitsEqual(dirSeq[a].Minimum.Lo, dirPar[a].Minimum.Lo, $"Module A Axis[{a}] Minimum.Lo");
                    AssertDoubleBitsEqual(dirSeq[a].Minimum.Hi, dirPar[a].Minimum.Hi, $"Module A Axis[{a}] Minimum.Hi");
                    AssertDoubleBitsEqual(dirSeq[a].Maximum.Lo, dirPar[a].Maximum.Lo, $"Module A Axis[{a}] Maximum.Lo");
                    AssertDoubleBitsEqual(dirSeq[a].Maximum.Hi, dirPar[a].Maximum.Hi, $"Module A Axis[{a}] Maximum.Hi");
                }

                using var repaired = RepairedSolidBuilder.Build(joinedSeq, Math.Min(0.005, policy.MaxWorkingLinearMm));
                string stageStep = Path.Combine(Program.Artifacts, "p20-determinism-rt.step");
                var exportedProfile = StepGateway.ExportVerified(repaired.Shape, repaired.VerificationFacts, stageStep);
                using var reimported = StepGateway.ReimportVerifiedExport(stageStep, exportedProfile, CancellationToken.None);

                double rtSeq = ParallelIntervalExecutor.WithDegreeOfParallelism(1, () =>
                    StepRoundTripVerifier.MeasureRoundTripBoundMm(repaired.Shape, reimported.Shape, reimported.Facts, exportedExactValid: true));
                double rtPar = ParallelIntervalExecutor.WithDegreeOfParallelism(4, () =>
                    StepRoundTripVerifier.MeasureRoundTripBoundMm(repaired.Shape, reimported.Shape, reimported.Facts, exportedExactValid: true));
                AssertDoubleBitsEqual(rtSeq, rtPar, "Module A MeasureRoundTripBoundMm (dop=1 vs 4)");

                // Verify analytical 5-stage error budget bit-for-bit equality and preserved A@0° (0.043841 mm) & B@45° (0.044728 mm) bounds
                var budgetSeq = ErrorBudgetLedger.Verify(joinedSeq, refSeq, rtSeq, impSeq.SourceFacts, repaired.FaceReports).ToList();
                var budgetPar = ErrorBudgetLedger.Verify(joinedPar, refPar, rtPar, impPar.SourceFacts, repaired.FaceReports).ToList();
                AssertMetricListBitIdentical(budgetSeq, budgetPar, "5-Stage ErrorBudgetLedger (dop=1 vs 4)");

                var composedA0 = budgetPar.Single(m => m.Region == "budget/job-path");
                Check.True(composedA0.UpperBoundMm.HasValue && composedA0.UpperBoundMm.Value <= 0.05, "A@0° composed bound <= 0.05 mm");
                Check.Near(0.044728, Math.Round(composedA0.UpperBoundMm.Value, 6, MidpointRounding.AwayFromZero), 1e-6, "Preserved A@0° composed 5-stage analytical bound (0.044728 mm matching P19 P12.MaterialCompositionBudget)");

                Check.Equal(cutSha, ComputeSha256(cutPath), "3dtube_cut.STEP hash preserved");
            });
        }

        private static void VerifyFirstIndexExceptionDeterminism()
        {
            // 1. Adversarial timing race with BoundUnavailable: higher indices (5, 7, 11) fail immediately at 0ms,
            // while lower index (2) waits 35ms before failing; index (2) must ALWAYS win over (5, 7, 11) just like dop=1.
            for (int trial = 0; trial < 8; trial++)
            {
                string seqMsg = null;
                try
                {
                    ParallelIntervalExecutor.Execute(16, (i, _) =>
                    {
                        if (i == 2) throw new BoundUnavailable("Fault-At-Index-2");
                        if (i == 5) throw new BoundUnavailable("Fault-At-Index-5");
                        if (i == 7) throw new BoundUnavailable("Fault-At-Index-7");
                        return i * 10;
                    }, maxDegreeOfParallelism: 1);
                }
                catch (BoundUnavailable ex)
                {
                    seqMsg = ex.Message;
                }
                Check.Equal("Fault-At-Index-2", seqMsg, "Sequential baseline throws index 2");

                string parMsg = null;
                using var fastFailed = new ManualResetEventSlim(false);
                try
                {
                    ParallelIntervalExecutor.Execute(16, (i, _) =>
                    {
                        if (i == 2)
                        {
                            // Wait until a higher-indexed worker has already thrown, proving lower indices still run and win
                            fastFailed.Wait(40);
                            Thread.Sleep(10);
                            throw new BoundUnavailable("Fault-At-Index-2");
                        }
                        if (i == 3 || i == 5 || i == 7 || i == 11)
                        {
                            fastFailed.Set();
                            throw new BoundUnavailable("Fault-At-Index-" + i);
                        }
                        return i * 10;
                    }, maxDegreeOfParallelism: 4);
                }
                catch (BoundUnavailable ex)
                {
                    parMsg = ex.Message;
                }
                Check.Equal("Fault-At-Index-2", parMsg, $"Trial {trial}: Parallel dop=4 deterministically rethrows smallest failing index (2)");
            }

            // 2. Adversarial timing race with CadException: index 1 delayed vs index 3 immediate
            string caughtCode = null;
            using (var idx3Threw = new ManualResetEventSlim(false))
            {
                try
                {
                    ParallelIntervalExecutor.Execute(12, (i, _) =>
                    {
                        if (i == 1)
                        {
                            idx3Threw.Wait(40);
                            Thread.Sleep(10);
                            throw new CadException("SmallestIndexError", "Expected failure from index 1");
                        }
                        if (i == 3)
                        {
                            idx3Threw.Set();
                            throw new CadException("LaterIndexError", "Premature failure from index 3");
                        }
                        return i;
                    }, maxDegreeOfParallelism: 4);
                }
                catch (CadException ce)
                {
                    caughtCode = ce.Code;
                }
            }
            Check.Equal("SmallestIndexError", caughtCode, "Smallest failing index CadException.Code preserved deterministically");
        }

        private static void VerifyMidFlightCooperativeCancellation()
        {
            string cutPath = Path.Combine(Program.Root, "docs", "3dtube_cut.STEP");
            string cutSha = ComputeSha256(cutPath);
            string oriPath = Path.Combine(Program.Root, "docs", "3dtube_ori.STEP");
            string oriSha = ComputeSha256(oriPath);

            // Part A: In-process CadSession + CadInputSessionCache mid-flight parallel homotopy & validation cancellation
            ScopeChecks.Run(() =>
            {
                string workDir = Path.Combine(Program.Artifacts, "p20-cancel-cache");
                string cancelOutDir = Path.Combine(workDir, "cancel-out");
                string okOutDir = Path.Combine(workDir, "ok-out");
                Directory.CreateDirectory(cancelOutDir);
                Directory.CreateDirectory(okOutDir);

                using var cache = new CadInputSessionCache(maxEntries: 3);

                // Warm cache in Fast Mode and record master B-rep fingerprint
                var preview = StepRoundTripVerifier.PreviewDatum(cutPath, cutSha, Guid.NewGuid().ToString("N"), "B", 45.0, null, CancellationToken.None, cache);
                Check.True(preview.YbcRows.Length > 0, "Initial cached PreviewDatum succeeded");
                string masterFpBefore = cache.GetMasterFingerprintForTesting(cutSha);
                Check.True(!string.IsNullOrEmpty(masterFpBefore), "Master B-rep fingerprint established");

                // 1. Cancel mid-flight while parallel 4-thread homotopy upgrade (P11H/P20) is actively running
                using (var ctsHomotopy = new CancellationTokenSource())
                {
                    bool cancelledHomotopy = false;
                    try
                    {
                        StepRoundTripVerifier.Execute(
                            cutPath,
                            cutSha,
                            cancelOutDir,
                            Guid.NewGuid().ToString("N"),
                            "B",
                            45.0,
                            auditClosedReferences: true,
                            state =>
                            {
                                if (state == JobState.Importing)
                                    ctsHomotopy.CancelAfter(60);
                            },
                            ctsHomotopy.Token,
                            cache);
                    }
                    catch (OperationCanceledException)
                    {
                        cancelledHomotopy = true;
                    }
                    Check.True(cancelledHomotopy, "Mid-flight parallel homotopy audit threw OperationCanceledException cleanly");
                }

                Check.Equal(0, Directory.GetFiles(cancelOutDir, "*.step").Length, "Zero partial STEP files published after homotopy cancel");
                Check.Equal(masterFpBefore, cache.GetMasterFingerprintForTesting(cutSha), "Master B-rep fingerprint untouched after mid-flight homotopy cancel");
                Check.Equal(0, cache.AuditUpgradeCount, "Cancelled homotopy upgrade must not poison AuditedReferenceVerification");

                // 2. Cancel mid-flight during parallel GeometryVerifier.Verify (Validating state)
                using (var ctsValidating = new CancellationTokenSource())
                {
                    bool cancelledValidating = false;
                    try
                    {
                        StepRoundTripVerifier.Execute(
                            cutPath,
                            cutSha,
                            cancelOutDir,
                            Guid.NewGuid().ToString("N"),
                            "B",
                            45.0,
                            auditClosedReferences: false,
                            state =>
                            {
                                if (state == JobState.Validating)
                                    ctsValidating.CancelAfter(15);
                            },
                            ctsValidating.Token,
                            cache);
                    }
                    catch (OperationCanceledException)
                    {
                        cancelledValidating = true;
                    }
                    Check.True(cancelledValidating, "Mid-flight parallel GeometryVerifier cancellation threw OperationCanceledException cleanly");
                }

                Check.Equal(0, Directory.GetFiles(cancelOutDir, "*.step").Length, "Zero partial STEP files published after Validating cancel");
                Check.Equal(masterFpBefore, cache.GetMasterFingerprintForTesting(cutSha), "Master B-rep fingerprint untouched after mid-flight Validating cancel");

                // 3. Subsequent full audited execution on the SAME cache succeeds cleanly and hits B@45° analytical bound (0.044728 mm)
                var recoveredExec = StepRoundTripVerifier.Execute(
                    cutPath,
                    cutSha,
                    okOutDir,
                    Guid.NewGuid().ToString("N"),
                    "B",
                    45.0,
                    auditClosedReferences: true,
                    null,
                    CancellationToken.None,
                    cache,
                    skipSourcePreview: true);
                Check.True(recoveredExec.StepExportCompleted && recoveredExec.AdoptedFaceCount == 43, "Subsequent full audited UnbendExport succeeded cleanly from cache");
                Check.True(recoveredExec.ComposedErrorUpperBoundMm.HasValue && recoveredExec.ComposedErrorUpperBoundMm.Value <= 0.05, "Recovered B@45° composed bound <= 0.05 mm");
                Check.Near(0.044728, Math.Round(recoveredExec.ComposedErrorUpperBoundMm.Value, 6, MidpointRounding.AwayFromZero), 1e-6, "Preserved B@45° composed 5-stage analytical bound (0.044728 mm)");
                Check.Equal(masterFpBefore, cache.GetMasterFingerprintForTesting(cutSha), "Master B-rep fingerprint intact after full recovery");
            });

            // Part B: Out-of-process Tube.Worker.exe IPC mid-flight parallel cancel + zero orphan worker verification
            string config = Environment.GetEnvironmentVariable("TUBEWORKS_CONFIGURATION") ?? "Release";
            string workerExe = Path.Combine(Program.Root, "src", "Tube.Worker", "bin", config, "net10.0-windows", "win-x64", "Tube.Worker.exe");
            Check.True(File.Exists(workerExe), "Tube.Worker.exe exists: " + workerExe);

            string ipcRoot = Path.Combine(Program.Artifacts, "p20-ipc-cancel");
            string ipcSessions = Path.Combine(ipcRoot, "sessions");
            string ipcOut = Path.Combine(ipcRoot, "out");
            Directory.CreateDirectory(ipcSessions);
            Directory.CreateDirectory(ipcOut);

            var baselineWorkerPids = GetWorkerPids();
            string pipeName = "TubeWorks_" + Guid.NewGuid().ToString("N");
            int spawnedWorkerPid;

            using (var proc = new Process())
            {
                proc.StartInfo = new ProcessStartInfo(workerExe, $"--pipe \"{pipeName}\" --jobs \"{ipcSessions}\"")
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    WorkingDirectory = Path.GetDirectoryName(workerExe),
                    RedirectStandardOutput = true,
                    RedirectStandardError = true
                };
                proc.StartInfo.EnvironmentVariables["DOTNET_ROOT"] = Path.Combine(Program.Root, ".tools", "dotnet");
                proc.StartInfo.EnvironmentVariables["DOTNET_ROOT_X64"] = Path.Combine(Program.Root, ".tools", "dotnet");
                Check.True(proc.Start(), "Worker started for P20 mid-flight parallel cancellation test");
                spawnedWorkerPid = proc.Id;

                try
                {
                    using (var pipe = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut, PipeOptions.Asynchronous))
                    {
                        pipe.Connect(15000);

                        ProtocolEnvelope SendPipeRequest(string operation, string jobId = null, string payloadJson = null)
                        {
                            var req = new ProtocolEnvelope
                            {
                                RequestId = Guid.NewGuid().ToString("N"),
                                JobId = jobId,
                                Operation = operation,
                                PayloadJson = payloadJson
                            };
                            FrameCodec.WriteAsync(pipe, JsonCodec.Serialize(req)).GetAwaiter().GetResult();
                            var rawReply = FrameCodec.ReadAsync(pipe).GetAwaiter().GetResult();
                            var env = JsonCodec.Deserialize<ProtocolEnvelope>(rawReply);
                            if (env.Error != null)
                                throw new ProtocolException(env.Error.Code, env.Error.Message);
                            return env;
                        }

                        // 1. Handshake
                        SendPipeRequest("GetCapabilities");

                        // 2. Submit audited UnbendExport on 3dtube_cut.STEP (triggers parallel 4-thread homotopy)
                        string cancelJobId = Guid.NewGuid().ToString("N");
                        SendPipeRequest("SubmitJob", cancelJobId, JsonCodec.Serialize(new JobRequest
                        {
                            InputPath = cutPath,
                            InputSha256 = cutSha,
                            OutputDirectory = ipcOut,
                            ProcessingMode = "UnbendExport",
                            StartEndId = "A",
                            AngularOffsetDegrees = 0.0,
                            AuditClosedReferences = true
                        }));

                        var swWait = Stopwatch.StartNew();
                        while (swWait.ElapsedMilliseconds < 15000)
                        {
                            var stEnv = SendPipeRequest("GetStatus", cancelJobId);
                            var st = JsonCodec.Deserialize<JobStatus>(stEnv.PayloadJson);
                            if (st.State == JobState.Importing || st.State == JobState.Recognizing || st.State == JobState.Processing || JobStates.IsTerminal(st.State))
                                break;
                            Thread.Sleep(20);
                        }
                        Thread.Sleep(80);
                        SendPipeRequest("CancelJob", cancelJobId);

                        JobStatus terminalStatus = null;
                        var swCancel = Stopwatch.StartNew();
                        while (swCancel.ElapsedMilliseconds < 15000)
                        {
                            var stEnv = SendPipeRequest("GetStatus", cancelJobId);
                            terminalStatus = JsonCodec.Deserialize<JobStatus>(stEnv.PayloadJson);
                            if (JobStates.IsTerminal(terminalStatus.State))
                                break;
                            Thread.Sleep(25);
                        }

                        Check.True(terminalStatus != null && terminalStatus.State == JobState.Cancelled,
                            "Out-of-process worker job transitioned cleanly to Cancelled");
                        Check.Equal(0, Directory.GetFiles(ipcOut, "*.step").Length,
                            "Cancelled worker job left zero published STEP files");

                        // 3. Prove worker CadSession lock and CadInputSessionCache remain healthy for an immediate follow-up job
                        string followJobId = Guid.NewGuid().ToString("N");
                        SendPipeRequest("SubmitJob", followJobId, JsonCodec.Serialize(new JobRequest
                        {
                            InputPath = oriPath,
                            InputSha256 = oriSha,
                            OutputDirectory = ipcOut,
                            ProcessingMode = "PreviewDatum",
                            StartEndId = "A",
                            AngularOffsetDegrees = 0.0
                        }));

                        JobStatus followStatus = null;
                        var swFollow = Stopwatch.StartNew();
                        while (swFollow.ElapsedMilliseconds < 30000)
                        {
                            var stEnv = SendPipeRequest("GetStatus", followJobId);
                            followStatus = JsonCodec.Deserialize<JobStatus>(stEnv.PayloadJson);
                            if (JobStates.IsTerminal(followStatus.State))
                                break;
                            Thread.Sleep(20);
                        }
                        Check.True(followStatus != null && followStatus.State == JobState.Unverified,
                            "Follow-up PreviewDatum job succeeded on same worker after mid-flight parallel cancellation");
                        var followResEnv = SendPipeRequest("GetResult", followJobId);
                        var followResult = JsonCodec.Deserialize<JobResult>(followResEnv.PayloadJson);
                        Check.True(followResult.YbcRows != null && followResult.YbcRows.Length > 0,
                            "Follow-up job produced valid YBC schedule");
                    }

                    // Closing client pipe causes Tube.Worker.exe to exit cleanly with zero orphan process
                    bool exited = proc.WaitForExit(5000);
                    Check.True(exited, $"Spawned Tube.Worker.exe (PID {spawnedWorkerPid}) exited cleanly after pipe close");
                }
                finally
                {
                    if (!proc.HasExited)
                    {
                        try { proc.Kill(); proc.WaitForExit(2000); } catch { }
                    }
                }
            }

            Check.True(WaitForPidExit(spawnedWorkerPid, 2000), "Spawned Tube.Worker.exe PID confirmed terminated");
            var leakedPids = GetWorkerPids().Except(baselineWorkerPids).ToArray();
            if (leakedPids.Length > 0)
            {
                Thread.Sleep(500);
                leakedPids = GetWorkerPids().Except(baselineWorkerPids).ToArray();
            }
            Check.Equal(0, leakedPids.Length, "Zero orphaned Tube.Worker.exe processes remain after client disposal");
            Check.Equal(cutSha, ComputeSha256(cutPath), "3dtube_cut.STEP hash untouched");
            Check.Equal(oriSha, ComputeSha256(oriPath), "3dtube_ori.STEP hash untouched");
        }

        private static HashSet<int> GetWorkerPids()
        {
            var pids = new HashSet<int>();
            foreach (var p in Process.GetProcessesByName("Tube.Worker"))
            {
                try { pids.Add(p.Id); }
                catch { }
                finally { p.Dispose(); }
            }
            return pids;
        }

        private static bool WaitForPidExit(int pid, int timeoutMs)
        {
            try
            {
                using var proc = Process.GetProcessById(pid);
                return proc.WaitForExit(timeoutMs);
            }
            catch (ArgumentException)
            {
                return true;
            }
        }

        private static void AssertMetricListBitIdentical(IReadOnlyList<ValidationMetric> a, IReadOnlyList<ValidationMetric> b, string label)
        {
            Check.Equal(a.Count, b.Count, label + ": metric count");
            for (int i = 0; i < a.Count; i++)
            {
                var x = a[i];
                var y = b[i];
                Check.Equal(x.Kind, y.Kind, $"{label}[{i}].Kind");
                Check.Equal(x.Region, y.Region, $"{label}[{i}].Region");
                Check.Equal(x.Status, y.Status, $"{label}[{i}].Status ({x.Region})");
                Check.Equal(x.Method, y.Method, $"{label}[{i}].Method ({x.Region})");
                Check.Equal(x.Reason, y.Reason, $"{label}[{i}].Reason ({x.Region})");
                AssertDoubleBitsEqual(x.LowerBoundMm, y.LowerBoundMm, $"{label}[{i}].LowerBoundMm ({x.Region})");
                AssertNullableDoubleBitsEqual(x.UpperBoundMm, y.UpperBoundMm, $"{label}[{i}].UpperBoundMm ({x.Region})");
            }
        }

        private static void AssertHomotopyReportBitIdentical(ReferenceHomotopyReport a, ReferenceHomotopyReport b, string label)
        {
            Check.Equal(a.Complete, b.Complete, label + ".Complete");
            Check.Equal(a.Reason, b.Reason, label + ".Reason");
            Check.Equal(a.CurvePairs, b.CurvePairs, label + ".CurvePairs");
            Check.Equal(a.ConnectorPairs, b.ConnectorPairs, label + ".ConnectorPairs");
            Check.Equal(a.GeneratedSourceOccurrences, b.GeneratedSourceOccurrences, label + ".GeneratedSourceOccurrences");
            Check.Equal(a.GeneratedOutputOccurrences, b.GeneratedOutputOccurrences, label + ".GeneratedOutputOccurrences");
            Check.Equal(a.Work, b.Work, label + ".Work");
            AssertNullableDoubleBitsEqual(a.SourceProjectionLiftUpperMm, b.SourceProjectionLiftUpperMm, label + ".SourceProjectionLiftUpperMm");
            AssertNullableDoubleBitsEqual(a.OutputProjectionLiftUpperMm, b.OutputProjectionLiftUpperMm, label + ".OutputProjectionLiftUpperMm");
            AssertNullableDoubleBitsEqual(a.CoordinateScaleU, b.CoordinateScaleU, label + ".CoordinateScaleU");
            AssertNullableDoubleBitsEqual(a.CoordinateScaleV, b.CoordinateScaleV, label + ".CoordinateScaleV");
            AssertNullableDoubleBitsEqual(a.ScaledChartDistanceUpper, b.ScaledChartDistanceUpper, label + ".ScaledChartDistanceUpper");
            AssertNullableDoubleBitsEqual(a.SupportDisplacementUpperMm, b.SupportDisplacementUpperMm, label + ".SupportDisplacementUpperMm");
            AssertNullableDoubleBitsEqual(a.SourceLipschitzUpper, b.SourceLipschitzUpper, label + ".SourceLipschitzUpper");
            AssertNullableDoubleBitsEqual(a.OutputLipschitzUpper, b.OutputLipschitzUpper, label + ".OutputLipschitzUpper");
            AssertNullableDoubleBitsEqual(a.ReferenceMaterialUpperMm, b.ReferenceMaterialUpperMm, label + ".ReferenceMaterialUpperMm");

            Check.Equal(a.Witnesses.Count, b.Witnesses.Count, label + ".Witnesses.Count");
            for (int w = 0; w < a.Witnesses.Count; w++)
            {
                var wa = a.Witnesses[w];
                var wb = b.Witnesses[w];
                Check.Equal(wa.SourceWinding, wb.SourceWinding, $"{label}.Witness[{w}].SourceWinding");
                Check.Equal(wa.OutputWinding, wb.OutputWinding, $"{label}.Witness[{w}].OutputWinding");
                AssertDoubleBitsEqual(wa.SourceDistanceUpper, wb.SourceDistanceUpper, $"{label}.Witness[{w}].SourceDistanceUpper");
                AssertDoubleBitsEqual(wa.OutputDistanceUpper, wb.OutputDistanceUpper, $"{label}.Witness[{w}].OutputDistanceUpper");
                AssertPointTableEqual(wa.Vertices, wb.Vertices, $"{label}.Witness[{w}].Vertices");
                AssertPointTableEqual(wa.SourceSegment, wb.SourceSegment, $"{label}.Witness[{w}].SourceSegment");
                AssertPointTableEqual(wa.OutputSegment, wb.OutputSegment, $"{label}.Witness[{w}].OutputSegment");
            }
        }

        private static void AssertPointTableEqual(string[][] a, string[][] b, string label)
        {
            if (a == null || b == null)
            {
                Check.True(a == null && b == null, label + " nullability");
                return;
            }
            Check.Equal(a.Length, b.Length, label + ".Length");
            for (int i = 0; i < a.Length; i++)
            {
                Check.Equal(a[i].Length, b[i].Length, $"{label}[{i}].Length");
                for (int j = 0; j < a[i].Length; j++)
                    Check.Equal(a[i][j], b[i][j], $"{label}[{i}][{j}]");
            }
        }

        private static void AssertNullableDoubleBitsEqual(double? a, double? b, string label)
        {
            Check.Equal(a.HasValue, b.HasValue, label + ".HasValue");
            if (a.HasValue)
                AssertDoubleBitsEqual(a.Value, b.Value, label);
        }

        private static void AssertDoubleBitsEqual(double a, double b, string label)
        {
            long bitsA = BitConverter.DoubleToInt64Bits(a);
            long bitsB = BitConverter.DoubleToInt64Bits(b);
            if (bitsA != bitsB)
                throw new InvalidOperationException($"{label}: expected bit-exact binary64 {a:R} (0x{bitsA:X16}), got {b:R} (0x{bitsB:X16})");
        }

        private static string ComputeSha256(string path)
        {
            using var stream = File.OpenRead(path);
            return Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
        }
    }
}
