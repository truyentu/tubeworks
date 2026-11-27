using System;
using System.Collections.Generic;
using System.Linq;
using Tube.Domain;

namespace Tube.Cad
{
    internal sealed class CarrierRing
    {
        internal int Cylinder, Torus;
        internal Vec3 Center, Axis;
        internal double Radius;
        internal int[] EdgeIndices;
    }
    internal static class CarrierInterfaces
    {
        internal static IReadOnlyList<CarrierRing> Build(CarrierObservation observation, IReadOnlyList<CarrierRegion> regions, NumericalPolicy policy)
        {
            var owners = regions.SelectMany(r => r.FaceIndices.Select(f => new { Face = f, Region = r })).ToDictionary(x => x.Face, x => x.Region);
            var candidates = new List<Tuple<BoundedEdge, CarrierRegion, CarrierRegion>>();
            foreach (var edge in observation.Topology.Edges)
            {
                if (edge.FaceIndices.Count != 2 || !owners.TryGetValue(edge.FaceIndices[0], out var a) || !owners.TryGetValue(edge.FaceIndices[1], out var b) || a.Support.Kind == b.Support.Kind) continue;
                var cylinder = a.Support.Kind == AnalyticSupportKind.Cylinder ? a : b;
                var torus = a.Support.Kind == AnalyticSupportKind.Torus ? a : b;
                if (Math.Abs(cylinder.Support.RadiusMm - torus.Support.RadiusMm) > policy.RecognizeLinearMm) continue;
                if (edge.Circle == null) throw Damaged("Noncircular cylinder/torus boundary.");
                var circle = edge.Circle;
                var radial = circle.Center - torus.Support.Location;
                var axial = circle.Center - cylinder.Support.Location;
                if (Math.Abs(circle.RadiusMm - cylinder.Support.RadiusMm) > policy.RecognizeLinearMm ||
                    axial.Cross(cylinder.Support.Axis).Length > policy.RecognizeLinearMm ||
                    Math.Abs(radial.Dot(torus.Support.Axis)) > policy.RecognizeLinearMm ||
                    Math.Abs(radial.Length - torus.Support.MajorRadiusMm) > policy.RecognizeLinearMm ||
                    !Parallel(circle.Axis, cylinder.Support.Axis, policy) ||
                    !Parallel(torus.Support.Axis.Cross(radial).Normalize(policy.BaseMm), cylinder.Support.Axis, policy))
                    throw Damaged("Inconsistent section radius, interface center or G1 tangency.");
                var station = axial.Dot(cylinder.Support.Axis);
                if (station < cylinder.Start - policy.RecognizeLinearMm || station > cylinder.Start + cylinder.Width + policy.RecognizeLinearMm)
                    throw Damaged("Interface lies outside its bounded cylinder region.");
                var angle = CarrierRegions.Angle(torus.Support, circle.Center, policy);
                if (!AngularCoverage.Contains(new AngularSpan(torus.Start, torus.Width), angle, policy.RecognizeLinearMm / torus.Support.MajorRadiusMm))
                    throw Damaged("Interface lies outside its bounded torus region.");
                candidates.Add(Tuple.Create(edge, cylinder, torus));
            }
            var result = new List<CarrierRing>();
            foreach (var pair in candidates.GroupBy(x => Tuple.Create(x.Item2.Id, x.Item3.Id)))
            {
                var pieces = pair.ToArray(); var seen = new bool[pieces.Length];
                for (int root = 0; root < pieces.Length; root++)
                {
                    if (seen[root]) continue;
                    var members = new List<int>(); var pending = new Stack<int>(); pending.Push(root); seen[root] = true;
                    while (pending.Count > 0)
                    {
                        var i = pending.Pop(); members.Add(i);
                        for (int j = 0; j < pieces.Length; j++)
                            if (!seen[j] && SameCircle(pieces[i].Item1.Circle, pieces[j].Item1.Circle, policy)) { seen[j] = true; pending.Push(j); }
                    }
                    foreach (var i in members) foreach (var j in members)
                        if (!SameCircle(pieces[i].Item1.Circle, pieces[j].Item1.Circle, policy)) throw new CadException("AmbiguousCarrier", "Nontransitive interface-circle grouping.");
                    var first = pieces[members[0]];
                    var center = first.Item1.Circle.Center; var axis = first.Item2.Support.Axis;
                    var frame = Frame.Initial(center, axis, 0, policy);
                    var spans = new List<AngularSpan>();
                    foreach (var member in members)
                    {
                        var edge = pieces[member].Item1;
                        var radial = edge.StartPoint.Value - center;
                        if (Math.Abs(radial.Length - edge.Circle.RadiusMm) > policy.RecognizeLinearMm || Math.Abs(radial.Dot(axis)) > policy.RecognizeLinearMm)
                            throw Damaged("Curve endpoint disagrees with interface circle.");
                        var sweep = (edge.LastParameter.Value - edge.FirstParameter.Value) * Math.Sign(edge.Circle.Axis.Dot(axis));
                        var predictedEnd = center + Vec3.Rotate(radial, axis, sweep, policy);
                        if ((predictedEnd - edge.EndPoint.Value).Length > policy.RecognizeLinearMm) throw Damaged("Circle span/endpoint disagreement.");
                        spans.Add(new AngularSpan(Math.Atan2(radial.Dot(frame.S), radial.Dot(frame.R)), sweep));
                    }
                    var tolerance = policy.RecognizeLinearMm / first.Item1.Circle.RadiusMm;
                    var coverage = AngularCoverage.Analyze(spans, tolerance);
                    if (coverage.GapRad > tolerance || coverage.OverlapRad > tolerance) throw Damaged("Interface ring has a bounded angular gap or duplicate coverage.");
                    result.Add(new CarrierRing { Cylinder = first.Item2.Id, Torus = first.Item3.Id, Center = center, Axis = axis,
                        Radius = first.Item1.Circle.RadiusMm, EdgeIndices = members.Select(i => pieces[i].Item1.EdgeIndex).OrderBy(x => x).ToArray() });
                }
            }
            return result.AsReadOnly();
        }
        internal static bool Parallel(Vec3 a, Vec3 b, NumericalPolicy policy) => Math.Atan2(a.Cross(b).Length, Math.Abs(a.Dot(b))) <= policy.RecognizeAngularRad;
        private static bool SameCircle(CircularEdgeSupport a, CircularEdgeSupport b, NumericalPolicy policy) =>
            (a.Center - b.Center).Length <= policy.RecognizeLinearMm && Math.Abs(a.RadiusMm - b.RadiusMm) <= policy.RecognizeLinearMm && Parallel(a.Axis, b.Axis, policy);
        private static CadException Damaged(string detail) => new CadException("DamagedAnnularInterface", detail);
    }
}
