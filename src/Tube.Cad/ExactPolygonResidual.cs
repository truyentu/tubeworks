using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;

namespace Tube.Cad
{
    internal sealed class ReferenceWork
    {
        internal long Value;
        internal long Limit{get;}
        internal double TimeLimitSeconds{get;}
        internal CancellationToken Cancellation{get;}
        private readonly Stopwatch elapsed=Stopwatch.StartNew();
        internal bool Exhausted=>Value>Limit || TimeLimitSeconds>0 && elapsed.Elapsed.TotalSeconds>TimeLimitSeconds;
        internal ReferenceWork(long limit=1048576,double timeLimitSeconds=0,CancellationToken cancellation=default)
        {if(limit<1 || limit>16777216 || !double.IsFinite(timeLimitSeconds) || timeLimitSeconds<0)throw new ArgumentOutOfRangeException(nameof(limit));Limit=limit;TimeLimitSeconds=timeLimitSeconds;Cancellation=cancellation;}
        internal void Charge(long count=1)
        {
            Cancellation.ThrowIfCancellationRequested();
            if(TimeLimitSeconds>0 && elapsed.Elapsed.TotalSeconds>TimeLimitSeconds)throw new BoundUnavailable("Reference homotopy elapsed-time guard; no certificate issued.");
            if(Limit==1048576){TrimReferenceCycles.Charge(ref Value,count);return;}
            Value+=count;if(Value>Limit)throw new BoundUnavailable("Reference homotopy comparison work guard.");
        }
    }
    internal readonly struct ReferenceSegment
    {
        internal readonly ExactUv A,B;
        internal readonly int Weight;
        internal ReferenceSegment(ExactUv a,ExactUv b,int weight=1) { A=a;B=b;Weight=weight; }
        internal ExactUv Delta => B-A;
    }
    internal sealed class ReferenceCell
    {
        internal ExactUv[] Vertices;
        internal int Winding;
    }
    internal static class ExactPlane
    {
        internal static readonly ExactRational One=ExactRational.From(1), Two=ExactRational.From(2);
        internal static int Sign(ExactRational x)=>x.CompareTo(default);
        internal static ExactRational Dot(ExactUv a,ExactUv b)=>a.U*b.U+a.V*b.V;
        internal static ExactRational Min(ExactRational a,ExactRational b)=>a.CompareTo(b)<0?a:b;
        internal static ExactRational Max(ExactRational a,ExactRational b)=>a.CompareTo(b)>0?a:b;
        internal static bool Between(ExactRational x,ExactRational a,ExactRational b)=>x.CompareTo(Min(a,b))>=0 && x.CompareTo(Max(a,b))<=0;
        internal static bool On(ReferenceSegment s,ExactUv p)=>s.Delta.Cross(p-s.A).IsZero && Between(p.U,s.A.U,s.B.U) && Between(p.V,s.A.V,s.B.V);
        internal static bool Intersect(ReferenceSegment a,ReferenceSegment b)
        {
            var da=a.Delta;var db=b.Delta;
            int p=Sign(da.Cross(b.A-a.A)),q=Sign(da.Cross(b.B-a.A));
            int r=Sign(db.Cross(a.A-b.A)),s=Sign(db.Cross(a.B-b.A));
            return p*q<0 && r*s<0 || p==0 && On(a,b.A) || q==0 && On(a,b.B) || r==0 && On(b,a.A) || s==0 && On(b,a.B);
        }
        internal static int Winding(ReferenceSegment e,ExactUv p)
        {
            if(On(e,p)) throw new BoundUnavailable("Winding witness lies on a reference trace.");
            int side=Sign(e.Delta.Cross(p-e.A));
            if(e.A.V.CompareTo(p.V)<=0 && e.B.V.CompareTo(p.V)>0 && side>0)return e.Weight;
            if(e.A.V.CompareTo(p.V)>0 && e.B.V.CompareTo(p.V)<=0 && side<0)return -e.Weight;
            return 0;
        }
        internal static double DistanceUpper(ReferenceCell cell,ReferenceSegment s)
        {
            var length=Dot(s.Delta,s.Delta); ExactRational squared=default;
            foreach(var p in cell.Vertices)
            {
                var t=length.IsZero?default:Dot(p-s.A,s.Delta)/length;
                t=Max(default,Min(One,t)); var residual=p-(s.A+s.Delta*t);
                squared=Max(squared,Dot(residual,residual));
            }
            return squared.Enclose().Sqrt().Hi;
        }
    }
    // Exact planar current reduction and a finite closed cover of its nonzero winding set.
    internal static class ExactPolygonResidual
    {
        internal static List<ReferenceSegment> Reduce(IEnumerable<ReferenceSegment> input,ReferenceWork work)
        {
            var pending=input.Where(e=>!e.A.Equals(e.B) && e.Weight!=0).ToList();var result=new List<ReferenceSegment>();
            if(pending.Count>8192)throw new BoundUnavailable("Residual input segment guard.");
            while(pending.Count>0)
            {
                var seed=pending[0];work.Charge(pending.Count);
                var group=pending.Where(e=>seed.Delta.Cross(e.Delta).IsZero && seed.Delta.Cross(e.A-seed.A).IsZero).ToArray();
                bool u=!seed.Delta.U.IsZero;ExactRational Q(ExactUv p)=>u?p.U:p.V;
                ExactUv P(ExactRational t)=>seed.A+seed.Delta*((t-Q(seed.A))/(Q(seed.B)-Q(seed.A)));
                var ends=group.SelectMany(e=>new[]{Q(e.A),Q(e.B)}).Distinct().OrderBy(x=>x).ToArray();
                for(int k=1;k<ends.Length;k++)
                {
                    work.Charge(group.Length);int signed=0;
                    foreach(var e in group)if(ExactPlane.Min(Q(e.A),Q(e.B)).CompareTo(ends[k-1])<=0 && ExactPlane.Max(Q(e.A),Q(e.B)).CompareTo(ends[k])>=0)
                        signed+=ExactPlane.Sign(Q(e.B)-Q(e.A))*e.Weight;
                    if(signed!=0)result.Add(new ReferenceSegment(P(ends[k-1]),P(ends[k]),signed));
                    if(result.Count>1024)throw new BoundUnavailable("Residual atom guard.");
                }
                foreach(var e in group)pending.Remove(e);
            }
            var divergence=new Dictionary<ExactUv,int>();
            void Add(ExactUv p,int delta)=>divergence[p]=(divergence.TryGetValue(p,out var n)?n:0)+delta;
            foreach(var e in result){Add(e.A,e.Weight);Add(e.B,-e.Weight);}
            if(divergence.Values.Any(v=>v!=0))throw new BoundUnavailable("Residual current has nonzero exact vertex divergence.");
            return result;
        }
        private static ExactRational Y(ReferenceSegment s,ExactRational x)=>s.A.V+(x-s.A.U)*s.Delta.V/s.Delta.U;
        internal static List<ReferenceCell> Cells(IReadOnlyList<ReferenceSegment> edges,ReferenceWork work)
        {
            var events=new HashSet<ExactRational>(edges.SelectMany(e=>new[]{e.A.U,e.B.U}));
            for(int i=0;i<edges.Count;i++)for(int j=0;j<i;j++)
            {
                work.Charge();var a=edges[i];var b=edges[j];var d=a.Delta.Cross(b.Delta);
                if(d.IsZero)continue;
                var t=(b.A-a.A).Cross(b.Delta)/d;var s=(b.A-a.A).Cross(a.Delta)/d;
                if(ExactPlane.Between(t,default,ExactPlane.One) && ExactPlane.Between(s,default,ExactPlane.One))events.Add((a.A+a.Delta*t).U);
                if(events.Count>16384)throw new BoundUnavailable("Residual slab event guard.");
            }
            var xs=events.OrderBy(x=>x).ToArray();var result=new List<ReferenceCell>();
            for(int k=1;k<xs.Length;k++)
            {
                var lo=xs[k-1];var hi=xs[k];var mid=(lo+hi)/ExactPlane.Two;work.Charge(edges.Count);
                var active=edges.Where(e=>!e.Delta.U.IsZero && ExactPlane.Min(e.A.U,e.B.U).CompareTo(mid)<0 && ExactPlane.Max(e.A.U,e.B.U).CompareTo(mid)>0)
                    .GroupBy(e=>Y(e,mid)).OrderBy(g=>g.Key).ToArray();
                int winding=0;
                for(int j=0;j<active.Length;j++)
                {
                    work.Charge(active[j].Count());winding+=active[j].Sum(e=>ExactPlane.Sign(e.Delta.U)*e.Weight);
                    if(j+1==active.Length){if(winding!=0)throw new BoundUnavailable("Residual slab does not return to exterior winding zero.");break;}
                    if(winding==0)continue;
                    var lower=active[j].First();var upper=active[j+1].First();
                    var a=Y(lower,lo);var b=Y(lower,hi);var c=Y(upper,hi);var d=Y(upper,lo);
                    if(a.CompareTo(d)>0 || b.CompareTo(c)>0)throw new BoundUnavailable("Unsplit residual edge-order crossing.");
                    result.Add(new ReferenceCell{Vertices=new[]{new ExactUv(lo,a),new ExactUv(hi,b),new ExactUv(hi,c),new ExactUv(lo,d)},Winding=winding});
                    if(result.Count>8192)throw new BoundUnavailable("Residual cell guard.");
                }
            }
            return result;
        }
    }
}
