using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using Tube.Contracts;
using Tube.Domain;

namespace Tube.Cad
{
    public sealed class DatumPreviewExecution
    {
        public string Schema { get; internal set; }
        public double SourceLengthUnitToMm { get; internal set; }
        public SolidFacts ProcessingFacts { get; internal set; }
        public DatumSummaryDto Datum { get; internal set; }
        public CarrierSegmentSummary[] CarrierSegments { get; internal set; }
        public YbcRowDto[] YbcRows { get; internal set; }
        public PreviewArtifact SourcePreview { get; internal set; }
        public string[] Limitations { get; internal set; }
    }

    public sealed class StepRoundTripExecution
    {
        public bool StepExportCompleted { get; internal set; }
        public string OutputStepPath { get; internal set; }
        public string OutputStepSha256 { get; internal set; }
        public string CertificationStatus { get; internal set; }
        public double? ComposedErrorUpperBoundMm { get; internal set; }
        public int AdoptedFaceCount { get; internal set; }
        public int TotalEvaluatedFaceCount { get; internal set; }
        public string Schema { get; internal set; }
        public double SourceLengthUnitToMm { get; internal set; }
        public SolidFacts SourceFacts { get; internal set; }
        public SolidFacts ProcessingFacts { get; internal set; }
        public SolidFacts JoinedFacts { get; internal set; }
        public SolidFacts ReimportedFacts { get; internal set; }
        public DatumSummaryDto Datum { get; internal set; }
        public CarrierSegmentSummary[] CarrierSegments { get; internal set; }
        public YbcRowDto[] YbcRows { get; internal set; }
        public ErrorBudgetStageDto[] ErrorBudgetStages { get; internal set; }
        public PreviewArtifact SourcePreview { get; internal set; }
        public PreviewArtifact StraightPreview { get; internal set; }
        public NativeRepairReport[] FaceReports { get; internal set; }
        public GeometryVerification GeometryVerification { get; internal set; }
        public string[] Limitations { get; internal set; }
    }

    public static class StepRoundTripVerifier
    {
        public static DatumPreviewExecution PreviewDatum(
            string inputPath,
            string expectedInputSha256,
            string jobId,
            string startEndId = "A",
            double angularOffsetDegrees = 0.0,
            Action<JobState> onState = null,
            CancellationToken cancellation = default)
            => PreviewDatum(inputPath, expectedInputSha256, jobId, startEndId, angularOffsetDegrees, onState, cancellation, null);

        public static DatumPreviewExecution PreviewDatum(
            string inputPath,
            string expectedInputSha256,
            string jobId,
            string startEndId,
            double angularOffsetDegrees,
            Action<JobState> onState,
            CancellationToken cancellation,
            CadInputSessionCache sessionCache)
            => PreviewDatum(inputPath, expectedInputSha256, jobId, startEndId, angularOffsetDegrees, onState, cancellation, sessionCache, null, null, false);

        public static DatumPreviewExecution PreviewDatum(
            string inputPath,
            string expectedInputSha256,
            string jobId,
            string startEndId,
            double angularOffsetDegrees,
            Action<JobState> onState,
            CancellationToken cancellation,
            CadInputSessionCache sessionCache,
            AssemblySessionCache assemblyCache,
            int? assemblySolidIndex,
            bool forceTubeOverride = false,
            bool allowSolidCoreOuterSkin = false,
            double? assumedWallThicknessMm = null)
        {
            var fullInputPath = Path.GetFullPath(inputPath);
            VerifySourceHash(fullInputPath, expectedInputSha256);

            double angularOffsetRad = angularOffsetDegrees * Math.PI / 180.0;
            if (assemblySolidIndex.HasValue)
            {
                if (sessionCache == null || assemblyCache == null)
                    throw new ArgumentNullException(nameof(assemblyCache), "Assembly solid preview requires session caches.");

                var asmEntry = assemblyCache.GetOrInspect(fullInputPath, expectedInputSha256, onState, cancellation);
                int sIdx = assemblySolidIndex.Value;
                if (sIdx < 0 || sIdx >= asmEntry.Manifest.Items.Length)
                    throw new CadException("InvalidAssemblySolidIndex", "Selected solid index " + sIdx + " is out of range.");

                var itemMeta = asmEntry.Manifest.Items[sIdx];
                if (forceTubeOverride)
                {
                    if (itemMeta.Category == TubeCategories.SolidCoreTubeWarning)
                        throw new CadException("SolidCoreTubeUnsupported", "Solid-core rod '" + itemMeta.CleanPartName + "' has no inner bore (ID = 0); wall thickness t cannot be invented.");
                    if (!itemMeta.IsHollowTube)
                        asmEntry.PromoteForcedSolidAndRebuildBom(sIdx, cancellation);
                    itemMeta = asmEntry.Manifest.Items[sIdx];
                }
                else if (!itemMeta.IsHollowTube && !itemMeta.IsSolidCoreOrigin)
                {
                    throw new CadException("NonTubeSelected", "Solid '" + itemMeta.CleanPartName + "' is classified as " + itemMeta.Category + ". Right-click and choose 'Force Inspect as Tube' only for thick-walled hollow tubes.");
                }

                bool allowSolidCore = itemMeta.IsSolidCoreOrigin;
                var entry = sessionCache.GetOrImportAssemblySolid(
                    fullInputPath,
                    expectedInputSha256,
                    sIdx,
                    assemblyCache,
                    requireAuditedReference: false,
                    onState,
                    cancellation,
                    allowSolidCoreOuterSkin: allowSolidCore);
                cancellation.ThrowIfCancellationRequested();
                onState?.Invoke(JobState.Recognizing);

                var datum = DatumResolver.ResolveFromTerminals(
                    entry.Terminals,
                    entry.Policy,
                    expectedInputSha256,
                    startEndId,
                    angularOffsetRad);
                cancellation.ThrowIfCancellationRequested();

                var ybcSchedule = YbcAnalyzer.BuildSchedule(datum, entry.Policy);
                var datumDto = BuildDatumSummary(datum, angularOffsetDegrees, ybcSchedule);
                double? effectiveWall = assumedWallThicknessMm ?? (itemMeta.HasAssumedWall ? itemMeta.AssumedWallThicknessMm : null);
                if ((entry.Chain.InnerDiameterMm <= 0.0 || itemMeta.IsSolidCoreOrigin) && effectiveWall.HasValue)
                {
                    ValidateAssumedWallThickness(effectiveWall.Value, datumDto.OuterDiameterMm);
                    datumDto.InnerDiameterMm = effectiveWall.Value > 0.0
                        ? Math.Max(0.0, datumDto.OuterDiameterMm - 2.0 * effectiveWall.Value)
                        : 0.0;
                }

                var baseMesh = sessionCache.GetOrBuildSourceMesh(entry);
                var sourcePreview = PreviewMesher.MaterializeSourcePreview(baseMesh, jobId, expectedInputSha256, datum);
                VerifySourceHash(fullInputPath, expectedInputSha256);

                var limits = new List<string>(entry.BaseLimitations);
                if (entry.Chain.InnerDiameterMm <= 0.0 || itemMeta.IsSolidCoreOrigin)
                    limits.Add("SolidCoreCadInput_MissingInnerBore");
                limits.Add("PreviewDatumOnly_NoUnbendOrStepExport");
                limits.Add("PreviewMeshIsDisplayApproximationOnly");

                return new DatumPreviewExecution
                {
                    Schema = entry.Profile.Schema,
                    SourceLengthUnitToMm = entry.Profile.LengthUnitToMm,
                    ProcessingFacts = entry.ProcessingFacts,
                    Datum = datumDto,
                    CarrierSegments = BuildCarrierSummaries(datum),
                    YbcRows = YbcAnalyzer.ToDtos(ybcSchedule),
                    SourcePreview = sourcePreview,
                    Limitations = limits.ToArray()
                };
            }

            bool allowSingleSolidCore = allowSolidCoreOuterSkin || assumedWallThicknessMm.HasValue;
            if (sessionCache != null)
            {
                var entry = sessionCache.GetOrImport(
                    fullInputPath,
                    expectedInputSha256,
                    requireAuditedReference: false,
                    onState,
                    cancellation,
                    allowSolidCoreOuterSkin: allowSingleSolidCore);
                cancellation.ThrowIfCancellationRequested();
                onState?.Invoke(JobState.Recognizing);

                var datum = DatumResolver.ResolveFromTerminals(
                    entry.Terminals,
                    entry.Policy,
                    expectedInputSha256,
                    startEndId,
                    angularOffsetRad);
                cancellation.ThrowIfCancellationRequested();

                var ybcSchedule = YbcAnalyzer.BuildSchedule(datum, entry.Policy);
                var datumDto = BuildDatumSummary(datum, angularOffsetDegrees, ybcSchedule);
                if (entry.Chain.InnerDiameterMm <= 0.0 && assumedWallThicknessMm.HasValue)
                {
                    ValidateAssumedWallThickness(assumedWallThicknessMm.Value, datumDto.OuterDiameterMm);
                    datumDto.InnerDiameterMm = assumedWallThicknessMm.Value > 0.0
                        ? Math.Max(0.0, datumDto.OuterDiameterMm - 2.0 * assumedWallThicknessMm.Value)
                        : 0.0;
                }

                var baseMesh = sessionCache.GetOrBuildSourceMesh(entry);
                var sourcePreview = PreviewMesher.MaterializeSourcePreview(baseMesh, jobId, expectedInputSha256, datum);
                VerifySourceHash(fullInputPath, expectedInputSha256);

                var limits = new List<string>(entry.BaseLimitations);
                if (entry.Chain.InnerDiameterMm <= 0.0)
                    limits.Add("SolidCoreCadInput_MissingInnerBore");
                limits.Add("PreviewDatumOnly_NoUnbendOrStepExport");
                limits.Add("PreviewMeshIsDisplayApproximationOnly");

                return new DatumPreviewExecution
                {
                    Schema = entry.Profile.Schema,
                    SourceLengthUnitToMm = entry.Profile.LengthUnitToMm,
                    ProcessingFacts = entry.ProcessingFacts,
                    Datum = datumDto,
                    CarrierSegments = BuildCarrierSummaries(datum),
                    YbcRows = YbcAnalyzer.ToDtos(ybcSchedule),
                    SourcePreview = sourcePreview,
                    Limitations = limits.ToArray()
                };
            }

            onState?.Invoke(JobState.Importing);
            using (var imported = StepGateway.ImportForProcessing(fullInputPath, auditClosedReferences: false, cancellation: cancellation))
            {
                cancellation.ThrowIfCancellationRequested();
                VerifySourceHash(fullInputPath, expectedInputSha256);
                onState?.Invoke(JobState.Recognizing);

                var (policy, chain, topology) = ResolvePolicyAndCarrierOrOuterSkin(imported.Shape, imported.Facts, allowSingleSolidCore, cancellation);
                var scope = ScopeValidator.ValidateCore(imported.Shape, policy, chain, topology);
                var terminals = DatumResolver.ResolveTerminals(imported.Shape, scope, policy);
                var datum = DatumResolver.ResolveFromTerminals(
                    terminals,
                    policy,
                    expectedInputSha256,
                    startEndId,
                    angularOffsetRad);
                cancellation.ThrowIfCancellationRequested();

                var ybcSchedule = YbcAnalyzer.BuildSchedule(datum, policy);
                var datumDto = BuildDatumSummary(datum, angularOffsetDegrees, ybcSchedule);
                if (chain.InnerDiameterMm <= 0.0 && assumedWallThicknessMm.HasValue)
                {
                    ValidateAssumedWallThickness(assumedWallThicknessMm.Value, datumDto.OuterDiameterMm);
                    datumDto.InnerDiameterMm = assumedWallThicknessMm.Value > 0.0
                        ? Math.Max(0.0, datumDto.OuterDiameterMm - 2.0 * assumedWallThicknessMm.Value)
                        : 0.0;
                }

                var sourcePreview = PreviewMesher.BuildSourcePreview(imported.Shape, jobId, expectedInputSha256, datum);
                VerifySourceHash(fullInputPath, expectedInputSha256);
                var limits = new List<string>(imported.Limitations);
                if (chain.InnerDiameterMm <= 0.0)
                    limits.Add("SolidCoreCadInput_MissingInnerBore");
                limits.Add("PreviewDatumOnly_NoUnbendOrStepExport");
                limits.Add("PreviewMeshIsDisplayApproximationOnly");
                return new DatumPreviewExecution
                {
                    Schema = imported.Profile.Schema,
                    SourceLengthUnitToMm = imported.Profile.LengthUnitToMm,
                    ProcessingFacts = imported.Facts,
                    Datum = datumDto,
                    CarrierSegments = BuildCarrierSummaries(datum),
                    YbcRows = YbcAnalyzer.ToDtos(ybcSchedule),
                    SourcePreview = sourcePreview,
                    Limitations = limits.ToArray()
                };
            }
        }

        public static StepRoundTripExecution Execute(
            string inputPath,
            string expectedInputSha256,
            string outputDirectory,
            string jobId,
            string startEndId = "A",
            double angularOffsetDegrees = 0.0,
            bool auditClosedReferences = false,
            Action<JobState> onState = null,
            CancellationToken cancellation = default)
            => Execute(inputPath, expectedInputSha256, outputDirectory, jobId, startEndId, angularOffsetDegrees, auditClosedReferences, onState, cancellation, null);

        public static StepRoundTripExecution Execute(
            string inputPath,
            string expectedInputSha256,
            string outputDirectory,
            string jobId,
            string startEndId,
            double angularOffsetDegrees,
            bool auditClosedReferences,
            Action<JobState> onState,
            CancellationToken cancellation,
            CadInputSessionCache sessionCache)
            => Execute(inputPath, expectedInputSha256, outputDirectory, jobId, startEndId, angularOffsetDegrees, auditClosedReferences, onState, cancellation, sessionCache, skipSourcePreview: false);

        public static StepRoundTripExecution Execute(
            string inputPath,
            string expectedInputSha256,
            string outputDirectory,
            string jobId,
            string startEndId,
            double angularOffsetDegrees,
            bool auditClosedReferences,
            Action<JobState> onState,
            CancellationToken cancellation,
            CadInputSessionCache sessionCache,
            bool skipSourcePreview)
            => Execute(
                inputPath,
                expectedInputSha256,
                outputDirectory,
                jobId,
                startEndId,
                angularOffsetDegrees,
                auditClosedReferences,
                onState,
                cancellation,
                sessionCache,
                skipSourcePreview,
                assemblyCache: null,
                assemblySolidIndex: null,
                forceTubeOverride: false,
                customOutputStem: null);

        public static StepRoundTripExecution Execute(
            string inputPath,
            string expectedInputSha256,
            string outputDirectory,
            string jobId,
            string startEndId,
            double angularOffsetDegrees,
            bool auditClosedReferences,
            Action<JobState> onState,
            CancellationToken cancellation,
            CadInputSessionCache sessionCache,
            bool skipSourcePreview,
            AssemblySessionCache assemblyCache,
            int? assemblySolidIndex,
            bool forceTubeOverride = false,
            string customOutputStem = null,
            double? assumedWallThicknessMm = null)
        {
            if (string.IsNullOrWhiteSpace(outputDirectory) || !Path.IsPathFullyQualified(outputDirectory) || outputDirectory.StartsWith("\\\\", StringComparison.Ordinal))
                throw new CadException("InvalidOutputDirectory", "Output directory must be an absolute local directory.");
            if (!Guid.TryParseExact(jobId, "N", out _))
                throw new CadException("InvalidJobId", "Expected UUID-N job identity.");

            var fullInputPath = Path.GetFullPath(inputPath);
            var fullOutputDir = Path.GetFullPath(outputDirectory);
            VerifySourceHash(fullInputPath, expectedInputSha256);
            Directory.CreateDirectory(fullOutputDir);

            double angularOffsetRad = angularOffsetDegrees * Math.PI / 180.0;

            if (assemblySolidIndex.HasValue)
            {
                if (sessionCache == null || assemblyCache == null)
                    throw new ArgumentNullException(nameof(assemblyCache), "Assembly solid execution requires session caches.");

                var asmEntry = assemblyCache.GetOrInspect(fullInputPath, expectedInputSha256, onState, cancellation);
                int sIdx = assemblySolidIndex.Value;
                if (sIdx < 0 || sIdx >= asmEntry.Manifest.Items.Length)
                    throw new CadException("InvalidAssemblySolidIndex", "Selected solid index " + sIdx + " is out of range.");

                var itemMeta = asmEntry.Manifest.Items[sIdx];
                double? effectiveAssumedWall = assumedWallThicknessMm ?? (itemMeta.HasAssumedWall ? itemMeta.AssumedWallThicknessMm : null);
                if (itemMeta.IsSolidCoreOrigin && !effectiveAssumedWall.HasValue)
                    throw new CadException("SolidCoreTubeUnsupported", "Solid-core rod '" + itemMeta.CleanPartName + "' has no inner bore (ID = 0); wall thickness t cannot be invented.");

                if (!itemMeta.IsHollowTube && !itemMeta.IsSolidCoreOrigin)
                {
                    if (!forceTubeOverride)
                        throw new CadException("NonTubeSelected", "Solid '" + itemMeta.CleanPartName + "' is classified as " + itemMeta.Category + ".");
                    asmEntry.PromoteForcedSolidAndRebuildBom(sIdx, cancellation);
                }

                var entry = sessionCache.GetOrImportAssemblySolid(
                    fullInputPath,
                    expectedInputSha256,
                    sIdx,
                    assemblyCache,
                    requireAuditedReference: !itemMeta.IsSolidCoreOrigin && auditClosedReferences,
                    onState,
                    cancellation,
                    allowSolidCoreOuterSkin: itemMeta.IsSolidCoreOrigin);
                cancellation.ThrowIfCancellationRequested();
                VerifySourceHash(fullInputPath, expectedInputSha256);

                onState?.Invoke(JobState.Recognizing);
                var datum = DatumResolver.ResolveFromTerminals(
                    entry.Terminals,
                    entry.Policy,
                    expectedInputSha256,
                    startEndId,
                    angularOffsetRad);

                string stemToUse = !string.IsNullOrWhiteSpace(customOutputStem)
                    ? customOutputStem
                    : (asmEntry.Manifest.TotalSolidCount > 1 ? itemMeta.CleanPartName : null);

                using (var leased = entry.CheckoutIndependentCopy(!itemMeta.IsSolidCoreOrigin && auditClosedReferences))
                {
                    StepRoundTripExecution exec;
                    if (entry.Chain.InnerDiameterMm <= 0.0 || itemMeta.IsSolidCoreOrigin)
                    {
                        exec = SolidCoreUnbender.Execute(
                            fullInputPath,
                            expectedInputSha256,
                            fullOutputDir,
                            jobId,
                            startEndId,
                            angularOffsetDegrees,
                            leased.ShapeCopy,
                            entry.Profile,
                            entry.SourceFacts,
                            entry.ProcessingFacts,
                            entry.BaseLimitations,
                            entry.Policy,
                            datum,
                            skipSourcePreview
                                ? (Func<DatumResult, PreviewArtifact>)null
                                : d =>
                                {
                                    var baseMesh = sessionCache.GetOrBuildSourceMesh(entry);
                                    return PreviewMesher.MaterializeSourcePreview(baseMesh, jobId, expectedInputSha256, d);
                                },
                            stemToUse,
                            effectiveAssumedWall,
                            onState,
                            cancellation);
                    }
                    else
                    {
                        exec = ExecuteCore(
                            fullInputPath,
                            expectedInputSha256,
                            fullOutputDir,
                            jobId,
                            startEndId,
                            angularOffsetDegrees,
                            angularOffsetRad,
                            auditClosedReferences,
                            leased.ShapeCopy,
                            leased.ReferenceVerification,
                            entry.Profile,
                            entry.SourceFacts,
                            entry.ProcessingFacts,
                            entry.BaseLimitations,
                            entry.Policy,
                            datum,
                            skipSourcePreview
                                ? (Func<DatumResult, PreviewArtifact>)null
                                : d =>
                                {
                                    var baseMesh = sessionCache.GetOrBuildSourceMesh(entry);
                                    return PreviewMesher.MaterializeSourcePreview(baseMesh, jobId, expectedInputSha256, d);
                                },
                            stemToUse,
                            onState,
                            cancellation);
                    }

                    entry.VerifyMasterIntact();
                    return exec;
                }
            }

            if (sessionCache != null)
            {
                var entry = sessionCache.GetOrImport(
                    fullInputPath,
                    expectedInputSha256,
                    requireAuditedReference: !assumedWallThicknessMm.HasValue && auditClosedReferences,
                    onState,
                    cancellation,
                    allowSolidCoreOuterSkin: true);
                cancellation.ThrowIfCancellationRequested();
                VerifySourceHash(fullInputPath, expectedInputSha256);

                onState?.Invoke(JobState.Recognizing);
                var datum = DatumResolver.ResolveFromTerminals(
                    entry.Terminals,
                    entry.Policy,
                    expectedInputSha256,
                    startEndId,
                    angularOffsetRad);

                bool isSingleSolidCore = entry.Chain.InnerDiameterMm <= 0.0;
                using (var leased = entry.CheckoutIndependentCopy(!isSingleSolidCore && auditClosedReferences))
                {
                    StepRoundTripExecution exec;
                    if (isSingleSolidCore)
                    {
                        exec = SolidCoreUnbender.Execute(
                            fullInputPath,
                            expectedInputSha256,
                            fullOutputDir,
                            jobId,
                            startEndId,
                            angularOffsetDegrees,
                            leased.ShapeCopy,
                            entry.Profile,
                            entry.SourceFacts,
                            entry.ProcessingFacts,
                            entry.BaseLimitations,
                            entry.Policy,
                            datum,
                            skipSourcePreview
                                ? (Func<DatumResult, PreviewArtifact>)null
                                : d =>
                                {
                                    var baseMesh = sessionCache.GetOrBuildSourceMesh(entry);
                                    return PreviewMesher.MaterializeSourcePreview(baseMesh, jobId, expectedInputSha256, d);
                                },
                            customOutputStem,
                            assumedWallThicknessMm,
                            onState,
                            cancellation);
                    }
                    else
                    {
                        exec = ExecuteCore(
                            fullInputPath,
                            expectedInputSha256,
                            fullOutputDir,
                            jobId,
                            startEndId,
                            angularOffsetDegrees,
                            angularOffsetRad,
                            auditClosedReferences,
                            leased.ShapeCopy,
                            leased.ReferenceVerification,
                            entry.Profile,
                            entry.SourceFacts,
                            entry.ProcessingFacts,
                            entry.BaseLimitations,
                            entry.Policy,
                            datum,
                            skipSourcePreview
                                ? (Func<DatumResult, PreviewArtifact>)null
                                : d =>
                                {
                                    var baseMesh = sessionCache.GetOrBuildSourceMesh(entry);
                                    return PreviewMesher.MaterializeSourcePreview(baseMesh, jobId, expectedInputSha256, d);
                                },
                            customOutputStem,
                            onState,
                            cancellation);
                    }

                    entry.VerifyMasterIntact();
                    return exec;
                }
            }

            onState?.Invoke(JobState.Importing);
            using (var imported = StepGateway.ImportForProcessing(fullInputPath, auditClosedReferences: !assumedWallThicknessMm.HasValue && auditClosedReferences, cancellation: cancellation))
            {
                cancellation.ThrowIfCancellationRequested();
                VerifySourceHash(fullInputPath, expectedInputSha256);

                onState?.Invoke(JobState.Recognizing);
                var (policy, chain, topology) = ResolvePolicyAndCarrierOrOuterSkin(imported.Shape, imported.Facts, assumedWallThicknessMm.HasValue, cancellation);
                var scope = ScopeValidator.ValidateCore(imported.Shape, policy, chain, topology);
                var terminals = DatumResolver.ResolveTerminals(imported.Shape, scope, policy);
                var datum = DatumResolver.ResolveFromTerminals(
                    terminals,
                    policy,
                    expectedInputSha256,
                    startEndId,
                    angularOffsetRad);

                if (chain.InnerDiameterMm <= 0.0)
                {
                    return SolidCoreUnbender.Execute(
                        fullInputPath,
                        expectedInputSha256,
                        fullOutputDir,
                        jobId,
                        startEndId,
                        angularOffsetDegrees,
                        imported.Shape,
                        imported.Profile,
                        imported.SourceFacts,
                        imported.Facts,
                        imported.Limitations,
                        policy,
                        datum,
                        skipSourcePreview
                            ? (Func<DatumResult, PreviewArtifact>)null
                            : d => PreviewMesher.BuildSourcePreview(imported.Shape, jobId, expectedInputSha256, d),
                        customOutputStem,
                        assumedWallThicknessMm,
                        onState,
                        cancellation);
                }

                return ExecuteCore(
                    fullInputPath,
                    expectedInputSha256,
                    fullOutputDir,
                    jobId,
                    startEndId,
                    angularOffsetDegrees,
                    angularOffsetRad,
                    auditClosedReferences,
                    imported.Shape,
                    imported.ReferenceVerification,
                    imported.Profile,
                    imported.SourceFacts,
                    imported.Facts,
                    imported.Limitations,
                    policy,
                    datum,
                    skipSourcePreview
                        ? (Func<DatumResult, PreviewArtifact>)null
                        : d => PreviewMesher.BuildSourcePreview(imported.Shape, jobId, expectedInputSha256, d),
                    customOutputStem,
                    onState,
                    cancellation);
            }
        }

        private static StepRoundTripExecution ExecuteCore(
            string fullInputPath,
            string expectedInputSha256,
            string fullOutputDir,
            string jobId,
            string startEndId,
            double angularOffsetDegrees,
            double angularOffsetRad,
            bool auditClosedReferences,
            Macad.Occt.TopoDS_Shape processingShape,
            NormalizationReferenceVerification referenceVerification,
            StepDocument profile,
            SolidFacts sourceFacts,
            SolidFacts processingFacts,
            string[] baseLimitations,
            NumericalPolicy policy,
            DatumResult precomputedDatum,
            Func<DatumResult, PreviewArtifact> buildSourcePreview,
            string customOutputStem,
            Action<JobState> onState,
            CancellationToken cancellation)
        {
            onState?.Invoke(JobState.Processing);
            using (var pieces = TubeUnbender.UnbendCore(
                processingShape,
                policy,
                expectedInputSha256,
                startEndId,
                angularOffsetRad,
                precomputedDatum,
                processingFacts,
                cancellation))
            {
                cancellation.ThrowIfCancellationRequested();
                using (var joined = SolidAssembler.JoinCore(pieces, cancellation))
                {
                    cancellation.ThrowIfCancellationRequested();
                    onState?.Invoke(JobState.Validating);
                    var geometry = GeometryVerifier.Verify(joined, referenceVerification, cancellation);
                    if (geometry.Status == "Failed")
                    {
                        var failed = geometry.Metrics.First(m => m.Status == "Failed");
                        throw new CadException("BoundedGeometryFailed", failed.Region + ": " + (failed.Reason ?? failed.Method));
                    }

                    using (var repaired = RepairedSolidBuilder.Build(joined, Math.Min(0.005, policy.MaxWorkingLinearMm), cancellation))
                    {
                        cancellation.ThrowIfCancellationRequested();
                        onState?.Invoke(JobState.Exporting);

                        string stagingPath = Path.Combine(fullOutputDir, "tmp_" + jobId.Substring(0, 8) + ".step");
                        try
                        {
                            var exportedProfile = StepGateway.ExportVerified(repaired.Shape, repaired.VerificationFacts, stagingPath);
                            cancellation.ThrowIfCancellationRequested();

                            onState?.Invoke(JobState.RoundTripValidating);
                            SolidFacts reimportedFacts;
                            double translatorBound;
                            using (var reimported = StepGateway.ReimportVerifiedExport(stagingPath, exportedProfile, cancellation))
                            {
                                if (reimported.Profile.Schema != "CONFIG_CONTROL_DESIGN" || Math.Abs(reimported.Profile.LengthUnitToMm - 1.0) > 1e-12)
                                    throw new CadException("RoundTripProfileMismatch", "Re-imported STEP is not classic AP203 millimetres.");
                                reimportedFacts = reimported.Facts;
                                if (!reimportedFacts.Valid || !reimportedFacts.ExactValid || reimportedFacts.SolidCount != 1 || reimportedFacts.VolumeMm3 <= 0)
                                    throw new CadException("RoundTripInvalidSolid", "Re-imported straight STEP failed exact solid validation.");
                                double volRatio = reimportedFacts.VolumeMm3 / repaired.VerificationFacts.VolumeMm3;
                                if (Math.Abs(volRatio - 1.0) >= 0.001)
                                    throw new CadException("RoundTripVolumeDrift", "Re-imported straight STEP volume drifted beyond 0.1%.");

                                translatorBound = MeasureRoundTripBoundMm(repaired.Shape, reimported.Shape, reimportedFacts, exportedExactValid: repaired.VerificationFacts.ExactValid, cancellation: cancellation);
                            }

                            if (!double.IsFinite(translatorBound) || translatorBound < 0 || translatorBound > 0.005)
                                throw new CadException("RoundTripToleranceExceeded", FormattableString.Invariant($"P12 round-trip bound ({translatorBound:F6} mm) exceeded 0.005 mm working guard."));

                            var budgetMetrics = ErrorBudgetLedger.Verify(
                                joined,
                                referenceVerification,
                                translatorBound,
                                sourceFacts,
                                repaired.FaceReports).ToList();
                            var stageRows = budgetMetrics.Where(m => m.Region.StartsWith("budget/stage/", StringComparison.Ordinal)).ToList();
                            var composedRow = budgetMetrics.FirstOrDefault(m => m.Region == "budget/job-path");

                            string stageSummary = string.Join(", ", stageRows.Select(s => s.Region + "=" + (s.UpperBoundMm?.ToString("F6", CultureInfo.InvariantCulture) ?? "null")));
                            double finiteStageSum = stageRows.Where(s => s.UpperBoundMm.HasValue).Sum(s => s.UpperBoundMm.Value);
                            if (stageRows.Any(s => s.UpperBoundMm.HasValue && s.UpperBoundMm.Value > 0.05) || finiteStageSum > 0.05)
                                throw new CadException("ErrorBudgetExceeded", "Evaluated stage error bounds exceed 0.05 mm acceptance: " + stageSummary);
                            if (composedRow != null && composedRow.UpperBoundMm.HasValue && composedRow.UpperBoundMm.Value > 0.05)
                                throw new CadException("ErrorBudgetExceeded", "Composed 5-stage error budget exceeds 0.05 mm acceptance: " + stageSummary);

                            var stageDtos = stageRows.Select(s => new ErrorBudgetStageDto
                            {
                                StageId = s.Region.Substring("budget/stage/".Length),
                                UpperBoundMm = s.UpperBoundMm,
                                Status = s.UpperBoundMm.HasValue ? s.Status : (auditClosedReferences ? "Unresolved" : "SkippedInFastMode"),
                                Note = s.Reason ?? s.Method
                            }).ToArray();

                            int totalFaces = repaired.FaceReports.Length;
                            int adoptedFaces = repaired.FaceReports.Count(r => r.Complete);

                            string certStatus = composedRow != null && composedRow.UpperBoundMm.HasValue && adoptedFaces == totalFaces
                                ? "AnalyticalBudgetWithinTarget_ConditionalStepTransfer"
                                : (auditClosedReferences ? "PartialStageBounds_Unverified" : "FastMode_HomotopyAuditSkipped_Unverified");

                            cancellation.ThrowIfCancellationRequested();
                            var sourcePreview = buildSourcePreview != null ? buildSourcePreview(pieces.Datum) : null;
                            var straightPreview = PreviewMesher.BuildStraightPreview(repaired.Shape, jobId, expectedInputSha256, pieces.Datum);

                            cancellation.ThrowIfCancellationRequested();
                            VerifySourceHash(fullInputPath, expectedInputSha256);

                            string finalStepPath = AllocateUniqueOutputPath(fullOutputDir, fullInputPath, startEndId, angularOffsetDegrees, jobId, customOutputStem);
                            File.Move(stagingPath, finalStepPath, false);
                            string outputSha = ComputeSha256(finalStepPath);

                            VerifySourceHash(fullInputPath, expectedInputSha256);

                            var extraLimits = new List<string>(baseLimitations)
                            {
                                "StepParserEntityTransferConditionalOnAp203Preflight",
                                "PreviewMeshIsDisplayApproximationOnly"
                            };
                            if (adoptedFaces < totalFaces)
                                extraLimits.Add(string.Format(CultureInfo.InvariantCulture, "PartialFaceAdoption_{0}Of{1}", adoptedFaces, totalFaces));
                            if (composedRow == null || !composedRow.UpperBoundMm.HasValue)
                                extraLimits.Add("NormalizationHomotopyAuditSkippedInFastMode");

                            var ybcSchedule = YbcAnalyzer.BuildSchedule(pieces.Datum, policy);
                            return new StepRoundTripExecution
                            {
                                StepExportCompleted = true,
                                OutputStepPath = finalStepPath,
                                OutputStepSha256 = outputSha,
                                CertificationStatus = certStatus,
                                ComposedErrorUpperBoundMm = composedRow?.UpperBoundMm,
                                AdoptedFaceCount = adoptedFaces,
                                TotalEvaluatedFaceCount = totalFaces,
                                Schema = profile.Schema,
                                SourceLengthUnitToMm = profile.LengthUnitToMm,
                                SourceFacts = sourceFacts,
                                ProcessingFacts = processingFacts,
                                JoinedFacts = joined.VerifiedFacts ?? SolidInspector.Inspect(joined.Shape),
                                ReimportedFacts = reimportedFacts,
                                Datum = BuildDatumSummary(pieces.Datum, angularOffsetDegrees, ybcSchedule),
                                CarrierSegments = BuildCarrierSummaries(pieces.Datum),
                                YbcRows = YbcAnalyzer.ToDtos(ybcSchedule),
                                ErrorBudgetStages = stageDtos,
                                SourcePreview = sourcePreview,
                                StraightPreview = straightPreview,
                                FaceReports = repaired.FaceReports,
                                GeometryVerification = geometry,
                                Limitations = extraLimits.ToArray()
                            };
                        }
                        finally
                        {
                            if (File.Exists(stagingPath))
                            {
                                try { File.Delete(stagingPath); } catch { }
                            }
                        }
                    }
                }
            }
        }

        public static NumericalPolicy ResolvePolicy(ImportedStep imported, CancellationToken cancellation)
            => ResolvePolicyAndCarrier(imported.Shape, imported.Facts, cancellation).Policy;

        internal static (NumericalPolicy Policy, CarrierChain Chain, SurfaceTopologySnapshot Topology) ResolvePolicyAndCarrier(
            Macad.Occt.TopoDS_Shape shape,
            SolidFacts f,
            CancellationToken cancellation,
            bool allowSolidCoreOuterSkin = false)
        {
            var magnitude = new[] { f.MinX, f.MinY, f.MinZ, f.MaxX, f.MaxY, f.MaxZ }.Max(x => Math.Abs(x));
            var preextracted = CarrierObservationReader.Preextract(shape, f);
            var candidates = preextracted.Topology.Patches
                .Where(p => p.Support != null)
                .Select(p => 2 * p.Support.RadiusMm)
                .Distinct()
                .OrderBy(x => x)
                .ToArray();
            if (candidates.Length == 0 || candidates.Length > 64)
                throw new CadException("UnsupportedPolicyDiscovery", "OD discovery requires 1..64 distinct analytic radius candidates.");
            NumericalPolicy accepted = null;
            CarrierChain acceptedChain = null;
            double acceptedCandidateDiameter = double.NaN;
            Exception last = null;
            foreach (var diameter in candidates)
            {
                cancellation.ThrowIfCancellationRequested();
                NumericalPolicy candidate;
                try
                {
                    candidate = NumericalPolicy.Create(f.MaxToleranceMm, f.NativeLinearResolutionMm, magnitude, diameter);
                }
                catch (ArgumentOutOfRangeException error)
                {
                    throw new CadException("QualityFailure", "Source entity tolerance or coordinate magnitude exceeds the 0.005 mm working policy guard: " + error.Message, error);
                }
                CarrierChain chain;
                try { chain = CarrierRecognizer.RecognizeCore(preextracted, candidate); }
                catch (CadException error) { last = error; continue; }
                if (Math.Abs(chain.OuterDiameterMm - diameter) > candidate.RecognizeLinearMm) continue;
                if (accepted != null && Math.Abs(accepted.NominalOdMm - chain.OuterDiameterMm) > candidate.RecognizeLinearMm)
                    throw new CadException("AmbiguousCarrier", "Multiple OD policies admit different carriers.");
                try
                {
                    accepted = NumericalPolicy.Create(f.MaxToleranceMm, f.NativeLinearResolutionMm, magnitude, chain.OuterDiameterMm);
                }
                catch (ArgumentOutOfRangeException error)
                {
                    throw new CadException("QualityFailure", "Recognized carrier policy exceeds the 0.005 mm working guard: " + error.Message, error);
                }
                acceptedChain = chain;
                acceptedCandidateDiameter = diameter;
            }
            if (accepted == null)
            {
                if (allowSolidCoreOuterSkin)
                    return SolidCoreCarrierRecognizer.ResolvePolicyAndOuterCarrier(shape, preextracted, f, cancellation);
                throw new CadException("UnsupportedPolicyDiscovery", "No analytic OD candidate admits a self-consistent carrier policy. " + last?.Message);
            }
            if (accepted.NominalOdMm != acceptedCandidateDiameter)
                acceptedChain = CarrierRecognizer.RecognizeCore(preextracted, accepted);
            return (accepted, acceptedChain, preextracted.Topology);
        }

        internal static double MeasureRoundTripBoundMm(
            Macad.Occt.TopoDS_Shape exportedShape,
            Macad.Occt.TopoDS_Shape reimportedShape,
            SolidFacts reimportedFacts,
            bool exportedExactValid = false,
            CancellationToken cancellation = default)
        {
            if (exportedShape == null || reimportedShape == null || reimportedFacts == null)
                throw new ArgumentNullException();
            cancellation.ThrowIfCancellationRequested();

            double entityTol = reimportedFacts.MaxToleranceMm;
            double envelopeDelta = 0.0;
            bool hadIntervalBound = false;
            var axes = new[] { new Vec3(1, 0, 0), new Vec3(0, 1, 0), new Vec3(0, 0, 1) };

            try
            {
                var (expEncs, impEncs) = DirectionalBounds.ProjectAxesPair(
                    exportedShape,
                    firstPreverifiedExactValid: exportedExactValid,
                    reimportedShape,
                    secondPreverifiedExactValid: reimportedFacts.ExactValid,
                    Vec3.Zero,
                    axes,
                    cancellation: cancellation);
                for (int a = 0; a < axes.Length; a++)
                {
                    envelopeDelta = Math.Max(envelopeDelta, (expEncs[a].Minimum - impEncs[a].Minimum).AbsMax);
                    envelopeDelta = Math.Max(envelopeDelta, (expEncs[a].Maximum - impEncs[a].Maximum).AbsMax);
                }
                hadIntervalBound = true;
            }
            catch (BoundUnavailable)
            {
                hadIntervalBound = false;
            }

            if (!hadIntervalBound || (BoundInterval.Exact(entityTol) + BoundInterval.Exact(envelopeDelta)).Hi > 0.004)
            {
                double mag = new[]
                {
                    reimportedFacts.MinX, reimportedFacts.MinY, reimportedFacts.MinZ,
                    reimportedFacts.MaxX, reimportedFacts.MaxY, reimportedFacts.MaxZ
                }.Max(v => Math.Abs(v));
                var fallbackPolicy = NumericalPolicy.Create(
                    Math.Max(1e-7, Math.Min(0.00125, reimportedFacts.MaxToleranceMm)),
                    Math.Max(1e-7, reimportedFacts.NativeLinearResolutionMm),
                    Math.Max(10.0, mag),
                    34.0);
                double planeEnvelopeDelta = 0.0;
                foreach (var axis in axes)
                {
                    cancellation.ThrowIfCancellationRequested();
                    var frame = Frame.Initial(Vec3.Zero, axis, 0.0, fallbackPolicy);
                    var expRange = BoundedGeometry.Project(exportedShape, frame, fallbackPolicy);
                    var impRange = BoundedGeometry.Project(reimportedShape, frame, fallbackPolicy);
                    double pad = (BoundInterval.Exact(expRange.NumericalResolutionMm) + BoundInterval.Exact(impRange.NumericalResolutionMm)).Hi;
                    planeEnvelopeDelta = Math.Max(planeEnvelopeDelta, (BoundInterval.Exact(Math.Abs(expRange.MinMm - impRange.MinMm)) + BoundInterval.Exact(pad)).Hi);
                    planeEnvelopeDelta = Math.Max(planeEnvelopeDelta, (BoundInterval.Exact(Math.Abs(expRange.MaxMm - impRange.MaxMm)) + BoundInterval.Exact(pad)).Hi);
                }
                envelopeDelta = hadIntervalBound ? Math.Min(envelopeDelta, planeEnvelopeDelta) : planeEnvelopeDelta;
            }

            return (BoundInterval.Exact(entityTol) + BoundInterval.Exact(envelopeDelta)).Hi;
        }

        private static DatumSummaryDto BuildDatumSummary(DatumResult datum, double angularOffsetDegrees, YbcSchedule schedule) => new DatumSummaryDto
        {
            StartEndId = datum.StartEndId,
            AngularOffsetDegrees = angularOffsetDegrees,
            InitialBendRollDegrees = YbcAnalyzer.ComputeInitialBendRollDegrees(datum, schedule),
            HasLaserCutFeatures = YbcAnalyzer.DetectHasLaserCutFeatures(datum),
            OuterDiameterMm = datum.Scope.Chain.OuterDiameterMm,
            InnerDiameterMm = datum.Scope.Chain.InnerDiameterMm,
            DevelopedLengthMm = datum.TotalLengthMm,
            EndAX = datum.EndA.Marker.X,
            EndAY = datum.EndA.Marker.Y,
            EndAZ = datum.EndA.Marker.Z,
            EndBX = datum.EndB.Marker.X,
            EndBY = datum.EndB.Marker.Y,
            EndBZ = datum.EndB.Marker.Z
        };

        private static CarrierSegmentSummary[] BuildCarrierSummaries(DatumResult datum)
        {
            var chain = datum.Scope.Chain;
            var rows = new CarrierSegmentSummary[datum.Segments.Count];
            for (int i = 0; i < datum.Segments.Count; i++)
            {
                var dseg = datum.Segments[i];
                var cseg = chain.Segments[dseg.SourceSegmentIndex];
                rows[i] = new CarrierSegmentSummary
                {
                    PositionIndex = i + 1,
                    SourceSegmentIndex = dseg.SourceSegmentIndex,
                    Kind = dseg.Kind == CarrierSegmentKind.Line ? "Line" : "Arc",
                    LengthMm = dseg.LengthMm,
                    StartStationMm = dseg.StartStationMm,
                    EndStationMm = dseg.EndStationMm,
                    RadiusMm = cseg.RadiusMm,
                    AngleDegrees = cseg.SignedAngleRad.HasValue ? Math.Abs(cseg.SignedAngleRad.Value) * 180.0 / Math.PI : (double?)null
                };
            }
            return rows;
        }

        public static string SanitizeFileStem(string rawStem)
        {
            if (string.IsNullOrWhiteSpace(rawStem))
                return "tube";
            var invalid = Path.GetInvalidFileNameChars();
            var cleanChars = rawStem.Trim().Select(ch => invalid.Contains(ch) || ch == '/' || ch == '\\' ? '_' : ch).ToArray();
            string stem = new string(cleanChars).Trim(' ', '.');
            return string.IsNullOrWhiteSpace(stem) ? "tube" : stem;
        }

        public static bool EnsureAssumedWallOverridesApplied(
            string inputPath,
            string expectedInputSha256,
            IReadOnlyList<AssumedWallOverrideDto> assumedWallOverrides,
            AssemblySessionCache assemblyCache,
            CancellationToken cancellation = default)
        {
            if (assemblyCache == null)
                return false;

            var fullInputPath = Path.GetFullPath(inputPath);
            var asmEntry = assemblyCache.GetOrInspect(fullInputPath, expectedInputSha256, null, cancellation);
            return asmEntry.SyncAssumedWallOverridesAndRebuildBom(
                assumedWallOverrides ?? Array.Empty<AssumedWallOverrideDto>(),
                cancellation);
        }

        private static (NumericalPolicy Policy, CarrierChain Chain, SurfaceTopologySnapshot Topology) ResolvePolicyAndCarrierOrOuterSkin(
            Macad.Occt.TopoDS_Shape shape,
            SolidFacts facts,
            bool allowSolidCoreOuterSkin,
            CancellationToken cancellation)
            => ResolvePolicyAndCarrier(shape, facts, cancellation, allowSolidCoreOuterSkin);

        private static void ValidateAssumedWallThickness(double wallMm, double odMm)
        {
            if (!double.IsFinite(wallMm) || wallMm < 0.0)
                throw new CadException("InvalidAssumedWallThickness", "Assumed wall thickness t must be finite and non-negative.");
            if (wallMm > 0.0)
            {
                double ratio = odMm > 1e-9 ? wallMm / odMm : 0.0;
                if (ratio < 0.005 || ratio > 0.45)
                {
                    throw new CadException(
                        "InvalidAssumedWallThickness",
                        string.Format(
                            CultureInfo.InvariantCulture,
                            "Assumed wall thickness t = {0:0.###} mm on OD {1:0.###} mm gives t/OD = {2:0.000}, outside safe range [0.005, 0.45].",
                            wallMm,
                            odMm,
                            ratio));
                }
            }
        }

        public static void EnsureForcedOverridesPromoted(
            string inputPath,
            string expectedInputSha256,
            int[] forceOverrideSolidIndices,
            CadInputSessionCache sessionCache,
            AssemblySessionCache assemblyCache,
            CancellationToken cancellation = default)
        {
            if (forceOverrideSolidIndices == null || forceOverrideSolidIndices.Length == 0 || sessionCache == null || assemblyCache == null)
                return;

            var fullInputPath = Path.GetFullPath(inputPath);
            var asmEntry = assemblyCache.GetOrInspect(fullInputPath, expectedInputSha256, null, cancellation);
            var items = asmEntry.Manifest?.Items;
            if (items == null)
                return;

            for (int i = 0; i < forceOverrideSolidIndices.Length; i++)
            {
                cancellation.ThrowIfCancellationRequested();
                int idx = forceOverrideSolidIndices[i];
                if (idx < 0 || idx >= items.Length)
                    continue;
                var itemMeta = items[idx];
                if (itemMeta == null || itemMeta.IsHollowTube || itemMeta.Category == TubeCategories.SolidCoreTubeWarning)
                    continue;

                try
                {
                    asmEntry.PromoteForcedSolidAndRebuildBom(idx, cancellation);
                }
                catch (CadException)
                {
                    // Leave genuinely non-tubular or invalid solids unpromoted; explicit execution on that target will report the exact CadException.
                }
            }
        }

        private static string AllocateUniqueOutputPath(string outputDir, string sourcePath, string startEndId, double offsetDeg, string jobId, string customOutputStem = null)
        {
            string rawStem = !string.IsNullOrWhiteSpace(customOutputStem)
                ? customOutputStem
                : Path.GetFileNameWithoutExtension(sourcePath);
            string stem = SanitizeFileStem(rawStem);
            string offsetTag = Math.Round(offsetDeg, 3).ToString("0.###", CultureInfo.InvariantCulture).Replace('-', 'm').Replace('.', 'p');
            string baseName = string.Format(CultureInfo.InvariantCulture, "{0}_straight_{1}_deg{2}", stem, startEndId, offsetTag);

            string firstCandidate = Path.GetFullPath(Path.Combine(outputDir, baseName + ".step"));
            if (!File.Exists(firstCandidate) && !Directory.Exists(firstCandidate) &&
                !string.Equals(firstCandidate, sourcePath, StringComparison.OrdinalIgnoreCase))
                return firstCandidate;

            for (int suffix = 1; suffix <= 10000; suffix++)
            {
                string tag = suffix == 1 ? jobId.Substring(0, 8) : jobId.Substring(0, 8) + "_" + suffix.ToString(CultureInfo.InvariantCulture);
                string candidate = Path.GetFullPath(Path.Combine(outputDir, baseName + "_" + tag + ".step"));
                if (!File.Exists(candidate) && !Directory.Exists(candidate) &&
                    !string.Equals(candidate, sourcePath, StringComparison.OrdinalIgnoreCase))
                    return candidate;
            }
            throw new CadException("OutputExists", "Unable to allocate a unique output STEP filename.");
        }

        private static void VerifySourceHash(string path, string expectedSha256)
        {
            if (string.IsNullOrEmpty(expectedSha256) || expectedSha256.Length != 64)
                throw new CadException("InvalidInputHash", "Expected 64-character SHA-256 input identity.");
            var actual = ComputeSha256(path);
            if (!string.Equals(actual, expectedSha256, StringComparison.OrdinalIgnoreCase))
                throw new CadException("InputHashMismatch", "Source STEP no longer matches the submitted SHA-256 identity.");
        }

        private static string ComputeSha256(string path)
        {
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
                return Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
        }
    }
}
