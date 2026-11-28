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
