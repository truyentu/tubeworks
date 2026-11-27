using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using Macad.Occt;
using Tube.Cad;
using Tube.Domain;
using Tube.Testing;

namespace Tube.Checks
{
    internal static class ErrorBudgetAnalyticalChecks
    {
        internal static void Add(IDictionary<string, Action> cases)
        {
            cases.Add("P12.AnalyticalErrorBudgetReplacesProxies", AnalyticalErrorBudgetReplacesProxies);
            cases.Add("P12.AnalyticalErrorBudgetDetectsPerturbations", AnalyticalErrorBudgetDetectsPerturbations);
        }

        private static void AnalyticalErrorBudgetReplacesProxies()
        {
            ScopeChecks.Run(() =>
            {
                // Full StepRoundTripVerifier analytical budget check on supplied 3dtube_ori.STEP
                // (3dtube_cut.STEP full homotopy + analytical budget is verified in P12.MaterialCompositionBudget)
                string oriPath = Path.Combine(Program.Root, "docs", "3dtube_ori.STEP");
                string oriSha = ComputeFileSha256(oriPath);
                string outDir = Path.Combine(Program.Artifacts, "p12-analytical-ori");

                var exec = StepRoundTripVerifier.Execute(
                    oriPath,
                    oriSha,
                    outDir,
                    Guid.NewGuid().ToString("N"),
                    "A",
                    0.0,
                    auditClosedReferences: true);

                Check.True(exec.TotalEvaluatedFaceCount > 0 && exec.AdoptedFaceCount == exec.TotalEvaluatedFaceCount,
                    $"All {exec.TotalEvaluatedFaceCount} faces on unbent 3dtube_ori.STEP must be adopted.");
                Check.Equal("AnalyticalBudgetWithinTarget_ConditionalStepTransfer", exec.CertificationStatus,
                    "CertificationStatus must reflect analytical 5-stage bounds within 0.05 mm target.");
                Check.True(!exec.Limitations.Any(l => l.Contains("ProxyStageBoundsUsed", StringComparison.OrdinalIgnoreCase)),
                    "StepRoundTripVerifier must not report proxy stage bounds once analytical bounds are active.");
                Check.True(!exec.Limitations.Any(l => l.Contains("PartialFaceAdoption", StringComparison.OrdinalIgnoreCase)),
                    "StepRoundTripVerifier must not report partial face adoption when 100% faces are adopted.");

                Check.Equal(5, exec.ErrorBudgetStages.Length, "Must report all 5 sequential error budget stages.");
                foreach (var stage in exec.ErrorBudgetStages)
                {
                    Check.True(stage.UpperBoundMm.HasValue && stage.UpperBoundMm.Value >= 0 && stage.UpperBoundMm.Value <= 0.05,
                        $"Stage {stage.StageId} must have finite bound <= 0.05 mm, got {stage.UpperBoundMm}");
                    Check.True(stage.Note == null || !stage.Note.Contains("proxy", StringComparison.OrdinalIgnoreCase),
                        $"Stage {stage.StageId} note must not rely on proxy wording: {stage.Note}");
                }

                var stage4 = exec.ErrorBudgetStages.Single(s => s.StageId == "unbend-assembly-material");
                Check.True(stage4.UpperBoundMm.Value < 0.0001,
                    $"Stage 4 analytical unbend-assembly bound ({stage4.UpperBoundMm.Value:F6} mm) must replace the 0.005 mm sewing guard proxy.");

                var stage3 = exec.ErrorBudgetStages.Single(s => s.StageId == "source-carrier-datum");
                Check.True(stage3.UpperBoundMm.Value > 0.0 && stage3.UpperBoundMm.Value < 0.005,
                    $"Stage 3 analytical carrier-datum-envelope bound ({stage3.UpperBoundMm.Value:F6} mm) must measure actual interval width.");

                Check.True(exec.ComposedErrorUpperBoundMm.HasValue && exec.ComposedErrorUpperBoundMm.Value < 0.005,
                    $"Composed 5-stage analytical bound on 3dtube_ori.STEP ({exec.ComposedErrorUpperBoundMm:F6} mm) must be < 0.005 mm.");
            });
        }

        private static void AnalyticalErrorBudgetDetectsPerturbations()
        {
            ScopeChecks.Run(() =>
            {
                using (var shape = CarrierFixtureBuilder.BentTube(100, Math.PI / 2))
                {
                    var facts = SolidInspector.Inspect(shape);
                    var policy = CarrierChecks.Policy(facts);
                    string fakeSha = new string('c', 64);
                    using (var pieces = TubeUnbender.Unbend(shape, policy, fakeSha))
                    using (var joined = SolidAssembler.Join(pieces))
                    {
                        var refIdent = NormalizationReferenceVerification.Identity(shape);

                        // 1. Clean baseline: all stages analytical and tiny (< 0.001 mm, vs old 0.005 mm proxy!)
                        var cleanRows = ErrorBudgetLedger.Verify(joined, refIdent, 1e-6).ToList();
                        var cleanComposed = cleanRows.Single(m => m.Region == "budget/job-path");
                        Check.True(cleanComposed.UpperBoundMm.HasValue && cleanComposed.UpperBoundMm.Value < 0.001,
                            $"Clean bent tube analytical budget must be < 0.001 mm, got {cleanComposed.UpperBoundMm}");

                        // 2. Perturb datum terminal EndA MaxMm by +0.06 mm -> Stage 3 must reflect >= 0.06 mm
                        var d = joined.Input.Datum;
                        var perturbedEndA = new TerminalEnvelope(
                            d.EndA.Id,
                            d.EndA.SourceSegmentIndex,
                            d.EndA.Marker,
                            d.EndA.OutwardTangent,
                            new DirectionalRange(d.EndA.Projection.MinMm, d.EndA.Projection.MaxMm + 0.06, d.EndA.Projection.NumericalResolutionMm));
                        var perturbedDatum = new DatumResult(
                            d.Scope,
                            perturbedEndA,
                            d.EndB,
                            d.StartEndId,
                            d.SourceSha256,
                            d.AngularOffsetRad,
                            d.UsedFullPrecisionTieBreak,
                            d.Segments);
                        double? perturbedStage3 = ErrorBudgetLedger.ComputeStage3CarrierDatumBoundMm(
                            joined.Input.Partition.Source, perturbedDatum, joined.Input.Policy, out _);
                        Check.True(perturbedStage3.HasValue && perturbedStage3.Value >= 0.06,
                            $"Stage 3 must detect 0.06 mm terminal envelope perturbation, got {perturbedStage3}");

                        // 3. Perturb re-imported STEP shape by +0.06 mm translation -> Stage 5 round-trip bound must detect >= 0.06 mm
                        var shift = new Trsf();
                        shift.SetTranslation(new Vec(0.06, 0, 0));
                        using (var xform = new BRepBuilderAPI_Transform(joined.Shape, shift, true))
                        using (var shiftedShape = xform.Shape())
                        {
                            var shiftedFacts = SolidInspector.Inspect(shiftedShape);
                            double rtBound = StepRoundTripVerifier.MeasureRoundTripBoundMm(joined.Shape, shiftedShape, shiftedFacts);
                            Check.True(rtBound >= 0.06,
                                $"Stage 5 round-trip bound must detect 0.06 mm spatial translation even when entity tolerance is tiny, got {rtBound:F6} mm");
                        }
                    }
                }
            });
        }

        private static string ComputeFileSha256(string path)
        {
            using (var stream = File.OpenRead(path))
                return Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
        }
    }
}
