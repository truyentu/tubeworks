using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Tube.Domain
{
    public sealed class YbcInputSegment
    {
        public int PositionIndex { get; }
        public CarrierSegmentKind Kind { get; }
        public Vec3 Start { get; }
        public Vec3 End { get; }
        public Vec3 StartTangent { get; }
        public Vec3 EndTangent { get; }
        public Vec3? Center { get; }
        public Vec3? BendAxis { get; }
        public double? RadiusMm { get; }
        public double? SignedAngleRad { get; }
        public string Note { get; }

        public YbcInputSegment(
            int positionIndex,
            CarrierSegmentKind kind,
            Vec3 start,
            Vec3 end,
            Vec3 startTangent,
            Vec3 endTangent,
            Vec3? center,
            Vec3? bendAxis,
            double? radiusMm,
            double? signedAngleRad,
            string note)
        {
            PositionIndex = positionIndex;
            Kind = kind;
            Start = start;
            End = end;
            StartTangent = startTangent;
            EndTangent = endTangent;
            Center = center;
            BendAxis = bendAxis;
            RadiusMm = radiusMm;
            SignedAngleRad = signedAngleRad;
            Note = note ?? string.Empty;
        }
    }

    public sealed class YbcRow
    {
        public int StepNumber { get; }
        public string StepLabel { get; }
        public bool IsTerminalStraight { get; }
        public double YMm { get; }
        public double BDegrees { get; }
        public double CDegrees { get; }
        public double LarcMm { get; }
        public double ClrMm { get; }
        public double StartStationMm { get; }
        public double EndStationMm { get; }
        public int LineSegmentPositionIndex { get; }
        public int ArcSegmentPositionIndex { get; }
        public string Notes { get; }

        public YbcRow(
            int stepNumber,
            string stepLabel,
            bool isTerminalStraight,
            double yMm,
            double bDegrees,
            double cDegrees,
            double larcMm,
            double clrMm,
            double startStationMm,
            double endStationMm,
            int lineSegmentPositionIndex,
            int arcSegmentPositionIndex,
            string notes)
        {
            NumericalPolicy.RequireFinite(yMm);
            NumericalPolicy.RequireFinite(bDegrees);
            NumericalPolicy.RequireFinite(cDegrees);
            NumericalPolicy.RequireFinite(larcMm);
            NumericalPolicy.RequireFinite(clrMm);
            NumericalPolicy.RequireFinite(startStationMm);
            NumericalPolicy.RequireFinite(endStationMm);

            StepNumber = stepNumber;
            StepLabel = stepLabel ?? string.Empty;
            IsTerminalStraight = isTerminalStraight;
            YMm = yMm;
            BDegrees = bDegrees;
            CDegrees = cDegrees;
            LarcMm = larcMm;
            ClrMm = clrMm;
            StartStationMm = startStationMm;
            EndStationMm = endStationMm;
            LineSegmentPositionIndex = lineSegmentPositionIndex;
            ArcSegmentPositionIndex = arcSegmentPositionIndex;
            Notes = notes ?? string.Empty;
        }
    }

    public sealed class YbcSchedule
    {
        public double OuterDiameterMm { get; }
        public double InnerDiameterMm { get; }
        public int BendCount { get; }
        public double LsumMm { get; }
        public Vec3 InitialFeedDirection { get; }
        public Vec3 InitialBendAxis { get; }
        public IReadOnlyList<YbcRow> Rows { get; }

        public YbcSchedule(
            double outerDiameterMm,
            double innerDiameterMm,
            int bendCount,
            double lsumMm,
            Vec3 initialFeedDirection,
            Vec3 initialBendAxis,
            IEnumerable<YbcRow> rows)
        {
            NumericalPolicy.RequireFinite(outerDiameterMm);
            NumericalPolicy.RequireFinite(innerDiameterMm);
            NumericalPolicy.RequireFinite(lsumMm);
            OuterDiameterMm = outerDiameterMm;
            InnerDiameterMm = innerDiameterMm;
            BendCount = bendCount;
            LsumMm = lsumMm;
            InitialFeedDirection = initialFeedDirection;
            InitialBendAxis = initialBendAxis;
            Rows = Array.AsReadOnly(rows.ToArray());
        }
    }

    public static class YbcCalculator
    {
        private sealed class BendWorkItem
        {
            public int BendOrdinal;
            public double YMm;
            public double BDegrees;
            public double ShiftedCDegrees;
            public double LarcMm;
            public double ClrMm;
            public double StartStationMm;
            public double EndStationMm;
            public int LinePositionIndex;
            public int ArcPositionIndex;
            public Vec3 RightHandBendAxis;
            public Vec3 InTangent;
            public Vec3 OutTangent;
            public string Notes;
        }

        public static YbcSchedule ComputeFromSegments(
            IReadOnlyList<YbcInputSegment> segments,
            double outerDiameterMm,
            double innerDiameterMm,
            NumericalPolicy policy)
        {
            if (segments == null || segments.Count == 0)
                throw new ArgumentException("At least one ordered carrier segment is required.", nameof(segments));
            if (policy == null)
                throw new ArgumentNullException(nameof(policy));

            double station = 0.0;
            double pendingY = 0.0;
            double? pendingStartStation = null;
            int pendingLinePosIndex = -1;
            var pendingLineNotes = new List<string>();
            var bends = new List<BendWorkItem>();

            for (int i = 0; i < segments.Count; i++)
            {
                var seg = segments[i];
                if (seg == null)
                    throw new ArgumentException("Null segment in YBC input list.", nameof(segments));

                if (seg.Kind == CarrierSegmentKind.Line)
                {
                    double len = (seg.End - seg.Start).Length;
                    double segStart = station;
                    double segEnd = station + len;
                    station = segEnd;

                    if (len > 1e-9)
                    {
                        if (!pendingStartStation.HasValue)
                            pendingStartStation = segStart;
                        if (pendingLinePosIndex < 0)
                            pendingLinePosIndex = seg.PositionIndex;
                        pendingY += len;
                        if (!string.IsNullOrWhiteSpace(seg.Note))
                            pendingLineNotes.Add(seg.Note);
                    }
                }
                else
                {
                    if (!seg.Center.HasValue || !seg.RadiusMm.HasValue || seg.RadiusMm.Value <= 0.0)
                        throw new ArgumentException("Arc segment requires bend center and positive CLR.", nameof(segments));

                    double clr = seg.RadiusMm.Value;
                    var center = seg.Center.Value;
                    var r0Unit = (seg.Start - center).Normalize(policy.BaseMm);
                    var inTan = seg.StartTangent.Normalize(policy.RelativeFloor);
                    var outTan = seg.EndTangent.Normalize(policy.RelativeFloor);

                    // Right-handed bend axis u_i matching TubeBuilder::reconstructFromYBC:
                    // perpVec = dirBeforeBend x upForBend = -N_in = r0Unit => upForBend = r0Unit x inTan.
                    // Valid for all 0 < B < 360 deg including exact 180 deg U-bends (no 1/sin(B) singularity).
                    var rightHandAxis = r0Unit.Cross(inTan).Normalize(policy.RelativeFloor);

                    double bRad;
                    if (seg.SignedAngleRad.HasValue)
                    {
                        bRad = Math.Abs(seg.SignedAngleRad.Value);
                    }
                    else
                    {
                        var r1Unit = (seg.End - center).Normalize(policy.BaseMm);
                        double cosB = Math.Max(-1.0, Math.Min(1.0, r0Unit.Dot(r1Unit)));
                        double sinB = rightHandAxis.Dot(r0Unit.Cross(r1Unit));
                        double signed = Math.Atan2(sinB, cosB);
                        if (signed < 0.0) signed += 2.0 * Math.PI;
                        bRad = signed;
                    }

                    double larc = GeometryMath.BendLength(clr, bRad);
                    double segStart = station;
                    double segEnd = GeometryMath.AdvanceLineStation(station, larc);
                    station = segEnd;

                    int bendNum = bends.Count + 1;
                    double rowStart = pendingStartStation ?? segStart;
                    bool hasFeed = pendingY > 1e-9;

                    bends.Add(new BendWorkItem
                    {
                        BendOrdinal = bendNum,
                        YMm = hasFeed ? pendingY : 0.0,
                        BDegrees = bRad * 180.0 / Math.PI,
                        LarcMm = larc,
                        ClrMm = clr,
                        StartStationMm = rowStart,
                        EndStationMm = segEnd,
                        LinePositionIndex = hasFeed ? pendingLinePosIndex : -1,
                        ArcPositionIndex = seg.PositionIndex,
                        RightHandBendAxis = rightHandAxis,
                        InTangent = inTan,
                        OutTangent = outTan,
                        Notes = BuildBendRowNote(pendingLineNotes, seg.Note, bendNum, clr, hasFeed)
                    });

                    pendingY = 0.0;
                    pendingStartStation = null;
                    pendingLinePosIndex = -1;
                    pendingLineNotes.Clear();
                }
            }

            // Compute SHIFTED C angles (row j stores rotation around outgoing straight axis to orient bend j+1).
            // Canonicalize +-180 deg branch sign only within numerical roundoff (1e-5 deg ~ 1.75e-7 rad)
            // so genuine near-180 deg non-coplanar bends (e.g. 179.99 deg) retain exact 3D kinematics.
            const double angle180TolDeg = 1e-5;
            int count180 = 0;
            for (int j = 0; j < bends.Count; j++)
            {
                if (j == bends.Count - 1)
                {
                    bends[j].ShiftedCDegrees = 0.0;
                    continue;
                }

                var curr = bends[j];
                var next = bends[j + 1];
                var feedAxisSum = curr.OutTangent + next.InTangent;
                var feedAxis = feedAxisSum.Length > 1e-6
                    ? feedAxisSum.Normalize(policy.RelativeFloor)
                    : curr.OutTangent.Normalize(policy.RelativeFloor);

                var u0 = (curr.RightHandBendAxis - feedAxis * curr.RightHandBendAxis.Dot(feedAxis)).Normalize(policy.RelativeFloor);
                var u1 = (next.RightHandBendAxis - feedAxis * next.RightHandBendAxis.Dot(feedAxis)).Normalize(policy.RelativeFloor);

                double cosC = Math.Max(-1.0, Math.Min(1.0, u0.Dot(u1)));
                double sinC = feedAxis.Dot(u0.Cross(u1));
                double cDeg = Math.Atan2(sinC, cosC) * 180.0 / Math.PI;

                if (Math.Abs(cDeg) <= 1e-7)
                {
                    cDeg = 0.0;
                }
                else if (cosC < 0.0 && Math.Abs(Math.Abs(cDeg) - 180.0) <= angle180TolDeg)
                {
                    // Deterministic chuck-unwinding +-180 rule matching readstep.cpp & TubeBuilder::reconstructFromYBC
                    count180++;
                    cDeg = (count180 % 2 == 1) ? 180.0 : -180.0;
                }

                curr.ShiftedCDegrees = cDeg;
            }

            var rows = new List<YbcRow>(bends.Count + 1);
            for (int j = 0; j < bends.Count; j++)
            {
                var b = bends[j];
                int stepNo = rows.Count + 1;
                rows.Add(new YbcRow(
                    stepNo,
                    "Bend " + stepNo.ToString(CultureInfo.InvariantCulture),
                    isTerminalStraight: false,
                    b.YMm,
                    b.BDegrees,
                    b.ShiftedCDegrees,
                    b.LarcMm,
                    b.ClrMm,
                    b.StartStationMm,
                    b.EndStationMm,
                    b.LinePositionIndex,
                    b.ArcPositionIndex,
                    b.Notes));
            }

            if (pendingY > 1e-9 || rows.Count == 0)
            {
                int stepNo = rows.Count + 1;
                string stepLabel = bends.Count == 0
                    ? "1 (Straight)"
                    : stepNo.ToString(CultureInfo.InvariantCulture) + " (End)";
                double lastClr = bends.Count > 0 ? bends[bends.Count - 1].ClrMm : 0.0;
                double rowStart = pendingStartStation ?? station;
                rows.Add(new YbcRow(
                    stepNo,
                    stepLabel,
                    isTerminalStraight: true,
                    pendingY,
                    0.0,
                    0.0,
                    0.0,
                    lastClr,
                    rowStart,
                    station,
                    pendingLinePosIndex,
                    arcSegmentPositionIndex: -1,
                    BuildTerminalNote(pendingLineNotes, bends.Count == 0)));
            }

            var initFeed = segments[0].StartTangent.Normalize(policy.RelativeFloor);
            Vec3 initBendAxis;
            if (bends.Count > 0)
            {
                var u0 = bends[0].RightHandBendAxis;
                initBendAxis = (u0 - initFeed * u0.Dot(initFeed)).Normalize(policy.RelativeFloor);
            }
            else
            {
                initBendAxis = Frame.Initial(segments[0].Start, initFeed, 0.0, policy).R;
            }

            return new YbcSchedule(
                outerDiameterMm,
                innerDiameterMm,
                bends.Count,
                station,
                initFeed,
                initBendAxis,
                rows);
        }

        private static string BuildBendRowNote(
            IReadOnlyList<string> lineNotes,
            string arcNote,
            int bendNum,
            double clrMm,
            bool hasFeed)
        {
            string bendDesc = !string.IsNullOrWhiteSpace(arcNote) && arcNote != "Arc"
                ? arcNote
                : string.Format(CultureInfo.InvariantCulture, "Bend {0} (CLR {1:0.##} mm)", bendNum, clrMm);

            if (!hasFeed)
                return "Zero-Feed Compound (Y=0) + " + bendDesc;

            var meaningful = lineNotes.Where(n => !string.IsNullOrWhiteSpace(n) && n != "Line").ToArray();
            if (meaningful.Length == 0)
                return bendDesc;

            return string.Join(" + ", meaningful) + " + " + bendDesc;
        }

        private static string BuildTerminalNote(IReadOnlyList<string> lineNotes, bool straightOnly)
        {
            var meaningful = lineNotes.Where(n => !string.IsNullOrWhiteSpace(n) && n != "Line").ToArray();
            if (straightOnly)
                return meaningful.Length > 0 ? string.Join(" + ", meaningful) : "Straight Cylindrical Tube";
            if (meaningful.Length == 0)
                return "Final Straight Segment";
            return string.Join(" + ", meaningful) + " (Final Straight)";
        }
    }

    public sealed class YbcReconstructedSegment
    {
        public CarrierSegmentKind Kind { get; }
        public Vec3 Start { get; }
        public Vec3 End { get; }
        public Vec3 Midpoint { get; }
        public Vec3? Center { get; }

        public YbcReconstructedSegment(CarrierSegmentKind kind, Vec3 start, Vec3 end, Vec3 midpoint, Vec3? center)
        {
            Kind = kind;
            Start = start;
            End = end;
            Midpoint = midpoint;
            Center = center;
        }
    }

    public sealed class YbcReconstruction
    {
        public IReadOnlyList<YbcReconstructedSegment> Segments { get; }
        public Vec3 EndPosition { get; }
        public Vec3 EndFeedDirection { get; }

        public YbcReconstruction(IEnumerable<YbcReconstructedSegment> segments, Vec3 endPosition, Vec3 endFeedDirection)
        {
            Segments = Array.AsReadOnly(segments.ToArray());
            EndPosition = endPosition;
            EndFeedDirection = endFeedDirection;
        }
    }

    /// <summary>
    /// Exact pure-managed port of TubeBuilder::reconstructFromYBC forward kinematics
    /// (initial pos=(0,0,0), feedDir=+X, upDir=+Z; Y feed -> B bend around upForBend -> C rotation of upForBend around feedDir).
    /// </summary>
    public static class YbcForwardKinematics
    {
        public static YbcReconstruction Reconstruct(YbcSchedule schedule, NumericalPolicy policy)
        {
            if (schedule == null) throw new ArgumentNullException(nameof(schedule));
            if (policy == null) throw new ArgumentNullException(nameof(policy));

            var currentPos = Vec3.Zero;
            var feedDir = Vec3.XAxis;
            var upDir = Vec3.ZAxis;
            var segments = new List<YbcReconstructedSegment>();

            for (int i = 0; i < schedule.Rows.Count; i++)
            {
                var row = schedule.Rows[i];
                var dirBeforeBend = feedDir;
                var upForBend = upDir;

                if (row.YMm > 1e-9)
                {
                    var nextPos = currentPos + feedDir * row.YMm;
                    var mid = (currentPos + nextPos) * 0.5;
                    segments.Add(new YbcReconstructedSegment(CarrierSegmentKind.Line, currentPos, nextPos, mid, null));
                    currentPos = nextPos;
                }

                if (row.BDegrees > 1e-9 && row.ClrMm > 1e-9)
                {
                    double bendAngleRad = row.BDegrees * Math.PI / 180.0;
                    var perpVec = dirBeforeBend.Cross(upForBend).Normalize(policy.RelativeFloor);
                    var centerPnt = currentPos - perpVec * row.ClrMm;
                    var r0 = currentPos - centerPnt;
                    var midPos = centerPnt + Vec3.Rotate(r0, upForBend, 0.5 * bendAngleRad, policy);
                    var nextPos = centerPnt + Vec3.Rotate(r0, upForBend, bendAngleRad, policy);
                    feedDir = Vec3.Rotate(feedDir, upForBend, bendAngleRad, policy).Normalize(policy.RelativeFloor);

                    segments.Add(new YbcReconstructedSegment(CarrierSegmentKind.Arc, currentPos, nextPos, midPos, centerPnt));
                    currentPos = nextPos;
                }

                if (Math.Abs(row.CDegrees) > 1e-9)
                {
                    double cRad = row.CDegrees * Math.PI / 180.0;
                    var rotatedUp = Vec3.Rotate(upForBend, feedDir, cRad, policy);
                    var orthoUp = rotatedUp - feedDir * rotatedUp.Dot(feedDir);
                    upDir = orthoUp.Normalize(policy.RelativeFloor);
                }
                else
                {
                    upDir = upForBend;
                }
            }

            return new YbcReconstruction(segments, currentPos, feedDir);
        }
    }
}
