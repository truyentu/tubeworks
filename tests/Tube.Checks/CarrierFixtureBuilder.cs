using System;
using Macad.Occt;

namespace Tube.Checks
{
    internal static class CarrierFixtureBuilder
    {
        internal static TopoDS_Shape BentTube(double clr, double angle)
        {
            using (var outer = BentStock(clr, angle, 17))
            using (var bore = BentStock(clr, angle, 16))
            using (var cut = new BRepAlgoAPI_Cut(outer, bore))
            {
                if (!cut.IsDone()) throw new InvalidOperationException("Native hollow fixture cut failed.");
                return cut.Shape();
            }
        }
        private static TopoDS_Shape BentStock(double clr, double angle, double radius)
        {
            var end = new Pnt(clr - clr * Math.Cos(angle), 0, clr * Math.Sin(angle));
            var tangent = new Dir(Math.Sin(angle), 0, Math.Cos(angle));
            using (var first = new BRepPrimAPI_MakeCylinder(new Ax2(new Pnt(0, 0, -100), new Dir(0, 0, 1)), radius, 100))
            using (var bend = new BRepPrimAPI_MakeTorus(new Ax2(new Pnt(clr, 0, 0), new Dir(0, 1, 0), new Dir(-1, 0, 0)), clr, radius, angle))
            using (var last = new BRepPrimAPI_MakeCylinder(new Ax2(end, tangent), radius, 100))
            using (var a = first.Shape()) using (var b = bend.Shape()) using (var c = last.Shape())
            using (var ab = new BRepAlgoAPI_Fuse(a, b)) using (var abs = ab.Shape()) using (var all = new BRepAlgoAPI_Fuse(abs, c))
            {
                if (!ab.IsDone() || !all.IsDone()) throw new InvalidOperationException("Native fixture union failed.");
                return all.Shape();
            }
        }
        internal static TopoDS_Shape Nonplanar()
        {
            using (var outer = NonplanarStock(17)) using (var bore = NonplanarStock(16)) using (var cut = new BRepAlgoAPI_Cut(outer, bore))
            {
                if (!cut.IsDone()) throw new InvalidOperationException("Native nonplanar hollow cut failed.");
                return cut.Shape();
            }
        }
        internal static TopoDS_Shape SameAxisEnds()
        {
            TopoDS_Shape Stock(double radius)
            {
                var parts = new System.Collections.Generic.List<TopoDS_Shape>();
                TopoDS_Shape accumulated = null;
                void Line(Pnt start, Dir direction, double length)
                { using (var maker = new BRepPrimAPI_MakeCylinder(new Ax2(start, direction), radius, length)) parts.Add(maker.Shape()); }
                void Bend(Pnt center, Dir axis, Dir radial)
                { using (var maker = new BRepPrimAPI_MakeTorus(new Ax2(center, axis, radial), 100, radius, Math.PI / 2)) parts.Add(maker.Shape()); }
                try
                {
                    Line(new Pnt(0, 0, 0), new Dir(1, 0, 0), 100);
                    Bend(new Pnt(100, 100, 0), new Dir(0, 0, 1), new Dir(0, -1, 0));
                    Line(new Pnt(200, 100, 0), new Dir(0, 1, 0), 100);
                    Bend(new Pnt(300, 200, 0), new Dir(0, 0, -1), new Dir(-1, 0, 0));
                    Line(new Pnt(300, 300, 0), new Dir(1, 0, 0), 300);
                    Bend(new Pnt(600, 200, 0), new Dir(0, 0, -1), new Dir(0, 1, 0));
                    Line(new Pnt(700, 200, 0), new Dir(0, -1, 0), 100);
                    Bend(new Pnt(800, 100, 0), new Dir(0, 0, 1), new Dir(-1, 0, 0));
                    Line(new Pnt(800, 0, 0), new Dir(1, 0, 0), 100);
                    for (int i = 1; i < parts.Count; i++)
                    {
                        using (var fuse = new BRepAlgoAPI_Fuse(accumulated ?? parts[0], parts[i]))
                        {
                            if (!fuse.IsDone()) throw new InvalidOperationException("Native same-axis fixture union failed.");
                            var next = fuse.Shape(); accumulated?.Dispose(); accumulated = next;
                        }
                    }
                    var result = accumulated; accumulated = null; return result;
                }
                finally { accumulated?.Dispose(); foreach (var part in parts) part.Dispose(); }
            }
            using (var outer = Stock(17)) using (var bore = Stock(16)) using (var cut = new BRepAlgoAPI_Cut(outer, bore))
            {
                if (!cut.IsDone()) throw new InvalidOperationException("Native same-axis hollow cut failed.");
                return cut.Shape();
            }
        }
        private static TopoDS_Shape NonplanarStock(double radius)
        {
            using (var a = BentStock(100, Math.PI / 2, radius))
            using (var bend = new BRepPrimAPI_MakeTorus(new Ax2(new Pnt(200, 100, 100), new Dir(0, 0, 1), new Dir(0, -1, 0)), 100, radius, Math.PI / 2))
            using (var line = new BRepPrimAPI_MakeCylinder(new Ax2(new Pnt(300, 100, 100), new Dir(0, 1, 0)), radius, 100))
            using (var b = bend.Shape()) using (var c = line.Shape())
            using (var ab = new BRepAlgoAPI_Fuse(a, b)) using (var abs = ab.Shape()) using (var all = new BRepAlgoAPI_Fuse(abs, c))
            {
                if (!ab.IsDone() || !all.IsDone()) throw new InvalidOperationException("Native nonplanar fixture union failed.");
                return all.Shape();
            }
        }
    }
}
