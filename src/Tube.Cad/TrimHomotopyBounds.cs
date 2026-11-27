using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using Macad.Occt;
using Tube.Domain;

namespace Tube.Cad
{
    public sealed class ReferenceHomotopyReport
    {
        public string MethodVersion=>"normalization-reference-homotopy-1";
        public string ReferenceScope=>"Explicit closed nonzero-winding UV references; generated planar references labelled with independent lift residuals; excludes native adoption and raw STEP transfer";
        public bool Complete{get;internal set;}
        public string Reason{get;internal set;}
        public int CurvePairs{get;internal set;}
        public int ConnectorPairs{get;internal set;}
        public int GeneratedSourceOccurrences{get;internal set;}
        public int GeneratedOutputOccurrences{get;internal set;}
        public double? SourceProjectionLiftUpperMm{get;internal set;}
        public double? OutputProjectionLiftUpperMm{get;internal set;}
        public double? CoordinateScaleU{get;internal set;}
        public double? CoordinateScaleV{get;internal set;}
        public double? ScaledChartDistanceUpper{get;internal set;}
        public double? SupportDisplacementUpperMm{get;internal set;}
        public double? SourceLipschitzUpper{get;internal set;}
        public double? OutputLipschitzUpper{get;internal set;}
        public double? ReferenceMaterialUpperMm{get;internal set;}
        public string PendingStage{get;internal set;}
        public string[][] UnwitnessedCell{get;internal set;}
        public double? NativeReferenceCostUpperMm=>null;
        public bool GeometryCertified=>false;
        public long Work{get;internal set;}
        public long WorkLimit=>4194304;
        public double TimeLimitSeconds=>120;
        public List<ReferenceCellWitness> Witnesses{get;}=new List<ReferenceCellWitness>();
    }
    internal static class TrimHomotopyBounds
    {
        private static string[][] Points(params ExactUv[] p)=>p.Select(x=>new[]{x.U.ToString(),x.V.ToString()}).ToArray();
        private static (double start,double end) Range(ManagedTrimEdge e)=>e.EdgeOrientation==TopAbs_Orientation.FORWARD?(e.First,e.Last):(e.Last,e.First);
        internal static ReferenceHomotopyReport Compare(TopoDS_Face source,TopoDS_Face output,StationedTransform transform,CancellationToken cancellation=default)
        {
            if(source==null || output==null || transform==null)throw new ArgumentNullException();
            cancellation.ThrowIfCancellationRequested();
            var pair=ManagedHomotopyPair.Capture(-1,"face",source,output,transform);
            return CompareManaged(pair,cancellation);
        }
        internal static ReferenceHomotopyReport CompareManaged(ManagedHomotopyPair pair,CancellationToken cancellation=default)
        {
            if(pair==null)throw new ArgumentNullException(nameof(pair));
            var source=pair.Source;var output=pair.Output;var transform=pair.Transform;
            var r=new ReferenceHomotopyReport();var work=new ReferenceWork(r.WorkLimit,r.TimeLimitSeconds,cancellation);
            ExactUv[] lastUnwitnessedVertices=null;
            bool traceActive=Trace.Listeners.Count>1;
            try
            {
                cancellation.ThrowIfCancellationRequested();
                if(source.Orientation!=output.Orientation)throw new BoundUnavailable("Homotopy face orientation differs.");
                if(!source.HasIdentitySurface || !output.HasIdentitySurface || source.Surface==null || output.Surface==null)
                    throw new BoundUnavailable("Homotopy support placement is unaudited.");
                var a=source.Surface;var b=output.Surface;
                var at=source.RequireTrims();var bt=output.RequireTrims();
                double Lift(ManagedFaceTrims trims,ManagedSurface support,out int count)
                {
                    double upper=0;count=0;
                    foreach(var e in trims.AllEdges)
                    {
                        if(e.ProjectionStored)continue;
                        if(support.Kind!=ManagedSurfaceKind.Plane)throw new BoundUnavailable("Generated reference is restricted to independently audited planar projection.");
                        upper=Math.Max(upper,PlanarProjectionBounds.EdgeUpper(support,e));count++;
                    }
                    return upper;
                }
                r.SourceProjectionLiftUpperMm=Lift(at,a,out int generatedA);r.GeneratedSourceOccurrences=generatedA;
                r.OutputProjectionLiftUpperMm=Lift(bt,b,out int generatedB);r.GeneratedOutputOccurrences=generatedB;
                var aa=TrimReferenceCycles.Read(source,at,ref work.Value,a.Kind==ManagedSurfaceKind.Plane);
                var bb=TrimReferenceCycles.Read(output,bt,ref work.Value,b.Kind==ManagedSurfaceKind.Plane);
                var orderedA=aa.OrderBy(l=>l.Outer).ThenBy(l=>l.Orientation).ToArray();
                var orderedB=bb.OrderBy(l=>l.Outer).ThenBy(l=>l.Orientation).ToArray();
                if(orderedA.Length!=orderedB.Length)throw new BoundUnavailable("Homotopy loop coverage differs.");
                var domain=UvEnclosure.Hull(at.Box,bt.Box);var pose=new BoundPose(transform);
                r.SupportDisplacementUpperMm=RepresentationBounds.Surface(a,b,domain,pose);
                var da=SupportLipschitzBounds.Coordinates(a,domain,pose);var db=SupportLipschitzBounds.Coordinates(b,domain,null);
                double scaleU=Math.Max(1,Math.Max(da.u,db.u)),scaleV=Math.Max(1,Math.Max(da.v,db.v));
                r.CoordinateScaleU=scaleU;r.CoordinateScaleV=scaleV;
                var ku=ExactRational.From(scaleU);var kv=ExactRational.From(scaleV);
                ExactUv Scale(ExactUv p)=>new ExactUv(p.U*ku,p.V*kv);
                ExactUv Unscale(ExactUv p)=>new ExactUv(p.U/ku,p.V/kv);
                ReferenceCell Scaled(ReferenceCell cell)=>new ReferenceCell{Vertices=cell.Vertices.Select(Scale).ToArray()};
                // In this scaled chart both support derivative columns have
                // norm <=1 by construction. The Frobenius upper is sqrt(2).
                r.SourceLipschitzUpper=r.OutputLipschitzUpper=BoundInterval.Exact(2).Sqrt().Hi;
                double lipschitz=Math.Max(r.SourceLipschitzUpper.Value,r.OutputLipschitzUpper.Value);
                if(traceActive)Trace.WriteLine("Homotopy Lipschitz="+lipschitz+" support="+a.ClrType.Name);
                // This search target must allow legitimate reference motion.
                // It is independent of the unchanged 0.05 mm verdict threshold.
                double target=0.04/Math.Max(1,lipschitz);
                var wa=new ReferenceWinding(aa,work,true);var wb=new ReferenceWinding(bb,work,true);double distance=0;
                var projection=new CorridorProjection(work);
                var anchorCache=new Dictionary<(ManagedPcurve curve,double t),ExactUv>();
                ExactUv GetAnchor(ManagedPcurve curve,double t)
                {
                    if(anchorCache.TryGetValue((curve,t),out var cached))return cached;
                    var val=Anchor(curve,t);
                    anchorCache[(curve,t)]=val;
                    return val;
                }
                void Accept(ReferenceCell cell)
                {
                    cancellation.ThrowIfCancellationRequested();
                    var sa=Witness(cell,wa,work,target,scaleU,scaleV);var sb=Witness(cell,wb,work,target,scaleU,scaleV);
                    if(Math.Max(sa.distance,sb.distance)>target)throw new BoundUnavailable("Homotopy cell witness bound needs refinement.");
                    if(r.Witnesses.Count>=8192)throw new BoundUnavailable("Homotopy cell guard.");
                    distance=Math.Max(distance,Math.Max(sa.distance,sb.distance));
                    r.Witnesses.Add(new ReferenceCellWitness{Vertices=Points(cell.Vertices),SourceSegment=Points(sa.segment.A,sa.segment.B),
                        OutputSegment=Points(sb.segment.A,sb.segment.B),SourceWinding=sa.winding,OutputWinding=sb.winding,
                        SourceDistanceUpper=sa.distance,OutputDistanceUpper=sb.distance});
                }
                void Curve(ManagedTrimEdge x,ManagedTrimEdge y,double xf,double xl,double yf,double yl,int depth)
                {
                    cancellation.ThrowIfCancellationRequested();
                    work.Charge();
                    if(xf.Equals(yf) && xl.Equals(yl) && TrimSpanCorrespondence.SameBase(x.Curve,Math.Min(xf,xl),Math.Max(xf,xl),y.Curve,Math.Min(yf,yl),Math.Max(yf,yl)))return;
                    // The enclosing chart may have any finite origin/basis.
                    // Dyadic search anchors avoid huge exact endpoint fractions;
                    // the full curves are independently enclosed below.
                    var p=GetAnchor(x.Curve,xf);var q=GetAnchor(x.Curve,xl);
                    var s=GetAnchor(y.Curve,yf);var t=GetAnchor(y.Curve,yl);
                    var direction=StableDirection(Scale(q-p));if(direction.Equals(default(ExactUv)))direction=StableDirection(Scale(t-s));
                    var cell=Cell(Scale(p),direction,d=>BoundInterval.Hull(projection.Project(x.Curve,xf,xl,p,new ExactUv(d.U*ku,d.V*kv)),projection.Project(y.Curve,yf,yl,p,new ExactUv(d.U*ku,d.V*kv))));
                    cell.Vertices=cell.Vertices.Select(Unscale).ToArray();
                    r.PendingStage="curve "+xf+".."+xl+" / "+yf+".."+yl;lastUnwitnessedVertices=cell.Vertices;
                    if(traceActive && depth<4)Trace.WriteLine("Homotopy curve depth="+depth+" work="+work.Value+" witnesses="+r.Witnesses.Count);
                    string reason=null;
                    var half=ExactPlane.One/ExactPlane.Two;
                    var centerline=new ReferenceSegment((cell.Vertices[0]+cell.Vertices[3])*half,(cell.Vertices[1]+cell.Vertices[2])*half);
                    bool thin=ExactPlane.DistanceUpper(Scaled(cell),new ReferenceSegment(Scale(centerline.A),Scale(centerline.B)))<=target*0.5;
                    if(thin)try{Accept(cell);return;}catch(BoundUnavailable e){if(work.Exhausted)throw;reason=e.Message;}
                    else reason="Corridor normal enclosure is too wide for the requested search tightness";
                    double xm=xf+(xl-xf)*0.5,ym=yf+(yl-yf)*0.5;
                    if(depth>=20 || xm.Equals(xf) || xm.Equals(xl) || ym.Equals(yf) || ym.Equals(yl))
                        throw new BoundUnavailable("Homotopy refinement guard: "+reason);
                    Curve(x,y,xf,xm,yf,ym,depth+1);Curve(x,y,xm,xl,ym,yl,depth+1);
                }
                for(int l=0;l<orderedA.Length;l++)
                {
                    var x=orderedA[l];var y=orderedB[l];
                    if(x.Outer!=y.Outer || x.Orientation!=y.Orientation || x.Ordered.Count!=y.Ordered.Count)
                        throw new BoundUnavailable("Homotopy complete oriented loop/edge coverage differs.");
                    for(int i=0;i<x.Ordered.Count;i++)
                    {
                        var e=x.Ordered[i];var f=y.Ordered[i];var er=Range(e);var fr=Range(f);
                        Curve(e,f,er.start,er.end,fr.start,fr.end,0);r.CurvePairs++;
                        var nextA=x.Ordered[(i+1)%x.Ordered.Count];var nextB=y.Ordered[(i+1)%y.Ordered.Count];
                        var p=e.EvaluateExactEndpoint(er.end);var q=nextA.EvaluateExactEndpoint(Range(nextA).start);
                        var s=f.EvaluateExactEndpoint(fr.end);var t=nextB.EvaluateExactEndpoint(Range(nextB).start);
                        r.ConnectorPairs++;
                        if(p.Equals(s) && q.Equals(t))continue;
                        var direction=StableDirection(Scale(q-p));if(direction.Equals(default(ExactUv)))direction=StableDirection(Scale(t-s));
                        var points=new[]{p,q,s,t}.Select(Scale).ToArray();
                        var rawOrigin=Scale(p);var origin=ExactUv.From(rawOrigin.U.Enclose().Lo,rawOrigin.V.Enclose().Lo);
                        r.PendingStage="connector "+l+"/"+i;
                        var connectorCell=Cell(origin,direction,d=>{
                            var values=points.Select(v=>ExactPlane.Dot(v-origin,d)).ToArray();
                            return new BoundInterval(values.Min().Enclose().Lo,values.Max().Enclose().Hi);
                        });connectorCell.Vertices=connectorCell.Vertices.Select(Unscale).ToArray();lastUnwitnessedVertices=connectorCell.Vertices;Accept(connectorCell);
                    }
                }
                r.ScaledChartDistanceUpper=distance;
                r.ReferenceMaterialUpperMm=(BoundInterval.Exact(r.SupportDisplacementUpperMm.Value)+BoundInterval.Exact(lipschitz)*BoundInterval.Exact(distance)).Hi;
                r.Complete=true;
                r.PendingStage=null;r.UnwitnessedCell=null;
            }
            catch(BoundUnavailable e)
            {
                if(lastUnwitnessedVertices!=null)r.UnwitnessedCell=Points(lastUnwitnessedVertices);
                r.Reason=e.Message;
            }
            r.Work=work.Value;return r;
        }
        internal static BoundInterval Project(Geom2d_Curve curve,double first,double last,ExactUv origin,ExactUv d)
            =>new CorridorProjection(new ReferenceWork(4194304)).Project(ManagedPcurve.Capture(curve),first,last,origin,d);
        private sealed class CorridorProjection
        {
            private sealed class Cached
            {
                internal ExactSplineHull Hull;
                internal double First=double.NaN,Last=double.NaN;
                internal ExactUv[] Points;
            }
            private readonly Dictionary<ManagedPcurve,Cached> cache=new Dictionary<ManagedPcurve,Cached>();
            private readonly ReferenceWork work;
            internal CorridorProjection(ReferenceWork work){this.work=work;}
            internal BoundInterval Project(ManagedPcurve curve,double first,double last,ExactUv origin,ExactUv d)
            {
                double lo=Math.Min(first,last),hi=Math.Max(first,last);
                if(curve==null || (curve.Kind!=ManagedPcurveKind.Bezier && curve.Kind!=ManagedPcurveKind.BSpline))
                    return DirectionalBounds.Pcurve(curve,new BoundInterval(lo,hi),(-ExactPlane.Dot(origin,d)).Enclose(),d.U.Enclose(),d.V.Enclose(),refineSpline:false);
                if(!cache.TryGetValue(curve,out var entry))
                {entry=new Cached{Hull=new ExactSplineHull(curve.RequireControlNet())};cache.Add(curve,entry);}
                if(!entry.First.Equals(lo) || !entry.Last.Equals(hi))
                {
                    var spans=new Stack<(double first,double last)>();spans.Push((lo,hi));var points=new List<ExactUv>();
                    while(spans.Count>0)
                    {
                        work.Charge();var span=spans.Pop();var knot=entry.Hull.InteriorKnot(span.first,span.last);
                        if(knot.HasValue){spans.Push((span.first,knot.Value));spans.Push((knot.Value,span.last));}
                        else points.AddRange(entry.Hull.Controls(span.first,span.last,work));
                        if(points.Count>65536 || spans.Count>4096)throw new BoundUnavailable("Homotopy restricted hull coverage guard.");
                    }
                    if(points.Count==0)throw new BoundUnavailable("Homotopy restricted hull is empty.");
                    entry.Points=points.ToArray();entry.First=lo;entry.Last=hi;
                }
                // Full positive rational Bezier span hulls, including every
                // internal knot. Cache only coefficients, never sampled values.
                work.Charge(entry.Points.Length);
                var values=entry.Points.Select(p=>ExactPlane.Dot(p-origin,d)).ToArray();
                return new BoundInterval(values.Min().Enclose().Lo,values.Max().Enclose().Hi);
            }
        }
        private static ExactUv Anchor(ManagedPcurve curve,double t)
        {
            var range=BoundInterval.Exact(t);var zero=BoundInterval.Exact(0);var one=BoundInterval.Exact(1);
            var u=DirectionalBounds.Pcurve(curve,range,zero,one,zero,refineSpline:false);
            var v=DirectionalBounds.Pcurve(curve,range,zero,zero,one,refineSpline:false);
            return ExactUv.From(u.Lo,v.Lo);
        }
        private static ExactUv StableDirection(ExactUv direction)
        {
            double u=direction.U.Enclose().Lo,v=direction.V.Enclose().Lo,size=Math.Max(Math.Abs(u),Math.Abs(v));
            return size==0?default:ExactUv.From(u/size,v/size);
        }
        private static ReferenceCell Cell(ExactUv origin,ExactUv direction,Func<ExactUv,BoundInterval> project)
        {
            if(direction.Equals(default(ExactUv)))direction=ExactUv.From(1,0);
            var normal=new ExactUv(-direction.V,direction.U);var length=ExactPlane.Dot(direction,direction);
            var x=project(direction);var y=project(normal);
            ExactUv P(double u,double v)=>origin+(direction*ExactRational.From(u)+normal*ExactRational.From(v))*(ExactPlane.One/length);
            return new ReferenceCell{Vertices=new[]{P(x.Lo,y.Lo),P(x.Hi,y.Lo),P(x.Hi,y.Hi),P(x.Lo,y.Hi)}};
        }
        private static (ReferenceSegment segment,int winding,double distance) Witness(ReferenceCell cell,ReferenceWinding winding,ReferenceWork work,double target,double scaleU,double scaleV)
        {
            var ku=ExactRational.From(scaleU);var kv=ExactRational.From(scaleV);
            ExactUv Scale(ExactUv p)=>new ExactUv(p.U*ku,p.V*kv);
            ExactUv Unscale(ExactUv p)=>new ExactUv(p.U/ku,p.V/kv);
            var scaled=new ReferenceCell{Vertices=cell.Vertices.Select(Scale).ToArray()};
            var v=scaled.Vertices;double best=double.PositiveInfinity;ReferenceSegment found=default;int number=0;
            IEnumerable<ReferenceSegment> Candidates()
            {
            var center=v.Aggregate(default(ExactUv),(sum,p)=>sum+p)*(ExactPlane.One/ExactRational.From(v.Length));
            if(ExactPlane.DistanceUpper(scaled,new ReferenceSegment(center,center))<=target)
                foreach(double scale in new[]{target*0.125,target*0.03125,Math.ScaleB(1,-32),Math.ScaleB(1,-40)})
                foreach(int du in new[]{0,1,-1})foreach(int dv in new[]{0,1,-1})
                {var p=center+ExactUv.From(du,dv)*ExactRational.From(scale);yield return new ReferenceSegment(p,p);}
            foreach(int side in new[]{0,1})
            {
                var a=v[0];var d=v[side==0?1:3]-a;var normal=v[side==0?3:1]-a;
                var size=ExactPlane.Max(ExactPlane.Sign(d.U)<0?-d.U:d.U,ExactPlane.Sign(d.V)<0?-d.V:d.V);
                if(!size.IsZero)
                {
                    var shrink=ExactPlane.Min(ExactRational.From(0.25),ExactRational.From(target*0.125)/size);
                    var perpendicular=new ExactUv(-d.V,d.U)*(ExactPlane.One/size);
                    foreach(double offset in new[]{0.25,-0.25,0.5,-0.5,0.125,-0.125})
                    {
                        var shift=normal*(ExactPlane.One/ExactPlane.Two)+perpendicular*ExactRational.From(target*offset);
                        yield return new ReferenceSegment(a+d*shrink+shift,a+d*(ExactPlane.One-shrink)+shift);
                    }
                }
                foreach(double offset in new[]{2,-1,1.5,3,-2,5,-3,-5,0.5,-0.5,0,1})
                foreach(int contraction in new[]{24,12,4})
                {
                    var shrink=ExactRational.From(Math.ScaleB(1,-contraction));var shift=normal*ExactRational.From(offset);
                    var segment=new ReferenceSegment(a+d*shrink+shift,a+d*(ExactPlane.One-shrink)+shift);
                    yield return segment;
                }
            }
            }
            foreach(var scaledSegment in Candidates())
            {
                    var segment=new ReferenceSegment(Unscale(scaledSegment.A),Unscale(scaledSegment.B));
                    work.Charge();
                    double distance=ExactPlane.DistanceUpper(scaled,scaledSegment);if(distance>=best || distance>target)continue;
                    long before=work.Value;
                    try
                    {
                        // An exterior midpoint rejects this search candidate.
                        // Acceptance still requires the full segment certificate.
                        var midpoint=(segment.A+segment.B)*(ExactPlane.One/ExactPlane.Two);
                        int atMidpoint=winding.Certify(new ReferenceSegment(midpoint,midpoint));if(atMidpoint==0)continue;
                        if(!segment.A.Equals(segment.B) && (winding.Certify(new ReferenceSegment(segment.A,segment.A))==0
                            || winding.Certify(new ReferenceSegment(segment.B,segment.B))==0))continue;
                        // For a point this already is the full certificate.
                        // Endpoint classifiers only reject candidates early.
                        // The complete segment still needs trace separation.
                        int n=segment.A.Equals(segment.B)?atMidpoint:winding.Certify(segment);
                        if(n==0)continue;best=distance;found=segment;number=n;
                        if(best<=target)return(found,number,best);
                    }
                    catch(BoundUnavailable e)
                    {
                        if(Trace.Listeners.Count>1 && work.Value-before>8192)Trace.WriteLine("Witness rejected work="+(work.Value-before)+" distance="+distance+" reason="+e.Message);
                        if(work.Exhausted)throw;
                    }
            }
            if(!double.IsFinite(best))throw new BoundUnavailable("Homotopy has no complete nonzero-winding material witness; empty/cancelled domains are not accepted.");
            return(found,number,best);
        }
    }
}
