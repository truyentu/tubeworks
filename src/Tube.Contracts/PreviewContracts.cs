using System;
using System.Runtime.Serialization;

namespace Tube.Contracts
{
    [DataContract]
    public sealed class PreviewVec3
    {
        [DataMember] public double X { get; set; }
        [DataMember] public double Y { get; set; }
        [DataMember] public double Z { get; set; }

        public void ValidateFinite(string name)
        {
            if (!IsFinite(X) || !IsFinite(Y) || !IsFinite(Z))
                throw new ProtocolException("InvalidPreviewVector", "Non-finite coordinate in " + name + ".");
        }

        public double LengthSquared => X * X + Y * Y + Z * Z;

        internal static bool IsFinite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);
    }

    [DataContract]
    public sealed class PreviewMarker
    {
        [DataMember] public string Id { get; set; }
        [DataMember] public bool Selected { get; set; }
        [DataMember] public PreviewVec3 Position { get; set; }
        [DataMember] public PreviewVec3 OutwardTangent { get; set; }

        public void Validate()
        {
            if (Id != "A" && Id != "B")
                throw new ProtocolException("InvalidPreviewMarker", "Preview marker ID must be A or B.");
            if (Position == null || OutwardTangent == null)
                throw new ProtocolException("InvalidPreviewMarker", "Preview marker requires position and outward tangent.");
            Position.ValidateFinite("Marker.Position");
            OutwardTangent.ValidateFinite("Marker.OutwardTangent");
            double tangentLenSq = OutwardTangent.LengthSquared;
            if (!PreviewVec3.IsFinite(tangentLenSq) || tangentLenSq <= 1e-12)
                throw new ProtocolException("InvalidPreviewMarker", "Preview marker outward tangent cannot be zero or overflow.");
        }
    }

    [DataContract]
    public sealed class PreviewTriad
    {
        [DataMember] public PreviewVec3 Origin { get; set; }
        [DataMember] public PreviewVec3 AxisR { get; set; }
        [DataMember] public PreviewVec3 AxisS { get; set; }
        [DataMember] public PreviewVec3 AxisT { get; set; }
        [DataMember] public double ScaleMm { get; set; } = 25.0;

        public void Validate()
        {
            if (Origin == null || AxisR == null || AxisS == null || AxisT == null)
                throw new ProtocolException("InvalidPreviewTriad", "Preview triad requires origin and R/S/T axes.");
            Origin.ValidateFinite("Triad.Origin");
            AxisR.ValidateFinite("Triad.AxisR");
            AxisS.ValidateFinite("Triad.AxisS");
            AxisT.ValidateFinite("Triad.AxisT");
            if (!PreviewVec3.IsFinite(ScaleMm) || ScaleMm <= 0)
                throw new ProtocolException("InvalidPreviewTriad", "Preview triad scale must be positive and finite.");
            double rSq = AxisR.LengthSquared, sSq = AxisS.LengthSquared, tSq = AxisT.LengthSquared;
            if (!PreviewVec3.IsFinite(rSq) || !PreviewVec3.IsFinite(sSq) || !PreviewVec3.IsFinite(tSq) ||
                rSq <= 1e-12 || sSq <= 1e-12 || tSq <= 1e-12)
                throw new ProtocolException("InvalidPreviewTriad", "Preview triad axes cannot be zero or overflow.");
            var cx = AxisR.Y * AxisS.Z - AxisR.Z * AxisS.Y;
            var cy = AxisR.Z * AxisS.X - AxisR.X * AxisS.Z;
            var cz = AxisR.X * AxisS.Y - AxisR.Y * AxisS.X;
            var det = cx * AxisT.X + cy * AxisT.Y + cz * AxisT.Z;
            if (!PreviewVec3.IsFinite(det) || det <= 0.5)
                throw new ProtocolException("InvalidPreviewTriad", "Preview triad must be right-handed.");
        }
    }

    [DataContract]
    public sealed class PreviewPolyline
    {
        [DataMember] public string Kind { get; set; }
        [DataMember] public int SegmentIndex { get; set; }
        [DataMember] public double[] Points { get; set; }

        public void Validate()
        {
            if (Kind != "CenterlineLine" && Kind != "CenterlineArc")
                throw new ProtocolException("InvalidPreviewOverlay", "Unsupported polyline overlay kind.");
            if (SegmentIndex < 0)
                throw new ProtocolException("InvalidPreviewOverlay", "Polyline segment index cannot be negative.");
            if (Points == null || Points.Length < 6 || Points.Length % 3 != 0)
                throw new ProtocolException("InvalidPreviewOverlay", "Polyline requires at least two 3D points.");
            for (int i = 0; i < Points.Length; i++)
                if (!PreviewVec3.IsFinite(Points[i]))
                    throw new ProtocolException("InvalidPreviewOverlay", "Non-finite coordinate in polyline overlay.");
        }
    }

    [DataContract]
    public sealed class PreviewArtifact
    {
        [DataMember] public int SchemaVersion { get; set; } = 1;
        [DataMember] public string JobId { get; set; }
        [DataMember] public string InputSha256 { get; set; }
        [DataMember] public string CoordinateSpace { get; set; }
        [DataMember] public string Units { get; set; } = "mm";
        [DataMember] public bool IsApproximation { get; set; } = true;
        [DataMember] public double LinearDeflectionMm { get; set; } = 0.1;
        [DataMember] public double[] Positions { get; set; }
        [DataMember] public double[] Normals { get; set; }
        [DataMember] public int[] TriangleIndices { get; set; }
        [DataMember] public int[] TriangleSegmentIndices { get; set; }
        [DataMember] public int[] TriangleSolidIndices { get; set; }
        [DataMember] public PreviewVec3 BoundsMin { get; set; }
        [DataMember] public PreviewVec3 BoundsMax { get; set; }
        [DataMember] public PreviewMarker[] Markers { get; set; }
        [DataMember] public PreviewTriad InitialTriad { get; set; }
        [DataMember] public PreviewPolyline[] Centerline { get; set; }

        public void Validate(string expectedJobId = null, string expectedInputSha256 = null)
        {
            if (SchemaVersion != 1)
                throw new ProtocolException("UnsupportedPreviewSchema", "Expected preview schema version 1.");
            if (!Guid.TryParseExact(JobId, "N", out _))
                throw new ProtocolException("InvalidJobId", "Preview JobId must be a UUID-N string.");
            if (InputSha256 == null || InputSha256.Length != 64 || !IsHex(InputSha256))
                throw new ProtocolException("InvalidInputHash", "Preview InputSha256 must contain 64 hexadecimal characters.");
            if (expectedJobId != null && !string.Equals(JobId, expectedJobId, StringComparison.OrdinalIgnoreCase))
                throw new ProtocolException("StalePreviewArtifact", "Preview artifact belongs to a different job.");
            if (expectedInputSha256 != null && !string.Equals(InputSha256, expectedInputSha256, StringComparison.OrdinalIgnoreCase))
                throw new ProtocolException("StalePreviewArtifact", "Preview artifact belongs to a different input hash.");
            if (CoordinateSpace != "Source" && CoordinateSpace != "Straight" && CoordinateSpace != "AssemblyContext")
                throw new ProtocolException("InvalidPreviewSpace", "Preview coordinate space must be Source, Straight, or AssemblyContext.");
            if (Units != "mm")
                throw new ProtocolException("UnsupportedPreviewUnits", "Preview coordinates must be in millimetres.");
            if (!IsApproximation || !PreviewVec3.IsFinite(LinearDeflectionMm) || LinearDeflectionMm <= 0)
                throw new ProtocolException("InvalidPreviewMetadata", "Preview must explicitly record positive mesh deflection approximation.");
            if (Positions == null || Positions.Length < 9 || Positions.Length % 3 != 0)
                throw new ProtocolException("InvalidPreviewMesh", "Preview positions require at least one 3D triangle.");
            if (Normals == null || Normals.Length != Positions.Length)
                throw new ProtocolException("InvalidPreviewMesh", "Preview normals must match position count.");
            if (TriangleIndices == null || TriangleIndices.Length < 3 || TriangleIndices.Length % 3 != 0)
                throw new ProtocolException("InvalidPreviewMesh", "Preview triangle indices must be a non-empty multiple of 3.");

            int vertexCount = Positions.Length / 3;
            for (int i = 0; i < Positions.Length; i++)
                if (!PreviewVec3.IsFinite(Positions[i]))
                    throw new ProtocolException("InvalidPreviewMesh", "Preview vertex coordinate is non-finite.");

            for (int v = 0; v < vertexCount; v++)
            {
                double nx = Normals[v * 3];
                double ny = Normals[v * 3 + 1];
                double nz = Normals[v * 3 + 2];
                if (!PreviewVec3.IsFinite(nx) || !PreviewVec3.IsFinite(ny) || !PreviewVec3.IsFinite(nz))
                    throw new ProtocolException("InvalidPreviewMesh", "Preview normal coordinate is non-finite.");
                double lenSq = nx * nx + ny * ny + nz * nz;
                if (!PreviewVec3.IsFinite(lenSq) || lenSq <= 1e-12)
                    throw new ProtocolException("InvalidPreviewMesh", "Preview vertex normal has zero or overflowing length.");
            }

            for (int t = 0; t < TriangleIndices.Length; t += 3)
            {
                int i0 = TriangleIndices[t];
                int i1 = TriangleIndices[t + 1];
                int i2 = TriangleIndices[t + 2];
                if (i0 < 0 || i0 >= vertexCount || i1 < 0 || i1 >= vertexCount || i2 < 0 || i2 >= vertexCount)
                    throw new ProtocolException("InvalidPreviewMesh", "Preview triangle index out of vertex bounds.");
                if (i0 == i1 || i1 == i2 || i2 == i0)
                    throw new ProtocolException("InvalidPreviewMesh", "Preview triangle contains duplicate vertex indices.");
            }

            if (TriangleSegmentIndices != null)
            {
                if (TriangleSegmentIndices.Length != TriangleIndices.Length / 3)
                    throw new ProtocolException("InvalidPreviewMesh", "Preview triangle segment owner count must match triangle count.");
                for (int t = 0; t < TriangleSegmentIndices.Length; t++)
                    if (TriangleSegmentIndices[t] < -1)
                        throw new ProtocolException("InvalidPreviewMesh", "Preview triangle segment owner index cannot be less than -1.");
            }

            if (TriangleSolidIndices != null)
            {
                if (TriangleSolidIndices.Length != TriangleIndices.Length / 3)
                    throw new ProtocolException("InvalidPreviewMesh", "Preview triangle solid owner count must match triangle count.");
                for (int t = 0; t < TriangleSolidIndices.Length; t++)
                    if (TriangleSolidIndices[t] < -1)
                        throw new ProtocolException("InvalidPreviewMesh", "Preview triangle solid owner index cannot be less than -1.");
            }

            if (BoundsMin == null || BoundsMax == null)
                throw new ProtocolException("InvalidPreviewBounds", "Preview bounding box is required.");
            BoundsMin.ValidateFinite("BoundsMin");
            BoundsMax.ValidateFinite("BoundsMax");
            if (BoundsMin.X > BoundsMax.X || BoundsMin.Y > BoundsMax.Y || BoundsMin.Z > BoundsMax.Z)
                throw new ProtocolException("InvalidPreviewBounds", "Preview minimum bounds exceed maximum bounds.");
            if (!PreviewVec3.IsFinite(BoundsMax.X - BoundsMin.X) ||
                !PreviewVec3.IsFinite(BoundsMax.Y - BoundsMin.Y) ||
                !PreviewVec3.IsFinite(BoundsMax.Z - BoundsMin.Z))
                throw new ProtocolException("InvalidPreviewBounds", "Preview bounding box span overflows finite range.");

            if (Markers != null)
                for (int i = 0; i < Markers.Length; i++)
                {
                    if (Markers[i] == null) throw new ProtocolException("InvalidPreviewMarker", "Null preview marker.");
                    Markers[i].Validate();
                }

            if (InitialTriad != null)
                InitialTriad.Validate();

            if (Centerline != null)
                for (int i = 0; i < Centerline.Length; i++)
                {
                    if (Centerline[i] == null) throw new ProtocolException("InvalidPreviewOverlay", "Null centerline segment.");
                    Centerline[i].Validate();
                }
        }

        private static bool IsHex(string value)
        {
            for (int i = 0; i < value.Length; i++)
                if (!Uri.IsHexDigit(value[i])) return false;
            return true;
        }
    }
}
