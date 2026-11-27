using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Macad.Occt;
using Tube.Domain;

namespace Tube.Cad
{
    public sealed class ReferenceCellWitness
    {
        public string[][] Vertices { get; internal set; }
        public string[][] SourceSegment { get; internal set; }
        public string[][] OutputSegment { get; internal set; }
        public int SourceWinding { get; internal set; }
        public int OutputWinding { get; internal set; }
        public double SourceDistanceUpper { get; internal set; }
        public double OutputDistanceUpper { get; internal set; }
    }
    internal sealed class TrimReferenceBoundReport
    {
        public string MethodVersion => "p11g-residual-reference-1";
        public string ReferenceScope => "Closed nonzero-winding UV references only; excludes native adoption,3Dtrims and raw STEP transfer";
        public bool Complete { get; internal set; }
        public string Reason { get; internal set; }
        public int ResidualAtoms { get; internal set; }
        public int ResidualCells { get; internal set; }
        public int WitnessedCells { get; internal set; }
        public string[][] UnwitnessedCell { get; internal set; }
        public double? UvDistanceUpper { get; internal set; }
        public double? SupportDisplacementUpperMm { get; internal set; }
        public double? SourceLipschitzUpper { get; internal set; }
        public double? OutputLipschitzUpper { get; internal set; }
        public double? ReferenceMaterialUpperMm { get; internal set; }
        public double? NativeReferenceCostUpperMm => null;
        public bool GeometryCertified => false;
        public bool RepairApplied => false;
        public long Work { get; internal set; }
        public List<ReferenceCellWitness> Witnesses { get; } = new List<ReferenceCellWitness>();
    }
    internal static class TrimReferenceBounds
    {
        private sealed class WitnessResult
        {
            internal ReferenceSegment Segment;
            internal int Winding;
            internal double Distance;
        }
        private static string[][] Points(params ExactUv[] points)=>points.Select(p=>new[]{p.U.ToString(),p.V.ToString()}).ToArray();
        internal static TrimReferenceBoundReport Compare(TopoDS_Face source,TopoDS_Face output,StationedTransform transform)
        {
            var report=new TrimReferenceBoundReport();var work=new ReferenceWork();
            try
            {
                if(source.Orientation()!=output.Orientation())throw new BoundUnavailable("Bounded reference face orientation differs.");
                using var al=new TopLoc_Location();using var bl=new TopLoc_Location();
                using var a=BRep_Tool.Surface(source,al);using var b=BRep_Tool.Surface(output,bl);
                if(!al.IsIdentity() || !bl.IsIdentity())throw new BoundUnavailable("Bounded reference support placement unaudited.");
                using var at=new FaceTrims(source,a);using var bt=new FaceTrims(output,b);
                var aa=TrimReferenceCycles.Read(source,at,ref work.Value);var bb=TrimReferenceCycles.Read(output,bt,ref work.Value);
                var rolesA=aa.Select(l=>(l.Outer,l.Orientation)).OrderBy(x=>x.Outer).ThenBy(x=>x.Orientation);
                var rolesB=bb.Select(l=>(l.Outer,l.Orientation)).OrderBy(x=>x.Outer).ThenBy(x=>x.Orientation);
                if(!rolesA.SequenceEqual(rolesB))throw new BoundUnavailable("Reference loop role/orientation coverage differs.");
                var allA=new TrimReferenceCycles.Loop();var allB=new TrimReferenceCycles.Loop();
                allA.Arcs.AddRange(aa.SelectMany(l=>l.Arcs));allB.Arcs.AddRange(bb.SelectMany(l=>l.Arcs));
                TrimReferenceCycles.RequireSameNonlinear(allA,allB,ref work.Value);
                var residual=ExactPolygonResidual.Reduce(aa.SelectMany(l=>l.Lines).Select(e=>new ReferenceSegment(e.A,e.B))
                    .Concat(bb.SelectMany(l=>l.Lines).Select(e=>new ReferenceSegment(e.A,e.B,-1))),work);
                var cells=ExactPolygonResidual.Cells(residual,work);report.ResidualAtoms=residual.Count;report.ResidualCells=cells.Count;
                double distance=0;
                if(cells.Count>0)
                {
                    var wa=new ReferenceWinding(aa,work);var wb=new ReferenceWinding(bb,work);
                    foreach(var cell in cells)
                    {
                        report.UnwitnessedCell=Points(cell.Vertices);
                        var da=Witness(cell,wa,work);var db=Witness(cell,wb,work);
                        report.Witnesses.Add(new ReferenceCellWitness { Vertices=Points(cell.Vertices),
                            SourceSegment=Points(da.Segment.A,da.Segment.B),OutputSegment=Points(db.Segment.A,db.Segment.B),
                            SourceWinding=da.Winding,OutputWinding=db.Winding,SourceDistanceUpper=da.Distance,OutputDistanceUpper=db.Distance });
                        distance=Math.Max(distance,Math.Max(da.Distance,db.Distance));report.WitnessedCells++;report.UnwitnessedCell=null;
                    }
                }
                report.UvDistanceUpper=distance;
                var pose=new BoundPose(transform);
                report.SupportDisplacementUpperMm=RepresentationBounds.Surface(a,b,UvEnclosure.Hull(at.Box,bt.Box),pose);
                report.SourceLipschitzUpper=Lipschitz(a,pose);report.OutputLipschitzUpper=Lipschitz(b,null);
                var upper=BoundInterval.Exact(report.SupportDisplacementUpperMm.Value)
                    +BoundInterval.Exact(distance)*BoundInterval.Exact(Math.Max(report.SourceLipschitzUpper.Value,report.OutputLipschitzUpper.Value));
                report.ReferenceMaterialUpperMm=upper.Hi;report.Complete=true;
            }
            catch(BoundUnavailable e){report.Reason=e.Message;}
            report.Work=work.Value;return report;
        }
        // Operator norm is bounded by the Frobenius norm of the two derivative
        // columns, using stored axis coefficients and the actual nominal pose.
        internal static double Lipschitz(Geom_Surface surface,BoundPose pose)
        {
            BoundVector Map(Dir d)=>pose==null?BoundVector.From(d):pose.Vector(BoundVector.From(d));
            BoundInterval squared;
            if(surface is Geom_Plane plane)
            {
                var p=plane.Position();squared=Map(p.XDirection).Norm.Square()+Map(p.YDirection).Norm.Square();
            }
            else if(surface is Geom_CylindricalSurface cylinder)
            {
                var p=cylinder.Position();
                // ||-r X sin(u)+r Y cos(u)|| <= r sqrt(||X||^2+||Y||^2).
                var radial=(Map(p.XDirection).Norm.Square()+Map(p.YDirection).Norm.Square())*BoundInterval.Exact(cylinder.Radius()).Square();
                squared=radial+Map(p.Direction).Norm.Square();
            }
            else throw new BoundUnavailable("Residual reference Lipschitz supports identity-placed plane/cylinder only.");
            return new BoundInterval(Math.Max(0,squared.Lo),squared.Hi).Sqrt().Hi;
        }
        internal static TrimReferenceBoundReport Compare(ManagedFaceSnapshot source,ManagedFaceSnapshot output,StationedTransform transform,CancellationToken cancellation=default)
        {
            var report=new TrimReferenceBoundReport();var work=new ReferenceWork(1048576,0,cancellation);
            try
            {
                if(source.Orientation!=output.Orientation)throw new BoundUnavailable("Bounded reference face orientation differs.");
                if(!source.HasIdentitySurface || !output.HasIdentitySurface)throw new BoundUnavailable("Bounded reference support placement unaudited.");
                var at=source.RequireTrims();var bt=output.RequireTrims();
                var aa=TrimReferenceCycles.Read(source,at,ref work.Value);var bb=TrimReferenceCycles.Read(output,bt,ref work.Value);
                var rolesA=aa.Select(l=>(l.Outer,l.Orientation)).OrderBy(x=>x.Outer).ThenBy(x=>x.Orientation);
                var rolesB=bb.Select(l=>(l.Outer,l.Orientation)).OrderBy(x=>x.Outer).ThenBy(x=>x.Orientation);
                if(!rolesA.SequenceEqual(rolesB))throw new BoundUnavailable("Reference loop role/orientation coverage differs.");
                var allA=new TrimReferenceCycles.ManagedLoop();var allB=new TrimReferenceCycles.ManagedLoop();
                allA.Arcs.AddRange(aa.SelectMany(l=>l.Arcs));allB.Arcs.AddRange(bb.SelectMany(l=>l.Arcs));
                TrimReferenceCycles.RequireSameNonlinear(allA,allB,ref work.Value);
                var residual=ExactPolygonResidual.Reduce(aa.SelectMany(l=>l.Lines).Select(e=>new ReferenceSegment(e.A,e.B))
                    .Concat(bb.SelectMany(l=>l.Lines).Select(e=>new ReferenceSegment(e.A,e.B,-1))),work);
                var cells=ExactPolygonResidual.Cells(residual,work);report.ResidualAtoms=residual.Count;report.ResidualCells=cells.Count;
                double distance=0;
                if(cells.Count>0)
                {
                    var wa=new ReferenceWinding(aa,work);var wb=new ReferenceWinding(bb,work);
                    foreach(var cell in cells)
                    {
                        report.UnwitnessedCell=Points(cell.Vertices);
                        var da=Witness(cell,wa,work);var db=Witness(cell,wb,work);
                        report.Witnesses.Add(new ReferenceCellWitness { Vertices=Points(cell.Vertices),
                            SourceSegment=Points(da.Segment.A,da.Segment.B),OutputSegment=Points(db.Segment.A,db.Segment.B),
                            SourceWinding=da.Winding,OutputWinding=db.Winding,SourceDistanceUpper=da.Distance,OutputDistanceUpper=db.Distance });
                        distance=Math.Max(distance,Math.Max(da.Distance,db.Distance));report.WitnessedCells++;report.UnwitnessedCell=null;
                    }
                }
                report.UvDistanceUpper=distance;
                var pose=new BoundPose(transform);
                report.SupportDisplacementUpperMm=RepresentationBounds.Surface(source.Surface,output.Surface,UvEnclosure.Hull(at.Box,bt.Box),pose);
                report.SourceLipschitzUpper=Lipschitz(source.Surface,pose);report.OutputLipschitzUpper=Lipschitz(output.Surface,null);
                var upper=BoundInterval.Exact(report.SupportDisplacementUpperMm.Value)
                    +BoundInterval.Exact(distance)*BoundInterval.Exact(Math.Max(report.SourceLipschitzUpper.Value,report.OutputLipschitzUpper.Value));
                report.ReferenceMaterialUpperMm=upper.Hi;report.Complete=true;
            }
            catch(BoundUnavailable e){report.Reason=e.Message;}
            report.Work=work.Value;return report;
        }
        internal static double Lipschitz(ManagedSurface surface,BoundPose pose)
        {
            BoundVector Map(Dir d)=>pose==null?BoundVector.From(d):pose.Vector(BoundVector.From(d));
            BoundInterval squared;
            if(surface.Kind==ManagedSurfaceKind.Plane)
            {
                var p=surface.Position;squared=Map(p.XDirection).Norm.Square()+Map(p.YDirection).Norm.Square();
            }
            else if(surface.Kind==ManagedSurfaceKind.Cylinder)
            {
                var p=surface.Position;
                var radial=(Map(p.XDirection).Norm.Square()+Map(p.YDirection).Norm.Square())*BoundInterval.Exact(surface.Radius).Square();
                squared=radial+Map(p.Direction).Norm.Square();
            }
            else throw new BoundUnavailable("Residual reference Lipschitz supports identity-placed plane/cylinder only.");
            return new BoundInterval(Math.Max(0,squared.Lo),squared.Hi).Sqrt().Hi;
        }
        private static WitnessResult Witness(ReferenceCell cell,ReferenceWinding winding,ReferenceWork work)
        {
            double best=double.PositiveInfinity;
            WitnessResult result=null;
            int zero=0,rejected=0;string reason=null;
            foreach(var segment in Candidates(cell))
            {
                work.Charge();double distance=ExactPlane.DistanceUpper(cell,segment);
                if(distance>=best)continue;
                try
                {
                    int number=winding.Certify(segment);
                    if(number!=0){best=distance;result=new WitnessResult{Segment=segment,Winding=number,Distance=distance};}else zero++;
                }
                catch(BoundUnavailable e){if(work.Value>1048576)throw;rejected++;reason=e.Message;}
                // Search budget/tightness only: every returned candidate still
                // carries its independent full-segment winding certificate.
                if(best<=1e-7)return result;
            }
            if(!double.IsFinite(best))throw new BoundUnavailable("No complete nonzero-winding material segment witness; cancellation/empty domains are not inferred safe. Exterior="+zero+"; rejected="+rejected+"; last="+reason);
            return result;
        }
        private static IEnumerable<ReferenceSegment> Candidates(ReferenceCell cell)
        {
            var half=ExactPlane.One/ExactPlane.Two;
            var vertices=cell.Vertices;
            var center=vertices.Aggregate(default(ExactUv),(sum,p)=>sum+p)*(ExactPlane.One/ExactRational.From(vertices.Length));
            // A tiny cell at the intersection of two traces may require a
            // diagonal move into material; normals to a single edge cannot
            // reach it. A point is a valid degenerate material segment.
            IEnumerable<ReferenceSegment> Points()
            {
                foreach(int exponent in new[]{-32,-28,-24,-20,-16})
                foreach(int du in new[]{0,1,-1})foreach(int dv in new[]{0,1,-1})
                {
                    if(du==0 && dv==0)continue;
                    var point=center+ExactUv.From(du,dv)*ExactRational.From(Math.ScaleB(1,exponent));
                    yield return new ReferenceSegment(point,point);
                }
                yield return new ReferenceSegment(center,center);
            }
            bool tiny=ExactPlane.DistanceUpper(cell,new ReferenceSegment(center,center))<=1e-7;
            if(tiny)foreach(var point in Points())yield return point;
            var bases=new List<ReferenceSegment>();
            for(int i=0;i<vertices.Length;i++)for(int j=0;j<i;j++)bases.Add(new ReferenceSegment(vertices[j],vertices[i]));
            bases.Add(new ReferenceSegment((vertices[0]+vertices[3])*half,(vertices[1]+vertices[2])*half));
            bases.Add(new ReferenceSegment((vertices[0]+vertices[1])*half,(vertices[3]+vertices[2])*half));
            foreach(var edge in bases.OrderByDescending(e=>ExactPlane.Dot(e.Delta,e.Delta)))
            {
                var d=edge.Delta;var size=ExactPlane.Max(Abs(d.U),Abs(d.V));if(size.IsZero)continue;
                var normal=new ExactUv(-d.V,d.U)*(ExactPlane.One/size);
                var step=ExactPlane.Max(ExactPlane.One,size)*ExactRational.From(Math.ScaleB(1,-32));
                foreach(int contraction in new[]{40,28,20,12})
                {
                    var shrink=ExactRational.From(Math.ScaleB(1,-contraction));var a=edge.A+d*shrink;var b=edge.B-d*shrink;
                    foreach(int offset in new[]{0,1,-1,2,-2,4,-4,16,-16,256,-256})
                    {
                        var shift=normal*(step*ExactRational.From(offset));yield return new ReferenceSegment(a+shift,b+shift);
                    }
                }
            if(!tiny)foreach(var point in Points())yield return point;
            }
        }
        private static ExactRational Abs(ExactRational x)=>ExactPlane.Sign(x)<0?-x:x;
    }
}
