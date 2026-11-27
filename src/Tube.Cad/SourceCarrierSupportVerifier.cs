using System;
using System.Collections.Generic;
using System.Linq;
using Tube.Domain;
using Macad.Occt;

namespace Tube.Cad
{
    internal static class SourceCarrierSupportVerifier
    {
        internal static IReadOnlyList<ValidationMetric> Verify(TopoDS_Shape source, CarrierChain chain)
        {
            var rows = new List<ValidationMetric>(); var faces = PartitionTopology.Items(source, TopAbs_ShapeEnum.FACE);
            var used = new HashSet<int>();
            try
            {
                for (int segmentIndex = 0; segmentIndex < chain.Segments.Count; segmentIndex++)
                {
                    var segment = chain.Segments[segmentIndex];
                    foreach (bool outer in new[] { false, true }) foreach (int faceIndex in outer ? segment.OuterFaceIndices : segment.InnerFaceIndices)
                    {
                        string region = "source-support/segment-" + segmentIndex + "/face-" + faceIndex;
                        try
                        {
                            if (faceIndex < 0 || faceIndex >= faces.Count || !used.Add(faceIndex)) throw new BoundUnavailable("Missing or repeated source support face ownership.");
                            double radius = (outer ? chain.OuterDiameterMm : chain.InnerDiameterMm) / 2;
                            if (!double.IsFinite(radius) || radius <= 0) throw new BoundUnavailable("Positive finite nominal section required.");
                            using var face = faces[faceIndex].ToFace(); using var location = new TopLoc_Location();
                            using var support = BRep_Tool.Surface(face, location);
                            if (!location.IsIdentity()) throw new BoundUnavailable("Source support placement arithmetic not audited.");
                            double upper;
                            if (segment.Kind == CarrierSegmentKind.Line && support is Geom_CylindricalSurface cylinder)
                            {
                                var patch = chain.SourcePatches.SingleOrDefault(p => p.FaceIndex == faceIndex);
                                var origin = segment.Start ?? segment.End ?? patch?.Support?.Location ?? throw new BoundUnavailable("No stored source line anchor.");
                                using var trims = new FaceTrims(face, support);
                                upper = Cylinder(cylinder, origin, segment.StartTangent, radius, trims.Box.V);
                            }
                            else if (segment.Kind == CarrierSegmentKind.Arc && support is Geom_ToroidalSurface torus
                                && segment.Center.HasValue && segment.BendAxis.HasValue && segment.RadiusMm.HasValue && segment.RadiusMm.Value > 0)
                                upper = Torus(torus, segment.Center.Value, segment.BendAxis.Value, segment.RadiusMm.Value, radius);
                            else throw new BoundUnavailable("Source support family or ideal carrier data unavailable.");
                            rows.Add(new ValidationMetric("CarrierReference", region, 0, upper,
                                "Conditional native support to stored ideal cylinder/torus coefficient map over full face UV enclosure; excludes sweep/interface/section-domain completeness"));
                        }
                        catch (BoundUnavailable e) { rows.Add(new ValidationMetric("CarrierReference", region, 0, null, "Source support reference bound unavailable", e.Message)); }
                    }
                }
            }
            finally { PartitionTopology.Dispose(faces); }
            rows.Add(new ValidationMetric("CarrierReference", "source-support/complete-reference", 0, null, "Complete source carrier reference obligation",
                "Local cylinder/torus maps do not establish swept domain, interface/sweep/tangent/marker recognition, branch stability or pose-ball membership."));
            return rows.AsReadOnly();
        }
        private static BoundInterval I(double x) => BoundInterval.Exact(x);
        private static (BoundVector d, BoundVector x, BoundVector y) Frame(Ax3 actual, Vec3 nominalAxis)
        {
            var axis = BoundVector.From(nominalAxis).Unit(64 * NumericalPolicy.MachineEpsilon);
            var sign = axis.Dot(BoundVector.From(actual.Direction));
            if (sign.Lo <= 0 && sign.Hi >= 0) throw new BoundUnavailable("Nominal/source support axis orientation unresolved.");
            var d = axis * I(sign.Lo > 0 ? 1 : -1);
            var x = BoundVector.From(actual.XDirection);
            x = (x - d * x.Dot(d)).Unit(64 * NumericalPolicy.MachineEpsilon);
            return (d, x, d.Cross(x));
        }
        private static double Cylinder(Geom_CylindricalSurface source, Vec3 anchor, Vec3 axis, double radius, BoundInterval v)
        {
            var a = source.Position(); var ideal = Frame(a, axis); var delta = BoundVector.From(a.Location) - BoundVector.From(anchor);
            var originError = delta - ideal.d * delta.Dot(ideal.d);
            return (I(originError.Norm.Hi)
                + I((BoundVector.From(a.XDirection) * I(source.Radius()) - ideal.x * I(radius)).Norm.Hi)
                + I((BoundVector.From(a.YDirection) * I(source.Radius()) - ideal.y * I(radius)).Norm.Hi)
                + I(v.AbsMax) * I((BoundVector.From(a.Direction) - ideal.d).Norm.Hi)).Hi;
        }
        private static double Torus(Geom_ToroidalSurface source, Vec3 center, Vec3 axis, double clr, double radius)
        {
            var a = source.Position(); var ideal = Frame(a, axis);
            BoundInterval Delta(Dir d, BoundVector target, double actual, double nominal) => I((BoundVector.From(d) * I(actual) - target * I(nominal)).Norm.Hi);
            return (I((BoundVector.From(a.Location) - BoundVector.From(center)).Norm.Hi)
                + Delta(a.XDirection, ideal.x, source.MajorRadius(), clr) + Delta(a.YDirection, ideal.y, source.MajorRadius(), clr)
                + Delta(a.XDirection, ideal.x, source.MinorRadius(), radius) + Delta(a.YDirection, ideal.y, source.MinorRadius(), radius)
                + Delta(a.Direction, ideal.d, source.MinorRadius(), radius)).Hi;
        }
    }
}
