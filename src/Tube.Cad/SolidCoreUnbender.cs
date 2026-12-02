using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using Macad.Occt;
using Tube.Contracts;
using Tube.Domain;

namespace Tube.Cad
{
    internal static class SolidCoreUnbender
    {
        private static readonly double SinHalfDegree = Math.Sin(0.5 * Math.PI / 180.0);

        internal static StepRoundTripExecution Execute(
            string fullInputPath,
            string expectedInputSha256,
            string fullOutputDir,
            string jobId,
            string startEndId,
            double angularOffsetDegrees,
            Macad.Occt.TopoDS_Shape processingShape,
            StepDocument profile,
            SolidFacts sourceFacts,
            SolidFacts processingFacts,
            string[] baseLimitations,
            NumericalPolicy policy,
            DatumResult datum,
            Func<DatumResult, PreviewArtifact> buildSourcePreview,
            string customOutputStem,
            double? assumedWallThicknessMm,
            Action<JobState> onState,
            CancellationToken cancellation)
        {
            if (!assumedWallThicknessMm.HasValue)
            {
                throw new CadException(
                    "SolidCoreTubeUnsupported",
                    "Solid-core rod has no inner bore (ID = 0); wall thickness t cannot be invented. Assign Wall t (mm) or Solid Rod (t = 0) before unbending.");
            }

            double wallMm = assumedWallThicknessMm.Value;
            double odMm = datum.Scope.Chain.OuterDiameterMm;
            if (!double.IsFinite(wallMm) || wallMm < 0.0)
                throw new CadException("InvalidAssumedWallThickness", "Assumed wall thickness t must be a finite non-negative number.");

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

            onState?.Invoke(JobState.Processing);
            cancellation.ThrowIfCancellationRequested();

            var extraLimits = new List<string>(baseLimitations ?? Array.Empty<string>())
            {
                "SolidCoreCadInput_MissingInnerBore",
                wallMm > 0.0
                    ? string.Format(CultureInfo.InvariantCulture, "AssumedWallThicknessMm_{0:0.###}", wallMm)
                    : "SolidRodZeroBoreMode"
            };

            TopoDS_Shape unbentBar = null;
            TopoDS_Shape finalSolid = null;
            try
            {
                unbentBar = BuildUnbentSolidCoreBar(processingShape, policy, datum, cancellation);
                cancellation.ThrowIfCancellationRequested();

                double effectiveInnerDiameterMm = 0.0;
                if (wallMm > 0.0)
                {
                    double nominalInnerRadius = 0.5 * odMm - wallMm;
                    double cutRadius = ResolveSafeBoreCutRadius(unbentBar, nominalInnerRadius, 0.5 * odMm, extraLimits);
                    effectiveInnerDiameterMm = 2.0 * nominalInnerRadius;
                    finalSolid = SubtractCoaxialZThroughBore(unbentBar, cutRadius, wallMm, cancellation);
                }
                else
                {
                    finalSolid = ExtractSingleSolidAndEnsureExactValid(unbentBar, cancellation, "SolidRod");
                    unbentBar = null;
                }

                onState?.Invoke(JobState.Validating);
                var exportFacts = SolidInspector.Inspect(finalSolid);
                if (!exportFacts.Valid || !exportFacts.ExactValid || exportFacts.SolidCount != 1 || exportFacts.VolumeMm3 <= 0)
                    throw new CadException("InvalidAssumedWallThickness", "Constructed +Z solid failed exact B-rep validation.");

                onState?.Invoke(JobState.Exporting);
                string stagingPath = Path.Combine(fullOutputDir, "tmp_" + jobId.Substring(0, 8) + ".step");
                try
                {
                    var exportedProfile = StepGateway.ExportVerified(finalSolid, exportFacts, stagingPath);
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
                        double volRatio = reimportedFacts.VolumeMm3 / exportFacts.VolumeMm3;
                        if (Math.Abs(volRatio - 1.0) >= 0.001)
                            throw new CadException("RoundTripVolumeDrift", "Re-imported straight STEP volume drifted beyond 0.1%.");

                        translatorBound = StepRoundTripVerifier.MeasureRoundTripBoundMm(
                            finalSolid,
                            reimported.Shape,
                            reimportedFacts,
                            exportedExactValid: exportFacts.ExactValid,
                            cancellation: cancellation);
                    }

                    if (!double.IsFinite(translatorBound) || translatorBound < 0 || translatorBound > 0.005)
                        throw new CadException("RoundTripToleranceExceeded", FormattableString.Invariant($"P12 round-trip bound ({translatorBound:F6} mm) exceeded 0.005 mm working guard."));

                    double? stage1Bound = sourceFacts != null && double.IsFinite(sourceFacts.MaxToleranceMm)
                        ? sourceFacts.MaxToleranceMm
                        : policy.InputMaxToleranceMm;
                    double? stage3Bound = ErrorBudgetLedger.ComputeStage3CarrierDatumBoundMm(
                        processingShape,
                        datum,
                        policy,
                        out string stage3Note);

                    var stageDtos = new[]
                    {
                        new ErrorBudgetStageDto
                        {
                            StageId = "raw-step-transfer",
                            UpperBoundMm = stage1Bound,
                            Status = stage1Bound.HasValue ? "Verified" : "Unresolved",
                            Note = "Source STEP entity tolerance envelope on outer solid-core B-rep"
                        },
                        new ErrorBudgetStageDto
                        {
                            StageId = "normalization-material",
                            UpperBoundMm = processingFacts != null ? processingFacts.MaxToleranceMm : (double?)null,
                            Status = processingFacts != null ? "Verified" : "SkippedInFastMode",
                            Note = "Calibrated curve-on-surface tolerance on solid-core source B-rep"
                        },
                        new ErrorBudgetStageDto
                        {
                            StageId = "source-carrier-datum",
                            UpperBoundMm = stage3Bound,
                            Status = stage3Bound.HasValue ? "Verified" : "Unresolved",
                            Note = stage3Note
                        },
                        new ErrorBudgetStageDto
                        {
                            StageId = "unbend-assembly-material",
                            UpperBoundMm = null,
                            Status = wallMm > 0.0 ? "AssumedWallBore" : "SolidRodUnbend",
                            Note = wallMm > 0.0
                                ? string.Format(CultureInfo.InvariantCulture, "Synthetic coaxial +Z inner bore subtracted for user-assigned wall t = {0:0.###} mm (ID = {1:0.###} mm)", wallMm, effectiveInnerDiameterMm)
                                : "Solid-core rod straightened along +Z without inner bore (t = 0)"
                        },
                        new ErrorBudgetStageDto
                        {
                            StageId = "p12-step-transfer",
                            UpperBoundMm = translatorBound,
                            Status = "Verified",
                            Note = "Analytical AP203 round-trip directional envelope delta plus re-imported entity tolerance bound"
                        }
                    };

                    string certStatus = wallMm > 0.0 ? "AssumedWallSolidCore_Unverified" : "SolidRodUnbend_Unverified";
                    var sourcePreview = buildSourcePreview != null ? buildSourcePreview(datum) : null;
                    var straightPreview = PreviewMesher.BuildStraightPreview(finalSolid, jobId, expectedInputSha256, datum);

                    cancellation.ThrowIfCancellationRequested();
                    string finalStepPath = AllocateOutputPath(fullOutputDir, fullInputPath, startEndId, angularOffsetDegrees, jobId, customOutputStem);
                    File.Move(stagingPath, finalStepPath, false);
                    string outputSha = ComputeFileSha256(finalStepPath);

                    extraLimits.Add("StepParserEntityTransferConditionalOnAp203Preflight");
                    extraLimits.Add("PreviewMeshIsDisplayApproximationOnly");

                    var carrierSummaries = BuildCarrierSummaries(datum);
                    var ybcSchedule = YbcAnalyzer.BuildSchedule(datum, policy);
                    var ybcDtos = YbcAnalyzer.ToDtos(ybcSchedule);

                    var datumSummary = new DatumSummaryDto
                    {
                        StartEndId = datum.StartEndId,
                        AngularOffsetDegrees = angularOffsetDegrees,
                        InitialBendRollDegrees = YbcAnalyzer.ComputeInitialBendRollDegrees(datum, ybcSchedule),
                        HasLaserCutFeatures = YbcAnalyzer.DetectHasLaserCutFeatures(datum),
                        OuterDiameterMm = odMm,
                        InnerDiameterMm = effectiveInnerDiameterMm,
                        DevelopedLengthMm = datum.TotalLengthMm,
                        EndAX = datum.EndA.Marker.X,
                        EndAY = datum.EndA.Marker.Y,
                        EndAZ = datum.EndA.Marker.Z,
                        EndBX = datum.EndB.Marker.X,
                        EndBY = datum.EndB.Marker.Y,
                        EndBZ = datum.EndB.Marker.Z
                    };

                    return new StepRoundTripExecution
                    {
                        StepExportCompleted = true,
                        OutputStepPath = finalStepPath,
                        OutputStepSha256 = outputSha,
                        CertificationStatus = certStatus,
                        ComposedErrorUpperBoundMm = null,
                        AdoptedFaceCount = exportFacts.FaceCount,
                        TotalEvaluatedFaceCount = exportFacts.FaceCount,
                        Schema = profile.Schema,
                        SourceLengthUnitToMm = profile.LengthUnitToMm,
                        SourceFacts = sourceFacts,
                        ProcessingFacts = processingFacts,
                        JoinedFacts = exportFacts,
                        ReimportedFacts = reimportedFacts,
                        Datum = datumSummary,
                        CarrierSegments = carrierSummaries,
                        YbcRows = ybcDtos,
                        ErrorBudgetStages = stageDtos,
                        SourcePreview = sourcePreview,
                        StraightPreview = straightPreview,
                        FaceReports = Array.Empty<NativeRepairReport>(),
                        GeometryVerification = null,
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
            finally
            {
                unbentBar?.Dispose();
                finalSolid?.Dispose();
            }
        }

        private static TopoDS_Shape BuildUnbentSolidCoreBar(
            TopoDS_Shape processingShape,
            NumericalPolicy policy,
            DatumResult datum,
            CancellationToken cancellation)
        {
            var scope = datum.Scope;
            var chain = scope.Chain;
            double outerRadius = 0.5 * chain.OuterDiameterMm;
            int m = datum.Segments.Count;

            // Fast path 1: single straight solid bar (e.g., 26.7 1660 fishmouth bar, 42.2 960 notched bar)
            if (m == 1)
            {
                var trsf = RigidMatrix.Forward(datum.Segments[0].StraightTransform);
                using var history = new BRepBuilderAPI_Transform(processingShape, trsf, true, false);
                if (!history.IsDone())
                    throw new CadException("UnbendCorrespondenceFailure", "Solid-core straight rigid transform failed.");
                var transformed = history.Shape();
                PlanarTrimTransport.Preserve(processingShape, transformed, history);
                return transformed;
            }

            // Determine which DatumSegments carry non-carrier payload/cut faces vs pure right circular cylinders
            var segHasPayload = new bool[m];
            for (int pos = 0; pos < m; pos++)
            {
                var dseg = datum.Segments[pos];
                if (dseg.Kind == CarrierSegmentKind.Arc)
                {
                    segHasPayload[pos] = false;
                    continue;
                }

                int srcIdx = dseg.SourceSegmentIndex;
                if (chain.IsClosedLoopSplit && (srcIdx == 0 || srcIdx == chain.Segments.Count - 1))
                {
                    segHasPayload[pos] = false;
                    continue;
                }

                // A Line segment is pure cylinder iff it is an internal segment (bounded by 2 CarrierRings) with zero payload faces
                bool isTerminalOpenLine = !chain.IsClosedLoopSplit && (srcIdx == 0 || srcIdx == chain.Segments.Count - 1);
                var outerSet = new HashSet<int>(chain.Segments[srcIdx].OuterFaceIndices);
                bool anyPayloadFace = false;
                for (int f = 0; f < scope.FaceSegmentIndices.Count; f++)
                {
                    if (scope.FaceSegmentIndices[f] == srcIdx && !outerSet.Contains(f))
                    {
                        anyPayloadFace = true;
                        break;
                    }
                }

                segHasPayload[pos] = isTerminalOpenLine || anyPayloadFace;
            }

            // Fast path 2: ALL segments are pure cylinders (e.g., closed-hoop cang truoc & can_sau in tube_only.STEP!)
            if (segHasPayload.All(x => !x))
            {
                using var cylMaker = new BRepPrimAPI_MakeCylinder(
                    new Ax2(new Pnt(0, 0, 0), new Dir(0, 0, 1)),
                    outerRadius,
                    datum.TotalLengthMm);
                cylMaker.Build();
                if (!cylMaker.IsDone())
                    throw new CadException("UnbendCorrespondenceFailure", "Pure solid-core cylinder construction failed.");
                return cylMaker.Shape();
            }

            // General path (e.g., mix_type[34] cang truoc with 2 welded mounting tabs, or open bent bar with fishmouth ends):
            // Build closed 3D solid pieces along +Z (coalescing contiguous pure-cylinder spans) and fuse them cleanly!
            var sourceFaces = PartitionTopology.Items(processingShape, TopAbs_ShapeEnum.FACE);
            var sourceEdges = new List<TopoDS_Shape>();
            BRepBuilderAPI_Copy copier = null;
            TopoDS_Shape copiedSource = null;
            var capFaces = new TopoDS_Face[chain.Interfaces.Count];
            var zPieces = new List<TopoDS_Shape>();

            try
            {
                using (var edgeMap = new TopTools_IndexedMapOfShape())
                {
                    foreach (var face in sourceFaces)
                    using (var exp = new TopExp_Explorer(face, TopAbs_ShapeEnum.EDGE, TopAbs_ShapeEnum.SHAPE))
                    {
                        for (; exp.More(); exp.Next())
                        {
                            using var edge = exp.Current();
                            if (edgeMap.Add(edge) > sourceEdges.Count)
                                sourceEdges.Add(edge.Oriented(edge.Orientation()));
                        }
                    }
                }

                copier = new BRepBuilderAPI_Copy(processingShape, false, false);
                copiedSource = copier.Shape();

                // Build single-wire planar disk caps at every CarrierInterface in source space
                for (int i = 0; i < chain.Interfaces.Count; i++)
                {
                    cancellation.ThrowIfCancellationRequested();
                    var ring = chain.Interfaces[i];
                    var normal = chain.Segments[i].EndTangent;
                    using var outerWire = BuildSourceOuterRingWire(sourceFaces, sourceEdges, copier, scope, i, ring.OuterEdgeIndices);
                    using var faceMaker = new BRepBuilderAPI_MakeFace(
                        new Pln(new Pnt(ring.Center.X, ring.Center.Y, ring.Center.Z), new Dir(normal.X, normal.Y, normal.Z)),
                        outerWire,
                        true);
                    if (!faceMaker.IsDone())
                        throw new CadException("PartitionCorrespondenceFailure", "Solid-core planar disk cap construction failed at interface " + i + ".");
                    capFaces[i] = faceMaker.Face();
                }

                int pos = 0;
                while (pos < m)
                {
                    cancellation.ThrowIfCancellationRequested();
                    if (!segHasPayload[pos])
                    {
                        double zStart = datum.Segments[pos].StartStationMm;
                        int endPos = pos;
                        while (endPos + 1 < m && !segHasPayload[endPos + 1])
                            endPos++;
                        double zEnd = datum.Segments[endPos].EndStationMm;

                        // Slight 0.02 mm axial overlap into adjacent payload-bearing Line segments (strictly within the verified payload-free interface clearance!)
                        // guarantees transverse 3D solid union in BRepAlgoAPI_Fuse with zero coplanar circle tangency issues.
                        double padStart = pos > 0 ? Math.Min(0.02, 0.25 * policy.InterfaceClearanceMm) : 0.0;
                        double padEnd = endPos < m - 1 ? Math.Min(0.02, 0.25 * policy.InterfaceClearanceMm) : 0.0;
                        double z0 = zStart - padStart;
                        double z1 = zEnd + padEnd;

                        using var cylMaker = new BRepPrimAPI_MakeCylinder(
                            new Ax2(new Pnt(0, 0, z0), new Dir(0, 0, 1)),
                            outerRadius,
                            z1 - z0);
                        cylMaker.Build();
                        if (!cylMaker.IsDone())
                            throw new CadException("UnbendCorrespondenceFailure", "Coalesced +Z cylinder segment construction failed.");
                        zPieces.Add(cylMaker.Shape());
                        pos = endPos + 1;
                    }
                    else
                    {
                        var dseg = datum.Segments[pos];
                        int srcIdx = dseg.SourceSegmentIndex;
                        var regionFaces = new List<TopoDS_Shape>();
                        try
                        {
                            for (int f = 0; f < sourceFaces.Count; f++)
                            {
                                if (scope.FaceSegmentIndices[f] == srcIdx)
                                {
                                    using var mapped = copier.ModifiedShape(sourceFaces[f]);
                                    regionFaces.Add(mapped.Oriented(sourceFaces[f].Orientation()));
                                }
                            }
                            if (srcIdx > 0)
                                regionFaces.Add(capFaces[srcIdx - 1].Reversed());
                            if (srcIdx < capFaces.Length)
                                regionFaces.Add(capFaces[srcIdx].Oriented(TopAbs_Orientation.FORWARD));

                            using var srcRegionSolid = PartitionTopology.Solid(regionFaces);
                            var trsf = RigidMatrix.Forward(dseg.StraightTransform);
                            using var xform = new BRepBuilderAPI_Transform(srcRegionSolid, trsf, true, false);
                            if (!xform.IsDone())
                                throw new CadException("UnbendCorrespondenceFailure", "Solid-core payload straight transform failed.");
                            var zPiece = xform.Shape();
                            PlanarTrimTransport.Preserve(srcRegionSolid, zPiece, xform);
                            zPieces.Add(zPiece);
                        }
                        finally
                        {
                            PartitionTopology.Dispose(regionFaces);
                        }
                        pos++;
                    }
                }

                TopoDS_Shape current = zPieces[0];
                zPieces[0] = null;
                for (int k = 1; k < zPieces.Count; k++)
                {
                    cancellation.ThrowIfCancellationRequested();
                    using var fuse = new BRepAlgoAPI_Fuse(current, zPieces[k]);
                    current.Dispose();
                    current = null;
                    if (!fuse.IsDone())
                        throw new CadException("UnbendCorrespondenceFailure", "Boolean union of +Z solid-core segments failed.");
                    current = fuse.Shape();
                }

                return current;
            }
            finally
            {
                foreach (var p in zPieces) p?.Dispose();
                foreach (var c in capFaces) c?.Dispose();
                copiedSource?.Dispose();
                copier?.Dispose();
                PartitionTopology.Dispose(sourceEdges);
                PartitionTopology.Dispose(sourceFaces);
            }
        }

        private static TopoDS_Wire BuildSourceOuterRingWire(
            List<TopoDS_Shape> sourceFaces,
            List<TopoDS_Shape> sourceEdges,
            BRepBuilderAPI_Copy copier,
            ScopeResult scope,
            int interfaceIdx,
            IReadOnlyList<int> ringEdgeIndices)
        {
            var found = new List<TopoDS_Edge>();
            try
            {
                // Left side of interfaceIdx is segment interfaceIdx (except on closed-loop split interface Last where segment Last has 0 faces -> use right side segment interfaceIdx+1 / 0!)
                int ownerSeg = interfaceIdx;
                bool leftHasFaces = Enumerable.Range(0, sourceFaces.Count).Any(i => scope.FaceSegmentIndices[i] == ownerSeg);
                bool useRightSide = !leftHasFaces;
                if (useRightSide)
                    ownerSeg = 0;

                for (int f = 0; f < sourceFaces.Count; f++)
                {
                    if (scope.FaceSegmentIndices[f] != ownerSeg)
                        continue;
                    using var mappedFace = copier.ModifiedShape(sourceFaces[f]);
                    using var orientedFace = mappedFace.Oriented(sourceFaces[f].Orientation());
                    using var exp = new TopExp_Explorer(orientedFace, TopAbs_ShapeEnum.EDGE, TopAbs_ShapeEnum.SHAPE);
                    for (; exp.More(); exp.Next())
                    {
                        using var edge = exp.Current();
                        foreach (int eIdx in ringEdgeIndices)
                        {
                            using var expected = copier.ModifiedShape(sourceEdges[eIdx]);
                            if (edge.IsSame(expected))
                            {
                                if (useRightSide)
                                {
                                    found.Add(edge.ToEdge());
                                }
                                else
                                {
                                    using var rev = edge.Reversed();
                                    found.Add(rev.ToEdge());
                                }
                                break;
                            }
                        }
                    }
                }

                if (found.Count != ringEdgeIndices.Count)
                    throw new CadException("PartitionCorrespondenceFailure", "Solid-core interface ring has missing or repeated outer edge uses.");

                var ordered = new List<TopoDS_Edge> { found[0] };
                var remaining = found.Skip(1).ToList();
                using (var start = TopExp.FirstVertex(found[0], true))
                {
                    while (remaining.Count > 0)
                    {
                        using var end = TopExp.LastVertex(ordered[ordered.Count - 1], true);
                        var next = remaining.Where(e =>
                        {
                            using var first = TopExp.FirstVertex(e, true);
                            return first.IsSame(end);
                        }).ToArray();
                        if (next.Length != 1)
                            throw new CadException("PartitionCorrespondenceFailure", "Solid-core interface ring does not form a unique closed cycle.");
                        ordered.Add(next[0]);
                        remaining.Remove(next[0]);
                    }
                    using (var end = TopExp.LastVertex(ordered[ordered.Count - 1], true))
                    {
                        if (!end.IsSame(start))
                            throw new CadException("PartitionCorrespondenceFailure", "Solid-core interface ring has a vertex gap.");
                    }
                }

                var wire = new TopoDS_Wire();
                try
                {
                    using var builder = new BRep_Builder();
                    builder.MakeWire(wire);
                    foreach (var edge in ordered)
                        builder.Add(wire, edge);
                    wire.Closed(true);
                    return wire;
                }
                catch
                {
                    wire.Dispose();
                    throw;
                }
            }
            finally
            {
                foreach (var e in found)
                    e.Dispose();
            }
        }

        private static double ResolveSafeBoreCutRadius(
            TopoDS_Shape unbentBar,
            double nominalInnerRadius,
            double outerRadius,
            List<string> limitations)
        {
            double cutRadius = nominalInnerRadius;
            using (var exp = new TopExp_Explorer(unbentBar, TopAbs_ShapeEnum.FACE, TopAbs_ShapeEnum.SHAPE))
            {
                for (; exp.More(); exp.Next())
                {
                    using var fs = exp.Current();
                    using var face = fs.ToFace();
                    using var adaptor = new BRepAdaptor_Surface(face, false);
                    if (adaptor.GetSurfaceType() != GeomAbs_SurfaceType.Cylinder)
                        continue;

                    using var cyl = adaptor.Cylinder();
                    var ax = cyl.Axis();
                    var dir = new Vec3(ax.Direction.X, ax.Direction.Y, ax.Direction.Z);
                    var zAxis = new Vec3(0, 0, 1);
                    if (dir.Cross(zAxis).Length > SinHalfDegree)
                        continue;

                    var loc = new Vec3(ax.Location.X, ax.Location.Y, ax.Location.Z);
                    if (loc.Cross(zAxis).Length > 0.05)
                        continue;

                    double rFace = cyl.Radius();
                    if (Math.Abs(rFace - outerRadius) <= 0.03)
                        continue;

                    if (Math.Abs(rFace - cutRadius) <= 0.025 && rFace + 0.03 < outerRadius - 0.1)
                    {
                        cutRadius = Math.Max(cutRadius, rFace + 0.03);
                    }
                }
            }

            if (cutRadius > nominalInnerRadius + 1e-6)
                limitations.Add("CoaxialExternalNotchTangencyOpenedBy0p03mm");

            return cutRadius;
        }

        private static TopoDS_Shape SubtractCoaxialZThroughBore(
            TopoDS_Shape unbentBar,
            double boreRadiusMm,
            double wallMm,
            CancellationToken cancellation)
        {
            var barFacts = SolidInspector.Inspect(unbentBar);
            double zStart = barFacts.MinZ - 5.0;
            double zLen = Math.Max(10.0, (barFacts.MaxZ - barFacts.MinZ) + 10.0);

            using var boreMaker = new BRepPrimAPI_MakeCylinder(
                new Ax2(new Pnt(0, 0, zStart), new Dir(0, 0, 1)),
                boreRadiusMm,
                zLen);
            boreMaker.Build();
            if (!boreMaker.IsDone())
                throw new CadException("UnbendCorrespondenceFailure", "Coaxial +Z bore tool cylinder creation failed.");

            using var boreShape = boreMaker.Shape();
            using var cutOp = new BRepAlgoAPI_Cut(unbentBar, boreShape);
            if (!cutOp.IsDone())
                throw new CadException("InvalidAssumedWallThickness", "Boolean bore subtraction failed for assumed wall t = " + wallMm.ToString("0.###", CultureInfo.InvariantCulture) + " mm.");

            using var cutResult = cutOp.Shape();
            return ExtractSingleSolidAndEnsureExactValid(cutResult, cancellation, "AssumedWallBore");
        }

        private static TopoDS_Shape ExtractSingleSolidAndEnsureExactValid(
            TopoDS_Shape candidate,
            CancellationToken cancellation,
            string contextLabel)
        {
            var solids = PartitionTopology.Items(candidate, TopAbs_ShapeEnum.SOLID);
            TopoDS_Shape singleSolid = null;
            try
            {
                if (solids.Count != 1)
                {
                    throw new CadException(
                        "InvalidAssumedWallThickness",
                        contextLabel + " produced " + solids.Count.ToString(CultureInfo.InvariantCulture) + " solids instead of 1 connected solid.");
                }
                singleSolid = solids[0];
                solids[0] = null;
            }
            finally
            {
                for (int i = 0; i < solids.Count; i++)
                    solids[i]?.Dispose();
            }

            try
            {
                var facts = SolidInspector.Inspect(singleSolid);
                if (!facts.Valid || facts.SolidCount != 1 || facts.VolumeMm3 <= 0)
                    throw new CadException("InvalidAssumedWallThickness", contextLabel + " produced an invalid or non-positive solid.");

                if (facts.ExactValid)
                {
                    var ret = singleSolid;
                    singleSolid = null;
                    return ret;
                }

                using var normalized = PcurveNormalizer.NormalizeCore(
                    singleSolid,
                    facts,
                    auditClosedReferences: false,
                    cancellation: cancellation,
                    verifyReference: false);
                var normShape = normalized.DetachShape();
                var normSolids = PartitionTopology.Items(normShape, TopAbs_ShapeEnum.SOLID);
                try
                {
                    if (normSolids.Count == 1)
                    {
                        var extracted = normSolids[0];
                        normSolids[0] = null;
                        normShape.Dispose();
                        return extracted;
                    }
                    return normShape;
                }
                finally
                {
                    for (int i = 0; i < normSolids.Count; i++)
                        normSolids[i]?.Dispose();
                }
            }
            finally
            {
                singleSolid?.Dispose();
            }
        }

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

        private static string AllocateOutputPath(string outputDir, string sourcePath, string startEndId, double offsetDeg, string jobId, string customOutputStem)
        {
            string rawStem = !string.IsNullOrWhiteSpace(customOutputStem)
                ? customOutputStem
                : Path.GetFileNameWithoutExtension(sourcePath);
            string stem = StepRoundTripVerifier.SanitizeFileStem(rawStem);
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

        private static string ComputeFileSha256(string path)
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            return Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
        }
    }
}
