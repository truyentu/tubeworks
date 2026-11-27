using System;
using System.Collections.Generic;
using System.Linq;
using Macad.Occt;

namespace Tube.Cad
{
    // A certificate for the entire query segment, not a sampled classifier.
    // Each nonlinear subarc is replaced by its exact endpoint chord only when
    // its convex interval box avoids the segment. The straight homotopy then
    // preserves winding at every point of the query segment.
    internal sealed class ReferenceWinding
    {
        private sealed class Node
        {
            internal double First, Last;
            internal ExactUv A, B;
            internal ExactUv[] Box;
            internal ExactUv[] Hull;
            internal double? Split;
            internal Node Left, Right;
        }
        private sealed class Spline
        {
            internal TrimReferenceCycles.Arc Arc;
            internal TrimReferenceCycles.ManagedArc ManagedArc;
            internal int Direction;
            internal ControlNet Net;
            internal BoundInterval[] U, V;
            internal Node Root;
            internal ExactSplineHull ExactHull;
            internal readonly Dictionary<double,ExactUv> SharedPoints=new Dictionary<double,ExactUv>();
        }
        private readonly List<ReferenceSegment> lines;
        private readonly List<Spline> splines = new List<Spline>();
        private readonly ReferenceWork work;
        private readonly bool orientedSeparation;
        private long queryStart;
        internal ReferenceWinding(IReadOnlyList<TrimReferenceCycles.Loop> loops, ReferenceWork work, bool orientedSeparation=false)
        {
            this.work = work;
            this.orientedSeparation=orientedSeparation;
            lines = loops.SelectMany(l => l.Lines).Select(e => new ReferenceSegment(e.A,e.B)).ToList();
            foreach (var arc in loops.SelectMany(l => l.Arcs))
            {
                Geom2d_Curve curve = arc.Edge.Curve;
                var wrappers = new List<Geom2d_Curve>();
                try
                {
                    while (curve is Geom2d_TrimmedCurve wrapper)
                    {
                        if (wrappers.Count >= 16 || arc.Edge.First < wrapper.FirstParameter() || arc.Edge.Last > wrapper.LastParameter())
                            throw new BoundUnavailable("Winding spline wrapper range/depth guard.");
                        curve = wrapper.BasisCurve(); wrappers.Add(curve);
                    }
                    var net = ControlNet.Pcurve(curve);
                    var spline = new Spline { Arc=arc, Direction=arc.Direction, Net=net,
                        U=Enumerable.Range(0,net.Nu).Select(i=>BoundInterval.Exact(net.Poles[i,0].X)).ToArray(),
                        V=Enumerable.Range(0,net.Nu).Select(i=>BoundInterval.Exact(net.Poles[i,0].Y)).ToArray() };
                    if(orientedSeparation)spline.ExactHull=new ExactSplineHull(net);
                    spline.Root = Create(spline,arc.Edge.First,arc.Edge.Last); splines.Add(spline);
                }
                finally { foreach (var wrapper in wrappers) wrapper.Dispose(); }
            }
        }
        internal ReferenceWinding(IReadOnlyList<TrimReferenceCycles.ManagedLoop> loops, ReferenceWork work, bool orientedSeparation=false)
        {
            this.work = work;
            this.orientedSeparation = orientedSeparation;
            lines = loops.SelectMany(l => l.Lines).Select(e => new ReferenceSegment(e.A, e.B)).ToList();
            foreach (var arc in loops.SelectMany(l => l.Arcs))
            {
                ManagedPcurve curve = arc.Edge.Curve;
                int wrappers = 0;
                while (curve != null && curve.Kind == ManagedPcurveKind.Trimmed)
                {
                    if (wrappers >= 16 || arc.Edge.First < curve.WrapperFirst || arc.Edge.Last > curve.WrapperLast)
                        throw new BoundUnavailable("Winding spline wrapper range/depth guard.");
                    curve = curve.Basis;
                    wrappers++;
                }
                if (curve == null || curve.Kind == ManagedPcurveKind.MaxDepthExceeded)
                    throw new BoundUnavailable("Winding spline wrapper range/depth guard.");
                var net = curve.RequireControlNet();
                var spline = new Spline
                {
                    ManagedArc = arc,
                    Direction = arc.Direction,
                    Net = net,
                    U = Enumerable.Range(0, net.Nu).Select(i => BoundInterval.Exact(net.Poles[i, 0].X)).ToArray(),
                    V = Enumerable.Range(0, net.Nu).Select(i => BoundInterval.Exact(net.Poles[i, 0].Y)).ToArray()
                };
                if (orientedSeparation) spline.ExactHull = new ExactSplineHull(net);
                spline.Root = Create(spline, arc.Edge.First, arc.Edge.Last);
                splines.Add(spline);
            }
        }
        private Node Create(Spline spline,double first,double last)
        {
            work.Charge(spline.Net.Nu);
            ExactUv Point(double t)
            {
                if(spline.ManagedArc!=null)
                {
                    var me=spline.ManagedArc.Edge;
                    if(!orientedSeparation || t.Equals(me.First) || t.Equals(me.Last))
                        return me.EvaluateExactEndpoint(t);
                }
                else
                {
                    if(!orientedSeparation || t.Equals(spline.Arc.Edge.First) || t.Equals(spline.Arc.Edge.Last))
                        return ExactUvEndpoint.Evaluate(spline.Arc.Edge.Curve,t);
                }
                if(spline.SharedPoints.TryGetValue(t,out var stored))return stored;
                var u=ScalarSplineBounds.ProjectValues(spline.Net,BoundInterval.Exact(t),spline.U,false).Range;
                var v=ScalarSplineBounds.ProjectValues(spline.Net,BoundInterval.Exact(t),spline.V,false).Range;
                // This shared surrogate is enclosed together with the actual
                // curve in both adjacent convex nodes. The endpoint motion is
                // part of their winding-preserving homotopy. Root endpoints
                // remain exact, so the original loop connectors are unchanged.
                var point=ExactUv.From(u.Lo+(u.Hi-u.Lo)*0.5,v.Lo+(v.Hi-v.Lo)*0.5);
                spline.SharedPoints.Add(t,point);return point;
            }
            var a=Point(first);var b=Point(last);
            var range=new BoundInterval(first,last);
            if(spline.ExactHull!=null)
            {
                var controls=spline.ExactHull.Controls(first,last,work);
                if(controls!=null)
                {
                    controls=controls.Concat(new[]{a,b}).ToArray();
                    var exactLoU=controls.Min(p=>p.U);var exactHiU=controls.Max(p=>p.U);var exactLoV=controls.Min(p=>p.V);var exactHiV=controls.Max(p=>p.V);
                    return new Node{First=first,Last=last,A=a,B=b,Hull=controls,
                        Box=new[]{new ExactUv(exactLoU,exactLoV),new ExactUv(exactHiU,exactLoV),new ExactUv(exactHiU,exactHiV),new ExactUv(exactLoU,exactHiV)}};
                }
            }
            var u=ScalarSplineBounds.ProjectValues(spline.Net,range,spline.U,false).Range;
            var v=ScalarSplineBounds.ProjectValues(spline.Net,range,spline.V,false).Range;
            var loU=ExactPlane.Min(ExactRational.From(u.Lo),ExactPlane.Min(a.U,b.U));
            var hiU=ExactPlane.Max(ExactRational.From(u.Hi),ExactPlane.Max(a.U,b.U));
            var loV=ExactPlane.Min(ExactRational.From(v.Lo),ExactPlane.Min(a.V,b.V));
            var hiV=ExactPlane.Max(ExactRational.From(v.Hi),ExactPlane.Max(a.V,b.V));
            return new Node { First=first,Last=last,A=a,B=b,Split=spline.ExactHull?.InteriorKnot(first,last),Box=new[]{new ExactUv(loU,loV),new ExactUv(hiU,loV),new ExactUv(hiU,hiV),new ExactUv(loU,hiV)} };
        }
        private static bool Avoids(ExactUv[] box,ReferenceSegment segment)
        {
            bool Inside(ExactUv p)=>ExactPlane.Between(p.U,box[0].U,box[2].U) && ExactPlane.Between(p.V,box[0].V,box[2].V);
            if (Inside(segment.A) || Inside(segment.B)) return false;
            for(int i=0;i<4;i++) if(ExactPlane.Intersect(new ReferenceSegment(box[i],box[(i+1)%4]),segment)) return false;
            return true;
        }
        private int Winding(Spline spline,Node node,ReferenceSegment query,ExactUv point,int depth,BoundInterval[] normalValues)
        {
            work.Charge();
            if(orientedSeparation && work.Value-queryStart>16384)throw new BoundUnavailable("Oriented winding query work guard; candidate is not certified.");
            if (Avoids(node.Box,query)) return ExactPlane.Winding(new ReferenceSegment(node.A,node.B,spline.Direction),point);
            if(orientedSeparation && node.Hull!=null && !query.Delta.Equals(default(ExactUv)))
            {
                var normal=new ExactUv(-query.Delta.V,query.Delta.U);
                var signs=node.Hull.Select(p=>ExactPlane.Sign(ExactPlane.Dot(p-query.A,normal))).Distinct().ToArray();
                if(signs.Length==1 && signs[0]!=0)return ExactPlane.Winding(new ReferenceSegment(node.A,node.B,spline.Direction),point);
            }
            double mid=node.Split??(node.First+(node.Last-node.First)*0.5);
            if (depth>=48 || mid<=node.First || mid>=node.Last) throw new BoundUnavailable(orientedSeparation
                ? "Winding spline/segment separation depth guard; no material witness. t="+node.First+".."+node.Last
                    +" node="+node.A.U.Enclose().Lo+","+node.A.V.Enclose().Lo+" query="+query.A.U.Enclose().Lo+","+query.A.V.Enclose().Lo+" -> "+query.B.U.Enclose().Lo+","+query.B.V.Enclose().Lo
                : "Winding spline/segment separation depth guard; no material witness.");
            node.Left ??= Create(spline,node.First,mid); node.Right ??= Create(spline,mid,node.Last);
            return checked(Winding(spline,node.Left,query,point,depth+1,normalValues)+Winding(spline,node.Right,query,point,depth+1,normalValues));
        }
        internal int Certify(ReferenceSegment segment)
        {
            queryStart=work.Value;
            var point=(segment.A+segment.B)*(ExactPlane.One/ExactPlane.Two); int winding=0;
            foreach(var line in lines)
            {
                work.Charge();
                if(ExactPlane.Intersect(line,segment)) throw new BoundUnavailable("Witness segment intersects a linear reference trace.");
                winding=checked(winding+ExactPlane.Winding(line,point));
            }
            foreach(var spline in splines)
            {
                BoundInterval[] values=null;
                winding=checked(winding+Winding(spline,spline.Root,segment,point,0,values));
            }
            return winding;
        }
    }
}
