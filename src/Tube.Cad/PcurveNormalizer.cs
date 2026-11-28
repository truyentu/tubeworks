using System;
using System.Collections.Generic;
using System.Threading;
using Macad.Occt;
using Tube.Domain;

namespace Tube.Cad
{
    public sealed class PcurveAdjustment
    {
        public int FaceIndex { get; internal set; }
        public int EdgeOccurrenceIndex { get; internal set; }
        public string Action { get; internal set; }
        public double PreviousToleranceMm { get; internal set; }
        public double RequestedProjectionMm { get; internal set; }
        public double ReachedProjectionMm { get; internal set; }
        public double MeasuredDeviationMm { get; internal set; }
        public double RequiredToleranceMm { get; internal set; }
    }

    public sealed class PcurveNormalizationReport
    {
        public string Version => "explicit-pcurve-1";
        public string Reason => "ImporterPcurveCorrespondenceAndApproximateToleranceEstimation";
        public bool GeometryCertified => false;
        public double WorkingGuardMm { get; internal set; }
        public SolidFacts SourceFacts { get; internal set; }
        public SolidFacts NormalizedFacts { get; internal set; }
        public int PcurveRebuilds { get; internal set; }
        public int ToleranceUpdateOccurrences { get; internal set; }
        public double MaximumDeviationBeforeMm { get; internal set; }
        public double MaximumDeviationAfterMm { get; internal set; }
        public NormalizationReferenceVerification ReferenceVerification { get; internal set; }
        // Pair indexes describe this diagnostic traversal, never persistent feature identities.
        public List<PcurveAdjustment> Adjustments { get; } = new List<PcurveAdjustment>();
    }

    public sealed class NormalizedSolid : IDisposable
    {
        public TopoDS_Shape Shape { get; private set; }
        public PcurveNormalizationReport Report { get; }
        internal NormalizedSolid(TopoDS_Shape shape, PcurveNormalizationReport report) { Shape = shape; Report = report; }
        internal TopoDS_Shape DetachShape() { var shape = Shape; Shape = null; return shape; }
        public void Dispose() { Shape?.Dispose(); Shape = null; }
    }

    // Explicit processing operation, called only while holding CadSession's lock.
    // All edits are confined to an independent copy. No 3D curve or surface is replaced.
    public static class PcurveNormalizer
    {
        public static NormalizedSolid Normalize(TopoDS_Shape input, double maximumToleranceMm = NumericalPolicy.InitialMaxWorkingLinearMm,bool auditClosedReferences=false)
            => NormalizeCore(input, null, maximumToleranceMm, auditClosedReferences, CancellationToken.None, verifyReference: true);

        internal static NormalizedSolid NormalizeCore(TopoDS_Shape input, SolidFacts precomputedSourceFacts, double maximumToleranceMm = NumericalPolicy.InitialMaxWorkingLinearMm, bool auditClosedReferences = false, CancellationToken cancellation = default, bool verifyReference = true)
        {
            if (!double.IsFinite(maximumToleranceMm) || maximumToleranceMm <= 0 || maximumToleranceMm > NumericalPolicy.InitialMaxWorkingLinearMm)
                throw new CadException("InvalidNormalizationPolicy", "Normalization requires a positive finite guard no greater than the initial0.005mm working guard.");
            cancellation.ThrowIfCancellationRequested();
            var source = precomputedSourceFacts ?? SolidInspector.Inspect(input);
            if (!source.Valid || source.SolidCount != 1 || source.VolumeMm3 <= 0)
                throw new CadException("InvalidSolid", "Explicit normalization requires one default-valid solid with positive volume.");
            if (source.MaxToleranceMm > maximumToleranceMm)
                throw new CadException("QualityFailure", "Source entity tolerance already exceeds the normalization working guard.");

            var report = new PcurveNormalizationReport { WorkingGuardMm = maximumToleranceMm, SourceFacts = source };
            TopoDS_Shape candidate = null;
            try
            {
                using var copier = new BRepBuilderAPI_Copy(input, true, false);
                candidate = copier.Shape();
                using (var builder = new BRep_Builder())
                {
                    var measurements = Measure(candidate, cancellation);
                    report.MaximumDeviationBeforeMm = MaximumDeviation(measurements);
                    bool needsProjection = false;
                    foreach (var pair in measurements)
                        if (RequiredTolerance(pair, source.NativeLinearResolutionMm) > maximumToleranceMm) needsProjection = true;

                    if (needsProjection)
                    {
                        var targets = new HashSet<string>();
                        foreach (var pair in measurements) if (pair.Deviation > pair.Tolerance) targets.Add(Key(pair.Face, pair.Edge));
                        using (var rebuiltEdges = new TopTools_MapOfShape())
                        {
                            ForEachPair(candidate, (face, edge, faceIndex, edgeIndex) =>
                            {
                                cancellation.ThrowIfCancellationRequested();
                                if (!targets.Contains(Key(faceIndex, edgeIndex))) return;
                                if (BRep_Tool.IsClosed(edge, face))
                                    throw new CadException("PcurveNormalizationUnsupported", "Reconstruction of a failed periodic seam pcurve is not supported.");
                                using (var adaptor = new BRepAdaptor_Surface(face))
                                {
                                    var type = adaptor.GetSurfaceType();
                                    if (type != GeomAbs_SurfaceType.Cylinder && type != GeomAbs_SurfaceType.BSplineSurface)
                                        throw new CadException("PcurveNormalizationUnsupported", "Failed pcurve reconstruction is supported only on cylinder and B-spline supports.");
                                    double budget = type == GeomAbs_SurfaceType.BSplineSurface ? maximumToleranceMm / 5 : source.NativeLinearResolutionMm;
                                    double first = 0, last = 0, reached = budget;
                                    var oldTolerance = BRep_Tool.Tolerance(edge);
                                    using (var curve = BRep_Tool.Curve(edge, ref first, ref last))
                                    using (var surface = BRep_Tool.Surface(face))
                                    using (var projected = GeomProjLib.Curve2d(curve, first, last, surface, ref reached))
                                    {
                                        if (projected == null || !double.IsFinite(reached) || reached < 0 || reached > budget)
                                            throw new CadException("PcurveNormalizationFailed", "Pcurve projection failed or exceeded its explicit approximation budget at pair " + Key(faceIndex, edgeIndex));
                                        builder.UpdateEdge(edge, projected, face, oldTolerance);
                                        rebuiltEdges.Add(edge);
                                        report.PcurveRebuilds++;
                                        report.Adjustments.Add(new PcurveAdjustment { FaceIndex = faceIndex, EdgeOccurrenceIndex = edgeIndex, Action = "RebuildPcurveOnCopy", PreviousToleranceMm = oldTolerance, RequestedProjectionMm = budget, ReachedProjectionMm = reached });
                                    }
                                }
                            });
                            measurements = RemeasureUpdatedEdges(candidate, measurements, rebuiltEdges, cancellation);
                        }
                    }

                    // Validate every requirement before changing tolerance metadata.
                    // Failed projection candidates remain private and are disposed on error.
                    var required = new Dictionary<string, PairMeasurement>();
                    foreach (var pair in measurements)
                    {
                        var tolerance = RequiredTolerance(pair, source.NativeLinearResolutionMm);
                        if (!double.IsFinite(tolerance) || tolerance > maximumToleranceMm)
                            throw new CadException("QualityFailure", "Measured curve/pcurve consistency requires tolerance above the working guard at pair " + Key(pair.Face, pair.Edge));
                        if (pair.Deviation > pair.Tolerance) required.Add(Key(pair.Face, pair.Edge), pair);
                    }
                    ForEachPair(candidate, (face, edge, faceIndex, edgeIndex) =>
                    {
                        if (!required.TryGetValue(Key(faceIndex, edgeIndex), out var pair)) return;
                        var tolerance = Math.Max(BRep_Tool.Tolerance(edge), RequiredTolerance(pair, source.NativeLinearResolutionMm));
                        builder.UpdateEdge(edge, tolerance);
                        using (var vertices = new TopExp_Explorer(edge, TopAbs_ShapeEnum.VERTEX, TopAbs_ShapeEnum.SHAPE))
                            for (; vertices.More(); vertices.Next())
                                using (var vs = vertices.Current())
                                using (var vertex = vs.ToVertex()) builder.UpdateVertex(vertex, Math.Max(tolerance, BRep_Tool.Tolerance(vertex)));
                        report.ToleranceUpdateOccurrences++;
                        report.Adjustments.Add(new PcurveAdjustment { FaceIndex = faceIndex, EdgeOccurrenceIndex = edgeIndex, Action = "CalibrateExactToleranceMetadata", PreviousToleranceMm = pair.Tolerance, MeasuredDeviationMm = pair.Deviation, RequiredToleranceMm = tolerance });
                    });
                    report.MaximumDeviationAfterMm = MaximumDeviation(measurements);
                }
                cancellation.ThrowIfCancellationRequested();
                var after = SolidInspector.Inspect(candidate);
                if (!after.Valid || !after.ExactValid || after.SolidCount != 1 || after.FaceCount != source.FaceCount || after.VolumeMm3 <= 0 || after.MaxToleranceMm > maximumToleranceMm)
                    throw new CadException("PcurveNormalizationFailed", "Bounded normalization did not produce an exact-valid single solid with unchanged face coverage.");
                report.NormalizedFacts = after;
                if (verifyReference)
                    report.ReferenceVerification = NormalizationReferenceVerifier.Verify(
                        input,
                        candidate,
                        copier,
                        source.ExactValid,
                        auditClosedReferences,
                        cancellation,
                        pcurveRebuilds: report.PcurveRebuilds,
                        calibratedMaxToleranceMm: after.MaxToleranceMm);
                var result = new NormalizedSolid(candidate, report); candidate = null;
                return result;
            }
            finally { candidate?.Dispose(); }
        }

        private static double RequiredTolerance(PairMeasurement pair, double resolution)
            => pair.Deviation > pair.Tolerance ? Math.Max(pair.Tolerance, pair.Deviation * 1.05 + resolution) : pair.Tolerance;
        private static string Key(int face, int edge) => face + "/" + edge;
        private static double MaximumDeviation(List<PairMeasurement> pairs)
        {
            double maximum = 0;
            foreach (var pair in pairs) maximum = Math.Max(maximum, pair.Deviation);
            return maximum;
        }
        private static List<PairMeasurement> Measure(TopoDS_Shape shape, CancellationToken cancellation = default)
        {
            var pairs = new List<PairMeasurement>();
            ForEachPair(shape, (face, edge, faceIndex, edgeIndex) =>
            {
                cancellation.ThrowIfCancellationRequested();
                using (var check = new BRepLib_CheckCurveOnSurface(edge, face))
                {
                    check.Perform();
                    if (!check.IsDone()) throw new CadException("PcurveNormalizationFailed", "Curve/pcurve measurement did not complete at pair " + Key(faceIndex, edgeIndex));
                    var deviation = check.MaxDistance(); var tolerance = BRep_Tool.Tolerance(edge);
                    if (!double.IsFinite(deviation) || deviation < 0 || !double.IsFinite(tolerance) || tolerance < 0)
                        throw new CadException("QualityFailure", "Non-finite or negative pcurve consistency measurement.");
                    pairs.Add(new PairMeasurement { Face = faceIndex, Edge = edgeIndex, Deviation = deviation, Tolerance = tolerance });
                }
            });
            return pairs;
        }
        private static List<PairMeasurement> RemeasureUpdatedEdges(TopoDS_Shape shape, List<PairMeasurement> previous, TopTools_MapOfShape rebuiltEdges, CancellationToken cancellation)
        {
            var pairs = new List<PairMeasurement>(previous.Count);
            int cursor = 0;
            ForEachPair(shape, (face, edge, faceIndex, edgeIndex) =>
            {
                cancellation.ThrowIfCancellationRequested();
                if (cursor < previous.Count && previous[cursor].Face == faceIndex && previous[cursor].Edge == edgeIndex && !rebuiltEdges.Contains(edge))
                {
                    pairs.Add(previous[cursor]);
                    cursor++;
                    return;
                }
                cursor++;
                using (var check = new BRepLib_CheckCurveOnSurface(edge, face))
                {
                    check.Perform();
                    if (!check.IsDone()) throw new CadException("PcurveNormalizationFailed", "Curve/pcurve measurement did not complete at pair " + Key(faceIndex, edgeIndex));
                    var deviation = check.MaxDistance(); var tolerance = BRep_Tool.Tolerance(edge);
                    if (!double.IsFinite(deviation) || deviation < 0 || !double.IsFinite(tolerance) || tolerance < 0)
                        throw new CadException("QualityFailure", "Non-finite or negative pcurve consistency measurement.");
                    pairs.Add(new PairMeasurement { Face = faceIndex, Edge = edgeIndex, Deviation = deviation, Tolerance = tolerance });
                }
            });
            return pairs;
        }
        private static void ForEachPair(TopoDS_Shape shape, Action<TopoDS_Face, TopoDS_Edge, int, int> action)
        {
            int faceIndex = 0;
            using (var faces = new TopExp_Explorer(shape, TopAbs_ShapeEnum.FACE, TopAbs_ShapeEnum.SHAPE))
                for (; faces.More(); faces.Next(), faceIndex++)
                    using (var fs = faces.Current())
                    using (var face = fs.ToFace())
                    using (var edges = new TopExp_Explorer(face, TopAbs_ShapeEnum.EDGE, TopAbs_ShapeEnum.SHAPE))
                    {
                        int edgeIndex = 0;
                        for (; edges.More(); edges.Next(), edgeIndex++)
                            using (var es = edges.Current())
                            using (var edge = es.ToEdge()) action(face, edge, faceIndex, edgeIndex);
                    }
        }
        private sealed class PairMeasurement { internal int Face, Edge; internal double Deviation, Tolerance; }
    }
}
