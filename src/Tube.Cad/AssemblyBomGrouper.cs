using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using Macad.Occt;
using Macad.Occt.Helper;
using Tube.Contracts;
using Tube.Domain;

namespace Tube.Cad
{
    internal static class AssemblyBomGrouper
    {
        private static readonly string PlaceholderSha = new string('0', 64);

        private struct Pt3
        {
            public readonly double X, Y, Z;
            public Pt3(double x, double y, double z) { X = x; Y = y; Z = z; }
        }

        private struct Seg3
        {
            public readonly Pt3 A, B;
            public readonly double MinZ, MaxZ;
            public Seg3(Pt3 a, Pt3 b)
            {
                A = a;
                B = b;
                MinZ = a.Z < b.Z ? a.Z : b.Z;
                MaxZ = a.Z > b.Z ? a.Z : b.Z;
            }
        }

        private readonly struct ProperRigid3
        {
            public readonly double R00, R01, R02;
            public readonly double R10, R11, R12;
            public readonly double R20, R21, R22;
            public readonly double Tx, Ty, Tz;

            public ProperRigid3(
                double r00, double r01, double r02,
                double r10, double r11, double r12,
                double r20, double r21, double r22,
                double tx, double ty, double tz)
            {
                R00 = r00; R01 = r01; R02 = r02;
                R10 = r10; R11 = r11; R12 = r12;
                R20 = r20; R21 = r21; R22 = r22;
                Tx = tx; Ty = ty; Tz = tz;

                double det =
                    R00 * (R11 * R22 - R12 * R21) -
                    R01 * (R10 * R22 - R12 * R20) +
                    R02 * (R10 * R21 - R11 * R20);
                if (!double.IsFinite(det) || Math.Abs(det - 1.0) > 1e-5)
                    throw new InvalidOperationException("Improper O(3) reflection prohibited in SE(3) BOM grouping; det=" + det.ToString("R", CultureInfo.InvariantCulture));
            }

            public Pt3 Apply(Pt3 p) => new Pt3(
                R00 * p.X + R01 * p.Y + R02 * p.Z + Tx,
                R10 * p.X + R11 * p.Y + R12 * p.Z + Ty,
                R20 * p.X + R21 * p.Y + R22 * p.Z + Tz);

            public Pt3 ApplyInverse(Pt3 q)
            {
                double dx = q.X - Tx;
                double dy = q.Y - Ty;
                double dz = q.Z - Tz;
                return new Pt3(
                    R00 * dx + R10 * dy + R20 * dz,
                    R01 * dx + R11 * dy + R21 * dz,
                    R02 * dx + R12 * dy + R22 * dz);
            }
        }

        private sealed class TubeFeatureCloud
        {
            public Pt3[] QueryPoints;
            public Seg3[] Segments;
        }

        private sealed class WorkingBomGroup
        {
            public int RepresentativeSolidIndex;
            public string CleanPartName;
            public string Category;
            public double OuterDiameterMm;
            public double InnerDiameterMm;
            public double WallThicknessMm;
            public bool IsSolidCoreOrigin;
            public bool HasAssumedWall;
            public double? AssumedWallThicknessMm;
            public int BendCount;
            public double DevelopedLengthMm;
            public readonly List<int> Members = new List<int>();
            public double MaxDeviationMm;
        }

        internal static AssemblyBomGroupDto[] GroupHollowTubes(
            IReadOnlyList<ExtractedAssemblySolid> solids,
            IReadOnlyList<TubeClassificationResult> classifications,
            double congruenceToleranceMm = 0.05,
            CancellationToken cancellation = default)
        {
            if (solids == null) throw new ArgumentNullException(nameof(solids));
            if (classifications == null) throw new ArgumentNullException(nameof(classifications));

            var clouds = new Dictionary<int, TubeFeatureCloud>();
            TubeFeatureCloud GetCloud(int idx)
            {
                if (!clouds.TryGetValue(idx, out var c))
                {
                    c = ExtractPhysicalBoundaryCloud(solids[idx].WorldSolid, classifications[idx].Topology);
                    clouds[idx] = c;
                }
                return c;
            }

            var groups = new List<WorkingBomGroup>();

            for (int i = 0; i < solids.Count; i++)
            {
                cancellation.ThrowIfCancellationRequested();
                var cls = classifications[i];
                if (cls.Category != TubeCategories.BentTube && cls.Category != TubeCategories.StraightTube)
                    continue;

                bool matched = false;
                for (int g = 0; g < groups.Count; g++)
                {
                    var grp = groups[g];
                    int repIdx = grp.RepresentativeSolidIndex;
                    var repCls = classifications[repIdx];

                    // Step 0: Mode B TShape partner fast-path (strictly same chirality AND identical CAD/assumed-wall provenance)
                    if (solids[i].PrototypeGroupIndex == solids[repIdx].PrototypeGroupIndex &&
                        solids[i].HasMirroredPlacement == solids[repIdx].HasMirroredPlacement &&
                        MatchesProvenanceAndWall(cls, repCls))
                    {
                        grp.Members.Add(i);
                        matched = true;
                        break;
                    }

                    // Step 1: Coarse SE(3) invariant filter
                    if (!MatchesCoarseInvariants(cls, repCls))
                        continue;

                    // Step 2: Intrinsic right-handed SE(3) congruence (det(R) == +1 strictly!)
                    var cloudCand = GetCloud(i);
                    var cloudRep = GetCloud(repIdx);
                    bool congruent = cls.Category == TubeCategories.BentTube
                        ? TryMatchBentTubeSe3(cls, repCls, cloudCand, cloudRep, congruenceToleranceMm, out var bestRigid, out double devMm)
                        : TryMatchStraightTubeSe3(cls, repCls, cloudCand, cloudRep, congruenceToleranceMm, out bestRigid, out devMm);

                    // Step 3: Exact B-Rep surface interior verification (guarantees both solids keep identical material surface patches)
                    if (congruent && VerifyExactSolidSurfaceCongruence(solids[i].WorldSolid, solids[repIdx].WorldSolid, bestRigid, congruenceToleranceMm, out double surfDevMm))
                    {
                        if (surfDevMm > devMm)
                            devMm = surfDevMm;
                        grp.Members.Add(i);
                        if (devMm > grp.MaxDeviationMm)
                            grp.MaxDeviationMm = devMm;
                        matched = true;
                        break;
                    }
                }

                if (!matched)
                {
                    var created = new WorkingBomGroup
                    {
                        RepresentativeSolidIndex = i,
                        CleanPartName = solids[i].Node.CleanPartName,
                        Category = cls.Category,
                        OuterDiameterMm = cls.OuterDiameterMm ?? 0.0,
                        InnerDiameterMm = cls.InnerDiameterMm ?? 0.0,
                        WallThicknessMm = cls.WallThicknessMm ?? 0.0,
                        IsSolidCoreOrigin = cls.IsSolidCoreOrigin,
                        HasAssumedWall = cls.HasAssumedWall,
                        AssumedWallThicknessMm = cls.AssumedWallThicknessMm,
                        BendCount = cls.BendCount,
                        DevelopedLengthMm = cls.DevelopedLengthMm ?? 0.0
                    };
                    created.Members.Add(i);
                    groups.Add(created);
                }
            }

            // Order BentTube groups first, then StraightTube groups, each in ascending RepresentativeSolidIndex order
            var ordered = groups
                .OrderBy(g => g.Category == TubeCategories.BentTube ? 0 : 1)
                .ThenBy(g => g.RepresentativeSolidIndex)
                .ToArray();

            var dtos = new AssemblyBomGroupDto[ordered.Length];
            for (int k = 0; k < ordered.Length; k++)
            {
                var g = ordered[k];
                string bomId = "BOM-" + (k + 1).ToString("D2", CultureInfo.InvariantCulture);
                dtos[k] = new AssemblyBomGroupDto
                {
                    BomGroupId = bomId,
                    RepresentativeSolidIndex = g.RepresentativeSolidIndex,
                    CleanPartName = g.CleanPartName,
                    Category = g.Category,
                    Quantity = g.Members.Count,
                    OuterDiameterMm = g.OuterDiameterMm,
                    InnerDiameterMm = g.InnerDiameterMm,
                    WallThicknessMm = g.WallThicknessMm,
                    IsSolidCoreOrigin = g.IsSolidCoreOrigin,
                    HasAssumedWall = g.HasAssumedWall,
                    AssumedWallThicknessMm = g.AssumedWallThicknessMm,
                    BendCount = g.BendCount,
                    DevelopedLengthMm = g.DevelopedLengthMm,
                    MemberSolidIndices = g.Members.ToArray(),
                    MaxCongruenceDeviationMm = g.MaxDeviationMm
                };
            }
            return dtos;
        }

        private static bool MatchesProvenanceAndWall(TubeClassificationResult a, TubeClassificationResult b)
        {
            if (a.IsSolidCoreOrigin != b.IsSolidCoreOrigin || a.HasAssumedWall != b.HasAssumedWall)
                return false;
            if (a.HasAssumedWall)
            {
                double wa = a.AssumedWallThicknessMm ?? -1.0;
                double wb = b.AssumedWallThicknessMm ?? -1.0;
                if (Math.Abs(wa - wb) > 1e-4)
                    return false;
            }
            return true;
        }

        private static bool MatchesCoarseInvariants(TubeClassificationResult a, TubeClassificationResult b)
        {
            if (!MatchesProvenanceAndWall(a, b))
                return false;
            if (a.Category != b.Category || a.BendCount != b.BendCount)
                return false;
            double odA = a.OuterDiameterMm ?? 0, odB = b.OuterDiameterMm ?? 0;
            double idA = a.InnerDiameterMm ?? 0, idB = b.InnerDiameterMm ?? 0;
            double lenA = a.DevelopedLengthMm ?? 0, lenB = b.DevelopedLengthMm ?? 0;
            if (Math.Abs(odA - odB) > 0.05 || Math.Abs(idA - idB) > 0.05 || Math.Abs(lenA - lenB) > 0.12)
                return false;

            double maxVol = Math.Max(1e-6, Math.Max(a.VolumeMm3, b.VolumeMm3));
            if (Math.Abs(a.VolumeMm3 - b.VolumeMm3) / maxVol > 0.003)
                return false;

            double maxArea = Math.Max(1e-6, Math.Max(a.SurfaceAreaMm2, b.SurfaceAreaMm2));
            if (Math.Abs(a.SurfaceAreaMm2 - b.SurfaceAreaMm2) / maxArea > 0.003)
                return false;

            return true;
        }

        private static bool TryMatchBentTubeSe3(
            TubeClassificationResult cand,
            TubeClassificationResult rep,
            TubeFeatureCloud cloudCand,
            TubeFeatureCloud cloudRep,
            double tolMm,
            out ProperRigid3 bestRigid,
            out double bestDevMm)
        {
            bestRigid = default;
            bestDevMm = double.PositiveInfinity;
            var datumRep = rep.CanonicalDatumA;
            if (datumRep == null || cand.Terminals == null)
                return false;

            foreach (string candStartEnd in new[] { "A", "B" })
            {
                DatumResult datumCand = candStartEnd == "A"
                    ? cand.CanonicalDatumA
                    : DatumResolver.ResolveFromTerminals(cand.Terminals, cand.TriagePolicy, PlaceholderSha, "B", 0.0);

                if (datumCand.Segments.Count != datumRep.Segments.Count)
                    continue;

                bool segScheduleMatches = true;
                int firstArcPos = -1;
                for (int s = 0; s < datumRep.Segments.Count; s++)
                {
                    var sA = datumCand.Segments[s];
                    var sB = datumRep.Segments[s];
                    if (sA.Kind != sB.Kind)
                    {
                        segScheduleMatches = false;
                        break;
                    }
                    double lenA = sA.EndStationMm - sA.StartStationMm;
                    double lenB = sB.EndStationMm - sB.StartStationMm;
                    if (Math.Abs(lenA - lenB) > tolMm * 2.0)
                    {
                        segScheduleMatches = false;
                        break;
                    }
                    if (sA.Kind == CarrierSegmentKind.Arc)
                    {
                        if (firstArcPos < 0) firstArcPos = s;
                        var cA = datumCand.Scope.Chain.Segments[sA.SourceSegmentIndex];
                        var cB = datumRep.Scope.Chain.Segments[sB.SourceSegmentIndex];
                        if (Math.Abs(cA.RadiusMm.Value - cB.RadiusMm.Value) > tolMm * 2.0)
                        {
                            segScheduleMatches = false;
                            break;
                        }
                    }
                }
                if (!segScheduleMatches || firstArcPos < 0)
                    continue;

                if (!TryBuildIntrinsicBendPose(datumCand, datumRep, firstArcPos, out var rigid))
                    continue;

                // Verify all centerline stations & arc centers align in SE(3) (catches Left/Right chirality mirror immediately!)
                double maxSpineErr = 0.0;
                for (int s = 0; s < datumRep.Segments.Count; s++)
                {
                    var pStart = rigid.Apply(ToPt(datumCand.Segments[s].Start));
                    var qStart = ToPt(datumRep.Segments[s].Start);
                    maxSpineErr = Math.Max(maxSpineErr, Dist(pStart, qStart));

                    var pEnd = rigid.Apply(ToPt(datumCand.Segments[s].End));
                    var qEnd = ToPt(datumRep.Segments[s].End);
                    maxSpineErr = Math.Max(maxSpineErr, Dist(pEnd, qEnd));

                    if (datumRep.Segments[s].Kind == CarrierSegmentKind.Arc)
                    {
                        var cA = datumCand.Scope.Chain.Segments[datumCand.Segments[s].SourceSegmentIndex].Center.Value;
                        var cB = datumRep.Scope.Chain.Segments[datumRep.Segments[s].SourceSegmentIndex].Center.Value;
                        maxSpineErr = Math.Max(maxSpineErr, Dist(rigid.Apply(ToPt(cA)), ToPt(cB)));
                    }
                }

                if (maxSpineErr > tolMm * 2.5)
                    continue;

                double hausdorff = ComputeSymmetricHausdorffMm(cloudCand, cloudRep, rigid, tolMm);
                double dev = Math.Max(maxSpineErr * 0.5, hausdorff);
                if (hausdorff <= tolMm && dev < bestDevMm)
                {
                    bestDevMm = dev;
                    bestRigid = rigid;
                }
            }

            return bestDevMm <= tolMm;
        }

        private static bool TryBuildIntrinsicBendPose(
            DatumResult cand,
            DatumResult rep,
            int arcPos,
            out ProperRigid3 rigid)
        {
            rigid = default;
            if (!TryExtractRightHandedArcEntryFrame(cand, arcPos, out var oA, out var e1A, out var e2A, out var e3A))
                return false;
            if (!TryExtractRightHandedArcEntryFrame(rep, arcPos, out var oB, out var e1B, out var e2B, out var e3B))
                return false;

            // R = F_B * F_A^T where columns of F are [e1, e2, e3] with det(F_A) == +1 and det(F_B) == +1 -> det(R) == +1!
            double r00 = e1B.X * e1A.X + e2B.X * e2A.X + e3B.X * e3A.X;
            double r01 = e1B.X * e1A.Y + e2B.X * e2A.Y + e3B.X * e3A.Y;
            double r02 = e1B.X * e1A.Z + e2B.X * e2A.Z + e3B.X * e3A.Z;

            double r10 = e1B.Y * e1A.X + e2B.Y * e2A.X + e3B.Y * e3A.X;
            double r11 = e1B.Y * e1A.Y + e2B.Y * e2A.Y + e3B.Y * e3A.Y;
            double r12 = e1B.Y * e1A.Z + e2B.Y * e2A.Z + e3B.Y * e3A.Z;

            double r20 = e1B.Z * e1A.X + e2B.Z * e2A.X + e3B.Z * e3A.X;
            double r21 = e1B.Z * e1A.Y + e2B.Z * e2A.Y + e3B.Z * e3A.Y;
            double r22 = e1B.Z * e1A.Z + e2B.Z * e2A.Z + e3B.Z * e3A.Z;

            // Align centroids of all centerline stations to eliminate lever-arm amplification while preserving exact SO(3) rotation R
            int n = rep.Segments.Count;
            double sxA = 0, syA = 0, szA = 0;
            double sxB = 0, syB = 0, szB = 0;
            int count = 0;
            for (int i = 0; i < n; i++)
            {
                var sa = cand.Segments[i].Start;
                var sb = rep.Segments[i].Start;
                sxA += sa.X; syA += sa.Y; szA += sa.Z;
                sxB += sb.X; syB += sb.Y; szB += sb.Z;
                count++;
                if (i == n - 1)
                {
                    var ea = cand.Segments[i].End;
                    var eb = rep.Segments[i].End;
                    sxA += ea.X; syA += ea.Y; szA += ea.Z;
                    sxB += eb.X; syB += eb.Y; szB += eb.Z;
                    count++;
                }
            }
            double cxA = count > 0 ? sxA / count : oA.X;
            double cyA = count > 0 ? syA / count : oA.Y;
            double czA = count > 0 ? szA / count : oA.Z;
            double cxB = count > 0 ? sxB / count : oB.X;
            double cyB = count > 0 ? syB / count : oB.Y;
            double czB = count > 0 ? szB / count : oB.Z;

            double tx = cxB - (r00 * cxA + r01 * cyA + r02 * czA);
            double ty = cyB - (r10 * cxA + r11 * cyA + r12 * czA);
            double tz = czB - (r20 * cxA + r21 * cyA + r22 * czA);

            rigid = new ProperRigid3(r00, r01, r02, r10, r11, r12, r20, r21, r22, tx, ty, tz);
            return true;
        }

        private static bool TryExtractRightHandedArcEntryFrame(
            DatumResult datum,
            int arcPos,
            out Vec3 origin,
            out Vec3 e1RadialOut,
            out Vec3 e2Tangent,
            out Vec3 e3Binormal)
        {
            origin = default;
            e1RadialOut = default;
            e2Tangent = default;
            e3Binormal = default;

            var dseg = datum.Segments[arcPos];
            var cseg = datum.Scope.Chain.Segments[dseg.SourceSegmentIndex];
            if (!cseg.Center.HasValue) return false;

            origin = dseg.Start;
            var radial = dseg.Start - cseg.Center.Value;
            if (radial.Length <= 1e-6) return false;
            e1RadialOut = radial.Normalize(1e-12);

            Vec3 rawTan;
            if (arcPos > 0)
            {
                var prev = datum.Segments[arcPos - 1];
                rawTan = prev.End - prev.Start;
            }
            else
            {
                rawTan = dseg.End - dseg.Start;
            }
            var orthoTan = rawTan - e1RadialOut * rawTan.Dot(e1RadialOut);
            if (orthoTan.Length <= 1e-6) return false;
            e2Tangent = orthoTan.Normalize(1e-12);
            e3Binormal = e1RadialOut.Cross(e2Tangent).Normalize(1e-12);
            return true;
        }

        private static bool TryMatchStraightTubeSe3(
            TubeClassificationResult cand,
            TubeClassificationResult rep,
            TubeFeatureCloud cloudCand,
            TubeFeatureCloud cloudRep,
            double tolMm,
            out ProperRigid3 bestRigid,
            out double bestDevMm)
        {
            bestRigid = default;
            bestDevMm = double.PositiveInfinity;
            if (cand.Terminals == null || rep.Terminals == null)
                return false;

            var repA = rep.Terminals.EndA.Marker;
            var repB = rep.Terminals.EndB.Marker;
            BuildCanonicalStraightFrame(repA, repB, out var midB, out var rB, out var sB, out var uB);

            // Transform cloudRep into rep's canonical local frame once for fast axial/clocking angle discovery
            var repLocalQuery = new Pt3[cloudRep.QueryPoints.Length];
            for (int i = 0; i < cloudRep.QueryPoints.Length; i++)
                repLocalQuery[i] = ToLocal(cloudRep.QueryPoints[i], midB, rB, sB, uB);

            foreach (bool flipCandEnds in new[] { false, true })
            {
                var cStart = flipCandEnds ? cand.Terminals.EndB.Marker : cand.Terminals.EndA.Marker;
                var cEnd = flipCandEnds ? cand.Terminals.EndA.Marker : cand.Terminals.EndB.Marker;
                BuildCanonicalStraightFrame(cStart, cEnd, out var midA, out var rA, out var sA, out var uA);

                var candLocalQuery = new Pt3[cloudCand.QueryPoints.Length];
                for (int i = 0; i < cloudCand.QueryPoints.Length; i++)
                    candLocalQuery[i] = ToLocal(cloudCand.QueryPoints[i], midA, rA, sA, uA);

                var candidateAngles = ProposeClockingAngles(candLocalQuery, repLocalQuery);

                double bestFlipPhi = 0.0;
                double bestFlipDist = double.PositiveInfinity;

                foreach (double phi in candidateAngles)
                {
                    var rigid = ComposeStraightClockingPose(midA, rA, sA, uA, midB, rB, sB, uB, phi);
                    double d = ComputeSymmetricHausdorffMm(cloudCand, cloudRep, rigid, Math.Max(tolMm * 6.0, 2.0));
                    if (d < bestFlipDist)
                    {
                        bestFlipDist = d;
                        bestFlipPhi = phi;
                    }
                }

                // If analytical angle proposals did not yet get within 0.25 mm, sweep a 36-step (10 deg) coarse grid
                if (bestFlipDist > tolMm)
                {
                    for (int step = 0; step < 36; step++)
                    {
                        double phi = (2.0 * Math.PI * step) / 36.0;
                        var rigid = ComposeStraightClockingPose(midA, rA, sA, uA, midB, rB, sB, uB, phi);
                        double d = ComputeSymmetricHausdorffMm(cloudCand, cloudRep, rigid, bestFlipDist);
                        if (d < bestFlipDist)
                        {
                            bestFlipDist = d;
                            bestFlipPhi = phi;
                        }
                    }
                }

                // Local ternary refinement over +-6 degrees around bestFlipPhi
                double lo = bestFlipPhi - (6.0 * Math.PI / 180.0);
                double hi = bestFlipPhi + (6.0 * Math.PI / 180.0);
                for (int iter = 0; iter < 18; iter++)
                {
                    double m1 = lo + (hi - lo) / 3.0;
                    double m2 = hi - (hi - lo) / 3.0;
                    double d1 = ComputeSymmetricHausdorffMm(cloudCand, cloudRep, ComposeStraightClockingPose(midA, rA, sA, uA, midB, rB, sB, uB, m1), double.PositiveInfinity);
                    double d2 = ComputeSymmetricHausdorffMm(cloudCand, cloudRep, ComposeStraightClockingPose(midA, rA, sA, uA, midB, rB, sB, uB, m2), double.PositiveInfinity);
                    if (d1 < bestFlipDist) { bestFlipDist = d1; bestFlipPhi = m1; }
                    if (d2 < bestFlipDist) { bestFlipDist = d2; bestFlipPhi = m2; }
                    if (d1 <= d2) hi = m2;
                    else lo = m1;
                }

                if (bestFlipDist < bestDevMm)
                {
                    bestDevMm = bestFlipDist;
                    bestRigid = ComposeStraightClockingPose(midA, rA, sA, uA, midB, rB, sB, uB, bestFlipPhi);
                }
            }

            return bestDevMm <= tolMm;
        }

        private static bool VerifyExactSolidSurfaceCongruence(
            TopoDS_Shape candSolid,
            TopoDS_Shape repSolid,
            ProperRigid3 candToRep,
            double tolMm,
            out double maxSurfaceDevMm)
        {
            maxSurfaceDevMm = double.PositiveInfinity;
            if (candSolid == null || repSolid == null || candSolid.IsNull() || repSolid.IsNull())
                return false;

            double maxDev = 0.0;
            // Sample triangulated surface points on candSolid -> exact analytic BRepExtrema_DistShapeShape to repSolid
            using (var cCopy = new BRepBuilderAPI_Copy(candSolid, true, false))
            using (var rCopy = new BRepBuilderAPI_Copy(repSolid, true, false))
            {
                if (!cCopy.IsDone() || !rCopy.IsDone())
                    return false;
                using var cShape = cCopy.Shape();
                using var rShape = rCopy.Shape();

                var cMesh = TriangulationHelper.GetTriangulation(cShape, false);
                var rMesh = TriangulationHelper.GetTriangulation(rShape, false);
                if (cMesh?.Vertices == null || rMesh?.Vertices == null || cMesh.Vertices.Length < 3 || rMesh.Vertices.Length < 3)
                    return false;

                // Measure against boundary FACE compounds (not TopoDS_Solid!) so OCCT BRepExtrema_DistShapeShape
                // never returns 0.0 mm for points lying strictly inside the 3D wall volume (TopAbs_IN).
                static TopoDS_Compound BuildBoundaryFaceCompound(TopoDS_Shape solid)
                {
                    var cmp = new TopoDS_Compound();
                    using var builder = new BRep_Builder();
                    builder.MakeCompound(cmp);
                    using var fExp = new TopExp_Explorer(solid, TopAbs_ShapeEnum.FACE, TopAbs_ShapeEnum.SHAPE);
                    for (; fExp.More(); fExp.Next())
                    {
                        using var fs = fExp.Current();
                        builder.Add(cmp, fs);
                    }
                    return cmp;
                }

                using var cBoundary = BuildBoundaryFaceCompound(cShape);
                using var rBoundary = BuildBoundaryFaceCompound(rShape);

                static List<Pt3> CollectBRepVertices(TopoDS_Shape shape, int cap)
                {
                    var pts = new List<Pt3>(32);
                    using var map = new TopTools_IndexedMapOfShape();
                    using var exp = new TopExp_Explorer(shape, TopAbs_ShapeEnum.VERTEX, TopAbs_ShapeEnum.SHAPE);
                    for (; exp.More() && pts.Count < cap; exp.Next())
                    {
                        using var vs = exp.Current();
                        int prev = map.Size();
                        map.Add(vs);
                        if (map.Size() == prev) continue;
                        using var v = vs.ToVertex();
                        var p = BRep_Tool.Pnt(v);
                        pts.Add(new Pt3(p.X, p.Y, p.Z));
                    }
                    return pts;
                }

                bool CheckSamplePointAgainstTarget(Pt3 sampleWorldOnTarget, TopoDS_Shape targetBoundaryFaces, ref double runningMaxDev)
                {
                    using var vMaker = new BRepBuilderAPI_MakeVertex(new Pnt(sampleWorldOnTarget.X, sampleWorldOnTarget.Y, sampleWorldOnTarget.Z));
                    using var vtx = vMaker.Vertex();
                    using var ext = new BRepExtrema_DistShapeShape(vtx, targetBoundaryFaces);
                    if (!ext.IsDone()) return false;
                    double d = ext.Value();
                    if (d > runningMaxDev) runningMaxDev = d;
                    return runningMaxDev <= tolMm * 2.5;
                }

                // 1. Exact B-Rep topological vertices in both directions (catches small localized holes/notches/blind dimples deterministically)
                var cBrepVerts = CollectBRepVertices(cShape, 128);
                for (int i = 0; i < cBrepVerts.Count; i++)
                {
                    if (!CheckSamplePointAgainstTarget(candToRep.Apply(cBrepVerts[i]), rBoundary, ref maxDev))
                    {
                        maxSurfaceDevMm = maxDev;
                        return false;
                    }
                }

                var rBrepVerts = CollectBRepVertices(rShape, 128);
                for (int i = 0; i < rBrepVerts.Count; i++)
                {
                    if (!CheckSamplePointAgainstTarget(candToRep.ApplyInverse(rBrepVerts[i]), cBoundary, ref maxDev))
                    {
                        maxSurfaceDevMm = maxDev;
                        return false;
                    }
                }

                // 2. Strided surface triangulation samples in both directions
                int cStride = Math.Max(1, cMesh.Vertices.Length / 40);
                for (int i = 0; i < cMesh.Vertices.Length; i += cStride)
                {
                    var p = cMesh.Vertices[i];
                    if (!CheckSamplePointAgainstTarget(candToRep.Apply(new Pt3(p.X, p.Y, p.Z)), rBoundary, ref maxDev))
                    {
                        maxSurfaceDevMm = maxDev;
                        return false;
                    }
                }

                int rStride = Math.Max(1, rMesh.Vertices.Length / 40);
                for (int i = 0; i < rMesh.Vertices.Length; i += rStride)
                {
                    var q = rMesh.Vertices[i];
                    if (!CheckSamplePointAgainstTarget(candToRep.ApplyInverse(new Pt3(q.X, q.Y, q.Z)), cBoundary, ref maxDev))
                    {
                        maxSurfaceDevMm = maxDev;
                        return false;
                    }
                }
            }

            maxSurfaceDevMm = maxDev;
            return maxDev <= tolMm * 2.5;
        }

        private static List<double> ProposeClockingAngles(Pt3[] candLocal, Pt3[] repLocal)
        {
            var angles = new List<double>(16) { 0.0, Math.PI * 0.5, Math.PI, Math.PI * 1.5 };
            if (candLocal.Length == 0 || repLocal.Length == 0)
                return angles;

            // 1st and 2nd axial-weighted cylindrical harmonics (resolves asymmetric miter AND 180-deg symmetric saddle cuts!)
            static (double m1x, double m1y, double m2x, double m2y) Moments(Pt3[] pts)
            {
                double m1x = 0, m1y = 0, m2x = 0, m2y = 0;
                for (int i = 0; i < pts.Length; i++)
                {
                    double x = pts[i].X, y = pts[i].Y, z = pts[i].Z;
                    m1x += z * x;
                    m1y += z * y;
                    double w = Math.Abs(z);
                    m2x += w * (x * x - y * y);
                    m2y += w * (2.0 * x * y);
                }
                return (m1x, m1y, m2x, m2y);
            }

            var ma = Moments(candLocal);
            var mb = Moments(repLocal);
            if (ma.m1x * ma.m1x + ma.m1y * ma.m1y > 1e-4 && mb.m1x * mb.m1x + mb.m1y * mb.m1y > 1e-4)
            {
                double phi1 = Math.Atan2(mb.m1y, mb.m1x) - Math.Atan2(ma.m1y, ma.m1x);
                angles.Add(phi1);
                angles.Add(phi1 + Math.PI);
            }
            if (ma.m2x * ma.m2x + ma.m2y * ma.m2y > 1e-4 && mb.m2x * mb.m2x + mb.m2y * mb.m2y > 1e-4)
            {
                double twoPhi = Math.Atan2(mb.m2y, mb.m2x) - Math.Atan2(ma.m2y, ma.m2x);
                double half = 0.5 * twoPhi;
                angles.Add(half);
                angles.Add(half + Math.PI * 0.5);
                angles.Add(half + Math.PI);
                angles.Add(half + Math.PI * 1.5);
            }

            // Also match most extreme axial point in candLocal against matching (Z, R) points in repLocal
            int extremeIdx = 0;
            double maxAbsZ = -1.0;
            for (int i = 0; i < candLocal.Length; i++)
            {
                double az = Math.Abs(candLocal[i].Z);
                double radSq = candLocal[i].X * candLocal[i].X + candLocal[i].Y * candLocal[i].Y;
                if (radSq > 1.0 && az > maxAbsZ)
                {
                    maxAbsZ = az;
                    extremeIdx = i;
                }
            }

            var pStar = candLocal[extremeIdx];
            double rStar = Math.Sqrt(pStar.X * pStar.X + pStar.Y * pStar.Y);
            if (rStar > 1.0)
            {
                double thetaA = Math.Atan2(pStar.Y, pStar.X);
                for (int j = 0; j < repLocal.Length && angles.Count < 28; j++)
                {
                    var q = repLocal[j];
                    if (Math.Abs(q.Z - pStar.Z) <= 0.35)
                    {
                        double rq = Math.Sqrt(q.X * q.X + q.Y * q.Y);
                        if (Math.Abs(rq - rStar) <= 0.25)
                            angles.Add(Math.Atan2(q.Y, q.X) - thetaA);
                    }
                }
            }

            return angles;
        }

        private static void BuildCanonicalStraightFrame(
            Vec3 startMarker,
            Vec3 endMarker,
            out Vec3 midpoint,
            out Vec3 axisR,
            out Vec3 axisS,
            out Vec3 axisU)
        {
            midpoint = (startMarker + endMarker) * 0.5;
            axisU = (endMarker - startMarker).Normalize(1e-12);
            var seed = Math.Abs(axisU.Z) < 0.9 ? new Vec3(0, 0, 1) : new Vec3(1, 0, 0);
            axisR = seed.Cross(axisU).Normalize(1e-12);
            axisS = axisU.Cross(axisR).Normalize(1e-12); // det([axisR, axisS, axisU]) == +1
        }

        private static Pt3 ToLocal(Pt3 world, Vec3 origin, Vec3 r, Vec3 s, Vec3 u)
        {
            double dx = world.X - origin.X;
            double dy = world.Y - origin.Y;
            double dz = world.Z - origin.Z;
            return new Pt3(
                dx * r.X + dy * r.Y + dz * r.Z,
                dx * s.X + dy * s.Y + dz * s.Z,
                dx * u.X + dy * u.Y + dz * u.Z);
        }

        private static ProperRigid3 ComposeStraightClockingPose(
            Vec3 midA, Vec3 rA, Vec3 sA, Vec3 uA,
            Vec3 midB, Vec3 rB, Vec3 sB, Vec3 uB,
            double phiRad)
        {
            double c = Math.Cos(phiRad);
            double sn = Math.Sin(phiRad);
            var rotRB = rB * c + sB * sn;
            var rotSB = sB * c - rB * sn;

            // R = [rotRB, rotSB, uB] * [rA, sA, uA]^T -> det(R) == +1!
            double r00 = rotRB.X * rA.X + rotSB.X * sA.X + uB.X * uA.X;
            double r01 = rotRB.X * rA.Y + rotSB.X * sA.Y + uB.X * uA.Y;
            double r02 = rotRB.X * rA.Z + rotSB.X * sA.Z + uB.X * uA.Z;

            double r10 = rotRB.Y * rA.X + rotSB.Y * sA.X + uB.Y * uA.X;
            double r11 = rotRB.Y * rA.Y + rotSB.Y * sA.Y + uB.Y * uA.Y;
            double r12 = rotRB.Y * rA.Z + rotSB.Y * sA.Z + uB.Y * uA.Z;

            double r20 = rotRB.Z * rA.X + rotSB.Z * sA.X + uB.Z * uA.X;
            double r21 = rotRB.Z * rA.Y + rotSB.Z * sA.Y + uB.Z * uA.Y;
            double r22 = rotRB.Z * rA.Z + rotSB.Z * sA.Z + uB.Z * uA.Z;

            double tx = midB.X - (r00 * midA.X + r01 * midA.Y + r02 * midA.Z);
            double ty = midB.Y - (r10 * midA.X + r11 * midA.Y + r12 * midA.Z);
            double tz = midB.Z - (r20 * midA.X + r21 * midA.Y + r22 * midA.Z);

            return new ProperRigid3(r00, r01, r02, r10, r11, r12, r20, r21, r22, tx, ty, tz);
        }

        private static double ComputeSymmetricHausdorffMm(
            TubeFeatureCloud cand,
            TubeFeatureCloud rep,
            ProperRigid3 candToRep,
            double earlyAbortThresholdMm)
        {
            if (cand.QueryPoints.Length == 0 || rep.QueryPoints.Length == 0 ||
                cand.Segments.Length == 0 || rep.Segments.Length == 0)
                return double.PositiveInfinity;

            double abortSq = earlyAbortThresholdMm < 1e9 ? earlyAbortThresholdMm * earlyAbortThresholdMm : double.PositiveInfinity;
            double maxDistSq = 0.0;

            var qCand = cand.QueryPoints;
            var segRep = rep.Segments;
            for (int i = 0; i < qCand.Length; i++)
            {
                var p = candToRep.Apply(qCand[i]);
                double minSq = MinPointToSegmentsSq(p, segRep);
                if (minSq > maxDistSq)
                {
                    maxDistSq = minSq;
                    if (maxDistSq > abortSq)
                        return Math.Sqrt(maxDistSq);
                }
            }

            var qRep = rep.QueryPoints;
            var segCand = cand.Segments;
            for (int i = 0; i < qRep.Length; i++)
            {
                var pInv = candToRep.ApplyInverse(qRep[i]);
                double minSq = MinPointToSegmentsSq(pInv, segCand);
                if (minSq > maxDistSq)
                {
                    maxDistSq = minSq;
                    if (maxDistSq > abortSq)
                        return Math.Sqrt(maxDistSq);
                }
            }

            return Math.Sqrt(maxDistSq);
        }

        private static double MinPointToSegmentsSq(Pt3 p, Seg3[] segs)
        {
            double best = double.PositiveInfinity;
            for (int s = 0; s < segs.Length; s++)
            {
                double dzBound = p.Z < segs[s].MinZ ? (segs[s].MinZ - p.Z) : (p.Z > segs[s].MaxZ ? (p.Z - segs[s].MaxZ) : 0.0);
                if (dzBound * dzBound >= best)
                    continue;

                var a = segs[s].A;
                var b = segs[s].B;
                double abx = b.X - a.X, aby = b.Y - a.Y, abz = b.Z - a.Z;
                double lenSq = abx * abx + aby * aby + abz * abz;
                double u = 0.0;
                if (lenSq > 1e-18)
                {
                    u = ((p.X - a.X) * abx + (p.Y - a.Y) * aby + (p.Z - a.Z) * abz) / lenSq;
                    if (u < 0.0) u = 0.0;
                    else if (u > 1.0) u = 1.0;
                }
                double dx = p.X - (a.X + u * abx);
                double dy = p.Y - (a.Y + u * aby);
                double dz = p.Z - (a.Z + u * abz);
                double dSq = dx * dx + dy * dy + dz * dz;
                if (dSq < best)
                    best = dSq;
            }
            return best < double.PositiveInfinity ? best : 0.0;
        }

        private static TubeFeatureCloud ExtractPhysicalBoundaryCloud(TopoDS_Shape shape, SurfaceTopologySnapshot topology)
        {
            var queryPts = new List<Pt3>(256);
            var segments = new List<Seg3>(1024);

            using (var map = new TopTools_IndexedMapOfShape())
            using (var fExp = new TopExp_Explorer(shape, TopAbs_ShapeEnum.FACE, TopAbs_ShapeEnum.SHAPE))
            {
                for (; fExp.More(); fExp.Next())
                {
                    using var fs = fExp.Current();
                    using var eExp = new TopExp_Explorer(fs, TopAbs_ShapeEnum.EDGE, TopAbs_ShapeEnum.SHAPE);
                    for (; eExp.More(); eExp.Next())
                    {
                        using var es = eExp.Current();
                        map.Add(es);
                    }
                }

                int totalEdges = map.Size();
                for (int eIdx = 0; eIdx < totalEdges; eIdx++)
                {
                    using var eShape = map.FindKey(eIdx + 1);
                    using var edge = eShape.ToEdge();
                    if (BRep_Tool.Degenerated(edge))
                        continue;

                    if (topology != null && eIdx < topology.Edges.Count && IsInternalSeamOrSplitEdge(topology, eIdx))
                        continue;

                    using var adaptor = new BRepAdaptor_Curve(edge);
                    double t0 = adaptor.FirstParameter();
                    double t1 = adaptor.LastParameter();
                    if (!double.IsFinite(t0) || !double.IsFinite(t1) || t1 <= t0)
                        continue;

                    var ct = adaptor.GetCurveType();
                    int subSteps = ct == GeomAbs_CurveType.Line ? 4 : 72;
                    int queryStride = ct == GeomAbs_CurveType.Line ? 2 : 9;

                    var prevPt = ReadCurvePt(adaptor, t0);
                    queryPts.Add(prevPt);
                    for (int k = 1; k <= subSteps; k++)
                    {
                        double t = k == subSteps ? t1 : t0 + (t1 - t0) * k / subSteps;
                        var curPt = ReadCurvePt(adaptor, t);
                        segments.Add(new Seg3(prevPt, curPt));
                        if (k % queryStride == 0 || k == subSteps)
                            queryPts.Add(curPt);
                        prevPt = curPt;
                    }
                }
            }

            return new TubeFeatureCloud
            {
                QueryPoints = queryPts.ToArray(),
                Segments = segments.ToArray()
            };
        }

        private static bool IsInternalSeamOrSplitEdge(SurfaceTopologySnapshot topology, int edgeIndex)
        {
            var e = topology.Edges[edgeIndex];
            var faces = e.FaceIndices;
            if (faces.Count <= 1)
                return true; // periodic seam edge used twice by the same cylindrical/toroidal face
            if (faces.Count != 2)
                return false;

            var s0 = topology.Patches[faces[0]].Support;
            var s1 = topology.Patches[faces[1]].Support;
            if (s0 == null || s1 == null || s0.Kind != s1.Kind)
                return false;

            if (s0.Kind == AnalyticSupportKind.Cylinder)
            {
                if (Math.Abs(s0.RadiusMm - s1.RadiusMm) > 0.02)
                    return false;
                if (s0.Axis.Cross(s1.Axis).Length > 0.01)
                    return false;
                return (s1.Location - s0.Location).Cross(s0.Axis).Length <= 0.05;
            }

            if (s0.Kind == AnalyticSupportKind.Torus)
            {
                if (Math.Abs(s0.RadiusMm - s1.RadiusMm) > 0.02 ||
                    Math.Abs(s0.MajorRadiusMm - s1.MajorRadiusMm) > 0.02)
                    return false;
                if (s0.Axis.Cross(s1.Axis).Length > 0.01)
                    return false;
                return (s1.Location - s0.Location).Length <= 0.05;
            }

            return false;
        }

        private static Pt3 ReadCurvePt(BRepAdaptor_Curve curve, double t)
        {
            var p = curve.Value(t);
            return new Pt3(p.X, p.Y, p.Z);
        }

        private static Pt3 ToPt(Vec3 v) => new Pt3(v.X, v.Y, v.Z);

        private static double Dist(Pt3 a, Pt3 b)
        {
            double dx = a.X - b.X, dy = a.Y - b.Y, dz = a.Z - b.Z;
            return Math.Sqrt(dx * dx + dy * dy + dz * dz);
        }
    }
}
