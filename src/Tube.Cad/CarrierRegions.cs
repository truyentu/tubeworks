using System;
using System.Collections.Generic;
using System.Linq;
using Tube.Domain;

namespace Tube.Cad
{
    public sealed class CarrierRegion
    {
        public int Id { get; internal set; }
        public AnalyticSurfaceSupport Support { get; internal set; }
        public IReadOnlyList<int> FaceIndices { get; internal set; }
        public double Start { get; internal set; }
        public double Width { get; internal set; }
    }
    public static class CarrierRegions
    {
        public static IReadOnlyList<CarrierRegion> Build(CarrierObservation observation, NumericalPolicy policy)
        {
            if (observation == null || policy == null) throw new ArgumentNullException();
            var ranges = observation.Ranges.ToDictionary(x => x.FaceIndex);
            var groups = SurfaceSupportInventory.Group(observation.Topology.Patches, policy);
            var regions = new List<CarrierRegion>();
            foreach (var group in groups)
            {
                var support = group.Support;
                if (support.Kind == AnalyticSupportKind.Cylinder)
                {
                    var intervals = group.FaceIndices.Select(i =>
                    {
                        var range = ranges[i]; var a = (range.FirstPoint - support.Location).Dot(support.Axis); var b = (range.LastPoint - support.Location).Dot(support.Axis);
                        return Tuple.Create(Math.Min(a, b), Math.Max(a, b), i);
                    }).OrderBy(x => x.Item1).ToArray();
                    double start = 0, end = 0; var members = new List<int>();
                    foreach (var interval in intervals)
                    {
                        if (members.Count > 0 && interval.Item1 > end + policy.RecognizeLinearMm)
                        { Add(regions, support, start, end - start, members); members.Clear(); }
                        if (members.Count == 0) { start = interval.Item1; end = interval.Item2; }
                        else end = Math.Max(end, interval.Item2);
                        members.Add(interval.Item3);
                    }
                    if (members.Count > 0) Add(regions, support, start, end - start, members);
                }
                else
                {
                    if (support.MajorRadiusMm <= support.RadiusMm + policy.RecognizeLinearMm) throw new CadException("NonAnalyticCarrier", "Carrier requires a resolved ring torus.");
                    var spans = group.FaceIndices.ToDictionary(i => i, i =>
                    {
                        var range = ranges[i]; var radial = range.FirstPoint - support.Location;
                        radial -= support.Axis * radial.Dot(support.Axis);
                        var orientation = support.Axis.Dot(radial.Cross(range.UDerivative));
                        if (Math.Abs(orientation) <= policy.BaseMm * policy.BaseMm) throw new CadException("NonAnalyticCarrier", "Unresolved torus U traversal.");
                        return new AngularSpan(Angle(support, range.FirstPoint, policy), range.UWidth * Math.Sign(orientation));
                    });
                    var tolerance = policy.RecognizeLinearMm / support.MajorRadiusMm;
                    var components = AngularCoverage.Analyze(spans.Values, tolerance).Components;
                    foreach (var component in components)
                    {
                        var faces = spans.Where(x => AngularCoverage.Contains(component, x.Value.StartRad, tolerance) &&
                            AngularCoverage.Contains(component, x.Value.StartRad + x.Value.SweepRad / 2, tolerance) &&
                            AngularCoverage.Contains(component, x.Value.StartRad + x.Value.SweepRad, tolerance)).Select(x => x.Key).ToArray();
                        if (faces.Length == 0) throw new CadException("AmbiguousCarrier", "Angular component has no bounded owner.");
                        Add(regions, support, component.StartRad, component.SweepRad, faces);
                    }
                    var assigned = regions.Where(x => ReferenceEquals(x.Support, support)).SelectMany(x => x.FaceIndices).ToArray();
                    if (assigned.Length != group.FaceIndices.Count || assigned.Distinct().Count() != assigned.Length)
                        throw new CadException("AmbiguousCarrier", "A torus patch belongs to multiple angular regions.");
                }
            }
            return regions.AsReadOnly();
        }
        // Bounded centerline correspondence for recognition, not a solid/feature certificate.
        public static bool CenterlinesCorrespond(CarrierRegion x, CarrierRegion y, NumericalPolicy policy)
        {
            if (x == null || y == null || policy == null) throw new ArgumentNullException();
            if (x.Support.Kind != y.Support.Kind || !CarrierInterfaces.Parallel(x.Support.Axis, y.Support.Axis, policy)) return false;
            var delta = x.Support.Location - y.Support.Location;
            if (x.Support.Kind == AnalyticSupportKind.Cylinder)
            {
                if (delta.Cross(x.Support.Axis).Length > policy.RecognizeLinearMm || delta.Cross(y.Support.Axis).Length > policy.RecognizeLinearMm) return false;
                var y0 = (y.Support.Location + y.Support.Axis * y.Start - x.Support.Location).Dot(x.Support.Axis);
                var y1 = (y.Support.Location + y.Support.Axis * (y.Start + y.Width) - x.Support.Location).Dot(x.Support.Axis);
                var lo = Math.Max(x.Start, Math.Min(y0, y1)); var hi = Math.Min(x.Start + x.Width, Math.Max(y0, y1));
                if (hi - lo <= policy.RecognizeLinearMm) return false;
                return (x.Support.Location + x.Support.Axis * lo - y.Support.Location).Cross(y.Support.Axis).Length <= policy.RecognizeLinearMm &&
                    (x.Support.Location + x.Support.Axis * hi - y.Support.Location).Cross(y.Support.Axis).Length <= policy.RecognizeLinearMm;
            }
            if (delta.Length > policy.RecognizeLinearMm || Math.Abs(x.Support.MajorRadiusMm - y.Support.MajorRadiusMm) > policy.RecognizeLinearMm ||
                Math.Abs(x.Width - y.Width) * x.Support.MajorRadiusMm > policy.RecognizeLinearMm) return false;
            Vec3 Point(CarrierRegion region, double fraction)
            {
                var frame = Frame.Initial(region.Support.Location, region.Support.Axis, 0, policy);
                var angle = region.Start + region.Width * fraction;
                return region.Support.Location + (frame.R * Math.Cos(angle) + frame.S * Math.Sin(angle)) * region.Support.MajorRadiusMm;
            }
            if ((Point(x, 0.5) - Point(y, 0.5)).Length > policy.RecognizeLinearMm) return false;
            return ((Point(x, 0) - Point(y, 0)).Length <= policy.RecognizeLinearMm && (Point(x, 1) - Point(y, 1)).Length <= policy.RecognizeLinearMm) ||
                ((Point(x, 0) - Point(y, 1)).Length <= policy.RecognizeLinearMm && (Point(x, 1) - Point(y, 0)).Length <= policy.RecognizeLinearMm);
        }
        internal static double Angle(AnalyticSurfaceSupport support, Vec3 point, NumericalPolicy policy)
        {
            var frame = Frame.Initial(support.Location, support.Axis, 0, policy);
            var radial = point - support.Location;
            return AngularCoverage.Normalize(Math.Atan2(radial.Dot(frame.S), radial.Dot(frame.R)));
        }
        private static void Add(List<CarrierRegion> regions, AnalyticSurfaceSupport support, double start, double width, IEnumerable<int> faces)
        {
            if (!double.IsFinite(start) || !double.IsFinite(width) || width <= 0) throw new CadException("NonAnalyticCarrier", "Unresolved bounded support region.");
            regions.Add(new CarrierRegion { Id = regions.Count, Support = support, Start = start, Width = width, FaceIndices = Array.AsReadOnly(faces.OrderBy(x => x).ToArray()) });
        }
    }
}
