using System;
using System.Collections.Generic;

namespace Tube.Cad
{
    // Outward homogeneous B-spline blossom on one complete knot span. Exact
    // rational corners of the coefficient enclosures cover the whole curve.
    internal sealed class ExactSplineHull
    {
        private readonly ControlNet net;
        private readonly double[] knots;
        internal ExactSplineHull(ControlNet net)
        {
            this.net=net;int p=net.UDegree;
            if(p<1 || p>25 || net.Nu>4096)throw new BoundUnavailable("Exact spline hull degree/pole guard.");
            if(net.CachedUFlatKnots!=null)
            {
                knots=net.CachedUFlatKnots;
            }
            else
            {
                var flat=new List<double>(net.Nu+p+1);
                if(net.UKnots==null)
                {for(int i=0;i<=p;i++)flat.Add(0);for(int i=0;i<=p;i++)flat.Add(1);}
                else
                {
                    if(net.UKnots.Length!=net.UMults.Length || net.UMults[0]!=p+1 || net.UMults[net.UMults.Length-1]!=p+1)
                        throw new BoundUnavailable("Exact spline hull requires clamped knots.");
                    for(int i=0;i<net.UKnots.Length;i++)
                    {
                        if(!double.IsFinite(net.UKnots[i]) || i>0 && net.UKnots[i]<=net.UKnots[i-1] || net.UMults[i]<1 || net.UMults[i]>(i==0 || i==net.UKnots.Length-1?p+1:p))
                            throw new BoundUnavailable("Exact spline hull knot vector invalid.");
                        for(int j=0;j<net.UMults[i];j++)flat.Add(net.UKnots[i]);
                    }
                }
                if(flat.Count!=net.Nu+p+1 || !flat[p].Equals(net.U0) || !flat[net.Nu].Equals(net.U1))
                    throw new BoundUnavailable("Exact spline hull natural domain mismatch.");
                knots=flat.ToArray();
            }
            for(int i=0;i<net.Nu;i++)if(!double.IsFinite(net.Weights[i,0]) || net.Weights[i,0]<=0)
                throw new BoundUnavailable("Exact spline hull requires positive finite weights.");
        }
        internal double? InteriorKnot(double first,double last)
        {
            if(first<net.U0 || last>net.U1 || first>last)throw new BoundUnavailable("Exact spline hull restriction outside natural domain.");
            // A true knot split avoids repeated bisection around near-end knots.
            double middle=first+(last-first)*0.5;double? best=null;
            foreach(double knot in knots)if(knot>first && knot<last && (!best.HasValue || Math.Abs(knot-middle)<Math.Abs(best.Value-middle)))best=knot;
            return best;
        }
        internal ExactUv[] Controls(double first,double last,ReferenceWork work)
        {
            if(InteriorKnot(first,last).HasValue)return null;
            int p=net.UDegree,span=p;
            while(span<net.Nu && !(knots[span]<=first && last<=knots[span+1] && knots[span]<knots[span+1]))span++;
            if(span>=net.Nu)throw new BoundUnavailable("Exact spline hull restriction span missing.");
            var result=new List<ExactUv>();var one=BoundInterval.Exact(1);
            var origin=BoundVector.From(net.Poles[span-p,0]);
            double minWeight=double.PositiveInfinity,maxWeight=0;
            for(int j=0;j<=p;j++){minWeight=Math.Min(minWeight,net.Weights[span-p+j,0]);maxWeight=Math.Max(maxWeight,net.Weights[span-p+j,0]);}
            for(int k=0;k<=p;k++)
            {
                var points=new BoundVector[p+1];var weights=new BoundInterval[p+1];
                for(int j=0;j<=p;j++)
                {
                    int i=span-p+j;weights[j]=BoundInterval.Exact(net.Weights[i,0]);
                    points[j]=(BoundVector.From(net.Poles[i,0])-origin)*weights[j];
                }
                for(int r=1;r<=p;r++)
                {
                    var t=BoundInterval.Exact(r<=p-k?first:last);
                    for(int j=p;j>=r;j--)
                    {
                        work.Charge();int i=span-p+j;
                        var denominator=BoundInterval.Exact(knots[i+p-r+1])-BoundInterval.Exact(knots[i]);
                        if(denominator.Lo<=0)throw new BoundUnavailable("Restricted spline hull denominator not positive.");
                        var raw=(t-BoundInterval.Exact(knots[i]))/denominator;
                        // These blossom arguments lie in the selected knot
                        // span, so every exact alpha independently belongs to [0,1].
                        var alpha=new BoundInterval(Math.Max(0,raw.Lo),Math.Min(1,raw.Hi));
                        points[j]=points[j-1]*(one-alpha)+points[j]*alpha;
                        weights[j]=weights[j-1]*(one-alpha)+weights[j]*alpha;
                    }
                }
                var weight=new BoundInterval(Math.Max(minWeight,weights[p].Lo),Math.Min(maxWeight,weights[p].Hi));
                var x=origin.X+points[p].X/weight;var y=origin.Y+points[p].Y/weight;
                result.Add(ExactUv.From(x.Lo,y.Lo));result.Add(ExactUv.From(x.Hi,y.Lo));result.Add(ExactUv.From(x.Hi,y.Hi));result.Add(ExactUv.From(x.Lo,y.Hi));
            }
            return result.ToArray();
        }
    }
}
