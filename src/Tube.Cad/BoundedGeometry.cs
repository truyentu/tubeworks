using System;
using System.Collections.Generic;
using System.Linq;
using Macad.Occt;
using Tube.Domain;

namespace Tube.Cad
{
    public static class BoundedGeometry
    {
        // The returned compound owns wrappers, but shares unchanged source face geometry.
        public static TopoDS_Shape Faces(TopoDS_Shape shape, IEnumerable<int> faceIndices = null)
        {
            var selected = faceIndices == null ? null : new HashSet<int>(faceIndices);
            var compound = new TopoDS_Compound();
            try
            {
                using (var builder = new BRep_Builder()) using (var explorer = new TopExp_Explorer(shape, TopAbs_ShapeEnum.FACE, TopAbs_ShapeEnum.SHAPE))
                {
                    builder.MakeCompound(compound); int index = 0, found = 0;
                    for (; explorer.More(); explorer.Next(), index++) if (selected == null || selected.Contains(index))
                        using (var face = explorer.Current()) { builder.Add(compound, face); found++; }
                    if (found == 0 || (selected != null && found != selected.Count)) throw new CadException("RegionOwnershipFailure", "A nonempty complete native face set is required.");
                }
                return compound;
            }
            catch { compound.Dispose(); throw; }
        }
        public static DirectionalRange Project(TopoDS_Shape shape, Frame frame, NumericalPolicy policy)
        {
            if (frame == null || policy == null) throw new ArgumentNullException();
            var r = frame.R; var s = frame.S; var t = frame.T; var o = frame.Origin;
            var matrix = new Trsf();
            matrix.SetValues(r.X, r.Y, r.Z, -r.Dot(o), s.X, s.Y, s.Z, -s.Dot(o), t.X, t.Y, t.Z, -t.Dot(o));
            using (var transform = new BRepBuilderAPI_Transform(shape, matrix, true)) using (var localShape = transform.Shape())
            using (var local = Faces(localShape)) using (var box = new Bnd_Box())
            {
                Enclose(local, box);
                if (box.IsVoid() || box.IsOpen()) throw new CadException("UnresolvedExtrema", "Finite complete bounded geometry is required.");
                double x0 = 0, y0 = 0, z0 = 0, x1 = 0, y1 = 0, z1 = 0;
                box.Get(ref x0, ref y0, ref z0, ref x1, ref y1, ref z1);
                if (new[] { x0, y0, z0, x1, y1, z1 }.Any(x => !double.IsFinite(x))) throw new CadException("UnresolvedExtrema", "Non-finite enclosure.");
                // These finite planes enclose the entire projection footprint in any XY basis.
                var span = x1 - x0 + y1 - y0 + z1 - z0 + 1;
                var centerX = (x0 + x1) / 2; var centerY = (y0 + y1) / 2;
                var margin = Math.Max(1, 0.01 * span);
                var precision = Math.Max(policy.NativeLinearResolutionMm, policy.RoundoffMm);
                var lower = z0 - margin; var upper = z1 + margin;
                var min = lower + PlaneDistance(local, centerX, centerY, lower, span, precision, out var minSupport);
                var max = upper - PlaneDistance(local, centerX, centerY, upper, span, precision, out var maxSupport);
                if (min > max || min < z0 - precision || max > z1 + precision) throw new CadException("UnresolvedExtrema", FormattableString.Invariant($"Plane extrema disagree with enclosure: min={min:R}, max={max:R}, z0={z0:R}, z1={z1:R}, precision={precision:R}; minSupport={minSupport}; maxSupport={maxSupport}."));
                return new DirectionalRange(min, max, precision);
            }
        }
        private static double PlaneDistance(TopoDS_Shape faces, double x, double y, double z, double span, double precision, out string support)
        {
            using (var maker = new BRepBuilderAPI_MakeFace(new Pln(new Pnt(x, y, z), new Dir(0, 0, 1)), -span, span, -span, span))
            using (var plane = maker.Shape()) using (var distance = new BRepExtrema_DistShapeShape(faces, plane, precision))
            {
                if (!distance.IsDone() || distance.NbSolution() == 0 || !double.IsFinite(distance.Value()) || distance.Value() <= 0)
                    throw new CadException("UnresolvedExtrema", "No separated trimmed face/plane minimum found.");
                support = FormattableString.Invariant($"{distance.SupportTypeShape1(1)} witnessZ={distance.PointOnShape1(1).Z:R}");
                return distance.Value();
            }
        }
        internal static void Enclose(TopoDS_Shape faces, Bnd_Box box)
        {
            using (var explorer = new TopExp_Explorer(faces, TopAbs_ShapeEnum.FACE, TopAbs_ShapeEnum.SHAPE))
            for (; explorer.More(); explorer.Next()) using (var item = explorer.Current()) using (var face = item.ToFace())
            using (var surface = new BRepAdaptor_Surface(face, true))
            {
                var kind = surface.GetSurfaceType();
                if (kind == GeomAbs_SurfaceType.BezierSurface)
                using (var spline = surface.Bezier())
                {
                    // Adaptor returns an independent world-space copy. Segment reparameterizes
                    // its complete observed rectangle, including any analytic continuation.
                    spline.Segment(surface.FirstUParameter(), surface.LastUParameter(), surface.FirstVParameter(), surface.LastVParameter());
                    AddBezierHull(spline, box);
                }
                else if (kind == GeomAbs_SurfaceType.BSplineSurface)
                using (var spline = surface.BSpline())
                {
                    double u0 = 0, u1 = 0, v0 = 0, v1 = 0; spline.Bounds(ref u0, ref u1, ref v0, ref v1);
                    var extendU = !spline.IsUPeriodic() && (surface.FirstUParameter() < u0 || surface.LastUParameter() > u1);
                    var extendV = !spline.IsVPeriodic() && (surface.FirstVParameter() < v0 || surface.LastVParameter() > v1);
                    if (extendU || extendV) AddContinuedSplineHull(spline, surface, box, extendU, extendV);
                    else for (int i = 1; i <= spline.NbUPoles(); i++) for (int j = 1; j <= spline.NbVPoles(); j++)
                    { if (!(spline.Weight(i, j) > 0)) throw new CadException("UnresolvedExtrema", "Positive rational weights required."); box.Add(spline.Pole(i, j)); }
                }
                else if (kind == GeomAbs_SurfaceType.SurfaceOfExtrusion)
                using (var basis = surface.BasisCurve())
                using (var world = BRep_Tool.Surface(face))
                {
                    var curveKind = basis.GetCurveType();
                    if (curveKind != GeomAbs_CurveType.BSplineCurve && curveKind != GeomAbs_CurveType.BezierCurve && curveKind != GeomAbs_CurveType.Line)
                        throw new CadException("UnresolvedExtrema", "Extrusion enclosure requires an audited line/spline basis; no approximation fallback.");
                    if (curveKind != GeomAbs_CurveType.Line && basis.NbPoles() > 32768) throw new CadException("UnsupportedComplexity", "Extrusion basis exceeds32768poles.");
                    if (!basis.IsPeriodic() && (surface.FirstUParameter() < basis.FirstParameter() || surface.LastUParameter() > basis.LastParameter()))
                        throw new CadException("UnresolvedExtrema", "Extrusion continuation needs a separate audited enclosure; source bounds must not be clamped.");
                    // OCCT7.9.1 GeomConvert_1: exact swept-curve conversion;
                    // each basis pole is translated to the two finite V ends.
                    // Conversion/enclosure is on copies, never the source B-rep.
                    using (var trimmed = new Geom_RectangularTrimmedSurface(world, surface.FirstUParameter(), surface.LastUParameter(), surface.FirstVParameter(), surface.LastVParameter()))
                    using (var spline = GeomConvert.SurfaceToBSplineSurface(trimmed))
                    {
                        if ((long)spline.NbUPoles() * spline.NbVPoles() > 65536) throw new CadException("UnsupportedComplexity", "Extrusion control net exceeds65536poles.");
                        for (int i = 1; i <= spline.NbUPoles(); i++) for (int j = 1; j <= spline.NbVPoles(); j++)
                        { if (!(spline.Weight(i, j) > 0)) throw new CadException("UnresolvedExtrema", "Positive extrusion weights required for convex enclosure."); box.Add(spline.Pole(i, j)); }
                    }
                }
                else if (kind == GeomAbs_SurfaceType.Plane || kind == GeomAbs_SurfaceType.Cylinder || kind == GeomAbs_SurfaceType.Cone || kind == GeomAbs_SurfaceType.Sphere || kind == GeomAbs_SurfaceType.Torus)
                    BRepBndLib.Add(face, box, false);
                else throw new CadException("UnresolvedExtrema", "No audited enclosure for this surface type: " + kind);
            }
            // Exact-valid B-rep still permits curve/surface disagreement within each
            // entity's tolerance. Plane distance includes these3Dedge curves too;
            // a surface-only control hull does not necessarily enclose them.
            using (var explorer = new TopExp_Explorer(faces, TopAbs_ShapeEnum.EDGE, TopAbs_ShapeEnum.SHAPE))
            for (; explorer.More(); explorer.Next()) using (var edge = explorer.Current()) BRepBndLib.Add(edge, box, false);
        }
        private static void AddBezierHull(Geom_BezierSurface patch, Bnd_Box box)
        {
            if ((long)patch.NbUPoles() * patch.NbVPoles() > 65536) throw new CadException("UnsupportedComplexity", "Control net exceeds65536poles.");
            for (int i = 1; i <= patch.NbUPoles(); i++) for (int j = 1; j <= patch.NbVPoles(); j++)
            { if (!(patch.Weight(i, j) > 0)) throw new CadException("UnresolvedExtrema", "Positive continued rational weights required for convex enclosure."); box.Add(patch.Pole(i, j)); }
        }
        private static void AddContinuedSplineHull(Geom_BSplineSurface spline, BRepAdaptor_Surface surface, Bnd_Box box, bool extendU, bool extendV)
        {
            using (var converter = new GeomConvert_BSplineSurfaceToBezierSurface(spline))
            {
                var nu = converter.NbUPatches(); var nv = converter.NbVPatches();
                if ((long)nu * nv > 4096) throw new CadException("UnsupportedComplexity", "Spline decomposition exceeds4096Bezier patches.");
                using (var us = new TColStd_Array1OfReal(1, nu + 1)) using (var vs = new TColStd_Array1OfReal(1, nv + 1))
                {
                    converter.UKnots(us); converter.VKnots(vs);
                    for (int i = 1; i <= nu; i++) for (int j = 1; j <= nv; j++) using (var patch = converter.Patch(i, j))
                    {
                        var du = us.Value(i + 1) - us.Value(i); var dv = vs.Value(j + 1) - vs.Value(j);
                        if (!(du > 0) || !(dv > 0)) throw new CadException("UnresolvedExtrema", "Unresolved Bezier span.");
                        var a = extendU && i == 1 ? Math.Min(0, (surface.FirstUParameter() - us.Value(i)) / du) : 0;
                        var b = extendU && i == nu ? Math.Max(1, (surface.LastUParameter() - us.Value(i)) / du) : 1;
                        var c = extendV && j == 1 ? Math.Min(0, (surface.FirstVParameter() - vs.Value(j)) / dv) : 0;
                        var d = extendV && j == nv ? Math.Max(1, (surface.LastVParameter() - vs.Value(j)) / dv) : 1;
                        patch.Segment(a, b, c, d); AddBezierHull(patch, box);
                    }
                }
            }
        }
        internal static TopoDS_Shape InverseOutput(TopoDS_Shape output, StationedTransform pose)
        {
            var f = pose.SourceFrame; var o = f.Origin - f.T * pose.StationMm;
            var matrix = new Trsf();
            matrix.SetValues(f.R.X, f.S.X, f.T.X, o.X, f.R.Y, f.S.Y, f.T.Y, o.Y, f.R.Z, f.S.Z, f.T.Z, o.Z);
            using (var transform = new BRepBuilderAPI_Transform(output, matrix, true)) return transform.Shape();
        }
        internal static int Count(TopoDS_Shape shape, TopAbs_ShapeEnum kind)
        { using (var items = new TopExp_Explorer(shape, kind, TopAbs_ShapeEnum.SHAPE)) { int n = 0; for (; items.More(); items.Next()) n++; return n; } }
    }
}
