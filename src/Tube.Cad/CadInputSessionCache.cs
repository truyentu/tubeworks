using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Threading;
using Macad.Occt;
using Tube.Contracts;
using Tube.Domain;

namespace Tube.Cad
{
    internal sealed class CheckedOutProcessingInput : IDisposable
    {
        public TopoDS_Shape ShapeCopy { get; private set; }
        public NormalizationReferenceVerification ReferenceVerification { get; }
        public PcurveNormalizationReport NormalizationReport { get; }

        internal CheckedOutProcessingInput(
            TopoDS_Shape shapeCopy,
            NormalizationReferenceVerification referenceVerification,
            PcurveNormalizationReport normalizationReport)
        {
            ShapeCopy = shapeCopy;
            ReferenceVerification = referenceVerification;
            NormalizationReport = normalizationReport;
        }

        public void Dispose()
        {
            ShapeCopy?.Dispose();
            ShapeCopy = null;
        }
    }

    /// <summary>
    /// Per-worker session cache keyed strictly by verified (64-char lowercase SHA-256, SolidIndex ?? -1).
    /// Must only be accessed inside CadSession.Run. Never exposes its master TopoDS_Shape directly:
    /// every processing consumer receives an isolated BRepBuilderAPI_Copy with verified master fingerprint.
    /// </summary>
    public sealed class CadInputSessionCache : IDisposable
    {
        private readonly struct CacheKey : IEquatable<CacheKey>
        {
            public readonly string InputSha256;
            public readonly int SolidIndex;

            public CacheKey(string inputSha256, int? solidIndex)
            {
                InputSha256 = (inputSha256 ?? string.Empty).ToLowerInvariant();
                SolidIndex = solidIndex ?? -1;
            }

            public bool Equals(CacheKey other) =>
                SolidIndex == other.SolidIndex &&
                string.Equals(InputSha256, other.InputSha256, StringComparison.OrdinalIgnoreCase);

            public override bool Equals(object obj) => obj is CacheKey other && Equals(other);

            public override int GetHashCode() =>
                HashCode.Combine(StringComparer.OrdinalIgnoreCase.GetHashCode(InputSha256), SolidIndex);
        }

        internal sealed class CachedEntry : IDisposable
        {
            public string InputSha256 { get; }
            public int? SolidIndex { get; }
            public StepDocument Profile { get; }
            public SolidFacts SourceFacts { get; }
            public SolidFacts ProcessingFacts { get; }
            public string MasterProcessingFingerprint { get; }
            public PcurveNormalizationReport FastNormalization { get; }
            public NormalizationReferenceVerification FastReferenceVerification { get; }
            public PcurveNormalizationReport AuditedNormalization { get; internal set; }
            public NormalizationReferenceVerification AuditedReferenceVerification { get; internal set; }
            public string[] BaseLimitations { get; }
            public NumericalPolicy Policy { get; }
            public CarrierChain Chain { get; }
            public SurfaceTopologySnapshot Topology { get; }
            public ScopeResult Scope { get; }
            public DatumTerminals Terminals { get; }

            internal TopoDS_Shape MasterProcessingShape;
            internal TopoDS_Shape RawSourceShapeForAudit;
            internal CachedSourceMesh BaseSourceMesh;
            private bool disposed;

            internal CachedEntry(
                string inputSha256,
                int? solidIndex,
                StepDocument profile,
                SolidFacts sourceFacts,
                SolidFacts processingFacts,
                TopoDS_Shape masterProcessingShape,
                string masterProcessingFingerprint,
                TopoDS_Shape rawSourceShapeForAudit,
                PcurveNormalizationReport fastNormalization,
                NormalizationReferenceVerification fastReference,
                PcurveNormalizationReport auditedNormalization,
                NormalizationReferenceVerification auditedReference,
                string[] baseLimitations,
                NumericalPolicy policy,
                CarrierChain chain,
                SurfaceTopologySnapshot topology,
                ScopeResult scope,
                DatumTerminals terminals)
            {
                InputSha256 = inputSha256;
                SolidIndex = solidIndex;
                Profile = profile;
                SourceFacts = sourceFacts;
                ProcessingFacts = processingFacts;
                MasterProcessingShape = masterProcessingShape;
                MasterProcessingFingerprint = masterProcessingFingerprint;
                RawSourceShapeForAudit = rawSourceShapeForAudit;
                FastNormalization = fastNormalization;
                FastReferenceVerification = fastReference;
                AuditedNormalization = auditedNormalization;
                AuditedReferenceVerification = auditedReference;
                BaseLimitations = baseLimitations;
                Policy = policy;
                Chain = chain;
                Topology = topology;
                Scope = scope;
                Terminals = terminals;
            }

            internal void VerifyMasterIntact()
            {
                if (disposed || MasterProcessingShape == null || MasterProcessingShape.IsNull())
                    throw new ObjectDisposedException(nameof(CachedEntry));
                string currentFp = PartitionTopology.Fingerprint(MasterProcessingShape);
                if (!string.Equals(currentFp, MasterProcessingFingerprint, StringComparison.Ordinal))
                    throw new CadException("CacheIntegrityFailure", "Cached master B-rep fingerprint changed unexpectedly.");
            }

            internal CheckedOutProcessingInput CheckoutIndependentCopy(bool auditClosedReferences)
            {
                VerifyMasterIntact();
                using (var copier = new BRepBuilderAPI_Copy(MasterProcessingShape, true, false))
                {
                    if (!copier.IsDone())
                        throw new CadException("CacheCopyFailed", "Independent BRepBuilderAPI_Copy from session cache failed.");
                    var copy = copier.Shape();
                    try
                    {
                        string copyFp = PartitionTopology.Fingerprint(copy);
                        var baseRef = auditClosedReferences ? AuditedReferenceVerification : FastReferenceVerification;
                        var boundRef = baseRef?.RebindProcessingFingerprint(copyFp);
                        var normReport = auditClosedReferences ? AuditedNormalization : FastNormalization;
                        return new CheckedOutProcessingInput(copy, boundRef, normReport);
                    }
                    catch
                    {
                        copy?.Dispose();
                        throw;
                    }
                }
            }

            public void Dispose()
            {
                if (disposed) return;
                disposed = true;
                RawSourceShapeForAudit?.Dispose();
                RawSourceShapeForAudit = null;
                MasterProcessingShape?.Dispose();
                MasterProcessingShape = null;
                BaseSourceMesh = null;
            }
        }

        private readonly int maxEntries;
        private readonly Dictionary<CacheKey, CachedEntry> entries = new Dictionary<CacheKey, CachedEntry>();
        private readonly List<CacheKey> lruOrder = new List<CacheKey>();
        private bool disposed;

        public int MaxEntries => maxEntries;
        public int EntryCount => entries.Count;
        public int HitCount { get; private set; }
        public int MissCount { get; private set; }
        public int AuditUpgradeCount { get; private set; }
        public int SourceMeshHitCount { get; private set; }
        public int SourceMeshBuildCount { get; private set; }
        public Action BeforeCacheImportHookForTesting { get; set; }

        public CadInputSessionCache(int maxEntries = 32)
        {
            if (maxEntries < 1 || maxEntries > 64)
                throw new ArgumentOutOfRangeException(nameof(maxEntries));
            this.maxEntries = maxEntries;
        }

        public bool Contains(string inputSha256) => Contains(inputSha256, null);

        public bool Contains(string inputSha256, int? solidIndex) =>
            !string.IsNullOrEmpty(inputSha256) && entries.ContainsKey(new CacheKey(inputSha256, solidIndex));

        public string GetMasterFingerprintForTesting(string inputSha256) => GetMasterFingerprintForTesting(inputSha256, null);

        public string GetMasterFingerprintForTesting(string inputSha256, int? solidIndex)
        {
            if (!entries.TryGetValue(new CacheKey(inputSha256, solidIndex), out var entry))
                return null;
            entry.VerifyMasterIntact();
            return entry.MasterProcessingFingerprint;
        }

        internal CachedEntry GetOrImport(
            string fullInputPath,
            string verifiedSha256,
            bool requireAuditedReference,
            Action<JobState> onState,
            CancellationToken cancellation,
            bool allowSolidCoreOuterSkin = false)
        {
            if (disposed) throw new ObjectDisposedException(nameof(CadInputSessionCache));
            string shaLower = verifiedSha256.ToLowerInvariant();
            var key = new CacheKey(shaLower, null);

            if (entries.TryGetValue(key, out var existing))
            {
                existing.VerifyMasterIntact();
                TouchLru(key);
                HitCount++;

                if (requireAuditedReference && existing.AuditedReferenceVerification == null)
                {
                    onState?.Invoke(JobState.Importing);
                    UpgradeToAudited(existing, fullInputPath, cancellation);
                }
                return existing;
            }

            MissCount++;
            onState?.Invoke(JobState.Importing);
            cancellation.ThrowIfCancellationRequested();
            BeforeCacheImportHookForTesting?.Invoke();

            ImportedStep rawImported;
            using (OpenReadLockedVerifiedStream(fullInputPath, shaLower))
            {
                rawImported = StepGateway.Import(fullInputPath);
            }
            try
            {
                var rawShape = rawImported.Shape;
                rawImported.Shape = null;
                return PopulateAndCommitEntry(
                    key,
                    shaLower,
                    solidIndex: null,
                    fullInputPath,
                    rawImported.Profile,
                    rawShape,
                    rawImported.SourceFacts,
                    rawImported.ReferenceVerification,
                    rawImported.Limitations,
                    requireAuditedReference,
                    retainRawForAuditInRam: false,
                    allowSolidCoreOuterSkin,
                    onState,
                    cancellation);
            }
            finally
            {
                rawImported.Dispose();
            }
        }

        internal CachedEntry GetOrImportAssemblySolid(
            string fullInputPath,
            string verifiedSha256,
            int solidIndex,
            AssemblySessionCache assemblyCache,
            bool requireAuditedReference,
            Action<JobState> onState,
            CancellationToken cancellation,
            bool allowSolidCoreOuterSkin = false)
        {
            if (disposed) throw new ObjectDisposedException(nameof(CadInputSessionCache));
            if (assemblyCache == null) throw new ArgumentNullException(nameof(assemblyCache));
            if (solidIndex < 0) throw new ArgumentOutOfRangeException(nameof(solidIndex));

            string shaLower = verifiedSha256.ToLowerInvariant();
            var key = new CacheKey(shaLower, solidIndex);

            if (entries.TryGetValue(key, out var existing))
            {
                VerifyFileSha256Exact(fullInputPath, shaLower);
                existing.VerifyMasterIntact();
                TouchLru(key);
                HitCount++;

                if (requireAuditedReference && existing.AuditedReferenceVerification == null)
                {
                    onState?.Invoke(JobState.Importing);
                    UpgradeToAudited(existing, fullInputPath, cancellation);
                }
                return existing;
            }

            MissCount++;
            cancellation.ThrowIfCancellationRequested();
            BeforeCacheImportHookForTesting?.Invoke();

            var asmEntry = assemblyCache.GetOrInspect(fullInputPath, shaLower, onState, cancellation);
            var rawShape = asmEntry.CheckoutSolidCopy(solidIndex);
            SolidFacts sourceFacts;
            NormalizationReferenceVerification identRef;
            string[] baseLimits;
            try
            {
                sourceFacts = SolidInspector.Inspect(rawShape);
                if (!sourceFacts.Valid || sourceFacts.SolidCount != 1 || sourceFacts.VolumeMm3 <= 0)
                    throw new CadException("InvalidSolid", "Selected assembly solid is invalid, open or has non-positive volume.");

                identRef = NormalizationReferenceVerification.Identity(rawShape);
                baseLimits = sourceFacts.ExactValid
                    ? new[] { "ImporterTransferAndHealingDiagnosticsUnavailable", "SmokeInspectionIsNotDeviationCertification" }
                    : new[] { "ImporterTransferAndHealingDiagnosticsUnavailable", "SmokeInspectionIsNotDeviationCertification", "ExactBRepValidationFailed" };
            }
            catch
            {
                rawShape?.Dispose();
                throw;
            }

            return PopulateAndCommitEntry(
                key,
                shaLower,
                solidIndex,
                fullInputPath,
                asmEntry.Document,
                rawShape,
                sourceFacts,
                identRef,
                baseLimits,
                requireAuditedReference,
                retainRawForAuditInRam: true,
                allowSolidCoreOuterSkin,
                onState,
                cancellation);
        }

        private CachedEntry PopulateAndCommitEntry(
            CacheKey key,
            string shaLower,
            int? solidIndex,
            string fullInputPath,
            StepDocument profile,
            TopoDS_Shape ownedRawShape,
            SolidFacts sourceFacts,
            NormalizationReferenceVerification rawIdentityReference,
            string[] initialLimitations,
            bool requireAuditedReference,
            bool retainRawForAuditInRam,
            bool allowSolidCoreOuterSkin,
            Action<JobState> onState,
            CancellationToken cancellation)
        {
            TopoDS_Shape masterProcShape = null;
            TopoDS_Shape rawRetainedShape = null;
            try
            {
                cancellation.ThrowIfCancellationRequested();
                SolidFacts procFacts;
                PcurveNormalizationReport fastNorm = null;
                NormalizationReferenceVerification fastRef;
                PcurveNormalizationReport audNorm = null;
                NormalizationReferenceVerification audRef = null;
                string[] baseLimits;

                if (sourceFacts.ExactValid)
                {
                    masterProcShape = ownedRawShape;
                    ownedRawShape = null;
                    procFacts = sourceFacts;
                    fastRef = rawIdentityReference;
                    audRef = rawIdentityReference;
                    baseLimits = initialLimitations;
                }
                else
                {
                    if (requireAuditedReference)
                    {
                        using (var normAud = PcurveNormalizer.NormalizeCore(ownedRawShape, sourceFacts, auditClosedReferences: true, cancellation: cancellation))
                        {
                            masterProcShape = normAud.DetachShape();
                            procFacts = normAud.Report.NormalizedFacts;
                            audNorm = normAud.Report;
                            audRef = normAud.Report.ReferenceVerification;
                        }
                        fastRef = audRef.WithoutClosedReferenceAudit(audRef.ProcessingFingerprint);
                        fastNorm = CloneReportWithReference(audNorm, fastRef);
                        ownedRawShape.Dispose();
                        ownedRawShape = null;
                    }
                    else
                    {
                        using (var normFast = PcurveNormalizer.NormalizeCore(ownedRawShape, sourceFacts, auditClosedReferences: false, cancellation: cancellation))
                        {
                            masterProcShape = normFast.DetachShape();
                            procFacts = normFast.Report.NormalizedFacts;
                            fastNorm = normFast.Report;
                            fastRef = normFast.Report.ReferenceVerification;
                        }
                        if (retainRawForAuditInRam)
                        {
                            rawRetainedShape = ownedRawShape;
                            ownedRawShape = null;
                        }
                        else
                        {
                            ownedRawShape.Dispose();
                            ownedRawShape = null;
                        }
                    }

                    var lims = new List<string>(initialLimitations)
                    {
                        "ExplicitPcurveNormalizationApplied",
                        "NormalizedGeometryBoundUnverified"
                    };
                    baseLimits = lims.ToArray();
                }

                cancellation.ThrowIfCancellationRequested();
                onState?.Invoke(JobState.Recognizing);

                var (policy, chain, topology) = StepRoundTripVerifier.ResolvePolicyAndCarrier(
                    masterProcShape,
                    procFacts,
                    cancellation,
                    allowSolidCoreOuterSkin);
                var scope = ScopeValidator.ValidateCore(masterProcShape, policy, chain, topology);
                var terminals = DatumResolver.ResolveTerminals(masterProcShape, scope, policy);
                string masterFp = PartitionTopology.Fingerprint(masterProcShape);
                fastRef = fastRef?.RebindProcessingFingerprint(masterFp);
                audRef = audRef?.RebindProcessingFingerprint(masterFp);

                VerifyFileSha256Exact(fullInputPath, shaLower);

                var created = new CachedEntry(
                    shaLower,
                    solidIndex,
                    profile,
                    sourceFacts,
                    procFacts,
                    masterProcShape,
                    masterFp,
                    rawRetainedShape,
                    fastNorm,
                    fastRef,
                    audNorm,
                    audRef,
                    baseLimits,
                    policy,
                    chain,
                    topology,
                    scope,
                    terminals);

                masterProcShape = null;
                rawRetainedShape = null;

                EvictIfNeeded();
                entries[key] = created;
                lruOrder.Add(key);
                return created;
            }
            finally
            {
                ownedRawShape?.Dispose();
                masterProcShape?.Dispose();
                rawRetainedShape?.Dispose();
            }
        }

        internal CachedSourceMesh GetOrBuildSourceMesh(CachedEntry entry)
        {
            if (entry.BaseSourceMesh != null)
            {
                SourceMeshHitCount++;
                return entry.BaseSourceMesh;
            }
            entry.VerifyMasterIntact();
            var mesh = PreviewMesher.BuildBaseSourceMesh(entry.MasterProcessingShape, entry.Scope);
            entry.VerifyMasterIntact();
            entry.BaseSourceMesh = mesh;
            SourceMeshBuildCount++;
            return mesh;
        }

        private void UpgradeToAudited(CachedEntry entry, string fullInputPath, CancellationToken cancellation)
        {
            TopoDS_Shape tempRaw = null;
            try
            {
                BeforeCacheImportHookForTesting?.Invoke();
                VerifyFileSha256Exact(fullInputPath, entry.InputSha256);

                TopoDS_Shape rawToUse = entry.RawSourceShapeForAudit;
                if (rawToUse == null || rawToUse.IsNull())
                {
                    if (entry.SolidIndex.HasValue)
                        throw new CadException("CacheIntegrityFailure", "Retained raw assembly solid shape for audit is unavailable.");

                    ImportedStep reimp;
                    using (OpenReadLockedVerifiedStream(fullInputPath, entry.InputSha256))
                    {
                        reimp = StepGateway.Import(fullInputPath);
                    }
                    if (reimp.SourceFacts.SolidCount != entry.SourceFacts.SolidCount ||
                        reimp.SourceFacts.FaceCount != entry.SourceFacts.FaceCount)
                    {
                        reimp.Dispose();
                        throw new CadException("InputHashMismatch", "Re-imported source topology differs from cached input identity.");
                    }
                    tempRaw = reimp.Shape;
                    reimp.Shape = null;
                    reimp.Dispose();
                    rawToUse = tempRaw;
                }

                using (var audited = PcurveNormalizer.NormalizeCore(rawToUse, entry.SourceFacts, auditClosedReferences: true, cancellation: cancellation))
                {
                    if (entry.FastReferenceVerification != null &&
                        !string.Equals(audited.Report.ReferenceVerification.SourceFingerprint, entry.FastReferenceVerification.SourceFingerprint, StringComparison.Ordinal))
                    {
                        throw new CadException("InputHashMismatch", "Re-imported raw B-rep fingerprint does not match cached input identity.");
                    }
                    VerifyFileSha256Exact(fullInputPath, entry.InputSha256);
                    entry.AuditedNormalization = audited.Report;
                    entry.AuditedReferenceVerification = audited.Report.ReferenceVerification.RebindProcessingFingerprint(entry.MasterProcessingFingerprint);
                }

                entry.RawSourceShapeForAudit?.Dispose();
                entry.RawSourceShapeForAudit = null;
                AuditUpgradeCount++;
            }
            finally
            {
                tempRaw?.Dispose();
            }
        }

        private static PcurveNormalizationReport CloneReportWithReference(PcurveNormalizationReport src, NormalizationReferenceVerification reference)
        {
            var clone = new PcurveNormalizationReport
            {
                WorkingGuardMm = src.WorkingGuardMm,
                SourceFacts = src.SourceFacts,
                NormalizedFacts = src.NormalizedFacts,
                PcurveRebuilds = src.PcurveRebuilds,
                ToleranceUpdateOccurrences = src.ToleranceUpdateOccurrences,
                MaximumDeviationBeforeMm = src.MaximumDeviationBeforeMm,
                MaximumDeviationAfterMm = src.MaximumDeviationAfterMm,
                ReferenceVerification = reference
            };
            clone.Adjustments.AddRange(src.Adjustments);
            return clone;
        }

        private static FileStream OpenReadLockedVerifiedStream(string fullInputPath, string expectedSha256)
        {
            var stream = new FileStream(fullInputPath, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, FileOptions.SequentialScan);
            try
            {
                var actual = Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
                if (!string.Equals(actual, expectedSha256, StringComparison.OrdinalIgnoreCase))
                    throw new CadException("InputHashMismatch", "Source STEP no longer matches the submitted SHA-256 identity.");
                stream.Position = 0;
                return stream;
            }
            catch
            {
                stream.Dispose();
                throw;
            }
        }

        private static void VerifyFileSha256Exact(string fullInputPath, string expectedSha256)
        {
            using (var s = OpenReadLockedVerifiedStream(fullInputPath, expectedSha256))
            {
            }
        }

        private void TouchLru(CacheKey key)
        {
            int idx = lruOrder.IndexOf(key);
            if (idx >= 0 && idx != lruOrder.Count - 1)
            {
                lruOrder.RemoveAt(idx);
                lruOrder.Add(key);
            }
        }

        private void EvictIfNeeded()
        {
            while (entries.Count >= maxEntries && lruOrder.Count > 0)
            {
                var oldest = lruOrder[0];
                lruOrder.RemoveAt(0);
                if (entries.TryGetValue(oldest, out var evicted))
                {
                    entries.Remove(oldest);
                    evicted.Dispose();
                }
            }
        }

        public void Clear()
        {
            foreach (var entry in entries.Values)
                entry.Dispose();
            entries.Clear();
            lruOrder.Clear();
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            Clear();
        }
    }
}
