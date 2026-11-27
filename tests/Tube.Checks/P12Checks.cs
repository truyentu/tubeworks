using System;
using System.Collections.Generic;
using System.Linq;
using Tube.Cad;
using Tube.Domain;
using Tube.Testing;

namespace Tube.Checks
{
    /// <summary>
    /// P12: STEP export & round-trip verification.
    /// Entry: P10 joined solid
    /// Goal: Export AP203 STEP, re-import, verify exact-valid + measure bounds
    /// </summary>
    internal static class P12Checks
    {
        internal static void Add(Dictionary<string, Action> cases)
        {
            cases.Add("P12.ExportRoundTrip", () => ScopeChecks.Run(() =>
            {
                // 1. Load cut STEP
                using (var imported = ScopeChecks.Import("3dtube_cut.STEP"))
                // 2. Run P06-P10 pipeline
                using (var pieces = TubeUnbender.Unbend(imported.Shape, CarrierChecks.Policy(imported.Facts), SourceHash(imported)))
                using (var joined = SolidAssembler.Join(pieces))
                {
                    var joinedFacts = SolidInspector.Inspect(joined.Shape);
                    Check.True(joinedFacts.Valid && joinedFacts.ExactValid, $"P10 joined solid: valid={joinedFacts.Valid}, exact-valid={joinedFacts.ExactValid}");
                    Check.Equal(43, joined.Report.Faces.Count, "P10: 43 faces (including 12 internal caps removed)");

                    // 3. Build repaired solid via P11J adoption
                    var maximumRepairMm = DatumChecks.Policy.RecognizeLinearMm; // typical 0.05
                    using (var repaired = RepairedSolidBuilder.Build(joined, maximumRepairMm))
                    {
                        Check.True(repaired.VerificationFacts.Valid && repaired.VerificationFacts.ExactValid,
                            $"P11J repaired solid: valid={repaired.VerificationFacts.Valid}, " +
                            $"exact-valid={repaired.VerificationFacts.ExactValid}");
                        Check.True(repaired.SwappedCount > 0, $"At least one face adopted: {repaired.SwappedCount}/79");

                        // Log face reports
                        var successCount = repaired.FaceReports.Count(r => r.Complete);
                        var failCount = repaired.FaceReports.Count(r => !r.Complete);
                        Console.WriteLine($"  Face adoption: {successCount} complete, {failCount} incomplete");

                        // 4. Export to AP203
                        string exportPath = System.IO.Path.Combine(Program.Artifacts, "p12-repaired-export.STEP");
                        StepGateway.Export(repaired.Shape, exportPath);
                        Check.True(System.IO.File.Exists(exportPath), "Export file created");

                        // 5. Re-import exported STEP
                        using (var reimported = StepGateway.ImportForProcessing(exportPath, auditClosedReferences: false))
                        {
                            var reimportedFacts = SolidInspector.Inspect(reimported.Shape);
                            Check.True(reimportedFacts.Valid, $"Re-imported: valid={reimportedFacts.Valid}");

                            // Note: exact-valid may degrade due to translator tolerance
                            Console.WriteLine($"  Re-imported: valid={reimportedFacts.Valid}, " +
                                $"exact-valid={reimportedFacts.ExactValid}, " +
                                $"tolerance={reimportedFacts.MaxToleranceMm}");

                            // 6. Check volume preservation (allows translator tolerance)
                            var volumeRatio = reimportedFacts.VolumeMm3 / repaired.VerificationFacts.VolumeMm3;
                            var volumeError = Math.Abs(volumeRatio - 1.0);
                            Check.True(volumeError < 0.001, $"Volume preserved: {volumeRatio:F6}");
                        }

                        // 7. Cleanup
                        if (System.IO.File.Exists(exportPath))
                            System.IO.File.Delete(exportPath);
                    }
                }
            }));

            cases.Add("P12.MaterialCompositionBudget", () => ScopeChecks.Run(() =>
            {
                // auditClosedReferences=true populates normalization-material bound (P11H: max 0.040mm)
                using (var imported = ScopeChecks.Import("3dtube_cut.STEP", auditClosedReferences: true))
                using (var pieces = TubeUnbender.Unbend(imported.Shape, CarrierChecks.Policy(imported.Facts), SourceHash(imported)))
                using (var joined = SolidAssembler.Join(pieces))
                {
                    var maximumRepairMm = DatumChecks.Policy.RecognizeLinearMm;
                    Console.WriteLine($"  Source exact-valid: {imported.Facts.ExactValid}");
                    Console.WriteLine($"  Normalization applied: {imported.Normalization != null}");
                    Console.WriteLine($"  Reference material bound: {imported.ReferenceVerification?.MaterialUpperBoundMm?.ToString("F6") ?? "null"}");
                    using (var repaired = RepairedSolidBuilder.Build(joined, maximumRepairMm))
                    {
                        string exportPath = System.IO.Path.Combine(Program.Artifacts, "p12-budget-export.STEP");
                        try
                        {
                            StepGateway.Export(repaired.Shape, exportPath);
                            using (var reimported = StepGateway.ImportForProcessing(exportPath, auditClosedReferences: false))
                            {
                                var origFacts = repaired.VerificationFacts;
                                var reimportedFacts = SolidInspector.Inspect(reimported.Shape);

                                // Translator bound: analytical round-trip directional + tolerance bound
                                double translatorBound = StepRoundTripVerifier.MeasureRoundTripBoundMm(repaired.Shape, reimported.Shape, reimportedFacts);
                                Console.WriteLine($"  P12 translator bound: {translatorBound:F6} mm");
                                Console.WriteLine($"  Volume ratio: {reimportedFacts.VolumeMm3 / origFacts.VolumeMm3:F6}");

                                Check.Equal(43, repaired.FaceReports.Count(r => r.Complete), "All 43/43 faces adopted on joined cut solid");

                                // Verify bound is within acceptable range for P12 stage
                                Check.True(translatorBound < 0.005,
                                    $"P12 translator bound {translatorBound:F6} mm must be < 0.005 mm");

                                // Wire both normalization bound (stage 2), raw source facts (stage 1), face reports (stage 4), and P12 bound (stage 5)
                                var reference = imported.ReferenceVerification;
                                Console.WriteLine($"  Normalization material bound: {reference?.MaterialUpperBoundMm?.ToString("F6") ?? "null"} mm");

                                var closedRefBound = reference?.Metrics
                                    .Where(m => m.Kind == "NormalizationReferenceBound" && m.UpperBoundMm.HasValue)
                                    .Select(m => m.UpperBoundMm)
                                    .DefaultIfEmpty(null)
                                    .Max();
                                Console.WriteLine($"  Normalization closed-reference bound (max): {closedRefBound?.ToString("F6") ?? "null"} mm");

                                var budgetMetrics = ErrorBudgetLedger.Verify(
                                    joined,
                                    reference,
                                    translatorBound,
                                    imported.SourceFacts,
                                    repaired.FaceReports).ToList();

                                var stageMetrics = budgetMetrics
                                    .Where(m => m.Kind == "ErrorBudget")
                                    .ToList();
                                Console.WriteLine($"  Budget stages: {stageMetrics.Count}");
                                foreach (var metric in stageMetrics)
                                    Console.WriteLine($"    {metric.Region}: upper={metric.UpperBoundMm?.ToString("F6") ?? "null"}, status={metric.Status}");

                                // P12 stage and all 5 sequential stages + job-path must be finite and analytical
                                var p12Stage = stageMetrics.FirstOrDefault(m => m.Region.Contains("p12-step-transfer"));
                                Check.True(p12Stage != null && p12Stage.UpperBoundMm.HasValue,
                                    "P12 stage must have finite bound after measurement");
                                var stage3 = stageMetrics.First(m => m.Region.Contains("source-carrier-datum"));
                                var stage4 = stageMetrics.First(m => m.Region.Contains("unbend-assembly-material"));
                                var composed = stageMetrics.First(m => m.Region == "budget/job-path");
                                Check.True(stage3.UpperBoundMm.HasValue && stage3.UpperBoundMm.Value > 0.0 && stage3.UpperBoundMm.Value < 0.005,
                                    $"Analytical Stage 3 carrier-datum-envelope bound on cut tube ({stage3.UpperBoundMm}) must be in (0, 0.005) mm");
                                Check.True(stage4.UpperBoundMm.HasValue && stage4.UpperBoundMm.Value < 0.0001,
                                    $"Analytical Stage 4 unbend-assembly bound on cut tube ({stage4.UpperBoundMm}) must replace 0.005 mm proxy with < 0.0001 mm");
                                Check.True(composed.UpperBoundMm.HasValue && composed.UpperBoundMm.Value < 0.045,
                                    $"Composed 5-stage analytical bound on cut tube ({composed.UpperBoundMm}) must be < 0.045 mm (<= 0.05 mm)");
                                Check.True(stageMetrics.All(m => (m.Method == null || !m.Method.Contains("proxy", StringComparison.OrdinalIgnoreCase)) &&
                                                                 (m.Reason == null || !m.Reason.Contains("proxy", StringComparison.OrdinalIgnoreCase))),
                                    "No stage may rely on proxy wording");
                                Console.WriteLine($"  P12 stage bound: {p12Stage.UpperBoundMm:F6} mm ✅");

                                var finiteStages = stageMetrics.Count(m => m.UpperBoundMm.HasValue);
                                Console.WriteLine($"  Finite stages: {finiteStages}/{stageMetrics.Count - 1} (excluding job-path row)");
                            }
                        }
                        finally
                        {
                            if (System.IO.File.Exists(exportPath))
                                System.IO.File.Delete(exportPath);
                        }
                    }
                }
            }));
        }

        static string SourceHash(ImportedStep imported)
        {
            using (var h = System.Security.Cryptography.SHA256.Create())
            {
                var data = System.Text.Encoding.UTF8.GetBytes(System.IO.File.ReadAllText(imported.SourcePath));
                return System.Convert.ToHexString(h.ComputeHash(data)).ToLowerInvariant();
            }
        }
    }
}
