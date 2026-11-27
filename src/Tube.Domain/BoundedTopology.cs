using System;
using System.Collections.Generic;
using System.Linq;

namespace Tube.Domain
{
    public sealed class CircularEdgeSupport
    {
        public Vec3 Center { get; }
        public Vec3 Axis { get; }
        public double RadiusMm { get; }
        public CircularEdgeSupport(Vec3 center, Vec3 axis, double radiusMm)
        {
            NumericalPolicy.RequireFinite(radiusMm);
            if (radiusMm <= 0) throw new ArgumentOutOfRangeException(nameof(radiusMm));
            Center = center; Axis = axis.Normalize(64 * NumericalPolicy.MachineEpsilon); RadiusMm = radiusMm;
        }
    }

    public sealed class SurfaceEdgeUse
    {
        public int FaceIndex { get; }
        public string Orientation { get; }
        public SurfaceEdgeUse(int faceIndex, string orientation)
        {
            if (faceIndex < 0) throw new ArgumentOutOfRangeException(nameof(faceIndex));
            if (string.IsNullOrWhiteSpace(orientation)) throw new ArgumentException("Edge orientation required.", nameof(orientation));
            FaceIndex = faceIndex; Orientation = orientation;
        }
    }

    public sealed class BoundedEdge
    {
        public int EdgeIndex { get; }
        public string NativeType { get; }
        public bool Degenerate { get; }
        public double? FirstParameter { get; }
        public double? LastParameter { get; }
        public Vec3? StartPoint { get; }
        public Vec3? EndPoint { get; }
        public CircularEdgeSupport Circle { get; }
        public IReadOnlyList<SurfaceEdgeUse> Uses { get; }
        public IReadOnlyList<int> FaceIndices { get; }

        public BoundedEdge(int edgeIndex, string nativeType, bool degenerate, double? firstParameter, double? lastParameter,
            Vec3? startPoint, Vec3? endPoint, CircularEdgeSupport circle, IEnumerable<SurfaceEdgeUse> uses)
        {
            if (edgeIndex < 0) throw new ArgumentOutOfRangeException(nameof(edgeIndex));
            if (string.IsNullOrWhiteSpace(nativeType)) throw new ArgumentException("Native edge type required.", nameof(nativeType));
            if (degenerate)
            {
                if (firstParameter.HasValue || lastParameter.HasValue || startPoint.HasValue || endPoint.HasValue || circle != null)
                    throw new ArgumentException("Degenerate topology has no3D curve metadata.");
            }
            else
            {
                if (!firstParameter.HasValue || !lastParameter.HasValue || !startPoint.HasValue || !endPoint.HasValue)
                    throw new ArgumentException("Nondegenerate bounded edge metadata is required.");
                NumericalPolicy.RequireFinite(firstParameter.Value); NumericalPolicy.RequireFinite(lastParameter.Value);
                if (firstParameter.Value > lastParameter.Value) throw new ArgumentException("Curve parameter range must be ordered.");
            }
            if (uses == null) throw new ArgumentNullException(nameof(uses));
            var occurrences = uses.ToArray();
            if (occurrences.Length == 0 || occurrences.Any(x => x == null)) throw new ArgumentException("Edge occurrence evidence required.", nameof(uses));
            EdgeIndex = edgeIndex; NativeType = nativeType; Degenerate = degenerate;
            FirstParameter = firstParameter; LastParameter = lastParameter; StartPoint = startPoint; EndPoint = endPoint; Circle = circle;
            Uses = Array.AsReadOnly(occurrences);
            FaceIndices = Array.AsReadOnly(occurrences.Select(x => x.FaceIndex).Distinct().OrderBy(x => x).ToArray());
        }
    }

    public sealed class SurfaceTopologySnapshot
    {
        public IReadOnlyList<SurfacePatch> Patches { get; }
        public IReadOnlyList<BoundedEdge> Edges { get; }
        public SurfaceTopologySnapshot(IEnumerable<SurfacePatch> patches, IEnumerable<BoundedEdge> edges)
        {
            if (patches == null) throw new ArgumentNullException(nameof(patches));
            if (edges == null) throw new ArgumentNullException(nameof(edges));
            var faces = patches.ToArray(); var boundaries = edges.ToArray();
            if (faces.Where((x, i) => x == null || x.FaceIndex != i).Any() ||
                boundaries.Where((x, i) => x == null || x.EdgeIndex != i).Any() ||
                boundaries.Any(x => x.FaceIndices.Any(i => i >= faces.Length)))
                throw new ArgumentException("Snapshot requires contiguous local identities and valid incident faces.");
            Patches = Array.AsReadOnly(faces); Edges = Array.AsReadOnly(boundaries);
        }
    }
}
