using System.Runtime.Serialization;

namespace Tube.Contracts
{
    [DataContract]
    public sealed class AssumedWallOverrideDto
    {
        [DataMember] public int SolidIndex { get; set; }
        [DataMember] public double WallThicknessMm { get; set; }
    }

    [DataContract]
    public sealed class AssemblySolidItemDto
    {
        [DataMember] public int SolidIndex { get; set; }
        [DataMember] public int ManifoldSolidEntityId { get; set; }
        [DataMember] public string RawStepName { get; set; }
        [DataMember] public string AssemblyPath { get; set; }
        [DataMember] public string CleanPartName { get; set; }
        [DataMember] public string InstanceTag { get; set; }
        [DataMember] public string Category { get; set; }
        public bool IsHollowTube => Category == "BentTube" || Category == "StraightTube";
        public bool IsWarning =>
            Category == "SolidCoreTubeWarning" ||
            Category == "PartialBoreTubeWarning" ||
            Category == "TubeWithAttachedFeatureWarning";
        [DataMember] public bool IsSolidCoreOrigin { get; set; }
        [DataMember] public bool HasAssumedWall { get; set; }
        [DataMember] public double? AssumedWallThicknessMm { get; set; }
        [DataMember] public int FaceCount { get; set; }
        [DataMember] public double? OuterDiameterMm { get; set; }
        [DataMember] public double? InnerDiameterMm { get; set; }
        [DataMember] public double? WallThicknessMm { get; set; }
        [DataMember] public int BendCount { get; set; }
        [DataMember] public double? DevelopedLengthMm { get; set; }
        [DataMember] public double VolumeMm3 { get; set; }
        [DataMember] public string BomGroupId { get; set; }
        [DataMember] public int BomQuantity { get; set; }
        [DataMember] public bool IsBomRepresentative { get; set; }
        [DataMember] public string Note { get; set; }
    }

    [DataContract]
    public sealed class AssemblyBomGroupDto
    {
        [DataMember] public string BomGroupId { get; set; }
        [DataMember] public int RepresentativeSolidIndex { get; set; }
        [DataMember] public string CleanPartName { get; set; }
        [DataMember] public string Category { get; set; }
        [DataMember] public int Quantity { get; set; }
        [DataMember] public double OuterDiameterMm { get; set; }
        [DataMember] public double InnerDiameterMm { get; set; }
        [DataMember] public double WallThicknessMm { get; set; }
        [DataMember] public bool IsSolidCoreOrigin { get; set; }
        [DataMember] public bool HasAssumedWall { get; set; }
        [DataMember] public double? AssumedWallThicknessMm { get; set; }
        [DataMember] public int BendCount { get; set; }
        [DataMember] public double DevelopedLengthMm { get; set; }
        [DataMember] public int[] MemberSolidIndices { get; set; }
        [DataMember] public double MaxCongruenceDeviationMm { get; set; }
    }

    [DataContract]
    public sealed class AssemblyManifestDto
    {
        [DataMember] public string Schema { get; set; }
        [DataMember] public string NormalizedProtocol { get; set; }
        [DataMember] public double SourceLengthUnitToMm { get; set; } = 1.0;
        [DataMember] public bool IsHierarchicalAssembly { get; set; }
        [DataMember] public int TotalSolidCount { get; set; }
        [DataMember] public int BentTubeCount { get; set; }
        [DataMember] public int StraightTubeCount { get; set; }
        [DataMember] public int HollowTubeCount { get; set; }
        [DataMember] public int WarningCount { get; set; }
        [DataMember] public int NonTubeCount { get; set; }
        [DataMember] public int BomGroupCount { get; set; }
        [DataMember] public int? DefaultSelectedSolidIndex { get; set; }
        [DataMember] public AssemblySolidItemDto[] Items { get; set; }
        [DataMember] public AssemblyBomGroupDto[] BomGroups { get; set; }
    }
}
