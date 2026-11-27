using System;
using System.Collections.Generic;
using System.IO;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.Json;
using Macad.Occt;
using Tube.Cad;
using Tube.Domain;
using Tube.Testing;

namespace Tube.Checks
{
    internal static class NativeAdoptionChecks
    {
        internal const string SourceHash="aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
        internal static TopoDS_Face PlaneGap(double gap)
        {
            using var maker=new BRepBuilderAPI_MakeFace(new Pln(new Pnt(0,0,0),new Dir(0,0,1)),0,8,0,6);
            var face=maker.Face();
            if(gap>0)
            {
                using var surface=BRep_Tool.Surface(face);using var trims=new FaceTrims(face,surface);using var builder=new BRep_Builder();
                var edge=trims.Loops[0].Edges[0];builder.Range(edge.Edge,edge.First+gap,edge.Last-gap);
            }
            return face;
        }
        internal static RepairPolygon Rect(double x0, double y0, double x1, double y1, bool outer = true)
        {
            var points = new[] { ExactUv.From(x0,y0), ExactUv.From(x1,y0), ExactUv.From(x1,y1), ExactUv.From(x0,y1) };
            return new RepairPolygon(outer, outer ? points : points.Reverse().ToArray());
        }
        private static void SaveFace(string name, TopoDS_Face face)
        {
            using var text=new StringWriter(CultureInfo.InvariantCulture);
            BRepTools.Write(face,text);
            File.WriteAllText(Path.Combine(Program.Artifacts,name),text.ToString(),new UTF8Encoding(false));
        }
        internal static void Add(IDictionary<string, Action> cases)
        {
            cases.Add("Validation.NativeRepairPolygonBounds", () =>
            {
                var source = new[] { Rect(0,0,8,6), Rect(2,2,4,4,false) };
                var target = new[] { Rect(0,0,8 + 1.0/1024,6), Rect(2,2,4,4,false) };
                var bound = MaterialRepairBounds.Compare(source, target, new ReferenceWork());
                File.WriteAllText(Path.Combine(Program.Artifacts,"native-repair-polygon.json"), JsonSerializer.Serialize(bound));
                Check.True(bound.Complete && bound.UvUpper >= 1.0/1024 && bound.UvUpper < 0.005,
                    "Full polygon material with a retained hole needs a finite analytic repair enclosure; " + bound.Reason);
                Check.True(bound.Witnesses.Count > 0 && bound.Witnesses.All(w => w.SourceWinding != 0 && w.OutputWinding != 0),
                    "Every difference cell needs independent full material witnesses");
                Check.True(bound.SourceHoleWitnesses == 1 && bound.OutputHoleWitnesses == 1, "Every hole has an explicit void witness");
            });
            cases.Add("Validation.NativeRepairPolygonGuards", () =>
            {
                var source = new[] { Rect(0,0,8,6), Rect(2,2,4,4,false) };
                void Reject(RepairPolygon[] candidate, string message) => Check.True(!MaterialRepairBounds.Compare(source,candidate,new ReferenceWork()).Complete,message);
                Reject(new[] { Rect(0,0,8,6) }, "A lost hole cannot acquire a material cost");
                Reject(new[] { Rect(0,0,8,6), new RepairPolygon(false,Rect(2,2,4,4).Points) }, "Wrong hole orientation rejects");
                Reject(new[] { Rect(0,0,8,6), Rect(0,2,4,4,false) }, "A hole touching its outer boundary rejects");
                Reject(new[] { Rect(0,0,8,6), Rect(2,2,9,4,false) }, "Crossing loops reject");
                Reject(new[] { Rect(0,0,8,6), Rect(0,0,8,6,false) }, "Cancelling annulus rejects");
                var farHole=MaterialRepairBounds.Compare(source,new[]{Rect(0,0,8,6),Rect(5,2,7,4,false)},new ReferenceWork());
                Check.True(farHole.Complete && farHole.HoleCorrespondenceUvUpper>=3,"Full void correspondence must expose a moved hole even when nearby material hides it");
                var crossed = new RepairPolygon(true,new[] {ExactUv.From(0,0),ExactUv.From(8,6),ExactUv.From(0,6),ExactUv.From(8,0)});
                Check.True(!MaterialRepairBounds.Compare(new[] {crossed},new[] {crossed},new ReferenceWork()).Complete,"A crossing outer loop is not a native adoption proof");
                Check.True(!MaterialRepairBounds.Compare(source,source,new ReferenceWork(1)).Complete,"Resource exhaustion never returns a cost");
            });
            cases.Add("Validation.NativeRepairPlanarConstruction",()=>ScopeChecks.Run(()=>
            {
                using var source=PlaneGap(1.0/1024);string before=PartitionTopology.Fingerprint(source);
                using var repaired=NativeMaterialAdoption.RepairPlanar(source,SourceHash);
                SaveFace("native-repair-source.brep",source);
                if(repaired.Shape!=null)SaveFace("native-repair-candidate.brep",repaired.Shape);
                File.WriteAllText(Path.Combine(Program.Artifacts,"native-repair-planar.json"),JsonSerializer.Serialize(repaired.Report));
                Check.True(repaired.Report.Complete && repaired.Shape!=null,"A bounded native planar repair must be constructed; "+repaired.Report.Reason);
                Check.True(repaired.Report.AcceptedRepairUpperMm>0 && repaired.Report.AcceptedRepairUpperMm<0.005,"Actual material/curve/vertex repair cost is bounded, never guessed from tolerance");
                Check.True(repaired.Report.OriginalNativeAdoptionUpperMm==null && !repaired.Report.GeometryCertified,"Unknown original-native semantics stay separate");
                using var valid=new BRepCheck_Analyzer(repaired.Shape,true,false,true);Check.True(valid.IsValid(),"Actual candidate native consistency is independently required");
                Check.Equal(before,PartitionTopology.Fingerprint(source),"Source face is not modified");
                Check.True(!source.IsSame(repaired.Shape),"Repair owns an independent native face");
            }));
            cases.Add("Validation.NativeRepairIndependentSupport",()=>ScopeChecks.Run(()=>
            {
                using var source=PlaneGap(0);string before=PartitionTopology.Fingerprint(source);
                using var repaired=NativeMaterialAdoption.RepairPlanar(source,SourceHash);
                Check.True(repaired.Report.Complete,"Independence fixture requires actual successful construction");
                using var candidateSurface=BRep_Tool.Surface(repaired.Shape);
                candidateSurface.Translate(new Vec(0,0,0.001));
                Check.Equal(before,PartitionTopology.Fingerprint(source),"Mutating the private candidate support must never mutate source geometry");
                Check.True(!repaired.Matches(source,SourceHash),"Changed candidate support invalidates its proof");
            }));
            cases.Add("Validation.NativeRepairExactBinding",()=>ScopeChecks.Run(()=>
            {
                using var source=PlaneGap(0);using var repaired=NativeMaterialAdoption.RepairPlanar(source,SourceHash);
                Check.True(repaired.Report.Complete,"Exact-binding fixture requires a constructed face");
                string before=PartitionTopology.Fingerprint(repaired.Shape);
                using var explorer=new TopExp_Explorer(repaired.Shape,TopAbs_ShapeEnum.VERTEX,TopAbs_ShapeEnum.SHAPE);
                using var item=explorer.Current();using var vertex=item.ToVertex();var p=BRep_Tool.Pnt(vertex);using var builder=new BRep_Builder();
                builder.UpdateVertex(vertex,new Pnt(p.X,Math.BitIncrement(p.Y),p.Z),BRep_Tool.Tolerance(vertex));
                Check.Equal(before,PartitionTopology.Fingerprint(repaired.Shape),"Legacy text dump intentionally demonstrates loss of one-ULP vertex precision");
                Check.True(!repaired.Matches(source,SourceHash),"A one-ULP native mutation must invalidate local repair binding even when text SHA is unchanged");
            }));
            cases.Add("Validation.NativeRepairNativeHoles",()=>ScopeChecks.Run(()=>
            {
                using var source=PlaneGap(0);using var holeMaker=new BRepBuilderAPI_MakePolygon();
                foreach(var p in new[]{new Pnt(2,2,0),new Pnt(2,4,0),new Pnt(4,4,0),new Pnt(4,2,0)})holeMaker.Add(p);
                holeMaker.Close();using var hole=holeMaker.Wire();using var builder=new BRep_Builder();builder.Add(source,hole);
                using var repaired=NativeMaterialAdoption.RepairPlanar(source,SourceHash);
                Check.True(repaired.Report.Complete && repaired.Report.Loops==2,"Actual native repair retains the independent hole; "+repaired.Report.Reason);
                SaveFace("native-repair-holes-source.brep",source);SaveFace("native-repair-holes-candidate.brep",repaired.Shape);
                File.WriteAllText(Path.Combine(Program.Artifacts,"native-repair-holes.json"),JsonSerializer.Serialize(repaired.Report));
                Check.Equal(1,repaired.Report.MaterialEvidence.SourceHoleWitnesses,"Source void is explicitly witnessed");
                Check.Equal(1,repaired.Report.MaterialEvidence.OutputHoleWitnesses,"Candidate void is explicitly witnessed");
                Check.Equal(1,repaired.Report.MaterialEvidence.SourceVoidWitnesses.Length,"The report retains the exact source void point, including an identity repair");
                Check.Equal(1,repaired.Report.MaterialEvidence.OutputVoidWitnesses.Length,"The report retains the exact candidate void point");
            }));
            cases.Add("Validation.NativeRepairGuards",()=>ScopeChecks.Run(()=>
            {
                using var large=PlaneGap(0.06);using var largeResult=NativeMaterialAdoption.RepairPlanar(large,SourceHash);
                Check.True(!largeResult.Report.Complete && largeResult.Shape==null && largeResult.Report.AcceptedRepairUpperMm==null,"An excessive repair cannot retain a private candidate or accepted cost");
                using var moved=PlaneGap(0);using var s=BRep_Tool.Surface(moved);using var trims=new FaceTrims(moved,s);
                using var vertex=TopExp.FirstVertex(trims.Loops[0].Edges[0].Edge,true);var p=BRep_Tool.Pnt(vertex);using var builder=new BRep_Builder();
                builder.UpdateVertex(vertex,new Pnt(p.X,p.Y,p.Z+0.06),0.061);
                using var movedResult=NativeMaterialAdoption.RepairPlanar(moved,SourceHash);
                Check.True(!movedResult.Report.Complete && movedResult.Report.VertexUpperMm>=0.06,"Unchanged pcurves do not hide a displaced native vertex");
                using var cylinder=CylindricalTrimChecks.Patch(false);using var unsupported=NativeMaterialAdoption.RepairPlanar(cylinder,SourceHash);
                Check.True(!unsupported.Report.Complete && unsupported.Report.AcceptedRepairUpperMm==null,"Periodic cylinder needs its own construction proof");
                using var shiftedCurve=PlaneGap(0);using var curveSupport=BRep_Tool.Surface(shiftedCurve);using var curveTrims=new FaceTrims(shiftedCurve,curveSupport);
                double f=0,l=0;using var curve=BRep_Tool.Curve(curveTrims.Loops[0].Edges[0].Edge,ref f,ref l);curve.Translate(new Vec(0,0,0.06));
                using var curveResult=NativeMaterialAdoption.RepairPlanar(shiftedCurve,SourceHash);
                Check.True(!curveResult.Report.Complete && curveResult.Shape==null && curveResult.Report.CurveUpperMm>=0.06,"Changed complete 3D curve cannot hide behind unchanged pcurves");
                using var good=PlaneGap(0);using var goodResult=NativeMaterialAdoption.RepairPlanar(good,SourceHash);
                Check.True(goodResult.Matches(good,SourceHash),"Actual proof is bound to its source and candidate");
                Check.True(!goodResult.Matches(good,new string('b',64)),"Foreign source-file identity cannot reuse a face proof");
                using var edgeExplorer=new TopExp_Explorer(goodResult.Shape,TopAbs_ShapeEnum.VERTEX,TopAbs_ShapeEnum.SHAPE);
                using var item=edgeExplorer.Current();using var changed=item.ToVertex();var q=BRep_Tool.Pnt(changed);
                builder.UpdateVertex(changed,new Pnt(q.X,q.Y,q.Z+0.001),0.002);
                Check.True(!goodResult.Matches(good,SourceHash),"Mutated candidate invalidates proof binding");
            }));
            cases.Add("Validation.NativeRepairBudgetScopes",()=>ScopeChecks.Run(()=>
            {
                using var source=PlaneGap(1.0/1024);using var repaired=NativeMaterialAdoption.RepairPlanar(source,SourceHash);
                var r=repaired.Report;
                ErrorBudgetStage Stage(string id,string a,string b,double upper)=>new ErrorBudgetStage(id,a,b,upper,1,"Conditional analytic fixture only; not actual job evidence");
                var first=Stage("raw-step-transfer","STEP:"+SourceHash,r.AcceptedReference,0.001);
                var carrier=Stage("source-carrier-datum",r.CandidateReference,"ideal",0.001);
                var assembly=Stage("unbend-assembly-material","ideal","final",0.001);
                var budget=RepairBudgetLedger.Compose(repaired,source,SourceHash,first,carrier,assembly);
                File.WriteAllText(Path.Combine(Program.Artifacts,"native-repair-budget.json"),JsonSerializer.Serialize(budget));
                Check.True(budget.ConditionalPreExportUpperMm>=0.003 && budget.ConditionalPreExportUpperMm<0.008,"All four explicitly bound conditional stages must compose");
                Check.True(budget.ConditionalAp203UpperMm==null && budget.OriginalNativeAdoptionUpperMm==null && budget.ActualWholeJobUpperMm==null && !budget.GeometryCertified,"Missing P12/original-native/global coverage stays explicit");
                var defaultBudget=RepairBudgetLedger.Compose(repaired,source,SourceHash);
                Check.True(defaultBudget.ConditionalPreExportUpperMm==null,"Actual missing stages never inherit analytic fixture values");
                Check.True(RepairBudgetLedger.Compose(null,source,SourceHash,first,carrier,assembly).ConditionalPreExportUpperMm==null,"A missing native proof cannot acquire a conditional path");
                var wrong=Stage("raw-step-transfer","STEP:"+SourceHash,"foreign",0);
                Check.True(RepairBudgetLedger.Compose(repaired,source,SourceHash,wrong,carrier,assembly).ConditionalPreExportUpperMm==null,"A foreign accepted reference cannot enter this path");
                var p12=Stage("p12-step-transfer","final","AP203:conditional-fixture",0.001);
                var all=RepairBudgetLedger.Compose(repaired,source,SourceHash,first,carrier,assembly,p12);
                Check.True(all.ConditionalAp203UpperMm>=0.004 && all.ConditionalAp203UpperMm<0.009 && all.ActualWholeJobUpperMm==null && !all.GeometryCertified,"Even all five numeric fixture stages remain conditional, never actual STEP evidence");
                Check.True(RepairBudgetLedger.Compose(repaired,source,SourceHash,first,carrier).ConditionalPreExportUpperMm==null,"An omitted assembly stage remains missing");
                var noDomain=new ErrorBudgetStage("source-carrier-datum",r.CandidateReference,"ideal",0,null,"No Lipschitz domain proof");
                Check.True(RepairBudgetLedger.Compose(repaired,source,SourceHash,first,noDomain,assembly).ConditionalPreExportUpperMm==null,"A displacement number cannot replace a missing map/domain upper");
                var excessive=RepairBudgetLedger.Compose(repaired,source,SourceHash,Stage("raw-step-transfer","STEP:"+SourceHash,r.AcceptedReference,0.03),Stage("source-carrier-datum",r.CandidateReference,"ideal",0.03),assembly);
                Check.True(excessive.ConditionalPreExportUpperMm>=0.06,"Sequential costs are never replaced by a maximum");
                repaired.Dispose();Check.True(RepairBudgetLedger.Compose(repaired,source,SourceHash,first,carrier,assembly).ConditionalPreExportUpperMm==null,"Disposed native candidate cannot supply an adoption path");
            }));
            cases.Add("Validation.NativeRepairSupplied",()=>ScopeChecks.Run(()=>
            {
                var survey=new List<object>();
                foreach(string name in new[]{"3dtube_cut.STEP","3dtube_ori.STEP"})foreach(bool processing in new[]{false,true})
                {
                    string path=Path.Combine(Program.Root,"docs",name);string sha=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(path))).ToLowerInvariant();
                    using var input=processing?StepGateway.ImportForProcessing(path):StepGateway.Import(path);string before=PartitionTopology.Fingerprint(input.Shape);
                    var faces=PartitionTopology.Items(input.Shape,TopAbs_ShapeEnum.FACE);var reports=new List<object>();
                    try
                    {
                        for(int i=0;i<faces.Count;i++)
                        {
                            using var face=faces[i].ToFace();using var result=NativeMaterialAdoption.RepairPlanar(face,sha);
                            if(result.Report.Complete)
                            {
                                Check.True(result.Matches(face,sha) && result.Report.AcceptedRepairUpperMm<=0.005 && result.Report.OriginalNativeAdoptionUpperMm==null,"Every finite supplied result has actual bound geometry and identity");
                                string prefix=name+"-"+(processing?"processing":"raw")+"-face"+i;
                                SaveFace(prefix+"-source.brep",face);SaveFace(prefix+"-candidate.brep",result.Shape);
                            }
                            else Check.True(result.Shape==null && result.Report.AcceptedRepairUpperMm==null,"Unavailable supplied construction has no accepted candidate/cost");
                            reports.Add(new{faceIndex=i,report=result.Report});
                        }
                    }
                    finally{PartitionTopology.Dispose(faces);}
                    Check.Equal(before,PartitionTopology.Fingerprint(input.Shape),"Complete supplied survey does not mutate the imported shape");
                    survey.Add(new{name,processing,sha,sourceFingerprint=before,reports});
                }
                File.WriteAllText(Path.Combine(Program.Artifacts,"native-repair-supplied.json"),JsonSerializer.Serialize(survey));
            }));
        }
    }
}
