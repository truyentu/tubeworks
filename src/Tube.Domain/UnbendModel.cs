using System;
using System.Collections.Generic;
using System.Linq;

namespace Tube.Domain
{
    public sealed class UnbendFaceMap
    {
        public int SourceFaceIndex { get; }
        public int OutputFaceIndex { get; }
        public int? OriginalSourceFaceIndex { get; }
        public int? PartitionCapIndex { get; }
        public UnbendFaceMap(int source, int output, int? original = null, int? cap = null)
        { SourceFaceIndex = source; OutputFaceIndex = output; OriginalSourceFaceIndex = original; PartitionCapIndex = cap; }
    }
    public sealed class UnbendPieceReport
    {
        public int SourceSegmentIndex { get; }
        public CarrierSegmentKind Kind { get; }
        public string Operation => Kind == CarrierSegmentKind.Line ? "RigidCopy" : "IdealBendReplacement";
        public double StartStationMm { get; }
        public double EndStationMm { get; }
        public IReadOnlyList<int> SourceFaceIds { get; }
        public IReadOnlyList<UnbendFaceMap> FaceMap { get; }
        public IReadOnlyList<double> ForwardMatrix3x4 { get; }
        public IReadOnlyList<double> InverseMatrix3x4 { get; }
        public string OutputFingerprint { get; }
        public RegionComparison Comparison { get; }
        public double VolumeMm3 { get; }
        public UnbendPieceReport(DatumSegment segment, IEnumerable<int> ids, IEnumerable<UnbendFaceMap> faces, double[] forward, double[] inverse, string fingerprint, RegionComparison comparison, double volume)
        {
            SourceSegmentIndex = segment.SourceSegmentIndex; Kind = segment.Kind; StartStationMm = segment.StartStationMm; EndStationMm = segment.EndStationMm;
            SourceFaceIds = Array.AsReadOnly(ids.ToArray()); FaceMap = Array.AsReadOnly(faces.ToArray());
            ForwardMatrix3x4 = forward == null ? null : Array.AsReadOnly((double[])forward.Clone());
            InverseMatrix3x4 = inverse == null ? null : Array.AsReadOnly((double[])inverse.Clone());
            OutputFingerprint = fingerprint; Comparison = comparison; VolumeMm3 = volume;
        }
    }
    public sealed class UnbendReport
    {
        public string Status => "Unverified";
        public bool Joined => false;
        public bool GeometryCertified => false;
        public double? MaximumErrorUpperBoundMm => null;
        public string SourceSha256 { get; }
        public string SourceFingerprint { get; }
        public string StartEndId { get; }
        public double AngularOffsetRad { get; }
        public double DevelopedLengthMm { get; }
        public double OuterDiameterMm { get; }
        public double InnerDiameterMm { get; }
        public IReadOnlyList<UnbendPieceReport> Pieces { get; }
        public int MatchedInterfaces { get; }
        public string Method => "Whole straight solids copied by proper rigid transforms; ideal CLR arc-length annular replacements; pre-fuse only";
        public UnbendReport(string hash, string fingerprint, string end, double offset, double length, double od, double id, IEnumerable<UnbendPieceReport> pieces, int interfaces)
        { SourceSha256 = hash; SourceFingerprint = fingerprint; StartEndId = end; AngularOffsetRad = offset; DevelopedLengthMm = length; OuterDiameterMm = od; InnerDiameterMm = id; Pieces = Array.AsReadOnly(pieces.ToArray()); MatchedInterfaces = interfaces; }
    }
}
