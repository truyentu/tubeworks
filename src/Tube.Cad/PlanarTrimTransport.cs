using System;
using System.Linq;
using System.Runtime.InteropServices;
using Macad.Occt;

namespace Tube.Cad
{
    // A proper unit rigid transport leaves planar UV coordinates unchanged.
    // OCCT NewCurve2d deliberately skips planes; cache an independent source
    // representation instead of regenerating it from transformed 3D coefficients.
    internal static class PlanarTrimTransport
    {
        internal static void Preserve(TopoDS_Shape source, TopoDS_Shape output, BRepBuilderAPI_Transform history)
        {
            UnbendVerifier.Require(source != null && output != null && history != null && !source.IsSame(output), "Planar trim transport requires an independent native transform output.");
            UnbendVerifier.Require(history.IsDone(), "Planar trim transform is incomplete.");
            using var expectedOutput = history.Shape();
            UnbendVerifier.Require(expectedOutput.IsEqual(output), "Planar trim output belongs to a different transform history.");
            var faces = PartitionTopology.Items(source, TopAbs_ShapeEnum.FACE);
            var actual = PartitionTopology.Items(output, TopAbs_ShapeEnum.FACE);
            try
            {
                UnbendVerifier.Require(faces.Count == actual.Count, "Planar transport face coverage changed.");
                using var builder = new BRep_Builder();
                foreach (var item in faces)
                {
                    using var a = item.ToFace(); using var al = new TopLoc_Location();
                    using var sa = BRep_Tool.Surface(a, al);
                    if (!(sa is Geom_Plane)) continue;
                    using var mapped = Mapped(history, item);
                    UnbendVerifier.Require(mapped != null && !mapped.IsNull(), "Planar face history is empty.");
                    using var occurrence = mapped.Oriented(item.Orientation());
                    UnbendVerifier.Require(actual.Count(f => f.IsEqual(occurrence)) == 1 && !occurrence.IsSame(item), "Planar face has no unique independent output history.");
                    using var b = occurrence.ToFace(); using var bl = new TopLoc_Location();
                    using var sb = BRep_Tool.Surface(b, bl);
                    UnbendVerifier.Require(sb is Geom_Plane && !sa.Equals(sb) && al.IsIdentity() && bl.IsIdentity(), "Planar transport requires independent plane supports with audited identity placements.");
                    var edges = PartitionTopology.Items(a, TopAbs_ShapeEnum.EDGE);
                    var targets = PartitionTopology.Items(b, TopAbs_ShapeEnum.EDGE);
                    try
                    {
                        UnbendVerifier.Require(edges.Count == targets.Count, "Planar edge occurrence coverage changed.");
                        foreach (var child in edges)
                        {
                            using var x = child.ToEdge();
                            using var edgeMap = Mapped(history, child);
                            UnbendVerifier.Require(edgeMap != null && !edgeMap.IsNull(), "Planar edge history is empty.");
                            using var edgeOccurrence = edgeMap.Oriented(child.Orientation());
                            UnbendVerifier.Require(targets.Count(e => e.IsEqual(edgeOccurrence)) == 1 && !child.IsSame(edgeOccurrence), "Planar edge has no unique independent output history.");
                            using var y = edgeOccurrence.ToEdge();
                            UnbendVerifier.Require(!BRep_Tool.Degenerated(x) && !BRep_Tool.IsClosed(x, a), "Degenerate or seam planar trim transport is unsupported.");
                            double first = 0, last = 0, targetFirst = 0, targetLast = 0; bool stored = false;
                            using var curve = BRep_Tool.CurveOnSurface(x, a, ref first, ref last, ref stored);
                            using var targetLocation = new TopLoc_Location();
                            using var targetCurve = BRep_Tool.Curve(y, targetLocation, ref targetFirst, ref targetLast);
                            UnbendVerifier.Require(curve != null && targetCurve != null && targetLocation.IsIdentity() && double.IsFinite(first) && double.IsFinite(last)
                                && first < last && first.Equals(targetFirst) && last.Equals(targetLast), "Planar source pcurve and transformed 3D ranges/placement do not agree exactly.");
                            using var copiedGeometry = curve.Copy();
                            var copy = copiedGeometry as Geom2d_Curve;
                            UnbendVerifier.Require(copy != null && !copy.Equals(curve) && PartitionCurveIdentity.Same(curve, copy), "Independent planar pcurve copy changed its exact basis.");
                            double tolerance = BRep_Tool.Tolerance(y);
                            builder.UpdateEdge(y, copy, b, tolerance);
                            builder.Range(y, b, first, last);
                            double checkedFirst = 0, checkedLast = 0; bool checkedStored = false;
                            using var checkedCurve = BRep_Tool.CurveOnSurface(y, b, ref checkedFirst, ref checkedLast, ref checkedStored);
                            UnbendVerifier.Require(checkedStored && checkedCurve != null && first.Equals(checkedFirst) && last.Equals(checkedLast)
                                && PartitionCurveIdentity.Same(curve, checkedCurve) && BRep_Tool.Tolerance(y).Equals(tolerance), "Stored planar transport identity/range/tolerance readback failed.");
                        }
                    }
                    finally { PartitionTopology.Dispose(edges); PartitionTopology.Dispose(targets); }
                }
            }
            finally { PartitionTopology.Dispose(faces); PartitionTopology.Dispose(actual); }
        }
        private static TopoDS_Shape Mapped(BRepBuilderAPI_Transform history, TopoDS_Shape source)
        {
            try { return history.ModifiedShape(source); }
            catch (SEHException error)
            {
                throw new CadException("UnbendCorrespondenceFailure", "Native planar transform history lookup failed; no inferred correspondence is used.", error);
            }
        }
    }
}
