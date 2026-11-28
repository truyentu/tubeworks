using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Macad.Occt;
using Tube.Domain;

namespace Tube.Cad
{
    public sealed class DatumResult
    {
        public ScopeResult Scope { get; }
        public TerminalEnvelope EndA { get; }
        public TerminalEnvelope EndB { get; }
        public string StartEndId { get; }
        public string SourceSha256 { get; }
        public double AngularOffsetRad { get; }
        public bool UsedFullPrecisionTieBreak { get; }
        public IReadOnlyList<DatumSegment> Segments { get; }
        public double TotalLengthMm => Segments[Segments.Count - 1].EndStationMm;
        public bool TerminalDatumResolved => true;
        public bool GeometryCertified => false;
        public string Status => "KernelComputed/UnverifiedGeometry";
        internal DatumResult(ScopeResult scope, TerminalEnvelope a, TerminalEnvelope b, string startId, string hash, double offset, bool tie, IEnumerable<DatumSegment> segments)
        { Scope = scope; EndA = a; EndB = b; StartEndId = startId; SourceSha256 = hash; AngularOffsetRad = offset; UsedFullPrecisionTieBreak = tie; Segments = Array.AsReadOnly(segments.ToArray()); }
        public void RequireSourceHash(string hash)
        { if (!string.Equals(SourceSha256, hash, StringComparison.OrdinalIgnoreCase)) throw new CadException("SourceHashMismatch", "Saved datum cannot be reused for a different input hash."); }
    }

    internal sealed class DatumTerminals
    {
        internal ScopeResult Scope { get; }
        internal TerminalEnvelope EndA { get; }
        internal TerminalEnvelope EndB { get; }
        internal TerminalEnvelope FirstEnd { get; }
        internal Vec3 FirstMarker { get; }
        internal Vec3 LastMarker { get; }
        internal bool UsedFullPrecisionTieBreak { get; }

        internal DatumTerminals(ScopeResult scope, TerminalEnvelope endA, TerminalEnvelope endB, TerminalEnvelope firstEnd, Vec3 firstMarker, Vec3 lastMarker, bool tieBreak)
        {
            Scope = scope;
            EndA = endA;
            EndB = endB;
            FirstEnd = firstEnd;
            FirstMarker = firstMarker;
            LastMarker = lastMarker;
            UsedFullPrecisionTieBreak = tieBreak;
        }
    }

    public static class DatumResolver
    {
        public static DatumResult Resolve(TopoDS_Shape shape, NumericalPolicy policy, string sourceSha256, string startEndId = "A", double angularOffsetRad = 0)
        {
            ValidateParameters(sourceSha256, startEndId, angularOffsetRad);
            var scope = ScopeValidator.Validate(shape, policy);
            var terminals = ResolveTerminals(shape, scope, policy);
            return ResolveFromTerminals(terminals, policy, sourceSha256, startEndId, angularOffsetRad);
        }

        internal static DatumTerminals ResolveTerminals(TopoDS_Shape shape, ScopeResult scope, NumericalPolicy policy)
        {
            if (scope == null) throw new ArgumentNullException(nameof(scope));
            if (policy == null) throw new ArgumentNullException(nameof(policy));
            var chain = scope.Chain;
            var n = chain.Segments.Count;
            Vec3 firstMarker, lastMarker, firstOut, lastOut;
            DirectionalRange firstRange, lastRange;
            if (chain.ClosedLoopSplitPoint.HasValue)
            {
                var splitPt = chain.ClosedLoopSplitPoint.Value;
                firstOut = -chain.Segments[0].StartTangent;
                lastOut = chain.Segments[n - 1].EndTangent;
                var firstAnchor = chain.Segments[0].End.Value;
                var lastAnchor = chain.Segments[n - 1].Start.Value;
                double firstHalfLen = (firstAnchor - splitPt).Length;
                double lastHalfLen = (splitPt - lastAnchor).Length;
                if (firstHalfLen <= policy.RecognizeLinearMm || lastHalfLen <= policy.RecognizeLinearMm)
                    throw new CadException("UnresolvedExtrema", "Closed-loop split straight halves must exceed working resolution.");
                firstRange = new DirectionalRange(0.0, firstHalfLen, policy.RecognizeLinearMm);
                lastRange = new DirectionalRange(0.0, lastHalfLen, policy.RecognizeLinearMm);
                firstMarker = splitPt;
                lastMarker = splitPt;
                var loopRoundedOrder = Compare(firstAnchor, lastAnchor, true);
                var loopOrder = loopRoundedOrder == 0 ? Compare(firstAnchor, lastAnchor, false) : loopRoundedOrder;
                var loopFirstIsA = loopOrder < 0;
                var loopFirstEnd = new TerminalEnvelope(loopFirstIsA ? "A" : "B", 0, firstMarker, firstOut, firstRange);
                var loopLastEnd = new TerminalEnvelope(loopFirstIsA ? "B" : "A", n - 1, lastMarker, lastOut, lastRange);
                return new DatumTerminals(
                    scope,
                    loopFirstIsA ? loopFirstEnd : loopLastEnd,
                    loopFirstIsA ? loopLastEnd : loopFirstEnd,
                    loopFirstEnd,
                    firstMarker,
                    lastMarker,
                    loopRoundedOrder == 0);
            }

            if (n == 1)
            {
                var axis = chain.Segments[0].StartTangent;
                int refFace = chain.Segments[0].InnerFaceIndices.Count > 0
                    ? chain.Segments[0].InnerFaceIndices[0]
                    : chain.Segments[0].OuterFaceIndices[0];
                var origin = chain.SourcePatches[refFace].Support.Location;
                using (var portion = BoundedGeometry.Faces(shape, scope.LinePortions[0].FaceIndices))
                    firstRange = lastRange = BoundedGeometry.Project(portion, Frame.Initial(origin, axis, 0, policy), policy);
                firstMarker = origin + axis * firstRange.MinMm;
                lastMarker = origin + axis * firstRange.MaxMm;
                firstOut = -axis;
                lastOut = axis;
            }
            else
            {
                firstOut = -chain.Segments[0].StartTangent;
                lastOut = chain.Segments[n - 1].EndTangent;
                var firstAnchor = chain.Segments[0].End.Value;
                var lastAnchor = chain.Segments[n - 1].Start.Value;
                using (var portion = BoundedGeometry.Faces(shape, scope.LinePortions.First(x => x.SourceSegmentIndex == 0).FaceIndices))
                    firstRange = BoundedGeometry.Project(portion, Frame.Initial(firstAnchor, firstOut, 0, policy), policy);
                using (var portion = BoundedGeometry.Faces(shape, scope.LinePortions.First(x => x.SourceSegmentIndex == n - 1).FaceIndices))
                    lastRange = BoundedGeometry.Project(portion, Frame.Initial(lastAnchor, lastOut, 0, policy), policy);
                if (firstRange.MaxMm <= policy.RecognizeLinearMm || lastRange.MaxMm <= policy.RecognizeLinearMm)
                    throw new CadException("UnresolvedExtrema", "Terminal extent must extend beyond its interface.");
                firstMarker = firstAnchor + firstOut * firstRange.MaxMm;
                lastMarker = lastAnchor + lastOut * lastRange.MaxMm;
            }
            if ((firstMarker - lastMarker).Length <= policy.RecognizeLinearMm)
                throw new CadException("AmbiguousTerminalDatum", "Terminal markers are indistinguishable at working resolution.");
            var roundedOrder = Compare(firstMarker, lastMarker, true);
            var order = roundedOrder == 0 ? Compare(firstMarker, lastMarker, false) : roundedOrder;
            var firstIsA = order < 0;
            var firstEnd = new TerminalEnvelope(firstIsA ? "A" : "B", 0, firstMarker, firstOut, firstRange);
            var lastEnd = new TerminalEnvelope(firstIsA ? "B" : "A", n - 1, lastMarker, lastOut, lastRange);
            var a = firstIsA ? firstEnd : lastEnd;
            var b = firstIsA ? lastEnd : firstEnd;
            return new DatumTerminals(scope, a, b, firstEnd, firstMarker, lastMarker, roundedOrder == 0);
        }

        internal static DatumResult ResolveFromTerminals(DatumTerminals terminals, NumericalPolicy policy, string sourceSha256, string startEndId = "A", double angularOffsetRad = 0)
        {
            if (terminals == null) throw new ArgumentNullException(nameof(terminals));
            if (policy == null) throw new ArgumentNullException(nameof(policy));
            ValidateParameters(sourceSha256, startEndId, angularOffsetRad);

            var scope = terminals.Scope;
            var chain = scope.Chain;
            var n = chain.Segments.Count;
            var a = terminals.EndA;
            var b = terminals.EndB;
            var selected = startEndId == "A" ? a : b;
            var reverse = !ReferenceEquals(selected, terminals.FirstEnd);
            var frame = Frame.Initial(selected.Marker, -selected.OutwardTangent, angularOffsetRad, policy);
            var segments = new List<DatumSegment>(n);
            double station = 0;
            for (int position = 0; position < n; position++)
            {
                var index = reverse ? n - 1 - position : position;
                var segment = chain.Segments[index];
                var sourceStart = segment.Start ?? terminals.FirstMarker;
                var sourceEnd = segment.End ?? terminals.LastMarker;
                var start = reverse ? sourceEnd : sourceStart;
                var end = reverse ? sourceStart : sourceEnd;
                var startFrame = frame.At(start, policy);
                Frame endFrame;
                double length;
                if (segment.Kind == CarrierSegmentKind.Line)
                {
                    var tangent = (end - start).Normalize(policy.RecognizeLinearMm);
                    if ((tangent - frame.T).Length > 2 * Math.Sin(policy.RecognizeAngularRad / 2) + 128 * policy.RelativeFloor)
                        throw new CadException("DatumFrameMismatch", "Line frame disagrees with selected traversal.");
                    length = (end - start).Length;
                    endFrame = startFrame.At(end, policy);
                }
                else
                {
                    var angle = segment.SignedAngleRad.Value * (reverse ? -1 : 1);
                    length = GeometryMath.BendLength(segment.RadiusMm.Value, angle);
                    endFrame = startFrame.AroundArc(segment.Center.Value, segment.BendAxis.Value, angle, policy).At(end, policy);
                }
                var next = GeometryMath.AdvanceLineStation(station, length);
                segments.Add(new DatumSegment(index, segment.Kind, start, end, station, next, startFrame, endFrame));
                station = next;
                frame = endFrame;
            }
            return new DatumResult(scope, a, b, startEndId, sourceSha256.ToLowerInvariant(), angularOffsetRad, terminals.UsedFullPrecisionTieBreak, segments);
        }

        private static void ValidateParameters(string sourceSha256, string startEndId, double angularOffsetRad)
        {
            if (sourceSha256 == null || !Regex.IsMatch(sourceSha256, "\\A[0-9a-fA-F]{64}\\z"))
                throw new ArgumentException("A source SHA256 identity is required.");
            if (startEndId != "A" && startEndId != "B")
                throw new ArgumentException("Start end must be A or B.");
            if (!double.IsFinite(angularOffsetRad))
                throw new ArgumentOutOfRangeException(nameof(angularOffsetRad));
        }

        private static int Compare(Vec3 a, Vec3 b, bool rounded)
        {
            double Coordinate(double x) => rounded ? Math.Round(x, 3, MidpointRounding.AwayFromZero) : x;
            var result = Coordinate(a.X).CompareTo(Coordinate(b.X));
            if (result == 0) result = Coordinate(a.Y).CompareTo(Coordinate(b.Y));
            return result == 0 ? Coordinate(a.Z).CompareTo(Coordinate(b.Z)) : result;
        }
    }
}
