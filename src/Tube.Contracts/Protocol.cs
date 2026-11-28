using System;
using System.Runtime.Serialization;

namespace Tube.Contracts
{
    public sealed class ProtocolException : Exception
    {
        public string Code { get; }
        public ProtocolException(string code, string message, Exception inner = null) : base(message, inner) { Code = code; }
    }
    [DataContract]
    public sealed class ProtocolEnvelope
    {
        [DataMember] public int Major { get; set; } = 1;
        [DataMember] public int Minor { get; set; }
        [DataMember] public string RequestId { get; set; }
        [DataMember] public string Operation { get; set; }
        [DataMember] public string JobId { get; set; }
        [DataMember] public string PayloadJson { get; set; }
        [DataMember] public JobError Error { get; set; }
        public void Validate()
        {
            if (Major != 1 || Minor < 0) throw new ProtocolException("ProtocolVersionMismatch", "Expected protocol major1 and nonnegative minor.");
            if (!Guid.TryParse(RequestId, out _)) throw new ProtocolException("InvalidRequestId", "RequestId must be a UUID.");
            if (Operation != "GetCapabilities" && Operation != "SubmitJob" && Operation != "GetStatus" && Operation != "CancelJob" && Operation != "GetResult") throw new ProtocolException("UnsupportedOperation", "Unknown protocol operation.");
            if (Operation != "GetCapabilities" && !Guid.TryParse(JobId, out _)) throw new ProtocolException("InvalidJobId", "JobId must be a UUID.");
        }
        public void ValidateReplyTo(ProtocolEnvelope request)
        {
            if (RequestId != request.RequestId || JobId != request.JobId || Operation != request.Operation) throw new ProtocolException("CorrelationMismatch", "Reply does not match the outstanding request/job/operation.");
        }
    }
    [DataContract]
    public sealed class JobError
    {
        [DataMember] public string Code { get; set; }
        [DataMember] public string Message { get; set; }
        [DataMember] public string JobId { get; set; }
        [DataMember] public string RequestId { get; set; }
        [DataMember] public bool Retryable { get; set; }
    }
    [DataContract]
    public sealed class WorkerCapabilities
    {
        [DataMember] public int ProtocolMajor { get; set; } = 1;
        [DataMember] public int ProtocolMinor { get; set; }
        [DataMember] public string Mode { get; set; } = "ImportInspectSmoke";
        [DataMember] public string Runtime { get; set; }
        [DataMember] public string Bridge { get; set; }
        [DataMember] public string Kernel { get; set; }
        [DataMember] public bool UnbendAvailable { get; set; }
        [DataMember] public bool AccuracyVerified { get; set; }
        [DataMember] public bool AssemblyDiagnosticAvailable { get; set; }
        [DataMember] public bool PreviewDatumAvailable { get; set; }
        [DataMember] public bool UnbendExportAvailable { get; set; }
        [DataMember] public bool InspectAssemblyAvailable { get; set; }
        [DataMember] public bool BatchUnbendAvailable { get; set; }
        [DataMember] public string[] InputSchemas { get; set; } =
        {
            "CONFIG_CONTROL_DESIGN",
            "AP203_CONFIGURATION_CONTROLLED_3D_DESIGN_OF_MECHANICAL_PARTS_AND_ASSEMBLIES_MIM_LF",
            "AUTOMOTIVE_DESIGN",
            "AP242_MANAGED_MODEL_BASED_3D_ENGINEERING_MIM_LF"
        };
    }
}
