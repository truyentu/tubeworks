using System;
using System.Collections.Concurrent;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Tube.Cad;
using Tube.Contracts;
using Tube.Transport;
using Tube.Domain;

namespace Tube.Worker
{
    internal sealed class JobCoordinator : IDisposable
    {
        private readonly string directory;
        private readonly ConcurrentDictionary<string, Job> jobs = new ConcurrentDictionary<string, Job>();
        private readonly CadInputSessionCache sessionCache = new CadInputSessionCache();
        private readonly object sync = new object();
        private Job active;
        internal JobCoordinator(string directory) { this.directory = Path.GetFullPath(directory); Directory.CreateDirectory(this.directory); }

        internal JobStatus Submit(string id, JobRequest request)
        {
            request.Validate();
            if (!Guid.TryParseExact(id, "N", out _) || request.InputPath.StartsWith("\\\\", StringComparison.Ordinal)) throw new ProtocolException("InvalidJobRequest", "Expected a UUID-N job ID and local input path.");
            Task cancellingExecution = null;
            lock (sync)
            {
                if (active != null && !JobStates.IsTerminal(GetStatus(active.Id).State))
                {
                    bool isCancelling;
                    lock (active.Sync) isCancelling = active.Cancellation.IsCancellationRequested;
                    if (!isCancelling) throw new ProtocolException("WorkerBusy", "This worker already owns an active CAD job.");
                    cancellingExecution = active.Execution;
                }
            }
            if (cancellingExecution != null)
            {
                try { cancellingExecution.Wait(12000); } catch (AggregateException) { }
            }
            lock (sync)
            {
                if (active != null && !JobStates.IsTerminal(GetStatus(active.Id).State)) throw new ProtocolException("WorkerBusy", "This worker already owns an active CAD job.");
                if (jobs.Count >= 64) throw new ProtocolException("SessionJobLimit", "Restart the worker session after64 jobs.");
                var job = new Job { Id = id, Request = request };
                if (!jobs.TryAdd(id, job)) throw new ProtocolException("DuplicateJobId", "A job ID cannot be reused.");
                active = job;
                job.Execution = Task.Run(() => Execute(job));
                return Snapshot(job);
            }
        }
        internal JobStatus GetStatus(string id) => Snapshot(Find(id));
        internal JobStatus Cancel(string id)
        {
            var job = Find(id);
            lock (job.Sync) { if (!JobStates.IsTerminal(job.State)) job.Cancellation.Cancel(); return Snapshot(job); }
        }
        internal JobResult GetResult(string id)
        {
            var job = Find(id);
            lock (job.Sync) { if (!JobStates.IsTerminal(job.State)) throw new ProtocolException("JobNotReady", "Job has not reached a terminal state."); return job.Result; }
        }
        private void Execute(Job job)
        {
            JobResult result;
            try
            {
                SetState(job, JobState.Importing);
                VerifyHash(job);
                using (var session = new CadSession()) result = session.Run(() =>
                {
                    job.Cancellation.Token.ThrowIfCancellationRequested();
                    if (job.Request.ProcessingMode == "AssembleDiagnostic") return Assemble(job);
                    if (job.Request.ProcessingMode == "PreviewDatum") return PreviewDatum(job);
                    if (job.Request.ProcessingMode == "UnbendExport") return UnbendExport(job);
                    using (var imported = StepGateway.Import(job.Request.InputPath))
                    {
                        job.Cancellation.Token.ThrowIfCancellationRequested();
                        VerifyHash(job);
                        SetState(job, JobState.Validating);
                        var facts = imported.Facts;
                        return new JobResult
                        {
                            JobId = job.Id,
                            InputSha256 = job.Request.InputSha256,
                            State = JobState.Unverified,
                            InspectionCompleted = true,
                            Schema = imported.Profile.Schema,
                            SourceLengthUnitToMm = imported.Profile.LengthUnitToMm,
                            Inspection = ToInspection(facts),
                            Limitations = imported.Limitations.Concat(new[] { "ImportInspectSmokeOnly_UnbendNotImplemented" }).ToArray()
                        };
                    }
                });
            }
            catch (OperationCanceledException) { result = Cancelled(job); }
            catch (Exception error)
            {
                var code = error is CadException cad ? cad.Code : error is ProtocolException protocol ? protocol.Code : "JobFailure";
                result = new JobResult { JobId = job.Id, InputSha256 = job.Request.InputSha256, State = code.StartsWith("Unsupported", StringComparison.Ordinal) ? JobState.Unsupported : JobState.Failed, Error = new JobError { Code = code, Message = error.Message, JobId = job.Id } };
                Console.Error.WriteLine(JsonCodec.Serialize(result.Error));
            }
            lock (job.Sync)
            {
                if (job.Cancellation.IsCancellationRequested)
                {
                    if (!string.IsNullOrEmpty(result?.OutputStepPath) && File.Exists(result.OutputStepPath))
                    {
                        try { File.Delete(result.OutputStepPath); } catch { }
                    }
                    result = Cancelled(job);
                }
                try
                {
                    bool hasManifest = job.Artifacts != null && (result.AssemblyCompleted || result.StepExportCompleted || !string.IsNullOrEmpty(result.SourcePreviewPath));
                    if (hasManifest)
                    {
                        VerifyHash(job);
                        result.ArtifactManifestPath = job.Artifacts.ManifestPath;
                    }
                    var jobDirectory = Path.Combine(directory, job.Id); Directory.CreateDirectory(jobDirectory);
                    result.ReportPath = Path.Combine(jobDirectory, "report.json");
                    using (var file = new FileStream(result.ReportPath, FileMode.CreateNew, FileAccess.Write, FileShare.Read))
                    using (var writer = new StreamWriter(file, new UTF8Encoding(false))) writer.Write(JsonCodec.Serialize(result));
                    if (hasManifest) job.Artifacts.CommitManifest(result);
                }
                catch (Exception error)
                {
                    result = new JobResult { JobId = job.Id, InputSha256 = job.Request.InputSha256, State = JobState.Failed, Error = new JobError { Code = error is ProtocolException protocol ? protocol.Code : "ArtifactWriteFailure", Message = error.Message, JobId = job.Id } };
                }
                job.Result = result; job.State = result.State;
            }
        }
        private JobResult PreviewDatum(Job job)
        {
            var preview = StepRoundTripVerifier.PreviewDatum(
                job.Request.InputPath,
                job.Request.InputSha256,
                job.Id,
                job.Request.StartEndId,
                job.Request.AngularOffsetDegrees,
                state => SetState(job, state),
                job.Cancellation.Token,
                sessionCache);

            job.Cancellation.Token.ThrowIfCancellationRequested();
            VerifyHash(job);
            job.Artifacts = new JobArtifacts(directory, job.Id);
            var sourcePreviewPath = job.Artifacts.WriteRawJson("preview-source.json", PreviewArtifactLoader.Serialize(preview.SourcePreview), out var sourcePreviewSha);
            job.Artifacts.WriteJson("datum-summary.json", new { preview.Datum, preview.CarrierSegments, preview.YbcRows });
            return new JobResult
            {
                JobId = job.Id,
                InputSha256 = job.Request.InputSha256,
                State = JobState.Unverified,
                InspectionCompleted = true,
                Schema = preview.Schema,
                SourceLengthUnitToMm = preview.SourceLengthUnitToMm,
                Inspection = ToInspection(preview.ProcessingFacts),
                Datum = preview.Datum,
                CarrierSegments = preview.CarrierSegments,
                YbcRows = preview.YbcRows,
                SourcePreviewPath = sourcePreviewPath,
                SourcePreviewSha256 = sourcePreviewSha,
                Limitations = preview.Limitations
            };
        }
        private JobResult UnbendExport(Job job)
        {
            var execution = StepRoundTripVerifier.Execute(
                job.Request.InputPath,
                job.Request.InputSha256,
                job.Request.OutputDirectory,
                job.Id,
                job.Request.StartEndId,
                job.Request.AngularOffsetDegrees,
                job.Request.AuditClosedReferences,
                state => SetState(job, state),
                job.Cancellation.Token,
                sessionCache,
                skipSourcePreview: job.Request.SkipSourcePreview);

            try
            {
                job.Cancellation.Token.ThrowIfCancellationRequested();
                VerifyHash(job);
                job.Artifacts = new JobArtifacts(directory, job.Id);
                string sourcePreviewPath = null;
                string sourcePreviewSha = null;
                if (execution.SourcePreview != null)
                {
                    sourcePreviewPath = job.Artifacts.WriteRawJson("preview-source.json", PreviewArtifactLoader.Serialize(execution.SourcePreview), out sourcePreviewSha);
                }
                var straightPreviewPath = job.Artifacts.WriteRawJson("preview-straight.json", PreviewArtifactLoader.Serialize(execution.StraightPreview), out var straightPreviewSha);
                job.Artifacts.WriteJson("ybc-schedule.json", new { execution.Datum, execution.YbcRows });
                job.Artifacts.WriteJson("error-budget.json", new { execution.CertificationStatus, execution.ComposedErrorUpperBoundMm, Stages = execution.ErrorBudgetStages });
                job.Artifacts.WriteJson("face-adoption.json", new { execution.AdoptedFaceCount, execution.TotalEvaluatedFaceCount, Faces = execution.FaceReports });
                job.Artifacts.WriteJson("geometry-verification.json", execution.GeometryVerification);
                job.Cancellation.Token.ThrowIfCancellationRequested();
                VerifyHash(job);

                return new JobResult
                {
                    JobId = job.Id,
                    InputSha256 = job.Request.InputSha256,
                    State = JobState.Unverified,
                    InspectionCompleted = true,
                    AssemblyCompleted = true,
                    StepExportCompleted = true,
                    CertificationStatus = execution.CertificationStatus,
                    ComposedErrorUpperBoundMm = execution.ComposedErrorUpperBoundMm,
                    AdoptedFaceCount = execution.AdoptedFaceCount,
                    TotalEvaluatedFaceCount = execution.TotalEvaluatedFaceCount,
                    Schema = execution.Schema,
                    SourceLengthUnitToMm = execution.SourceLengthUnitToMm,
                    Inspection = ToInspection(execution.ReimportedFacts),
                    Datum = execution.Datum,
                    CarrierSegments = execution.CarrierSegments,
                    YbcRows = execution.YbcRows,
                    ErrorBudgetStages = execution.ErrorBudgetStages,
                    OutputStepPath = execution.OutputStepPath,
                    OutputStepSha256 = execution.OutputStepSha256,
                    SourcePreviewPath = sourcePreviewPath,
                    SourcePreviewSha256 = sourcePreviewSha,
                    StraightPreviewPath = straightPreviewPath,
                    StraightPreviewSha256 = straightPreviewSha,
                    Limitations = execution.Limitations
                };
            }
            catch
            {
                if (!string.IsNullOrEmpty(execution.OutputStepPath) && File.Exists(execution.OutputStepPath))
                {
                    try { File.Delete(execution.OutputStepPath); } catch { }
                }
                throw;
            }
        }
        private JobResult Assemble(Job job)
        {
            using (var imported = StepGateway.ImportForProcessing(job.Request.InputPath, cancellation: job.Cancellation.Token))
            {
                VerifyHash(job); SetState(job, JobState.Recognizing);
                var policy = StepRoundTripVerifier.ResolvePolicy(imported, job.Cancellation.Token);
                SetState(job, JobState.Processing);
                using (var pieces = TubeUnbender.Unbend(imported.Shape, policy, job.Request.InputSha256, job.Request.StartEndId, job.Request.AngularOffsetDegrees * Math.PI / 180, job.Cancellation.Token))
                {
                    job.Cancellation.Token.ThrowIfCancellationRequested();
                    using (var joined = SolidAssembler.Join(pieces, job.Cancellation.Token))
                    {
                        SetState(job, JobState.Validating);
                        var facts = SolidInspector.Inspect(joined.Shape);
                        var geometry = GeometryVerifier.Verify(joined, imported.ReferenceVerification, job.Cancellation.Token);
                        if (geometry.Status == "Failed")
                        {
                            var failed = geometry.Metrics.First(m => m.Status == "Failed");
                            throw new CadException("BoundedGeometryFailed", failed.Region + ": " + (failed.Reason ?? failed.Method));
                        }
                        VerifyHash(job); job.Cancellation.Token.ThrowIfCancellationRequested();
                        job.Artifacts = new JobArtifacts(directory, job.Id);
                        var brep = job.Artifacts.WriteBrep(joined.Shape);
                        var report = job.Artifacts.WriteJson("assembly.json", joined.Report);
                        job.Artifacts.WriteJson("geometry-verification.json", geometry);
                        job.Artifacts.WriteJson("unbend.json", pieces.Report);
                        job.Artifacts.WriteJson("partition.json", pieces.PartitionReport);
                        job.Artifacts.WriteJson("datum.json", pieces.Datum);
                        job.Artifacts.WriteJson("import.json", new { imported.SourceFacts, ProcessingFacts = imported.Facts, imported.Normalization, imported.ReferenceVerification, imported.Limitations });
                        job.Cancellation.Token.ThrowIfCancellationRequested(); VerifyHash(job);
                        return new JobResult
                        {
                            JobId = job.Id,
                            InputSha256 = job.Request.InputSha256,
                            State = JobState.Unverified,
                            InspectionCompleted = true,
                            AssemblyCompleted = true,
                            Schema = imported.Profile.Schema,
                            SourceLengthUnitToMm = imported.Profile.LengthUnitToMm,
                            Inspection = ToInspection(facts),
                            DiagnosticBrepPath = brep,
                            DiagnosticBrepSha256 = JobArtifacts.Hash(brep),
                            AssemblyReportPath = report,
                            AssemblyReportSha256 = JobArtifacts.Hash(report),
                            Limitations = imported.Limitations.Concat(new[] { "AssemblyDiagnosticOnly_NoStepPublication", "ContinuousGeometryBoundUnavailable", "P11MandatoryBoundsUnresolved", "P12RoundTripNotImplemented" }).ToArray()
                        };
                    }
                }
            }
        }
        private static SolidInspection ToInspection(SolidFacts facts) => new SolidInspection
        {
            DefaultValid = facts.Valid,
            ExactValid = facts.ExactValid,
            SolidCount = facts.SolidCount,
            FaceCount = facts.FaceCount,
            VolumeMm3 = facts.VolumeMm3,
            MinToleranceMm = facts.MinToleranceMm,
            MaxToleranceMm = facts.MaxToleranceMm,
            NativeLinearResolutionMm = facts.NativeLinearResolutionMm
        };
        private static void VerifyHash(Job job)
        {
            using (var stream = new FileStream(job.Request.InputPath, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                var actual = Convert.ToHexString(SHA256.HashData(stream));
                if (!string.Equals(actual, job.Request.InputSha256, StringComparison.OrdinalIgnoreCase)) throw new ProtocolException("InputHashMismatch", "Source no longer matches the submitted input identity.");
            }
        }
        private static JobResult Cancelled(Job job) => new JobResult { JobId = job.Id, InputSha256 = job.Request.InputSha256, State = JobState.Cancelled };
        private static void SetState(Job job, JobState state) { lock (job.Sync) { job.Cancellation.Token.ThrowIfCancellationRequested(); job.State = state; } }
        private Job Find(string id) { if (!jobs.TryGetValue(id, out var job)) throw new ProtocolException("JobNotFound", "No job with this identity belongs to the session."); return job; }
        private static JobStatus Snapshot(Job job) { lock (job.Sync) return new JobStatus { JobId = job.Id, InputSha256 = job.Request.InputSha256, State = job.State, Error = job.Result?.Error }; }
        public void Dispose()
        {
            foreach (var job in jobs.Values) Cancel(job.Id);
            try { Task.WaitAll(jobs.Values.Select(x => x.Execution).Where(x => x != null).ToArray(), 5000); }
            catch (AggregateException error) { Console.Error.WriteLine(error.Message); }
            try
            {
                if (sessionCache.EntryCount > 0)
                {
                    using (var session = new CadSession())
                        session.Run(() => sessionCache.Dispose());
                }
                else
                {
                    sessionCache.Dispose();
                }
            }
            catch (Exception error) { Console.Error.WriteLine(error.Message); }
        }
        private sealed class Job
        {
            internal readonly object Sync = new object();
            internal readonly CancellationTokenSource Cancellation = new CancellationTokenSource();
            internal string Id;
            internal JobRequest Request;
            internal JobState State = JobState.Queued;
            internal JobResult Result;
            internal Task Execution;
            internal JobArtifacts Artifacts;
        }
    }
}
