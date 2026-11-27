using System;
using System.Collections.Generic;
using System.Linq;
using Macad.Occt;
using Tube.Domain;

namespace Tube.Cad
{
    public sealed class CarrierPatchRange
    {
        public int FaceIndex { get; }
        public Vec3 FirstPoint { get; }
        public Vec3 LastPoint { get; }
        public Vec3 UDerivative { get; }
        public double UWidth { get; }
        public CarrierPatchRange(int faceIndex, Vec3 first, Vec3 last, Vec3 derivative, double uWidth)
        { FaceIndex = faceIndex; FirstPoint = first; LastPoint = last; UDerivative = derivative; UWidth = uWidth; }
    }

    public sealed class CarrierObservation
    {
        public SurfaceTopologySnapshot Topology { get; }
        public IReadOnlyList<CarrierPatchRange> Ranges { get; }
        public CarrierObservation(SurfaceTopologySnapshot topology, IEnumerable<CarrierPatchRange> ranges)
        { Topology = topology; Ranges = Array.AsReadOnly(ranges.ToArray()); }
    }

    internal sealed class RawPatchSample
    {
        internal int FaceIndex;
        internal AnalyticSupportKind Kind;
        internal Vec3 FirstPoint;
        internal Vec3 LastPoint;
        internal Vec3 UDerivative;
        internal double RawUWidth;
    }

    internal sealed class PreextractedCarrierData
    {
        internal SolidFacts Facts { get; }
        internal SurfaceTopologySnapshot Topology { get; }
        internal RawPatchSample[] Samples { get; }
        internal PreextractedCarrierData(SolidFacts facts, SurfaceTopologySnapshot topology, RawPatchSample[] samples)
        {
            Facts = facts;
            Topology = topology;
            Samples = samples;
        }
    }

    public static class CarrierObservationReader
    {
        internal static PreextractedCarrierData Preextract(TopoDS_Shape shape, SolidFacts knownFacts, bool inspectIfNull = true)
        {
            var facts = knownFacts ?? (inspectIfNull ? SolidInspector.Inspect(shape) : null);
            var topology = SurfaceTopologyInventory.Extract(shape);
            var samples = new List<RawPatchSample>(topology.Patches.Count);
            using (var faces = new TopExp_Explorer(shape, TopAbs_ShapeEnum.FACE, TopAbs_ShapeEnum.SHAPE))
            {
                int index = 0;
                for (; faces.More(); faces.Next(), index++)
                using (var item = faces.Current())
                using (var face = item.ToFace())
                {
                    var patch = topology.Patches[index];
                    if (patch.Support == null) continue;
                    using (var surface = new BRepAdaptor_Surface(face, true))
                    {
                        if (patch.Support.Kind == AnalyticSupportKind.Cylinder)
                        {
                            samples.Add(new RawPatchSample
                            {
                                FaceIndex = index,
                                Kind = AnalyticSupportKind.Cylinder,
                                FirstPoint = Point(surface.Value(patch.UMin, patch.VMin)),
                                LastPoint = Point(surface.Value(patch.UMin, patch.VMax)),
                                UDerivative = Vec3.Zero,
                                RawUWidth = 0
                            });
                        }
                        else
                        {
                            var v = patch.VMin + (patch.VMax - patch.VMin) / 2;
                            var point = new Pnt(); var du = new Vec(); var dv = new Vec();
                            surface.D1(patch.UMin, v, ref point, ref du, ref dv);
                            samples.Add(new RawPatchSample
                            {
                                FaceIndex = index,
                                Kind = AnalyticSupportKind.Torus,
                                FirstPoint = Point(point),
                                LastPoint = Point(surface.Value(patch.UMax, v)),
                                UDerivative = new Vec3(du.X, du.Y, du.Z),
                                RawUWidth = patch.UMax - patch.UMin
                            });
                        }
                    }
                }
                if (index != topology.Patches.Count) throw new CadException("TopologyInventoryFailure", "Carrier range traversal changed.");
            }
            return new PreextractedCarrierData(facts, topology, samples.ToArray());
        }

        internal static CarrierObservation BindObservation(PreextractedCarrierData data, NumericalPolicy policy)
        {
            if (policy == null) throw new ArgumentNullException(nameof(policy));
            var ranges = new CarrierPatchRange[data.Samples.Length];
            for (int i = 0; i < data.Samples.Length; i++)
            {
                var s = data.Samples[i];
                if (s.Kind == AnalyticSupportKind.Cylinder)
                {
                    ranges[i] = new CarrierPatchRange(s.FaceIndex, s.FirstPoint, s.LastPoint, Vec3.Zero, 0);
                }
                else
                {
                    var width = s.RawUWidth;
                    if (!double.IsFinite(width) || width <= policy.RelativeFloor || width > AngularCoverage.Tau + policy.RecognizeAngularRad)
                        throw new CadException("NonAnalyticCarrier", "Unresolved torus parameter span.");
                    ranges[i] = new CarrierPatchRange(s.FaceIndex, s.FirstPoint, s.LastPoint, s.UDerivative, Math.Min(width, AngularCoverage.Tau));
                }
            }
            return new CarrierObservation(data.Topology, ranges);
        }

        public static CarrierObservation Read(TopoDS_Shape shape, NumericalPolicy policy)
        {
            if (policy == null) throw new ArgumentNullException(nameof(policy));
            var data = Preextract(shape, null, inspectIfNull: false);
            return BindObservation(data, policy);
        }

        private static Vec3 Point(Pnt p) => new Vec3(p.X, p.Y, p.Z);
    }
}
