using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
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
