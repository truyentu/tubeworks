using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Tube.Contracts;
using Tube.Domain;

namespace Tube.Cad
{
    public static class YbcAnalyzer
    {
        public static YbcSchedule BuildSchedule(DatumResult datum, NumericalPolicy policy)
        {
            if (datum == null) throw new ArgumentNullException(nameof(datum));
            if (policy == null) throw new ArgumentNullException(nameof(policy));

            var chain = datum.Scope.Chain;
            int n = datum.Segments.Count;
            bool reversed = n > 1
                ? datum.Segments[0].SourceSegmentIndex != 0
                : (datum.Segments[0].End - datum.Segments[0].Start).Dot(chain.Segments[0].StartTangent) < 0.0;

            var inputSegments = new List<YbcInputSegment>(n);
            int arcOrdinal = 0;

            for (int pos = 0; pos < n; pos++)
            {
                var dseg = datum.Segments[pos];
                var cseg = chain.Segments[dseg.SourceSegmentIndex];

                if (dseg.Kind == CarrierSegmentKind.Line)
                {
                    var tangent = (dseg.End - dseg.Start).Normalize(policy.RecognizeLinearMm);
                    string lineNote = DescribeLineSegment(datum, dseg.SourceSegmentIndex, pos, n);
                    inputSegments.Add(new YbcInputSegment(
                        pos,
                        CarrierSegmentKind.Line,
                        dseg.Start,
                        dseg.End,
                        tangent,
                        tangent,
                        null,
                        null,
                        null,
                        null,
                        lineNote));
                }
                else
                {
                    arcOrdinal++;
                    double sweep = cseg.SignedAngleRad.Value * (reversed ? -1.0 : 1.0);
                    var center = cseg.Center.Value;
                    var k = cseg.BendAxis.Value.Normalize(policy.RelativeFloor);
                    var r0 = (dseg.Start - center).Normalize(policy.BaseMm);
                    var r1 = (dseg.End - center).Normalize(policy.BaseMm);
                    var startTan = k.Cross(r0).Normalize(policy.RelativeFloor) * Math.Sign(sweep);
                    var endTan = k.Cross(r1).Normalize(policy.RelativeFloor) * Math.Sign(sweep);
                    string arcNote = string.Format(
                        CultureInfo.InvariantCulture,
                        "Bend {0} (CLR {1:0.##} mm)",
                        arcOrdinal,
                        cseg.RadiusMm.Value);

                    inputSegments.Add(new YbcInputSegment(
                        pos,
                        CarrierSegmentKind.Arc,
                        dseg.Start,
                        dseg.End,
                        startTan,
                        endTan,
                        center,
                        k,
                        cseg.RadiusMm.Value,
                        sweep,
                        arcNote));
                }
            }

            return YbcCalculator.ComputeFromSegments(
                inputSegments,
                chain.OuterDiameterMm,
                chain.InnerDiameterMm,
                policy);
        }

        public static YbcRowDto[] BuildRowDtos(DatumResult datum, NumericalPolicy policy)
        {
            var schedule = BuildSchedule(datum, policy);
            return ToDtos(schedule);
        }

        /// <summary>
        /// Signed azimuth ΔC0 (deg in (-180, 180]) of bend #1's right-handed axis u0 in the selected
        /// straight-tube start datum cross-section frame (R0, S0, T0): atan2(u0·S0, u0·R0).
        /// Returns 0.0 for straight-only tubes (BendCount == 0).
        /// </summary>
        public static double ComputeInitialBendRollDegrees(DatumResult datum, YbcSchedule schedule)
        {
            if (datum == null || schedule == null || schedule.BendCount <= 0 || datum.Segments.Count == 0)
                return 0.0;

            var startFrame = datum.Segments[0].StartFrame;
            var u0 = schedule.InitialBendAxis;
            double rDot = u0.Dot(startFrame.R);
            double sDot = u0.Dot(startFrame.S);
            double deg = Math.Atan2(sDot, rDot) * 180.0 / Math.PI;
            if (Math.Abs(deg) <= 1e-12) return 0.0;
            if (Math.Abs(deg + 180.0) <= 1e-12) return 180.0;
            return deg;
        }

        /// <summary>
        /// Returns true if the recognized tube carries non-planar end cuts (fishmouth/saddle/spline),
        /// multiple end cut facets, or any through-wall cut/hole/slot payload on internal straight spans.
        /// </summary>
        public static bool DetectHasLaserCutFeatures(DatumResult datum)
        {
            if (datum == null || datum.Segments.Count == 0)
                return false;

            var chain = datum.Scope.Chain;
            int totalSegments = datum.Segments.Count;
            for (int pos = 0; pos < totalSegments; pos++)
            {
                var dseg = datum.Segments[pos];
                if (dseg.Kind != CarrierSegmentKind.Line)
                    continue;

                var cseg = chain.Segments[dseg.SourceSegmentIndex];
                var portion = datum.Scope.LinePortions.FirstOrDefault(lp => lp.SourceSegmentIndex == dseg.SourceSegmentIndex);
                if (portion == null)
                    continue;

                var skinFaces = new HashSet<int>(cseg.InnerFaceIndices.Concat(cseg.OuterFaceIndices));
                var payloadFaces = portion.FaceIndices.Where(f => !skinFaces.Contains(f)).ToArray();
                bool hasNonPlanarCut = payloadFaces.Any(f => !string.Equals(chain.SourcePatches[f].NativeType, "Plane", StringComparison.Ordinal));

                if (totalSegments == 1)
                {
                    if (payloadFaces.Length > 2 || hasNonPlanarCut)
                        return true;
                }
                else if (pos == 0 || pos == totalSegments - 1)
                {
                    if (!chain.IsClosedLoopSplit && (payloadFaces.Length > 1 || hasNonPlanarCut))
                        return true;
                }
                else if (payloadFaces.Length > 0)
                {
                    return true;
                }
            }

            return false;
        }

        public static YbcRowDto[] ToDtos(YbcSchedule schedule)
        {
            if (schedule == null) throw new ArgumentNullException(nameof(schedule));
            var dtos = new YbcRowDto[schedule.Rows.Count];
            for (int i = 0; i < schedule.Rows.Count; i++)
            {
                var r = schedule.Rows[i];
                dtos[i] = new YbcRowDto
                {
                    StepNumber = r.StepNumber,
                    StepLabel = r.StepLabel,
                    IsTerminalStraight = r.IsTerminalStraight,
                    Y = r.YMm,
                    B = r.BDegrees,
                    C = r.CDegrees,
                    Larc = r.LarcMm,
                    ClrMm = r.ClrMm,
                    StartStationMm = r.StartStationMm,
                    EndStationMm = r.EndStationMm,
                    LineSegmentPositionIndex = r.LineSegmentPositionIndex,
                    ArcSegmentPositionIndex = r.ArcSegmentPositionIndex,
                    Notes = r.Notes
                };
            }
            return dtos;
        }

        private static string DescribeLineSegment(DatumResult datum, int sourceSegmentIndex, int pos, int totalSegments)
        {
            var chain = datum.Scope.Chain;
            var cseg = chain.Segments[sourceSegmentIndex];
            var portion = datum.Scope.LinePortions.FirstOrDefault(lp => lp.SourceSegmentIndex == sourceSegmentIndex);
            if (portion == null)
                return string.Empty;

            var skinFaces = new HashSet<int>(cseg.InnerFaceIndices.Concat(cseg.OuterFaceIndices));
            var payloadFaces = portion.FaceIndices.Where(f => !skinFaces.Contains(f)).ToArray();
            bool hasNonPlanarCut = payloadFaces.Any(f => chain.SourcePatches[f].NativeType != "Plane");
            bool hasSplineCut = payloadFaces.Any(f => string.Equals(chain.SourcePatches[f].NativeType, "BSplineSurface", StringComparison.OrdinalIgnoreCase));

            if (totalSegments == 1)
            {
                if (payloadFaces.Length > 2 || hasNonPlanarCut)
                    return hasSplineCut ? "Straight Tube + Laser B-Spline CutEnvelope" : "Straight Tube + Laser CutEnvelope";
                return "Uncut Straight Stock";
            }

            bool isFirst = pos == 0;
            bool isLast = pos == totalSegments - 1;
            if (isFirst || isLast)
            {
                string endTag = isFirst
                    ? "End " + datum.StartEndId
                    : "End " + (datum.StartEndId == "A" ? "B" : "A");

                if (chain.IsClosedLoopSplit)
                    return endTag + " (Closed-Loop Butt-Weld Split)";

                if (payloadFaces.Length > 1 || hasNonPlanarCut)
                {
                    return hasSplineCut
                        ? endTag + " Laser CutEnvelope (B-Spline)"
                        : endTag + " Laser CutEnvelope";
                }
                return "Uncut Planar " + endTag;
            }

            if (payloadFaces.Length > 0)
            {
                return hasSplineCut
                    ? "Through-wall Laser Cut on Y (B-Spline)"
                    : "Through-wall Cut on Y";
            }

            return string.Empty;
        }
    }
}
