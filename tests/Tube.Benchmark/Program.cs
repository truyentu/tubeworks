using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using Macad.Occt;
using Macad.Occt.Helper;
using Tube.Cad;
using Tube.Client;
using Tube.Contracts;
using Tube.Domain;
using Tube.Transport;
using Tube.Wpf;

namespace Tube.Benchmark
{
    internal sealed class StepMap : Dictionary<string, double>
    {
        public StepMap() : base(StringComparer.Ordinal) { }
    }

    internal sealed class BenchmarkSuiteResult
    {
        public string GeneratedAtUtc { get; set; }
        public string Label { get; set; }
        public Dictionary<string, double> WorkerAndIpcMs { get; set; } = new Dictionary<string, double>();
        public Dictionary<string, StepMap> PreviewSubstepsMs { get; set; } = new Dictionary<string, StepMap>();
        public Dictionary<string, StepMap> UnbendSubstepsMs { get; set; } = new Dictionary<string, StepMap>();
        public Dictionary<string, double> EndToEndWorkflowsMs { get; set; } = new Dictionary<string, double>();
    }

    internal static class Program
    {
        private static string Root;
        private static string WorkRoot;

        private static int Main(string[] args)
        {
            CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
            CultureInfo.CurrentUICulture = CultureInfo.InvariantCulture;

            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null && !File.Exists(Path.Combine(dir.FullName, "docs", "environment-lock.json")))
                dir = dir.Parent;
            if (dir == null)
            {
                Console.Error.WriteLine("Workspace root not found.");
                return 2;
            }

            Root = dir.FullName;
            WorkRoot = Path.Combine(Root, "debug_output", "benchmarks", "work-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(WorkRoot);

            string mode = GetArg(args, "--mode") ?? "full";
            string sample = GetArg(args, "--sample") ?? "ori";
            bool audit = string.Equals(GetArg(args, "--audit"), "true", StringComparison.OrdinalIgnoreCase);
            string label = GetArg(args, "--label") ?? "run";
            string outPath = GetArg(args, "--out");

            try
            {
                if (mode == "child-cold-preview")
                {
                    var map = ProfilePreviewSubsteps(ResolveSamplePath(sample), includeProductionCall: false);
                    File.WriteAllText(outPath, JsonSerializer.Serialize(map), new UTF8Encoding(false));
                    return 0;
                }
                if (mode == "child-cold-unbend")
                {
                    var map = ProfileUnbendSubsteps(ResolveSamplePath(sample), audit, includeProductionCall: false);
                    File.WriteAllText(outPath, JsonSerializer.Serialize(map), new UTF8Encoding(false));
                    return 0;
                }
                if (mode == "child-cold-validate-deps")
                {
                    var sw = Stopwatch.StartNew();
                    CadSession.ValidateDependencies(AppContext.BaseDirectory);
                    sw.Stop();
                    File.WriteAllText(outPath, sw.Elapsed.TotalMilliseconds.ToString("R", CultureInfo.InvariantCulture), new UTF8Encoding(false));
                    return 0;
                }

                var suite = RunFullSuite(label, skipColdChildren: mode == "warm-and-e2e");
                var json = JsonSerializer.Serialize(suite, new JsonSerializerOptions { WriteIndented = true });
                if (!string.IsNullOrWhiteSpace(outPath))
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outPath)));
                    File.WriteAllText(outPath, json, new UTF8Encoding(false));
                }
                PrintSummary(suite);
                return 0;
            }
            finally
            {
                // Retain WorkRoot diagnostic artifacts under debug_output/benchmarks/
            }
        }

        private static BenchmarkSuiteResult RunFullSuite(string label, bool skipColdChildren = false)
        {
            var res = new BenchmarkSuiteResult
            {
                GeneratedAtUtc = DateTime.UtcNow.ToString("o"),
                Label = label
            };

            string selfExe = Process.GetCurrentProcess().MainModule.FileName;

            if (!skipColdChildren)
            {
                // 1. Cold ValidateDependencies in isolated child process
                double coldDepsMs = double.Parse(RunChild(selfExe, "--mode child-cold-validate-deps").Trim(), CultureInfo.InvariantCulture);
                res.WorkerAndIpcMs["CadSession.ValidateDependencies (Cold)"] = Round3(coldDepsMs);

                // 3. Cold PreviewDatum sub-steps (isolated fresh processes)
                foreach (var s in new[] { "ori", "cut" })
                {
                    var map = JsonSerializer.Deserialize<StepMap>(RunChild(selfExe, $"--mode child-cold-preview --sample {s}"));
                    res.PreviewSubstepsMs[$"{s}_cold"] = map;
                }

                // 4. Cold UnbendExport sub-steps (isolated fresh processes, Fast & Audit)
                foreach (var s in new[] { "ori", "cut" })
                {
                    foreach (bool aud in new[] { false, true })
                    {
                        string tag = aud ? "audit" : "fast";
                        var map = JsonSerializer.Deserialize<StepMap>(RunChild(selfExe, $"--mode child-cold-unbend --sample {s} --audit {(aud ? "true" : "false")}"));
                        res.UnbendSubstepsMs[$"{s}_{tag}_cold"] = map;
                    }
                }
            }

            // Warm ValidateDependencies in current process (already validated once if CadSession ran, or run fresh)
            CadSession.ValidateDependencies(AppContext.BaseDirectory);
            var swWarmDeps = Stopwatch.StartNew();
            CadSession.ValidateDependencies(AppContext.BaseDirectory);
            swWarmDeps.Stop();
            res.WorkerAndIpcMs["CadSession.ValidateDependencies (Warm)"] = Round3(swWarmDeps.Elapsed.TotalMilliseconds);

            // 2. Worker startup & IPC RTT
            MeasureWorkerAndIpc(res.WorkerAndIpcMs);

            // 5. Warm PreviewDatum & UnbendExport sub-steps in current process
            foreach (var s in new[] { "ori", "cut" })
            {
                string path = ResolveSamplePath(s);
                var first = ProfilePreviewSubsteps(path, includeProductionCall: false); // warmup
                var second = ProfilePreviewSubsteps(path, includeProductionCall: true);
                if (second["Production_StepRoundTripVerifier_PreviewDatum"] < 3000.0)
                {
                    var r2 = ProfilePreviewSubsteps(path, includeProductionCall: true);
                    var r3 = ProfilePreviewSubsteps(path, includeProductionCall: true);
                    res.PreviewSubstepsMs[$"{s}_warm"] = MedianMap(new[] { second, r2, r3 });
                }
                else
                {
                    res.PreviewSubstepsMs[$"{s}_warm"] = second;
                }
            }

            foreach (var s in new[] { "ori", "cut" })
            {
                string path = ResolveSamplePath(s);
                foreach (bool aud in new[] { false, true })
                {
                    string tag = aud ? "audit" : "fast";
                    var run1 = ProfileUnbendSubsteps(path, aud, includeProductionCall: false);
                    double approxSum = run1.Values.Sum();
                    if (approxSum < 3000.0)
                    {
                        var r1 = ProfileUnbendSubsteps(path, aud, includeProductionCall: true);
                        var r2 = ProfileUnbendSubsteps(path, aud, includeProductionCall: true);
                        var r3 = ProfileUnbendSubsteps(path, aud, includeProductionCall: true);
                        res.UnbendSubstepsMs[$"{s}_{tag}_warm"] = MedianMap(new[] { r1, r2, r3 });
                    }
                    else
                    {
                        res.UnbendSubstepsMs[$"{s}_{tag}_warm"] = run1;
                    }
                }
            }

            // 6. Real End-to-End WPF TubePanel + TubePanelViewModel + Tube.Worker.exe Named-Pipe Workflows!
            MeasureEndToEndWpfWorkflows(res.EndToEndWorkflowsMs);

            return res;
        }

        private static void MeasureWorkerAndIpc(Dictionary<string, double> target)
        {
            string sessionDir1 = Path.Combine(WorkRoot, "ipc-cold");
            var opts1 = CreateWorkerOptions(sessionDir1);

            var swCold = Stopwatch.StartNew();
            using (var client = TubeClient.StartAsync(opts1).GetAwaiter().GetResult())
            {
                swCold.Stop();
                target["TubeClient.StartAsync (Cold Spawn + Handshake)"] = Round3(swCold.Elapsed.TotalMilliseconds);

                // Submit a tiny Inspect job to measure GetStatus pipe RTT
                string oriPath = ResolveSamplePath("ori");
                string oriSha = Sha256Hex(oriPath);
                var sub = client.SubmitAsync(new JobRequest
                {
                    InputPath = oriPath,
                    InputSha256 = oriSha,
                    OutputDirectory = Path.Combine(WorkRoot, "ipc-out"),
                    ProcessingMode = "Inspect"
                }).GetAwaiter().GetResult();

                // Wait terminal
                while (!JobStates.IsTerminal(client.GetStatusAsync(sub.JobId).GetAwaiter().GetResult().State))
                    Thread.Sleep(5);

                // Measure 20 warm GetStatus pipe round-trips
                var swRtt = Stopwatch.StartNew();
                const int n = 20;
                for (int i = 0; i < n; i++)
                    client.GetStatusAsync(sub.JobId).GetAwaiter().GetResult();
                swRtt.Stop();
                target["NamedPipe GetStatus RTT (Warm avg)"] = Round3(swRtt.Elapsed.TotalMilliseconds / n);
            }

            string sessionDir2 = Path.Combine(WorkRoot, "ipc-warm");
            var opts2 = CreateWorkerOptions(sessionDir2);
            var swWarm = Stopwatch.StartNew();
            using (var client2 = TubeClient.StartAsync(opts2).GetAwaiter().GetResult())
            {
                swWarm.Stop();
                target["TubeClient.StartAsync (OS File-Cache Warm)"] = Round3(swWarm.Elapsed.TotalMilliseconds);
            }
        }

        private static StepMap ProfilePreviewSubsteps(string inputPath, bool includeProductionCall = true)
        {
            var map = new StepMap();
            string sha = Sha256Hex(inputPath);
            string jobId = Guid.NewGuid().ToString("N");
            PreviewArtifact artifact = null;
            string serializedJson = null;

            var swTotal = Stopwatch.StartNew();
            using (var session = new CadSession())
            {
                session.Run(() =>
                {
                    var sw = Stopwatch.StartNew();
                    var text = File.ReadAllText(inputPath);
                    var doc = StepDocument.Parse(text);
                    doc.CheckInputProfile();
                    map["1_StepDocument_Parse_CheckProfile"] = Round3(sw.Elapsed.TotalMilliseconds);

                    sw.Restart();
                    NativeProfile.Configure();
                    TopoDS_Shape rawShape;
                    using (var reader = new StepReader())
                    {
                        if (!reader.ReadFromFile(inputPath))
                            throw new InvalidOperationException("StepReader failed");
                        rawShape = reader.GetRootShape();
                    }
                    map["2_StepReader_ReadFromFile"] = Round3(sw.Elapsed.TotalMilliseconds);

                    TopoDS_Shape procShape = rawShape;
                    try
                    {
                        sw.Restart();
                        var rawFacts = SolidInspector.Inspect(rawShape);
                        map["3_SolidInspector_Raw"] = Round3(sw.Elapsed.TotalMilliseconds);

                        sw.Restart();
                        var procFacts = rawFacts;
                        if (!rawFacts.ExactValid)
                        {
                            using (var norm = PcurveNormalizer.Normalize(rawShape, auditClosedReferences: false))
                            {
                                procShape = norm.DetachShape();
                                rawShape.Dispose();
                                rawShape = null;
                                procFacts = norm.Report.NormalizedFacts;
                            }
                        }
                        map["4_PcurveNormalizer_Fast"] = Round3(sw.Elapsed.TotalMilliseconds);

                        using (var imported = new ImportedStep
                        {
                            SourcePath = inputPath,
                            Profile = doc,
                            Shape = procShape,
                            Facts = procFacts,
                            SourceFacts = rawFacts,
                            Limitations = Array.Empty<string>()
                        })
                        {
                            procShape = null; // owned by imported now

                            sw.Restart();
                            var policy = StepRoundTripVerifier.ResolvePolicy(imported, CancellationToken.None);
                            map["5_ResolvePolicy"] = Round3(sw.Elapsed.TotalMilliseconds);

                            sw.Restart();
                            var chain = CarrierRecognizer.Recognize(imported.Shape, policy);
                            map["6a_CarrierRecognizer_Standalone"] = Round3(sw.Elapsed.TotalMilliseconds);

                            sw.Restart();
                            var scope = ScopeValidator.Validate(imported.Shape, policy);
                            map["6b_ScopeValidator_Standalone"] = Round3(sw.Elapsed.TotalMilliseconds);

                            sw.Restart();
                            var datum = DatumResolver.Resolve(imported.Shape, policy, sha, "A", 0.0);
                            map["6_DatumResolver_Resolve_Total"] = Round3(sw.Elapsed.TotalMilliseconds);

                            sw.Restart();
                            var ybc = YbcAnalyzer.BuildRowDtos(datum, policy);
                            map["7_YbcAnalyzer_BuildRowDtos"] = Round3(sw.Elapsed.TotalMilliseconds);

                            sw.Restart();
                            artifact = PreviewMesher.BuildSourcePreview(imported.Shape, jobId, sha, datum);
                            map["8_PreviewMesher_BuildSourcePreview"] = Round3(sw.Elapsed.TotalMilliseconds);
                        }
                    }
                    finally
                    {
                        procShape?.Dispose();
                        rawShape?.Dispose();
                    }
                });
            }

            // Measure artifact JSON serialize + verified load + STA WPF MeshPresenter.Present
            var swUi = Stopwatch.StartNew();
            string jobDir = Path.Combine(WorkRoot, jobId);
            Directory.CreateDirectory(jobDir);
            string prvPath = Path.Combine(jobDir, "preview-source.json");
            serializedJson = PreviewArtifactLoader.Serialize(artifact);
            File.WriteAllText(prvPath, serializedJson, new UTF8Encoding(false));
            string fileSha = Sha256Hex(prvPath);
            var loaded = PreviewArtifactLoader.LoadVerified(prvPath, WorkRoot, jobId, sha, fileSha);
            RunSta(() =>
            {
                var presenter = new MeshPresenter();
                presenter.Present(loaded, showWireframeOverlay: false);
            });
            swUi.Stop();
            map["9_ArtifactIo_And_Wpf3DPresent"] = Round3(swUi.Elapsed.TotalMilliseconds);

            swTotal.Stop();
            map["Total_Substep_Instrumented"] = Round3(swTotal.Elapsed.TotalMilliseconds);

            // Also measure actual production StepRoundTripVerifier.PreviewDatum call!
            if (includeProductionCall)
            {
                using (var session = new CadSession())
                {
                    var swProd = Stopwatch.StartNew();
                    session.Run(() =>
                    {
                        StepRoundTripVerifier.PreviewDatum(inputPath, sha, Guid.NewGuid().ToString("N"), "A", 0.0);
                    });
                    swProd.Stop();
                    map["Production_StepRoundTripVerifier_PreviewDatum"] = Round3(swProd.Elapsed.TotalMilliseconds);
                }
            }

            return map;
        }

        private static StepMap ProfileUnbendSubsteps(string inputPath, bool auditClosedReferences, bool includeProductionCall = true)
        {
            var map = new StepMap();
            string sha = Sha256Hex(inputPath);
            string jobId = Guid.NewGuid().ToString("N");
            string outDir = Path.Combine(WorkRoot, "unbend-" + jobId.Substring(0, 8));
            Directory.CreateDirectory(outDir);

            PreviewArtifact straightArtifact = null;
            PreviewArtifact sourceArtifact = null;

            using (var session = new CadSession())
            {
                session.Run(() =>
                {
                    var sw = Stopwatch.StartNew();
                    using (var imported = StepGateway.ImportForProcessing(inputPath, auditClosedReferences: auditClosedReferences))
                    {
                        map["1_ImportForProcessing"] = Round3(sw.Elapsed.TotalMilliseconds);

                        sw.Restart();
                        var policy = StepRoundTripVerifier.ResolvePolicy(imported, CancellationToken.None);
                        map["2_ResolvePolicy"] = Round3(sw.Elapsed.TotalMilliseconds);

                        sw.Restart();
                        using (var pieces = TubeUnbender.Unbend(imported.Shape, policy, sha, "A", 0.0))
                        {
                            map["3_TubeUnbender_Unbend"] = Round3(sw.Elapsed.TotalMilliseconds);

                            sw.Restart();
                            using (var joined = SolidAssembler.Join(pieces))
                            {
                                map["4_SolidAssembler_Join"] = Round3(sw.Elapsed.TotalMilliseconds);

                                sw.Restart();
                                var geometry = GeometryVerifier.Verify(joined, imported.ReferenceVerification);
                                map["5_GeometryVerifier_Verify"] = Round3(sw.Elapsed.TotalMilliseconds);

                                sw.Restart();
                                using (var repaired = RepairedSolidBuilder.Build(joined, Math.Min(0.005, policy.MaxWorkingLinearMm)))
                                {
                                    map["6_RepairedSolidBuilder_Build"] = Round3(sw.Elapsed.TotalMilliseconds);

                                    string exportPath = Path.Combine(outDir, "stage.step");
                                    sw.Restart();
                                    var exportedProfile = StepGateway.ExportVerified(repaired.Shape, repaired.VerificationFacts, exportPath);
                                    map["7_StepGateway_Export"] = Round3(sw.Elapsed.TotalMilliseconds);

                                    sw.Restart();
                                    double translatorBound;
                                    using (var reimported = StepGateway.ReimportVerifiedExport(exportPath, exportedProfile, CancellationToken.None))
                                    {
                                        translatorBound = StepRoundTripVerifier.MeasureRoundTripBoundMm(repaired.Shape, reimported.Shape, reimported.Facts, exportedExactValid: repaired.VerificationFacts.ExactValid);
                                    }
                                    map["8_Reimport_And_DirectionalBounds"] = Round3(sw.Elapsed.TotalMilliseconds);

                                    sw.Restart();
                                    var ledger = ErrorBudgetLedger.Verify(
                                        joined,
                                        imported.ReferenceVerification,
                                        translatorBound,
                                        imported.SourceFacts,
                                        repaired.FaceReports).ToList();
                                    map["9_ErrorBudgetLedger_Verify"] = Round3(sw.Elapsed.TotalMilliseconds);

                                    sw.Restart();
                                    sourceArtifact = PreviewMesher.BuildSourcePreview(imported.Shape, jobId, sha, pieces.Datum);
                                    map["10a_PreviewMesher_BuildSourcePreview"] = Round3(sw.Elapsed.TotalMilliseconds);

                                    sw.Restart();
                                    straightArtifact = PreviewMesher.BuildStraightPreview(repaired.Shape, jobId, sha, pieces.Datum);
                                    map["10b_PreviewMesher_BuildStraightPreview"] = Round3(sw.Elapsed.TotalMilliseconds);
                                }
                            }
                        }
                    }
                });
            }

            var swWpf = Stopwatch.StartNew();
            RunSta(() =>
            {
                var p1 = new MeshPresenter();
                var p2 = new MeshPresenter();
                p1.Present(sourceArtifact);
                p2.Present(straightArtifact);
            });
            swWpf.Stop();
            map["11_Wpf_DualPresent"] = Round3(swWpf.Elapsed.TotalMilliseconds);

            // Also run actual production StepRoundTripVerifier.Execute
            if (includeProductionCall)
            {
                string prodOut = Path.Combine(WorkRoot, "prod-unbend-" + Guid.NewGuid().ToString("N").Substring(0, 8));
                Directory.CreateDirectory(prodOut);
                using (var session = new CadSession())
                {
                    var swProd = Stopwatch.StartNew();
                    session.Run(() =>
                    {
                        StepRoundTripVerifier.Execute(inputPath, sha, prodOut, Guid.NewGuid().ToString("N"), "A", 0.0, auditClosedReferences);
                    });
                    swProd.Stop();
                    map["Production_StepRoundTripVerifier_Execute"] = Round3(swProd.Elapsed.TotalMilliseconds);
                }
            }

            return map;
        }

        private static void MeasureEndToEndWpfWorkflows(Dictionary<string, double> target)
        {
            foreach (var sample in new[] { "ori", "cut" })
            {
                string stepPath = ResolveSamplePath(sample);

                // Workflow 1: Completely Cold ViewModel + Panel (NO Pre-Warm) -> Open
                RunSta(() =>
                {
                    string rootDir = Path.Combine(WorkRoot, $"e2e-cold-{sample}");
                    var options = CreateWorkerOptions(Path.Combine(rootDir, "sessions"));
                    var factory = new TubeClientSessionFactory(options);
                    using (var vm = new TubePanelViewModel(factory, Path.Combine(rootDir, "out")))
                    {
                        var panel = new TubePanel();
                        panel.AttachViewModel(vm);

                        var sw = Stopwatch.StartNew();
                        vm.SelectInputAsync(stepPath, autoPreview: true).GetAwaiter().GetResult();
                        sw.Stop();
                        if (vm.HasError || vm.SourcePreview == null || vm.YbcRows.Count == 0)
                            throw new InvalidOperationException($"{sample} Cold Open failed: {vm.ErrorMessage}");
                        target[$"{sample}: 1a_Open_ColdNoPrewarm_Ms"] = Round3(sw.Elapsed.TotalMilliseconds);
                    }
                });

                // Workflow 2: Pre-warmed Window/Panel (Production UI flow when MainWindow is already open)
                // -> Open -> Swap A<->B + Refresh -> Change Offset 45° + Refresh -> Unbend (Fast) -> Unbend (Full Audit)
                RunSta(() =>
                {
                    string rootDir = Path.Combine(WorkRoot, $"e2e-warm-{sample}");
                    var options = CreateWorkerOptions(Path.Combine(rootDir, "sessions"));
                    var factory = new TubeClientSessionFactory(options);
                    using (var vm = new TubePanelViewModel(factory, Path.Combine(rootDir, "out")))
                    {
                        var panel = new TubePanel();
                        panel.AttachViewModel(vm);

                        // Invoke WarmUpAsync if implemented; otherwise measure baseline (no pre-warm existed in baseline)
                        var warmMethod = typeof(TubePanelViewModel).GetMethod("WarmUpAsync", BindingFlags.Public | BindingFlags.Instance);
                        if (warmMethod != null)
                        {
                            var swWarmup = Stopwatch.StartNew();
                            var warmTask = (Task)warmMethod.Invoke(vm, new object[] { CancellationToken.None });
                            warmTask.GetAwaiter().GetResult();
                            swWarmup.Stop();
                            target[$"{sample}: 0_BackgroundPrewarmCost_Ms"] = Round3(swWarmup.Elapsed.TotalMilliseconds);
                        }

                        var swOpen = Stopwatch.StartNew();
                        vm.SelectInputAsync(stepPath, autoPreview: true).GetAwaiter().GetResult();
                        swOpen.Stop();
                        if (vm.HasError || vm.SourcePreview == null || vm.YbcRows.Count == 0)
                            throw new InvalidOperationException($"{sample} Warm Open failed: {vm.ErrorMessage}");
                        target[$"{sample}: 1b_Open_FromReadyWindow_Ms"] = Round3(swOpen.Elapsed.TotalMilliseconds);

                        // Swap A <-> B + Refresh Preview
                        var swSwap = Stopwatch.StartNew();
                        vm.ToggleStartEnd();
                        vm.RefreshDatumPreviewAsync().GetAwaiter().GetResult();
                        swSwap.Stop();
                        if (vm.HasError || vm.SourcePreview == null || vm.YbcRows.Count == 0)
                            throw new InvalidOperationException($"{sample} Swap Refresh failed: {vm.ErrorMessage}");
                        target[$"{sample}: 2_SwapEnd_RefreshPreview_Ms"] = Round3(swSwap.Elapsed.TotalMilliseconds);

                        // Change Clocking Offset to 45 deg + Refresh Preview
                        var swOffset = Stopwatch.StartNew();
                        vm.AngularOffsetDegrees = 45.0;
                        vm.RefreshDatumPreviewAsync().GetAwaiter().GetResult();
                        swOffset.Stop();
                        if (vm.HasError || vm.SourcePreview == null || vm.YbcRows.Count == 0)
                            throw new InvalidOperationException($"{sample} Offset Refresh failed: {vm.ErrorMessage}");
                        target[$"{sample}: 3_ChangeOffset_RefreshPreview_Ms"] = Round3(swOffset.Elapsed.TotalMilliseconds);

                        // Unbend right after Preview (aligned StartEnd=B, Offset=45 deg, Fast Mode)
                        vm.AuditClosedReferences = false;
                        var swUnbendFast = Stopwatch.StartNew();
                        vm.RunUnbendAsync().GetAwaiter().GetResult();
                        swUnbendFast.Stop();
                        if (vm.HasError || !vm.CanExportStep || vm.StraightPreview == null)
                            throw new InvalidOperationException($"{sample} Fast Unbend failed: {vm.ErrorMessage}");
                        target[$"{sample}: 4_Unbend_FastMode_AfterPreview_Ms"] = Round3(swUnbendFast.Elapsed.TotalMilliseconds);

                        // Unbend in Full Audit Mode (P11H AuditClosedReferences = true)
                        vm.AuditClosedReferences = true;
                        var swUnbendAudit = Stopwatch.StartNew();
                        vm.RunUnbendAsync().GetAwaiter().GetResult();
                        swUnbendAudit.Stop();
                        if (vm.HasError || !vm.CanExportStep || vm.StraightPreview == null)
                            throw new InvalidOperationException($"{sample} Full Audit Unbend failed: {vm.ErrorMessage}");
                        if (sample == "cut")
                        {
                            double? bound = vm.LatestPackage?.ComposedErrorUpperBoundMm;
                            if (!bound.HasValue || bound.Value > 0.05)
                                throw new InvalidOperationException($"Expected ComposedErrorUpperBoundMm <= 0.05 mm on cut Full Audit, got {bound}");
                            target["cut: 5b_AuditedComposedBound_Mm"] = Math.Round(bound.Value, 6, MidpointRounding.AwayFromZero);
                        }
                        target[$"{sample}: 5_Unbend_FullAuditMode_Ms"] = Round3(swUnbendAudit.Elapsed.TotalMilliseconds);
                    }
                });
            }
        }

        private static WorkerOptions CreateWorkerOptions(string sessionDir)
        {
            string config = "Release";
            return new WorkerOptions
            {
                WorkerPath = Path.Combine(Root, "src", "Tube.Worker", "bin", config, "net10.0-windows", "win-x64", "Tube.Worker.exe"),
                DotnetRoot = Path.Combine(Root, ".tools", "dotnet"),
                SessionDirectory = sessionDir,
                RequestTimeoutMs = 120000
            };
        }

        private static string ResolveSamplePath(string key) =>
            key == "cut"
                ? Path.Combine(Root, "docs", "3dtube_cut.STEP")
                : Path.Combine(Root, "docs", "3dtube_ori.STEP");

        private static string RunChild(string exe, string arguments)
        {
            string childOut = Path.Combine(WorkRoot, "child-" + Guid.NewGuid().ToString("N") + ".txt");
            var psi = new ProcessStartInfo(exe, arguments + " --out \"" + childOut + "\"")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                WorkingDirectory = Path.GetDirectoryName(exe),
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            string dotnetRoot = Path.Combine(Root, ".tools", "dotnet");
            psi.EnvironmentVariables["DOTNET_ROOT"] = dotnetRoot;
            psi.EnvironmentVariables["DOTNET_ROOT_X64"] = dotnetRoot;

            using (var proc = Process.Start(psi))
            {
                string stdout = proc.StandardOutput.ReadToEnd();
                string stderr = proc.StandardError.ReadToEnd();
                proc.WaitForExit();
                if (proc.ExitCode != 0)
                    throw new InvalidOperationException($"Child benchmark failed ({arguments}): {stderr}\n{stdout}");
                return File.ReadAllText(childOut, Encoding.UTF8);
            }
        }

        private static StepMap MedianMap(StepMap[] maps)
        {
            var result = new StepMap();
            foreach (var key in maps[0].Keys)
            {
                var vals = maps.Select(m => m[key]).OrderBy(v => v).ToArray();
                result[key] = vals[vals.Length / 2];
            }
            return result;
        }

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
                throw new InvalidOperationException("STA benchmark error: " + caught.Message, caught);
        }

        private static string Sha256Hex(string path)
        {
            using (var s = File.OpenRead(path))
                return Convert.ToHexString(SHA256.HashData(s)).ToLowerInvariant();
        }

        private static double Round3(double v) => Math.Round(v, 3, MidpointRounding.AwayFromZero);

        private static string GetArg(string[] args, string name)
        {
            for (int i = 0; i + 1 < args.Length; i++)
                if (string.Equals(args[i], name, StringComparison.Ordinal))
                    return args[i + 1];
            return null;
        }

        private static void PrintSummary(BenchmarkSuiteResult r)
        {
            Console.WriteLine($"=== BENCHMARK [{r.Label}] ({r.GeneratedAtUtc}) ===");
            Console.WriteLine("\n[Worker & IPC]");
            foreach (var kv in r.WorkerAndIpcMs)
                Console.WriteLine($"  {kv.Key,-48} : {kv.Value,10:F3} ms");

            Console.WriteLine("\n[End-to-End WPF + Worker Workflows]");
            foreach (var kv in r.EndToEndWorkflowsMs)
                Console.WriteLine($"  {kv.Key,-48} : {kv.Value,10:F3} ms");

            foreach (var sec in r.PreviewSubstepsMs)
            {
                Console.WriteLine($"\n[PreviewDatum Substeps: {sec.Key}]");
                foreach (var kv in sec.Value)
                    Console.WriteLine($"  {kv.Key,-48} : {kv.Value,10:F3} ms");
            }

            foreach (var sec in r.UnbendSubstepsMs)
            {
                Console.WriteLine($"\n[UnbendExport Substeps: {sec.Key}]");
                foreach (var kv in sec.Value)
                    Console.WriteLine($"  {kv.Key,-48} : {kv.Value,10:F3} ms");
            }
        }
    }
}
