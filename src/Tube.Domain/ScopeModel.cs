using System;
using System.Collections.Generic;
using System.Linq;

namespace Tube.Domain
{
    public sealed class DirectionalRange
    {
        public double MinMm { get; }
        public double MaxMm { get; }
        public double NumericalResolutionMm { get; }
        public double? MaximumErrorBoundMm => null;
        public string Method => "OCCT7.9.1 enclosing-plane minimum distances on complete trimmed face compounds; analytic/control-net enclosure";
        public DirectionalRange(double min, double max, double resolution)
        {
            NumericalPolicy.RequireFinite(min); NumericalPolicy.RequireFinite(max); NumericalPolicy.RequireFinite(resolution);
            if (min > max || resolution <= 0) throw new ArgumentException("Finite ordered bounded range required.");
            MinMm = min; MaxMm = max; NumericalResolutionMm = resolution;
        }
    }
    public sealed class LinePortion
    {
        public int SourceSegmentIndex { get; }
        public IReadOnlyList<int> FaceIndices { get; }
        public LinePortion(int index, IEnumerable<int> faces)
        { SourceSegmentIndex = index; FaceIndices = Array.AsReadOnly(faces.OrderBy(x => x).ToArray()); }
    }
    public sealed class ScopeResult
    {
        public CarrierChain Chain { get; }
        public IReadOnlyList<int> FaceSegmentIndices { get; }
        public IReadOnlyList<LinePortion> LinePortions { get; }
        public bool ScopeValidated => true;
        public bool GeometryCertified => false;
        public string Method => "Connected exact-valid boundary, evidenced bend edges, topology-owned payload, full-face axial clearance";
        public ScopeResult(CarrierChain chain, IEnumerable<int> owners)
        {
            Chain = chain ?? throw new ArgumentNullException(nameof(chain));
            var ids = owners.ToArray();
            if (ids.Length != chain.SourcePatches.Count || ids.Any(i => i < 0 || i >= chain.Segments.Count)) throw new ArgumentException("Every source face must have one bounded segment owner.");
            FaceSegmentIndices = Array.AsReadOnly(ids);
            LinePortions = Array.AsReadOnly(chain.Segments.Select((s, i) => new { s, i }).Where(x => x.s.Kind == CarrierSegmentKind.Line)
                .Select(x => new LinePortion(x.i, ids.Select((owner, face) => new { owner, face }).Where(y => y.owner == x.i).Select(y => y.face))).ToArray());
        }
    }
}
