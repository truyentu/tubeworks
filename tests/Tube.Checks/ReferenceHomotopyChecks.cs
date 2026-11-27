using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using Macad.Occt;
using Tube.Cad;
using Tube.Domain;
using Tube.Testing;

namespace Tube.Checks
{
    internal static class ReferenceHomotopyChecks
    {
        private static StationedTransform Identity=>ReferenceResidualChecks.Identity;
        private static TopoDS_Face Curved(double sag,bool hole=false,double displacement=0)
        {
            var face=CylindricalTrimChecks.Patch(false,hole,displacement);
            using var surface=BRep_Tool.Surface(face);using var trims=new FaceTrims(face,surface);
            using var poles=new TColgp_Array1OfPnt2d(1,3);using var weights=new TColStd_Array1OfReal(1,3);
            poles.SetValue(1,new Pnt2d(0,0));poles.SetValue(2,new Pnt2d(2,-sag));poles.SetValue(3,new Pnt2d(4,0));
            weights.SetValue(1,1);weights.SetValue(2,2);weights.SetValue(3,1);
            using var knots=new TColStd_Array1OfReal(1,2);using var mults=new TColStd_Array1OfInteger(1,2);
            knots.SetValue(1,0);knots.SetValue(2,4);mults.SetValue(1,3);mults.SetValue(2,3);
            using var curve=new Geom2d_BSplineCurve(poles,weights,knots,mults,2,false);using var builder=new BRep_Builder();
            var edge=trims.Loops[0].Edges[0].Edge;builder.UpdateEdge(edge,curve,face,BRep_Tool.Tolerance(edge));
            return face;
        }
        internal static void Add(IDictionary<string,Action> cases)
        {
            cases.Add("Validation.HomotopyProjectionTightness",()=>ScopeChecks.Run(()=>
            {
                // Independent polynomial oracle C(t)=(t,t^2). Its projection
                // about C(1/4) along (-1/2,1) is exactly (t-1/4)^2.
                // One exact knot insertion at 1/2 expresses the same quadratic
                // as a two-span B-spline, exercising the supplied-input path.
                using var poles=new TColgp_Array1OfPnt2d(1,4);using var weights=new TColStd_Array1OfReal(1,4);
                poles.SetValue(1,new Pnt2d(0,0));poles.SetValue(2,new Pnt2d(0.25,0));poles.SetValue(3,new Pnt2d(0.75,0.5));poles.SetValue(4,new Pnt2d(1,1));
                for(int i=1;i<=4;i++)weights.SetValue(i,1);
                using var knots=new TColStd_Array1OfReal(1,3);using var mults=new TColStd_Array1OfInteger(1,3);
                knots.SetValue(1,0);knots.SetValue(2,0.5);knots.SetValue(3,1);mults.SetValue(1,3);mults.SetValue(2,1);mults.SetValue(3,3);
                using var curve=new Geom2d_BSplineCurve(poles,weights,knots,mults,2,false);
                double delta=Math.ScaleB(1,-6),square=delta*delta;
                var bound=TrimHomotopyBounds.Project(curve,0.25-delta,0.25+delta,ExactUv.From(0.25,0.0625),ExactUv.From(-0.5,1));
                File.WriteAllText(Path.Combine(Program.Artifacts,"homotopy-projection-tightness.json"),JsonSerializer.Serialize(new{bound.Lo,bound.Hi,expectedMaximum=square}));
                Check.True(bound.Lo<=0 && bound.Hi>=square,"Full exact polynomial range remains enclosed");
                Check.True(bound.Hi-bound.Lo<=2*square+1e-12,"Restricted Bernstein hull avoids first-order interval dependency at a stationary projection");
            }));
            cases.Add("Validation.HomotopySplineHullAnchors",()=>ScopeChecks.Run(()=>
            {
                using var poles=new TColgp_Array1OfPnt2d(1,3);using var weights=new TColStd_Array1OfReal(1,3);
                poles.SetValue(1,new Pnt2d(0,0));poles.SetValue(2,new Pnt2d(2,4));poles.SetValue(3,new Pnt2d(4,0));
                weights.SetValue(1,1);weights.SetValue(2,2);weights.SetValue(3,1);
                using var curve=new Geom2d_BezierCurve(poles,weights);var hull=new ExactSplineHull(ControlNet.Pcurve(curve));
                var work=new ReferenceWork();var cells=new List<object>();
                foreach(var range in new[]{(0.0,1.0),(0.25,0.75),(0.5,0.5)})
                {
                    var controls=hull.Controls(range.Item1,range.Item2,work);
                    foreach(var normal in new[]{ExactUv.From(1,0),ExactUv.From(0,1),ExactUv.From(1,1),ExactUv.From(1,-1)})
                    {
                        var projections=controls.Select(p=>ExactPlane.Dot(p,normal)).ToArray();var min=projections.Min();var max=projections.Max();
                        foreach(double t in new[]{range.Item1,(range.Item1+range.Item2)/2,range.Item2})
                        {
                            var exact=ExactPlane.Dot(ExactUvEndpoint.Evaluate(curve,t),normal);
                            Check.True(min.CompareTo(exact)<=0 && max.CompareTo(exact)>=0,"Independent exact rational curve anchors lie in the outward restricted homogeneous hull");
                        }
                    }
                    cells.Add(new{first=range.Item1,last=range.Item2,vertices=controls.Select(p=>new[]{p.U.ToString(),p.V.ToString()}).ToArray()});
                }
                Check.True(!hull.InteriorKnot(0,1).HasValue,"Bezier has no internal knot");
                using var knots=new TColStd_Array1OfReal(1,3);using var mults=new TColStd_Array1OfInteger(1,3);
                knots.SetValue(1,0);knots.SetValue(2,0.5);knots.SetValue(3,1);mults.SetValue(1,2);mults.SetValue(2,1);mults.SetValue(3,2);
                using var piecewise=new Geom2d_BSplineCurve(poles,weights,knots,mults,1,false);
                var splineHull=new ExactSplineHull(ControlNet.Pcurve(piecewise));
                Check.True(splineHull.InteriorKnot(0,1)==0.5 && splineHull.Controls(0,1,work)==null,"A complete knot event must be split before a single-span blossom");
                foreach(var range in new[]{(0.0,0.5),(0.5,1.0)})
                {
                    var controls=splineHull.Controls(range.Item1,range.Item2,work);
                    var normal=ExactUv.From(1,-1);var values=controls.Select(p=>ExactPlane.Dot(p,normal)).ToArray();
                    foreach(double t in new[]{range.Item1,(range.Item1+range.Item2)/2,range.Item2})
                    {
                        var exact=ExactPlane.Dot(ExactUvEndpoint.Evaluate(piecewise,t),normal);
                        Check.True(values.Min().CompareTo(exact)<=0 && values.Max().CompareTo(exact)>=0,"Both rational B-spline spans enclose exact independent anchors including the shared knot");
                    }
                }
                File.WriteAllText(Path.Combine(Program.Artifacts,"homotopy-spline-hull-anchors.json"),JsonSerializer.Serialize(cells));
            }));
            cases.Add("Validation.HomotopyOrientedWindingGuards",()=>ScopeChecks.Run(()=>
            {
                using var poles=new TColgp_Array1OfPnt2d(1,3);using var weights=new TColStd_Array1OfReal(1,3);
                poles.SetValue(1,new Pnt2d(0,0));poles.SetValue(2,new Pnt2d(1,1.0001));poles.SetValue(3,new Pnt2d(2,2));
                for(int i=1;i<=3;i++)weights.SetValue(i,1);
                using var curve=new Geom2d_BezierCurve(poles,weights);var loop=new TrimReferenceCycles.Loop();
                loop.Arcs.Add(new TrimReferenceCycles.Arc{Edge=new TrimEdge{Curve=curve,First=0,Last=1},Direction=1});
                var vertices=new[]{ExactUv.From(2,2),ExactUv.From(0,2),ExactUv.From(0,0)};
                for(int i=1;i<vertices.Length;i++)loop.Lines.Add(new TrimReferenceCycles.Segment{A=vertices[i-1],B=vertices[i]});
                var work=new ReferenceWork();var winding=new ReferenceWinding(new[]{loop},work,true);
                Check.Equal(1,winding.Certify(new ReferenceSegment(ExactUv.From(0.25,0.251),ExactUv.From(1.75,1.751))),"A whole oblique interior segment retains exact winding");
                Check.Equal(0,winding.Certify(new ReferenceSegment(ExactUv.From(0.25,0.249),ExactUv.From(1.75,1.749))),"A whole oblique exterior segment has zero winding");
                bool rejected=false;try{winding.Certify(new ReferenceSegment(ExactUv.From(1,0.9),ExactUv.From(1,1.1)));}catch(BoundUnavailable){rejected=true;}
                Check.True(rejected,"Oriented scalar separation must reject a segment crossing the nonlinear trace");
                var reversed=new TrimReferenceCycles.Loop();reversed.Arcs.Add(new TrimReferenceCycles.Arc{Edge=loop.Arcs[0].Edge,Direction=-1});
                foreach(var line in loop.Lines)reversed.Lines.Add(new TrimReferenceCycles.Segment{A=line.B,B=line.A});
                var cancelled=new ReferenceWinding(new[]{loop,reversed},new ReferenceWork(),true);
                Check.Equal(0,cancelled.Certify(new ReferenceSegment(ExactUv.From(0.25,0.251),ExactUv.From(1.75,1.751))),"Opposite nonlinear closed cycles cancel their material winding");
            }));
            cases.Add("Validation.HomotopySuppliedCylinderIsolation",()=>ScopeChecks.Run(()=>
            {
                using var trace=new TextWriterTraceListener(Console.Out);Trace.Listeners.Add(trace);Trace.AutoFlush=true;
                try
                {
                    using var raw=StepGateway.Import(Path.Combine(Program.Root,"docs","3dtube_cut.STEP"));
                    using var copy=new BRepBuilderAPI_Copy(raw.Shape,true,false);using var candidate=copy.Shape();
                    var aa=PartitionTopology.Items(raw.Shape,TopAbs_ShapeEnum.FACE);var bb=PartitionTopology.Items(candidate,TopAbs_ShapeEnum.FACE);
                    try
                    {
                        using var a=aa[8].ToFace();using var b=bb[8].ToFace();using var surface=BRep_Tool.Surface(b);using var trims=new FaceTrims(b,surface);using var builder=new BRep_Builder();
                        foreach(var edge in trims.Loops.SelectMany(l=>l.Edges).Where(e=>e.Curve is Geom2d_BSplineCurve))
                        {
                            double first=0,last=0,reached=1e-7;using var curve=BRep_Tool.Curve(edge.Edge,ref first,ref last);
                            using var projected=GeomProjLib.Curve2d(curve,first,last,surface,ref reached);
                            builder.UpdateEdge(edge.Edge,projected,b,BRep_Tool.Tolerance(edge.Edge));
                        }
                        var report=TrimHomotopyBounds.Compare(a,b,Identity);
                        File.WriteAllText(Path.Combine(Program.Artifacts,"homotopy-isolated-cylinder.json"),JsonSerializer.Serialize(report));
                        Check.True(report.Complete && report.ReferenceMaterialUpperMm<0.05,"Complete isolated source/reprojected cylinder reference bound");
                    }
                    finally{PartitionTopology.Dispose(aa);PartitionTopology.Dispose(bb);}
                }
                finally{Trace.Listeners.Remove(trace);}
            }));
            cases.Add("Validation.HomotopySuppliedSplineBudget",()=>ScopeChecks.Run(()=>
            {
                using var raw=StepGateway.Import(Path.Combine(Program.Root,"docs","3dtube_cut.STEP"));
                using var input=StepGateway.ImportForProcessing(Path.Combine(Program.Root,"docs","3dtube_cut.STEP"));
                var aa=PartitionTopology.Items(raw.Shape,TopAbs_ShapeEnum.FACE);var bb=PartitionTopology.Items(input.Shape,TopAbs_ShapeEnum.FACE);
                try
                {
                    using var a=aa[48].ToFace();using var b=bb[48].ToFace();
                    var report=TrimHomotopyBounds.Compare(a,b,Identity);
                    File.WriteAllText(Path.Combine(Program.Artifacts,"homotopy-supplied-spline-budget.json"),JsonSerializer.Serialize(report));
                    Check.True(report.Complete && report.ReferenceMaterialUpperMm<0.05,"The complete last spline reference must fit the unchanged work budget");
                    Check.True(report.CurvePairs==4 && report.ConnectorPairs==4,"All spline edge and connector occurrences are covered");
                }
                finally{PartitionTopology.Dispose(aa);PartitionTopology.Dispose(bb);}
            }));
            cases.Add("Validation.HomotopyCurvedAndHoled",()=>ScopeChecks.Run(()=>
            {
                foreach(bool hole in new[]{false,true})
                {
                    using var a=Curved(0.001,hole);using var b=Curved(0.002,hole);
                    string before=PartitionTopology.Fingerprint(a),after=PartitionTopology.Fingerprint(b);
                    var report=TrimHomotopyBounds.Compare(a,b,Identity);
                    File.WriteAllText(Path.Combine(Program.Artifacts,"homotopy-curved-"+hole+".json"),JsonSerializer.Serialize(report));
                    Check.True(report.Complete && report.ReferenceMaterialUpperMm>0 && report.ReferenceMaterialUpperMm<0.05,"Complete nonlinear homotopy with retained hole needs independent material witnesses");
                    Check.True(report.CurvePairs==report.ConnectorPairs && report.Witnesses.Count>0,"All edge and connector occurrences are covered");
                    Check.True(report.NativeReferenceCostUpperMm==null && !report.GeometryCertified,"Reference material does not certify native adoption");
                    Check.True(before==PartitionTopology.Fingerprint(a) && after==PartitionTopology.Fingerprint(b),"Homotopy proof is read-only");
                }
            }));
            cases.Add("Validation.HomotopySupportAndCoverageGuards",()=>ScopeChecks.Run(()=>
            {
                using var a=Curved(0.001);using var b=Curved(0.002,displacement:0.06);
                var report=TrimHomotopyBounds.Compare(a,b,Identity);
                Check.True(report.Complete && report.ReferenceMaterialUpperMm>=0.06,"Small UV motion cannot hide displaced support");
                using var hole=Curved(0.002,true);Check.True(!TrimHomotopyBounds.Compare(a,hole,Identity).Complete,"Missing inner-loop coverage cannot pass");
                using var reversedShape=a.Reversed();using var reversed=reversedShape.ToFace();
                Check.True(!TrimHomotopyBounds.Compare(a,reversed,Identity).Complete,"Opposite face orientation rejects");
                var transform=new Trsf();transform.SetTranslation(new Vec(1,2,3));using var location=new TopLoc_Location(transform);
                using var locatedShape=a.Located(location);using var located=locatedShape.ToFace();
                Check.True(!TrimHomotopyBounds.Compare(a,located,Identity).Complete,"Unaudited placement rejects");
            }));
            cases.Add("Validation.SupportLipschitzDerivativeOracles",()=>ScopeChecks.Run(()=>
            {
                using var poles=new TColgp_Array2OfPnt(1,2,1,2);using var weights=new TColStd_Array2OfReal(1,2,1,2);
                for(int u=1;u<=2;u++)for(int v=1;v<=2;v++){poles.SetValue(u,v,new Pnt(3*(u-1),4*(v-1),0));weights.SetValue(u,v,1);}
                using var polynomial=new Geom_BezierSurface(poles);
                var natural=new UvEnclosure(new BoundInterval(0,1),new BoundInterval(0,1));
                double upper=SupportLipschitzBounds.Upper(polynomial,natural,null);
                Check.True(upper>=5 && upper<5.000000001,"Independent affine-surface Frobenius derivative sqrt(3^2+4^2)=5");
                var extended=new UvEnclosure(new BoundInterval(-0.25,1.25),new BoundInterval(0,1));
                Check.True(SupportLipschitzBounds.Upper(polynomial,extended,null)>=5,"Complete continued polynomial derivative remains enclosed");
                for(int v=1;v<=2;v++)weights.SetValue(2,v,2);
                using var rational=new Geom_BezierSurface(poles,weights);
                double rationalUpper=SupportLipschitzBounds.Upper(rational,natural,null);
                Check.True(rationalUpper>=Math.Sqrt(52) && double.IsFinite(rationalUpper),"Rational x=6u/(1+u), y=4v has derivative Frobenius maximum sqrt(52)");
                var derivative=SupportLipschitzBounds.Coordinates(rational,natural,null);
                Check.True(derivative.v>=4 && derivative.v<4.000000001,"Weights independent of v leave the exact extrusion derivative 4; rational u weights must not amplify it");
                bool rejected=false;try{SupportLipschitzBounds.Upper(rational,new UvEnclosure(new BoundInterval(-1,1),new BoundInterval(0,1)),null);}catch(BoundUnavailable){rejected=true;}
                Check.True(rejected,"Rational continuation denominator may vanish at u=-1");
                weights.SetValue(2,2,4);
                using var coupled=new Geom_BezierSurface(poles,weights);
                Check.True(SupportLipschitzBounds.Coordinates(coupled,natural,null).v>=8,"Varying v weights require a quotient derivative: at u=1,v=0 the exact y derivative is 8");
                File.WriteAllText(Path.Combine(Program.Artifacts,"support-lipschitz-oracles.json"),JsonSerializer.Serialize(new{polynomialUpper=upper,rationalUpper}));
            }));
            cases.Add("Validation.NormalizationHomotopyReferences",()=>ScopeChecks.Run(()=>
            {
                using var trace=new TextWriterTraceListener(Console.Out);
                Trace.Listeners.Add(trace);Trace.AutoFlush=true;
                try
                {
                using var input=StepGateway.ImportForProcessing(Path.Combine(Program.Root,"docs","3dtube_cut.STEP"),auditClosedReferences:true);
                var report=input.ReferenceVerification;
                File.WriteAllText(Path.Combine(Program.Artifacts,"normalization-homotopy.json"),JsonSerializer.Serialize(report));
                var rows=report.Metrics.Where(m=>m.Kind=="NormalizationReferenceBound").ToArray();
                Check.Equal(33,rows.Length,"Every unresolved normalization pair needs its own reference proof");
                Check.True(rows.All(m=>m.UpperBoundMm.HasValue && m.UpperBoundMm.Value<0.05),"Every supplied closed normalization reference needs a finite continuous bound");
                Check.True(report.MaterialUpperBoundMm==null,"Reference-only proofs cannot borrow the missing native material cost");
                }
                finally{Trace.Listeners.Remove(trace);}
            }));
        }
    }
}
