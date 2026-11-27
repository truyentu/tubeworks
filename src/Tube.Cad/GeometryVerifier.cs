using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Macad.Occt;
using Tube.Domain;

namespace Tube.Cad
{
    public static class GeometryVerifier
    {
        public static GeometryVerification Verify(JoinedTube joined, NormalizationReferenceVerification reference = null, CancellationToken cancellation = default)
        {
            if (joined == null) throw new ArgumentNullException(nameof(joined));
            if (joined.IsDisposed || joined.Input.IsDisposed) throw new ObjectDisposedException(nameof(JoinedTube));
            cancellation.ThrowIfCancellationRequested();
            var input = joined.Input; var rows = new List<ValidationMetric>();
            string actualJoinedFp = PartitionTopology.Fingerprint(joined.Shape);
            string actualSourceFp = PartitionTopology.Fingerprint(input.Partition.Source);
            GeometryVerification Report() => new GeometryVerification(rows, input.Report.SourceSha256, input.Partition.SourceFingerprint, actualJoinedFp);

            bool sourceAndJoinedUnchanged = actualSourceFp == input.Partition.SourceFingerprint && actualJoinedFp == joined.Fingerprint;
            try
            {
                SolidFacts facts;
                if (sourceAndJoinedUnchanged && joined.VerifiedFacts != null && input.Partition.Report != null)
                {
                    facts = joined.VerifiedFacts;
                }
                else
                {
                    facts = PartitionTopology.RequireClosedSolid(joined.Shape);
                    PartitionTopology.RequireClosedSolid(input.Partition.Source);
                }
                if (facts.MaxToleranceMm > input.Policy.MaxWorkingLinearMm) throw new CadException("ValidationToleranceExceeded", "Actual final entity tolerance exceeds working guard.");
                rows.Add(new ValidationMetric("Topology", "job", 0, 0, "Actual exact-valid connected single closed solid; paired opposite edge uses; unchanged working tolerance"));
            }
            catch (CadException e)
            {
                rows.Add(new ValidationMetric("Topology", "job", 0, 0, "Actual source/final native topology validation", e.Code + ": " + e.Message, true));
                AddUnresolved(rows); return Report();
            }

            bool snapshots = sourceAndJoinedUnchanged
                && input.Pieces.All(p => PartitionTopology.Fingerprint(p.Shape) == p.OutputFingerprint && PartitionTopology.Fingerprint(p.SourceRegion) == p.SourceFingerprint);
            if (!snapshots)
            {
                rows.Add(new ValidationMetric("Correspondence", "job/reference", 0, 0, "Unchanged original processing, partition, pre-fuse and joined native snapshots", "Native reference or output changed after its identity/datum/ownership was established.", true));
                AddUnresolved(rows); return Report();
            }
            if (reference != null && reference.ProcessingFingerprint != input.Partition.SourceFingerprint)
            {
                rows.Add(new ValidationMetric("InputReference", "input/reference-binding", 0, 0, "Normalization evidence bound to actual processing source fingerprint", "Reference audit belongs to a different or changed processing shape.", true));
                AddUnresolved(rows); return Report();
            }

            var source = PartitionTopology.Items(input.Partition.Source, TopAbs_ShapeEnum.FACE);
            var final = PartitionTopology.Items(joined.Shape, TopAbs_ShapeEnum.FACE);
            try
            {
                var expected = input.Partition.Report.SourceFaces.Where(f => input.Partition.Regions[f.SourceSegmentIndex].Kind == CarrierSegmentKind.Line).Select(f => f.SourceFaceIndex).OrderBy(i => i).ToArray();
                var actual = joined.Exterior.Where(r => r.SourceIndex.HasValue).Select(r => r.SourceIndex.Value).OrderBy(i => i).ToArray();
                bool coverage = expected.SequenceEqual(actual) && final.Count == joined.Exterior.Count
                    && joined.Exterior.Select(r => r.FinalIndex).Distinct().Count() == final.Count
                    && joined.Exterior.All(r => r.FinalIndex >= 0 && r.FinalIndex < final.Count && r.Piece >= 0 && r.Piece < input.Pieces.Count && (!r.SourceIndex.HasValue || r.SourceIndex.Value >= 0 && r.SourceIndex.Value < source.Count));
                if (coverage) foreach (var r in joined.Exterior)
                    using (var mapped = joined.Sewing.Modified(r.Copied)) if (!final[r.FinalIndex].IsEqual(mapped)) { coverage = false; break; }
                rows.Add(new ValidationMetric("Correspondence", "job", 0, 0, "Complete original straight/payload and actual final face ownership through native sewing history", coverage ? null : "Missing, duplicated or changed final/source face identity.", !coverage));
                if (!coverage) { AddUnresolved(rows); return Report(); }

                string fpKey = actualSourceFp + "|" + actualJoinedFp;
                var faceCmpCache = new Dictionary<string, BoundedFaceComparison>(joined.Exterior.Count * 2, StringComparer.Ordinal);
                var identity = new StationedTransform(Frame.Initial(Vec3.Zero, Vec3.ZAxis, 0, input.Policy), 0);

                // Phase 1 (Single-threaded OCCT): Capture ManagedFaceSnapshot once per unique TopoDS_Face
                var finalSnapshots = new ManagedFaceSnapshot[final.Count];
                for (int fIdx = 0; fIdx < final.Count; fIdx++)
                {
                    cancellation.ThrowIfCancellationRequested();
                    finalSnapshots[fIdx] = ManagedFaceSnapshot.Capture(final[fIdx]);
                }

                var prefuseSnapshots = new ManagedFaceSnapshot[joined.Exterior.Count];
                var sourceSnapshots = new Dictionary<int, ManagedFaceSnapshot>(joined.Exterior.Count);
                for (int eIdx = 0; eIdx < joined.Exterior.Count; eIdx++)
                {
                    cancellation.ThrowIfCancellationRequested();
                    var r = joined.Exterior[eIdx];
                    prefuseSnapshots[eIdx] = ManagedFaceSnapshot.Capture(r.Prefuse);
                    if (r.SourceIndex.HasValue && !sourceSnapshots.ContainsKey(r.SourceIndex.Value))
                    {
                        sourceSnapshots[r.SourceIndex.Value] = ManagedFaceSnapshot.Capture(source[r.SourceIndex.Value]);
                    }
                }

                var jobs = new List<FaceComparisonJob>(joined.Exterior.Count * 2);
                var asmJobIndices = new int[joined.Exterior.Count];
                var srcJobIndices = new int[joined.Exterior.Count];

                for (int eIdx = 0; eIdx < joined.Exterior.Count; eIdx++)
                {
                    var r = joined.Exterior[eIdx];
                    string id = "piece-" + r.Piece + "/final-" + r.FinalIndex;
                    asmJobIndices[eIdx] = jobs.Count;
                    jobs.Add(new FaceComparisonJob
                    {
                        Source = prefuseSnapshots[eIdx],
                        Output = finalSnapshots[r.FinalIndex],
                        Transform = identity,
                        Region = id + "/assembly",
                        Kind = input.Pieces[r.Piece].Segment.Kind == CarrierSegmentKind.Arc ? "Replacements" : "Boundary"
                    });

                    if (r.SourceIndex.HasValue)
                    {
                        srcJobIndices[eIdx] = jobs.Count;
                        jobs.Add(new FaceComparisonJob
                        {
                            Source = sourceSnapshots[r.SourceIndex.Value],
                            Output = finalSnapshots[r.FinalIndex],
                            Transform = input.Pieces[r.Piece].SourceToStraight,
                            Region = id + "/source-" + r.SourceIndex,
                            Kind = r.Payload ? "CutWalls" : "Boundary"
                        });
                    }
                    else
                    {
                        srcJobIndices[eIdx] = -1;
                    }
                }

                // Phase 2 (Parallel pure-managed): Evaluate BoundedFaceComparer.CompareManaged across up to 4 threads
                var cmpResults = ParallelIntervalExecutor.Execute(
                    jobs,
                    (job, _, ct) => BoundedFaceComparer.CompareManaged(job.Source, job.Output, job.Transform, job.Region, job.Kind, ct),
                    cancellation);

                // Sequential deterministic merge (0..N-1)
                for (int eIdx = 0; eIdx < joined.Exterior.Count; eIdx++)
                {
                    var r = joined.Exterior[eIdx];
                    string id = "piece-" + r.Piece + "/final-" + r.FinalIndex;
                    var asmCmp = cmpResults[asmJobIndices[eIdx]];
                    faceCmpCache["asm:" + r.FinalIndex] = asmCmp;
                    rows.AddRange(asmCmp.Metrics);

                    int srcJobIdx = srcJobIndices[eIdx];
                    if (srcJobIdx >= 0)
                    {
                        var srcCmp = cmpResults[srcJobIdx];
                        faceCmpCache["src:" + r.FinalIndex] = srcCmp;
                        rows.AddRange(srcCmp.Metrics);
                    }
                    else
                    {
                        rows.Add(new ValidationMetric("Replacements", id + "/ideal-bend", 0, null, "Ideal replacement length/station bound pending", "Assembly-relative bound does not enclose original CLR/sweep recognition or developed station uncertainty."));
                    }
                }
                if (!joined.Exterior.Any(r => r.Payload)) rows.Add(new ValidationMetric("CutWalls", "job", 0, 0, "No payload cut walls in actual recognized source scope"));
                if (input.Pieces.All(p => p.Segment.Kind == CarrierSegmentKind.Line)) rows.Add(new ValidationMetric("Replacements", "job", 0, 0, "No bend replacements required"));

                cancellation.ThrowIfCancellationRequested();
                var datumReport = DatumBoundVerifier.Verify(input.Datum, input.Policy);
                var envRows = CutEnvelopeBoundVerifier.Verify(input.Partition.Source, input.Datum);
                cancellation.ThrowIfCancellationRequested();
                var supportRows = SourceCarrierSupportVerifier.Verify(input.Partition.Source, input.Datum.Scope.Chain);
                rows.AddRange(datumReport.Metrics);
                rows.AddRange(envRows);
                rows.AddRange(supportRows);

                joined.CachedStageFingerprintKey = fpKey;
                joined.CachedFaceComparisons = faceCmpCache;
                joined.HasCachedStage4Base = false;
                ErrorBudgetLedger.CacheStage3FromPrecomputed(joined, fpKey, input.Datum, supportRows, datumReport, envRows);

                if (reference != null) rows.AddRange(reference.Metrics);
                rows.AddRange(ErrorBudgetLedger.Verify(joined, reference));
                AddUnresolved(rows);
                return Report();
            }
            finally { PartitionTopology.Dispose(source); PartitionTopology.Dispose(final); }
        }

        private static void AddUnresolved(List<ValidationMetric> rows)
        {
            string Reason(string kind) => kind switch
            {
                "Stations" => "Independent conditional datum arithmetic was not reached; no complete station interval.",
                "Section" => "Declared OD/ID recognition and full bounded section/axis correspondence have no end-to-end interval.",
                "EndEnvelope" => "Independent terminal directional enclosures were not reached; no complete CutEnvelope error bound. AddOptimal is excluded.",
                "Clocking" => "Independent conditional transported-frame bounds were not reached.",
                "DatumPose" => "Independent conditional whole-pose bounds were not reached; source ball membership remains separate.",
                "CarrierReference" => "Datum arithmetic is conditional on the stored carrier/terminal values. Source-to-carrier CLR, sweep, tangent, interface and marker uncertainty and source membership in the declared pose balls remain unbounded.",
                "ErrorBudget" => "No complete-path composition of input translation/normalization, carrier/datum, rigid/replacement, assembly and STEP translator bounds. Maximum of individual stage bounds is not the end-to-end deviation.",
                "InputReference" => "Processing import versus raw STEP/normalization deviation has no continuous bound; raw facts remain available and end-to-end acceptance is pending.",
                _ => "Required metric could not be evaluated after an earlier mandatory failure."
            };
            foreach (var kind in GeometryVerification.RequiredKinds)
                if (!rows.Any(m => m.Kind == kind)) rows.Add(new ValidationMetric(kind, "job", 0, null, "Required continuous metric unresolved", Reason(kind)));
        }

        private struct FaceComparisonJob
        {
            public ManagedFaceSnapshot Source;
            public ManagedFaceSnapshot Output;
            public StationedTransform Transform;
            public string Region;
            public string Kind;
        }
    }
}
