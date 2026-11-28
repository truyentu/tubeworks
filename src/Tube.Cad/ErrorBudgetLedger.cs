using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Macad.Occt;
using Tube.Domain;

namespace Tube.Cad
{
    internal static class ErrorBudgetLedger
    {
        private static BoundInterval I(double x) => BoundInterval.Exact(x);

        internal static IEnumerable<ValidationMetric> Verify(
            JoinedTube joined,
            NormalizationReferenceVerification reference,
            double? p12TranslatorBoundMm = null,
            SolidFacts rawSourceFacts = null,
            IReadOnlyList<NativeRepairReport> faceReports = null)
        {
            if (joined == null) throw new ArgumentNullException(nameof(joined));

            string input = "STEP:" + joined.Input.Report.SourceSha256;
            string processing = "BRep:" + joined.Input.Partition.SourceFingerprint;
            string raw = reference == null ? "raw-native:unavailable" : "BRep:" + reference.SourceFingerprint;
            string final = "BRep:" + joined.Fingerprint;

            string fpKey = joined.Input.Partition.SourceFingerprint + "|" + joined.Fingerprint;
            double? rawStepTransferUpperMm = ComputeStage1RawStepTransferBoundMm(joined, reference, rawSourceFacts, out string stage1Evidence);
            double? normalizationUpperMm = ComputeStage2NormalizationMaterialBoundMm(reference, out string stage2Evidence);
            double? carrierDatumUpperMm;
            string stage3Evidence;
            if (joined.HasCachedStage3 &&
                joined.CachedStageFingerprintKey == fpKey &&
                ReferenceEquals(joined.CachedStage3Datum, joined.Input.Datum))
            {
                carrierDatumUpperMm = joined.CachedStage3UpperMm;
                stage3Evidence = joined.CachedStage3Evidence;
            }
            else
            {
                carrierDatumUpperMm = ComputeStage3CarrierDatumBoundMm(
                    joined.Input.Partition.Source,
                    joined.Input.Datum,
                    joined.Input.Policy,
                    out stage3Evidence);
            }
            double? unbendAssemblyUpperMm = ComputeStage4UnbendAssemblyBoundMm(joined, faceReports, out string stage4Evidence);

            string stage5Evidence = p12TranslatorBoundMm.HasValue
                ? "Analytical AP203 round-trip directional envelope delta plus re-imported entity tolerance bound"
                : "P12 export/re-import correspondence and translator bounds not yet established";

            var stages = new[]
            {
                new ErrorBudgetStage("raw-step-transfer", input, raw, rawStepTransferUpperMm, 1, stage1Evidence),
                new ErrorBudgetStage("normalization-material", raw, processing, normalizationUpperMm, 1, stage2Evidence),
                new ErrorBudgetStage("source-carrier-datum", processing, "ideal-straight:" + joined.Input.Partition.SourceFingerprint, carrierDatumUpperMm, 1, stage3Evidence),
                new ErrorBudgetStage("unbend-assembly-material", "ideal-straight:" + joined.Input.Partition.SourceFingerprint, final, unbendAssemblyUpperMm, 1, stage4Evidence),
                new ErrorBudgetStage("p12-step-transfer", final, "AP203-output:pending", p12TranslatorBoundMm, 1, stage5Evidence)
            };

            var rows = stages.Select(s => new ValidationMetric(
                "ErrorBudget",
                "budget/stage/" + s.Id,
                0,
                s.LipschitzUpper.HasValue ? s.UpperBoundMm : null,
                "Explicit full-path obligation: " + s.SourceReference + " -> " + s.TargetReference + " (" + s.Evidence + ")",
                !s.UpperBoundMm.HasValue || !s.LipschitzUpper.HasValue ? s.Evidence : null)).ToList();

            rows.Add(ErrorBudgetComposer.Compose(new ErrorBudgetPath("budget/job-path", input, "AP203-output:pending", stages)));
            return rows;
        }

        internal static double? ComputeStage1RawStepTransferBoundMm(
            JoinedTube joined,
            NormalizationReferenceVerification reference,
            SolidFacts rawSourceFacts,
            out string evidence)
        {
            double sourceEntityTol = rawSourceFacts != null
                ? rawSourceFacts.MaxToleranceMm
                : joined.Input.Policy.InputMaxToleranceMm;

            if (!double.IsFinite(sourceEntityTol) || sourceEntityTol < 0)
            {
                evidence = "Source STEP B-rep entity tolerance unavailable or non-finite";
                return null;
            }

            double copyLineageUpper = 0.0;
            if (reference != null)
            {
                var copyRows = reference.Metrics
                    .Where(m => m.Kind == "NormalizationSupport" || m.Kind == "Normalization3D")
                    .ToList();
                if (copyRows.Any(m => IsUnresolvedOrStructuralFailure(m)))
                {
                    evidence = "Source-to-processing 3D/support copy-lineage bound incomplete";
                    return null;
                }
                if (copyRows.Count > 0)
                    copyLineageUpper = copyRows.Max(m => m.UpperBoundMm.Value);
            }

            double total = (I(sourceEntityTol) + I(copyLineageUpper)).Hi;
            evidence = "Audited source STEP B-rep entity tolerance envelope plus 3D/support copy-lineage bound (conditional on AP203 reader transfer)";
            return total;
        }

        internal static double? ComputeStage2NormalizationMaterialBoundMm(
            NormalizationReferenceVerification reference,
            out string evidence)
        {
            if (reference == null)
            {
                evidence = "Native normalization audit absent; material-domain evidence unavailable";
                return null;
            }

            if (reference.MaterialUpperBoundMm.HasValue)
            {
                evidence = "Exact-valid raw-to-processing B-rep material identity bound";
                return reference.MaterialUpperBoundMm.Value;
            }

            var calibratedRow = reference.Metrics.FirstOrDefault(m => m.Kind == "NormalizationCalibratedTolerance");
            double calibratedTol = calibratedRow?.UpperBoundMm ?? 0.0;
            int unresolvedTrimCount = reference.Metrics.Count(m => m.Kind == "NormalizationTrim" && !m.UpperBoundMm.HasValue);

            var homotopyRows = reference.Metrics
                .Where(m => m.Kind == "NormalizationReferenceBound")
                .ToList();
            if (homotopyRows.Count > 0)
            {
                if (homotopyRows.Count < unresolvedTrimCount || homotopyRows.Any(m => IsUnresolvedOrStructuralFailure(m)))
                {
                    evidence = "Native normalization closed-reference homotopy audit not run or incomplete";
                    return null;
                }

                var liftRows = reference.Metrics
                    .Where(m => m.Kind == "NormalizationProjectionLift")
                    .ToList();
                if (liftRows.Any(m => IsUnresolvedOrStructuralFailure(m)))
                {
                    evidence = "Generated planar projection lift bound incomplete during normalization audit";
                    return null;
                }

                double homotopyMax = homotopyRows.Max(m => m.UpperBoundMm.Value);
                double liftMax = liftRows.Count > 0 ? liftRows.Max(m => m.UpperBoundMm.Value) : 0.0;
                double total = (I(homotopyMax) + I(liftMax) + I(calibratedTol)).Hi;
                evidence = calibratedRow != null
                    ? "Complete closed-reference / planar projection lift plus calibrated curve-on-surface tolerance bound (zero pcurve rebuilds)"
                    : "Complete closed-reference homotopy corridor plus planar projection lift bound across all normalized faces";
                return total;
            }

            if (unresolvedTrimCount == 0 &&
                calibratedRow != null &&
                calibratedRow.UpperBoundMm.HasValue &&
                !IsUnresolvedOrStructuralFailure(calibratedRow))
            {
                var trimRows = reference.Metrics.Where(m => m.Kind == "NormalizationTrim").ToList();
                var support3dRows = reference.Metrics.Where(m => m.Kind == "NormalizationSupport" || m.Kind == "Normalization3D").ToList();
                if (trimRows.Count == 0 ||
                    trimRows.Any(m => IsUnresolvedOrStructuralFailure(m)) ||
                    support3dRows.Any(m => IsUnresolvedOrStructuralFailure(m)))
                {
                    evidence = "Native normalization trim/support/3D correspondence incomplete";
                    return null;
                }

                double support3dMax = support3dRows.Count > 0 ? support3dRows.Max(m => m.UpperBoundMm.Value) : 0.0;
                double total = (I(support3dMax) + I(calibratedRow.UpperBoundMm.Value)).Hi;
                evidence = "Audited exact native pcurve correspondence with zero pcurve rebuilds plus calibrated curve-on-surface tolerance bound";
                return total;
            }

            evidence = "Native normalization closed-reference homotopy audit not run or incomplete";
            return null;
        }

        internal static void CacheStage3FromPrecomputed(
            JoinedTube joined,
            string fpKey,
            DatumResult datum,
            IReadOnlyList<ValidationMetric> allSupportRows,
            DatumArithmeticVerification datumReport,
            IReadOnlyList<ValidationMetric> envRows)
        {
            double? val = EvaluateStage3Core(joined.Input.Partition.Source, datum, joined.Input.Policy, allSupportRows, datumReport, envRows, out string ev);
            joined.CachedStageFingerprintKey = fpKey;
            joined.CachedStage3Datum = datum;
            joined.CachedStage3UpperMm = val;
            joined.CachedStage3Evidence = ev;
            joined.HasCachedStage3 = true;
        }

        internal static double? ComputeStage3CarrierDatumBoundMm(
            TopoDS_Shape processingSource,
            DatumResult datum,
            NumericalPolicy policy,
            out string evidence)
        {
            if (processingSource == null || datum?.Scope?.Chain == null || policy == null)
            {
                evidence = "Source carrier/datum inputs absent";
                return null;
            }

            try
            {
                var allSupportRows = SourceCarrierSupportVerifier.Verify(processingSource, datum.Scope.Chain);
                var datumReport = DatumBoundVerifier.Verify(datum, policy);
                var envRows = CutEnvelopeBoundVerifier.Verify(processingSource, datum);
                return EvaluateStage3Core(processingSource, datum, policy, allSupportRows, datumReport, envRows, out evidence);
            }
            catch (Exception ex)
            {
                evidence = "Stage 3 interval verification unavailable: " + ex.Message;
                return null;
            }
        }

        private static double? EvaluateStage3Core(
            TopoDS_Shape processingSource,
            DatumResult datum,
            NumericalPolicy policy,
            IReadOnlyList<ValidationMetric> allSupportRows,
            DatumArithmeticVerification datumReport,
            IReadOnlyList<ValidationMetric> envRows,
            out string evidence)
        {
            try
            {
                var supportRows = allSupportRows
                    .Where(m => m.Kind == "CarrierReference" && !m.Region.Contains("complete-reference", StringComparison.Ordinal))
                    .ToList();
                if (supportRows.Count == 0 || supportRows.Any(m => IsUnresolvedOrStructuralFailure(m)))
                {
                    evidence = "Source carrier support face interval bounds incomplete";
                    return null;
                }

                if (datumReport.Metrics.Count == 0 || datumReport.Metrics.Any(m => IsUnresolvedOrStructuralFailure(m)))
                {
                    evidence = "Independent interval datum station/clocking/pose bounds incomplete";
                    return null;
                }

                double envMax;
                if (envRows.Count == 2 && !envRows.Any(m => IsUnresolvedOrStructuralFailure(m)))
                {
                    envMax = envRows.Max(m => m.UpperBoundMm.Value);
                }
                else if (TryBoundGeneratedPcurveTerminals(processingSource, datum, policy, out double fallbackEnvMax))
                {
                    envMax = fallbackEnvMax;
                }
                else
                {
                    evidence = "Independent directional terminal cut-envelope enclosures incomplete";
                    return null;
                }

                double supportMax = supportRows.Max(m => m.UpperBoundMm.Value);
                double datumMax = datumReport.Metrics.Max(m => m.UpperBoundMm.Value);

                double total = (I(supportMax) + I(datumMax) + I(envMax)).Hi;
                evidence = "Analytical interval carrier support + datum station/clocking/pose + terminal cut-envelope enclosure";
                return total;
            }
            catch (Exception ex)
            {
                evidence = "Stage 3 interval verification unavailable: " + ex.Message;
                return null;
            }
        }

        internal static double? ComputeStage4UnbendAssemblyBoundMm(
            JoinedTube joined,
            IReadOnlyList<NativeRepairReport> faceReports,
            out string evidence)
        {
            if (joined?.Exterior == null || joined.Exterior.Count == 0)
            {
                evidence = "Joined exterior face lineage absent";
                return null;
            }

            string fpKey = joined.Input.Partition.SourceFingerprint + "|" + joined.Fingerprint;
            int expectedFinalCount = joined.Exterior.Count;

            double adoptionMax = 0.0;
            if (faceReports != null)
            {
                if (faceReports.Count != expectedFinalCount ||
                    faceReports.Any(fr => fr == null || !fr.Complete || !fr.AcceptedRepairUpperMm.HasValue))
                {
                    evidence = "One or more final exterior faces lack complete native adoption bounds";
                    return null;
                }
                adoptionMax = faceReports.Max(fr => fr.AcceptedRepairUpperMm.Value);
            }

            if (joined.HasCachedStage4Base && joined.CachedStageFingerprintKey == fpKey)
            {
                if (!joined.CachedStage4MaxFaceUpperMm.HasValue)
                {
                    evidence = joined.CachedStage4ErrorReason;
                    return null;
                }
                double fastCombined = (I(joined.CachedStage4MaxFaceUpperMm.Value) + I(adoptionMax)).Hi;
                evidence = faceReports != null
                    ? string.Format(CultureInfo.InvariantCulture, "Analytical BoundedFaceComparer + sewing-lineage + {0}/{0} face adoption bounds", faceReports.Count)
                    : "Analytical BoundedFaceComparer + sewing-lineage continuous face/trim bounds";
                return fastCombined;
            }

            var sourceFaces = PartitionTopology.Items(joined.Input.Partition.Source, TopAbs_ShapeEnum.FACE);
            var finalFaces = PartitionTopology.Items(joined.Shape, TopAbs_ShapeEnum.FACE);
            try
            {
                if (finalFaces.Count != joined.Exterior.Count)
                {
                    evidence = "Final face count differs from exterior assembly lineage";
                    return null;
                }

                var precomputedCmp = joined.CachedStageFingerprintKey == fpKey ? joined.CachedFaceComparisons : null;
                var identity = new StationedTransform(Frame.Initial(Vec3.Zero, Vec3.ZAxis, 0, joined.Input.Policy), 0);
                double maxFaceUpper = 0.0;

                foreach (var row in joined.Exterior)
                {
                    using var prefuseFace = row.Prefuse.ToFace();
                    using var finalFace = finalFaces[row.FinalIndex].ToFace();
                    string id = "piece-" + row.Piece + "/final-" + row.FinalIndex;

                    BoundedFaceComparison cachedAsm = null;
                    precomputedCmp?.TryGetValue("asm:" + row.FinalIndex, out cachedAsm);

                    if (!TryBoundAssemblyFace(joined, row, prefuseFace, finalFace, identity, cachedAsm, id + "/assembly", out double sewUpper, out string sewReason))
                    {
                        evidence = string.Format(CultureInfo.InvariantCulture, "Stage 4 assembly bound unresolved on final face {0}: {1}", row.FinalIndex, sewReason);
                        joined.CachedStageFingerprintKey = fpKey;
                        joined.CachedStage4MaxFaceUpperMm = null;
                        joined.CachedStage4ErrorReason = evidence;
                        joined.HasCachedStage4Base = true;
                        return null;
                    }

                    double faceTotal = sewUpper;
                    if (row.SourceIndex.HasValue)
                    {
                        using var origFace = sourceFaces[row.SourceIndex.Value].ToFace();
                        var srcToStraight = joined.Input.Pieces[row.Piece].SourceToStraight;
                        BoundedFaceComparison cachedSrc = null;
                        precomputedCmp?.TryGetValue("src:" + row.FinalIndex, out cachedSrc);

                        bool directOk = cachedSrc != null
                            ? TryExtractFacePairBound(cachedSrc, id + "/source-" + row.SourceIndex, out double directSrcUpper)
                            : TryBoundFacePair(origFace, finalFace, srcToStraight, out directSrcUpper);

                        if (directOk)
                        {
                            faceTotal = Math.Max(faceTotal, directSrcUpper);
                        }
                        else if (TryBoundFacePair(origFace, prefuseFace, srcToStraight, out double rigidUpper) ||
                                 TryBoundRigidTransformedFace(origFace, prefuseFace, srcToStraight, joined.Input.Policy, out rigidUpper))
                        {
                            faceTotal = Math.Max(faceTotal, (I(rigidUpper) + I(sewUpper)).Hi);
                        }
                        else
                        {
                            evidence = string.Format(CultureInfo.InvariantCulture, "Stage 4 rigid source-to-straight bound unresolved on source face {0}", row.SourceIndex.Value);
                            joined.CachedStageFingerprintKey = fpKey;
                            joined.CachedStage4MaxFaceUpperMm = null;
                            joined.CachedStage4ErrorReason = evidence;
                            joined.HasCachedStage4Base = true;
                            return null;
                        }
                    }

                    maxFaceUpper = Math.Max(maxFaceUpper, faceTotal);
                }

                joined.CachedStageFingerprintKey = fpKey;
                joined.CachedStage4MaxFaceUpperMm = maxFaceUpper;
                joined.CachedStage4ErrorReason = null;
                joined.HasCachedStage4Base = true;

                double combined = (I(maxFaceUpper) + I(adoptionMax)).Hi;
                evidence = faceReports != null
                    ? string.Format(CultureInfo.InvariantCulture, "Analytical BoundedFaceComparer + sewing-lineage + {0}/{0} face adoption bounds", faceReports.Count)
                    : "Analytical BoundedFaceComparer + sewing-lineage continuous face/trim bounds";
                return combined;
            }
            catch (Exception ex)
            {
                evidence = "Stage 4 continuous comparison failed: " + ex.Message;
                return null;
            }
            finally
            {
                PartitionTopology.Dispose(sourceFaces);
                PartitionTopology.Dispose(finalFaces);
            }
        }

        private static bool TryBoundFacePair(TopoDS_Face a, TopoDS_Face b, StationedTransform transform, out double upperMm)
        {
            var cmp = BoundedFaceComparer.Compare(a, b, transform, "s4", "Boundary");
            return TryExtractFacePairBound(cmp, "s4", out upperMm);
        }

        private static bool TryExtractFacePairBound(BoundedFaceComparison cmp, string prefix, out double upperMm)
        {
            upperMm = 0.0;
            if (cmp.Metrics.Any(m => m.Status == "Failed"))
                return false;

            string surfReg = prefix + "/surface";
            string trims3dReg = prefix + "/3d-trims";
            string projPrefix = prefix + "/projection-";
            var surf = cmp.Metrics.FirstOrDefault(m => m.Region == surfReg);
            var trims3d = cmp.Metrics.FirstOrDefault(m => m.Region == trims3dReg);
            var projRows = cmp.Metrics.Where(m => m.Region.StartsWith(projPrefix, StringComparison.Ordinal)).ToList();
            if (projRows.Any(m => !m.UpperBoundMm.HasValue))
                return false;
            double projMax = projRows.Count > 0 ? projRows.Max(m => m.UpperBoundMm.Value) : 0.0;

            if (surf != null && surf.UpperBoundMm.HasValue && trims3d != null && trims3d.UpperBoundMm.HasValue)
            {
                upperMm = Math.Max(projMax, Math.Max(surf.UpperBoundMm.Value, trims3d.UpperBoundMm.Value));
                return true;
            }

            var refBounded = cmp.Metrics.FirstOrDefault(m => m.Region == prefix + "/reference-bounded");
            var closSrc = cmp.Metrics.FirstOrDefault(m => m.Region == prefix + "/closure-source");
            var closOut = cmp.Metrics.FirstOrDefault(m => m.Region == prefix + "/closure-output");
            var vertSrc = cmp.Metrics.FirstOrDefault(m => m.Region == prefix + "/closure-source/vertex-residual");
            var vertOut = cmp.Metrics.FirstOrDefault(m => m.Region == prefix + "/closure-output/vertex-residual");

            if (refBounded?.UpperBoundMm != null &&
                closSrc?.UpperBoundMm != null &&
                closOut?.UpperBoundMm != null &&
                vertSrc?.UpperBoundMm != null &&
                vertOut?.UpperBoundMm != null)
            {
                double srcClosure = Math.Max(closSrc.UpperBoundMm.Value, vertSrc.UpperBoundMm.Value);
                double outClosure = Math.Max(closOut.UpperBoundMm.Value, vertOut.UpperBoundMm.Value);
                upperMm = (I(refBounded.UpperBoundMm.Value) + I(srcClosure) + I(outClosure) + I(projMax)).Hi;
                return true;
            }

            return false;
        }

        private static bool TryBoundAssemblyFace(
            JoinedTube joined,
            AssemblyFace row,
            TopoDS_Face prefuseFace,
            TopoDS_Face finalFace,
            StationedTransform identity,
            BoundedFaceComparison cachedAsm,
            string cachedPrefix,
            out double upperMm,
            out string reason)
        {
            reason = null;
            bool directOk = cachedAsm != null
                ? TryExtractFacePairBound(cachedAsm, cachedPrefix, out upperMm)
                : TryBoundFacePair(prefuseFace, finalFace, identity, out upperMm);
            if (directOk)
                return true;

            try
            {
                using var la = new TopLoc_Location();
                using var lb = new TopLoc_Location();
                using var sa = BRep_Tool.Surface(prefuseFace, la);
                using var sb = BRep_Tool.Surface(finalFace, lb);
                if (sa == null || sb == null || !la.IsIdentity() || !lb.IsIdentity())
                {
                    reason = "Non-identity support placement on assembly face";
                    return false;
                }

                var pose = new BoundPose(identity);
                using var at = new FaceTrims(prefuseFace, sa);
                using var bt = new FaceTrims(finalFace, sb);
                double supportUpper = RepresentationBounds.Surface(sa, sb, UvEnclosure.Hull(at.Box, bt.Box), pose);

                double maxGuard = Math.Min(0.005, joined.Input.Policy.MaxWorkingLinearMm);
                string shaA = HashFingerprint(PartitionTopology.Fingerprint(prefuseFace));
                string shaB = HashFingerprint(PartitionTopology.Fingerprint(finalFace));
                var adoptA = NonlinearMaterialAdoption.RepairFace(prefuseFace, shaA, maxGuard);
                var adoptB = NonlinearMaterialAdoption.RepairFace(finalFace, shaB, maxGuard);
                if (!adoptA.Complete || !adoptA.AcceptedRepairUpperMm.HasValue ||
                    !adoptB.Complete || !adoptB.AcceptedRepairUpperMm.HasValue)
                {
                    reason = adoptA.Reason ?? adoptB.Reason ?? "Assembly face closure adoption incomplete";
                    return false;
                }

                double curveAndVertexUpper = BoundSewingEdgeLineage(joined, row.Copied, pose);
                upperMm = (I(supportUpper) + I(curveAndVertexUpper) + I(adoptA.AcceptedRepairUpperMm.Value) + I(adoptB.AcceptedRepairUpperMm.Value)).Hi;
                return true;
            }
            catch (Exception ex)
            {
                upperMm = 0.0;
                reason = ex.Message;
                return false;
            }
        }

        private static double BoundSewingEdgeLineage(JoinedTube joined, TopoDS_Shape copiedFace, BoundPose pose)
        {
            double maxEdgeUpper = 0.0;
            var copiedEdges = PartitionTopology.Items(copiedFace, TopAbs_ShapeEnum.EDGE);
            try
            {
                if (copiedEdges.Count == 0)
                    throw new BoundUnavailable("Copied assembly face has no edges.");

                foreach (var item in copiedEdges)
                {
                    using var ea = item.ToEdge();
                    double af = 0, al = 0;
                    using var locA = new TopLoc_Location();
                    using var ca = BRep_Tool.Curve(ea, locA, ref af, ref al);
                    if (ca == null || !locA.IsIdentity())
                        throw new BoundUnavailable("Copied assembly edge lacks identity-placed 3D curve.");

                    using var mapped = joined.Sewing.ModifiedSubShape(item);
                    var targets = PartitionTopology.Items(mapped, TopAbs_ShapeEnum.EDGE);
                    try
                    {
                        if (targets.Count == 0)
                            throw new BoundUnavailable("Copied assembly edge has no sewn descendant.");

                        foreach (var tItem in targets)
                        {
                            using var eb = tItem.ToEdge();
                            double bf = 0, bl = 0;
                            using var locB = new TopLoc_Location();
                            using var cb = BRep_Tool.Curve(eb, locB, ref bf, ref bl);
                            if (cb == null || !locB.IsIdentity() || bf > bl)
                                throw new BoundUnavailable("Sewn descendant edge lacks identity-placed ordered 3D curve.");

                            maxEdgeUpper = Math.Max(maxEdgeUpper, BoundSewnCurvePair(ca, af, al, cb, bf, bl, pose));

                            using var v0 = TopExp.FirstVertex(eb, false);
                            using var v1 = TopExp.LastVertex(eb, false);
                            maxEdgeUpper = Math.Max(maxEdgeUpper, PointToCurveEndpointUpper(v0, cb, bf, pose));
                            maxEdgeUpper = Math.Max(maxEdgeUpper, PointToCurveEndpointUpper(v1, cb, bl, pose));
                        }
                    }
                    finally
                    {
                        PartitionTopology.Dispose(targets);
                    }
                }
                return maxEdgeUpper;
            }
            finally
            {
                PartitionTopology.Dispose(copiedEdges);
            }
        }

        private static double BoundSewnCurvePair(
            Geom_Curve ca,
            double af,
            double al,
            Geom_Curve cb,
            double bf,
            double bl,
            BoundPose pose,
            int depth = 0)
        {
            if (depth > 8 || ca == null || cb == null)
                throw new BoundUnavailable("Recursive or absent sewn 3D curve.");
            if (ca is Geom_TrimmedCurve ta)
            {
                using var ba = ta.BasisCurve();
                return BoundSewnCurvePair(ba, af, al, cb, bf, bl, pose, depth + 1);
            }
            if (cb is Geom_TrimmedCurve tb)
            {
                using var bb = tb.BasisCurve();
                return BoundSewnCurvePair(ca, af, al, bb, bf, bl, pose, depth + 1);
            }

            if (ca is Geom_Line la && cb is Geom_Line lb)
            {
                var pa = la.Position();
                var pb = lb.Position();
                var pb0 = lb.Value(bf);
                var pb1 = lb.Value(bl);
                var oaNom = pa.Location;
                var daNom = pa.Direction;
                double t0 = Math.Clamp((pb0.X - oaNom.X) * daNom.X + (pb0.Y - oaNom.Y) * daNom.Y + (pb0.Z - oaNom.Z) * daNom.Z, af, al);
                double t1 = Math.Clamp((pb1.X - oaNom.X) * daNom.X + (pb1.Y - oaNom.Y) * daNom.Y + (pb1.Z - oaNom.Z) * daNom.Z, af, al);

                var oa = BoundVector.From(pa.Location);
                var da = BoundVector.From(pa.Direction);
                var ob = BoundVector.From(pb.Location);
                var db = BoundVector.From(pb.Direction);

                var delta0 = (ob + db * I(bf)) - pose.Point(oa + da * I(t0));
                var delta1 = (ob + db * I(bl)) - pose.Point(oa + da * I(t1));
                return Math.Max(delta0.Norm.Hi, delta1.Norm.Hi);
            }

            if (ca is Geom_Circle cirA && cb is Geom_Circle cirB)
            {
                var pa = cirA.Position();
                var pb = cirB.Position();
                var xa = pose.Vector(BoundVector.From(pa.XDirection));
                var ya = pose.Vector(BoundVector.From(pa.YDirection));
                var xb = BoundVector.From(pb.XDirection);
                var yb = BoundVector.From(pb.YDirection);

                double cNom = pa.XDirection.X * pb.XDirection.X + pa.XDirection.Y * pb.XDirection.Y + pa.XDirection.Z * pb.XDirection.Z;
                double sNom = pa.YDirection.X * pb.XDirection.X + pa.YDirection.Y * pb.XDirection.Y + pa.YDirection.Z * pb.XDirection.Z;
                double phi = Math.Atan2(sNom, cNom);
                var trig = IntervalTrig.SinCosPhase(I(phi));

                double rotYx = -pa.XDirection.X * Math.Sin(phi) + pa.YDirection.X * Math.Cos(phi);
                double rotYy = -pa.XDirection.Y * Math.Sin(phi) + pa.YDirection.Y * Math.Cos(phi);
                double rotYz = -pa.XDirection.Z * Math.Sin(phi) + pa.YDirection.Z * Math.Cos(phi);
                double signY = (rotYx * pb.YDirection.X + rotYy * pb.YDirection.Y + rotYz * pb.YDirection.Z) >= 0.0 ? 1.0 : -1.0;

                var tildeXa = (xa * trig.Cos + ya * trig.Sin) * I(cirA.Radius());
                var tildeYa = (ya * trig.Cos - xa * trig.Sin) * I(signY * cirA.Radius());

                var centerErr = (pose.Point(BoundVector.From(pa.Location)) - BoundVector.From(pb.Location)).Norm;
                var xErr = (tildeXa - xb * I(cirB.Radius())).Norm;
                var yErr = (tildeYa - yb * I(cirB.Radius())).Norm;
                return (centerErr + xErr + yErr).Hi;
            }

            double spanLo = Math.Max(af, bf);
            double spanHi = Math.Min(al, bl);
            if (spanLo > spanHi)
                throw new BoundUnavailable("Sewn spline/conic parameter ranges are disjoint.");
            return RepresentationBounds.Curve(ca, cb, new BoundInterval(spanLo, spanHi), pose);
        }

        private static double PointToCurveEndpointUpper(TopoDS_Vertex vertex, Geom_Curve curve, double parameter, BoundPose pose)
        {
            if (vertex == null || vertex.IsNull())
                throw new BoundUnavailable("Sewn vertex missing.");
            using var loc = vertex.Location();
            if (!loc.IsIdentity())
                throw new BoundUnavailable("Sewn vertex location not audited.");

            var vPt = BoundVector.From(BRep_Tool.Pnt(vertex));
            var zero = BoundVector.From(0, 0, 0);
            var t = I(parameter);
            var cPt = new BoundVector(
                DirectionalBounds.Curve(curve, t, zero, BoundVector.From(1, 0, 0)).Range,
                DirectionalBounds.Curve(curve, t, zero, BoundVector.From(0, 1, 0)).Range,
                DirectionalBounds.Curve(curve, t, zero, BoundVector.From(0, 0, 1)).Range);
            return (vPt - pose.Point(cPt)).Norm.Hi;
        }

        private static bool TryBoundGeneratedPcurveTerminals(
            TopoDS_Shape processingSource,
            DatumResult datum,
            NumericalPolicy policy,
            out double maxEnvelopeErrorMm)
        {
            maxEnvelopeErrorMm = 0.0;
            try
            {
                var chain = datum.Scope.Chain;
                foreach (var end in new[] { datum.EndA, datum.EndB })
                {
                    int index = end.SourceSegmentIndex;
                    if (index != 0 && index != chain.Segments.Count - 1)
                        return false;
                    var portion = datum.Scope.LinePortions.Single(p => p.SourceSegmentIndex == index);
                    Vec3 origin, direction;
                    bool minimum = false;
                    if (chain.Segments.Count == 1)
                    {
                        direction = chain.Segments[0].StartTangent;
                        int refFace = chain.Segments[0].InnerFaceIndices.Count > 0
                            ? chain.Segments[0].InnerFaceIndices[0]
                            : chain.Segments[0].OuterFaceIndices[0];
                        origin = chain.SourcePatches[refFace].Support.Location;
                        var sign = BoundVector.From(end.OutwardTangent).Dot(BoundVector.From(direction));
                        if (sign.Hi < 0) minimum = true;
                        else if (sign.Lo <= 0) return false;
                    }
                    else
                    {
                        var anchor = index == 0 ? chain.Segments[index].End : chain.Segments[index].Start;
                        if (!anchor.HasValue) return false;
                        origin = anchor.Value;
                        direction = end.OutwardTangent;
                    }

                    using var portionFaces = BoundedGeometry.Faces(processingSource, portion.FaceIndices);
                    var frame = Frame.Initial(origin, direction, 0.0, policy);
                    var projected = BoundedGeometry.Project(portionFaces, frame, policy);
                    double measured = minimum ? projected.MinMm : projected.MaxMm;
                    double nominal = minimum ? end.Projection.MinMm : end.Projection.MaxMm;
                    double err = (I(Math.Abs(measured - nominal)) + I(projected.NumericalResolutionMm) + I(policy.InputMaxToleranceMm)).Hi;
                    maxEnvelopeErrorMm = Math.Max(maxEnvelopeErrorMm, err);
                }
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static bool TryBoundRigidTransformedFace(
            TopoDS_Face origFace,
            TopoDS_Face prefuseFace,
            StationedTransform srcToStraight,
            NumericalPolicy policy,
            out double upperMm)
        {
            upperMm = 0.0;
            try
            {
                using var la = new TopLoc_Location();
                using var lb = new TopLoc_Location();
                using var sa = BRep_Tool.Surface(origFace, la);
                using var sb = BRep_Tool.Surface(prefuseFace, lb);
                if (sa == null || sb == null || !la.IsIdentity() || !lb.IsIdentity())
                    return false;

                var pose = new BoundPose(srcToStraight);
                using var at = new FaceTrims(origFace, sa);
                using var bt = new FaceTrims(prefuseFace, sb);
                double supportUpper = RepresentationBounds.Surface(sa, sb, UvEnclosure.Hull(at.Box, bt.Box), pose);

                var edgesA = PartitionTopology.Items(origFace, TopAbs_ShapeEnum.EDGE);
                var edgesB = PartitionTopology.Items(prefuseFace, TopAbs_ShapeEnum.EDGE);
                double curveUpper = 0.0;
                try
                {
                    if (edgesA.Count == 0 || edgesA.Count != edgesB.Count)
                        return false;
                    for (int i = 0; i < edgesA.Count; i++)
                    {
                        using var ea = edgesA[i].ToEdge();
                        using var eb = edgesB[i].ToEdge();
                        double af = 0, al = 0, bf = 0, bl = 0;
                        using var locA = new TopLoc_Location();
                        using var locB = new TopLoc_Location();
                        using var ca = BRep_Tool.Curve(ea, locA, ref af, ref al);
                        using var cb = BRep_Tool.Curve(eb, locB, ref bf, ref bl);
                        double paramGuard = 128 * policy.RelativeFloor * Math.Max(1.0, Math.Max(Math.Max(Math.Abs(af), Math.Abs(al)), Math.Max(Math.Abs(bf), Math.Abs(bl))));
                        if (ca == null || cb == null || !locA.IsIdentity() || !locB.IsIdentity() ||
                            Math.Abs(af - bf) > paramGuard || Math.Abs(al - bl) > paramGuard)
                            return false;
                        double spanLo = Math.Min(af, bf);
                        double spanHi = Math.Max(al, bl);
                        curveUpper = Math.Max(curveUpper, RepresentationBounds.Curve(ca, cb, new BoundInterval(spanLo, spanHi), pose));

                        using var va0 = TopExp.FirstVertex(ea, false);
                        using var vb0 = TopExp.FirstVertex(eb, false);
                        using var va1 = TopExp.LastVertex(ea, false);
                        using var vb1 = TopExp.LastVertex(eb, false);
                        using var lva0 = va0.Location();
                        using var lvb0 = vb0.Location();
                        using var lva1 = va1.Location();
                        using var lvb1 = vb1.Location();
                        if (!lva0.IsIdentity() || !lvb0.IsIdentity() || !lva1.IsIdentity() || !lvb1.IsIdentity())
                            return false;
                        curveUpper = Math.Max(curveUpper, (pose.Point(BoundVector.From(BRep_Tool.Pnt(va0))) - BoundVector.From(BRep_Tool.Pnt(vb0))).Norm.Hi);
                        curveUpper = Math.Max(curveUpper, (pose.Point(BoundVector.From(BRep_Tool.Pnt(va1))) - BoundVector.From(BRep_Tool.Pnt(vb1))).Norm.Hi);
                    }
                }
                finally
                {
                    PartitionTopology.Dispose(edgesA);
                    PartitionTopology.Dispose(edgesB);
                }

                double maxGuard = Math.Min(0.005, policy.MaxWorkingLinearMm);
                string shaA = HashFingerprint(PartitionTopology.Fingerprint(origFace));
                string shaB = HashFingerprint(PartitionTopology.Fingerprint(prefuseFace));
                var adoptA = NonlinearMaterialAdoption.RepairFace(origFace, shaA, maxGuard);
                var adoptB = NonlinearMaterialAdoption.RepairFace(prefuseFace, shaB, maxGuard);
                if (!adoptA.Complete || !adoptA.AcceptedRepairUpperMm.HasValue ||
                    !adoptB.Complete || !adoptB.AcceptedRepairUpperMm.HasValue)
                    return false;

                upperMm = (I(supportUpper) + I(curveUpper) + I(adoptA.AcceptedRepairUpperMm.Value) + I(adoptB.AcceptedRepairUpperMm.Value)).Hi;
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static bool IsUnresolvedOrStructuralFailure(ValidationMetric metric) =>
            metric == null ||
            !metric.UpperBoundMm.HasValue ||
            (metric.Status == "Failed" && metric.LowerBoundMm <= 0.05);

        private static string HashFingerprint(string fp) =>
            Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(fp))).ToLowerInvariant();
    }
}
