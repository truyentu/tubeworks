using System;
using System.Collections.Generic;
using Macad.Occt;
using Tube.Domain;

namespace Tube.Cad
{
    internal sealed class RepairBudgetReport
    {
        public string Scope => "Conditional single-face budget arithmetic; supplied stage/domain evidence is not an actual job certificate";
        public string AcceptedReference {get;}
        public string CandidateReference {get;}
        public string Reason {get;}
        public ValidationMetric AcceptedRepairPreExport {get;}
        public ValidationMetric AcceptedRepairAP203 {get;}
        public ValidationMetric OriginalNativeAP203 {get;}
        public double? ConditionalPreExportUpperMm => AcceptedRepairPreExport.UpperBoundMm;
        public double? ConditionalAp203UpperMm => AcceptedRepairAP203.UpperBoundMm;
        public double? OriginalNativeAdoptionUpperMm=>null;
        public double? ActualWholeJobUpperMm=>null;
        public bool GeometryCertified=>false;

        internal RepairBudgetReport(string acceptedReference, string candidateReference, string reason,
            ValidationMetric preExport, ValidationMetric ap203)
        {
            AcceptedReference=acceptedReference; CandidateReference=candidateReference; Reason=reason;
            AcceptedRepairPreExport=preExport; AcceptedRepairAP203=ap203;
            OriginalNativeAP203=Missing("OriginalNativeAP203", "Raw-native material adoption and actual job coverage remain unproved.");
        }
        internal static ValidationMetric Missing(string scope, string reason)
            => new ValidationMetric("ErrorBudget", scope, 0, null, "Scoped conditional repair budget; no actual job certification", reason);
    }
    internal static class RepairBudgetLedger
    {
        internal static RepairBudgetReport Compose(PlanarRepairResult repair,TopoDS_Face source,string sourceSha256,
            ErrorBudgetStage rawTransfer=null,ErrorBudgetStage carrier=null,ErrorBudgetStage assembly=null,ErrorBudgetStage stepTransfer=null)
        {
            RepairBudgetReport Unavailable(string reason) => new RepairBudgetReport(null,null,reason,
                RepairBudgetReport.Missing("AcceptedRepairPreExport",reason),RepairBudgetReport.Missing("AcceptedRepairAP203",reason));
            if(repair==null || source==null || source.IsNull() || !repair.Matches(source,sourceSha256))
                return Unavailable("Missing, disposed, foreign or mutated native repair proof.");
            var r=repair.Report;
            if(!r.AcceptedRepairUpperMm.HasValue || !double.IsFinite(r.AcceptedRepairUpperMm.Value)
                || r.AcceptedRepairUpperMm<0 || !r.SourceUnchanged || r.CandidateClosedMaterialIdentityUpperMm!=0)
                return Unavailable("Incomplete local material/representation repair proof.");
            // Numeric caller stages are deliberately conditional. Matches binds only
            // the actual local repair; it does not prove STEP/domain/carrier evidence.
            string input="STEP:"+sourceSha256;
            ErrorBudgetStage Missing(string id,string a,string b) => new ErrorBudgetStage(id,a,b,null,null,"Actual stage evidence has not been supplied.");
            var raw=rawTransfer??Missing("raw-step-transfer",input,r.AcceptedReference);
            var recognition=carrier??Missing("source-carrier-datum",r.CandidateReference,"unavailable:ideal");
            var join=assembly??Missing("unbend-assembly-material",recognition.TargetReference,"unavailable:final");
            var step=stepTransfer??Missing("p12-step-transfer",join.TargetReference,"unavailable:AP203");
            if(raw.Id!="raw-step-transfer" || raw.SourceReference!=input || raw.TargetReference!=r.AcceptedReference
                || recognition.Id!="source-carrier-datum" || recognition.SourceReference!=r.CandidateReference
                || join.Id!="unbend-assembly-material" || join.SourceReference!=recognition.TargetReference
                || step.Id!="p12-step-transfer" || step.SourceReference!=join.TargetReference)
                return Unavailable("Stage roles or source/target identities do not match this repair path.");
            var stages=new List<ErrorBudgetStage>{raw,
                new ErrorBudgetStage("normalization-material",r.AcceptedReference,r.CandidateReference,r.AcceptedRepairUpperMm,1,
                    "Actual independent native planar construction, complete material/void and curve/vertex readback; source and candidate fingerprints rechecked."),
                recognition,join};
            var preExport=ErrorBudgetComposer.Compose(new ErrorBudgetPath("AcceptedRepairPreExport",input,join.TargetReference,stages));
            stages.Add(step);
            var ap203=ErrorBudgetComposer.Compose(new ErrorBudgetPath("AcceptedRepairAP203",input,step.TargetReference,stages));
            return new RepairBudgetReport(r.AcceptedReference,r.CandidateReference,null,preExport,ap203);
        }
    }
}
