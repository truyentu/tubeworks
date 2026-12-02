using System;
using System.IO;
using System.Runtime.Serialization;

namespace Tube.Contracts
{
    [DataContract]
    public sealed class JobRequest
    {
        [DataMember] public string InputPath { get; set; }
        [DataMember] public string InputSha256 { get; set; }
        [DataMember] public string OutputDirectory { get; set; }
        [DataMember] public string Profile { get; set; } = "AP203Classic";
        [DataMember] public double GeometryAcceptanceMm { get; set; } = 0.05;
        [DataMember] public string StartEndId { get; set; } = "A";
        [DataMember] public double AngularOffsetDegrees { get; set; }
        [DataMember] public string ReferenceMode { get; set; } = "CutEnvelope";
        [DataMember] public string ProcessingMode { get; set; }
        [DataMember] public bool AuditClosedReferences { get; set; }
        [DataMember] public bool SkipSourcePreview { get; set; }
        [DataMember] public int? AssemblySolidIndex { get; set; }
        [DataMember] public int[] BatchSolidIndices { get; set; }
        [DataMember] public bool ForceTubeOverride { get; set; }
        [DataMember] public int[] ForceOverrideSolidIndices { get; set; }
        [DataMember] public AssumedWallOverrideDto[] AssumedWallOverrides { get; set; }
        [DataMember] public double? SinglePartAssumedWallMm { get; set; }
        public void Validate()
        {
            if (!string.IsNullOrEmpty(ProcessingMode) &&
                ProcessingMode != "Inspect" &&
                ProcessingMode != "AssembleDiagnostic" &&
                ProcessingMode != "PreviewDatum" &&
                ProcessingMode != "UnbendExport" &&
                ProcessingMode != "InspectAssembly" &&
                ProcessingMode != "BatchUnbendAssembly")
                throw new ProtocolException("UnsupportedProcessingMode", "Expected Inspect, AssembleDiagnostic, PreviewDatum, UnbendExport, InspectAssembly or BatchUnbendAssembly processing mode.");
            if (AssemblySolidIndex.HasValue && AssemblySolidIndex.Value < 0)
                throw new ProtocolException("InvalidAssemblySolidIndex", "AssemblySolidIndex cannot be negative.");
            if (BatchSolidIndices != null)
            {
                for (int i = 0; i < BatchSolidIndices.Length; i++)
                    if (BatchSolidIndices[i] < 0)
                        throw new ProtocolException("InvalidAssemblySolidIndex", "BatchSolidIndices cannot contain negative indices.");
            }
            if (ForceOverrideSolidIndices != null)
            {
                for (int i = 0; i < ForceOverrideSolidIndices.Length; i++)
                    if (ForceOverrideSolidIndices[i] < 0)
                        throw new ProtocolException("InvalidAssemblySolidIndex", "ForceOverrideSolidIndices cannot contain negative indices.");
            }
            if (AssumedWallOverrides != null)
            {
                for (int i = 0; i < AssumedWallOverrides.Length; i++)
                {
                    var ov = AssumedWallOverrides[i];
                    if (ov == null || ov.SolidIndex < 0)
                        throw new ProtocolException("InvalidAssemblySolidIndex", "AssumedWallOverrides cannot contain null or negative indices.");
                    if (!Finite(ov.WallThicknessMm) || ov.WallThicknessMm < 0.0)
                        throw new ProtocolException("InvalidNumericRequest", "AssumedWallOverrides WallThicknessMm must be finite and non-negative.");
                }
            }
            if (SinglePartAssumedWallMm.HasValue && (!Finite(SinglePartAssumedWallMm.Value) || SinglePartAssumedWallMm.Value < 0.0))
                throw new ProtocolException("InvalidNumericRequest", "SinglePartAssumedWallMm must be finite and non-negative.");
            if (string.IsNullOrWhiteSpace(InputPath) || !Path.IsPathRooted(InputPath) || string.IsNullOrWhiteSpace(OutputDirectory) || !Path.IsPathRooted(OutputDirectory)) throw new ProtocolException("InvalidPath", "Input and output paths must be absolute.");
            if (InputSha256 == null || InputSha256.Length != 64 || !IsHex(InputSha256)) throw new ProtocolException("InvalidInputHash", "InputSha256 must contain64 hexadecimal characters.");
            if (Profile != "AP203Classic" || ReferenceMode != "CutEnvelope" || (StartEndId != "A" && StartEndId != "B")) throw new ProtocolException("UnsupportedJobProfile", "Unsupported profile/datum convention.");
            if (!Finite(AngularOffsetDegrees) || !Finite(GeometryAcceptanceMm) || Math.Abs(GeometryAcceptanceMm - 0.05) > 1e-12) throw new ProtocolException("InvalidNumericRequest", "Expected finite offset and0.05mm acceptance.");
        }
        private static bool Finite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);
        private static bool IsHex(string value) { foreach (var c in value) if (!Uri.IsHexDigit(c)) return false; return true; }
    }
    public enum JobState { Queued, Importing, Recognizing, AwaitingDatum, Processing, Validating, Exporting, RoundTripValidating, Verified, Unsupported, Failed, Unverified, Cancelled }
    public static class JobStates
    {
        public static bool IsTerminal(JobState state) => state == JobState.Verified || state == JobState.Unsupported || state == JobState.Failed || state == JobState.Unverified || state == JobState.Cancelled;
    }
    [DataContract]
    public sealed class JobStatus
    {
        [DataMember] public string JobId { get; set; }
        [DataMember] public string InputSha256 { get; set; }
        [DataMember] public JobState State { get; set; }
        [DataMember] public int? BatchCompletedCount { get; set; }
        [DataMember] public int? BatchTotalCount { get; set; }
        [DataMember] public string CurrentBatchItemName { get; set; }
        [DataMember] public JobError Error { get; set; }
    }
    [DataContract]
    public sealed class SolidInspection
    {
        [DataMember] public int SolidCount { get; set; }
        [DataMember] public int FaceCount { get; set; }
        [DataMember] public bool DefaultValid { get; set; }
        [DataMember] public bool ExactValid { get; set; }
        [DataMember] public double VolumeMm3 { get; set; }
        [DataMember] public double MinToleranceMm { get; set; }
        [DataMember] public double MaxToleranceMm { get; set; }
        [DataMember] public double NativeLinearResolutionMm { get; set; }
    }
    [DataContract]
    public sealed class DatumSummaryDto
    {
        [DataMember] public string StartEndId { get; set; }
        [DataMember] public double AngularOffsetDegrees { get; set; }
        [DataMember] public double InitialBendRollDegrees { get; set; }
        [DataMember] public bool HasLaserCutFeatures { get; set; }
        [DataMember] public double OuterDiameterMm { get; set; }
        [DataMember] public double InnerDiameterMm { get; set; }
        [DataMember] public double DevelopedLengthMm { get; set; }
        [DataMember] public double EndAX { get; set; }
        [DataMember] public double EndAY { get; set; }
        [DataMember] public double EndAZ { get; set; }
        [DataMember] public double EndBX { get; set; }
        [DataMember] public double EndBY { get; set; }
        [DataMember] public double EndBZ { get; set; }
    }
    [DataContract]
    public sealed class CarrierSegmentSummary
    {
        [DataMember] public int PositionIndex { get; set; }
        [DataMember] public int SourceSegmentIndex { get; set; }
        [DataMember] public string Kind { get; set; }
        [DataMember] public double LengthMm { get; set; }
        [DataMember] public double StartStationMm { get; set; }
        [DataMember] public double EndStationMm { get; set; }
        [DataMember] public double? RadiusMm { get; set; }
        [DataMember] public double? AngleDegrees { get; set; }
    }
    [DataContract]
    public sealed class ErrorBudgetStageDto
    {
        [DataMember] public string StageId { get; set; }
        [DataMember] public double? UpperBoundMm { get; set; }
        [DataMember] public string Status { get; set; }
        [DataMember] public string Note { get; set; }
    }
    [DataContract]
    public sealed class YbcRowDto
    {
        [DataMember] public int StepNumber { get; set; }
        [DataMember] public string StepLabel { get; set; }
        [DataMember] public bool IsTerminalStraight { get; set; }
        [DataMember] public double Y { get; set; }
        [DataMember] public double B { get; set; }
        [DataMember] public double C { get; set; }
        [DataMember] public double Larc { get; set; }
        [DataMember] public double ClrMm { get; set; }
        [DataMember] public double StartStationMm { get; set; }
        [DataMember] public double EndStationMm { get; set; }
        [DataMember] public int LineSegmentPositionIndex { get; set; } = -1;
        [DataMember] public int ArcSegmentPositionIndex { get; set; } = -1;
        [DataMember] public string Notes { get; set; }
    }
    [DataContract]
    public sealed class JobResult
    {
        [DataMember] public string JobId { get; set; }
        [DataMember] public string InputSha256 { get; set; }
        [DataMember] public JobState State { get; set; }
        [DataMember] public bool InspectionCompleted { get; set; }
        [DataMember] public string Schema { get; set; }
        [DataMember] public string Units { get; set; } = "mm";
        [DataMember] public double SourceLengthUnitToMm { get; set; }
        [DataMember] public SolidInspection Inspection { get; set; }
        [DataMember] public string[] Limitations { get; set; }
        [DataMember] public string OutputStepPath { get; set; }
        [DataMember] public string OutputStepSha256 { get; set; }
        [DataMember] public bool StepExportCompleted { get; set; }
        [DataMember] public string CertificationStatus { get; set; }
        [DataMember] public double? ComposedErrorUpperBoundMm { get; set; }
        [DataMember] public int AdoptedFaceCount { get; set; }
        [DataMember] public int TotalEvaluatedFaceCount { get; set; }
        [DataMember] public DatumSummaryDto Datum { get; set; }
        [DataMember] public CarrierSegmentSummary[] CarrierSegments { get; set; }
        [DataMember] public YbcRowDto[] YbcRows { get; set; }
        [DataMember] public ErrorBudgetStageDto[] ErrorBudgetStages { get; set; }
        [DataMember] public string SourcePreviewPath { get; set; }
        [DataMember] public string SourcePreviewSha256 { get; set; }
        [DataMember] public string StraightPreviewPath { get; set; }
        [DataMember] public string StraightPreviewSha256 { get; set; }
        [DataMember] public string ReportPath { get; set; }
        [DataMember] public bool AssemblyCompleted { get; set; }
        [DataMember] public string DiagnosticBrepPath { get; set; }
        [DataMember] public string DiagnosticBrepSha256 { get; set; }
        [DataMember] public string AssemblyReportPath { get; set; }
        [DataMember] public string AssemblyReportSha256 { get; set; }
        [DataMember] public string ArtifactManifestPath { get; set; }
        [DataMember] public int? AssemblySolidIndex { get; set; }
        [DataMember] public AssemblyManifestDto AssemblyManifest { get; set; }
        [DataMember] public string AssemblyContextPreviewPath { get; set; }
        [DataMember] public string AssemblyContextPreviewSha256 { get; set; }
        [DataMember] public BatchUnbendItemResultDto[] BatchResults { get; set; }
        [DataMember] public string BatchSummaryCsvPath { get; set; }
        [DataMember] public JobError Error { get; set; }
    }
}
