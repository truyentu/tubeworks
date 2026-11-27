using System;
using System.Collections.Generic;
using System.Linq;

namespace Tube.Domain
{
    public enum AnalyticSupportKind { Cylinder, Torus }

    // Infinite support identity only; this does not describe a bounded carrier segment.
    public sealed class AnalyticSurfaceSupport
    {
        public AnalyticSupportKind Kind { get; }
        public Vec3 Location { get; }
        public Vec3 Axis { get; }
        public double RadiusMm { get; }
        public double MajorRadiusMm { get; }

        public AnalyticSurfaceSupport(AnalyticSupportKind kind, Vec3 location, Vec3 axis, double radiusMm, double majorRadiusMm = 0)
        {
            if (kind != AnalyticSupportKind.Cylinder && kind != AnalyticSupportKind.Torus) throw new ArgumentOutOfRangeException(nameof(kind));
            NumericalPolicy.RequireFinite(radiusMm); NumericalPolicy.RequireFinite(majorRadiusMm);
            if (radiusMm <= 0 || (kind == AnalyticSupportKind.Torus ? majorRadiusMm <= 0 : majorRadiusMm != 0))
                throw new ArgumentOutOfRangeException(nameof(radiusMm), "Positive support radii required; cylinder has no major radius.");
            var direction = axis.Normalize(64 * NumericalPolicy.MachineEpsilon);
            var dominant = Math.Abs(direction.X) >= Math.Abs(direction.Y) && Math.Abs(direction.X) >= Math.Abs(direction.Z)
                ? direction.X : Math.Abs(direction.Y) >= Math.Abs(direction.Z) ? direction.Y : direction.Z;
            if (dominant < 0) direction = -direction;
            Kind = kind; Axis = direction; RadiusMm = radiusMm; MajorRadiusMm = majorRadiusMm;
            Location = kind == AnalyticSupportKind.Cylinder ? location - direction * location.Dot(direction) : location;
        }
    }

    // FaceIndex is local to this exact shape traversal, never a persistent identity.
    public sealed class SurfacePatch
    {
        public int FaceIndex { get; }
        public string NativeType { get; }
        public AnalyticSurfaceSupport Support { get; }
        public double UMin { get; }
        public double UMax { get; }
        public double VMin { get; }
        public double VMax { get; }

        public SurfacePatch(int faceIndex, string nativeType, AnalyticSurfaceSupport support, double uMin, double uMax, double vMin, double vMax)
        {
            if (faceIndex < 0) throw new ArgumentOutOfRangeException(nameof(faceIndex));
            if (string.IsNullOrWhiteSpace(nativeType)) throw new ArgumentException("Native surface type required.", nameof(nativeType));
            foreach (var value in new[] { uMin, uMax, vMin, vMax }) NumericalPolicy.RequireFinite(value);
            if (uMin > uMax || vMin > vMax) throw new ArgumentException("Parameter bounds must be ordered.");
            FaceIndex = faceIndex; NativeType = nativeType; Support = support;
            UMin = uMin; UMax = uMax; VMin = vMin; VMax = vMax;
        }
    }

    public sealed class AnalyticSupportGroup
    {
        public AnalyticSurfaceSupport Support { get; }
        public IReadOnlyList<int> FaceIndices { get; }

        public AnalyticSupportGroup(AnalyticSurfaceSupport support, IEnumerable<int> faceIndices)
        {
            Support = support ?? throw new ArgumentNullException(nameof(support));
            if (faceIndices == null) throw new ArgumentNullException(nameof(faceIndices));
            var indices = faceIndices.OrderBy(x => x).ToArray();
            if (indices.Length == 0 || indices.Any(x => x < 0) || indices.Distinct().Count() != indices.Length)
                throw new ArgumentException("Expected distinct nonnegative face indices.", nameof(faceIndices));
            FaceIndices = Array.AsReadOnly(indices);
        }
    }
}
