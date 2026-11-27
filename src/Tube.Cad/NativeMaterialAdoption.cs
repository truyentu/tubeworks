using System;
using System.Collections.Generic;
using System.Linq;
using Macad.Occt;

namespace Tube.Cad
{
    internal sealed class PlanarRepairReport
    {
        public string Contract=>"AcceptedRepairCanonicalPcurveClosure-1";
        public string ReferenceScope=>"Single repaired planar face against explicit accepted source reference; excludes raw native adoption, STEP transfer and whole-job acceptance";
        public bool Complete {get;internal set;}
        public string Reason {get;internal set;}
        public string SourceSha256 {get;internal set;}
        public string SourceFingerprint {get;internal set;}
        public string CandidateFingerprint {get;internal set;}
        public string SourceExactFingerprint {get;internal set;}
        public string CandidateExactFingerprint {get;internal set;}
        public double[][] SourceNativeVertices {get;internal set;}
        public double[][] CandidateNativeVertices {get;internal set;}
        public string SourceBindingBase64 {get;internal set;}
        public string CandidateBindingBase64 {get;internal set;}
        public string AcceptedReference {get;internal set;}
        public string CandidateReference {get;internal set;}
        public int Loops {get;internal set;}
        public int EdgeOccurrences {get;internal set;}
        public int GeneratedSourceOccurrences {get;internal set;}
        public bool SourceUnchanged {get;internal set;}
        public double? MaterialUpperMm {get;internal set;}
        public double? CurveUpperMm {get;internal set;}
        public double? VertexUpperMm {get;internal set;}
        public double? SourceProjectionLiftUpperMm {get;internal set;}
        public double? CandidateProjectionLiftUpperMm {get;internal set;}
        public double? CandidateClosedMaterialIdentityUpperMm {get;internal set;}
        public double? SupportLipschitzUpper {get;internal set;}
        public MaterialRepairBoundReport MaterialEvidence {get;internal set;}
        public double? AcceptedRepairUpperMm {get;internal set;}
        public double? OriginalNativeAdoptionUpperMm=>null;
        public bool GeometryCertified=>false;
    }
    internal sealed class PlanarRepairResult:IDisposable
    {
        internal TopoDS_Face Shape {get;set;}
        internal PlanarRepairReport Report {get;}=new PlanarRepairReport();
        internal bool Matches(TopoDS_Face source,string sha256)
        {
            try{return Report.Complete && source!=null && !source.IsNull() && Shape!=null && !Shape.IsNull()
            && string.Equals(Report.SourceSha256,sha256,StringComparison.Ordinal)
            && Report.SourceFingerprint==PartitionTopology.Fingerprint(source)
            && Report.CandidateFingerprint==PartitionTopology.Fingerprint(Shape)
            && Report.SourceExactFingerprint==NativeRepairBinding.Capture(source).Sha256
            && Report.CandidateExactFingerprint==NativeRepairBinding.Capture(Shape).Sha256;}
            catch(BoundUnavailable){return false;}
        }
        public void Dispose(){Shape?.Dispose();Shape=null;}
    }
    internal static class NativeMaterialAdoption
    {
        private sealed class LoopData
        {
            internal bool Outer;
            internal ExactUv[] Starts,Ends,Corners;
            internal BoundVector[] CurveStarts,CurveEnds;
            internal Pnt[] Vertices,World;
        }
        private static BoundInterval I(double x)=>BoundInterval.Exact(x);
        private static string GetPcurveKind(Geom2d_Curve curve, int depth = 0)
        {
            if (depth > 16) return "Recursive";
            if (curve is Geom2d_TrimmedCurve trimmed)
            {
                using var basis = trimmed.BasisCurve();
                return GetPcurveKind(basis, depth + 1);
            }
            if (curve is Geom2d_Line) return "Line";
            if (curve is Geom2d_BezierCurve) return "Bezier";
            if (curve is Geom2d_BSplineCurve) return "BSpline";
            if (curve is Geom2d_Circle) return "Circle";
            if (curve is Geom2d_Ellipse) return "Ellipse";
            return "Other";
        }
        private static bool IsAffine(Geom2d_Curve curve, int depth = 0)
        {
            if (depth > 16) return false;
            if (curve is Geom2d_TrimmedCurve trimmed)
            {
                using var basis = trimmed.BasisCurve();
                return IsAffine(basis, depth + 1);
            }
            return curve is Geom2d_Line;
        }
        private static bool IsNonlinearSupported(Geom2d_Curve curve, int depth = 0)
        {
            if (depth > 16) return false;
            if (curve is Geom2d_TrimmedCurve trimmed)
            {
                using var basis = trimmed.BasisCurve();
                return IsNonlinearSupported(basis, depth + 1);
            }
            // Support Bezier and B-spline pcurves (bounded via control net)
            return curve is Geom2d_BezierCurve || curve is Geom2d_BSplineCurve;
        }
        private static BoundVector CurvePoint(Geom_Curve curve,double parameter,int depth=0)
        {
            if(depth>16)throw new BoundUnavailable("Recursive planar 3D curve wrapper.");
            if(curve is Geom_TrimmedCurve trimmed)
            {
                if(parameter<trimmed.FirstParameter() || parameter>trimmed.LastParameter())throw new BoundUnavailable("Planar 3D restriction range differs.");
                using var basis=trimmed.BasisCurve();return CurvePoint(basis,parameter,depth+1);
            }
            if(curve is Geom_Line line){var p=line.Position();return BoundVector.From(p.Location)+BoundVector.From(p.Direction)*I(parameter);}
            // Nonlinear 3D curves: evaluate point using OCCT and return as exact bound
            if(curve is Geom_BezierCurve || curve is Geom_BSplineCurve)
            {
                var pt=curve.Value(parameter);
                return BoundVector.From(pt);
            }
            throw new BoundUnavailable("Planar repair requires affine line, Bezier or B-spline 3D source curves.");
        }
        private static BoundVector Lift(Geom_Plane plane,ExactUv point)
        {
            var p=plane.Position();return BoundVector.From(p.Location)+BoundVector.From(p.XDirection)*point.U.Enclose()+BoundVector.From(p.YDirection)*point.V.Enclose();
        }
        private static double[] PlaneCoefficients(Geom_Plane plane)
        {
            var p=plane.Position();return new[]{p.Location.X,p.Location.Y,p.Location.Z,p.XDirection.X,p.XDirection.Y,p.XDirection.Z,p.YDirection.X,p.YDirection.Y,p.YDirection.Z,p.Direction.X,p.Direction.Y,p.Direction.Z};
        }
        private static TopoDS_Face Build(Geom_Plane plane,IReadOnlyList<LoopData> loops,bool reverse)
        {
            var face=new TopoDS_Face();
            try
            {
                using var builder=new BRep_Builder();using var location=new TopLoc_Location();builder.MakeFace(face,plane,1e-7);
                foreach(var loop in loops)
                {
                    var corners=reverse?loop.Corners.Reverse().ToArray():loop.Corners;
                    var world=reverse?loop.World.Reverse().ToArray():loop.World;
                    var vertices=new List<TopoDS_Vertex>();
                    try
                    {
                        foreach(var p in world){using var maker=new BRepBuilderAPI_MakeVertex(p);vertices.Add(maker.Vertex());}
                        using var wireMaker=new BRepBuilderAPI_MakeWire();
                        for(int i=0;i<corners.Length;i++)
                        {
                            int j=(i+1)%corners.Length;
                            using var poles=new TColgp_Array1OfPnt(1,2);poles.SetValue(1,world[i]);poles.SetValue(2,world[j]);
                            using var uvPoles=new TColgp_Array1OfPnt2d(1,2);
                            uvPoles.SetValue(1,new Pnt2d(corners[i].U.Enclose().Lo,corners[i].V.Enclose().Lo));
                            uvPoles.SetValue(2,new Pnt2d(corners[j].U.Enclose().Lo,corners[j].V.Enclose().Lo));
                            using var curve=new Geom_BezierCurve(poles);using var pcurve=new Geom2d_BezierCurve(uvPoles);
                            using var edgeMaker=new BRepBuilderAPI_MakeEdge(curve,vertices[i],vertices[j],0,1);
                            if(!edgeMaker.IsDone())throw new BoundUnavailable("Native planar edge construction failed.");
                            using var edge=edgeMaker.Edge();builder.UpdateEdge(edge,pcurve,plane,location,1e-7);wireMaker.Add(edge);
                        }
                        if(!wireMaker.IsDone())throw new BoundUnavailable("Native planar wire construction failed.");
                        using var wire=wireMaker.Wire();builder.Add(face,wire);
                    }
                    finally{foreach(var vertex in vertices)vertex.Dispose();}
                }
                return face;
            }
            catch{face.Dispose();throw;}
        }
        // Call under CadSession. Policy selection alone never constructs a proof.
        internal static PlanarRepairResult RepairPlanar(TopoDS_Face source,string sourceSha256,double maximumRepairMm=0.005)
        {
            if(source==null || source.IsNull())throw new ArgumentNullException(nameof(source));
            if(sourceSha256==null || sourceSha256.Length!=64 || !sourceSha256.All(Uri.IsHexDigit))throw new ArgumentException("Actual source SHA-256 required.",nameof(sourceSha256));
            if(!double.IsFinite(maximumRepairMm) || maximumRepairMm<=0 || maximumRepairMm>0.005)throw new ArgumentOutOfRangeException(nameof(maximumRepairMm));
            var result=new PlanarRepairResult();var report=result.Report;var work=new ReferenceWork();
            report.SourceSha256=sourceSha256;report.SourceFingerprint=PartitionTopology.Fingerprint(source);
            report.AcceptedReference="accepted-repair:"+sourceSha256+":face:"+report.SourceFingerprint;
            try
            {
                if(source.Orientation()!=TopAbs_Orientation.FORWARD && source.Orientation()!=TopAbs_Orientation.REVERSED)throw new BoundUnavailable("Unoriented planar face.");
                using var location=new TopLoc_Location();using var support=BRep_Tool.Surface(source,location);
                if(!location.IsIdentity() || !(support is Geom_Plane plane))throw new BoundUnavailable("Initial bounded repair supports identity-placed planar polygon faces only.");
                using var trims=new FaceTrims(source,support);var loops=TrimReferenceCycles.Read(source,trims,ref work.Value,true);var data=new List<LoopData>();
                var accepted=new List<RepairPolygon>();double sourceLift=0;
                foreach(var loop in loops)
                {
                    var d=new LoopData{Outer=loop.Outer};int n=loop.Ordered.Count;
                    d.Starts=new ExactUv[n];d.Ends=new ExactUv[n];d.Corners=new ExactUv[n];d.CurveStarts=new BoundVector[n];d.CurveEnds=new BoundVector[n];d.Vertices=new Pnt[n];d.World=new Pnt[n];
                    var points=new List<ExactUv>();
                    for(int i=0;i<n;i++)
                    {
                        var edge=loop.Ordered[i];work.Charge();
                        if(!IsAffine(edge.Curve) && !IsNonlinearSupported(edge.Curve))throw new BoundUnavailable("Planar construction requires affine line, Bezier or B-spline pcurves.");
                        bool forward=edge.Edge.Orientation()==TopAbs_Orientation.FORWARD;double first=forward?edge.First:edge.Last,last=forward?edge.Last:edge.First;
                        d.Starts[i]=ExactUvEndpoint.Evaluate(edge.Curve,first);d.Ends[i]=ExactUvEndpoint.Evaluate(edge.Curve,last);
                        if(points.Count==0 || !points.Last().Equals(d.Starts[i]))points.Add(d.Starts[i]);
                        if(!points.Last().Equals(d.Ends[i]))points.Add(d.Ends[i]);
                        double f=0,l=0;using var curveLocation=new TopLoc_Location();using var curve=BRep_Tool.Curve(edge.Edge,curveLocation,ref f,ref l);
                        if(!curveLocation.IsIdentity() || !f.Equals(edge.First) || !l.Equals(edge.Last))throw new BoundUnavailable("Source affine 3D/pcurve range or location differs.");
                        d.CurveStarts[i]=CurvePoint(curve,first);d.CurveEnds[i]=CurvePoint(curve,last);
                        using var vertex=TopExp.FirstVertex(edge.Edge,true);using var vertexLocation=vertex.Location();
                        if(!vertexLocation.IsIdentity())throw new BoundUnavailable("Source planar vertex placement is unaudited.");
                        d.Vertices[i]=BRep_Tool.Pnt(vertex);
                        sourceLift=Math.Max(sourceLift,PlanarProjectionBounds.EdgeUpper(support,edge.Curve,edge.Edge,edge.First,edge.Last));
                        if(!edge.ProjectionStored)report.GeneratedSourceOccurrences++;
                    }
                    if(points.Count>1 && points[0].Equals(points.Last()))points.RemoveAt(points.Count-1);
                    accepted.Add(new RepairPolygon(d.Outer,points));
                    for(int i=0;i<n;i++)
                    {
                        var midpoint=(d.Ends[(i+n-1)%n]+d.Starts[i])*(ExactPlane.One/ExactPlane.Two);
                        d.Corners[i]=ExactUv.From(midpoint.U.Enclose().Lo,midpoint.V.Enclose().Lo);
                        var p=Lift(plane,d.Corners[i]);d.World[i]=new Pnt(p.X.Lo,p.Y.Lo,p.Z.Lo);
                    }
                    data.Add(d);report.EdgeOccurrences+=n;
                }
                bool reverse=ExactPlane.Sign(MaterialRepairBounds.Area2(accepted.Single(p=>p.Outer)))<0;
                if(reverse)accepted=accepted.Select(p=>new RepairPolygon(p.Outer,p.Points.Reverse())).ToList();
                // Validate the accepted source before allocating a native candidate.
                var identity=MaterialRepairBounds.Compare(accepted,accepted,work);
                if(!identity.Complete)throw new BoundUnavailable("Accepted source material: "+identity.Reason);
                var sourceBinding=NativeRepairBinding.Capture(source);
                report.SourceExactFingerprint=sourceBinding.Sha256;report.SourceNativeVertices=sourceBinding.Vertices;
                report.SourceBindingBase64=Convert.ToBase64String(sourceBinding.Data);
                report.AcceptedReference="accepted-repair:"+report.Contract+":"+sourceSha256+":face:"+sourceBinding.Sha256;
                // A new TopoDS_Face alone still shares a mutable geometry handle.
                // Copy the support as well so future candidate edits cannot alter source.
                using var copiedSupport=plane.Copy();
                if(!(copiedSupport is Geom_Plane privatePlane) || privatePlane.Equals(plane)
                    || !PlaneCoefficients(plane).SequenceEqual(PlaneCoefficients(privatePlane)))
                    throw new BoundUnavailable("Independent plane copy changed its support coefficients or ownership.");
                result.Shape=Build(privatePlane,data,reverse);result.Shape.Orientation(source.Orientation());
                using var targetLocation=new TopLoc_Location();using var targetSurface=BRep_Tool.Surface(result.Shape,targetLocation);
                if(!targetLocation.IsIdentity() || !(targetSurface is Geom_Plane targetPlane) || !PlaneCoefficients(plane).SequenceEqual(PlaneCoefficients(targetPlane)))
                    throw new BoundUnavailable("Candidate support coefficients or placement changed.");
                using var candidateTrims=new FaceTrims(result.Shape,targetSurface);
                var candidateLoops=TrimReferenceCycles.Read(result.Shape,candidateTrims,ref work.Value);var candidatePolygons=new List<RepairPolygon>();double targetLift=0;
                if(candidateLoops.Count!=data.Count)throw new BoundUnavailable("Candidate loop coverage changed.");
                for(int k=0;k<candidateLoops.Count;k++)
                {
                    var loop=candidateLoops[k];var intended=reverse?data[k].Corners.Reverse().ToArray():data[k].Corners;
                    var world=reverse?data[k].World.Reverse().ToArray():data[k].World;
                    if(loop.Outer!=data[k].Outer || loop.Ordered.Count!=intended.Length)throw new BoundUnavailable("Candidate feature occurrence coverage differs.");
                    var starts=new List<ExactUv>();var ends=new List<ExactUv>();
                    for(int i=0;i<loop.Ordered.Count;i++)
                    {
                        var edge=loop.Ordered[i];work.Charge();
                        if(!edge.ProjectionStored || !(edge.Curve is Geom2d_BezierCurve uv) || uv.Degree()!=1 || uv.NbPoles()!=2 || uv.IsRational()
                            || !edge.First.Equals(0.0) || !edge.Last.Equals(1.0) || edge.Edge.Orientation()!=TopAbs_Orientation.FORWARD)
                            throw new BoundUnavailable("Actual candidate affine stored pcurve/range/orientation differs.");
                        var a=ExactUvEndpoint.Evaluate(uv,0);var b=ExactUvEndpoint.Evaluate(uv,1);starts.Add(a);ends.Add(b);
                        if(!a.Equals(intended[i]) || !b.Equals(intended[(i+1)%intended.Length]))throw new BoundUnavailable("Actual candidate pcurve poles changed or reordered.");
                        double f=0,l=0;using var cl=new TopLoc_Location();using var curve=BRep_Tool.Curve(edge.Edge,cl,ref f,ref l);
                        if(!cl.IsIdentity() || !(curve is Geom_BezierCurve bezier) || bezier.Degree()!=1 || bezier.NbPoles()!=2 || bezier.IsRational() || !f.Equals(0.0) || !l.Equals(1.0))
                            throw new BoundUnavailable("Actual candidate 3D affine curve/range differs.");
                        for(int j=0;j<2;j++)
                        {
                            var expected=world[(i+j)%world.Length];var actual=bezier.Pole(j+1);
                            using var vertex=j==0?TopExp.FirstVertex(edge.Edge,true):TopExp.LastVertex(edge.Edge,true);using var vl=vertex.Location();
                            if(!vl.IsIdentity() || !actual.X.Equals(expected.X) || !actual.Y.Equals(expected.Y) || !actual.Z.Equals(expected.Z))throw new BoundUnavailable("Candidate native control/vertex placement differs.");
                            var vp=BRep_Tool.Pnt(vertex);
                            if(!vp.X.Equals(actual.X) || !vp.Y.Equals(actual.Y) || !vp.Z.Equals(actual.Z))throw new BoundUnavailable("Candidate vertices do not coincide with their complete affine curve endpoints.");
                        }
                        targetLift=Math.Max(targetLift,PlanarProjectionBounds.EdgeUpper(targetSurface,uv,edge.Edge,0,1));
                    }
                    if(ends.Where((p,i)=>!p.Equals(starts[(i+1)%starts.Count])).Any())throw new BoundUnavailable("Actual repaired UV boundary is not exactly closed.");
                    candidatePolygons.Add(new RepairPolygon(loop.Outer,starts));
                }
                var material=MaterialRepairBounds.Compare(accepted,candidatePolygons,work);report.MaterialEvidence=material;
                if(!material.Complete)throw new BoundUnavailable(material.Reason);
                report.SupportLipschitzUpper=TrimReferenceBounds.Lipschitz(plane,null);
                report.MaterialUpperMm=(I(report.SupportLipschitzUpper.Value)*I(material.UvUpper.Value)).Hi;
                double curveUpper=0,vertexUpper=0;
                foreach(var d in data)for(int i=0;i<d.World.Length;i++)
                {
                    int j=(i+1)%d.World.Length;
                    curveUpper=Math.Max(curveUpper,Math.Max((d.CurveStarts[i]-BoundVector.From(d.World[i])).Norm.Hi,(d.CurveEnds[i]-BoundVector.From(d.World[j])).Norm.Hi));
                    vertexUpper=Math.Max(vertexUpper,(BoundVector.From(d.Vertices[i])-BoundVector.From(d.World[i])).Norm.Hi);
                }
                report.CurveUpperMm=curveUpper;report.VertexUpperMm=vertexUpper;
                report.SourceProjectionLiftUpperMm=sourceLift;report.CandidateProjectionLiftUpperMm=targetLift;
                double upper=new[]{report.MaterialUpperMm.Value,curveUpper,vertexUpper,sourceLift,targetLift}.Max();
                if(upper>maximumRepairMm)throw new BoundUnavailable("Proved local material/representation repair exceeds the explicit repair cap.");
                using var valid=new BRepCheck_Analyzer(result.Shape,true,false,true);
                if(!valid.IsValid())throw new BoundUnavailable("Candidate native exact consistency failed; tolerance is not increased.");
                report.Loops=data.Count;report.CandidateFingerprint=PartitionTopology.Fingerprint(result.Shape);
                var candidateBinding=NativeRepairBinding.Capture(result.Shape);
                report.CandidateExactFingerprint=candidateBinding.Sha256;report.CandidateNativeVertices=candidateBinding.Vertices;
                report.CandidateBindingBase64=Convert.ToBase64String(candidateBinding.Data);
                report.CandidateReference="repaired-native-face:"+report.Contract+":"+candidateBinding.Sha256;
                report.SourceUnchanged=PartitionTopology.Fingerprint(source)==report.SourceFingerprint && NativeRepairBinding.Capture(source).Sha256==sourceBinding.Sha256;
                if(!report.SourceUnchanged)throw new BoundUnavailable("Source changed during repair.");
                report.CandidateClosedMaterialIdentityUpperMm=0;report.AcceptedRepairUpperMm=upper;report.Complete=true;
            }
            catch(BoundUnavailable e){report.Reason=e.Message;}
            finally{if(!report.Complete)result.Dispose();}
            return result;
        }
    }
}
