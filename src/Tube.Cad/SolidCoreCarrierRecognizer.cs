using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Macad.Occt;
using Tube.Domain;

namespace Tube.Cad
{
    public static class SolidCoreCarrierRecognizer
    {
        private sealed class OuterSkinChain
        {
            internal int[] Nodes;
            internal CarrierRing[] Rings;
            internal double Radius;
            internal Vec3? ClosedLoopSplitMidpoint;
        }

        internal static (NumericalPolicy Policy, CarrierChain Chain, SurfaceTopologySnapshot Topology) ResolvePolicyAndOuterCarrier(
            TopoDS_Shape shape,
            PreextractedCarrierData preextracted,
            SolidFacts f,
            CancellationToken cancellation)
        {
            if (shape == null || shape.IsNull())
                throw new CadException("EmptyShape", "Solid-core carrier recognition requires a non-null solid.");
            if (preextracted == null)
                throw new ArgumentNullException(nameof(preextracted));
            if (f == null)
                throw new ArgumentNullException(nameof(f));

            var (outwardFlags, faceAreas, totalArea) = InspectOutwardTubularFaces(shape, preextracted.Topology.Patches);
            if (totalArea <= 1e-6)
                throw new CadException("CarrierNotFound", "Solid has zero surface area.");

            var magnitude = new[] { f.MinX, f.MinY, f.MinZ, f.MaxX, f.MaxY, f.MaxZ }.Max(x => Math.Abs(x));

            // Group candidate outer diameters strictly from convex outward-normal cylindrical/toroidal faces
            var rawRadii = new List<double>();
            for (int i = 0; i < preextracted.Topology.Patches.Count; i++)
            {
                var p = preextracted.Topology.Patches[i];
                if (p.Support == null || !outwardFlags[i])
                    continue;
                double r = p.Support.RadiusMm;
                if (r < 3.0) // OD >= 6.0 mm minimum for structural solid-core bar/tube
                    continue;
                if (!rawRadii.Any(existing => Math.Abs(existing - r) <= 0.03))
                    rawRadii.Add(r);
            }

            // Rank candidate radii by outward skin area share (>= 35% of total solid area)
            var candidateDiameters = rawRadii
                .Select(r =>
                {
                    double area = 0.0;
                    for (int i = 0; i < preextracted.Topology.Patches.Count; i++)
                    {
                        var p = preextracted.Topology.Patches[i];
                        if (p.Support != null && outwardFlags[i] && Math.Abs(p.Support.RadiusMm - r) <= 0.03)
                            area += faceAreas[i];
                    }
                    return (Diameter: 2.0 * r, AreaShare: area / totalArea);
                })
                .Where(c => c.AreaShare >= 0.35)
                .OrderByDescending(c => c.AreaShare)
                .Select(c => c.Diameter)
                .ToArray();

            if (candidateDiameters.Length == 0 || candidateDiameters.Length > 16)
                throw new CadException("CarrierNotFound", "No dominant convex outer cylindrical/toroidal skin was found.");

            NumericalPolicy accepted = null;
            CarrierChain acceptedChain = null;
            Exception last = null;

            foreach (double diameter in candidateDiameters)
            {
                cancellation.ThrowIfCancellationRequested();
                NumericalPolicy candidatePolicy;
                try
                {
                    candidatePolicy = NumericalPolicy.Create(f.MaxToleranceMm, f.NativeLinearResolutionMm, magnitude, diameter);
                }
                catch (ArgumentOutOfRangeException error)
                {
                    throw new CadException("QualityFailure", "Source entity tolerance or coordinate magnitude exceeds the 0.005 mm working policy guard: " + error.Message, error);
                }

                try
                {
                    var chain = RecognizeOuterFromPreextracted(preextracted, outwardFlags, candidatePolicy);
                    if (Math.Abs(chain.OuterDiameterMm - diameter) > candidatePolicy.RecognizeLinearMm)
                        continue;

                    var canonicalPolicy = NumericalPolicy.Create(f.MaxToleranceMm, f.NativeLinearResolutionMm, magnitude, chain.OuterDiameterMm);
                    if (canonicalPolicy.NominalOdMm != diameter)
                        chain = RecognizeOuterFromPreextracted(preextracted, outwardFlags, canonicalPolicy);

                    if (accepted != null && Math.Abs(accepted.NominalOdMm - chain.OuterDiameterMm) > canonicalPolicy.RecognizeLinearMm)
                        throw new CadException("AmbiguousCarrier", "Multiple outer diameters admit solid-core carrier chains.");

                    accepted = canonicalPolicy;
                    acceptedChain = chain;
                }
                catch (CadException ex)
                {
                    last = ex;
                }
            }

            if (accepted == null || acceptedChain == null)
                throw last ?? new CadException("CarrierNotFound", "No self-consistent outer-skin carrier chain was found.");

            return (accepted, acceptedChain, preextracted.Topology);
        }

        internal static CarrierChain RecognizeOuterFromPreextracted(
            PreextractedCarrierData preextracted,
            bool[] outwardFlags,
            NumericalPolicy policy,
            bool reverse = false)
        {
            if (preextracted == null) throw new ArgumentNullException(nameof(preextracted));
            if (outwardFlags == null) throw new ArgumentNullException(nameof(outwardFlags));
            if (policy == null) throw new ArgumentNullException(nameof(policy));

            double targetRadius = 0.5 * policy.NominalOdMm;
            var fullObs = CarrierObservationReader.BindObservation(preextracted, policy);
            var origPatches = fullObs.Topology.Patches;

            var allowedFaces = new HashSet<int>();
            var filteredPatches = new SurfacePatch[origPatches.Count];
            for (int i = 0; i < origPatches.Count; i++)
            {
                var p = origPatches[i];
                if (p.Support != null &&
                    i < outwardFlags.Length &&
                    outwardFlags[i] &&
                    Math.Abs(p.Support.RadiusMm - targetRadius) <= policy.RecognizeLinearMm)
                {
                    filteredPatches[i] = p;
                    allowedFaces.Add(i);
                }
                else
                {
                    filteredPatches[i] = new SurfacePatch(p.FaceIndex, p.NativeType, null, p.UMin, p.UMax, p.VMin, p.VMax);
                }
            }

            if (allowedFaces.Count == 0)
                throw new CadException("CarrierNotFound", "No outward-normal patches match candidate OD.");

            var filteredTopology = new SurfaceTopologySnapshot(filteredPatches, fullObs.Topology.Edges);
            var filteredRanges = fullObs.Ranges.Where(r => allowedFaces.Contains(r.FaceIndex)).ToArray();
            var filteredObs = new CarrierObservation(filteredTopology, filteredRanges);

            var regions = CarrierRegions.Build(filteredObs, policy);
            var rings = CarrierInterfaces.Build(filteredObs, regions, policy);
            var skins = BuildOuterSkinChains(regions, rings, fullObs.Topology, policy);

            if (skins.Count == 0)
                throw new CadException("CarrierNotFound", "No continuous outer-skin carrier chain was found.");
            if (skins.Count != 1)
                throw new CadException("AmbiguousCarrier", "Outer tubular skin is disconnected into multiple chains.");

            var outn = reverse ? Reversed(skins[0]) : skins[0];
            bool isClosedSplit = outn.ClosedLoopSplitMidpoint.HasValue;
            var segments = new List<CarrierSegment>(outn.Nodes.Length);

            for (int i = 0; i < outn.Nodes.Length; i++)
            {
                var outer = regions[outn.Nodes[i]];
                var support = outer.Support;
                Vec3? start = i > 0 ? outn.Rings[i - 1].Center : (Vec3?)null;
                Vec3? end = i < outn.Rings.Length ? outn.Rings[i].Center : (Vec3?)null;

                if (support.Kind == AnalyticSupportKind.Torus)
                {
                    var angle = CarrierRegions.Angle(support, start.Value, policy);
                    var tolerance = policy.RecognizeLinearMm / support.MajorRadiusMm;
                    var atStart = AngularCoverage.Distance(angle, outer.Start) <= tolerance;
                    var atEnd = AngularCoverage.Distance(angle, outer.Start + outer.Width) <= tolerance;
                    if (atStart == atEnd || outer.Width >= AngularCoverage.Tau - tolerance)
                        throw new CadException("AmbiguousCarrier", "Unresolved bounded bend endpoint ownership on solid-core outer skin.");
                    var sweep = atStart ? outer.Width : -outer.Width;
                    var expectedEndAngle = atStart ? outer.Start + outer.Width : outer.Start;
                    if (AngularCoverage.Distance(CarrierRegions.Angle(support, end.Value, policy), expectedEndAngle) > tolerance)
                        throw new CadException("DamagedAnnularInterface", "Outer bend interfaces do not bound its angular component.");

                    var st = support.Axis.Cross((start.Value - support.Location).Normalize(policy.BaseMm)).Normalize(policy.RelativeFloor) * Math.Sign(sweep);
                    var et = support.Axis.Cross((end.Value - support.Location).Normalize(policy.BaseMm)).Normalize(policy.RelativeFloor) * Math.Sign(sweep);
                    segments.Add(new CarrierSegment(
                        CarrierSegmentKind.Arc,
                        start,
                        end,
                        st,
                        et,
                        support.Location,
                        support.Axis,
                        support.MajorRadiusMm,
                        sweep,
                        support.MajorRadiusMm * Math.Abs(sweep),
                        Array.Empty<int>(),
                        outer.FaceIndices));
                }
                else
                {
                    Vec3 tangent;
                    double? explicitLen = null;
                    if (start.HasValue && end.HasValue)
                    {
                        tangent = (end.Value - start.Value).Normalize(policy.RecognizeLinearMm);
                        explicitLen = (end.Value - start.Value).Length;
                    }
                    else if (isClosedSplit && outn.ClosedLoopSplitMidpoint.HasValue)
                    {
                        var splitM = outn.ClosedLoopSplitMidpoint.Value;
                        if (i == 0 && end.HasValue)
                        {
                            tangent = (end.Value - splitM).Normalize(policy.RecognizeLinearMm);
                            explicitLen = (end.Value - splitM).Length;
                        }
                        else if (i == outn.Nodes.Length - 1 && start.HasValue)
                        {
                            tangent = (splitM - start.Value).Normalize(policy.RecognizeLinearMm);
                            explicitLen = (splitM - start.Value).Length;
                        }
                        else
                        {
                            throw new CadException("AmbiguousCarrier", "Unexpected null endpoint on closed-loop split carrier.");
                        }
                    }
                    else if (outn.Nodes.Length == 1)
                    {
                        tangent = support.Axis;
                    }
                    else
                    {
                        var adjacentIndex = i == 0 ? 1 : i - 1;
                        var bend = regions[outn.Nodes[adjacentIndex]];
                        var bendStart = outn.Rings[adjacentIndex - 1].Center;
                        var sign = AngularCoverage.Distance(CarrierRegions.Angle(bend.Support, bendStart, policy), bend.Start) <= policy.RecognizeLinearMm / bend.Support.MajorRadiusMm ? 1 : -1;
                        var interfacePoint = i == 0 ? end.Value : start.Value;
                        tangent = bend.Support.Axis.Cross((interfacePoint - bend.Support.Location).Normalize(policy.BaseMm)).Normalize(policy.RelativeFloor) * sign;
                    }

                    if (!CarrierInterfaces.Parallel(tangent, support.Axis, policy))
                        throw new CadException("AmbiguousCarrier", "Solid-core line traversal is inconsistent with its cylinder axis.");

                    // For closed-loop split, Seg 0 owns outer.FaceIndices and Seg Last owns Empty so every B-rep face has 1 unique owner
                    var ownedOuterFaces = (isClosedSplit && i == outn.Nodes.Length - 1)
                        ? (IEnumerable<int>)Array.Empty<int>()
                        : outer.FaceIndices;

                    segments.Add(new CarrierSegment(
                        CarrierSegmentKind.Line,
                        start,
                        end,
                        tangent,
                        tangent,
                        null,
                        null,
                        null,
                        null,
                        explicitLen,
                        Array.Empty<int>(),
                        ownedOuterFaces));
                }
            }

            for (int i = 1; i < segments.Count; i++)
            {
                var a = segments[i - 1].EndTangent.Normalize(policy.RelativeFloor);
                var b = segments[i].StartTangent.Normalize(policy.RelativeFloor);
                if (Math.Atan2(a.Cross(b).Length, a.Dot(b)) > policy.RecognizeAngularRad)
                    throw new CadException("AmbiguousCarrier", "Ordered solid-core outer carrier is not G1 continuous.");
            }

            var selected = segments.SelectMany(x => x.OuterFaceIndices).ToArray();
            if (selected.Distinct().Count() != selected.Length)
                throw new CadException("AmbiguousCarrier", "Solid-core outer carrier face ownership is duplicated.");

            var interfaces = outn.Rings.Select(ring => new CarrierInterface(ring.Center, ring.Axis, Array.Empty<int>(), ring.EdgeIndices));
            var payload = origPatches.Select(x => x.FaceIndex).Except(selected);
            return new CarrierChain(0.0, outn.Radius, segments, interfaces, origPatches, payload, outn.ClosedLoopSplitMidpoint);
        }

        internal static (bool[] OutwardFlags, double[] FaceAreas, double TotalAreaMm2) InspectOutwardTubularFaces(
            TopoDS_Shape shape,
            IReadOnlyList<SurfacePatch> patches)
        {
            var outward = new bool[patches.Count];
            var areas = new double[patches.Count];
            double totalArea = 0.0;

            using (var props = new GProp_GProps())
            using (var exp = new TopExp_Explorer(shape, TopAbs_ShapeEnum.FACE, TopAbs_ShapeEnum.SHAPE))
            {
                int idx = 0;
                for (; exp.More() && idx < patches.Count; exp.Next(), idx++)
                {
                    using var fs = exp.Current();
                    using var face = fs.ToFace();
                    BRepGProp.SurfaceProperties(face, props, false, false);
                    double area = Math.Max(0.0, props.Mass());
                    areas[idx] = area;
                    totalArea += area;

                    var patch = patches[idx];
                    if (patch.Support == null)
                        continue;

                    outward[idx] = IsOutwardTubularFace(face, patch);
                }
            }

            return (outward, areas, totalArea);
        }

        internal static bool IsOutwardTubularFace(TopoDS_Face face, SurfacePatch patch)
        {
            if (face == null || patch?.Support == null)
                return false;

            using var adaptor = new BRepAdaptor_Surface(face, false);
            double uMid = 0.5 * (patch.UMin + patch.UMax);
            double vMid = 0.5 * (patch.VMin + patch.VMax);
            var p = new Pnt();
            var du = new Vec();
            var dv = new Vec();
            adaptor.D1(uMid, vMid, ref p, ref du, ref dv);

            var nGeom = du.Crossed(dv);
            double sign = face.Orientation() == TopAbs_Orientation.REVERSED ? -1.0 : 1.0;
            var nMat = new Vec3(nGeom.X * sign, nGeom.Y * sign, nGeom.Z * sign);
            var pt = new Vec3(p.X, p.Y, p.Z);

            var sup = patch.Support;
            if (sup.Kind == AnalyticSupportKind.Cylinder)
            {
                var delta = pt - sup.Location;
                var rad = delta - sup.Axis * delta.Dot(sup.Axis);
                return nMat.Dot(rad) > 0.0;
            }
            else
            {
                var delta = pt - sup.Location;
                var inPlane = delta - sup.Axis * delta.Dot(sup.Axis);
                if (inPlane.Length <= 1e-9)
                    return false;
                var spinePt = sup.Location + inPlane.Normalize(1e-12) * sup.MajorRadiusMm;
                var radMinor = pt - spinePt;
                return nMat.Dot(radMinor) > 0.0;
            }
        }

        private static List<OuterSkinChain> BuildOuterSkinChains(
            IReadOnlyList<CarrierRegion> regions,
            IReadOnlyList<CarrierRing> rings,
            SurfaceTopologySnapshot fullTopology,
            NumericalPolicy policy)
        {
            var byNode = regions.ToDictionary(x => x.Id, x => rings.Where(r => r.Cylinder == x.Id || r.Torus == x.Id).ToArray());
            var seen = new HashSet<int>();
            var result = new List<OuterSkinChain>();

            foreach (var region in regions)
            {
                if (seen.Contains(region.Id))
                    continue;
                var nodes = new List<int>();
                var pending = new Stack<int>();
                pending.Push(region.Id);
                seen.Add(region.Id);

                while (pending.Count > 0)
                {
                    var current = pending.Pop();
                    nodes.Add(current);
                    foreach (var ring in byNode[current])
                    {
                        var other = ring.Cylinder == current ? ring.Torus : ring.Cylinder;
                        if (seen.Add(other))
                            pending.Push(other);
                    }
                }

                if (nodes.Any(n => byNode[n].Length > 2))
                    throw new CadException("BranchCarrier", "A solid-core outer skin region has more than two interfaces.");

                if (nodes.Count == 1)
                {
                    if (region.Support.Kind == AnalyticSupportKind.Cylinder)
                    {
                        result.Add(new OuterSkinChain
                        {
                            Nodes = new[] { region.Id },
                            Rings = Array.Empty<CarrierRing>(),
                            Radius = region.Support.RadiusMm
                        });
                    }
                    continue;
                }

                foreach (var a in nodes)
                {
                    foreach (var b in nodes)
                    {
                        if (Math.Abs(regions[a].Support.RadiusMm - regions[b].Support.RadiusMm) > policy.RecognizeLinearMm)
                            throw new CadException("AmbiguousCarrier", "Solid-core outer section-radius tolerance chain is inconsistent.");
                    }
                }

                var terminals = nodes.Where(n => byNode[n].Length == 1 && regions[n].Support.Kind == AnalyticSupportKind.Cylinder).ToArray();

                // Closed cyclic hoop (e.g., welded bumper hoop with 0 free ends: every Cylinder and Torus has degree == 2)
                if (terminals.Length == 0 && nodes.Count >= 4 && nodes.All(n => byNode[n].Length == 2))
                {
                    if (TryOpenClosedLoopAtCanonicalStraight(nodes, regions, byNode, fullTopology, policy, out var closedChain))
                        result.Add(closedChain);
                    continue;
                }

                if (terminals.Length != 2 || nodes.Any(n => regions[n].Support.Kind == AnalyticSupportKind.Torus && byNode[n].Length != 2))
                    continue;

                var root = terminals
                    .OrderBy(n => byNode[n][0].Center.X)
                    .ThenBy(n => byNode[n][0].Center.Y)
                    .ThenBy(n => byNode[n][0].Center.Z)
                    .First();

                var ordered = new List<int>();
                var links = new List<CarrierRing>();
                int previous = -1, currentNode = root;
                while (true)
                {
                    ordered.Add(currentNode);
                    var choices = byNode[currentNode].Where(r => (r.Cylinder == currentNode ? r.Torus : r.Cylinder) != previous).ToArray();
                    if (choices.Length == 0)
                        break;
                    if (choices.Length != 1 || ordered.Count > nodes.Count)
                        throw new CadException("AmbiguousCarrier", "Solid-core outer skin ordering is ambiguous or cyclic.");
                    var ring = choices[0];
                    links.Add(ring);
                    previous = currentNode;
                    currentNode = ring.Cylinder == currentNode ? ring.Torus : ring.Cylinder;
                }

                if (ordered.Count == nodes.Count)
                {
                    result.Add(new OuterSkinChain
                    {
                        Nodes = ordered.ToArray(),
                        Rings = links.ToArray(),
                        Radius = regions[root].Support.RadiusMm
                    });
                }
            }

            return result;
        }

        private static bool TryOpenClosedLoopAtCanonicalStraight(
            List<int> componentNodes,
            IReadOnlyList<CarrierRegion> regions,
            Dictionary<int, CarrierRing[]> byNode,
            SurfaceTopologySnapshot fullTopology,
            NumericalPolicy policy,
            out OuterSkinChain openedChain)
        {
            openedChain = null;
            var cylNodes = componentNodes.Where(n => regions[n].Support.Kind == AnalyticSupportKind.Cylinder).ToArray();
            if (cylNodes.Length < 2)
                return false;

            // Find the longest payload-free straight cylinder segment to place the canonical butt-weld split plane
            int bestCyl = -1;
            double bestLen = -1.0;
            Vec3 bestMid = default;
            CarrierRing bestFirstExitRing = null;

            foreach (int cylId in cylNodes)
            {
                var adjRings = byNode[cylId];
                if (adjRings.Length != 2)
                    continue;
                var rA = adjRings[0];
                var rB = adjRings[1];

                // Verify pure cylinder (every boundary edge of cylFaces is either internal seam or in rA/rB)
                var cylFaceSet = new HashSet<int>(regions[cylId].FaceIndices);
                var ringEdgeSet = new HashSet<int>(rA.EdgeIndices.Concat(rB.EdgeIndices));
                bool hasAttachedPayload = false;
                foreach (var edge in fullTopology.Edges)
                {
                    if (!edge.FaceIndices.Any(cylFaceSet.Contains))
                        continue;
                    if (!edge.FaceIndices.All(cylFaceSet.Contains) && !ringEdgeSet.Contains(edge.EdgeIndex))
                    {
                        hasAttachedPayload = true;
                        break;
                    }
                }
                if (hasAttachedPayload)
                    continue;

                double segLen = (rB.Center - rA.Center).Length;
                if (segLen <= 4.0 * policy.RecognizeLinearMm)
                    continue;

                var mid = (rA.Center + rB.Center) * 0.5;
                if (segLen > bestLen + 0.01 ||
                    (Math.Abs(segLen - bestLen) <= 0.01 && CompareVec3(mid, bestMid) < 0))
                {
                    bestCyl = cylId;
                    bestLen = segLen;
                    bestMid = mid;
                    bestFirstExitRing = CompareVec3(rA.Center, rB.Center) <= 0 ? rA : rB;
                }
            }

            if (bestCyl < 0 || bestFirstExitRing == null)
                return false;

            // Walk full cycle starting at bestCyl -> bestFirstExitRing -> ... -> back to bestCyl
            var orderedNodes = new List<int>(componentNodes.Count + 1) { bestCyl };
            var orderedRings = new List<CarrierRing>(componentNodes.Count);
            CarrierRing currentRing = bestFirstExitRing;
            int currentNode = bestCyl;

            for (int step = 0; step < componentNodes.Count; step++)
            {
                orderedRings.Add(currentRing);
                int nextNode = currentRing.Cylinder == currentNode ? currentRing.Torus : currentRing.Cylinder;
                orderedNodes.Add(nextNode);
                if (nextNode == bestCyl)
                    break;
                var nextChoices = byNode[nextNode].Where(r => !ReferenceEquals(r, currentRing)).ToArray();
                if (nextChoices.Length != 1)
                    return false;
                currentRing = nextChoices[0];
                currentNode = nextNode;
            }

            if (orderedNodes.Count != componentNodes.Count + 1 ||
                orderedRings.Count != componentNodes.Count ||
                orderedNodes[orderedNodes.Count - 1] != bestCyl)
                return false;

            openedChain = new OuterSkinChain
            {
                Nodes = orderedNodes.ToArray(),
                Rings = orderedRings.ToArray(),
                Radius = regions[bestCyl].Support.RadiusMm,
                ClosedLoopSplitMidpoint = bestMid
            };
            return true;
        }

        private static int CompareVec3(Vec3 a, Vec3 b)
        {
            int c = Math.Round(a.X, 3).CompareTo(Math.Round(b.X, 3));
            if (c != 0) return c;
            c = Math.Round(a.Y, 3).CompareTo(Math.Round(b.Y, 3));
            if (c != 0) return c;
            return Math.Round(a.Z, 3).CompareTo(Math.Round(b.Z, 3));
        }

        private static OuterSkinChain Reversed(OuterSkinChain skin) => new OuterSkinChain
        {
            Nodes = skin.Nodes.Reverse().ToArray(),
            Rings = skin.Rings.Reverse().ToArray(),
            Radius = skin.Radius,
            ClosedLoopSplitMidpoint = skin.ClosedLoopSplitMidpoint
        };
    }
}
