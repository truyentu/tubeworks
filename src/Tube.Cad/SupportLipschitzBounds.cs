using System;
using System.Collections.Generic;
using Macad.Occt;

namespace Tube.Cad
{
    // Complete positive rational tensor spline quotient-derivative bounds.
    // No finite differences or sampled derivatives are used.
    internal static class SupportLipschitzBounds
    {
        private static BoundInterval I(double x)=>BoundInterval.Exact(x);
        internal static double Upper(Geom_Surface surface,UvEnclosure domain,BoundPose pose)
        {
            var axes=Coordinates(surface,domain,pose);
            var squared=I(axes.u).Square()+I(axes.v).Square();
            return new BoundInterval(Math.Max(0,squared.Lo),squared.Hi).Sqrt().Hi;
        }
        internal static (double u,double v) Coordinates(Geom_Surface surface,UvEnclosure domain,BoundPose pose)
        {
            BoundVector Map(Dir d)=>pose==null?BoundVector.From(d):pose.Vector(BoundVector.From(d));
            if(surface is Geom_Plane plane)
            {var p=plane.Position();return(Map(p.XDirection).Norm.Hi,Map(p.YDirection).Norm.Hi);}
            if(surface is Geom_CylindricalSurface cylinder)
            {
                var p=cylinder.Position();var radial=(Map(p.XDirection).Norm.Square()+Map(p.YDirection).Norm.Square())*I(cylinder.Radius()).Square();
                return(new BoundInterval(Math.Max(0,radial.Lo),radial.Hi).Sqrt().Hi,Map(p.Direction).Norm.Hi);
            }
            var n=ControlNet.Surface(surface);
            return CoordinatesFromControlNet(n,domain,pose);
        }
        internal static (double u,double v) Coordinates(ManagedSurface surface,UvEnclosure domain,BoundPose pose)
        {
            BoundVector Map(Dir d)=>pose==null?BoundVector.From(d):pose.Vector(BoundVector.From(d));
            if(surface.Kind==ManagedSurfaceKind.Plane)
            {var p=surface.Position;return(Map(p.XDirection).Norm.Hi,Map(p.YDirection).Norm.Hi);}
            if(surface.Kind==ManagedSurfaceKind.Cylinder)
            {
                var p=surface.Position;var radial=(Map(p.XDirection).Norm.Square()+Map(p.YDirection).Norm.Square())*I(surface.Radius).Square();
                return(new BoundInterval(Math.Max(0,radial.Lo),radial.Hi).Sqrt().Hi,Map(p.Direction).Norm.Hi);
            }
            return CoordinatesFromControlNet(surface.RequireControlNet(),domain,pose);
        }
        private static (double u,double v) CoordinatesFromControlNet(ControlNet n,UvEnclosure domain,BoundPose pose)
        {
            if(n.UDegree<1 || n.VDegree<1 || n.UDegree>25 || n.VDegree>25)
                throw new BoundUnavailable("Support derivative degree guard.");
            var u=n.CachedUFlatKnots??Flat(n.UKnots,n.UMults,n.UDegree,n.Nu,n.U0,n.U1);
            var v=n.CachedVFlatKnots??Flat(n.VKnots,n.VMults,n.VDegree,n.Nv,n.V0,n.V1);
            double min=double.PositiveInfinity,max=0,radius=0;
            var centered=new BoundVector[n.Nu,n.Nv];var origin=BoundVector.From(n.Poles[0,0]);
            for(int i=0;i<n.Nu;i++)for(int j=0;j<n.Nv;j++)
            {
                double w=n.Weights[i,j];if(!double.IsFinite(w) || w<=0)throw new BoundUnavailable("Support derivative positive finite weights required.");
                min=Math.Min(min,w);max=Math.Max(max,w);
                var p=BoundVector.From(n.Poles[i,j])-origin;centered[i,j]=pose==null?p:pose.Vector(p);
                radius=Math.Max(radius,centered[i,j].Norm.Hi);
            }
            double uf=SplineContinuation.AxisFactor(domain.U,n.U0,n.U1,n.UDegree,n.Nu,n.UKnots,n.UMults);
            double vf=SplineContinuation.AxisFactor(domain.V,n.V0,n.V1,n.VDegree,n.Nv,n.VKnots,n.VMults);
            var factor=I(uf)*I(vf);
            var denominator=I(min)-(I(max)-I(min))*(factor-I(1))*I(0.5);
            if(denominator.Lo<=0)throw new BoundUnavailable("Support derivative rational denominator is not proved positive.");
            var pointUpper=I(radius)*I(max)*factor/denominator;
            BoundInterval Axis(bool angular)
            {
                int degree=angular?n.UDegree:n.VDegree;var flat=angular?u:v;
                int count=angular?n.Nu:n.Nv,other=angular?n.Nv:n.Nu;
                bool independent=domain.U.Lo>=n.U0 && domain.U.Hi<=n.U1 && domain.V.Lo>=n.V0 && domain.V.Hi<=n.V1;
                for(int i=1;i<count && independent;i++)for(int j=0;j<other;j++)
                    if(!(angular?n.Weights[i,j].Equals(n.Weights[0,j]):n.Weights[j,i].Equals(n.Weights[j,0])))independent=false;
                if(independent)
                {
                    // The exact denominator is independent of this axis.
                    // On the natural tensor domain the other axis supplies
                    // positive rational convex weights; this axis supplies
                    // ordinary polynomial derivative basis functions.
                    double upper=0;
                    for(int i=0;i<count-1;i++)for(int j=0;j<other;j++)
                    {
                        var width=I(flat[i+degree+1])-I(flat[i+1]);
                        if(width.Lo<=0)throw new BoundUnavailable("Independent-axis derivative knot denominator is not positive.");
                        int a=angular?i:j,b=angular?j:i,c=angular?i+1:j,d=angular?j:i+1;
                        upper=Math.Max(upper,((centered[c,d]-centered[a,b])*(I(degree)/width)).Norm.Hi);
                    }
                    return I(upper);
                }
                double numeratorUpper=0,weightUpper=0;
                for(int i=0;i<count-1;i++)for(int j=0;j<other;j++)
                {
                    var width=I(flat[i+degree+1])-I(flat[i+1]);
                    if(width.Lo<=0)throw new BoundUnavailable("Support derivative knot denominator is not positive.");
                    int a=angular?i:j,b=angular?j:i,c=angular?i+1:j,d=angular?j:i+1;
                    var scale=I(degree)/width;
                    numeratorUpper=Math.Max(numeratorUpper,((centered[c,d]*I(n.Weights[c,d])-centered[a,b]*I(n.Weights[a,b]))*scale).Norm.Hi);
                    weightUpper=Math.Max(weightUpper,((I(n.Weights[c,d])-I(n.Weights[a,b]))*scale).AbsMax);
                }
                double derivativeFactor=1;
                if(degree>1)
                {
                    var originalKnots=angular?n.UKnots:n.VKnots;var originalMults=angular?n.UMults:n.VMults;
                    int[] mults=originalMults==null?null:(int[])originalMults.Clone();
                    if(mults!=null){mults[0]--;mults[mults.Length-1]--;}
                    derivativeFactor=SplineContinuation.AxisFactor(angular?domain.U:domain.V,angular?n.U0:n.V0,angular?n.U1:n.V1,
                        degree-1,count-1,originalKnots,mults);
                }
                var derivativeMass=I(derivativeFactor)*I(angular?vf:uf);
                return (I(numeratorUpper)+pointUpper*I(weightUpper))*derivativeMass/denominator;
            }
            return(Axis(true).Hi,Axis(false).Hi);
        }
        private static double[] Flat(double[] knots,int[] mults,int degree,int count,double first,double last)
        {
            var values=new List<double>();
            if(knots==null)
            {
                if(count!=degree+1)throw new BoundUnavailable("Support derivative invalid Bezier net.");
                for(int i=0;i<=degree;i++)values.Add(0);for(int i=0;i<=degree;i++)values.Add(1);
            }
            else
            {
                if(knots.Length!=mults.Length || mults[0]!=degree+1 || mults[mults.Length-1]!=degree+1)
                    throw new BoundUnavailable("Support derivative requires clamped knots.");
                for(int i=0;i<knots.Length;i++)
                {
                    int maximum=i==0 || i==knots.Length-1?degree+1:degree;
                    if(!double.IsFinite(knots[i]) || i>0 && knots[i]<=knots[i-1] || mults[i]<1 || mults[i]>maximum)
                        throw new BoundUnavailable("Support derivative invalid knot vector.");
                    for(int j=0;j<mults[i];j++)values.Add(knots[i]);
                }
            }
            if(values.Count!=count+degree+1 || !values[degree].Equals(first) || !values[count].Equals(last))
                throw new BoundUnavailable("Support derivative natural domain mismatch.");
            return values.ToArray();
        }
    }
}
