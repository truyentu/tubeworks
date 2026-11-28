using System;
using System.Collections.Generic;
using System.Linq;
using Macad.Occt;
using Tube.Domain;

namespace Tube.Cad
{
    public static class CarrierRecognizer
    {
        private sealed class SkinChain
        {
            internal int[] Nodes;
            internal CarrierRing[] Rings;
            internal double Radius;
        }
        // Call under CadSession.Run; the caller retains ownership of the unchanged shape.
        public static CarrierChain Recognize(TopoDS_Shape shape, NumericalPolicy policy, bool reverse = false)
        {
            if (policy == null) throw new ArgumentNullException(nameof(policy));
            var facts = SolidInspector.Inspect(shape);
            if (!facts.Valid || !facts.ExactValid || facts.SolidCount != 1) throw new CadException("InvalidSolid", "Carrier recognition requires one default/exact-valid processing solid.");
            if (facts.MaxToleranceMm > policy.InputMaxToleranceMm + policy.RoundoffMm) throw new CadException("QualityFailure", "Recognition policy does not cover source entity tolerances.");
            var observation = CarrierObservationReader.Read(shape, policy);
            return RecognizeFromObservation(observation, policy, reverse);
        }

        internal static CarrierChain RecognizeCore(PreextractedCarrierData preextracted, NumericalPolicy policy, bool reverse = false)
        {
            if (preextracted == null) throw new ArgumentNullException(nameof(preextracted));
            if (policy == null) throw new ArgumentNullException(nameof(policy));
            var facts = preextracted.Facts;
            if (!facts.Valid || !facts.ExactValid || facts.SolidCount != 1) throw new CadException("InvalidSolid", "Carrier recognition requires one default/exact-valid processing solid.");
            if (facts.MaxToleranceMm > policy.InputMaxToleranceMm + policy.RoundoffMm) throw new CadException("QualityFailure", "Recognition policy does not cover source entity tolerances.");
            var observation = CarrierObservationReader.BindObservation(preextracted, policy);
            return RecognizeFromObservation(observation, policy, reverse);
        }

        internal static CarrierChain RecognizeForTriage(PreextractedCarrierData preextracted, NumericalPolicy policy, bool reverse = false)
        {
            if (preextracted == null) throw new ArgumentNullException(nameof(preextracted));
            if (policy == null) throw new ArgumentNullException(nameof(policy));
            var facts = preextracted.Facts;
            if (facts != null && (!facts.Valid || facts.SolidCount != 1))
                throw new CadException("InvalidSolid", "Carrier triage requires one default-valid solid.");
            var observation = CarrierObservationReader.BindObservation(preextracted, policy);
            return RecognizeFromObservation(observation, policy, reverse);
        }

        private static CarrierChain RecognizeFromObservation(CarrierObservation observation, NumericalPolicy policy, bool reverse)
        {
            var regions = CarrierRegions.Build(observation, policy);
            var rings = CarrierInterfaces.Build(observation, regions, policy);
            var skins = SkinChains(regions, rings, policy);
            var pairs = new List<Tuple<SkinChain, SkinChain>>();
            foreach (var inner in skins) foreach (var outer in skins)
            {
                if (outer.Radius - inner.Radius <= policy.RecognizeLinearMm) continue;
                if (Correspond(inner, outer, regions, policy)) pairs.Add(Tuple.Create(inner, outer));
                else
                {
                    var aligned = Reversed(outer);
                    if (Correspond(inner, aligned, regions, policy)) pairs.Add(Tuple.Create(inner, aligned));
                }
            }
            if (pairs.Count == 0) throw new CadException("CarrierNotFound", "No consistent paired inner/outer open carrier chain was found.");
            if (pairs.Count != 1) throw new CadException("AmbiguousCarrier", "Multiple paired inner/outer carrier chains satisfy the working policy.");
            var pair = pairs[0]; var inn = pair.Item1; var outn = pair.Item2;
            if (reverse)
            {
                inn = Reversed(inn); outn = Reversed(outn);
            }
            var segments = new List<CarrierSegment>();
            for (int i = 0; i < inn.Nodes.Length; i++)
            {
                var inner = regions[inn.Nodes[i]]; var outer = regions[outn.Nodes[i]]; var support = inner.Support;
                Vec3? start = i > 0 ? inn.Rings[i - 1].Center : (Vec3?)null;
                Vec3? end = i < inn.Rings.Length ? inn.Rings[i].Center : (Vec3?)null;
                if (support.Kind == AnalyticSupportKind.Torus)
                {
                    var angle = CarrierRegions.Angle(support, start.Value, policy);
                    var tolerance = policy.RecognizeLinearMm / support.MajorRadiusMm;
                    var atStart = AngularCoverage.Distance(angle, inner.Start) <= tolerance;
                    var atEnd = AngularCoverage.Distance(angle, inner.Start + inner.Width) <= tolerance;
                    if (atStart == atEnd || inner.Width >= AngularCoverage.Tau - tolerance) throw new CadException("AmbiguousCarrier", "Unresolved bounded bend endpoint ownership.");
                    var sweep = atStart ? inner.Width : -inner.Width;
                    var expectedEndAngle = atStart ? inner.Start + inner.Width : inner.Start;
                    if (AngularCoverage.Distance(CarrierRegions.Angle(support, end.Value, policy), expectedEndAngle) > tolerance)
                        throw new CadException("DamagedAnnularInterface", "Bend interfaces do not bound its angular component.");
                    var st = support.Axis.Cross((start.Value - support.Location).Normalize(policy.BaseMm)).Normalize(policy.RelativeFloor) * Math.Sign(sweep);
                    var et = support.Axis.Cross((end.Value - support.Location).Normalize(policy.BaseMm)).Normalize(policy.RelativeFloor) * Math.Sign(sweep);
                    segments.Add(new CarrierSegment(CarrierSegmentKind.Arc, start, end, st, et, support.Location, support.Axis,
                        support.MajorRadiusMm, sweep, support.MajorRadiusMm * Math.Abs(sweep), inner.FaceIndices, outer.FaceIndices));
                }
                else
                {
                    Vec3 tangent;
                    if (start.HasValue && end.HasValue) tangent = (end.Value - start.Value).Normalize(policy.RecognizeLinearMm);
                    else if (inn.Nodes.Length == 1) tangent = support.Axis;
                    else
                    {
                        var adjacentIndex = i == 0 ? 1 : i - 1;
                        var bend = regions[inn.Nodes[adjacentIndex]];
                        var bendStart = inn.Rings[adjacentIndex - 1].Center;
                        var sign = AngularCoverage.Distance(CarrierRegions.Angle(bend.Support, bendStart, policy), bend.Start) <= policy.RecognizeLinearMm / bend.Support.MajorRadiusMm ? 1 : -1;
                        var interfacePoint = i == 0 ? end.Value : start.Value;
                        tangent = bend.Support.Axis.Cross((interfacePoint - bend.Support.Location).Normalize(policy.BaseMm)).Normalize(policy.RelativeFloor) * sign;
                    }
                    if (!CarrierInterfaces.Parallel(tangent, support.Axis, policy)) throw new CadException("AmbiguousCarrier", "Line traversal is inconsistent with its axis.");
                    segments.Add(new CarrierSegment(CarrierSegmentKind.Line, start, end, tangent, tangent, null, null, null, null,
                        start.HasValue && end.HasValue ? (end.Value - start.Value).Length : (double?)null, inner.FaceIndices, outer.FaceIndices));
                }
            }
            for (int i = 1; i < segments.Count; i++)
            {
                var a = segments[i - 1].EndTangent.Normalize(policy.RelativeFloor); var b = segments[i].StartTangent.Normalize(policy.RelativeFloor);
                if (Math.Atan2(a.Cross(b).Length, a.Dot(b)) > policy.RecognizeAngularRad) throw new CadException("AmbiguousCarrier", "Ordered carrier is not G1 continuous.");
            }
            var selected = segments.SelectMany(x => x.InnerFaceIndices.Concat(x.OuterFaceIndices)).ToArray();
            if (selected.Distinct().Count() != selected.Length) throw new CadException("AmbiguousCarrier", "Bounded carrier face ownership is duplicated.");
            var interfaces = inn.Rings.Select((ring, i) => new CarrierInterface(ring.Center, ring.Axis, ring.EdgeIndices, outn.Rings[i].EdgeIndices));
            return new CarrierChain(inn.Radius, outn.Radius, segments, interfaces, observation.Topology.Patches,
                observation.Topology.Patches.Select(x => x.FaceIndex).Except(selected));
        }

        private static List<SkinChain> SkinChains(IReadOnlyList<CarrierRegion> regions, IReadOnlyList<CarrierRing> rings, NumericalPolicy policy)
        {
            var byNode = regions.ToDictionary(x => x.Id, x => rings.Where(r => r.Cylinder == x.Id || r.Torus == x.Id).ToArray());
            var seen = new HashSet<int>(); var result = new List<SkinChain>();
            foreach (var region in regions)
            {
                if (seen.Contains(region.Id)) continue;
                var nodes = new List<int>(); var pending = new Stack<int>(); pending.Push(region.Id); seen.Add(region.Id);
                while (pending.Count > 0)
                {
                    var current = pending.Pop(); nodes.Add(current);
                    foreach (var ring in byNode[current])
                    {
                        var other = ring.Cylinder == current ? ring.Torus : ring.Cylinder;
                        if (seen.Add(other)) pending.Push(other);
                    }
                }
                if (nodes.Any(n => byNode[n].Length > 2)) throw new CadException("BranchCarrier", "A bounded carrier skin region has more than two interfaces.");
                if (nodes.Count == 1)
                {
                    if (region.Support.Kind == AnalyticSupportKind.Cylinder) result.Add(new SkinChain { Nodes = new[] { region.Id }, Rings = Array.Empty<CarrierRing>(), Radius = region.Support.RadiusMm });
                    continue;
                }
                var terminals = nodes.Where(n => byNode[n].Length == 1 && regions[n].Support.Kind == AnalyticSupportKind.Cylinder).ToArray();
                if (terminals.Length != 2 || nodes.Any(n => regions[n].Support.Kind == AnalyticSupportKind.Torus && byNode[n].Length != 2)) continue;
                foreach (var a in nodes) foreach (var b in nodes)
                    if (Math.Abs(regions[a].Support.RadiusMm - regions[b].Support.RadiusMm) > policy.RecognizeLinearMm)
                        throw new CadException("AmbiguousCarrier", "Section-radius tolerance chain is inconsistent.");
                var root = terminals.OrderBy(n => byNode[n][0].Center.X).ThenBy(n => byNode[n][0].Center.Y).ThenBy(n => byNode[n][0].Center.Z).First();
                var ordered = new List<int>(); var links = new List<CarrierRing>(); int previous = -1, currentNode = root;
                while (true)
                {
                    ordered.Add(currentNode);
                    var choices = byNode[currentNode].Where(r => (r.Cylinder == currentNode ? r.Torus : r.Cylinder) != previous).ToArray();
                    if (choices.Length == 0) break;
                    if (choices.Length != 1 || ordered.Count > nodes.Count) throw new CadException("AmbiguousCarrier", "Carrier skin ordering is ambiguous or cyclic.");
                    var ring = choices[0]; links.Add(ring); previous = currentNode; currentNode = ring.Cylinder == currentNode ? ring.Torus : ring.Cylinder;
                }
                if (ordered.Count == nodes.Count) result.Add(new SkinChain { Nodes = ordered.ToArray(), Rings = links.ToArray(), Radius = regions[root].Support.RadiusMm });
            }
            return result;
        }

        private static bool Correspond(SkinChain a, SkinChain b, IReadOnlyList<CarrierRegion> regions, NumericalPolicy policy)
        {
            if (a.Nodes.Length != b.Nodes.Length) return false;
            for (int i = 0; i < a.Nodes.Length; i++)
                if (!CarrierRegions.CenterlinesCorrespond(regions[a.Nodes[i]], regions[b.Nodes[i]], policy)) return false;
            for (int i = 0; i < a.Rings.Length; i++) if ((a.Rings[i].Center - b.Rings[i].Center).Length > policy.RecognizeLinearMm) return false;
            return true;
        }
        private static SkinChain Reversed(SkinChain skin) => new SkinChain { Nodes = skin.Nodes.Reverse().ToArray(), Rings = skin.Rings.Reverse().ToArray(), Radius = skin.Radius };
    }
}
