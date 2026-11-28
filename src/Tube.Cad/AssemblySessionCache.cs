using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using Macad.Occt;
using Tube.Contracts;

namespace Tube.Cad
{
    public sealed class CachedAssemblyContextMesh
    {
        public double[] Positions { get; }
        public double[] Normals { get; }
        public int[] TriangleIndices { get; }
        public int[] TriangleSolidIndices { get; }
        public PreviewVec3 BoundsMin { get; }
        public PreviewVec3 BoundsMax { get; }
        public int SelectableTubeTriangleCount { get; }
        public int GhostNonTubeTriangleCount { get; }

        internal CachedAssemblyContextMesh(
            double[] positions,
            double[] normals,
            int[] triangleIndices,
            int[] triangleSolidIndices,
            PreviewVec3 boundsMin,
            PreviewVec3 boundsMax,
            int selectableTubeTriangleCount,
            int ghostNonTubeTriangleCount)
        {
            Positions = positions;
            Normals = normals;
            TriangleIndices = triangleIndices;
            TriangleSolidIndices = triangleSolidIndices;
            BoundsMin = boundsMin;
            BoundsMax = boundsMax;
            SelectableTubeTriangleCount = selectableTubeTriangleCount;
            GhostNonTubeTriangleCount = ghostNonTubeTriangleCount;
        }
    }

    public sealed class AssemblySessionCache : IDisposable
    {
        public sealed class CachedAssemblyEntry : IDisposable
        {
            public string InputSha256 { get; }
            public string SourcePath { get; }
            public StepDocument Document { get; }
            public StepAssemblyProfile Profile { get; }
            public IReadOnlyList<ExtractedAssemblySolid> Solids { get; private set; }
            internal TubeClassificationResult[] Classifications { get; }
            private readonly TubeClassificationResult[] coldClassifications;
            public AssemblyManifestDto Manifest { get; }
            public CachedAssemblyContextMesh BaseContextMesh { get; internal set; }
            private bool disposed;

            internal CachedAssemblyEntry(
                string inputSha256,
                string sourcePath,
                StepDocument document,
                StepAssemblyProfile profile,
                IReadOnlyList<ExtractedAssemblySolid> solids,
                TubeClassificationResult[] classifications,
                AssemblyManifestDto manifest)
            {
                InputSha256 = inputSha256;
                SourcePath = sourcePath;
                Document = document;
                Profile = profile;
                Solids = solids;
                Classifications = classifications;
                coldClassifications = classifications.Select(c => c.CloneSnapshot()).ToArray();
                Manifest = manifest;
            }

            internal bool SyncAssumedWallOverridesAndRebuildBom(
                IReadOnlyList<AssumedWallOverrideDto> overrides,
                CancellationToken cancellation = default)
            {
                if (disposed || Solids == null || Classifications == null || Manifest?.Items == null)
                    throw new ObjectDisposedException(nameof(CachedAssemblyEntry));

                var desired = new Dictionary<int, double>();
                if (overrides != null)
                {
                    for (int i = 0; i < overrides.Count; i++)
                    {
                        var ov = overrides[i];
                        if (ov == null) continue;
                        if (ov.SolidIndex < 0 || ov.SolidIndex >= Solids.Count)
                            throw new CadException("InvalidAssemblySolidIndex", "Assumed wall solid index " + ov.SolidIndex + " is out of range.");

                        var cold = coldClassifications[ov.SolidIndex];
                        if (!cold.IsSolidCoreOrigin)
                        {
                            throw new CadException(
                                "NonSolidCoreSelected",
                                "Solid '" + Solids[ov.SolidIndex].Node.CleanPartName + "' is not a solid-core (ID = 0) tubular part.");
                        }

                        double w = ov.WallThicknessMm;
                        if (!double.IsFinite(w) || w < 0.0)
                            throw new CadException("InvalidAssumedWallThickness", "Assumed wall thickness t must be finite and non-negative.");

                        if (w > 0.0)
                        {
                            double od = cold.OuterDiameterMm ?? 0.0;
                            double ratio = od > 1e-9 ? w / od : 0.0;
                            if (ratio < 0.005 || ratio > 0.45)
                            {
                                throw new CadException(
                                    "InvalidAssumedWallThickness",
                                    string.Format(
                                        System.Globalization.CultureInfo.InvariantCulture,
                                        "Assumed wall thickness t = {0:0.###} mm on OD {1:0.###} mm gives t/OD = {2:0.000}, outside safe range [0.005, 0.45].",
                                        w,
                                        od,
                                        ratio));
                            }
                        }

                        desired[ov.SolidIndex] = w;
                    }
                }

                bool changed = false;
                for (int i = 0; i < Solids.Count; i++)
                {
                    var cold = coldClassifications[i];
                    if (!cold.IsSolidCoreOrigin)
                        continue;

                    var cur = Classifications[i];
                    if (desired.TryGetValue(i, out double targetWall))
                    {
                        bool alreadySame = cur.HasAssumedWall &&
                                           cur.AssumedWallThicknessMm.HasValue &&
                                           Math.Abs(cur.AssumedWallThicknessMm.Value - targetWall) <= 1e-9 &&
                                           (cur.Category == TubeCategories.BentTube || cur.Category == TubeCategories.StraightTube);
                        if (!alreadySame)
                        {
                            double od = cold.OuterDiameterMm ?? 0.0;
                            var promoted = cold.CloneSnapshot();
                            promoted.Category = cold.BendCount > 0 ? TubeCategories.BentTube : TubeCategories.StraightTube;
                            promoted.OuterDiameterMm = od;
                            promoted.WallThicknessMm = targetWall;
                            promoted.InnerDiameterMm = targetWall > 0.0 ? Math.Max(0.0, od - 2.0 * targetWall) : 0.0;
                            promoted.IsSolidCoreOrigin = true;
                            promoted.HasAssumedWall = true;
                            promoted.AssumedWallThicknessMm = targetWall;
                            promoted.Note = targetWall > 0.0
                                ? string.Format(System.Globalization.CultureInfo.InvariantCulture, "Solid-core CAD input (ID=0) promoted with user-assigned wall t = {0:0.###} mm", targetWall)
                                : "Solid-core CAD input (ID=0) promoted in Solid Rod (t = 0) mode";
                            Classifications[i] = promoted;
                            changed = true;
                        }
                    }
                    else if (cur.HasAssumedWall)
                    {
                        Classifications[i] = cold.CloneSnapshot();
                        changed = true;
                    }
                }

                if (changed)
                {
                    BaseContextMesh = null;
                    var updatedBomGroups = AssemblyBomGrouper.GroupHollowTubes(Solids, Classifications, 0.05, cancellation);
                    SyncManifestFromClassificationsAndBom(Manifest, Profile, Solids, Classifications, updatedBomGroups);
                }

                return changed;
            }

            internal void ResetAssumedWallOverridesAndRebuildBom(CancellationToken cancellation = default) =>
                SyncAssumedWallOverridesAndRebuildBom(Array.Empty<AssumedWallOverrideDto>(), cancellation);

            internal void PromoteForcedSolidAndRebuildBom(int solidIndex, CancellationToken cancellation = default)
            {
                if (disposed || Solids == null || Classifications == null || Manifest?.Items == null)
                    throw new ObjectDisposedException(nameof(CachedAssemblyEntry));
                if (solidIndex < 0 || solidIndex >= Solids.Count || solidIndex >= Manifest.Items.Length)
                    throw new CadException("InvalidAssemblySolidIndex", "Selected solid index " + solidIndex + " is out of range.");

                var existingItem = Manifest.Items[solidIndex];
                if (existingItem.Category == TubeCategories.SolidCoreTubeWarning)
                    throw new CadException("SolidCoreTubeUnsupported", "Solid-core rod '" + existingItem.CleanPartName + "' has no inner bore (ID = 0); wall thickness t cannot be invented.");

                if (existingItem.IsHollowTube)
                    return;

                var forcedCls = TubeClassifier.ClassifySingle(
                    Solids[solidIndex].WorldSolid,
                    solidIndex,
                    forceTubeOverride: true,
                    cancellation: cancellation);

                if (forcedCls.Category == TubeCategories.SolidCoreTubeWarning)
                    throw new CadException("SolidCoreTubeUnsupported", "Solid-core rod '" + existingItem.CleanPartName + "' has no inner bore (ID = 0); wall thickness t cannot be invented.");

                if (forcedCls.Category != TubeCategories.BentTube && forcedCls.Category != TubeCategories.StraightTube)
                {
                    throw new CadException(
                        "NonTubeSelected",
                        "Solid '" + existingItem.CleanPartName + "' cannot be force-inspected as a hollow tube (" + forcedCls.Note + ").");
                }

                forcedCls.Note = "Force-inspected hollow tube (relaxed wall threshold) — " + forcedCls.Note;
                Classifications[solidIndex] = forcedCls;
                BaseContextMesh = null; // Invalidate cached assembly context mesh so promoted tube upgrades to full 0.1 mm tube mesh

                var updatedBomGroups = AssemblyBomGrouper.GroupHollowTubes(Solids, Classifications, 0.05, cancellation);
                SyncManifestFromClassificationsAndBom(Manifest, Profile, Solids, Classifications, updatedBomGroups);
            }

            internal TopoDS_Shape CheckoutSolidCopy(int solidIndex)
            {
                if (disposed || Solids == null)
                    throw new ObjectDisposedException(nameof(CachedAssemblyEntry));
                if (solidIndex < 0 || solidIndex >= Solids.Count)
                    throw new CadException("InvalidAssemblySolidIndex", "Assembly solid index " + solidIndex + " is out of range (0.." + (Solids.Count - 1) + ").");

                var master = Solids[solidIndex].WorldSolid;
                if (master == null || master.IsNull())
                    throw new CadException("EmptyShape", "Cached assembly solid is null.");

                using (var copier = new BRepBuilderAPI_Copy(master, true, false))
                {
                    if (!copier.IsDone())
                        throw new CadException("CacheCopyFailed", "Independent BRepBuilderAPI_Copy of assembly solid failed.");
                    return copier.Shape();
                }
            }

            public void Dispose()
            {
                if (disposed) return;
                disposed = true;
                if (Solids != null)
                {
                    for (int i = 0; i < Solids.Count; i++)
                        Solids[i]?.Dispose();
                    Solids = null;
                }
                BaseContextMesh = null;
            }
        }

        private readonly int maxEntries;
        private readonly Dictionary<string, CachedAssemblyEntry> entries = new Dictionary<string, CachedAssemblyEntry>(StringComparer.OrdinalIgnoreCase);
        private readonly List<string> lruOrder = new List<string>();
        private bool disposed;

        public int MaxEntries => maxEntries;
        public int EntryCount => entries.Count;
        public int HitCount { get; private set; }
        public int MissCount { get; private set; }

        public AssemblySessionCache(int maxEntries = 2)
        {
            if (maxEntries < 1 || maxEntries > 8)
                throw new ArgumentOutOfRangeException(nameof(maxEntries));
            this.maxEntries = maxEntries;
        }

        public bool Contains(string inputSha256) =>
            !string.IsNullOrEmpty(inputSha256) && entries.ContainsKey(inputSha256);

        public CachedAssemblyEntry GetOrInspect(
            string fullInputPath,
            string verifiedSha256,
            Action<JobState> onState = null,
            CancellationToken cancellation = default)
        {
            if (disposed) throw new ObjectDisposedException(nameof(AssemblySessionCache));
            string fullPath = Path.GetFullPath(fullInputPath);
            string key = verifiedSha256.ToLowerInvariant();
            VerifyFileSha256Exact(fullPath, key);

            if (entries.TryGetValue(key, out var existing))
            {
                TouchLru(key);
                HitCount++;
                return existing;
            }

            MissCount++;
            onState?.Invoke(JobState.Importing);
            cancellation.ThrowIfCancellationRequested();

            var imported = AssemblyStepGateway.ImportAssembly(fullPath, cancellation);
            try
            {
                cancellation.ThrowIfCancellationRequested();
                onState?.Invoke(JobState.Recognizing);

                var classifications = TubeClassifier.ClassifyAssembly(imported.Solids, cancellation);
                var bomGroups = AssemblyBomGrouper.GroupHollowTubes(imported.Solids, classifications, 0.05, cancellation);
                var manifest = BuildManifest(imported.Profile, imported.Solids, classifications, bomGroups);

                VerifyFileSha256Exact(fullPath, key);

                var solidsRef = imported.Solids;
                // Detach Solids ownership from ImportedAssemblyStep into CachedAssemblyEntry
                imported.Solids = null;

                var created = new CachedAssemblyEntry(
                    key,
                    fullPath,
                    imported.Document,
                    imported.Profile,
                    solidsRef,
                    classifications,
                    manifest);

                EvictIfNeeded();
                entries[key] = created;
                lruOrder.Add(key);
                return created;
            }
            catch
            {
                imported.Dispose();
                throw;
            }
        }

        internal static AssemblyManifestDto BuildManifest(
            StepAssemblyProfile profile,
            IReadOnlyList<ExtractedAssemblySolid> solids,
            IReadOnlyList<TubeClassificationResult> classifications,
            AssemblyBomGroupDto[] bomGroups)
        {
            var manifest = new AssemblyManifestDto
            {
                Schema = profile.Schema,
                NormalizedProtocol = profile.NormalizedProtocol,
                SourceLengthUnitToMm = profile.LengthUnitToMm,
                IsHierarchicalAssembly = profile.IsHierarchicalAssembly,
                TotalSolidCount = solids.Count,
                Items = new AssemblySolidItemDto[solids.Count]
            };
            SyncManifestFromClassificationsAndBom(manifest, profile, solids, classifications, bomGroups);
            return manifest;
        }

        internal static void SyncManifestFromClassificationsAndBom(
            AssemblyManifestDto manifest,
            StepAssemblyProfile profile,
            IReadOnlyList<ExtractedAssemblySolid> solids,
            IReadOnlyList<TubeClassificationResult> classifications,
            AssemblyBomGroupDto[] bomGroups)
        {
            var bomLookup = new Dictionary<int, (string BomId, int Qty, bool IsRep)>();
            foreach (var grp in bomGroups)
            {
                foreach (int mIdx in grp.MemberSolidIndices)
                {
                    bomLookup[mIdx] = (grp.BomGroupId, grp.Quantity, mIdx == grp.RepresentativeSolidIndex);
                }
            }

            if (manifest.Items == null || manifest.Items.Length != solids.Count)
                manifest.Items = new AssemblySolidItemDto[solids.Count];

            int bentCount = 0, straightCount = 0, warnCount = 0, nonTubeCount = 0;

            for (int i = 0; i < solids.Count; i++)
            {
                var node = solids[i].Node;
                var cls = classifications[i];
                if (cls.Category == TubeCategories.BentTube) bentCount++;
                else if (cls.Category == TubeCategories.StraightTube) straightCount++;
                else if (cls.Category == TubeCategories.NonTube) nonTubeCount++;
                else warnCount++;

                bomLookup.TryGetValue(i, out var bInfo);

                var dto = manifest.Items[i] ?? new AssemblySolidItemDto();
                dto.SolidIndex = i;
                dto.ManifoldSolidEntityId = node.ManifoldSolidEntityId;
                dto.RawStepName = node.RawStepName;
                dto.AssemblyPath = node.AssemblyPath;
                dto.CleanPartName = node.CleanPartName;
                dto.InstanceTag = node.InstanceTag;
                dto.Category = cls.Category;
                dto.FaceCount = cls.FaceCount;
                dto.OuterDiameterMm = cls.OuterDiameterMm;
                dto.InnerDiameterMm = cls.InnerDiameterMm;
                dto.WallThicknessMm = cls.WallThicknessMm;
                dto.IsSolidCoreOrigin = cls.IsSolidCoreOrigin;
                dto.HasAssumedWall = cls.HasAssumedWall;
                dto.AssumedWallThicknessMm = cls.AssumedWallThicknessMm;
                dto.BendCount = cls.BendCount;
                dto.DevelopedLengthMm = cls.DevelopedLengthMm;
                dto.VolumeMm3 = cls.VolumeMm3;
                dto.BomGroupId = bInfo.BomId;
                dto.BomQuantity = bInfo.Qty;
                dto.IsBomRepresentative = bInfo.IsRep;
                dto.Note = cls.Note;
                manifest.Items[i] = dto;
            }

            int? defaultSolid = null;
            if (bomGroups.Length > 0)
            {
                defaultSolid = bomGroups[0].RepresentativeSolidIndex;
            }
            else
            {
                var firstHollow = manifest.Items.FirstOrDefault(x => x != null && x.IsHollowTube);
                if (firstHollow != null)
                    defaultSolid = firstHollow.SolidIndex;
            }

            manifest.Schema = profile.Schema;
            manifest.NormalizedProtocol = profile.NormalizedProtocol;
            manifest.SourceLengthUnitToMm = profile.LengthUnitToMm;
            manifest.IsHierarchicalAssembly = profile.IsHierarchicalAssembly;
            manifest.TotalSolidCount = solids.Count;
            manifest.BentTubeCount = bentCount;
            manifest.StraightTubeCount = straightCount;
            manifest.HollowTubeCount = bentCount + straightCount;
            manifest.WarningCount = warnCount;
            manifest.NonTubeCount = nonTubeCount;
            manifest.BomGroupCount = bomGroups.Length;
            manifest.DefaultSelectedSolidIndex = defaultSolid;
            manifest.BomGroups = bomGroups;
        }

        private static void VerifyFileSha256Exact(string fullInputPath, string expectedSha256)
        {
            using (var stream = new FileStream(fullInputPath, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, FileOptions.SequentialScan))
            {
                var actual = Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
                if (!string.Equals(actual, expectedSha256, StringComparison.OrdinalIgnoreCase))
                    throw new CadException("InputHashMismatch", "Source STEP no longer matches the submitted SHA-256 identity.");
            }
        }

        private void TouchLru(string key)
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
                string oldest = lruOrder[0];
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
            foreach (var e in entries.Values)
                e.Dispose();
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
