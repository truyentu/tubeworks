using System;
using System.Collections.Generic;
using System.Linq;
using Macad.Occt;
using Tube.Domain;

namespace Tube.Cad
{
    public static class SurfaceTopologyInventory
    {
        // Shape must stay unchanged under CadSession throughout both traversals.
        public static SurfaceTopologySnapshot Extract(TopoDS_Shape shape)
        {
            var patches = SurfaceSupportInventory.Extract(shape);
            if (patches.Count > 4096) throw Complexity();
            var rows = new List<EdgeRow>();
            var occurrenceCount = 0;
            using (var map = new TopTools_IndexedMapOfShape())
            using (var faces = new TopExp_Explorer(shape, TopAbs_ShapeEnum.FACE, TopAbs_ShapeEnum.SHAPE))
            {
                int faceIndex = 0;
                for (; faces.More(); faces.Next(), faceIndex++)
                using (var faceShape = faces.Current())
                using (var face = faceShape.ToFace())
                using (var edges = new TopExp_Explorer(face, TopAbs_ShapeEnum.EDGE, TopAbs_ShapeEnum.SHAPE))
                for (; edges.More(); edges.Next())
                using (var edgeShape = edges.Current())
                using (var edge = edgeShape.ToEdge())
                {
                    if (++occurrenceCount > 65536) throw Complexity();
                    var index = map.Add(edge) - 1;
                    if (index >= 16384) throw Complexity();
                    if (index == rows.Count) rows.Add(Describe(index, edge));
                    if (index < 0 || index >= rows.Count) throw new CadException("TopologyInventoryFailure", "Unexpected native edge-map index.");
                    rows[index].Uses.Add(new SurfaceEdgeUse(faceIndex, edge.Orientation().ToString()));
                }
                if (faceIndex != patches.Count || rows.Count != map.Size()) throw new CadException("TopologyInventoryFailure", "Shape traversal changed during snapshot extraction.");
            }
            return new SurfaceTopologySnapshot(patches, rows.Select(row => row.Snapshot()));
        }

        private static EdgeRow Describe(int index, TopoDS_Edge edge)
        {
            var row = new EdgeRow { Index = index, Degenerate = BRep_Tool.Degenerated(edge), Type = "Degenerate" };
            if (row.Degenerate) return row;
            using (var curve = new BRepAdaptor_Curve(edge))
            {
                row.Type = curve.GetCurveType().ToString();
                row.First = curve.FirstParameter(); row.Last = curve.LastParameter();
                if (!double.IsFinite(row.First.Value) || !double.IsFinite(row.Last.Value) || row.First > row.Last)
                    throw new CadException("QualityFailure", "Non-finite or unordered native edge parameter range.");
                row.Start = Point(curve.Value(row.First.Value)); row.End = Point(curve.Value(row.Last.Value));
                if (curve.GetCurveType() == GeomAbs_CurveType.Circle)
                using (var circle = curve.Circle())
                {
                    var axis = circle.Axis().Direction;
                    row.Circle = new CircularEdgeSupport(Point(circle.Location()), new Vec3(axis.X, axis.Y, axis.Z), circle.Radius());
                }
            }
            return row;
        }

        private sealed class EdgeRow
        {
            public int Index;
            public string Type;
            public bool Degenerate;
            public double? First, Last;
            public Vec3? Start, End;
            public CircularEdgeSupport Circle;
            public readonly List<SurfaceEdgeUse> Uses = new List<SurfaceEdgeUse>();
            public BoundedEdge Snapshot() => new BoundedEdge(Index, Type, Degenerate, First, Last, Start, End, Circle, Uses);
        }
        private static Vec3 Point(Pnt value) => new Vec3(value.X, value.Y, value.Z);
        private static CadException Complexity() => new CadException("UnsupportedComplexity", "Topology inventory exceeds4096faces,16384edges or65536edge uses.");
    }
}
