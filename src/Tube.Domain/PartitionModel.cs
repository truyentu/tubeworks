using System;
using System.Collections.Generic;
using System.Linq;

namespace Tube.Domain
{
    public sealed class PartitionFaceCorrespondence
    {
        public int SourceFaceIndex { get; }
        public int SourceSegmentIndex { get; }
        public int OutputFaceIndex { get; }
        public bool Payload { get; }
        public int WireCount { get; }
        public int EdgeOccurrenceCount { get; }
        public int CachedPlanarPcurveOccurrences { get; }
        public bool SharedGeometry => true;
        public PartitionFaceCorrespondence(int source, int segment, int output, bool payload, int wires, int edges, int cached)
        { SourceFaceIndex = source; SourceSegmentIndex = segment; OutputFaceIndex = output; Payload = payload; WireCount = wires; EdgeOccurrenceCount = edges; CachedPlanarPcurveOccurrences = cached; }
    }
    public sealed class PartitionCapReport
    {
        public int InterfaceIndex { get; }
        public int LeftSegmentIndex => InterfaceIndex;
        public int RightSegmentIndex => InterfaceIndex + 1;
        public IReadOnlyList<int> InnerSourceEdgeIndices { get; }
        public IReadOnlyList<int> OuterSourceEdgeIndices { get; }
        public double AreaMm2 { get; }
        public PartitionCapReport(int index, CarrierInterface ring, double area)
        { InterfaceIndex = index; InnerSourceEdgeIndices = Array.AsReadOnly(ring.InnerEdgeIndices.ToArray()); OuterSourceEdgeIndices = Array.AsReadOnly(ring.OuterEdgeIndices.ToArray()); AreaMm2 = area; }
    }
    public sealed class PartitionRegionReport
    {
        public string RegionId { get; }
        public int SourceSegmentIndex { get; }
        public CarrierSegmentKind Kind { get; }
        public IReadOnlyList<int> SourceFaceIndices { get; }
        public int FaceCount { get; }
        public double VolumeMm3 { get; }
        public bool ExactValid => true;
        public PartitionRegionReport(string id, int segment, CarrierSegmentKind kind, IEnumerable<int> faces, int faceCount, double volume)
        { RegionId = id; SourceSegmentIndex = segment; Kind = kind; SourceFaceIndices = Array.AsReadOnly(faces.OrderBy(x => x).ToArray()); FaceCount = faceCount; VolumeMm3 = volume; }
    }
    public sealed class PartitionReport
    {
        public string PartitionId { get; }
        public string SourceBrepSha256 { get; }
        public string Method => "Native interface-ring extraction; independent copied topology and unchanged shared geometry; oriented cap cancellation";
        public string Status => "Unverified";
        public bool CorrespondenceEstablished => true;
        public bool GeometryCertified => false;
        public double? MaximumErrorUpperBoundMm => null;
        public IReadOnlyList<PartitionFaceCorrespondence> SourceFaces { get; }
        public IReadOnlyList<PartitionCapReport> Caps { get; }
        public IReadOnlyList<PartitionRegionReport> Regions { get; }
        public IReadOnlyList<RegionComparison> RegionComparisons { get; }
        public RegionComparison ExteriorComparison { get; }
        public double SourceVolumeMm3 { get; }
        public int CachedPlanarPcurveOccurrences => SourceFaces.Sum(x => x.CachedPlanarPcurveOccurrences);
        public double RegionVolumeSumMm3 => Regions.Sum(x => x.VolumeMm3);
        public double VolumeDiagnosticDifferenceMm3 => RegionVolumeSumMm3 - SourceVolumeMm3;
        public string Limitation => "Structural lineage and native numerical observations do not certify continuous maximum error; no unbend/straight STEP or 0.05mm certificate";
        public PartitionReport(string id, string hash, IEnumerable<PartitionFaceCorrespondence> faces, IEnumerable<PartitionCapReport> caps,
            IEnumerable<PartitionRegionReport> regions, IEnumerable<RegionComparison> comparisons, RegionComparison exterior, double volume)
        {
            PartitionId = id; SourceBrepSha256 = hash; SourceFaces = Array.AsReadOnly(faces.ToArray()); Caps = Array.AsReadOnly(caps.ToArray());
            Regions = Array.AsReadOnly(regions.ToArray()); RegionComparisons = Array.AsReadOnly(comparisons.ToArray()); ExteriorComparison = exterior; SourceVolumeMm3 = volume;
        }
    }
}
