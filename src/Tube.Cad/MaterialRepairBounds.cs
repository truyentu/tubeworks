using System;
using System.Collections.Generic;
using System.Linq;

namespace Tube.Cad
{
    internal sealed class RepairPolygon
    {
        internal bool Outer { get; }
        internal ExactUv[] Points { get; }
        internal RepairPolygon(bool outer, IEnumerable<ExactUv> points) { Outer=outer; Points=points.ToArray(); }
        internal ReferenceSegment[] Edges => Points.Select((p,i)=>new ReferenceSegment(p,Points[(i+1)%Points.Length])).ToArray();
    }
    public sealed class MaterialRepairBoundReport
    {
        public bool Complete { get; internal set; }
        public string Reason { get; internal set; }
        public double? UvUpper { get; internal set; }
        public int SourceHoleWitnesses { get; internal set; }
        public int OutputHoleWitnesses { get; internal set; }
        public string[][] SourceMaterialWitnesses { get; internal set; } = Array.Empty<string[]>();
        public string[][] OutputMaterialWitnesses { get; internal set; } = Array.Empty<string[]>();
        public string[][] SourceVoidWitnesses { get; internal set; } = Array.Empty<string[]>();
        public string[][] OutputVoidWitnesses { get; internal set; } = Array.Empty<string[]>();
        public IReadOnlyList<RepairPolygonEvidence> SourcePolygons { get; internal set; }
        public IReadOnlyList<RepairPolygonEvidence> OutputPolygons { get; internal set; }
        public double HoleCorrespondenceUvUpper { get; internal set; }
        public long Work { get; internal set; }
        public List<ReferenceCellWitness> Witnesses { get; } = new List<ReferenceCellWitness>();
    }
    public sealed class RepairPolygonEvidence
    {
        public bool Outer {get;}
        public string[][] Points {get;}
        internal RepairPolygonEvidence(RepairPolygon polygon)
        {Outer=polygon.Outer;Points=MaterialRepairBounds.Coordinates(polygon.Points);}
    }
    internal static class MaterialRepairBounds
    {
        internal static string[][] Coordinates(IEnumerable<ExactUv> points)=>points.Select(p=>new[]{p.U.ToString(),p.V.ToString()}).ToArray();
        internal static MaterialRepairBoundReport Compare(IReadOnlyList<RepairPolygon> source, IReadOnlyList<RepairPolygon> output, ReferenceWork work)
        {
            var report=new MaterialRepairBoundReport();
            try
            {
                var a=Validate(source,work); var b=Validate(output,work);
                if(source.Count!=output.Count || !source.Select(p=>p.Outer).SequenceEqual(output.Select(p=>p.Outer)))
                    throw new BoundUnavailable("Complete ordered outer/hole correspondence required.");
                report.SourceHoleWitnesses=source.Count(p=>!p.Outer);report.OutputHoleWitnesses=output.Count(p=>!p.Outer);
                report.SourceMaterialWitnesses=Coordinates(a.Interior);report.OutputMaterialWitnesses=Coordinates(b.Interior);
                report.SourceVoidWitnesses=Coordinates(a.Void);report.OutputVoidWitnesses=Coordinates(b.Void);
                report.SourcePolygons=Array.AsReadOnly(source.Select(p=>new RepairPolygonEvidence(p)).ToArray());
                report.OutputPolygons=Array.AsReadOnly(output.Select(p=>new RepairPolygonEvidence(p)).ToArray());
                double upper=Difference(a,b,work,report.Witnesses);
                // Material distance alone can hide a small hole that moves far.
                // Bound the paired void regions independently as filled polygons.
                for(int i=0;i<source.Count;i++)if(!source[i].Outer)
                {
                    var aa=new Domain(new[]{new RepairPolygon(true,source[i].Points.Reverse())},work);
                    var bb=new Domain(new[]{new RepairPolygon(true,output[i].Points.Reverse())},work);
                    double hole=Difference(aa,bb,work,report.Witnesses);
                    report.HoleCorrespondenceUvUpper=Math.Max(report.HoleCorrespondenceUvUpper,hole);upper=Math.Max(upper,hole);
                }
                report.UvUpper=upper;report.Complete=true;
            }
            catch(BoundUnavailable e){report.Reason=e.Message;}
            report.Work=work.Value;return report;
        }
        private sealed class Domain
        {
            internal readonly ReferenceSegment[] Edges;
            internal readonly ExactUv[] Interior;
            internal readonly List<ExactUv> Void=new List<ExactUv>();
            internal Domain(IEnumerable<RepairPolygon> polygons,ReferenceWork work)
            {
                Edges=polygons.SelectMany(p=>p.Edges).ToArray();
                var cells=ExactPolygonResidual.Cells(ExactPolygonResidual.Reduce(Edges,work),work);
                Interior=cells.Select(Center).Where(p=>Contains(new ReferenceSegment(p,p),work)).Take(64).ToArray();
                if(Interior.Length==0)throw new BoundUnavailable("No complete nonempty material witness.");
            }
            internal bool Contains(ReferenceSegment segment,ReferenceWork work)
            {
                int winding=0;var point=(segment.A+segment.B)*(ExactPlane.One/ExactPlane.Two);
                foreach(var edge in Edges)
                {
                    work.Charge();if(ExactPlane.Intersect(edge,segment))return false;
                    winding=checked(winding+ExactPlane.Winding(edge,point));
                }
                return winding!=0;
            }
        }
        private static ExactUv Center(ReferenceCell cell)=>cell.Vertices.Aggregate(default(ExactUv),(sum,p)=>sum+p)*(ExactPlane.One/ExactRational.From(cell.Vertices.Length));
        internal static ExactRational Area2(RepairPolygon polygon)=>polygon.Edges.Aggregate(default(ExactRational),(sum,e)=>sum+e.A.Cross(e.B));
        private static Domain Validate(IReadOnlyList<RepairPolygon> polygons,ReferenceWork work)
        {
            if(polygons==null || polygons.Count==0 || polygons.Count>256 || polygons.Count(p=>p.Outer)!=1 || polygons.Sum(p=>p.Points.Length)>4096)
                throw new BoundUnavailable("Unique complete outer boundary and bounded polygon coverage required.");
            foreach(var polygon in polygons)
            {
                var edges=polygon.Edges;
                if(edges.Length<3 || edges.Any(e=>e.A.Equals(e.B)) || ExactPlane.Sign(Area2(polygon))!=(polygon.Outer?1:-1))
                    throw new BoundUnavailable("Degenerate polygon or wrong material/void orientation.");
                for(int i=0;i<edges.Length;i++)for(int j=0;j<i;j++)
                {
                    work.Charge();bool adjacent=i==j+1 || j==0 && i==edges.Length-1;
                    if(adjacent)
                    {
                        if(edges[i].Delta.Cross(edges[j].Delta).IsZero && ExactPlane.Sign(ExactPlane.Dot(edges[i].Delta,edges[j].Delta))<0)
                            throw new BoundUnavailable("Adjacent polygon edges fold or overlap.");
                    }
                    else if(ExactPlane.Intersect(edges[i],edges[j]))throw new BoundUnavailable("Self-intersecting or repeated polygon boundary.");
                }
            }
            for(int i=0;i<polygons.Count;i++)for(int j=0;j<i;j++)foreach(var a in polygons[i].Edges)foreach(var b in polygons[j].Edges)
            {work.Charge();if(ExactPlane.Intersect(a,b))throw new BoundUnavailable("Distinct loops cross or touch; no feature proof.");}
            var outer=polygons.Single(p=>p.Outer);
            foreach(var hole in polygons.Where(p=>!p.Outer))
            {
                work.Charge(outer.Points.Length);
                if(outer.Edges.Sum(e=>ExactPlane.Winding(e,hole.Points[0]))!=1)throw new BoundUnavailable("Hole is not strictly inside the outer loop.");
                foreach(var other in polygons.Where(p=>!p.Outer && !ReferenceEquals(p,hole)))
                {work.Charge(other.Points.Length);if(other.Edges.Sum(e=>ExactPlane.Winding(e,hole.Points[0]))!=0)throw new BoundUnavailable("Nested/overlapping holes are unsupported.");}
            }
            var domain=new Domain(polygons,work);
            foreach(var hole in polygons.Where(p=>!p.Outer))
            {
                var inside=new Domain(new[]{hole},work).Interior[0];
                work.Charge(domain.Edges.Length);
                if(domain.Edges.Sum(e=>ExactPlane.Winding(e,inside))!=0)throw new BoundUnavailable("No persistent void witness for a hole.");
                domain.Void.Add(inside);
            }
            return domain;
        }
        private static double Difference(Domain a,Domain b,ReferenceWork work,List<ReferenceCellWitness> witnesses)
        {
            var residual=ExactPolygonResidual.Reduce(a.Edges.Concat(b.Edges.Select(e=>new ReferenceSegment(e.A,e.B,-1))),work);
            var cells=ExactPolygonResidual.Cells(residual,work);double upper=0;
            foreach(var cell in cells)
            {
                var x=Witness(cell,a,work);var y=Witness(cell,b,work);
                upper=Math.Max(upper,Math.Max(x.distance,y.distance));
                string[][] Points(params ExactUv[] points)=>points.Select(p=>new[]{p.U.ToString(),p.V.ToString()}).ToArray();
                witnesses.Add(new ReferenceCellWitness{Vertices=Points(cell.Vertices),SourceSegment=Points(x.segment.A,x.segment.B),OutputSegment=Points(y.segment.A,y.segment.B),
                    SourceWinding=a.Edges.Sum(e=>ExactPlane.Winding(e,(x.segment.A+x.segment.B)*(ExactPlane.One/ExactPlane.Two))),
                    OutputWinding=b.Edges.Sum(e=>ExactPlane.Winding(e,(y.segment.A+y.segment.B)*(ExactPlane.One/ExactPlane.Two))),
                    SourceDistanceUpper=x.distance,OutputDistanceUpper=y.distance});
                if(witnesses.Count>8192)throw new BoundUnavailable("Planar repair witness-cell guard.");
            }
            return upper;
        }
        private static (ReferenceSegment segment,double distance) Witness(ReferenceCell cell,Domain domain,ReferenceWork work)
        {
            double best=double.PositiveInfinity;ReferenceSegment result=default;
            var candidates=Candidates(cell).Concat(domain.Interior.Select(p=>new ReferenceSegment(p,p)));
            foreach(var segment in candidates)
            {
                work.Charge();double distance=ExactPlane.DistanceUpper(cell,segment);
                if(distance>=best || !domain.Contains(segment,work))continue;
                best=distance;result=segment;
                // Tightness is only a search heuristic; whole-segment trace
                // avoidance and exact winding above are mandatory acceptance.
                if(best<=1e-7)break;
            }
            if(!double.IsFinite(best))throw new BoundUnavailable("No complete source/output material segment witness.");
            return(result,best);
        }
        private static IEnumerable<ReferenceSegment> Candidates(ReferenceCell cell)
        {
            var p=cell.Vertices;var center=Center(cell);yield return new ReferenceSegment(center,center);
            var bases=new List<ReferenceSegment>();
            for(int i=0;i<p.Length;i++)for(int j=0;j<i;j++)bases.Add(new ReferenceSegment(p[j],p[i]));
            bases.Add(new ReferenceSegment((p[0]+p[1])*(ExactPlane.One/ExactPlane.Two),(p[2]+p[3])*(ExactPlane.One/ExactPlane.Two)));
            bases.Add(new ReferenceSegment((p[0]+p[3])*(ExactPlane.One/ExactPlane.Two),(p[1]+p[2])*(ExactPlane.One/ExactPlane.Two)));
            foreach(var edge in bases.OrderByDescending(e=>ExactPlane.Dot(e.Delta,e.Delta)))
            {
                ExactRational Abs(ExactRational x)=>ExactPlane.Sign(x)<0?-x:x;
                var size=ExactPlane.Max(Abs(edge.Delta.U),Abs(edge.Delta.V));if(size.IsZero)continue;
                var normal=new ExactUv(-edge.Delta.V,edge.Delta.U)*(ExactPlane.One/size);
                var step=ExactPlane.Max(ExactPlane.One,size)*ExactRational.From(Math.ScaleB(1,-32));
                foreach(int contraction in new[]{40,28,20,12})
                {
                    var shrink=ExactRational.From(Math.ScaleB(1,-contraction));
                    foreach(int offset in new[]{0,1,-1,2,-2,4,-4,16,-16,256,-256})
                    {var shift=normal*(step*ExactRational.From(offset));yield return new ReferenceSegment(edge.A+edge.Delta*shrink+shift,edge.B-edge.Delta*shrink+shift);}
                }
            }
        }
    }
}
