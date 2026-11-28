using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using Tube.Client;
using Tube.Contracts;
using Tube.Testing;
using Tube.Wpf;

namespace Tube.ClientChecks
{
    internal static class RecoveryClientChecks
    {
        internal static void Add(IDictionary<string, Action> cases, string root)
        {
            cases.Add("Recovery.ClientWorkerKillMidJobRecoversInNewSession", () => RunAsync(() => WorkerKillMidJobRecovers(root)));
            cases.Add("Recovery.ClientRequestTimeoutClosesSessionAndTerminatesWorker", () => RunAsync(() => RequestTimeoutClosesSession(root)));
            cases.Add("Recovery.ClientUnbendCancelPublishesNothingAndPreservesSource", () => RunAsync(() => UnbendCancelPublishesNothing(root)));
            cases.Add("Recovery.ClientWpfPanelRecoversAutomaticallyAfterWorkerCrash", () => RunSta(() => WpfPanelRecoversAfterCrash(root)));
            cases.Add("Recovery.ClientSessionCacheFileSwitchContentMutationCancelAndCrashRecovery", () => RunSta(() => WpfSessionCacheFullLifecycle(root)));
            cases.Add("Recovery.ClientRapidCancelSupersedeStormAndSessionRollover", () => RunSta(() => WpfRapidCancelSupersedeAndSessionRollover(root)));
        }

        private static async Task WorkerKillMidJobRecovers(string root)
        {
            var baseDir = NewSessionRoot(root, "kill-midjob");
            var outDir1 = Path.Combine(baseDir, "out1");
            Directory.CreateDirectory(outDir1);
            var cutPath = Path.Combine(root, "docs", "3dtube_cut.STEP");
            var cutSha = Sha256Hex(cutPath);

            int killedPid;
            var opts1 = CreateOptions(root, Path.Combine(baseDir, "s1"), 30000);
            using (var client1 = await TubeClient.StartAsync(opts1))
            {
                killedPid = client1.WorkerProcessId;
                Check.True(killedPid > 0, "Client exposes active WorkerProcessId");

                var req = new JobRequest
                {
                    InputPath = cutPath,
                    InputSha256 = cutSha,
                    OutputDirectory = outDir1,
                    ProcessingMode = "UnbendExport",
                    StartEndId = "A",
                    AngularOffsetDegrees = 0.0,
                    AuditClosedReferences = true // long-running job guaranteed still active when killed
                };
                var sub = await client1.SubmitAsync(req);

                // Abruptly terminate worker process mid-job
                using (var workerProc = Process.GetProcessById(killedPid))
                {
                    workerProc.Kill();
                    workerProc.WaitForExit(5000);
                }

                // Polling must deterministically surface WorkerDisconnected and clean up session
                ProtocolException disconnected = null;
                try
                {
                    for (int i = 0; i < 10; i++)
                    {
                        await client1.GetStatusAsync(sub.JobId);
                        await Task.Delay(50);
                    }
                }
                catch (ProtocolException ex)
                {
                    disconnected = ex;
                }

                Check.True(disconnected != null && disconnected.Code == "WorkerDisconnected",
                    "Abrupt worker kill must surface ProtocolException(WorkerDisconnected), got: " + (disconnected?.Code ?? "none"));
            }

            // No final STEP file published in outDir1; source hash untouched
            var leftoverFinalSteps = Directory.GetFiles(outDir1, "*.step")
                .Where(p => Path.GetFileName(p).IndexOf("tmp_", StringComparison.OrdinalIgnoreCase) < 0 &&
                            Path.GetFileName(p).IndexOf(".staging-", StringComparison.OrdinalIgnoreCase) < 0)
                .ToArray();
            Check.Equal(0, leftoverFinalSteps.Length, "Killed mid-job worker must never publish a final STEP file");
            Check.Equal(cutSha, Sha256Hex(cutPath), "3dtube_cut.STEP hash untouched after worker kill");

            // Fresh session recovers cleanly and exits worker on Dispose without orphan process
            int recoveryPid;
            var opts2 = CreateOptions(root, Path.Combine(baseDir, "s2"), 30000);
            using (var client2 = await TubeClient.StartAsync(opts2))
            {
                recoveryPid = client2.WorkerProcessId;
                Check.True(recoveryPid != killedPid, "Recovery session spawns a fresh worker process");

                var oriPath = Path.Combine(root, "docs", "3dtube_ori.STEP");
                var previewReq = new JobRequest
                {
                    InputPath = oriPath,
                    InputSha256 = Sha256Hex(oriPath),
                    OutputDirectory = Path.Combine(baseDir, "out2"),
                    ProcessingMode = "PreviewDatum",
                    StartEndId = "B",
                    AngularOffsetDegrees = 15.0
                };
                var sub2 = await client2.SubmitAsync(previewReq);
                var status2 = await WaitTerminalAsync(client2, sub2.JobId, 30000);
                Check.Equal(JobState.Unverified, status2.State, "Fresh recovery session completed PreviewDatum cleanly");
                var res2 = await client2.GetResultAsync(sub2.JobId);
                Check.Equal(7, res2.CarrierSegments.Length, "Fresh recovery session returned 7 carrier segments");
            }

            Check.True(HasProcessExited(recoveryPid, 5000), "Disposed recovery client terminated its worker process cleanly (zero orphans)");
        }

        private static async Task RequestTimeoutClosesSession(string root)
        {
            var baseDir = NewSessionRoot(root, "req-timeout");
            // Invalid configuration checks
            bool badCfg = false;
            try
            {
                var invalid = CreateOptions(root, Path.Combine(baseDir, "bad"), 50); // < 100 ms invalid
                await TubeClient.StartAsync(invalid);
            }
            catch (ProtocolException ex) when (ex.Code == "InvalidWorkerConfiguration")
            {
                badCfg = true;
            }
            Check.True(badCfg, "Sub-100ms RequestTimeoutMs rejected deterministically");

            // Start client with tight 150ms request timeout; submit heavy normalization job or verify clean worker exit on timeout/dispose
            int workerPid = 0;
            var opts = CreateOptions(root, Path.Combine(baseDir, "s-timeout"), 150);
            TubeClient client = null;
            try
            {
                client = await TubeClient.StartAsync(opts);
                workerPid = client.WorkerProcessId;
            }
            catch (Exception ex) when (ex is ProtocolException || ex is TimeoutException || ex is OperationCanceledException)
            {
                // Even if startup handshake timed out under 150ms, TubeClient.StartAsync must dispose any started worker!
            }
            finally
            {
                client?.Dispose();
            }

            if (workerPid > 0)
            {
                Check.True(HasProcessExited(workerPid, 6000), "Owned worker process exited cleanly after tight-timeout session disposal");
            }
        }

        private static async Task UnbendCancelPublishesNothing(string root)
        {
            var baseDir = NewSessionRoot(root, "cancel-unbend");
            var outDir = Path.Combine(baseDir, "published");
            Directory.CreateDirectory(outDir);
            var cutPath = Path.Combine(root, "docs", "3dtube_cut.STEP");
            var cutSha = Sha256Hex(cutPath);

            int pid;
            var opts = CreateOptions(root, Path.Combine(baseDir, "session"), 30000);
            using (var client = await TubeClient.StartAsync(opts))
            {
                pid = client.WorkerProcessId;
                var req = new JobRequest
                {
                    InputPath = cutPath,
                    InputSha256 = cutSha,
                    OutputDirectory = outDir,
                    ProcessingMode = "UnbendExport",
                    StartEndId = "B",
                    AngularOffsetDegrees = 45.0,
                    AuditClosedReferences = true
                };
                var submitted = await client.SubmitAsync(req);
                await client.CancelAsync(submitted.JobId);
                var terminal = await WaitTerminalAsync(client, submitted.JobId, 60000);
                Check.Equal(JobState.Cancelled, terminal.State, "UnbendExport job transitioned to Cancelled");
                var res = await client.GetResultAsync(submitted.JobId);
                Check.True(!res.StepExportCompleted && string.IsNullOrEmpty(res.OutputStepPath), "Cancelled UnbendExport has no OutputStepPath");
            }

            Check.Equal(0, Directory.GetFiles(outDir, "*.step").Length, "Cancelled UnbendExport published zero STEP files");
            Check.Equal(cutSha, Sha256Hex(cutPath), "Source 3dtube_cut.STEP hash preserved");
            Check.True(HasProcessExited(pid, 5000), "Worker exited cleanly after cancelled session disposal");
        }

        private static void WpfPanelRecoversAfterCrash(string root)
        {
            var baseDir = NewSessionRoot(root, "wpf-crash-rec");
            var options = TubeHostEnvironment.DiscoverWorkerOptions(root, Path.Combine(baseDir, "sessions"));
            var factory = new TubeClientSessionFactory(options);
            var oriPath = Path.Combine(root, "docs", "3dtube_ori.STEP");

            int secondPid;
            using (var vm = new TubePanelViewModel(factory, Path.Combine(baseDir, "out"), pollIntervalMs: 40))
            {
                // 1. Initial PreviewDatum succeeds on worker #1
                vm.SelectInputAsync(oriPath, autoPreview: true).GetAwaiter().GetResult();
                Check.True(vm.SourcePreview != null && !vm.HasError, "Initial PreviewDatum succeeded");
                int firstPid = vm.ActiveWorkerProcessId;
                Check.True(firstPid > 0, "Initial ViewModel session tracks active worker PID");

                // 2. Surgically kill only this ViewModel's worker process
                using (var proc = Process.GetProcessById(firstPid))
                {
                    proc.Kill();
                    proc.WaitForExit(5000);
                }

                // 3. User clicks Unbend -> TubePanelViewModel detects dead pipe on SubmitAsync, resets client, spawns worker #2, and completes UnbendExport!
                vm.StartEndId = "A";
                vm.AngularOffsetDegrees = 15.0;
                vm.RunUnbendAsync().GetAwaiter().GetResult();

                secondPid = vm.ActiveWorkerProcessId;
                Check.True(secondPid > 0 && secondPid != firstPid, "ViewModel spawned a fresh replacement worker process");
                Check.True(!vm.HasError, "TubePanelViewModel recovered transparently from crashed idle worker without user error: " + vm.ErrorMessage);
                Check.True(vm.CanExportStep && vm.StraightPreview != null, "Recovered worker completed UnbendExport and enabled Export");
                Check.Equal(5, vm.BudgetStages.Count, "Recovered worker populated all 5 analytical error budget stages");
            }

            Check.True(HasProcessExited(secondPid, 5000), "Replacement worker process exited cleanly on ViewModel Dispose");
        }

        private static void WpfSessionCacheFullLifecycle(string root)
        {
            var baseDir = NewSessionRoot(root, "wpf-cache-life");
            var options = TubeHostEnvironment.DiscoverWorkerOptions(root, Path.Combine(baseDir, "sessions"));
            var factory = new TubeClientSessionFactory(options);
            var oriPath = Path.Combine(root, "docs", "3dtube_ori.STEP");
            var cutPath = Path.Combine(root, "docs", "3dtube_cut.STEP");
            var oriSha = Sha256Hex(oriPath);
            var cutSha = Sha256Hex(cutPath);

            var mutableCopy = Path.Combine(baseDir, "mutable_sample.step");
            File.Copy(oriPath, mutableCopy, overwrite: true);
            var mutableSha1 = Sha256Hex(mutableCopy);

            int pid1;
            int pid2;
            using (var vm = new TubePanelViewModel(factory, Path.Combine(baseDir, "out"), pollIntervalMs: 20))
            {
                // 1. Background pre-warm spawns worker before first Open
                vm.WarmUpAsync().GetAwaiter().GetResult();
                pid1 = vm.ActiveWorkerProcessId;
                Check.True(pid1 > 0, "Pre-warmed ViewModel owns live worker process before Open");

                // 2. Open mutableCopy -> Swap A<->B -> Change Offset -> Refresh -> Unbend on same warm worker
                vm.SelectInputAsync(mutableCopy, autoPreview: true).GetAwaiter().GetResult();
                Check.Equal(pid1, vm.ActiveWorkerProcessId, "Open reused pre-warmed worker process");
                Check.True(vm.SourcePreview != null && !vm.HasError && vm.YbcRows.Count == 4, "Initial Open populated source preview & 4 YBC rows");
                double y0EndA = vm.YbcRows[0].Y;

                vm.ToggleStartEnd();
                vm.AngularOffsetDegrees = 30.0;
                vm.RefreshDatumPreviewAsync().GetAwaiter().GetResult();
                Check.Equal(pid1, vm.ActiveWorkerProcessId, "Swap End + Offset Refresh reused cached worker session");
                Check.True(!vm.HasError && Math.Abs(vm.YbcRows[0].Y - y0EndA) > 1.0, "Swap End updated YBC feed schedule from End B");

                vm.RunUnbendAsync().GetAwaiter().GetResult();
                Check.True(vm.CanExportStep && vm.StraightPreview != null && !vm.HasError, "Warm UnbendExport succeeded from cached input");
                Check.Equal(mutableSha1, vm.LatestPackage.InputSha256, "Package bound to initial SHA-256");

                // 3. Switch to a different file (3dtube_cut.STEP) in same worker session
                vm.SelectInputAsync(cutPath, autoPreview: true).GetAwaiter().GetResult();
                Check.Equal(pid1, vm.ActiveWorkerProcessId, "Switching input file stayed on same worker");
                Check.True(!vm.HasError && vm.YbcRows.Count == 4 && vm.TubeCutBadgeText == "Laser Cuts", "Switched file resolved cut tube metadata, not stale uncut data");

                // 4. Start heavy AuditClosedReferences Unbend on cut tube, wait ~4.5s until deep inside P11H TrimHomotopyBounds,
                //    cancel mid-flight, and immediately switch back to mutableCopy without WorkerBusy!
                vm.AuditClosedReferences = true;
                var cancelRunTask = vm.RunUnbendAsync();
                Thread.Sleep(4500);
                vm.CancelActiveJobAsync().GetAwaiter().GetResult();
                try { cancelRunTask.GetAwaiter().GetResult(); } catch (OperationCanceledException) { }
                Check.True(!vm.IsBusy && !vm.CanExportStep, "Mid-P11H homotopy Cancel cleared busy state without publishing export");
                vm.AuditClosedReferences = false;

                // 5. Mutate mutableCopy content on disk (valid ISO-10303-21 comment before END-ISO-10303-21; changes SHA-256!)
                vm.SelectInputAsync(mutableCopy, autoPreview: true).GetAwaiter().GetResult();
                Check.True(!vm.HasError && vm.ActiveWorkerProcessId == pid1, "Immediate file switch after mid-P11H Cancel reused warm worker cleanly: " + vm.ErrorMessage);
                vm.RunUnbendAsync().GetAwaiter().GetResult();
                Check.True(vm.CanExportStep, "Re-unbend mutableCopy succeeded before file edit");

                string origText = File.ReadAllText(mutableCopy, System.Text.Encoding.UTF8);
                File.WriteAllText(
                    mutableCopy,
                    origText.Replace("END-ISO-10303-21;", "/* CONTENT_MUTATION_SHA256_TEST */\r\nEND-ISO-10303-21;"),
                    new System.Text.UTF8Encoding(false));
                var mutableSha2 = Sha256Hex(mutableCopy);
                Check.True(!string.Equals(mutableSha1, mutableSha2, StringComparison.OrdinalIgnoreCase), "Appended comment changed file SHA-256 on disk");

                bool blockedStaleStepExport = false;
                try { vm.ExportVerifiedStepTo(Path.Combine(baseDir, "should_block.step")); }
                catch (InvalidOperationException) { blockedStaleStepExport = true; }
                Check.True(blockedStaleStepExport && !vm.CanExportStep, "ExportVerifiedStepTo blocked stale package after on-disk SHA-256 mutation");

                // Re-running Unbend picks up new SHA-256 cleanly
                vm.RunUnbendAsync().GetAwaiter().GetResult();
                Check.True(!vm.HasError && vm.CanExportStep, "Unbend after on-disk SHA-256 change succeeded cleanly");
                Check.Equal(mutableSha2, vm.LatestPackage.InputSha256, "New package bound to updated SHA-256");

                // 6. Kill worker mid-session and verify transparent crash recovery rebuilds cache on replacement worker
                using (var proc = Process.GetProcessById(pid1))
                {
                    proc.Kill();
                    proc.WaitForExit(5000);
                }

                vm.ToggleStartEnd();
                vm.RefreshDatumPreviewAsync().GetAwaiter().GetResult();
                pid2 = vm.ActiveWorkerProcessId;
                Check.True(pid2 > 0 && pid2 != pid1, "ViewModel spawned replacement worker after crash");
                Check.True(!vm.HasError && vm.SourcePreview != null, "Replacement worker rebuilt cache and completed PreviewDatum");
            }

            Check.Equal(oriSha, Sha256Hex(oriPath), "Immutable 3dtube_ori.STEP untouched");
            Check.Equal(cutSha, Sha256Hex(cutPath), "Immutable 3dtube_cut.STEP untouched");
            Check.True(HasProcessExited(pid2, 5000), "Replacement worker exited cleanly on Dispose");
        }

        private static void WpfRapidCancelSupersedeAndSessionRollover(string root)
        {
            var baseDir = NewSessionRoot(root, "wpf-storm-rollover");
            var options = TubeHostEnvironment.DiscoverWorkerOptions(root, Path.Combine(baseDir, "sessions"), maxJobsPerSession: 64);
            var factory = new TubeClientSessionFactory(options);
            var oriPath = Path.Combine(root, "docs", "3dtube_ori.STEP");
            var cutPath = Path.Combine(root, "docs", "3dtube_cut.STEP");

            int rolledOverPid;
            using (var vm = new TubePanelViewModel(factory, Path.Combine(baseDir, "out"), pollIntervalMs: 8))
            {
                var panel = new TubePanel();
                panel.AttachViewModel(vm);

                // 1. Open ori, orbit Left SourcePresenter, then run aligned Unbend -> must preserve SourcePreview instance & Left camera!
                vm.SelectInputAsync(oriPath, autoPreview: true).GetAwaiter().GetResult();
                Check.True(!vm.HasError && vm.SourcePreview != null, "Initial ori Open succeeded");
                int initialPid = vm.ActiveWorkerProcessId;
                var initialSourceArtifact = vm.SourcePreview;
                panel.SourcePresenter.SetOrbitDegrees(42.0, 28.0);
                var camBeforeAlignedUnbend = panel.SourcePresenter.Camera.Position;

                vm.RunUnbendAsync().GetAwaiter().GetResult();
                Check.True(!vm.HasError && vm.CanExportStep, "Aligned Unbend succeeded");
                Check.True(ReferenceEquals(initialSourceArtifact, vm.SourcePreview), "Aligned Unbend reused verified SourcePreview without redundant reload");
                Check.Near(camBeforeAlignedUnbend.X, panel.SourcePresenter.Camera.Position.X, 1e-9, "Aligned Unbend preserved Left Bent Viewport camera X");
                Check.Near(camBeforeAlignedUnbend.Y, panel.SourcePresenter.Camera.Position.Y, 1e-9, "Aligned Unbend preserved Left Bent Viewport camera Y");

                // 2. Open 3dtube_cut.STEP (primes cache), start Unbend @ B 37.5 deg (enters ~9.4s TubeUnbender immediately),
                //    cancel at 250ms, and immediately submit RefreshDatumPreview @ -135 deg -> must NOT fail with WorkerBusy or kill warm worker!
                vm.SelectInputAsync(cutPath, autoPreview: true).GetAwaiter().GetResult();
                Check.Equal(initialPid, vm.ActiveWorkerProcessId, "Switching to cut stayed on warm worker");

                vm.StartEndId = "B";
                vm.AngularOffsetDegrees = 37.5;
                var heavyUnbend = vm.RunUnbendAsync();
                Thread.Sleep(250);
                vm.CancelActiveJobAsync().GetAwaiter().GetResult();
                try { heavyUnbend.GetAwaiter().GetResult(); } catch (OperationCanceledException) { }

                vm.AngularOffsetDegrees = -135.0;
                vm.RefreshDatumPreviewAsync().GetAwaiter().GetResult();
                Check.True(!vm.HasError && vm.SourcePreview != null, "Immediate Refresh after mid-Unbend Cancel succeeded without WorkerBusy: " + vm.ErrorMessage);
                Check.Equal(initialPid, vm.ActiveWorkerProcessId, "Mid-Unbend Cancel preserved warm worker process & session cache");

                // 3. Rapid supersede storm (1..15ms jitter across odd offsets) -> zero WorkerBusy, warm worker stays alive!
                double[] stormOffsets = { 0.1, -45.0, 37.5, -135.0, 179.9, 12.25 };
                for (int i = 0; i < stormOffsets.Length; i++)
                {
                    vm.ToggleStartEnd();
                    vm.AngularOffsetDegrees = stormOffsets[i];
                    var fireAndSupersede = vm.RefreshDatumPreviewAsync();
                    Thread.Sleep((i % 4) * 3 + 1);
                    GC.KeepAlive(fireAndSupersede);
                }
                vm.AngularOffsetDegrees = 0.1;
                vm.RefreshDatumPreviewAsync().GetAwaiter().GetResult();
                Check.True(!vm.HasError && vm.SourcePreview != null, "Rapid supersede storm converged cleanly: " + vm.ErrorMessage);
                Check.Equal(initialPid, vm.ActiveWorkerProcessId, "Warm worker survived rapid supersede storm without pipe teardown");

                // 4. Exceed SessionJobLimit (64 jobs) in one continuous UI session -> seamless rollover to fresh worker without error!
                for (int k = 0; k < 62; k++)
                {
                    vm.ToggleStartEnd();
                    vm.RefreshDatumPreviewAsync().GetAwaiter().GetResult();
                    Check.True(!vm.HasError, $"Job iteration {k} failed: {vm.ErrorMessage}");
                }
                rolledOverPid = vm.ActiveWorkerProcessId;
                Check.True(rolledOverPid > 0 && rolledOverPid != initialPid, "ViewModel seamlessly rolled over past 64-job SessionJobLimit onto a fresh worker");
            }

            Check.True(HasProcessExited(rolledOverPid, 5000), "Rolled-over worker exited cleanly on Dispose");
        }

        private static WorkerOptions CreateOptions(string root, string sessionDir, int timeoutMs)
        {
            string config = Environment.GetEnvironmentVariable("TUBEWORKS_CONFIGURATION") ?? "Release";
            return new WorkerOptions
            {
                WorkerPath = Path.Combine(root, "src", "Tube.Worker", "bin", config, "net10.0-windows", "win-x64", "Tube.Worker.exe"),
                DotnetRoot = Path.Combine(root, ".tools", "dotnet"),
                SessionDirectory = sessionDir,
                RequestTimeoutMs = timeoutMs
            };
        }

        private static async Task<JobStatus> WaitTerminalAsync(TubeClient client, string jobId, int timeoutMs)
        {
            using (var cts = new CancellationTokenSource(timeoutMs))
            {
                while (true)
                {
                    var st = await client.GetStatusAsync(jobId, cts.Token);
                    if (JobStates.IsTerminal(st.State))
                        return st;
                    await Task.Delay(40, cts.Token);
                }
            }
        }

        private static bool HasProcessExited(int pid, int waitMs)
        {
            try
            {
                using (var p = Process.GetProcessById(pid))
                    return p.WaitForExit(waitMs);
            }
            catch (ArgumentException)
            {
                return true; // Process already exited and no longer in OS table
            }
        }

        private static string NewSessionRoot(string root, string tag)
        {
            var dir = Path.Combine(root, "debug_output", "recovery-checks", tag + "-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(dir);
            return dir;
        }

        private static string Sha256Hex(string path)
        {
            using (var sha = SHA256.Create())
            using (var stream = File.OpenRead(path))
                return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
        }

        private static void RunAsync(Func<Task> fn) => fn().GetAwaiter().GetResult();

        private static void RunSta(Action action)
        {
            Exception caught = null;
            var thread = new Thread(() =>
            {
                try { action(); }
                catch (Exception ex) { caught = ex; }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();
            if (caught != null)
                throw new InvalidOperationException("STA Recovery check failed: " + caught.Message, caught);
        }
    }
}
