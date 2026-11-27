using System;
using System.Collections.Generic;
using System.Linq;

namespace Tube.Domain
{
    public sealed class ProbeCoverage
    {
        public int FaceCount { get; }
        public int SampledFaceCount { get; }
        public int EdgeOccurrenceCount { get; }
        public int SampledEdgeOccurrenceCount { get; }
        public int ProbeCount { get; }
        public int RejectedUvCandidates { get; }
        public double MeasuredMaximumMm { get; }
        public ProbeCoverage(int faces, int sampledFaces, int edges, int sampledEdges, int probes, int rejected, double maximum)
        { FaceCount = faces; SampledFaceCount = sampledFaces; EdgeOccurrenceCount = edges; SampledEdgeOccurrenceCount = sampledEdges; ProbeCount = probes; RejectedUvCandidates = rejected; MeasuredMaximumMm = maximum; }
    }
    public sealed class RegionComparison
    {
        public string Status { get; }
        public bool GeometryCertified => false;
        public double? MaximumErrorUpperBoundMm => null;
        public double MeasuredMaximumMm => Math.Max(Forward.MeasuredMaximumMm, Reverse.MeasuredMaximumMm);
        public double NumericalDistancePrecisionMm { get; }
        public string Method => "Inverse(output) vs source; bidirectional bounded edge/trim-filtered UV probes to face compounds; OCCT minimum distances";
        public ProbeCoverage Forward { get; }
        public ProbeCoverage Reverse { get; }
        public IReadOnlyList<string> CoverageLimitations { get; }
        public RegionComparison(ProbeCoverage forward, ProbeCoverage reverse, double precision, double acceptance)
        {
            Forward = forward; Reverse = reverse; NumericalDistancePrecisionMm = precision;
            Status = MeasuredMaximumMm > acceptance + 2 * precision ? "Rejected" : "Unverified";
            var limits = new List<string> { "Finite probes do not bound continuous surface/trim error; no certified maximum upper bound", "Native numerical minimum-distance results are observations, not a formal error proof" };
            if (forward.FaceCount != reverse.FaceCount || forward.EdgeOccurrenceCount != reverse.EdgeOccurrenceCount) limits.Add("Topology counts differ; split/merge versus lost feature correspondence unresolved");
            if (forward.FaceCount != forward.SampledFaceCount || reverse.FaceCount != reverse.SampledFaceCount) limits.Add("Some trimmed faces have no accepted interior grid probes");
            CoverageLimitations = Array.AsReadOnly(limits.ToArray());
        }
    }
}
