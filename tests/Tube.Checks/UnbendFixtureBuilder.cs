using System;
using System.Collections.Generic;
using Macad.Occt;

namespace Tube.Checks
{
    // Independent coordinates from master §7. No production frame/transport calls.
    internal static class UnbendFixtureBuilder
    {
        internal static TopoDS_Shape Marked(bool fullCuts = true)
        {
            TopoDS_Shape Stock(double radius)
            {
                var parts = new List<TopoDS_Shape>(); TopoDS_Shape accumulated = null;
                void Line(Pnt p, Dir t, double l) { using (var m = new BRepPrimAPI_MakeCylinder(new Ax2(p, t), radius, l)) parts.Add(m.Shape()); }
                void Bend(Pnt p, Dir axis, Dir radial) { using (var m = new BRepPrimAPI_MakeTorus(new Ax2(p, axis, radial), 100, radius, Math.PI / 2)) parts.Add(m.Shape()); }
                try
                {
                    Line(new Pnt(0, 0, 0), new Dir(0, 0, 1), 100);
                    Bend(new Pnt(100, 0, 100), new Dir(0, 1, 0), new Dir(-1, 0, 0));
                    Line(new Pnt(100, 0, 200), new Dir(1, 0, 0), 200);
                    Bend(new Pnt(300, 100, 200), new Dir(0, 0, 1), new Dir(0, -1, 0));
                    Line(new Pnt(400, 100, 200), new Dir(0, 1, 0), 100);
                    accumulated = parts[0].Oriented(parts[0].Orientation());
                    for (int i = 1; i < parts.Count; i++) using (var fuse = new BRepAlgoAPI_Fuse(accumulated, parts[i]))
                    { if (!fuse.IsDone()) throw new InvalidOperationException("Marked fixture fuse failed"); var next = fuse.Shape(); accumulated.Dispose(); accumulated = next; }
                    var result = accumulated; accumulated = null; return result;
                }
                finally { accumulated?.Dispose(); foreach (var p in parts) p.Dispose(); }
            }
            TopoDS_Shape shape;
            using (var outer = Stock(17)) using (var bore = Stock(16)) using (var cut = new BRepAlgoAPI_Cut(outer, bore))
            { if (!cut.IsDone()) throw new InvalidOperationException("Marked tube hollow failed"); shape = cut.Shape(); }
            void Cut(TopoDS_Shape tool)
            {
                using (tool) using (var operation = new BRepAlgoAPI_Cut(shape, tool))
                { if (!operation.IsDone()) throw new InvalidOperationException("Marker cut failed"); var next = operation.Shape(); shape.Dispose(); shape = next; }
            }
            TopoDS_Shape Hole(Pnt p, Dir d, double radius)
            { using (var m = new BRepPrimAPI_MakeCylinder(new Ax2(p, d), radius, 25)) return m.Shape(); }
            // Local coordinates are (R,S,axial), with source maps hard-coded.
            Pnt Source(int line, double r, double s, double z) => line == 2 ? new Pnt(100 + z, s, 200 - r) : new Pnt(400 - s, 100 + z, 200 - r);
            try
            {
                Cut(Hole(Source(2, 15, 0, 30), new Dir(0, 0, -1), 2));
                Cut(Hole(Source(2, 0, 15, 60), new Dir(0, 1, 0), 1.5));
                Cut(Hole(Source(3, 15, 0, 30), new Dir(0, 0, -1), 2));
                Cut(Hole(Source(3, 0, 15, 60), new Dir(-1, 0, 0), 1.5));
                if (fullCuts) foreach (var line in new[] { 2, 3 })
                {
                    var offset = line == 2 ? 90 : 55;
                    using (var poles = new TColgp_Array1OfPnt(1, 4)) using (var weights = new TColStd_Array1OfReal(1, 4))
                    using (var knots = new TColStd_Array1OfReal(1, 2)) using (var mult = new TColStd_Array1OfInteger(1, 2))
                    {
                        var ys = new[] { -5.0, -5, 5, 5 }; var zs = new[] { 30.0, 40, 40, 30 };
                        for (int i = 0; i < 4; i++) { poles.SetValue(i + 1, Source(line, -40, ys[i], offset + zs[i])); weights.SetValue(i + 1, i == 0 || i == 3 ? 1 : 2); }
                        knots.SetValue(1, 0); knots.SetValue(2, 1); mult.SetValue(1, 4); mult.SetValue(2, 4);
                        using (var curve = new Geom_BSplineCurve(poles, weights, knots, mult, 3, false))
                        using (var top = new BRepBuilderAPI_MakeEdge(curve)) using (var edge = top.Edge())
                        using (var wire = new BRepBuilderAPI_MakeWire(edge))
                        {
                            var points = new[] { Source(line, -40, 5, offset + 30), Source(line, -40, 5, offset + 20), Source(line, -40, -5, offset + 20), Source(line, -40, -5, offset + 30) };
                            for (int i = 0; i < 3; i++) using (var maker = new BRepBuilderAPI_MakeEdge(points[i], points[i + 1])) using (var e = maker.Edge()) wire.Add(e);
                            using (var w = wire.Wire()) using (var face = new BRepBuilderAPI_MakeFace(new Pln(points[0], new Dir(0, 0, -1)), w, true))
                            using (var f = face.Shape()) using (var prism = new BRepPrimAPI_MakePrism(f, new Vec(0, 0, -80), true, false)) Cut(prism.Shape());
                        }
                    }
                    var c = Math.Cos(Math.PI / 6); var s = Math.Sin(Math.PI / 6);
                    // Box axes v,w,n; starting corner center -5v -3w -2n.
                    var p = Source(line, 17 - 5 * c + 2 * s, -3, 50 - 5 * s - 2 * c);
                    var v = line == 2 ? new Dir(s, 0, -c) : new Dir(0, s, -c);
                    var n = line == 2 ? new Dir(c, 0, s) : new Dir(0, c, s);
                    using (var box = new BRepPrimAPI_MakeBox(new Ax2(p, n, v), 10, 6, 4)) Cut(box.Shape());
                }
                var result = shape; shape = null; return result;
            }
            finally { shape?.Dispose(); }
        }
    }
}
