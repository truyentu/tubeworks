using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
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
        private readonly int maxJobsPerSession;
        private readonly ConcurrentDictionary<string, Job> jobs = new ConcurrentDictionary<string, Job>();
        private readonly CadInputSessionCache sessionCache = new CadInputSessionCache(32);
        private readonly AssemblySessionCache assemblyCache = new AssemblySessionCache(2);
        private readonly object sync = new object();
        private Job active;

        internal JobCoordinator(string directory, int maxJobsPerSession = 64)
        {
            this.directory = Path.GetFullPath(directory);
            this.maxJobsPerSession = maxJobsPerSession > 0 ? maxJobsPerSession : 64;
            Directory.CreateDirectory(this.directory);
        }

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
                if (jobs.Count >= maxJobsPerSession) throw new ProtocolException("SessionJobLimit", "Restart the worker session after " + maxJobsPerSession.ToString(CultureInfo.InvariantCulture) + " jobs.");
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
                    if (job.Request.ProcessingMode == "InspectAssembly") return InspectAssembly(job);
                    if (job.Request.ProcessingMode == "PreviewDatum") return PreviewDatum(job);
                    if (job.Request.ProcessingMode == "UnbendExport") return UnbendExport(job);
                    if (job.Request.ProcessingMode == "BatchUnbendAssembly") return BatchUnbendAssembly(job);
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
                    CleanupPublishedFiles(job, result);
                    result = Cancelled(job);
                }
                try
                {
                    bool hasManifest = job.Artifacts != null && (
                        result.AssemblyCompleted ||
                        result.StepExportCompleted ||
                        !string.IsNullOrEmpty(result.SourcePreviewPath) ||
                        !string.IsNullOrEmpty(result.AssemblyContextPreviewPath) ||
                        result.BatchResults != null);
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

        private JobResult InspectAssembly(Job job)
        {
            var doc = StepDocument.ParseFile(job.Request.InputPath, StepDocument.AssemblyMaxRecords);
            var profile = doc.InspectAssemblyProfile();

            // Classic single-solid AP203 fast path: preserves 100% single-part PreviewDatum behavior & sessionCache(null) alignment!
            if (profile.ManifoldSolidEntityCount == 1 &&
                profile.SolidNodes.Count == 1 &&
                profile.NauoCount == 0 &&
                !job.Request.AssemblySolidIndex.HasValue &&
                string.Equals(profile.Schema, "CONFIG_CONTROL_DESIGN", StringComparison.Ordinal))
            {
                var singleResult = PreviewDatum(job);
                int arcCount = singleResult.CarrierSegments != null ? singleResult.CarrierSegments.Count(s => s.Kind == "Arc") : 0;
                double od = singleResult.Datum?.OuterDiameterMm ?? 0.0;
                double id = singleResult.Datum?.InnerDiameterMm ?? 0.0;
                double devLen = singleResult.Datum?.DevelopedLengthMm ?? 0.0;
                string partName = profile.SolidNodes.Count > 0 ? profile.SolidNodes[0].CleanPartName : Path.GetFileNameWithoutExtension(job.Request.InputPath);

                bool isSolidCoreSingle = singleResult.Limitations != null &&
                    singleResult.Limitations.Contains("SolidCoreCadInput_MissingInnerBore");
                bool hasSingleAssumedWall = isSolidCoreSingle && job.Request.SinglePartAssumedWallMm.HasValue;
                double? singleAssumedWall = hasSingleAssumedWall ? job.Request.SinglePartAssumedWallMm : null;

                string cat = (isSolidCoreSingle && !hasSingleAssumedWall)
                    ? TubeCategories.SolidCoreTubeWarning
                    : (arcCount > 0 ? TubeCategories.BentTube : TubeCategories.StraightTube);
                bool isHollowOrPromoted = !isSolidCoreSingle || hasSingleAssumedWall;
                double? itemWall = isHollowOrPromoted
                    ? (hasSingleAssumedWall ? singleAssumedWall.Value : Math.Max(0.0, 0.5 * (od - id)))
                    : (double?)null;
                double? itemId = isHollowOrPromoted ? id : (double?)null;

                singleResult.AssemblyManifest = new AssemblyManifestDto
                {
                    Schema = profile.Schema,
                    NormalizedProtocol = "AP203",
                    SourceLengthUnitToMm = profile.LengthUnitToMm,
                    IsHierarchicalAssembly = false,
                    TotalSolidCount = 1,
                    BentTubeCount = isHollowOrPromoted && arcCount > 0 ? 1 : 0,
                    StraightTubeCount = isHollowOrPromoted && arcCount == 0 ? 1 : 0,
                    HollowTubeCount = isHollowOrPromoted ? 1 : 0,
                    WarningCount = isHollowOrPromoted ? 0 : 1,
                    NonTubeCount = 0,
                    BomGroupCount = isHollowOrPromoted ? 1 : 0,
                    DefaultSelectedSolidIndex = null,
                    Items = new[]
                    {
                        new AssemblySolidItemDto
                        {
                            SolidIndex = 0,
                            ManifoldSolidEntityId = profile.SolidNodes.Count > 0 ? profile.SolidNodes[0].ManifoldSolidEntityId : 0,
                            RawStepName = partName,
                            AssemblyPath = partName,
                            CleanPartName = partName,
                            Category = cat,
                            IsSolidCoreOrigin = isSolidCoreSingle,
                            HasAssumedWall = hasSingleAssumedWall,
                            AssumedWallThicknessMm = singleAssumedWall,
                            FaceCount = singleResult.Inspection?.FaceCount ?? 0,
                            OuterDiameterMm = od,
                            InnerDiameterMm = itemId,
                            WallThicknessMm = itemWall,
                            BendCount = arcCount,
                            DevelopedLengthMm = devLen,
                            VolumeMm3 = singleResult.Inspection?.VolumeMm3 ?? 0.0,
                            BomGroupId = isHollowOrPromoted ? "BOM-01" : null,
                            BomQuantity = isHollowOrPromoted ? 1 : 0,
                            IsBomRepresentative = isHollowOrPromoted,
                            Note = isSolidCoreSingle && !hasSingleAssumedWall
                                ? "Solid-core swept bar/tube (ID = 0) — assign Wall t (mm) or Solid Rod (t = 0) to unbend"
                                : null
                        }
                    },
                    BomGroups = isHollowOrPromoted
                        ? new[]
                        {
                            new AssemblyBomGroupDto
                            {
                                BomGroupId = "BOM-01",
                                RepresentativeSolidIndex = 0,
                                CleanPartName = partName,
                                Category = cat,
                                Quantity = 1,
                                OuterDiameterMm = od,
                                InnerDiameterMm = id,
                                WallThicknessMm = itemWall ?? 0.0,
                                IsSolidCoreOrigin = isSolidCoreSingle,
                                HasAssumedWall = hasSingleAssumedWall,
                                AssumedWallThicknessMm = singleAssumedWall,
                                BendCount = arcCount,
                                DevelopedLengthMm = devLen,
                                MemberSolidIndices = new[] { 0 }
                            }
                        }
                        : Array.Empty<AssemblyBomGroupDto>()
                };
                return singleResult;
            }

            var asmEntry = assemblyCache.GetOrInspect(
                job.Request.InputPath,
                job.Request.InputSha256,
                state => SetState(job, state),
                job.Cancellation.Token);

            StepRoundTripVerifier.EnsureAssumedWallOverridesApplied(
                job.Request.InputPath,
                job.Request.InputSha256,
                job.Request.AssumedWallOverrides,
                assemblyCache,
                job.Cancellation.Token);

            if (job.Request.ForceOverrideSolidIndices != null && job.Request.ForceOverrideSolidIndices.Length > 0)
            {
                StepRoundTripVerifier.EnsureForcedOverridesPromoted(
                    job.Request.InputPath,
                    job.Request.InputSha256,
                    job.Request.ForceOverrideSolidIndices,
                    sessionCache,
                    assemblyCache,
                    job.Cancellation.Token);
            }

            job.Cancellation.Token.ThrowIfCancellationRequested();
            VerifyHash(job);
            job.Artifacts = new JobArtifacts(directory, job.Id);

            string contextPreviewPath = null;
            string contextPreviewSha = null;
            if (asmEntry.Manifest.TotalSolidCount > 1)
            {
                var contextPreview = PreviewMesher.BuildAssemblyContextPreview(
                    asmEntry,
                    job.Id,
                    job.Request.InputSha256,
                    job.Cancellation.Token);
                contextPreviewPath = job.Artifacts.WriteRawJson(
                    "preview-assembly-context.json",
                    PreviewArtifactLoader.Serialize(contextPreview),
                    out contextPreviewSha);
            }

            int? targetSolid = job.Request.AssemblySolidIndex
                ?? asmEntry.Manifest.DefaultSelectedSolidIndex
                ?? asmEntry.Manifest.Items.FirstOrDefault(x => x != null && x.IsSolidCoreOrigin)?.SolidIndex
                ?? (asmEntry.Manifest.TotalSolidCount == 1 ? 0 : (int?)null);
            bool forceTarget = job.Request.ForceTubeOverride ||
                (targetSolid.HasValue && job.Request.ForceOverrideSolidIndices != null && Array.IndexOf(job.Request.ForceOverrideSolidIndices, targetSolid.Value) >= 0);
            if (targetSolid.HasValue &&
                targetSolid.Value >= 0 &&
                targetSolid.Value < asmEntry.Manifest.Items.Length &&
                (asmEntry.Manifest.TotalSolidCount == 1 ||
                 asmEntry.Manifest.Items[targetSolid.Value].IsHollowTube ||
                 asmEntry.Manifest.Items[targetSolid.Value].IsSolidCoreOrigin ||
                 forceTarget))
            {
                var preview = StepRoundTripVerifier.PreviewDatum(
                    job.Request.InputPath,
                    job.Request.InputSha256,
                    job.Id,
                    job.Request.StartEndId,
                    job.Request.AngularOffsetDegrees,
                    state => SetState(job, state),
                    job.Cancellation.Token,
                    sessionCache,
                    assemblyCache,
                    targetSolid.Value,
                    forceTarget,
                    allowSolidCoreOuterSkin: asmEntry.Manifest.Items[targetSolid.Value].IsSolidCoreOrigin,
                    assumedWallThicknessMm: ResolveTargetAssumedWall(job.Request, targetSolid.Value));

                job.Cancellation.Token.ThrowIfCancellationRequested();
                VerifyHash(job);
                var sourcePreviewPath = job.Artifacts.WriteRawJson("preview-source.json", PreviewArtifactLoader.Serialize(preview.SourcePreview), out var sourcePreviewSha);
                job.Artifacts.WriteJson("datum-summary.json", new { preview.Datum, preview.CarrierSegments, preview.YbcRows, AssemblySolidIndex = targetSolid.Value });
                job.Artifacts.WriteJson("assembly-manifest.json", asmEntry.Manifest);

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
                    AssemblyContextPreviewPath = contextPreviewPath,
                    AssemblyContextPreviewSha256 = contextPreviewSha,
                    AssemblyManifest = asmEntry.Manifest,
                    AssemblySolidIndex = targetSolid.Value,
                    Limitations = preview.Limitations
                };
            }

            job.Artifacts.WriteJson("assembly-manifest.json", asmEntry.Manifest);
            return new JobResult
            {
                JobId = job.Id,
                InputSha256 = job.Request.InputSha256,
                State = JobState.Unverified,
                InspectionCompleted = true,
                Schema = asmEntry.Manifest.Schema,
                SourceLengthUnitToMm = asmEntry.Manifest.SourceLengthUnitToMm,
                AssemblyContextPreviewPath = contextPreviewPath,
                AssemblyContextPreviewSha256 = contextPreviewSha,
                AssemblyManifest = asmEntry.Manifest,
                AssemblySolidIndex = null,
                Limitations = new[] { "NoRecognizedHollowTubeInAssembly_InspectWarningsOrForceOverride" }
            };
        }

        private static double? ResolveTargetAssumedWall(JobRequest request, int? solidIndex)
        {
            if (request == null)
                return null;
            if (!solidIndex.HasValue)
                return request.SinglePartAssumedWallMm;
            if (request.AssumedWallOverrides != null)
            {
                for (int i = request.AssumedWallOverrides.Length - 1; i >= 0; i--)
                {
                    var ov = request.AssumedWallOverrides[i];
                    if (ov != null && ov.SolidIndex == solidIndex.Value)
                        return ov.WallThicknessMm;
                }
            }
            return null;
        }

        private JobResult PreviewDatum(Job job)
        {
            bool effectiveForce = job.Request.ForceTubeOverride ||
                (job.Request.AssemblySolidIndex.HasValue && job.Request.ForceOverrideSolidIndices != null && Array.IndexOf(job.Request.ForceOverrideSolidIndices, job.Request.AssemblySolidIndex.Value) >= 0);

            if (job.Request.AssemblySolidIndex.HasValue)
            {
                StepRoundTripVerifier.EnsureAssumedWallOverridesApplied(
                    job.Request.InputPath,
                    job.Request.InputSha256,
                    job.Request.AssumedWallOverrides,
                    assemblyCache,
                    job.Cancellation.Token);

                if (job.Request.ForceOverrideSolidIndices != null && job.Request.ForceOverrideSolidIndices.Length > 0)
                {
                    StepRoundTripVerifier.EnsureForcedOverridesPromoted(
                        job.Request.InputPath,
                        job.Request.InputSha256,
                        job.Request.ForceOverrideSolidIndices,
                        sessionCache,
                        assemblyCache,
                        job.Cancellation.Token);
                }
            }

            bool allowSingleOuterSkin = !job.Request.AssemblySolidIndex.HasValue &&
                (job.Request.ProcessingMode == "InspectAssembly" || job.Request.SinglePartAssumedWallMm.HasValue);

            var preview = StepRoundTripVerifier.PreviewDatum(
                job.Request.InputPath,
                job.Request.InputSha256,
                job.Id,
                job.Request.StartEndId,
                job.Request.AngularOffsetDegrees,
                state => SetState(job, state),
                job.Cancellation.Token,
                sessionCache,
                job.Request.AssemblySolidIndex.HasValue ? assemblyCache : null,
                job.Request.AssemblySolidIndex,
                effectiveForce,
                allowSolidCoreOuterSkin: allowSingleOuterSkin,
                assumedWallThicknessMm: ResolveTargetAssumedWall(job.Request, job.Request.AssemblySolidIndex));

            job.Cancellation.Token.ThrowIfCancellationRequested();
            VerifyHash(job);
            job.Artifacts = new JobArtifacts(directory, job.Id);
            var sourcePreviewPath = job.Artifacts.WriteRawJson("preview-source.json", PreviewArtifactLoader.Serialize(preview.SourcePreview), out var sourcePreviewSha);
            job.Artifacts.WriteJson("datum-summary.json", new { preview.Datum, preview.CarrierSegments, preview.YbcRows, job.Request.AssemblySolidIndex });

            AssemblyManifestDto updatedManifest = null;
            string refreshedContextPath = null;
            string refreshedContextSha = null;
            if (job.Request.AssemblySolidIndex.HasValue && assemblyCache.Contains(job.Request.InputSha256))
            {
                var updatedAsmEntry = assemblyCache.GetOrInspect(job.Request.InputPath, job.Request.InputSha256, null, job.Cancellation.Token);
                updatedManifest = updatedAsmEntry.Manifest;
                if (updatedManifest.TotalSolidCount > 1 && updatedAsmEntry.BaseContextMesh == null)
                {
                    var refreshedContext = PreviewMesher.BuildAssemblyContextPreview(
                        updatedAsmEntry,
                        job.Id,
                        job.Request.InputSha256,
                        job.Cancellation.Token);
                    refreshedContextPath = job.Artifacts.WriteRawJson(
                        "preview-assembly-context.json",
                        PreviewArtifactLoader.Serialize(refreshedContext),
                        out refreshedContextSha);
                }
            }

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
                AssemblyContextPreviewPath = refreshedContextPath,
                AssemblyContextPreviewSha256 = refreshedContextSha,
                AssemblySolidIndex = job.Request.AssemblySolidIndex,
                AssemblyManifest = updatedManifest,
                Limitations = preview.Limitations
            };
        }

        private JobResult UnbendExport(Job job)
        {
            bool effectiveForce = job.Request.ForceTubeOverride ||
                (job.Request.AssemblySolidIndex.HasValue && job.Request.ForceOverrideSolidIndices != null && Array.IndexOf(job.Request.ForceOverrideSolidIndices, job.Request.AssemblySolidIndex.Value) >= 0);

            string customStem = null;
            if (job.Request.AssemblySolidIndex.HasValue)
            {
                var asmEntry = assemblyCache.GetOrInspect(job.Request.InputPath, job.Request.InputSha256, state => SetState(job, state), job.Cancellation.Token);
                StepRoundTripVerifier.EnsureAssumedWallOverridesApplied(
                    job.Request.InputPath,
                    job.Request.InputSha256,
                    job.Request.AssumedWallOverrides,
                    assemblyCache,
                    job.Cancellation.Token);

                int sIdx = job.Request.AssemblySolidIndex.Value;
                int[] toPromote = job.Request.ForceOverrideSolidIndices;
                if (effectiveForce)
                {
                    toPromote = toPromote == null || toPromote.Length == 0
                        ? new[] { sIdx }
                        : (Array.IndexOf(toPromote, sIdx) >= 0 ? toPromote : toPromote.Concat(new[] { sIdx }).ToArray());
                }
                if (toPromote != null && toPromote.Length > 0)
                {
                    StepRoundTripVerifier.EnsureForcedOverridesPromoted(
                        job.Request.InputPath,
                        job.Request.InputSha256,
                        toPromote,
                        sessionCache,
                        assemblyCache,
                        job.Cancellation.Token);
                }
                if (asmEntry.Manifest.TotalSolidCount > 1 && sIdx >= 0 && sIdx < asmEntry.Manifest.Items.Length)
                {
                    var item = asmEntry.Manifest.Items[sIdx];
                    int qty = Math.Max(1, item.BomQuantity);
                    customStem = item.CleanPartName + "_Qty" + qty.ToString(CultureInfo.InvariantCulture);
                }
            }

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
                skipSourcePreview: job.Request.SkipSourcePreview,
                assemblyCache: job.Request.AssemblySolidIndex.HasValue ? assemblyCache : null,
                assemblySolidIndex: job.Request.AssemblySolidIndex,
                forceTubeOverride: effectiveForce,
                customOutputStem: customStem,
                assumedWallThicknessMm: ResolveTargetAssumedWall(job.Request, job.Request.AssemblySolidIndex));

            TrackPublishedFile(job, execution.OutputStepPath);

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
                job.Artifacts.WriteJson("ybc-schedule.json", new { execution.Datum, execution.YbcRows, job.Request.AssemblySolidIndex });
                job.Artifacts.WriteJson("error-budget.json", new { execution.CertificationStatus, execution.ComposedErrorUpperBoundMm, Stages = execution.ErrorBudgetStages });
                job.Artifacts.WriteJson("face-adoption.json", new { execution.AdoptedFaceCount, execution.TotalEvaluatedFaceCount, Faces = execution.FaceReports });
                job.Artifacts.WriteJson("geometry-verification.json", execution.GeometryVerification);
                job.Cancellation.Token.ThrowIfCancellationRequested();
                VerifyHash(job);

                AssemblyManifestDto updatedManifest = null;
                string refreshedContextPath = null;
                string refreshedContextSha = null;
                if (job.Request.AssemblySolidIndex.HasValue && assemblyCache.Contains(job.Request.InputSha256))
                {
                    var updatedAsmEntry = assemblyCache.GetOrInspect(job.Request.InputPath, job.Request.InputSha256, null, job.Cancellation.Token);
                    updatedManifest = updatedAsmEntry.Manifest;
                    if (updatedManifest.TotalSolidCount > 1 && updatedAsmEntry.BaseContextMesh == null)
                    {
                        var refreshedContext = PreviewMesher.BuildAssemblyContextPreview(
                            updatedAsmEntry,
                            job.Id,
                            job.Request.InputSha256,
                            job.Cancellation.Token);
                        refreshedContextPath = job.Artifacts.WriteRawJson(
                            "preview-assembly-context.json",
                            PreviewArtifactLoader.Serialize(refreshedContext),
                            out refreshedContextSha);
                    }
                }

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
                    AssemblyContextPreviewPath = refreshedContextPath,
                    AssemblyContextPreviewSha256 = refreshedContextSha,
                    AssemblySolidIndex = job.Request.AssemblySolidIndex,
                    AssemblyManifest = updatedManifest,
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

        private JobResult BatchUnbendAssembly(Job job)
        {
            var asmEntry = assemblyCache.GetOrInspect(
                job.Request.InputPath,
                job.Request.InputSha256,
                state => SetState(job, state),
                job.Cancellation.Token);

            StepRoundTripVerifier.EnsureAssumedWallOverridesApplied(
                job.Request.InputPath,
                job.Request.InputSha256,
                job.Request.AssumedWallOverrides,
                assemblyCache,
                job.Cancellation.Token);

            var forceSet = new HashSet<int>(job.Request.ForceOverrideSolidIndices ?? Array.Empty<int>());
            if (forceSet.Count > 0)
            {
                StepRoundTripVerifier.EnsureForcedOverridesPromoted(
                    job.Request.InputPath,
                    job.Request.InputSha256,
                    job.Request.ForceOverrideSolidIndices,
                    sessionCache,
                    assemblyCache,
                    job.Cancellation.Token);
            }

            var mf = asmEntry.Manifest;
            int[] targets = (job.Request.BatchSolidIndices != null && job.Request.BatchSolidIndices.Length > 0)
                ? job.Request.BatchSolidIndices.Distinct().ToArray()
                : mf.BomGroups.Select(g => g.RepresentativeSolidIndex)
                    .Concat(mf.Items.Where(it => it != null && it.IsHollowTube && string.IsNullOrEmpty(it.BomGroupId)).Select(it => it.SolidIndex))
                    .Distinct()
                    .ToArray();

            if (targets.Length == 0)
                throw new CadException("NoBatchTargets", "No hollow tubes selected for Batch Unbend.");

            for (int t = 0; t < targets.Length; t++)
            {
                if (targets[t] < 0 || targets[t] >= mf.Items.Length)
                    throw new CadException("InvalidAssemblySolidIndex", "Batch target solid index " + targets[t] + " is out of range.");
            }

            Directory.CreateDirectory(job.Request.OutputDirectory);
            job.Artifacts = new JobArtifacts(directory, job.Id);
            var batchItems = new List<BatchUnbendItemResultDto>(targets.Length);
            var usedStems = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            try
            {
                string refreshedContextPath = null;
                string refreshedContextSha = null;
                if (mf.TotalSolidCount > 1 && asmEntry.BaseContextMesh == null)
                {
                    var refreshedContext = PreviewMesher.BuildAssemblyContextPreview(
                        asmEntry,
                        job.Id,
                        job.Request.InputSha256,
                        job.Cancellation.Token);
                    refreshedContextPath = job.Artifacts.WriteRawJson(
                        "preview-assembly-context.json",
                        PreviewArtifactLoader.Serialize(refreshedContext),
                        out refreshedContextSha);
                }

                SetState(job, JobState.Processing);
                for (int k = 0; k < targets.Length; k++)
                {
                    job.Cancellation.Token.ThrowIfCancellationRequested();
                    VerifyHash(job);

                    int solidIdx = targets[k];
                    var itemMeta = mf.Items[solidIdx];
                    int qty = Math.Max(1, itemMeta.BomQuantity);
                    string baseStem = StepRoundTripVerifier.SanitizeFileStem(itemMeta.CleanPartName) + "_Qty" + qty.ToString(CultureInfo.InvariantCulture);
                    string uniqueStem = baseStem;
                    if (!usedStems.Add(uniqueStem))
                    {
                        string suffix = !string.IsNullOrEmpty(itemMeta.BomGroupId) ? itemMeta.BomGroupId : ("S" + (solidIdx + 1).ToString(CultureInfo.InvariantCulture));
                        uniqueStem = baseStem + "_" + StepRoundTripVerifier.SanitizeFileStem(suffix);
                        usedStems.Add(uniqueStem);
                    }

                    UpdateBatchProgress(job, k, targets.Length, itemMeta.CleanPartName);

                    bool itemForceOverride = job.Request.ForceTubeOverride || forceSet.Contains(solidIdx);
                    double? itemAssumedWall = ResolveTargetAssumedWall(job.Request, solidIdx)
                        ?? (itemMeta.HasAssumedWall ? itemMeta.AssumedWallThicknessMm : null);
                    try
                    {
                        var exec = StepRoundTripVerifier.Execute(
                            job.Request.InputPath,
                            job.Request.InputSha256,
                            job.Request.OutputDirectory,
                            job.Id,
                            job.Request.StartEndId,
                            job.Request.AngularOffsetDegrees,
                            job.Request.AuditClosedReferences,
                            onState: null,
                            cancellation: job.Cancellation.Token,
                            sessionCache: sessionCache,
                            skipSourcePreview: true,
                            assemblyCache: assemblyCache,
                            assemblySolidIndex: solidIdx,
                            forceTubeOverride: itemForceOverride,
                            customOutputStem: uniqueStem,
                            assumedWallThicknessMm: itemAssumedWall);

                        TrackPublishedFile(job, exec.OutputStepPath);
                        job.Cancellation.Token.ThrowIfCancellationRequested();

                        string straightPreviewPath = null;
                        string straightPreviewSha = null;
                        if (exec.StraightPreview != null)
                        {
                            straightPreviewPath = job.Artifacts.WriteRawJson(
                                "preview-straight-batch-" + solidIdx.ToString(CultureInfo.InvariantCulture) + ".json",
                                PreviewArtifactLoader.Serialize(exec.StraightPreview),
                                out straightPreviewSha);
                        }

                        string outPrefix = Path.Combine(
                            Path.GetDirectoryName(exec.OutputStepPath) ?? job.Request.OutputDirectory,
                            Path.GetFileNameWithoutExtension(exec.OutputStepPath));
                        string jsonPath = outPrefix + ".CalYBC.json";
                        string csvPath = outPrefix + ".csv";

                        string calJson = YbcExportFormatter.FormatCalYbcJson(
                            exec.YbcRows ?? Array.Empty<YbcRowDto>(),
                            exec.Datum?.OuterDiameterMm ?? 0.0,
                            exec.Datum?.InnerDiameterMm ?? 0.0,
                            exec.Datum?.DevelopedLengthMm ?? 0.0,
                            job.Request.InputPath,
                            job.Request.StartEndId,
                            job.Request.AngularOffsetDegrees,
                            isSolidCoreOrigin: itemMeta.IsSolidCoreOrigin,
                            assumedWallThicknessMm: itemAssumedWall);
                        WriteAtomicUtf8(jsonPath, calJson);
                        TrackPublishedFile(job, jsonPath);

                        string ybcCsv = YbcExportFormatter.FormatCsv(exec.YbcRows ?? Array.Empty<YbcRowDto>());
                        WriteAtomicUtf8(csvPath, ybcCsv);
                        TrackPublishedFile(job, csvPath);

                        batchItems.Add(new BatchUnbendItemResultDto
                        {
                            SolidIndex = solidIdx,
                            BomGroupId = itemMeta.BomGroupId,
                            Quantity = qty,
                            CleanPartName = itemMeta.CleanPartName,
                            Category = itemMeta.Category,
                            Succeeded = true,
                            OuterDiameterMm = exec.Datum?.OuterDiameterMm ?? (itemMeta.OuterDiameterMm ?? 0.0),
                            InnerDiameterMm = exec.Datum?.InnerDiameterMm ?? (itemMeta.InnerDiameterMm ?? 0.0),
                            IsSolidCoreOrigin = itemMeta.IsSolidCoreOrigin,
                            HasAssumedWall = itemMeta.HasAssumedWall || itemAssumedWall.HasValue,
                            AssumedWallThicknessMm = itemAssumedWall,
                            BendCount = itemMeta.BendCount,
                            DevelopedLengthMm = exec.Datum?.DevelopedLengthMm ?? (itemMeta.DevelopedLengthMm ?? 0.0),
                            OutputStepPath = exec.OutputStepPath,
                            OutputStepSha256 = exec.OutputStepSha256,
                            CalYbcJsonPath = jsonPath,
                            YbcCsvPath = csvPath,
                            StraightPreviewPath = straightPreviewPath,
                            StraightPreviewSha256 = straightPreviewSha,
                            Datum = exec.Datum,
                            CarrierSegments = exec.CarrierSegments,
                            YbcRows = exec.YbcRows,
                            ErrorBudgetStages = exec.ErrorBudgetStages,
                            Limitations = exec.Limitations,
                            CertificationStatus = exec.CertificationStatus,
                            ComposedErrorUpperBoundMm = exec.ComposedErrorUpperBoundMm,
                            AdoptedFaceCount = exec.AdoptedFaceCount,
                            TotalEvaluatedFaceCount = exec.TotalEvaluatedFaceCount
                        });
                    }
                    catch (OperationCanceledException)
                    {
                        throw;
                    }
                    catch (Exception itemError) when (itemError is CadException || itemError is ProtocolException)
                    {
                        string code = itemError is CadException ce ? ce.Code : ((ProtocolException)itemError).Code;
                        batchItems.Add(new BatchUnbendItemResultDto
                        {
                            SolidIndex = solidIdx,
                            BomGroupId = itemMeta.BomGroupId,
                            Quantity = qty,
                            CleanPartName = itemMeta.CleanPartName,
                            Category = itemMeta.Category,
                            Succeeded = false,
                            OuterDiameterMm = itemMeta.OuterDiameterMm ?? 0.0,
                            InnerDiameterMm = itemMeta.InnerDiameterMm ?? 0.0,
                            IsSolidCoreOrigin = itemMeta.IsSolidCoreOrigin,
                            HasAssumedWall = itemMeta.HasAssumedWall || itemAssumedWall.HasValue,
                            AssumedWallThicknessMm = itemAssumedWall,
                            BendCount = itemMeta.BendCount,
                            DevelopedLengthMm = itemMeta.DevelopedLengthMm ?? 0.0,
                            ErrorMessage = code + ": " + itemError.Message
                        });
                    }

                    UpdateBatchProgress(job, k + 1, targets.Length, itemMeta.CleanPartName);
                }

                job.Cancellation.Token.ThrowIfCancellationRequested();
                VerifyHash(job);

                int succeededCount = batchItems.Count(x => x.Succeeded);
                if (succeededCount == 0)
                {
                    var firstErr = batchItems.FirstOrDefault(x => !string.IsNullOrEmpty(x.ErrorMessage));
                    throw new CadException("BatchUnbendFailed", firstErr?.ErrorMessage ?? "All batch targets failed unbending.");
                }

                string summaryCsvPath = AllocateUniqueSummaryCsvPath(job.Request.OutputDirectory, job.Id);
                WriteAtomicUtf8(summaryCsvPath, YbcExportFormatter.FormatAssemblyCutListCsv(batchItems));
                TrackPublishedFile(job, summaryCsvPath);

                job.Artifacts.WriteJson("batch-summary.json", new
                {
                    SucceededCount = succeededCount,
                    TotalCount = batchItems.Count,
                    SummaryCsvPath = summaryCsvPath,
                    Results = batchItems
                });

                var firstSuccess = batchItems.First(x => x.Succeeded);
                return new JobResult
                {
                    JobId = job.Id,
                    InputSha256 = job.Request.InputSha256,
                    State = JobState.Unverified,
                    InspectionCompleted = true,
                    AssemblyCompleted = true,
                    StepExportCompleted = true,
                    Schema = mf.Schema,
                    SourceLengthUnitToMm = mf.SourceLengthUnitToMm,
                    CertificationStatus = firstSuccess.CertificationStatus,
                    ComposedErrorUpperBoundMm = batchItems.Where(x => x.Succeeded).All(x => x.ComposedErrorUpperBoundMm.HasValue)
                        ? batchItems.Where(x => x.Succeeded).Max(x => x.ComposedErrorUpperBoundMm.Value)
                        : (double?)null,
                    AdoptedFaceCount = batchItems.Where(x => x.Succeeded).Sum(x => x.AdoptedFaceCount),
                    TotalEvaluatedFaceCount = batchItems.Where(x => x.Succeeded).Sum(x => x.TotalEvaluatedFaceCount),
                    OutputStepPath = firstSuccess.OutputStepPath,
                    OutputStepSha256 = firstSuccess.OutputStepSha256,
                    AssemblyContextPreviewPath = refreshedContextPath,
                    AssemblyContextPreviewSha256 = refreshedContextSha,
                    AssemblyManifest = mf,
                    BatchResults = batchItems.ToArray(),
                    BatchSummaryCsvPath = summaryCsvPath,
                    Limitations = new[] { "BatchAssemblyExport_UnverifiedParser" }
                };
            }
            catch
            {
                CleanupPublishedFiles(job, null);
                throw;
            }
        }

        private static string AllocateUniqueSummaryCsvPath(string outputDirectory, string jobId)
        {
            string fullDir = Path.GetFullPath(outputDirectory);
            string first = Path.Combine(fullDir, "Assembly_CutList_BOM.csv");
            if (!File.Exists(first) && !Directory.Exists(first))
                return first;

            string jobTag = !string.IsNullOrEmpty(jobId) && jobId.Length >= 8 ? jobId.Substring(0, 8) : Guid.NewGuid().ToString("N").Substring(0, 8);
            for (int suffix = 1; suffix <= 10000; suffix++)
            {
                string tag = suffix == 1 ? jobTag : jobTag + "_" + suffix.ToString(CultureInfo.InvariantCulture);
                string candidate = Path.Combine(fullDir, "Assembly_CutList_BOM_" + tag + ".csv");
                if (!File.Exists(candidate) && !Directory.Exists(candidate))
                    return candidate;
            }
            throw new CadException("OutputExists", "Unable to allocate a unique Assembly_CutList_BOM.csv filename.");
        }

        private static void WriteAtomicUtf8(string destinationPath, string content)
        {
            string fullDest = Path.GetFullPath(destinationPath);
            string dir = Path.GetDirectoryName(fullDest);
            if (!string.IsNullOrEmpty(dir))
                Directory.CreateDirectory(dir);
            string stage = fullDest + ".tmp-" + Guid.NewGuid().ToString("N").Substring(0, 8);
            try
            {
                File.WriteAllText(stage, content, new UTF8Encoding(false));
                if (File.Exists(fullDest))
                    File.Delete(fullDest);
                File.Move(stage, fullDest);
            }
            finally
            {
                if (File.Exists(stage))
                {
                    try { File.Delete(stage); } catch { }
                }
            }
        }

        private static void TrackPublishedFile(Job job, string path)
        {
            if (string.IsNullOrEmpty(path)) return;
            lock (job.Sync) job.PublishedFiles.Add(path);
        }

        private static void CleanupPublishedFiles(Job job, JobResult result)
        {
            var toDelete = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            lock (job.Sync)
            {
                foreach (var f in job.PublishedFiles)
                    if (!string.IsNullOrEmpty(f)) toDelete.Add(f);
                job.PublishedFiles.Clear();
            }
            if (!string.IsNullOrEmpty(result?.OutputStepPath))
                toDelete.Add(result.OutputStepPath);
            if (!string.IsNullOrEmpty(result?.BatchSummaryCsvPath))
                toDelete.Add(result.BatchSummaryCsvPath);
            if (result?.BatchResults != null)
            {
                foreach (var b in result.BatchResults)
                {
                    if (!string.IsNullOrEmpty(b?.OutputStepPath)) toDelete.Add(b.OutputStepPath);
                    if (!string.IsNullOrEmpty(b?.CalYbcJsonPath)) toDelete.Add(b.CalYbcJsonPath);
                    if (!string.IsNullOrEmpty(b?.YbcCsvPath)) toDelete.Add(b.YbcCsvPath);
                }
            }

            foreach (var path in toDelete)
            {
                try { if (File.Exists(path)) File.Delete(path); } catch { }
            }
        }

        private static void UpdateBatchProgress(Job job, int completed, int total, string currentItemName)
        {
            lock (job.Sync)
            {
                job.Cancellation.Token.ThrowIfCancellationRequested();
                job.BatchCompletedCount = completed;
                job.BatchTotalCount = total;
                job.CurrentBatchItemName = currentItemName;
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

        private static JobStatus Snapshot(Job job)
        {
            lock (job.Sync)
            {
                return new JobStatus
                {
                    JobId = job.Id,
                    InputSha256 = job.Request.InputSha256,
                    State = job.State,
                    BatchCompletedCount = job.BatchCompletedCount,
                    BatchTotalCount = job.BatchTotalCount,
                    CurrentBatchItemName = job.CurrentBatchItemName,
                    Error = job.Result?.Error
                };
            }
        }

        public void Dispose()
        {
            foreach (var job in jobs.Values) Cancel(job.Id);
            try { Task.WaitAll(jobs.Values.Select(x => x.Execution).Where(x => x != null).ToArray(), 5000); }
            catch (AggregateException error) { Console.Error.WriteLine(error.Message); }
            try
            {
                if (sessionCache.EntryCount > 0 || assemblyCache.EntryCount > 0)
                {
                    using (var session = new CadSession())
                        session.Run(() =>
                        {
                            sessionCache.Dispose();
                            assemblyCache.Dispose();
                        });
                }
                else
                {
                    sessionCache.Dispose();
                    assemblyCache.Dispose();
                }
            }
            catch (Exception error) { Console.Error.WriteLine(error.Message); }
        }

        private sealed class Job
        {
            internal readonly object Sync = new object();
            internal readonly CancellationTokenSource Cancellation = new CancellationTokenSource();
            internal readonly List<string> PublishedFiles = new List<string>();
            internal string Id;
            internal JobRequest Request;
            internal JobState State = JobState.Queued;
            internal int? BatchCompletedCount;
            internal int? BatchTotalCount;
            internal string CurrentBatchItemName;
            internal JobResult Result;
            internal Task Execution;
            internal JobArtifacts Artifacts;
        }
    }
}
