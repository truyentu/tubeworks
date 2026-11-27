using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using Macad.Occt;

namespace Tube.Cad
{
    // Text BRep dumps round vertices and edge ranges. Bind every binary64
    // datum used by the deliberately affine planar construction separately.
    internal sealed class NativeRepairBinding
    {
        internal string Sha256 {get;}
        internal double[][] Vertices {get;}
        internal byte[] Data {get;}
        private NativeRepairBinding(byte[] data,List<double[]> vertices)
        {Data=data;Sha256=Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant();Vertices=vertices.ToArray();}
        internal static NativeRepairBinding Capture(TopoDS_Face face)
        {
            using var bytes=new MemoryStream();using var w=new BinaryWriter(bytes);
            w.Write("planar-native-binary64-binding-1");w.Write(PartitionTopology.Fingerprint(face));
            w.Write((int)face.Orientation());w.Write(BRep_Tool.Tolerance(face));
            using var placement=new TopLoc_Location();using var surface=BRep_Tool.Surface(face,placement);
            if(!placement.IsIdentity() || !(surface is Geom_Plane plane))throw new BoundUnavailable("Exact repair binding requires an identity-placed plane.");
            var ax=plane.Position();
            void P(Pnt p){w.Write(p.X);w.Write(p.Y);w.Write(p.Z);}
            void D(Dir d){w.Write(d.X);w.Write(d.Y);w.Write(d.Z);}
            P(ax.Location);D(ax.Direction);D(ax.XDirection);D(ax.YDirection);
            var vertices=new List<double[]>();using var trims=new FaceTrims(face,surface);w.Write(trims.Loops.Count);
            foreach(var loop in trims.Loops)
            {
                w.Write(loop.Edges.Count);
                foreach(var edge in loop.Edges)
                {
                    w.Write((int)edge.Edge.Orientation());w.Write(BRep_Tool.Tolerance(edge.Edge));
                    w.Write(edge.First);w.Write(edge.Last);w.Write(edge.ProjectionStored);Curve2d(w,edge.Curve,0);
                    double first=0,last=0;using var location=new TopLoc_Location();using var curve=BRep_Tool.Curve(edge.Edge,location,ref first,ref last);
                    if(!location.IsIdentity())throw new BoundUnavailable("Unaudited exact repair curve placement.");
                    w.Write(first);w.Write(last);Curve3d(w,curve,0);
                    for(int k=0;k<2;k++)
                    {
                        using var vertex=k==0?TopExp.FirstVertex(edge.Edge,true):TopExp.LastVertex(edge.Edge,true);
                        using var vl=vertex.Location();if(!vl.IsIdentity())throw new BoundUnavailable("Unaudited exact repair vertex placement.");
                        var p=BRep_Tool.Pnt(vertex);P(p);w.Write(BRep_Tool.Tolerance(vertex));vertices.Add(new[]{p.X,p.Y,p.Z});
                    }
                }
            }
            w.Flush();return new NativeRepairBinding(bytes.ToArray(),vertices);
        }
        private static void Curve3d(BinaryWriter w,Geom_Curve curve,int depth)
        {
            if(depth>16 || curve==null)throw new BoundUnavailable("Unaudited exact repair 3D curve.");
            if(curve is Geom_TrimmedCurve t){w.Write("trim3");w.Write(t.FirstParameter());w.Write(t.LastParameter());using var b=t.BasisCurve();Curve3d(w,b,depth+1);return;}
            if(curve is Geom_Line l){w.Write("line3");var a=l.Position();w.Write(a.Location.X);w.Write(a.Location.Y);w.Write(a.Location.Z);w.Write(a.Direction.X);w.Write(a.Direction.Y);w.Write(a.Direction.Z);return;}
            if(curve is Geom_BezierCurve b3 && b3.Degree()==1 && b3.NbPoles()==2 && !b3.IsRational())
            {w.Write("bezier3");for(int i=1;i<=2;i++){var p=b3.Pole(i);w.Write(p.X);w.Write(p.Y);w.Write(p.Z);}return;}
            throw new BoundUnavailable("Exact repair binding supports affine 3D curves only.");
        }
        private static void Curve2d(BinaryWriter w,Geom2d_Curve curve,int depth)
        {
            if(depth>16 || curve==null)throw new BoundUnavailable("Unaudited exact repair pcurve.");
            if(curve is Geom2d_TrimmedCurve t){w.Write("trim2");w.Write(t.FirstParameter());w.Write(t.LastParameter());using var b=t.BasisCurve();Curve2d(w,b,depth+1);return;}
            if(curve is Geom2d_Line l){w.Write("line2");var a=l.Position();w.Write(a.Location.X);w.Write(a.Location.Y);w.Write(a.Direction.X);w.Write(a.Direction.Y);return;}
            if(curve is Geom2d_BezierCurve b2 && b2.Degree()==1 && b2.NbPoles()==2 && !b2.IsRational())
            {w.Write("bezier2");for(int i=1;i<=2;i++){var p=b2.Pole(i);w.Write(p.X);w.Write(p.Y);}return;}
            throw new BoundUnavailable("Exact repair binding supports affine pcurves only.");
        }
    }
}
