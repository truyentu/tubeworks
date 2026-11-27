using System;

namespace Tube.Cad
{
    /// <summary>
    /// Extended repair report supporting planar, cylindrical, torus, and B-spline surfaces.
    /// Base type for all nonlinear repair results.
    /// </summary>
    public sealed class NativeRepairReport
    {
        public string Contract { get; internal set; }
        public string ReferenceScope { get; internal set; }
        public bool Complete { get; internal set; }
        public string Reason { get; internal set; }

        // Surface type classification
        public string SurfaceKind { get; internal set; } // "Plane", "Cylinder", "Torus", "BSpline"
        public bool UPeriodic { get; internal set; }
        public bool VPeriodic { get; internal set; }

        // Source/candidate identities
        public string SourceSha256 { get; internal set; }
        public string SourceFingerprint { get; internal set; }
        public string CandidateFingerprint { get; internal set; }
        public string SourceExactFingerprint { get; internal set; }
        public string CandidateExactFingerprint { get; internal set; }
        public double[][] SourceNativeVertices { get; internal set; }
        public double[][] CandidateNativeVertices { get; internal set; }
        public string SourceBindingBase64 { get; internal set; }
        public string CandidateBindingBase64 { get; internal set; }
        public string AcceptedReference { get; internal set; }
        public string CandidateReference { get; internal set; }

        // Topology
        public int Loops { get; internal set; }
        public int EdgeOccurrences { get; internal set; }
        public int GeneratedSourceOccurrences { get; internal set; }
        public bool SourceUnchanged { get; internal set; }

        // Surface-specific parameters
        public double? CylinderRadius { get; internal set; }
        public double? TorusMajorRadius { get; internal set; }
        public double? TorusMinorRadius { get; internal set; }
        public int? BSplineDegreeU { get; internal set; }
        public int? BSplineDegreeV { get; internal set; }
        public int? BSplineControlPointsU { get; internal set; }
        public int? BSplineControlPointsV { get; internal set; }

        // Seam information
        public bool USeamVerified { get; internal set; }
        public bool VSeamVerified { get; internal set; }
        public string USeamChartTransition { get; internal set; }
        public string VSeamChartTransition { get; internal set; }

        // Bounds (all in mm)
        public double? MaterialUpperMm { get; internal set; }
        public double? CurveUpperMm { get; internal set; }
        public double? VertexUpperMm { get; internal set; }
        public double? SourceProjectionLiftUpperMm { get; internal set; }
        public double? CandidateProjectionLiftUpperMm { get; internal set; }
        public double? CandidateClosedMaterialIdentityUpperMm { get; internal set; }
        public double? SupportLipschitzUpper { get; internal set; }
        public double? ControlNetPerturbationUpperMm { get; internal set; }

        // Evidence reports (nonlinear)
        public MaterialRepairBoundReport MaterialEvidence { get; internal set; }
        public CylindricalRepairBoundReport CylindricalEvidence { get; internal set; }
        public TorusRepairBoundReport TorusEvidence { get; internal set; }
        public SplineRepairBoundReport SplineEvidence { get; internal set; }

        // Final result
        public double? AcceptedRepairUpperMm { get; internal set; }
        public double? OriginalNativeAdoptionUpperMm => null;
        public bool GeometryCertified => false;

        // P12: 5-Stage Error Budget (public API for GUI)
        public double Stage1_UnbendGeometryMm { get; set; }
        public double Stage2_NativeAdoptionMm { get; set; }
        public double Stage3_TrimTransportMm { get; set; }
        public double Stage4_DiscretizationMm { get; set; }
        public double Stage5_StepExportMm { get; set; }
        public double WholeJobBoundMm => Stage1_UnbendGeometryMm + Stage2_NativeAdoptionMm + Stage3_TrimTransportMm + Stage4_DiscretizationMm + Stage5_StepExportMm;

        /// <summary>
        /// Create a NativeExact adoption report (zero-cost acceptance for exact closure).
        /// </summary>
        internal static NativeRepairReport CreateNativeExact(string surfaceKind, double costMm, string description)
        {
            return new NativeRepairReport
            {
                Contract = "NativeExact-1",
                ReferenceScope = "Direct acceptance of geometry with verified exact closure; no repair construction",
                Complete = true,
                Reason = description,
                SurfaceKind = surfaceKind,
                UPeriodic = false,
                VPeriodic = false,
                SourceSha256 = null,
                SourceFingerprint = null,
                CandidateFingerprint = null,
                AcceptedRepairUpperMm = costMm,
                MaterialUpperMm = costMm
            };
        }

        /// <summary>
        /// Convert planar report to generic NativeRepairReport for backward compatibility.
        /// </summary>
        internal static NativeRepairReport FromPlanar(PlanarRepairReport planar)
        {
            return new NativeRepairReport
            {
                Contract = planar.Contract,
                ReferenceScope = planar.ReferenceScope,
                Complete = planar.Complete,
                Reason = planar.Reason,
                SurfaceKind = "Plane",
                UPeriodic = false,
                VPeriodic = false,
                SourceSha256 = planar.SourceSha256,
                SourceFingerprint = planar.SourceFingerprint,
                CandidateFingerprint = planar.CandidateFingerprint,
                SourceExactFingerprint = planar.SourceExactFingerprint,
                CandidateExactFingerprint = planar.CandidateExactFingerprint,
                SourceNativeVertices = planar.SourceNativeVertices,
                CandidateNativeVertices = planar.CandidateNativeVertices,
                SourceBindingBase64 = planar.SourceBindingBase64,
                CandidateBindingBase64 = planar.CandidateBindingBase64,
                AcceptedReference = planar.AcceptedReference,
                CandidateReference = planar.CandidateReference,
                Loops = planar.Loops,
                EdgeOccurrences = planar.EdgeOccurrences,
                GeneratedSourceOccurrences = planar.GeneratedSourceOccurrences,
                SourceUnchanged = planar.SourceUnchanged,
                MaterialUpperMm = planar.MaterialUpperMm,
                CurveUpperMm = planar.CurveUpperMm,
                VertexUpperMm = planar.VertexUpperMm,
                SourceProjectionLiftUpperMm = planar.SourceProjectionLiftUpperMm,
                CandidateProjectionLiftUpperMm = planar.CandidateProjectionLiftUpperMm,
                CandidateClosedMaterialIdentityUpperMm = planar.CandidateClosedMaterialIdentityUpperMm,
                SupportLipschitzUpper = planar.SupportLipschitzUpper,
                MaterialEvidence = planar.MaterialEvidence,
                AcceptedRepairUpperMm = planar.AcceptedRepairUpperMm
            };
        }
    }
}
