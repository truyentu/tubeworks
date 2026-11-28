using System;
using System.Collections.Generic;
using System.Linq;

namespace Tube.Domain
{
    public enum CarrierSegmentKind { Line, Arc }
    public sealed class CarrierSegment
    {
        public CarrierSegmentKind Kind { get; }
        public Vec3? Start { get; }
        public Vec3? End { get; }
        public Vec3 StartTangent { get; }
        public Vec3 EndTangent { get; }
        public Vec3? Center { get; }
        public Vec3? BendAxis { get; }
        public double? RadiusMm { get; }
        public double? SignedAngleRad { get; }
        public double? LengthMm { get; }
        public IReadOnlyList<int> InnerFaceIndices { get; }
        public IReadOnlyList<int> OuterFaceIndices { get; }
        public CarrierSegment(CarrierSegmentKind kind, Vec3? start, Vec3? end, Vec3 startTangent, Vec3 endTangent,
            Vec3? center, Vec3? bendAxis, double? radiusMm, double? signedAngleRad, double? lengthMm, IEnumerable<int> innerFaces, IEnumerable<int> outerFaces)
        {
            Kind = kind; Start = start; End = end; StartTangent = startTangent; EndTangent = endTangent;
            Center = center; BendAxis = bendAxis; RadiusMm = radiusMm; SignedAngleRad = signedAngleRad; LengthMm = lengthMm;
            InnerFaceIndices = Array.AsReadOnly(innerFaces.OrderBy(x => x).ToArray());
            OuterFaceIndices = Array.AsReadOnly(outerFaces.OrderBy(x => x).ToArray());
        }
    }
    public sealed class CarrierInterface
    {
        public Vec3 Center { get; }
        public Vec3 Axis { get; }
        public IReadOnlyList<int> InnerEdgeIndices { get; }
        public IReadOnlyList<int> OuterEdgeIndices { get; }
        public CarrierInterface(Vec3 center, Vec3 axis, IEnumerable<int> innerEdges, IEnumerable<int> outerEdges)
        {
            Center = center; Axis = axis;
            InnerEdgeIndices = Array.AsReadOnly(innerEdges.OrderBy(x => x).ToArray());
            OuterEdgeIndices = Array.AsReadOnly(outerEdges.OrderBy(x => x).ToArray());
        }
    }
    public sealed class CarrierChain
    {
        public double InnerDiameterMm { get; }
        public double OuterDiameterMm { get; }
        public IReadOnlyList<CarrierSegment> Segments { get; }
        public IReadOnlyList<CarrierInterface> Interfaces { get; }
        public IReadOnlyList<SurfacePatch> SourcePatches { get; }
        public IReadOnlyList<int> PayloadFaceIndices { get; }
        public Vec3? ClosedLoopSplitPoint { get; }
        public bool IsClosedLoopSplit => ClosedLoopSplitPoint.HasValue;
        public bool GeometryCertified => false;
        public bool ScopeValidated => false;
        public bool TerminalDatumResolved => false;
        public string OrderingConvention => "Provisional terminal-interface order (optionally reversed); CutEnvelope A/B unresolved";
        public CarrierChain(double innerRadius, double outerRadius, IEnumerable<CarrierSegment> segments, IEnumerable<CarrierInterface> interfaces,
            IEnumerable<SurfacePatch> sourcePatches, IEnumerable<int> payloadFaces, Vec3? closedLoopSplitPoint = null)
        {
            InnerDiameterMm = 2 * innerRadius; OuterDiameterMm = 2 * outerRadius;
            Segments = Array.AsReadOnly(segments.ToArray()); Interfaces = Array.AsReadOnly(interfaces.ToArray());
            SourcePatches = Array.AsReadOnly(sourcePatches.ToArray()); PayloadFaceIndices = Array.AsReadOnly(payloadFaces.OrderBy(x => x).ToArray());
            ClosedLoopSplitPoint = closedLoopSplitPoint;
        }
    }
}
