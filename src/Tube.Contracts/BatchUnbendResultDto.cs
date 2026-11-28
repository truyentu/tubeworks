using System.Runtime.Serialization;

namespace Tube.Contracts
{
    [DataContract]
    public sealed class BatchUnbendItemResultDto
    {
        [DataMember] public int SolidIndex { get; set; }
        [DataMember] public string BomGroupId { get; set; }
        [DataMember] public int Quantity { get; set; }
        [DataMember] public string CleanPartName { get; set; }
        [DataMember] public string Category { get; set; }
        [DataMember] public bool Succeeded { get; set; }
        [DataMember] public double OuterDiameterMm { get; set; }
        [DataMember] public double InnerDiameterMm { get; set; }
        [DataMember] public bool IsSolidCoreOrigin { get; set; }
        [DataMember] public bool HasAssumedWall { get; set; }
        [DataMember] public double? AssumedWallThicknessMm { get; set; }
        [DataMember] public int BendCount { get; set; }
        [DataMember] public double DevelopedLengthMm { get; set; }
        [DataMember] public string OutputStepPath { get; set; }
        [DataMember] public string OutputStepSha256 { get; set; }
        [DataMember] public string CalYbcJsonPath { get; set; }
        [DataMember] public string YbcCsvPath { get; set; }
        [DataMember] public string StraightPreviewPath { get; set; }
        [DataMember] public string StraightPreviewSha256 { get; set; }
        [DataMember] public DatumSummaryDto Datum { get; set; }
        [DataMember] public CarrierSegmentSummary[] CarrierSegments { get; set; }
        [DataMember] public YbcRowDto[] YbcRows { get; set; }
        [DataMember] public ErrorBudgetStageDto[] ErrorBudgetStages { get; set; }
        [DataMember] public string ReportPath { get; set; }
        [DataMember] public string[] Limitations { get; set; }
        [DataMember] public string CertificationStatus { get; set; }
        [DataMember] public double? ComposedErrorUpperBoundMm { get; set; }
        [DataMember] public int AdoptedFaceCount { get; set; }
        [DataMember] public int TotalEvaluatedFaceCount { get; set; }
        [DataMember] public string ErrorMessage { get; set; }
    }
}
