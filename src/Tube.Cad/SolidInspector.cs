using System;
using Macad.Occt;

namespace Tube.Cad
{
    public sealed class SolidFacts
    {
        public bool Valid { get; set; }
        public bool ExactValid { get; set; }
        public int SolidCount { get; set; }
        public int FaceCount { get; set; }
        public double VolumeMm3 { get; set; }
        public double MinToleranceMm { get; set; }
        public double MaxToleranceMm { get; set; }
        public double NativeLinearResolutionMm { get; set; }
        public double MinX { get; set; }
        public double MinY { get; set; }
        public double MinZ { get; set; }
        public double MaxX { get; set; }
        public double MaxY { get; set; }
        public double MaxZ { get; set; }
    }

    public static class SolidInspector
    {
        public static SolidFacts Inspect(TopoDS_Shape shape)
        {
            if (shape == null || shape.IsNull()) throw new CadException("EmptyShape", "STEP transfer produced no shape.");
            var facts = new SolidFacts { MinToleranceMm = double.PositiveInfinity, NativeLinearResolutionMm = Precision.Confusion() };
            using (var analyzer = new BRepCheck_Analyzer(shape)) facts.Valid = analyzer.IsValid();
            using (var analyzer = new BRepCheck_Analyzer(shape, true, false, true)) facts.ExactValid = analyzer.IsValid();
            facts.SolidCount = Count(shape, TopAbs_ShapeEnum.SOLID);
            facts.FaceCount = Count(shape, TopAbs_ShapeEnum.FACE);
            using (var properties = new GProp_GProps())
            {
                BRepGProp.VolumeProperties(shape, properties, true, false, false);
                facts.VolumeMm3 = properties.Mass();
            }
            foreach (var type in new[] { TopAbs_ShapeEnum.FACE, TopAbs_ShapeEnum.EDGE, TopAbs_ShapeEnum.VERTEX })
                using (var explorer = new TopExp_Explorer(shape, type, TopAbs_ShapeEnum.SHAPE))
                    for (; explorer.More(); explorer.Next())
                        using (var item = explorer.Current())
                        {
                            double tolerance;
                            if (type == TopAbs_ShapeEnum.FACE) { using (var cast = item.ToFace()) tolerance = BRep_Tool.Tolerance(cast); }
                            else if (type == TopAbs_ShapeEnum.EDGE) { using (var cast = item.ToEdge()) tolerance = BRep_Tool.Tolerance(cast); }
                            else { using (var cast = item.ToVertex()) tolerance = BRep_Tool.Tolerance(cast); }
                            if (!double.IsFinite(tolerance) || tolerance < 0) throw new CadException("QualityFailure", "Invalid native entity tolerance.");
                            facts.MinToleranceMm = Math.Min(facts.MinToleranceMm, tolerance);
                            facts.MaxToleranceMm = Math.Max(facts.MaxToleranceMm, tolerance);
                        }
            using (var box = new Bnd_Box())
            {
                BRepBndLib.AddOptimal(shape, box, false, false);
                double x0 = 0, y0 = 0, z0 = 0, x1 = 0, y1 = 0, z1 = 0;
                box.Get(ref x0, ref y0, ref z0, ref x1, ref y1, ref z1);
                facts.MinX = x0; facts.MinY = y0; facts.MinZ = z0; facts.MaxX = x1; facts.MaxY = y1; facts.MaxZ = z1;
                foreach (var value in new[] { x0, y0, z0, x1, y1, z1, facts.VolumeMm3, facts.MinToleranceMm, facts.MaxToleranceMm })
                    if (!double.IsFinite(value)) throw new CadException("QualityFailure", "Non-finite solid inspection result.");
            }
            return facts;
        }
        private static int Count(TopoDS_Shape shape, TopAbs_ShapeEnum type)
        {
            var count = 0;
            using (var explorer = new TopExp_Explorer(shape, type, TopAbs_ShapeEnum.SHAPE))
                for (; explorer.More(); explorer.Next()) count++;
            return count;
        }
    }
}
