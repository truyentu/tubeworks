using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Macad.Occt;
using Tube.Cad;
using Tube.Domain;
using Tube.Testing;

namespace Tube.Checks
{
    internal static class ReferenceResidualChecks
    {
        internal static StationedTransform Identity => new StationedTransform(Frame.Initial(Vec3.Zero, Vec3.ZAxis, 0, DatumChecks.Policy), 0);
        internal static void ShiftBottom(TopoDS_Face face, double v)
        {
            using var s = BRep_Tool.Surface(face); using var trims = new FaceTrims(face,s);
            using var line = new Geom2d_Line(new Pnt2d(0,v),new Dir2d(1,0)); using var builder = new BRep_Builder();
            var edge=trims.Loops[0].Edges[0].Edge; builder.UpdateEdge(edge,line,face,BRep_Tool.Tolerance(edge));
        }
        internal static void Add(IDictionary<string,Action> cases)
        {
            cases.Add("Validation.ReferenceResidualArrangement",()=>
            {
                ExactUv P(double u,double v)=>ExactUv.From(u,v);
                ReferenceSegment[] Polygon(params ExactUv[] p)=>Enumerable.Range(0,p.Length).Select(i=>new ReferenceSegment(p[i],p[(i+1)%p.Length])).ToArray();
                ReferenceSegment[] Rect(double a,double b,double c,double d)=>Polygon(P(a,b),P(c,b),P(c,d),P(a,d));
                var anchors=new List<object>();
                void Area(string name,IEnumerable<ReferenceSegment> input,string expected)
                {
                    var work=new ReferenceWork();var reduced=ExactPolygonResidual.Reduce(input,work);var cells=ExactPolygonResidual.Cells(reduced,work);
                    ExactRational area=default;
                    foreach(var cell in cells)
                    {
                        ExactRational twice=default;
                        for(int i=0;i<cell.Vertices.Length;i++)twice+=cell.Vertices[i].Cross(cell.Vertices[(i+1)%cell.Vertices.Length]);
                        area+=(ExactPlane.Sign(twice)<0?-twice:twice)/ExactPlane.Two;
                        Check.True(cell.Winding!=0,"Only nonzero winding slabs belong to the closed difference cover");
                    }
                    Check.Equal(expected,area.ToString(),"Independent rational area: "+name);anchors.Add(new{name,area=area.ToString(),cells=cells.Count,atoms=reduced.Count});
                }
                var square=Rect(0,0,4,4);var inner=Rect(1,1,3,3).Select(e=>new ReferenceSegment(e.A,e.B,-1));
                Area("rectangle",square,"16/1");Area("hole",square.Concat(inner),"12/1");
                Area("overlap",Rect(0,0,2,2).Concat(Rect(1,0,3,2)),"6/1");
                Area("crossing-bowtie",Polygon(P(0,0),P(2,2),P(0,2),P(2,0)),"2/1");
                Area("cancellation",square.Concat(square.Select(e=>new ReferenceSegment(e.A,e.B,-1))),"0/1");
                Area("vertical-tangent",Rect(0,0,1,1).Concat(Rect(1,1,2,2)),"2/1");
                bool rejected=false;try{ExactPolygonResidual.Reduce(new[]{new ReferenceSegment(P(0,0),P(1,0))},new ReferenceWork());}catch(BoundUnavailable){rejected=true;}
                Check.True(rejected,"Open current cannot produce a material-domain certificate");
                rejected=false;try{ExactPolygonResidual.Reduce(square,new ReferenceWork{Value=1048576});}catch(BoundUnavailable){rejected=true;}
                Check.True(rejected,"Bounded exact work fails closed");
                var cell2=new ReferenceCell{Vertices=new[]{P(0,0),P(2,0),P(2,2),P(0,2)}};
                double distance=ExactPlane.DistanceUpper(cell2,new ReferenceSegment(P(0,-1),P(2,-1)));
                Check.True(distance>=3 && distance<3.000000001,"Vertex maximum bounds distance of the entire convex cell to a segment");
                File.WriteAllText(Path.Combine(Program.Artifacts,"reference-residual-areas.json"),JsonSerializer.Serialize(anchors));
            });
            cases.Add("Validation.ReferenceResidualCancellation",()=>
            {
                TrimReferenceCycles.Loop Rect(double u0,double v0,double u1,double v1,int direction=1)
                {
                    var p=new[]{ExactUv.From(u0,v0),ExactUv.From(u1,v0),ExactUv.From(u1,v1),ExactUv.From(u0,v1)};
                    var loop=new TrimReferenceCycles.Loop();
                    for(int i=0;i<4;i++)loop.Lines.Add(new TrimReferenceCycles.Segment{A=p[direction>0?i:(4-i)%4],B=p[direction>0?(i+1)%4:(3-i+4)%4]});
                    return loop;
                }
                var winding=new ReferenceWinding(new[]{Rect(0,0,4,4),Rect(0,0,4,4,-1),Rect(10,0,11,1)},new ReferenceWork());
                Check.Equal(0,winding.Certify(new ReferenceSegment(ExactUv.From(0.1,0.1),ExactUv.From(3.9,0.1))),"Coincident opposite loops contain no material witness, despite nearby traces");
                Check.Equal(1,winding.Certify(new ReferenceSegment(ExactUv.From(10.1,0.1),ExactUv.From(10.9,0.1))),"Remote material survives cancellation");
                bool rejected=false;try{winding.Certify(new ReferenceSegment(ExactUv.From(0,0),ExactUv.From(4,0)));}catch(BoundUnavailable){rejected=true;}
                Check.True(rejected,"A segment on cancelling traces is not an interior material witness");
                var hole=new ReferenceWinding(new[]{Rect(0,0,4,4),Rect(1,1,3,3,-1)},new ReferenceWork());
                Check.Equal(0,hole.Certify(new ReferenceSegment(ExactUv.From(1.2,2),ExactUv.From(2.8,2))),"Hole winding is zero");
                rejected=false;try{hole.Certify(new ReferenceSegment(ExactUv.From(0.5,2),ExactUv.From(3.5,2)));}catch(BoundUnavailable){rejected=true;}
                Check.True(rejected,"Material endpoints do not certify a segment crossing a hole");
            });
            cases.Add("Validation.ReferenceResidualSliver",()=>ScopeChecks.Run(()=>
            {
                using var a=CylindricalTrimChecks.Patch(false); using var b=CylindricalTrimChecks.Patch(false);
                ShiftBottom(b,Math.ScaleB(1,-30)); string before=PartitionTopology.Fingerprint(b);
                var report=BoundedFaceComparer.Compare(a,b,Identity);
                var bounded=report.Metrics.Where(m=>m.Kind=="TrimReferenceBound").ToArray();
                Check.True(bounded.Length==1 && bounded[0].Status=="Verified" && bounded[0].UpperBoundMm>0 && bounded[0].UpperBoundMm<0.005,
                    "A certified material-witness bound must cover the nonidentical closed reference sliver");
                Check.True(report.Status=="Unverified" && report.Metrics.Single(m=>m.Region.EndsWith("/trim",StringComparison.Ordinal)).UpperBoundMm==null,
                    "Bounded virtual references do not prove native trim adoption");
                Check.True(report.Metrics.Single(m=>m.Kind=="TrimReferenceCost").UpperBoundMm==null,"Native cost remains independent");
                var budget=report.Metrics.Where(m=>m.Kind=="TrimReferenceBudget").ToArray();
                Check.True(budget.Length==4 && budget.Count(m=>m.UpperBoundMm.HasValue)==1
                    && budget.Single(m=>m.Region.EndsWith("/reference-budget/path",StringComparison.Ordinal)).UpperBoundMm==null,
                    "The local budget needs both missing native adoption links around the proved reference displacement");
                Check.Equal(before,PartitionTopology.Fingerprint(b),"Residual proof is read-only");
                File.WriteAllText(Path.Combine(Program.Artifacts,"reference-residual-sliver.json"),JsonSerializer.Serialize(report));
            }));
            cases.Add("Validation.ReferenceResidualSupportGuards",()=>ScopeChecks.Run(()=>
            {
                using var a=CylindricalTrimChecks.Patch(false);
                using var b=CylindricalTrimChecks.Patch(false,displacement:0.06);ShiftBottom(b,Math.ScaleB(1,-30));
                var report=TrimReferenceBounds.Compare(a,b,Identity);
                Check.True(report.Complete && report.ReferenceMaterialUpperMm>=0.06 && report.ReferenceMaterialUpperMm<0.060001,
                    "A tiny UV residual cannot hide a displaced support above the acceptance target");
                using var hole=CylindricalTrimChecks.Patch(false,true);
                Check.True(!TrimReferenceBounds.Compare(a,hole,Identity).Complete,"Missing hole coverage rejects bounded reference correspondence");
                using var reversedShape=a.Reversed();using var reversed=reversedShape.ToFace();
                Check.True(!TrimReferenceBounds.Compare(a,reversed,Identity).Complete,"Opposite face orientation rejects");
                var trsf=new Trsf();trsf.SetTranslation(new Vec(1,2,3));using var location=new TopLoc_Location(trsf);
                using var locatedShape=a.Located(location);using var located=locatedShape.ToFace();
                Check.True(!TrimReferenceBounds.Compare(a,located,Identity).Complete,"Unaudited placement rejects");
                File.WriteAllText(Path.Combine(Program.Artifacts,"reference-residual-support.json"),JsonSerializer.Serialize(report));
            }));
            cases.Add("Validation.ReferenceResidualSplineWitness",()=>ScopeChecks.Run(()=>
            {
                using var poles=new TColgp_Array1OfPnt2d(1,3);using var weights=new TColStd_Array1OfReal(1,3);
                poles.SetValue(1,new Pnt2d(0,0));poles.SetValue(2,new Pnt2d(1,-1));poles.SetValue(3,new Pnt2d(2,0));
                weights.SetValue(1,1);weights.SetValue(2,2);weights.SetValue(3,1);
                using var curve=new Geom2d_BezierCurve(poles,weights);
                var loop=new TrimReferenceCycles.Loop();
                loop.Arcs.Add(new TrimReferenceCycles.Arc{Edge=new TrimEdge{Curve=curve,First=0,Last=1},Direction=1});
                var points=new[]{ExactUv.From(2,0),ExactUv.From(2,2),ExactUv.From(0,2),ExactUv.From(0,0)};
                for(int i=1;i<points.Length;i++)loop.Lines.Add(new TrimReferenceCycles.Segment{A=points[i-1],B=points[i]});
                var work=new ReferenceWork();var winding=new ReferenceWinding(new[]{loop},work);
                Check.Equal(1,winding.Certify(new ReferenceSegment(ExactUv.From(0.5,1),ExactUv.From(1.5,1))),"Rational spline chord homotopy retains interior winding");
                Check.Equal(0,winding.Certify(new ReferenceSegment(ExactUv.From(0.5,-2),ExactUv.From(1.5,-2))),"Exterior segment has winding zero");
                bool rejected=false;try{winding.Certify(new ReferenceSegment(ExactUv.From(1,-1),ExactUv.From(1,1)));}catch(BoundUnavailable){rejected=true;}
                Check.True(rejected,"A segment crossing the curved trace cannot be certified from endpoint classification");
                Check.True(work.Value>0 && work.Value<=1048576,"Curve separation has explicit finite work accounting");
            }));
            cases.Add("Validation.ReferenceResidualSuppliedDomains",()=>ScopeChecks.Run(()=>
            {
                using var raw=StepGateway.Import(Path.Combine(Program.Root,"docs","3dtube_cut.STEP"));
                using var input=ScopeChecks.Import("3dtube_cut.STEP");
                string hash=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(input.SourcePath))).ToLowerInvariant();
                string rf=PartitionTopology.Fingerprint(raw.Shape),pf=PartitionTopology.Fingerprint(input.Shape);
                using var pieces=TubeUnbender.Unbend(input.Shape,CarrierChecks.Policy(input.Facts),hash);using var joined=SolidAssembler.Join(pieces);
                string jf=PartitionTopology.Fingerprint(joined.Shape);var geometry=GeometryVerifier.Verify(joined,input.ReferenceVerification);
                var bounded=geometry.Metrics.Where(m=>m.Kind=="TrimReferenceBound").ToArray();
                Check.Equal(26,bounded.Length,"Each unresolved native cut pair has a separate bounded-reference obligation");
                File.WriteAllText(Path.Combine(Program.Artifacts,"reference-residual-cut-diagnostic.json"),JsonSerializer.Serialize(bounded));
                Check.True(bounded.All(m=>m.Status=="Verified" && m.UpperBoundMm<0.005),"Every supplied cut closed reference, including tiny corner residual cells, needs a certified finite material-witness bound");
                Check.True(geometry.Metrics.Where(m=>m.Kind=="TrimReferenceCost").All(m=>m.UpperBoundMm==null),"Native cost cannot borrow a reference-only bound");
                var aa=PartitionTopology.Items(raw.Shape,TopAbs_ShapeEnum.FACE);var bb=PartitionTopology.Items(input.Shape,TopAbs_ShapeEnum.FACE);
                var normalization=new List<object>();
                try
                {
                    foreach(var metric in input.ReferenceVerification.Metrics.Where(m=>m.Kind=="NormalizationTrim" && m.UpperBoundMm==null))
                    {
                        int index=int.Parse(metric.Region.Substring("normalization/face-".Length));
                        using var a=aa[index].ToFace();using var b=bb[index].ToFace();
                        var result=TrimReferenceBounds.Compare(a,b,Identity);normalization.Add(new{index,report=result});
                        Check.True(!result.GeometryCertified && result.NativeReferenceCostUpperMm==null,"Normalization native cost remains a separate obligation");
                    }
                }
                finally{PartitionTopology.Dispose(aa);PartitionTopology.Dispose(bb);}
                Check.True(normalization.Count==33,"All unmatched normalization references are retained in the survey");
                Check.True(!geometry.GeometryCertified && geometry.MaximumErrorUpperBoundMm==null,"Local reference bounds do not close a missing full path");
                Check.True(rf==PartitionTopology.Fingerprint(raw.Shape) && pf==PartitionTopology.Fingerprint(input.Shape) && jf==PartitionTopology.Fingerprint(joined.Shape),"Full reference survey is read-only");
                File.WriteAllText(Path.Combine(Program.Artifacts,"reference-residual-supplied.json"),JsonSerializer.Serialize(new{sourceSha256=hash,rawFingerprint=rf,processingFingerprint=pf,finalFingerprint=jf,
                    bounded,normalization,geometry}));
            }));
        }
    }
}
