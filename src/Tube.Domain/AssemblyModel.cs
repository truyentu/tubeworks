using System;
using System.Collections.Generic;
using System.Linq;

namespace Tube.Domain
{
    public sealed class AssemblyFaceReport
    {
        public int PieceIndex { get; }
        public int PrefuseFaceIndex { get; }
        public int FinalFaceIndex { get; }
        public int? OriginalSourceFaceIndex { get; }
        public bool Payload { get; }
        public int OriginalWireCount { get; }
        public int FinalWireCount { get; }
        public int OriginalEdgeOccurrences { get; }
        public int FinalEdgeOccurrences { get; }
        public AssemblyFaceReport(int piece, int before, int after, int? source, bool payload, int wiresBefore, int wiresAfter, int edgesBefore, int edgesAfter)
        { PieceIndex = piece; PrefuseFaceIndex = before; FinalFaceIndex = after; OriginalSourceFaceIndex = source; Payload = payload; OriginalWireCount = wiresBefore; FinalWireCount = wiresAfter; OriginalEdgeOccurrences = edgesBefore; FinalEdgeOccurrences = edgesAfter; }
    }
    public sealed class AssemblyRegionReport
    {
        public int PieceIndex { get; }
        public int SourceSegmentIndex { get; }
        public RegionComparison BeforeAfterComparison { get; }
        public RegionComparison SourceComparison { get; }
        public AssemblyRegionReport(int piece, int source, RegionComparison before, RegionComparison original)
        { PieceIndex = piece; SourceSegmentIndex = source; BeforeAfterComparison = before; SourceComparison = original; }
    }
    public sealed class AssemblyReport
    {
        public string Status => "Unverified";
        public bool Joined => true;
        public bool GeometryCertified => false;
        public double? MaximumErrorUpperBoundMm => null;
        public string Method => "Independent deep copy; audited internal caps omitted; exterior sewing; one-to-one faces with native edge history and bidirectional provisional observations";
        public int FreeEdges { get; }
        public int MultipleEdges { get; }
        public int DeletedFaces { get; }
        public int RemovedInternalCaps { get; }
        public string SourceSha256 { get; }
        public string SourceFingerprint { get; }
        public string OutputFingerprint { get; }
        public double DevelopedLengthMm { get; }
        public double OuterDiameterMm { get; }
        public double InnerDiameterMm { get; }
        public string StartEndId { get; }
        public double AngularOffsetRad { get; }
        public double MaximumToleranceMm { get; }
        public double SewingToleranceMm { get; }
        public double SewingMinToleranceMm { get; }
        public double SewingMaxToleranceMm { get; }
        public bool SameParameterMode { get; }
        public bool LocalTolerancesMode { get; }
        public bool NonManifoldMode { get; }
        public RegionComparison BoundaryComparison { get; }
        public IReadOnlyList<AssemblyFaceReport> Faces { get; }
        public IReadOnlyList<AssemblyRegionReport> Regions { get; }
        public AssemblyReport(UnbendReport input, string fingerprint, double tolerance, int free, int multiple, int deleted, int caps,
            double sewing, double minimum, double maximum, bool sameParameter, bool local, bool nonmanifold,
            IEnumerable<AssemblyFaceReport> faces, IEnumerable<AssemblyRegionReport> regions, RegionComparison boundary)
        {
            SourceSha256 = input.SourceSha256; SourceFingerprint = input.SourceFingerprint; DevelopedLengthMm = input.DevelopedLengthMm;
            OuterDiameterMm = input.OuterDiameterMm; InnerDiameterMm = input.InnerDiameterMm; StartEndId = input.StartEndId; AngularOffsetRad = input.AngularOffsetRad;
            OutputFingerprint = fingerprint; MaximumToleranceMm = tolerance; FreeEdges = free; MultipleEdges = multiple; DeletedFaces = deleted; RemovedInternalCaps = caps;
            SewingToleranceMm = sewing; SewingMinToleranceMm = minimum; SewingMaxToleranceMm = maximum; SameParameterMode = sameParameter; LocalTolerancesMode = local; NonManifoldMode = nonmanifold;
            Faces = Array.AsReadOnly(faces.ToArray()); Regions = Array.AsReadOnly(regions.ToArray()); BoundaryComparison = boundary;
        }
    }
}
