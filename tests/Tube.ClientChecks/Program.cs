using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Tube.Client;
using Tube.Contracts;
using Tube.Testing;
using Tube.Transport;

namespace Tube.ClientChecks
{
    internal static class Program
    {
        private static string root;
        private static int Main(string[] args)
        {
            var current = new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory);
            while (current != null && !File.Exists(Path.Combine(current.FullName, "docs", "environment-lock.json"))) current = current.Parent;
            if (current == null) return 2;
            root = current.FullName;
            var cases = new Dictionary<string, Action>
            {
                { "GateA.ClientWorkerHandshakeAndTwoSources", () => TwoSources().GetAwaiter().GetResult() },
                { "GateA.ClientBadHashHasDiagnostic", () => BadHash().GetAwaiter().GetResult() },
                { "GateA.ClientCooperativeCancellation", () => Cancel().GetAwaiter().GetResult() }
                ,{ "GateA.ClientConcurrentDispose", () => ConcurrentDispose().GetAwaiter().GetResult() }
                ,{ "Join.ClientCutDiagnostic", () => AssemblyDiagnostic().GetAwaiter().GetResult() }
                ,{ "Join.ClientFailureDoesNotPublish", () => AssemblyFailure().GetAwaiter().GetResult() }
                ,{ "Join.ClientDiagnosticCancellation", () => AssemblyCancel().GetAwaiter().GetResult() }
                ,{ "RoundTrip.ClientPreviewDatumAndUnbendExport", () => ClientPreviewAndExport().GetAwaiter().GetResult() }
                ,{ "RoundTrip.ClientInspectAssemblyBatchUnbendAndCancel", () => ClientAssemblyBatchAndCancel().GetAwaiter().GetResult() }
            };
            WpfPanelChecks.Add(cases, root);
            RecoveryClientChecks.Add(cases, root);
            return ConsoleRunner.Run(args, new[] { "GateA", "Join", "RoundTrip", "Wpf", "Recovery" }, cases);
        }
        private static WorkerOptions Options() => new WorkerOptions
        {
            WorkerPath = Path.Combine(root, "src", "Tube.Worker", "bin", Environment.GetEnvironmentVariable("TUBEWORKS_CONFIGURATION") ?? "Release", "net10.0-windows", "win-x64", "Tube.Worker.exe"),
            DotnetRoot = Path.Combine(root, ".tools", "dotnet"),
            SessionDirectory = Path.Combine(root, "debug_output", "client-checks", "kiểm tra-" + Guid.NewGuid().ToString("N")),
            RequestTimeoutMs = 15000
        };
        private static async Task TwoSources()
        {
            using (var client = await TubeClient.StartAsync(Options()))
            {
                Check.Equal("ImportInspectSmoke", client.Capabilities.Mode, "Worker mode");
                Check.True(!client.Capabilities.UnbendAvailable && !client.Capabilities.AccuracyVerified, "Honest capabilities");
                foreach (var source in new[] { "3dtube_ori.STEP", "3dtube_cut.STEP" })
                {
                    var request = Request(source);
                    var status = await client.SubmitAsync(request);
                    status = await Wait(client, status.JobId);
                    var result = await client.GetResultAsync(status.JobId);
                    Check.Equal(JobState.Unverified, result.State, "Smoke cannot certify unbending");
                    Check.True(result.InspectionCompleted && result.Inspection.DefaultValid && result.Inspection.SolidCount == 1, "Native inspection via isolated worker");
                    Check.Equal(source == "3dtube_ori.STEP", result.Inspection.ExactValid, "Known strict validity");
                    Check.Equal(request.InputSha256, result.InputSha256, "Source identity");
                    Check.True(string.IsNullOrEmpty(result.OutputStepPath), "No unverified STEP publication");
                    Check.True(File.Exists(result.ReportPath), "Persisted report");
                }
            }
        }
        private static async Task BadHash()
        {
            using (var client = await TubeClient.StartAsync(Options()))
            {
                var request = Request("3dtube_ori.STEP"); request.InputSha256 = new string('0', 64);
                var submitted = await client.SubmitAsync(request);
                var status = await Wait(client, submitted.JobId);
                Check.Equal(JobState.Failed, status.State, "Bad hash fails");
                Check.Equal("InputHashMismatch", status.Error.Code, "Stable mismatch reason");
            }
        }
        private static async Task Cancel()
        {
            using (var client = await TubeClient.StartAsync(Options()))
            {
                var submitted = await client.SubmitAsync(Request("3dtube_cut.STEP"));
                await client.CancelAsync(submitted.JobId);
                var status = await Wait(client, submitted.JobId);
                Check.Equal(JobState.Cancelled, status.State, "Cancellation before final result");
                var result = await client.GetResultAsync(submitted.JobId);
                Check.True(!result.InspectionCompleted && string.IsNullOrEmpty(result.OutputStepPath), "Cancelled result not published");
            }
        }
        private static async Task ConcurrentDispose()
        {
            var client = await TubeClient.StartAsync(Options());
            await Task.WhenAll(Task.Run(() => client.Dispose()), Task.Run(() => client.Dispose()));
        }
        private static async Task AssemblyDiagnostic()
        {
            using (var client = await TubeClient.StartAsync(Options()))
            {
                Check.True(client.Capabilities.AssemblyDiagnosticAvailable && !client.Capabilities.UnbendAvailable && !client.Capabilities.AccuracyVerified, "Diagnostic-only capability");
                var request = Request("3dtube_cut.STEP"); request.ProcessingMode = "AssembleDiagnostic"; request.StartEndId = "B"; request.AngularOffsetDegrees = 90;
                var submitted = await client.SubmitAsync(request); await Wait(client, submitted.JobId, 600000);
                var result = await client.GetResultAsync(submitted.JobId);
                Check.Equal(JobState.Unverified, result.State, "Joined geometry remains provisional: " + result.Error?.Message);
                Check.True(result.AssemblyCompleted && result.InspectionCompleted, "Opt-in full native assembly");
                Check.True(result.Inspection.ExactValid && result.Inspection.SolidCount == 1 && result.Inspection.FaceCount == 43, "Final cut solid facts");
                Check.Equal(request.InputSha256, result.InputSha256, "Cut-only source identity");
                Check.True(string.IsNullOrEmpty(result.OutputStepPath), "No straight STEP publication");
                Check.True(File.Exists(result.DiagnosticBrepPath) && File.Exists(result.AssemblyReportPath) && File.Exists(result.ArtifactManifestPath), "Contained diagnostic artifacts");
                Check.True(Path.GetFileName(Path.GetDirectoryName(result.DiagnosticBrepPath)) == submitted.JobId, "UUID-contained BREP");
                Check.Equal(Hash(result.DiagnosticBrepPath), result.DiagnosticBrepSha256, "BREP content identity");
                Check.Equal(Hash(result.AssemblyReportPath), result.AssemblyReportSha256, "Report content identity");
                var report = File.ReadAllText(result.AssemblyReportPath);
                Check.True(report.Contains("\"Joined\":true") && report.Contains("\"MaximumErrorUpperBoundMm\":null") && report.Contains(request.InputSha256), "Provisional source-bound report");
                var manifest = File.ReadAllText(result.ArtifactManifestPath);
                Check.True(manifest.Contains(result.DiagnosticBrepSha256) && manifest.Contains(result.AssemblyReportSha256), "Manifest hashes");
                var geometryPath = Path.Combine(Path.GetDirectoryName(result.ArtifactManifestPath), "geometry-verification.json");
                Check.True(File.Exists(geometryPath), "P11 bounded geometry report available in diagnostic job");
                var geometry = File.ReadAllText(geometryPath);
                Check.True(geometry.Contains("\"Status\":\"Unverified\"") && geometry.Contains("\"MaximumErrorUpperBoundMm\":null") && geometry.Contains("\"Clocking\"") && geometry.Contains("\"CutWalls\"") && geometry.Contains(request.InputSha256), "P11 complete mandatory-metric report retains source identity/unresolved bounds");
                Check.True(manifest.Contains("geometry-verification.json") && manifest.Contains(Hash(geometryPath)), "P11 report bound to manifest hash");
            }
        }
        private static async Task AssemblyFailure()
        {
            var unsupported = Request("3dtube_cut.STEP"); unsupported.ProcessingMode = "Unknown";
            try { unsupported.Validate(); throw new InvalidOperationException("Unknown processing mode accepted."); }
            catch (ProtocolException error) { Check.Equal("UnsupportedProcessingMode", error.Code, "Mode diagnostic"); }
            using (var client = await TubeClient.StartAsync(Options()))
            {
                var request = Request("3dtube_cut.STEP"); request.ProcessingMode = "AssembleDiagnostic"; request.InputSha256 = new string('0', 64);
                var submitted = await client.SubmitAsync(request); await Wait(client, submitted.JobId);
                var result = await client.GetResultAsync(submitted.JobId);
                Check.Equal(JobState.Failed, result.State, "Invalid diagnostic request fails"); Check.Equal("InputHashMismatch", result.Error.Code, "Failure identity");
                Check.True(!result.AssemblyCompleted && string.IsNullOrEmpty(result.OutputStepPath) && string.IsNullOrEmpty(result.DiagnosticBrepPath) && string.IsNullOrEmpty(result.ArtifactManifestPath), "No success artifacts on failure");
            }
        }
        private static async Task AssemblyCancel()
        {
            using (var client = await TubeClient.StartAsync(Options()))
            {
                var request = Request("3dtube_cut.STEP"); request.ProcessingMode = "AssembleDiagnostic";
                var submitted = await client.SubmitAsync(request);
                await client.CancelAsync(submitted.JobId);
                await Wait(client, submitted.JobId, 600000);
                var result = await client.GetResultAsync(submitted.JobId);
                Check.Equal(JobState.Cancelled, result.State, "Diagnostic cooperative cancellation");
                Check.True(!result.AssemblyCompleted && string.IsNullOrEmpty(result.OutputStepPath) && string.IsNullOrEmpty(result.DiagnosticBrepPath) && string.IsNullOrEmpty(result.ArtifactManifestPath), "Cancelled assembly has no published result or completion manifest");
            }
        }
        private static async Task ClientPreviewAndExport()
        {
            var options = Options();
            var outDir = Path.Combine(options.SessionDirectory, "published-step");
            using (var client = await TubeClient.StartAsync(options))
            {
                Check.True(client.Capabilities.PreviewDatumAvailable && client.Capabilities.UnbendExportAvailable && !client.Capabilities.AccuracyVerified, "Worker advertises preview and unbend-export honestly");

                var previewReq = Request("3dtube_cut.STEP");
                previewReq.OutputDirectory = outDir;
                previewReq.ProcessingMode = "PreviewDatum";
                previewReq.StartEndId = "B";
                previewReq.AngularOffsetDegrees = 90.0;
                var previewSub = await client.SubmitAsync(previewReq);
                await Wait(client, previewSub.JobId, 120000);
                var previewRes = await client.GetResultAsync(previewSub.JobId);
                Check.Equal(JobState.Unverified, previewRes.State, "PreviewDatum stays Unverified");
                Check.True(!previewRes.StepExportCompleted && string.IsNullOrEmpty(previewRes.OutputStepPath), "PreviewDatum publishes no STEP");
                Check.Equal("B", previewRes.Datum.StartEndId, "PreviewDatum StartEnd B");
                Check.Near(90.0, previewRes.Datum.AngularOffsetDegrees, 1e-9, "PreviewDatum offset 90 deg");
                Check.Equal(7, previewRes.CarrierSegments.Length, "PreviewDatum 7 carrier segments");
                var sourceMesh = PreviewArtifactLoader.LoadVerified(previewRes.SourcePreviewPath, options.SessionDirectory, previewSub.JobId, previewReq.InputSha256, previewRes.SourcePreviewSha256);
                Check.Equal("Source", sourceMesh.CoordinateSpace, "Loaded bent preview mesh via IPC");

                var exportReq = Request("3dtube_ori.STEP");
                exportReq.OutputDirectory = outDir;
                exportReq.ProcessingMode = "UnbendExport";
                exportReq.StartEndId = "A";
                exportReq.AngularOffsetDegrees = 30.0;
                var exportSub = await client.SubmitAsync(exportReq);
                await Wait(client, exportSub.JobId, 600000);
                var exportRes = await client.GetResultAsync(exportSub.JobId);
                Check.Equal(JobState.Unverified, exportRes.State, "UnbendExport keeps honest Unverified state");
                Check.True(exportRes.StepExportCompleted && File.Exists(exportRes.OutputStepPath), "UnbendExport published AP203 STEP");
                Check.Equal(exportRes.OutputStepSha256, Hash(exportRes.OutputStepPath), "Published STEP SHA-256 verified by client");
                Check.True(exportRes.ComposedErrorUpperBoundMm.HasValue && exportRes.ComposedErrorUpperBoundMm.Value <= 0.05, "Composed budget <= 0.05 mm");
                Check.Equal(5, exportRes.ErrorBudgetStages.Length, "5 budget stages returned to client");
                var straightMesh = PreviewArtifactLoader.LoadVerified(exportRes.StraightPreviewPath, options.SessionDirectory, exportSub.JobId, exportReq.InputSha256, exportRes.StraightPreviewSha256);
                Check.Equal("Straight", straightMesh.CoordinateSpace, "Loaded straight preview mesh via IPC");
            }
        }
        private static async Task ClientAssemblyBatchAndCancel()
        {
            var options = Options();
            options.MaxJobsPerSession = 512;
            options.RequestTimeoutMs = 60000;
            var batchOutDir = Path.Combine(options.SessionDirectory, "batch-out");
            var cancelOutDir = Path.Combine(options.SessionDirectory, "batch-cancel-out");
            var tubeOnlyPath = Path.Combine(root, "docs", "step_files", "tube_only.STEP");
            var tubeOnlySha = Hash(tubeOnlyPath);

            using (var client = await TubeClient.StartAsync(options))
            {
                Check.True(client.Capabilities.InspectAssemblyAvailable && client.Capabilities.BatchUnbendAvailable,
                    "Worker advertises InspectAssemblyAvailable and BatchUnbendAvailable");

                // 1. InspectAssembly on tube_only.STEP returns manifest, context preview, AND initial default tube preview in 1 job
                var inspectReq = new JobRequest
                {
                    InputPath = tubeOnlyPath,
                    InputSha256 = tubeOnlySha,
                    OutputDirectory = batchOutDir,
                    ProcessingMode = "InspectAssembly",
                    StartEndId = "A",
                    AngularOffsetDegrees = 0.0
                };
                var inspectSub = await client.SubmitAsync(inspectReq);
                await Wait(client, inspectSub.JobId, 120000);
                var inspectRes = await client.GetResultAsync(inspectSub.JobId);
                Check.Equal(JobState.Unverified, inspectRes.State, "InspectAssembly completes cleanly");
                Check.True(inspectRes.AssemblyManifest != null && inspectRes.AssemblyManifest.TotalSolidCount == 19, "Manifest reports 19 solids");
                Check.Equal(8, inspectRes.AssemblyManifest.BomGroupCount, "Manifest reports 8 true SE(3) BOM groups");
                Check.Equal(7, inspectRes.AssemblySolidIndex.GetValueOrDefault(-1), "DefaultSelectedSolidIndex is BOM-01 rep [7]");
                Check.True(!string.IsNullOrEmpty(inspectRes.AssemblyContextPreviewPath) && !string.IsNullOrEmpty(inspectRes.SourcePreviewPath),
                    "InspectAssembly emitted both AssemblyContext preview and active tube Source preview");
                var ctxMesh = PreviewArtifactLoader.LoadVerified(inspectRes.AssemblyContextPreviewPath, options.SessionDirectory, inspectSub.JobId, tubeOnlySha, inspectRes.AssemblyContextPreviewSha256);
                Check.Equal("AssemblyContext", ctxMesh.CoordinateSpace, "Verified AssemblyContext preview via IPC");

                // 2. BatchUnbendAssembly on 2 BOM representatives ([7] bent Qty=2 + [13] straight Qty=2) in 1 unified job
                var badOverrideReq = Request("3dtube_ori.STEP");
                badOverrideReq.ForceOverrideSolidIndices = new[] { -1 };
                try { badOverrideReq.Validate(); throw new InvalidOperationException("Negative ForceOverrideSolidIndices accepted."); }
                catch (ProtocolException pe) { Check.Equal("InvalidAssemblySolidIndex", pe.Code, "Negative ForceOverrideSolidIndices rejected"); }

                var batchReq = new JobRequest
                {
                    InputPath = tubeOnlyPath,
                    InputSha256 = tubeOnlySha,
                    OutputDirectory = batchOutDir,
                    ProcessingMode = "BatchUnbendAssembly",
                    BatchSolidIndices = new[] { 7, 13 },
                    ForceOverrideSolidIndices = new[] { 0 }, // [0] is SolidCore ID=0 and must NOT be promoted, while [7, 13] succeed cleanly
                    StartEndId = "A",
                    AngularOffsetDegrees = 0.0,
                    AuditClosedReferences = true
                };
                var batchSub = await client.SubmitAsync(batchReq);
                bool sawBatchMetadata = false;
                using (var timeout = new CancellationTokenSource(180000))
                {
                    while (true)
                    {
                        var st = await client.GetStatusAsync(batchSub.JobId, timeout.Token);
                        if (st.BatchTotalCount == 2)
                            sawBatchMetadata = true;
                        if (JobStates.IsTerminal(st.State))
                            break;
                        await Task.Delay(20, timeout.Token);
                    }
                }
                var batchRes = await client.GetResultAsync(batchSub.JobId);
                Check.Equal(JobState.Unverified, batchRes.State, "BatchUnbendAssembly completed cleanly");
                Check.True(sawBatchMetadata, "JobStatus reported BatchTotalCount == 2 during unified batch job");
                Check.True(batchRes.BatchResults != null && batchRes.BatchResults.Length == 2, "2 BatchUnbendItemResultDto items returned");
                foreach (var item in batchRes.BatchResults)
                {
                    Check.True(item.Succeeded, $"Batch item {item.CleanPartName} succeeded");
                    Check.True(File.Exists(item.OutputStepPath) && Path.GetFileName(item.OutputStepPath).Contains("_Qty2_straight_A_deg0"),
                        $"Batch STEP filename matches <CleanPartName>_Qty2_straight_A_deg0: {Path.GetFileName(item.OutputStepPath)}");
                    Check.Equal(item.OutputStepSha256, Hash(item.OutputStepPath), "Batch STEP SHA-256 verified");
                    Check.True(File.Exists(item.CalYbcJsonPath) && File.Exists(item.YbcCsvPath), "Companion .CalYBC.json and .csv created");
                    Check.True(item.ComposedErrorUpperBoundMm.HasValue && item.ComposedErrorUpperBoundMm.Value <= 0.05, "5-stage bound <= 0.05 mm");
                }
                Check.True(!string.IsNullOrEmpty(batchRes.BatchSummaryCsvPath) && File.Exists(batchRes.BatchSummaryCsvPath), "Assembly_CutList_BOM.csv created");
                var summaryCsv = File.ReadAllText(batchRes.BatchSummaryCsvPath);
                var firstSummaryCsvHash = Hash(batchRes.BatchSummaryCsvPath);
                Check.True(summaryCsv.StartsWith("BomGroupId,CleanPartName,Category,Quantity,", StringComparison.Ordinal) && summaryCsv.Contains("BOM-01"),
                    "Assembly_CutList_BOM.csv contains expected header and BOM rows");

                // 2B. Second BatchUnbendAssembly into the SAME batchOutDir allocates a unique Assembly_CutList_BOM_<jobId8>.csv without overwriting Run #1!
                var secondBatchReq = new JobRequest
                {
                    InputPath = tubeOnlyPath,
                    InputSha256 = tubeOnlySha,
                    OutputDirectory = batchOutDir,
                    ProcessingMode = "BatchUnbendAssembly",
                    BatchSolidIndices = new[] { 13 },
                    StartEndId = "A",
                    AngularOffsetDegrees = 0.0,
                    AuditClosedReferences = false
                };
                var secondBatchSub = await client.SubmitAsync(secondBatchReq);
                await Wait(client, secondBatchSub.JobId, 120000);
                var secondBatchRes = await client.GetResultAsync(secondBatchSub.JobId);
                Check.True(File.Exists(secondBatchRes.BatchSummaryCsvPath) && !string.Equals(secondBatchRes.BatchSummaryCsvPath, batchRes.BatchSummaryCsvPath, StringComparison.OrdinalIgnoreCase),
                    "Second BatchUnbendAssembly into same folder allocated non-overwriting Assembly_CutList_BOM_<id>.csv");
                Check.Equal(firstSummaryCsvHash, Hash(batchRes.BatchSummaryCsvPath), "Original Assembly_CutList_BOM.csv preserved bit-for-bit");

                // 3. Mid-batch cooperative cancellation cleans up all partial output files in cancelOutDir while preserving any pre-existing user CSV!
                Directory.CreateDirectory(cancelOutDir);
                var preExistingCsv = Path.Combine(cancelOutDir, "Assembly_CutList_BOM.csv");
                File.WriteAllText(preExistingCsv, "PRE_EXISTING_USER_CUTLIST\n", new UTF8Encoding(false));
                var cancelBatchReq = new JobRequest
                {
                    InputPath = tubeOnlyPath,
                    InputSha256 = tubeOnlySha,
                    OutputDirectory = cancelOutDir,
                    ProcessingMode = "BatchUnbendAssembly",
                    StartEndId = "A",
                    AngularOffsetDegrees = 15.0,
                    AuditClosedReferences = true
                };
                var cancelSub = await client.SubmitAsync(cancelBatchReq);
                await Task.Delay(80);
                await client.CancelAsync(cancelSub.JobId);
                var cancelFinal = await Wait(client, cancelSub.JobId, 120000);
                Check.Equal(JobState.Cancelled, cancelFinal.State, "BatchUnbendAssembly cancelled cooperatively");
                var survivingFiles = Directory.GetFiles(cancelOutDir);
                Check.Equal(1, survivingFiles.Length, "Cancelled BatchUnbendAssembly cleaned up all partial job files while preserving pre-existing file");
                Check.Equal("PRE_EXISTING_USER_CUTLIST\n", File.ReadAllText(preExistingCsv), "Pre-existing Assembly_CutList_BOM.csv untouched after cancel");

                // 4. P22: Solid-Core (ID = 0) outer-skin PreviewDatum, AssumedWallOverrides SE(3) BOM promotion, BatchUnbend StraightPreview cache artifacts, Reset, and 1-part ID=0 AP203 STEP!
                var prevSolid15Req = new JobRequest
                {
                    InputPath = tubeOnlyPath,
                    InputSha256 = tubeOnlySha,
                    OutputDirectory = batchOutDir,
                    ProcessingMode = "PreviewDatum",
                    AssemblySolidIndex = 15, // cang truoc (8 bends closed hoop, ID = 0)
                    StartEndId = "A",
                    AngularOffsetDegrees = 0.0
                };
                var prevSolid15Sub = await client.SubmitAsync(prevSolid15Req);
                await Wait(client, prevSolid15Sub.JobId, 60000);
                var prevSolid15Res = await client.GetResultAsync(prevSolid15Sub.JobId);
                Check.Equal(JobState.Unverified, prevSolid15Res.State, "PreviewDatum on unassigned ID=0 solid [15] succeeded");
                Check.Equal(9, prevSolid15Res.YbcRows.Length, "cang truoc [15] outer-skin YBC has 9 rows (8 bends + 1 terminal)");
                Check.True(Math.Abs(prevSolid15Res.Datum.InnerDiameterMm) <= 1e-9, "Unassigned ID=0 solid reports InnerDiameterMm == 0");
                Check.Equal(6, prevSolid15Res.AssemblyManifest.WarningCount, "Cold manifest keeps 6 WarningCount before wall assignment");

                var allSixOverrides = new[]
                {
                    new AssumedWallOverrideDto { SolidIndex = 0, WallThicknessMm = 2.0 },
                    new AssumedWallOverrideDto { SolidIndex = 1, WallThicknessMm = 2.0 },
                    new AssumedWallOverrideDto { SolidIndex = 2, WallThicknessMm = 2.0 },
                    new AssumedWallOverrideDto { SolidIndex = 3, WallThicknessMm = 2.0 },
                    new AssumedWallOverrideDto { SolidIndex = 15, WallThicknessMm = 2.0 },
                    new AssumedWallOverrideDto { SolidIndex = 16, WallThicknessMm = 2.0 }
                };
                var promoteReq = new JobRequest
                {
                    InputPath = tubeOnlyPath,
                    InputSha256 = tubeOnlySha,
                    OutputDirectory = batchOutDir,
                    ProcessingMode = "PreviewDatum",
                    AssemblySolidIndex = 15,
                    AssumedWallOverrides = allSixOverrides,
                    StartEndId = "A",
                    AngularOffsetDegrees = 0.0
                };
                var promoteSub = await client.SubmitAsync(promoteReq);
                await Wait(client, promoteSub.JobId, 60000);
                var promoteRes = await client.GetResultAsync(promoteSub.JobId);
                Check.Equal(19, promoteRes.AssemblyManifest.HollowTubeCount, "Promoting all 6 ID=0 solids yields 19/19 HollowTubeCount");
                Check.Equal(0, promoteRes.AssemblyManifest.WarningCount, "Promoting all 6 ID=0 solids leaves 0 WarningCount");
                Check.Equal(12, promoteRes.AssemblyManifest.BomGroupCount, "Twin ID=0 bars merged via SE(3) into 12 total BOM groups (8 hollow + 4 promoted)");
                Check.Equal(2, promoteRes.AssemblyManifest.Items[0].BomQuantity, "26.7 1660 twins merged into Qty == 2");
                Check.Equal(2, promoteRes.AssemblyManifest.Items[2].BomQuantity, "42.2 960 twins merged into Qty == 2");
                Check.True(!string.IsNullOrEmpty(promoteRes.AssemblyContextPreviewPath), "Worker emitted refreshed preview-assembly-context.json after AssumedWallOverrides promotion");
                Check.True(Math.Abs(promoteRes.Datum.InnerDiameterMm - 22.7) <= 1e-4, "Promoted [15] PreviewDatum reports InnerDiameterMm == 22.7 mm");

                var p22BatchOutDir = Path.Combine(options.SessionDirectory, "p22-batch-out");
                var p22BatchReq = new JobRequest
                {
                    InputPath = tubeOnlyPath,
                    InputSha256 = tubeOnlySha,
                    OutputDirectory = p22BatchOutDir,
                    ProcessingMode = "BatchUnbendAssembly",
                    BatchSolidIndices = new[] { 0, 15 },
                    AssumedWallOverrides = allSixOverrides,
                    StartEndId = "A",
                    AngularOffsetDegrees = 0.0
                };
                var p22BatchSub = await client.SubmitAsync(p22BatchReq);
                await Wait(client, p22BatchSub.JobId, 120000);
                var p22BatchRes = await client.GetResultAsync(p22BatchSub.JobId);
                Check.Equal(JobState.Unverified, p22BatchRes.State, "BatchUnbendAssembly on promoted ID=0 BOM items succeeded");
                Check.Equal(2, p22BatchRes.BatchResults.Length, "2 promoted ID=0 BOM items exported");
                foreach (var bi in p22BatchRes.BatchResults)
                {
                    Check.True(bi.Succeeded && bi.HasAssumedWall && bi.IsSolidCoreOrigin && Math.Abs((bi.AssumedWallThicknessMm ?? 0) - 2.0) <= 1e-6,
                        $"Batch item {bi.CleanPartName} succeeded with HasAssumedWall=true, t=2.0 mm");
                    Check.True(!string.IsNullOrEmpty(bi.StraightPreviewPath) && !string.IsNullOrEmpty(bi.StraightPreviewSha256),
                        $"Batch item {bi.CleanPartName} persisted StraightPreviewPath + SHA256");
                    var loadedStraight = PreviewArtifactLoader.LoadVerified(bi.StraightPreviewPath, options.SessionDirectory, p22BatchSub.JobId, tubeOnlySha, bi.StraightPreviewSha256);
                    Check.True(loadedStraight.CoordinateSpace == "Straight" && loadedStraight.TriangleIndices.Length > 0,
                        $"Verified cached +Z StraightPreview artifact for {bi.CleanPartName}");
                    Check.True(bi.YbcRows != null && bi.YbcRows.Length > 0 && bi.Datum != null,
                        $"Batch item {bi.CleanPartName} carries YbcRows & Datum for instant right-viewport cache");
                    Check.True(File.ReadAllText(bi.CalYbcJsonPath).Contains("\"sourceCoreMode\": \"SolidCoreAssumedWall\""),
                        $"{bi.CleanPartName} .CalYBC.json records SolidCoreAssumedWall provenance");
                }
                Check.True(File.ReadAllText(p22BatchRes.BatchSummaryCsvPath).Contains("[Assumed Wall t=2.000mm]"),
                    "Assembly_CutList_BOM.csv records [Assumed Wall t=2.000mm] note");

                // Reset AssumedWallOverrides -> restores 13 tubes, 6 warnings, 8 BOM groups and refreshes context mesh!
                var resetReq = new JobRequest
                {
                    InputPath = tubeOnlyPath,
                    InputSha256 = tubeOnlySha,
                    OutputDirectory = batchOutDir,
                    ProcessingMode = "PreviewDatum",
                    AssemblySolidIndex = 7,
                    AssumedWallOverrides = null,
                    StartEndId = "A",
                    AngularOffsetDegrees = 0.0
                };
                var resetSub = await client.SubmitAsync(resetReq);
                await Wait(client, resetSub.JobId, 60000);
                var resetRes = await client.GetResultAsync(resetSub.JobId);
                Check.Equal(13, resetRes.AssemblyManifest.HollowTubeCount, "Reset restored HollowTubeCount == 13");
                Check.Equal(6, resetRes.AssemblyManifest.WarningCount, "Reset restored WarningCount == 6");
                Check.Equal(8, resetRes.AssemblyManifest.BomGroupCount, "Reset restored BomGroupCount == 8");
                Check.True(!string.IsNullOrEmpty(resetRes.AssemblyContextPreviewPath), "Reset emitted refreshed preview-assembly-context.json");

                // Single-part classic AP203 ID=0 solid rod STEP: InspectAssembly -> UnbendExport (SinglePartAssumedWallMm = 2.0)
                string singleSolidAp203 =
                    "ISO-10303-21;\nHEADER;\nFILE_DESCRIPTION(('STEP AP203'),'1');\nFILE_NAME('solid_rod_26_7.step','2026-11-29',(''),(''),'','','');\n" +
                    "FILE_SCHEMA(('CONFIG_CONTROL_DESIGN'));\nENDSEC;\nDATA;\n" +
                    "#1=PRODUCT('SolidRod267','SolidRod267','',(#8));\n#2=PRODUCT_DEFINITION_FORMATION_WITH_SPECIFIED_SOURCE('1','',#1,.MADE.);\n" +
                    "#3=PRODUCT_DEFINITION('design','',#2,#4);\n#4=DESIGN_CONTEXT('detailed design',#5,'design');\n" +
                    "#5=APPLICATION_CONTEXT('configuration controlled 3d designs of mechanical parts and assemblies');\n" +
                    "#6=PRODUCT_DEFINITION_SHAPE('','',#3);\n#7=SHAPE_DEFINITION_REPRESENTATION(#6,#112);\n" +
                    "#8=MECHANICAL_CONTEXT('',#5,'mechanical');\n" +
                    "#10=( GEOMETRIC_REPRESENTATION_CONTEXT(3) GLOBAL_UNCERTAINTY_ASSIGNED_CONTEXT((#13)) GLOBAL_UNIT_ASSIGNED_CONTEXT((#11,#12,#14)) REPRESENTATION_CONTEXT('ctx','3D') );\n" +
                    "#11=( LENGTH_UNIT() NAMED_UNIT(*) SI_UNIT(.MILLI.,.METRE.) );\n#12=( NAMED_UNIT(*) PLANE_ANGLE_UNIT() SI_UNIT($,.RADIAN.) );\n" +
                    "#13=UNCERTAINTY_MEASURE_WITH_UNIT(LENGTH_MEASURE(1.E-06),#11,'','');\n#14=( NAMED_UNIT(*) SI_UNIT($,.STERADIAN.) SOLID_ANGLE_UNIT() );\n" +
                    "#20=CARTESIAN_POINT('',(0.,0.,0.));\n#21=CARTESIAN_POINT('',(0.,0.,180.));\n" +
                    "#22=DIRECTION('',(0.,0.,1.));\n#23=DIRECTION('',(1.,0.,0.));\n#24=VECTOR('',#22,1.);\n" +
                    "#25=AXIS2_PLACEMENT_3D('',#20,#22,#23);\n#26=AXIS2_PLACEMENT_3D('',#21,#22,#23);\n" +
                    "#30=CYLINDRICAL_SURFACE('',#25,13.35);\n#32=PLANE('',#25);\n#33=PLANE('',#26);\n" +
                    "#40=CARTESIAN_POINT('',(13.35,0.,0.));\n#41=CARTESIAN_POINT('',(13.35,0.,180.));\n" +
                    "#44=VERTEX_POINT('',#40);\n#45=VERTEX_POINT('',#41);\n" +
                    "#50=CIRCLE('',#25,13.35);\n#51=CIRCLE('',#26,13.35);\n#54=LINE('',#40,#24);\n" +
                    "#60=EDGE_CURVE('',#44,#44,#50,.T.);\n#61=EDGE_CURVE('',#45,#45,#51,.T.);\n#64=EDGE_CURVE('',#44,#45,#54,.T.);\n" +
                    "#70=ORIENTED_EDGE('',*,*,#60,.T.);\n#71=ORIENTED_EDGE('',*,*,#64,.T.);\n#72=ORIENTED_EDGE('',*,*,#61,.F.);\n#73=ORIENTED_EDGE('',*,*,#64,.F.);\n" +
                    "#74=EDGE_LOOP('',(#70,#71,#72,#73));\n#75=FACE_OUTER_BOUND('',#74,.T.);\n#76=ADVANCED_FACE('',(#75),#30,.T.);\n" +
                    "#90=ORIENTED_EDGE('',*,*,#60,.F.);\n#92=EDGE_LOOP('',(#90));\n#94=FACE_OUTER_BOUND('',#92,.T.);\n#96=ADVANCED_FACE('',(#94),#32,.F.);\n" +
                    "#100=ORIENTED_EDGE('',*,*,#61,.T.);\n#102=EDGE_LOOP('',(#100));\n#104=FACE_OUTER_BOUND('',#102,.T.);\n#106=ADVANCED_FACE('',(#104),#33,.T.);\n" +
                    "#110=CLOSED_SHELL('',(#76,#96,#106));\n#111=MANIFOLD_SOLID_BREP('SolidRod267',#110);\n" +
                    "#112=ADVANCED_BREP_SHAPE_REPRESENTATION('SolidRod267',(#25,#111),#10);\nENDSEC;\nEND-ISO-10303-21;\n";
                var singleSolidPath = Path.Combine(options.SessionDirectory, "solid_rod_26_7.step");
                File.WriteAllText(singleSolidPath, singleSolidAp203, new UTF8Encoding(false));
                var singleSolidSha = Hash(singleSolidPath);

                var singleInspectSub = await client.SubmitAsync(new JobRequest
                {
                    InputPath = singleSolidPath,
                    InputSha256 = singleSolidSha,
                    OutputDirectory = p22BatchOutDir,
                    ProcessingMode = "InspectAssembly"
                });
                await Wait(client, singleInspectSub.JobId, 30000);
                var singleInspectRes = await client.GetResultAsync(singleInspectSub.JobId);
                Check.Equal(JobState.Unverified, singleInspectRes.State, "1-part ID=0 AP203 InspectAssembly succeeded");
                Check.True(singleInspectRes.AssemblyManifest.Items[0].IsSolidCoreOrigin && singleInspectRes.AssemblyManifest.WarningCount == 1,
                    "1-part ID=0 AP203 flagged IsSolidCoreOrigin == true and WarningCount == 1");

                var singleUnbendSub = await client.SubmitAsync(new JobRequest
                {
                    InputPath = singleSolidPath,
                    InputSha256 = singleSolidSha,
                    OutputDirectory = p22BatchOutDir,
                    ProcessingMode = "UnbendExport",
                    SinglePartAssumedWallMm = 2.0
                });
                await Wait(client, singleUnbendSub.JobId, 30000);
                var singleUnbendRes = await client.GetResultAsync(singleUnbendSub.JobId);
                Check.True(singleUnbendRes.StepExportCompleted && File.Exists(singleUnbendRes.OutputStepPath),
                    "1-part ID=0 AP203 UnbendExport with SinglePartAssumedWallMm=2.0 exported hollow +Z STEP");
                Check.True(Math.Abs(singleUnbendRes.Datum.InnerDiameterMm - 22.7) <= 1e-4,
                    "1-part ID=0 AP203 UnbendExport produced InnerDiameterMm == 22.7 mm");
            }
        }
        private static string Hash(string path)
        { using (var hash = SHA256.Create()) using (var stream = File.OpenRead(path)) return BitConverter.ToString(hash.ComputeHash(stream)).Replace("-", "").ToLowerInvariant(); }
        private static JobRequest Request(string name)
        {
            var path = Path.Combine(root, "docs", name);
            using (var hash = SHA256.Create())
            using (var stream = File.OpenRead(path))
                return new JobRequest { InputPath = path, InputSha256 = BitConverter.ToString(hash.ComputeHash(stream)).Replace("-", "").ToLowerInvariant(), OutputDirectory = Path.Combine(root, "artifacts") };
        }
        private static async Task<JobStatus> Wait(TubeClient client, string id, int timeoutMs = 30000)
        {
            using (var timeout = new CancellationTokenSource(timeoutMs))
                while (true)
                {
                    var status = await client.GetStatusAsync(id, timeout.Token);
                    if (JobStates.IsTerminal(status.State)) return status;
                    await Task.Delay(50, timeout.Token);
                }
        }
    }
}
