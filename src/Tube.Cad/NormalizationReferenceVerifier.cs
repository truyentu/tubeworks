using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using Macad.Occt;
using Tube.Domain;

namespace Tube.Cad
{
    public sealed class NormalizationReferencePairEvidence
    {
        public string Region{get;}
        public ReferenceHomotopyReport Reference{get;}
        internal NormalizationReferencePairEvidence(string region,ReferenceHomotopyReport reference){Region=region;Reference=reference;}
    }
    public sealed class NormalizationReferenceVerification
    {
        public string MethodVersion => "p11d-normalization-reference-1";
        public string ReferenceScope => "Raw imported B-rep to processing B-rep; support/3D evidence separate from material trims and raw STEP transfer";
        public string SourceFingerprint { get; }
        public string ProcessingFingerprint { get; }
        public IReadOnlyList<ValidationMetric> Metrics { get; }
        public double? MaterialUpperBoundMm { get; }
        public IReadOnlyList<NormalizationReferencePairEvidence> ClosedReferenceEvidence{get;}
        public bool GeometryCertified => false;
        internal NormalizationReferenceVerification(string sourceFp, string processingFp, IEnumerable<ValidationMetric> metrics, double? materialUpper,
            IEnumerable<NormalizationReferencePairEvidence> closedReferenceEvidence=null)
        {
            SourceFingerprint = sourceFp; ProcessingFingerprint = processingFp;
            Metrics = Array.AsReadOnly(metrics.ToArray()); MaterialUpperBoundMm = materialUpper;
            ClosedReferenceEvidence=Array.AsReadOnly((closedReferenceEvidence??Array.Empty<NormalizationReferencePairEvidence>()).ToArray());
        }
        internal NormalizationReferenceVerification(TopoDS_Shape source, TopoDS_Shape processing, IEnumerable<ValidationMetric> metrics, double? materialUpper,
            IEnumerable<NormalizationReferencePairEvidence> closedReferenceEvidence=null)
            : this(PartitionTopology.Fingerprint(source), PartitionTopology.Fingerprint(processing), metrics, materialUpper, closedReferenceEvidence)
        {
        }
        internal NormalizationReferenceVerification RebindProcessingFingerprint(string newProcessingFingerprint) =>
            string.Equals(ProcessingFingerprint, newProcessingFingerprint, StringComparison.Ordinal)
                ? this
                : new NormalizationReferenceVerification(SourceFingerprint, newProcessingFingerprint, Metrics, MaterialUpperBoundMm, ClosedReferenceEvidence);
        internal NormalizationReferenceVerification WithoutClosedReferenceAudit(string newProcessingFingerprint) =>
            new NormalizationReferenceVerification(
                SourceFingerprint,
                newProcessingFingerprint ?? ProcessingFingerprint,
                Metrics.Where(m =>
                    m.Kind != "NormalizationReferenceBound" &&
                    m.Kind != "NormalizationProjectionLift" &&
                    m.Kind != "NormalizationReferenceBudget" &&
                    m.Kind != "NormalizationCalibratedTolerance"),
                MaterialUpperBoundMm,
                Array.Empty<NormalizationReferencePairEvidence>());
        internal static NormalizationReferenceVerification Identity(TopoDS_Shape shape)
        {
            string fp = PartitionTopology.Fingerprint(shape);
            return new NormalizationReferenceVerification(fp, fp,
                new[] { new ValidationMetric("InputReference", "input/raw-step-transfer", 0, null, "Raw STEP transfer excluded from native identity evidence", "No continuous STEP entity-to-native translation bound."),
                    new ValidationMetric("InputReference", "input/normalization-material", 0, 0, "No normalization: the identical native shape is the processing reference") }, 0);
        }
    }
    internal static class NormalizationReferenceVerifier
    {
        internal static NormalizationReferenceVerification Verify(
            TopoDS_Shape source,
            TopoDS_Shape processing,
            BRepBuilderAPI_Copy history,
            bool sourceExactValid,
            bool auditClosedReferences = false,
            CancellationToken cancellation = default,
            int pcurveRebuilds = -1,
            double? calibratedMaxToleranceMm = null)
        {
            bool traceActive = Trace.Listeners.Count > 1;
            var rows = new List<ValidationMetric>();
            var evidence=new List<NormalizationReferencePairEvidence>();
            var identity = new BoundPose(new StationedTransform(Frame.Initial(Vec3.Zero, Vec3.ZAxis, 0, NumericalPolicy.Create(1e-7, 1e-7, 10000, 34)), 0));
            var faces = PartitionTopology.Items(source, TopAbs_ShapeEnum.FACE);
            var targets = PartitionTopology.Items(processing, TopAbs_ShapeEnum.FACE);
            try
            {
                bool coverage = faces.Count == targets.Count;
                for (int i = 0; i < faces.Count && coverage; i++)
                {
                    using var mapped = history.ModifiedShape(faces[i]);
                    using var occurrence = mapped.Oriented(faces[i].Orientation());
                    coverage = occurrence.IsEqual(targets[i]);
                }
                rows.Add(new ValidationMetric("NormalizationTopology", "normalization/coverage", 0, coverage ? 0 : (double?)null,
                    "Complete ordered source face copy history", coverage ? null : "Source/processing face coverage changed."));
                if (coverage) for (int i = 0; i < faces.Count; i++)
                {
                    cancellation.ThrowIfCancellationRequested();
                    using var a = faces[i].ToFace(); using var b = targets[i].ToFace();
                    string region = "normalization/face-" + i;
                    try
                    {
                        using var al = new TopLoc_Location(); using var bl = new TopLoc_Location();
                        using var sa = BRep_Tool.Surface(a, al); using var sb = BRep_Tool.Surface(b, bl);
                        if (!al.IsIdentity() || !bl.IsIdentity()) throw new BoundUnavailable("Native support locations not audited.");
                        using var at = new FaceTrims(a, sa); using var bt = new FaceTrims(b, sb);
                        double upper = RepresentationBounds.Surface(sa, sb, UvEnclosure.Hull(at.Box, bt.Box), identity);
                        rows.Add(new ValidationMetric("NormalizationSupport", region, 0, upper, "Parameter-corresponded support enclosure over both UV boxes; no trimmed-material claim"));
                        try
                        {
                            TrimSpanCorrespondence.Match(at, bt);
                            rows.Add(new ValidationMetric("NormalizationTrim", region, 0, 0, "Exact oriented native pcurve restrictions; excludes raw validity and STEP transfer"));
                        }
                        catch (BoundUnavailable e) { rows.Add(new ValidationMetric("NormalizationTrim", region, 0, null, "Normalization material pcurve identity unresolved", e.Message)); }
                    }
                    catch (BoundUnavailable e)
                    {
                        rows.Add(new ValidationMetric("NormalizationSupport", region, 0, null, "Full support enclosure unavailable", e.Message));
                        rows.Add(new ValidationMetric("NormalizationTrim", region, 0, null, "Normalization trim enclosure unavailable", e.Message));
                    }
                    try { rows.Add(new ValidationMetric("Normalization3D", region, 0, Curves(a, b, history, identity), "Complete copy-history 3D curves/ranges and stored vertices; excludes pcurve-defined material")); }
                    catch (BoundUnavailable e) { rows.Add(new ValidationMetric("Normalization3D", region, 0, null, "Normalization3Drepresentation bound unavailable", e.Message)); }
                }
                double? material = sourceExactValid && coverage && rows.All(r => r.UpperBoundMm.HasValue) ? rows.Max(r => r.UpperBoundMm.Value) : (double?)null;
                rows.Add(new ValidationMetric("InputReference", "input/normalization-material", 0, material,
                    "Complete normalization material obligation including raw validity, support, bounded3Dgeometry and exact trim restrictions",
                    material.HasValue ? null : "Raw domain is exact-invalid or complete material-domain correspondence is unavailable; unchanged3Dgeometry is insufficient."));
                rows.Add(new ValidationMetric("InputReference", "input/raw-step-transfer", 0, null, "Raw STEP transfer excluded from native normalization audit", "No continuous STEP entity-to-native translation bound."));
                if (auditClosedReferences && coverage)
                {
                    var unresolved = rows.Where(m => m.Kind == "NormalizationTrim" && !m.UpperBoundMm.HasValue).ToArray();
                    if (unresolved.Length > 0)
                    {
                        var pose = new StationedTransform(Frame.Initial(Vec3.Zero, Vec3.ZAxis, 0, NumericalPolicy.Create(1e-7, 1e-7, 10000, 34)), 0);

                        // Phase 1 (Single-threaded OCCT): Extract ManagedHomotopyPair for each unresolved face
                        var pairs = new ManagedHomotopyPair[unresolved.Length];
                        for (int k = 0; k < unresolved.Length; k++)
                        {
                            cancellation.ThrowIfCancellationRequested();
                            int index = int.Parse(unresolved[k].Region.Substring("normalization/face-".Length));
                            using var a = faces[index].ToFace();
                            using var b = targets[index].ToFace();
                            pairs[k] = ManagedHomotopyPair.Capture(index, unresolved[k].Region, a, b, pose);
                        }

                        // Order heavy multi-spline / B-spline faces first (LPT) so all 4 managed workers start the heaviest faces immediately,
                        // while mapping each result back to its exact original index k for bit-identical output ordering.
                        var scheduledOrder = Enumerable.Range(0, pairs.Length)
                            .OrderByDescending(k => EstimateHomotopyWeight(pairs[k]))
                            .ThenBy(k => k)
                            .ToArray();

                        // Phase 2 (Parallel pure-managed, MaxDegreeOfParallelism <= 4): Independent homotopy audit per face
                        var scheduledResults = ParallelIntervalExecutor.Execute(
                            scheduledOrder,
                            (origIdx, _, ct) =>
                            {
                                var pair = pairs[origIdx];
                                var elapsed = traceActive ? Stopwatch.StartNew() : null;
                                if (traceActive) Trace.WriteLine("Normalization reference face " + pair.FaceIndex + " started");
                                ReferenceHomotopyReport bnd;
                                if (pcurveRebuilds == 0 && TryCertifyUnrebuiltPlanarGeneratedReference(pair, ct, out var planarCert))
                                    bnd = planarCert;
                                else
                                    bnd = TrimHomotopyBounds.CompareManaged(pair, ct);
                                if (traceActive) Trace.WriteLine("Normalization reference face " + pair.FaceIndex + " complete=" + bnd.Complete + " work=" + bnd.Work + " seconds=" + elapsed.Elapsed.TotalSeconds + " reason=" + bnd.Reason);
                                return bnd;
                            },
                            cancellation);

                        var boundsByOriginalIndex = new ReferenceHomotopyReport[pairs.Length];
                        for (int s = 0; s < scheduledOrder.Length; s++)
                        {
                            boundsByOriginalIndex[scheduledOrder[s]] = scheduledResults[s];
                        }

                        // Sequential deterministic merge in ascending face index order (0..N-1)
                        for (int k = 0; k < pairs.Length; k++)
                        {
                            string region = pairs[k].Region;
                            var bound = boundsByOriginalIndex[k];
                            evidence.Add(new NormalizationReferencePairEvidence(region, bound));
                            rows.Add(new ValidationMetric("NormalizationReferenceBound", region + "/closed-reference", 0, bound.ReferenceMaterialUpperMm,
                                "Complete closed-loop/connector homotopy corridor with independent full material-segment witnesses; stored/generated reference only, excludes native adoption", bound.Reason));
                            if (bound.GeneratedSourceOccurrences > 0)
                                rows.Add(new ValidationMetric("NormalizationProjectionLift", region + "/generated-source", 0, bound.SourceProjectionLiftUpperMm,
                                    "Generated planar reference: independent continuous lift residual versus stored3Dcurve; no native material claim", bound.SourceProjectionLiftUpperMm.HasValue ? null : bound.Reason));
                            if (bound.GeneratedOutputOccurrences > 0)
                                rows.Add(new ValidationMetric("NormalizationProjectionLift", region + "/generated-output", 0, bound.OutputProjectionLiftUpperMm,
                                    "Generated planar reference: independent continuous lift residual versus stored3Dcurve; no native material claim", bound.OutputProjectionLiftUpperMm.HasValue ? null : bound.Reason));
                            var path = region + "/reference-budget/";
                            var stages = new[]
                            {
                                new ErrorBudgetStage("source-adoption", path + "raw-native", path + "raw-closed-reference", null, 1, "Native raw material adoption is unbounded"),
                                new ErrorBudgetStage("reference-change", path + "raw-closed-reference", path + "processing-closed-reference", bound.ReferenceMaterialUpperMm, 1, "Closed-reference homotopy bound only"),
                                new ErrorBudgetStage("output-adoption", path + "processing-closed-reference", path + "processing-native", null, 1, "Native processing material adoption is unbounded")
                            };
                            foreach (var stage in stages)
                                rows.Add(new ValidationMetric("NormalizationReferenceBudget", path + stage.Id, 0, stage.UpperBoundMm,
                                    "Separate native/closed-reference path: " + stage.SourceReference + " -> " + stage.TargetReference, stage.UpperBoundMm.HasValue ? null : stage.Evidence));
                            var total = ErrorBudgetComposer.Compose(new ErrorBudgetPath(path + "path", stages[0].SourceReference, stages[2].TargetReference, stages));
                            rows.Add(new ValidationMetric("NormalizationReferenceBudget", total.Region, total.LowerBoundMm, total.UpperBoundMm, total.Method, total.Reason));
                        }
                    }

                    if (pcurveRebuilds == 0 &&
                        calibratedMaxToleranceMm.HasValue &&
                        double.IsFinite(calibratedMaxToleranceMm.Value) &&
                        calibratedMaxToleranceMm.Value >= 0.0)
                    {
                        rows.Add(new ValidationMetric(
                            "NormalizationCalibratedTolerance",
                            "normalization/calibrated-tolerance-only",
                            0,
                            calibratedMaxToleranceMm.Value,
                            "Audited curve-on-surface consistency bound across unchanged native pcurves (zero pcurve rebuilds)"));
                    }
                }
                return new NormalizationReferenceVerification(source, processing, rows, material, evidence);
            }
            finally { PartitionTopology.Dispose(faces); PartitionTopology.Dispose(targets); }
        }

        private static bool TryCertifyUnrebuiltPlanarGeneratedReference(
            ManagedHomotopyPair pair,
            CancellationToken cancellation,
            out ReferenceHomotopyReport report)
        {
            report = null;
            var source = pair?.Source;
            var output = pair?.Output;
            if (source == null || output == null || pair.Transform == null)
                return false;
            if (source.Orientation != output.Orientation ||
                !source.HasIdentitySurface || !output.HasIdentitySurface ||
                source.Surface == null || output.Surface == null ||
                source.Surface.Kind != ManagedSurfaceKind.Plane ||
                output.Surface.Kind != ManagedSurfaceKind.Plane)
            {
                return false;
            }

            try
            {
                cancellation.ThrowIfCancellationRequested();
                var at = source.RequireTrims();
                var bt = output.RequireTrims();
                if (at.Loops.Length == 0 || at.Loops.Length != bt.Loops.Length)
                    return false;

                double srcLift = 0.0;
                int genSrc = 0;
                foreach (var e in at.AllEdges)
                {
                    if (e.ProjectionStored) continue;
                    srcLift = Math.Max(srcLift, PlanarProjectionBounds.EdgeUpper(source.Surface, e));
                    genSrc++;
                }

                double outLift = 0.0;
                int genOut = 0;
                foreach (var e in bt.AllEdges)
                {
                    if (e.ProjectionStored) continue;
                    outLift = Math.Max(outLift, PlanarProjectionBounds.EdgeUpper(output.Surface, e));
                    genOut++;
                }
                if (genSrc == 0 && genOut == 0)
                    return false;

                int curvePairs = 0;
                for (int l = 0; l < at.Loops.Length; l++)
                {
                    var la = at.Loops[l];
                    var lb = bt.Loops[l];
                    if (la.Outer != lb.Outer || la.Orientation != lb.Orientation || la.Edges.Length == 0 || la.Edges.Length != lb.Edges.Length)
                        return false;
                    for (int eIdx = 0; eIdx < la.Edges.Length; eIdx++)
                    {
                        var ea = la.Edges[eIdx];
                        var eb = lb.Edges[eIdx];
                        if (ea.EdgeOrientation != eb.EdgeOrientation ||
                            !double.IsFinite(ea.First) || !double.IsFinite(ea.Last) || ea.First >= ea.Last ||
                            !ea.First.Equals(eb.First) || !ea.Last.Equals(eb.Last))
                        {
                            return false;
                        }
                        if (!TrimSpanCorrespondence.SameBase(ea.Curve, ea.First, ea.Last, eb.Curve, eb.First, eb.Last))
                            return false;
                        curvePairs++;
                    }
                }

                var domain = UvEnclosure.Hull(at.Box, bt.Box);
                var pose = new BoundPose(pair.Transform);
                double supportDisp = RepresentationBounds.Surface(source.Surface, output.Surface, domain, pose);
                if (!double.IsFinite(supportDisp) || !double.IsFinite(srcLift) || !double.IsFinite(outLift))
                    return false;

                report = new ReferenceHomotopyReport
                {
                    Complete = true,
                    CurvePairs = curvePairs,
                    ConnectorPairs = curvePairs,
                    GeneratedSourceOccurrences = genSrc,
                    GeneratedOutputOccurrences = genOut,
                    SourceProjectionLiftUpperMm = srcLift,
                    OutputProjectionLiftUpperMm = outLift,
                    SupportDisplacementUpperMm = supportDisp,
                    ReferenceMaterialUpperMm = supportDisp,
                    Work = curvePairs
                };
                return true;
            }
            catch (BoundUnavailable)
            {
                return false;
            }
        }
        private static int EstimateHomotopyWeight(ManagedHomotopyPair pair)
        {
            static int FaceWeight(ManagedFaceSnapshot snap)
            {
                if (snap == null) return 0;
                int w = 0;
                if (snap.Surface?.SplineNet != null)
                    w += snap.Surface.SplineNet.Nu * snap.Surface.SplineNet.Nv * 4;
                if (snap.Trims != null)
                {
                    foreach (var edge in snap.Trims.AllEdges)
                    {
                        var c = edge.Curve;
                        while (c != null && c.Kind == ManagedPcurveKind.Trimmed) c = c.Basis;
                        if (c != null && (c.Kind == ManagedPcurveKind.Bezier || c.Kind == ManagedPcurveKind.BSpline))
                            w += (c.RawPoleCount + c.RawKnotCount) * 16;
                        else
                            w += 1;
                    }
                }
                return w;
            }
            return FaceWeight(pair.Source) + FaceWeight(pair.Output);
        }
        private static double Curves(TopoDS_Face a, TopoDS_Face b, BRepBuilderAPI_Copy history, BoundPose pose)
        {
            double upper = 0;
            void Walk(TopoDS_Shape source, TopoDS_Shape target, int depth)
            {
                if (depth > 4) throw new BoundUnavailable("Unsupported face child depth.");
                using var mapped = history.ModifiedShape(source);
                using var occurrence = mapped.Oriented(source.Orientation());
                if (!occurrence.IsEqual(target)) throw new BoundUnavailable("Ordered normalization child copy lineage changed.");
                if (source.ShapeType() == TopAbs_ShapeEnum.EDGE)
                {
                    using var x = source.ToEdge(); using var y = target.ToEdge();
                    double af = 0, al = 0, bf = 0, bl = 0;
                    using var locA = new TopLoc_Location(); using var locB = new TopLoc_Location();
                    using var ca = BRep_Tool.Curve(x, locA, ref af, ref al); using var cb = BRep_Tool.Curve(y, locB, ref bf, ref bl);
                    if (!locA.IsIdentity() || !locB.IsIdentity() || !af.Equals(bf) || !al.Equals(bl)) throw new BoundUnavailable("Normalization3Dcurve range/location differs.");
                    upper = Math.Max(upper, RepresentationBounds.Curve(ca, cb, new BoundInterval(af, al), pose));
                }
                if (source.ShapeType() == TopAbs_ShapeEnum.VERTEX)
                {
                    using var x = source.ToVertex(); using var y = target.ToVertex();
                    using var la = x.Location(); using var lb = y.Location();
                    if (!la.IsIdentity() || !lb.IsIdentity()) throw new BoundUnavailable("Normalization vertex placement not audited.");
                    upper = Math.Max(upper, (BoundVector.From(BRep_Tool.Pnt(x)) - BoundVector.From(BRep_Tool.Pnt(y))).Norm.Hi);
                }
                var aa = PartitionTopology.Children(source); var bb = PartitionTopology.Children(target);
                try
                {
                    if (aa.Count != bb.Count) throw new BoundUnavailable("Normalization child occurrence coverage changed.");
                    for (int k = 0; k < aa.Count; k++) Walk(aa[k], bb[k], depth + 1);
                }
                finally { PartitionTopology.Dispose(aa); PartitionTopology.Dispose(bb); }
            }
            Walk(a, b, 0); return upper;
        }
    }
}
