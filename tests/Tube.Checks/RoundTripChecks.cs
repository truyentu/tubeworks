using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using Macad.Occt;
using Tube.Cad;
using Tube.Contracts;
using Tube.Testing;

namespace Tube.Checks
{
    internal static class RoundTripChecks
    {
        internal static void Add(IDictionary<string, Action> cases)
        {
            cases.Add("RoundTrip.SyntheticDrilledBendExportsClassicAp203AndReimports", () => ScopeChecks.Run(() =>
            {
                var workDir = Path.Combine(Program.Artifacts, "rt1");
                Directory.CreateDirectory(workDir);

                var cleanInput = Path.Combine(workDir, "clean90.step");
                var drilledInput = Path.Combine(workDir, "drill90.step");
                using (var bent = CarrierFixtureBuilder.BentTube(100, Math.PI / 2))
                {
                    StepGateway.Export(bent, cleanInput);
                    using (var drilled = ScopeChecks.Drill(bent, new Pnt(-30, 0, -10), new Dir(1, 0, 0), 3))
                    {
                        StepGateway.Export(drilled, drilledInput);
                    }
                }

                var cleanSha = Sha256File(cleanInput);
                var cleanOut = Path.Combine(workDir, "outc");
                var cleanJobId = Guid.NewGuid().ToString("N");
                var cleanExec = StepRoundTripVerifier.Execute(cleanInput, cleanSha, cleanOut, cleanJobId, "B", 45.0, false);
                Check.Equal(cleanSha, Sha256File(cleanInput), "Clean source STEP untouched");
                Check.True(cleanExec.StepExportCompleted && File.Exists(cleanExec.OutputStepPath), "Clean bent STEP exported");
                Check.Equal("AnalyticalBudgetWithinTarget_ConditionalStepTransfer", cleanExec.CertificationStatus, "Analytical 5-stage budget status on exact-valid input");
                Check.True(cleanExec.ComposedErrorUpperBoundMm.HasValue && cleanExec.ComposedErrorUpperBoundMm.Value <= 0.05, "Composed upper bound <= 0.05 mm");
                Check.Equal(5, cleanExec.ErrorBudgetStages.Length, "All 5 error budget stages reported");
                Check.True(cleanExec.ErrorBudgetStages.All(s => s.UpperBoundMm.HasValue), "All 5 stages finite on exact-valid input");

                var sourceSha = Sha256File(drilledInput);
                var outDir = Path.Combine(workDir, "outd");
                var jobId = Guid.NewGuid().ToString("N");
                var execution = StepRoundTripVerifier.Execute(
                    drilledInput,
                    sourceSha,
                    outDir,
                    jobId,
                    startEndId: "B",
                    angularOffsetDegrees: 45.0,
                    auditClosedReferences: false);

                Check.Equal(sourceSha, Sha256File(drilledInput), "Drilled source STEP untouched");
                Check.True(execution.StepExportCompleted, "Drilled STEP export completed");
                Check.True(File.Exists(execution.OutputStepPath), "Published AP203 STEP exists");
                Check.Equal(execution.OutputStepSha256, Sha256File(execution.OutputStepPath), "Output STEP SHA-256 matches");
                Check.Equal(5, execution.ErrorBudgetStages.Length, "All 5 error budget stages reported");
                Check.True(execution.ErrorBudgetStages.Where(s => s.UpperBoundMm.HasValue).Sum(s => s.UpperBoundMm.Value) <= 0.05, "Evaluated stages sum <= 0.05 mm");
                Check.Equal(3, execution.CarrierSegments.Length, "2 lines + 1 arc carrier summary");
                Check.Equal("B", execution.Datum.StartEndId, "Selected start end B");
                Check.Near(45.0, execution.Datum.AngularOffsetDegrees, 1e-9, "Selected clocking offset");
                Check.Near(34.0, execution.Datum.OuterDiameterMm, 1e-6, "OD 34 mm");
                Check.Near(32.0, execution.Datum.InnerDiameterMm, 1e-6, "ID 32 mm");

                execution.SourcePreview.Validate(jobId, sourceSha);
                execution.StraightPreview.Validate(jobId, sourceSha);

                using (var reimported = StepGateway.ImportForProcessing(execution.OutputStepPath, auditClosedReferences: false))
                {
                    Check.Equal("CONFIG_CONTROL_DESIGN", reimported.Profile.Schema, "Classic AP203 schema");
                    Check.Near(1.0, reimported.Profile.LengthUnitToMm, 1e-12, "Millimetre units");
                    Check.True(reimported.Facts.Valid && reimported.Facts.ExactValid && reimported.Facts.SolidCount == 1, "Re-imported drilled straight solid valid and exact-valid");
                }
            }));

            cases.Add("RoundTrip.OutputCollisionCreatesUniquePathAndNeverOverwritesSource", () => ScopeChecks.Run(() =>
            {
                var workDir = Path.Combine(Program.Artifacts, "rt2");
                Directory.CreateDirectory(workDir);
                var inputPath = Path.Combine(workDir, "src.step");
                using (var bent = CarrierFixtureBuilder.BentTube(100, Math.PI / 2))
                {
                    StepGateway.Export(bent, inputPath);
                }

                var sourceSha = Sha256File(inputPath);
                var first = StepRoundTripVerifier.Execute(inputPath, sourceSha, workDir, Guid.NewGuid().ToString("N"), "A", 0, false);
                var second = StepRoundTripVerifier.Execute(inputPath, sourceSha, workDir, Guid.NewGuid().ToString("N"), "A", 0, false);

                Check.True(!string.Equals(first.OutputStepPath, second.OutputStepPath, StringComparison.OrdinalIgnoreCase), "Two runs create distinct output filenames");
                Check.True(!string.Equals(first.OutputStepPath, inputPath, StringComparison.OrdinalIgnoreCase), "Output never overwrites input");
                Check.True(File.Exists(first.OutputStepPath) && File.Exists(second.OutputStepPath), "Both output files preserved");
                Check.Equal(sourceSha, Sha256File(inputPath), "Input STEP SHA-256 preserved");
            }));

            cases.Add("RoundTrip.CutSampleEndToEndExportAndPreviews", () => ScopeChecks.Run(() =>
            {
                var inputPath = Path.Combine(Program.Root, "docs", "3dtube_cut.STEP");
                var sourceSha = Sha256File(inputPath);
                var outDir = Path.Combine(Program.Artifacts, "rt3");
                var jobId = Guid.NewGuid().ToString("N");

                var execution = StepRoundTripVerifier.Execute(
                    inputPath,
                    sourceSha,
                    outDir,
                    jobId,
                    startEndId: "A",
                    angularOffsetDegrees: 0.0,
                    auditClosedReferences: false);

                Check.Equal(sourceSha, Sha256File(inputPath), "3dtube_cut.STEP untouched");
                Check.True(execution.StepExportCompleted && File.Exists(execution.OutputStepPath), "Cut straight AP203 STEP exported");
                Check.Equal(43, execution.TotalEvaluatedFaceCount, "43 joined straight faces evaluated");
                Check.Equal(43, execution.AdoptedFaceCount, "All 43/43 faces adopted on joined cut solid");
                Check.Equal(7, execution.CarrierSegments.Length, "4 lines + 3 arcs carrier summary");
                execution.SourcePreview.Validate(jobId, sourceSha);
                execution.StraightPreview.Validate(jobId, sourceSha);

                using (var reimported = StepGateway.ImportForProcessing(execution.OutputStepPath, auditClosedReferences: false))
                {
                    Check.True(reimported.Facts.Valid && reimported.Facts.ExactValid && reimported.Facts.SolidCount == 1, "Re-imported cut straight STEP is valid and exact-valid");
                }
            }));

            cases.Add("RoundTrip.SessionCacheIsolatesBRepCopiesEvictsLruAndHandlesMutationAndCancel", () => ScopeChecks.Run(() =>
            {
                var workDir = Path.Combine(Program.Artifacts, "rt-cache");
                var outDir = Path.Combine(workDir, "out");
                Directory.CreateDirectory(outDir);

                var oriPath = Path.Combine(Program.Root, "docs", "3dtube_ori.STEP");
                var oriSha = Sha256File(oriPath);

                // Verify StepDocument.Parse lazy StepValue.Text & isolated StepValue.Items invariants
                var parsedDoc = StepDocument.ParseFile(oriPath);
                var firstCartesianPt = parsedDoc.Records.Values.First(r => r.Components.ContainsKey("CARTESIAN_POINT"));
                var coords = firstCartesianPt.Components["CARTESIAN_POINT"][1].Items;
                Check.True(coords.Count == 3 && !string.IsNullOrEmpty(coords[0].Text), "StepValue.Text lazily materializes non-null text on parsed numbers");
                var scalarItemsA = coords[0].Items;
                var scalarItemsB = coords[1].Items;
                Check.True(!ReferenceEquals(scalarItemsA, scalarItemsB), "StepValue.Items returns isolated empty lists rather than a shared mutable singleton");

                var file1 = Path.Combine(workDir, "synthetic_a.step");
                var file2 = Path.Combine(workDir, "synthetic_b.step");
                using (var bent1 = CarrierFixtureBuilder.BentTube(100, Math.PI / 2))
                    StepGateway.Export(bent1, file1);
                using (var bent2 = CarrierFixtureBuilder.BentTube(130, Math.PI / 3))
                    StepGateway.Export(bent2, file2);

                var sha1 = Sha256File(file1);
                var sha2 = Sha256File(file2);

                // Uncached oracle on oriPath (End B @ 45 deg) and file1 (exact-valid with full 5-stage ComposedErrorUpperBoundMm)
                var uncachedPreviewB = StepRoundTripVerifier.PreviewDatum(oriPath, oriSha, Guid.NewGuid().ToString("N"), "B", 45.0);
                var uncachedExecB = StepRoundTripVerifier.Execute(oriPath, oriSha, Path.Combine(workDir, "oracle-out"), Guid.NewGuid().ToString("N"), "B", 45.0, auditClosedReferences: true);
                var uncachedFile1 = StepRoundTripVerifier.Execute(file1, sha1, Path.Combine(workDir, "oracle-f1"), Guid.NewGuid().ToString("N"), "B", 45.0, auditClosedReferences: true);
                Check.True(uncachedFile1.ComposedErrorUpperBoundMm.HasValue && uncachedFile1.ComposedErrorUpperBoundMm.Value <= 0.05, "Uncached file1 has finite composed 5-stage bound");

                using (var cache = new CadInputSessionCache(maxEntries: 2))
                {
                    // 1. Cold miss on PreviewDatum(ori, A, 0)
                    var prvA = StepRoundTripVerifier.PreviewDatum(oriPath, oriSha, Guid.NewGuid().ToString("N"), "A", 0.0, null, System.Threading.CancellationToken.None, cache);
                    Check.Equal(1, cache.MissCount, "First PreviewDatum is a cache miss");
                    Check.Equal(0, cache.HitCount, "Zero hits on first PreviewDatum");
                    Check.Equal(1, cache.SourceMeshBuildCount, "Base source mesh built once");
                    string oriMasterFp = cache.GetMasterFingerprintForTesting(oriSha);
                    Check.True(!string.IsNullOrEmpty(oriMasterFp), "Master B-rep fingerprint recorded");

                    // 2. Warm hit on Swap A <-> B + Clocking 45 deg: reuses normalized B-rep, carrier/scope/terminals, and base mesh
                    var prvB = StepRoundTripVerifier.PreviewDatum(oriPath, oriSha, Guid.NewGuid().ToString("N"), "B", 45.0, null, System.Threading.CancellationToken.None, cache);
                    Check.Equal(1, cache.MissCount, "Swap A<->B does not re-import");
                    Check.Equal(1, cache.HitCount, "Swap A<->B hits session cache");
                    Check.Equal(1, cache.SourceMeshBuildCount, "Swap A<->B does not re-tessellate source solid");
                    Check.Equal(1, cache.SourceMeshHitCount, "Swap A<->B reuses cached base source mesh");
                    Check.Near(uncachedPreviewB.Datum.DevelopedLengthMm, prvB.Datum.DevelopedLengthMm, 1e-12, "Cached PreviewDatum DevelopedLengthMm matches uncached");
                    Check.Equal(uncachedPreviewB.YbcRows.Length, prvB.YbcRows.Length, "Cached PreviewDatum YBC row count matches uncached");
                    for (int r = 0; r < prvB.YbcRows.Length; r++)
                    {
                        Check.Near(uncachedPreviewB.YbcRows[r].Y, prvB.YbcRows[r].Y, 1e-12, "Cached YBC Y matches uncached");
                        Check.Near(uncachedPreviewB.YbcRows[r].B, prvB.YbcRows[r].B, 1e-12, "Cached YBC B matches uncached");
                        Check.Near(uncachedPreviewB.YbcRows[r].C, prvB.YbcRows[r].C, 1e-12, "Cached YBC C matches uncached");
                    }

                    // 3. Cooperative cancellation mid-Unbend leaves zero published STEP files and preserves master B-rep fingerprint
                    var cancelDir = Path.Combine(workDir, "cancel-out");
                    Directory.CreateDirectory(cancelDir);
                    using (var midCts = new System.Threading.CancellationTokenSource())
                    {
                        bool cancelled = false;
                        try
                        {
                            StepRoundTripVerifier.Execute(
                                oriPath,
                                oriSha,
                                cancelDir,
                                Guid.NewGuid().ToString("N"),
                                "B",
                                45.0,
                                auditClosedReferences: false,
                                state => { if (state == JobState.Processing) midCts.Cancel(); },
                                midCts.Token,
                                cache);
                        }
                        catch (OperationCanceledException)
                        {
                            cancelled = true;
                        }
                        Check.True(cancelled, "Mid-pipeline cancellation surfaced OperationCanceledException");
                    }
                    Check.Equal(0, Directory.GetFiles(cancelDir, "*.step").Length, "Cancelled cached Execute published zero STEP files");
                    Check.Equal(oriMasterFp, cache.GetMasterFingerprintForTesting(oriSha), "Cached master B-rep fingerprint intact after mid-job cancellation");

                    // 4. Warm UnbendExport (Fast & Full Audit) checks out independent BRepBuilderAPI_Copy and preserves master fingerprint
                    var execFast = StepRoundTripVerifier.Execute(oriPath, oriSha, outDir, Guid.NewGuid().ToString("N"), "B", 45.0, auditClosedReferences: false, null, System.Threading.CancellationToken.None, cache);
                    var execAudit = StepRoundTripVerifier.Execute(oriPath, oriSha, outDir, Guid.NewGuid().ToString("N"), "B", 45.0, auditClosedReferences: true, null, System.Threading.CancellationToken.None, cache);
                    Check.Equal(oriMasterFp, cache.GetMasterFingerprintForTesting(oriSha), "Master B-rep fingerprint untouched after Fast + Audited UnbendExport");
                    Check.True(execFast.StepExportCompleted && execAudit.StepExportCompleted, "Both cached UnbendExport runs completed");
                    Check.Equal(uncachedExecB.ComposedErrorUpperBoundMm.HasValue, execAudit.ComposedErrorUpperBoundMm.HasValue, "Cached ComposedErrorUpperBoundMm presence matches uncached");
                    Check.Equal(uncachedExecB.ErrorBudgetStages.Length, execAudit.ErrorBudgetStages.Length, "Cached ErrorBudgetStages length matches uncached");
                    for (int s = 0; s < execAudit.ErrorBudgetStages.Length; s++)
                    {
                        Check.Equal(uncachedExecB.ErrorBudgetStages[s].UpperBoundMm.HasValue, execAudit.ErrorBudgetStages[s].UpperBoundMm.HasValue, "Stage HasValue matches uncached: " + s);
                        if (execAudit.ErrorBudgetStages[s].UpperBoundMm.HasValue)
                            Check.Near(uncachedExecB.ErrorBudgetStages[s].UpperBoundMm.Value, execAudit.ErrorBudgetStages[s].UpperBoundMm.Value, 1e-11, "Cached stage bound matches uncached: " + s);
                    }

                    // 5. Switch to file1 and file2 -> verifies finite ComposedErrorUpperBoundMm match + LRU eviction (maxEntries = 2)
                    var p1 = StepRoundTripVerifier.PreviewDatum(file1, sha1, Guid.NewGuid().ToString("N"), "A", 0.0, null, System.Threading.CancellationToken.None, cache);
                    var cachedFile1 = StepRoundTripVerifier.Execute(file1, sha1, outDir, Guid.NewGuid().ToString("N"), "B", 45.0, auditClosedReferences: true, null, System.Threading.CancellationToken.None, cache);
                    Check.True(cachedFile1.ComposedErrorUpperBoundMm.HasValue, "Cached file1 has finite composed 5-stage bound");
                    Check.Near(uncachedFile1.ComposedErrorUpperBoundMm.Value, cachedFile1.ComposedErrorUpperBoundMm.Value, 1e-11, "Cached finite composed 5-stage bound matches uncached");
                    Check.Equal(2, cache.EntryCount, "Cache holds ori + file1");
                    Check.True(cache.Contains(oriSha) && cache.Contains(sha1), "Both ori and file1 present");

                    var p2 = StepRoundTripVerifier.PreviewDatum(file2, sha2, Guid.NewGuid().ToString("N"), "A", 0.0, null, System.Threading.CancellationToken.None, cache);
                    Check.Equal(2, cache.EntryCount, "LRU bounds EntryCount to maxEntries=2");
                    Check.True(!cache.Contains(oriSha) && cache.Contains(sha1) && cache.Contains(sha2), "Oldest entry (ori) evicted cleanly by LRU");
                    Check.True(Math.Abs(p1.Datum.DevelopedLengthMm - p2.Datum.DevelopedLengthMm) > 10.0, "Switching files resolves distinct tube geometry");

                    // 6. Overwrite file1 on disk with new geometry (changing SHA-256 at the exact same path)
                    File.Delete(file1);
                    using (var bentMutated = CarrierFixtureBuilder.BentTube(160, Math.PI / 2))
                        StepGateway.Export(bentMutated, file1);
                    var sha1Mutated = Sha256File(file1);
                    Check.True(!string.Equals(sha1, sha1Mutated, StringComparison.OrdinalIgnoreCase), "Modified file has distinct SHA-256");

                    // Stale hash must fail closed with InputHashMismatch even though sha1 is currently in cache!
                    Program.ExpectCode("InputHashMismatch", () =>
                        StepRoundTripVerifier.PreviewDatum(file1, sha1, Guid.NewGuid().ToString("N"), "A", 0.0, null, System.Threading.CancellationToken.None, cache));

                    // Fresh hash misses old cache entry and resolves updated CLR=160 geometry
                    int missesBeforeMutated = cache.MissCount;
                    var p1Mutated = StepRoundTripVerifier.PreviewDatum(file1, sha1Mutated, Guid.NewGuid().ToString("N"), "A", 0.0, null, System.Threading.CancellationToken.None, cache);
                    Check.Equal(missesBeforeMutated + 1, cache.MissCount, "Changed SHA-256 at same path triggers cache miss");
                    Check.True(Math.Abs(p1Mutated.Datum.DevelopedLengthMm - p1.Datum.DevelopedLengthMm) > 50.0, "Updated file geometry loaded instead of stale cached shape");

                    // 7. Verify cached 3dtube_cut.STEP at non-trivial 45-degree clocking offset (planar trim transport unit-scale regression guard)
                    var cutPath = Path.Combine(Program.Root, "docs", "3dtube_cut.STEP");
                    var cutSha = Sha256File(cutPath);
                    StepRoundTripVerifier.PreviewDatum(cutPath, cutSha, Guid.NewGuid().ToString("N"), "B", 45.0, null, System.Threading.CancellationToken.None, cache);
                    string cutMasterFp = cache.GetMasterFingerprintForTesting(cutSha);
                    var cutExecB45 = StepRoundTripVerifier.Execute(cutPath, cutSha, outDir, Guid.NewGuid().ToString("N"), "B", 45.0, auditClosedReferences: false, null, System.Threading.CancellationToken.None, cache);
                    Check.True(cutExecB45.StepExportCompleted && cutExecB45.AdoptedFaceCount == 43, "Cached 3dtube_cut.STEP End B @ 45 deg exported with 43/43 faces adopted");
                    Check.Equal(cutMasterFp, cache.GetMasterFingerprintForTesting(cutSha), "3dtube_cut.STEP master B-rep fingerprint intact after End B @ 45 deg Unbend");
                    Check.Equal(cutSha, Sha256File(cutPath), "3dtube_cut.STEP hash preserved");
                }
                Check.Equal(oriSha, Sha256File(oriPath), "3dtube_ori.STEP hash preserved");
            }));
        }

        private static string Sha256File(string path)
        {
            using (var stream = File.OpenRead(path))
                return Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
        }
    }
}
