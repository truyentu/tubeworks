using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using Macad.Occt;
using Tube.Domain;

namespace Tube.Cad
{
    public static class TubeCategories
    {
        public const string BentTube = "BentTube";
        public const string StraightTube = "StraightTube";
        public const string SolidCoreTubeWarning = "SolidCoreTubeWarning";
        public const string PartialBoreTubeWarning = "PartialBoreTubeWarning";
        public const string TubeWithAttachedFeatureWarning = "TubeWithAttachedFeatureWarning";
        public const string NonTube = "NonTube";
    }

    internal sealed class TubeClassificationResult
    {
        public int SolidIndex { get; internal set; }
        public string Category { get; internal set; } = TubeCategories.NonTube;
        public int FaceCount { get; internal set; }
        public double VolumeMm3 { get; internal set; }
        public double SurfaceAreaMm2 { get; internal set; }
        public double? OuterDiameterMm { get; internal set; }
        public double? InnerDiameterMm { get; internal set; }
        public double? WallThicknessMm { get; internal set; }
        public bool IsSolidCoreOrigin { get; internal set; }
        public bool HasAssumedWall { get; internal set; }
        public double? AssumedWallThicknessMm { get; internal set; }
        public int BendCount { get; internal set; }
        public double? DevelopedLengthMm { get; internal set; }
        public double SkinAreaRatio { get; internal set; }
        public double RadialExcessMm { get; internal set; }
        public string Note { get; internal set; } = string.Empty;

        // Retained for fast SE(3) BOM grouping on BentTube / StraightTube
        internal NumericalPolicy TriagePolicy { get; set; }
        internal CarrierChain CarrierChain { get; set; }
        internal SurfaceTopologySnapshot Topology { get; set; }
        internal ScopeResult Scope { get; set; }
        internal DatumTerminals Terminals { get; set; }
        internal DatumResult CanonicalDatumA { get; set; }

        internal TubeClassificationResult CloneSnapshot() => new TubeClassificationResult
        {
            SolidIndex = SolidIndex,
            Category = Category,
            FaceCount = FaceCount,
            VolumeMm3 = VolumeMm3,
            SurfaceAreaMm2 = SurfaceAreaMm2,
            OuterDiameterMm = OuterDiameterMm,
            InnerDiameterMm = InnerDiameterMm,
            WallThicknessMm = WallThicknessMm,
            IsSolidCoreOrigin = IsSolidCoreOrigin,
            HasAssumedWall = HasAssumedWall,
            AssumedWallThicknessMm = AssumedWallThicknessMm,
            BendCount = BendCount,
            DevelopedLengthMm = DevelopedLengthMm,
            SkinAreaRatio = SkinAreaRatio,
            RadialExcessMm = RadialExcessMm,
            Note = Note,
            TriagePolicy = TriagePolicy,
            CarrierChain = CarrierChain,
            Topology = Topology,
            Scope = Scope,
            Terminals = Terminals,
            CanonicalDatumA = CanonicalDatumA
        };
    }

    internal static class TubeClassifier
    {
        private static readonly string PlaceholderSha = new string('0', 64);
        private static readonly double SinHalfDegree = Math.Sin(0.5 * Math.PI / 180.0);

        private struct CylinderFaceObs
        {
            public int FaceIndex;
            public double Radius;
            public Vec3 AxisOrigin;
            public Vec3 AxisDir;
            public double Area;
        }

        private struct TorusFaceObs
        {
            public int FaceIndex;
            public double MajorRadius;
            public double MinorRadius;
            public double Area;
        }

        private sealed class Stage1Summary
        {
            public bool ImmediateReject;
            public int FaceCount;
            public int SphereCount;
            public int ConeCount;
            public int CylinderCount;
            public int TorusCount;
            public double TotalAreaMm2;
            public double PlaneAreaMm2;
            public double BSplineAreaMm2;
            public List<CylinderFaceObs> Cylinders;
            public List<TorusFaceObs> Tori;
            public double SpanMm;
            public double MinX, MinY, MinZ, MaxX, MaxY, MaxZ;
            public double MinTolMm, MaxTolMm;

            public bool HasHollowCandidate;
            public double CandidateOuterRadiusMm;
            public double CandidateInnerRadiusMm;
            public double CandidateSkinAreaRatio;

            public bool MatchesSolidCoreWarning;
            public double SolidCoreOuterDiameterMm;
            public int SolidCoreApproxBendCount;
            public string SolidCoreWarningNote;
        }

        internal static TubeClassificationResult[] ClassifyAssembly(
            IReadOnlyList<ExtractedAssemblySolid> solids,
            CancellationToken cancellation = default)
        {
            if (solids == null) throw new ArgumentNullException(nameof(solids));
            var results = new TubeClassificationResult[solids.Count];
            var protoCache = new Dictionary<int, (Stage1Summary Stage1, TubeClassificationResult FirstResult)>();

            for (int i = 0; i < solids.Count; i++)
            {
                cancellation.ThrowIfCancellationRequested();
                var item = solids[i];
                if (protoCache.TryGetValue(item.PrototypeGroupIndex, out var cachedProto))
                {
                    var prev = cachedProto.FirstResult;
                    if (!prev.IsSolidCoreOrigin &&
                        (prev.Category == TubeCategories.NonTube ||
                         prev.Category == TubeCategories.SolidCoreTubeWarning ||
                         prev.Category == TubeCategories.PartialBoreTubeWarning ||
                         prev.Category == TubeCategories.TubeWithAttachedFeatureWarning))
                    {
                        results[i] = CloneMetadataOnly(prev, i);
                        continue;
                    }
                }

                var classified = ClassifySingle(item.WorldSolid, i, forceTubeOverride: false, cancellation);
                results[i] = classified;
                if (!protoCache.ContainsKey(item.PrototypeGroupIndex))
                    protoCache[item.PrototypeGroupIndex] = (null, classified);
            }

            return results;
        }

        internal static TubeClassificationResult ClassifySingle(
            TopoDS_Shape worldSolid,
            int solidIndex,
            bool forceTubeOverride = false,
            CancellationToken cancellation = default)
        {
            if (worldSolid == null || worldSolid.IsNull())
                return new TubeClassificationResult { SolidIndex = solidIndex, Category = TubeCategories.NonTube, Note = "Empty shape" };

            // =========================================================================
            // STAGE 1: Ultra-Fast B-Rep Surface Type & Coaxial Pair Triage (< 0.2 ms/solid)
            // =========================================================================
            var s1 = RunStage1(worldSolid, forceTubeOverride);
            if (s1.ImmediateReject)
            {
                return new TubeClassificationResult
                {
                    SolidIndex = solidIndex,
                    Category = TubeCategories.NonTube,
                    FaceCount = s1.FaceCount,
                    SurfaceAreaMm2 = s1.TotalAreaMm2,
                    Note = s1.SphereCount > 0 ? "Contains spherical bearing/joint surfaces"
                         : s1.ConeCount > 4 ? "Contains conical gear/chamfer array"
                         : "No tubular cylindrical surfaces"
                };
            }

            if (!s1.HasHollowCandidate)
            {
                if (s1.MatchesSolidCoreWarning)
                {
                    double vol = ComputeVolumeSafe(worldSolid);
                    var solidCoreRes = new TubeClassificationResult
                    {
                        SolidIndex = solidIndex,
                        Category = TubeCategories.SolidCoreTubeWarning,
                        FaceCount = s1.FaceCount,
                        VolumeMm3 = vol,
                        SurfaceAreaMm2 = s1.TotalAreaMm2,
                        OuterDiameterMm = s1.SolidCoreOuterDiameterMm,
                        InnerDiameterMm = null,
                        WallThicknessMm = null,
                        BendCount = s1.SolidCoreApproxBendCount,
                        DevelopedLengthMm = s1.SolidCoreApproxBendCount == 0 ? s1.SpanMm : (double?)null,
                        Note = s1.SolidCoreWarningNote
                    };
                    if (!forceTubeOverride)
                        TryPopulateSolidCoreOuterCarrier(worldSolid, s1, solidCoreRes, cancellation);
                    return solidCoreRes;
                }

                return new TubeClassificationResult
                {
                    SolidIndex = solidIndex,
                    Category = TubeCategories.NonTube,
                    FaceCount = s1.FaceCount,
                    SurfaceAreaMm2 = s1.TotalAreaMm2,
                    Note = "No thin-walled coaxial cylinder pair"
                };
            }

            // =========================================================================
            // STAGE 2: Lightweight Carrier Recognition (No ExactValid / No PcurveNormalizer)
            //          + PartialBoreTubeWarning Rescue
            // =========================================================================
            cancellation.ThrowIfCancellationRequested();
            var facts = BuildLightweightFacts(worldSolid, s1);
            if (!facts.Valid || facts.SolidCount != 1 || facts.VolumeMm3 <= 0)
            {
                return new TubeClassificationResult
                {
                    SolidIndex = solidIndex,
                    Category = TubeCategories.NonTube,
                    FaceCount = s1.FaceCount,
                    VolumeMm3 = Math.Max(0, facts.VolumeMm3),
                    SurfaceAreaMm2 = s1.TotalAreaMm2,
                    Note = "Invalid or open solid B-rep"
                };
            }

            NumericalPolicy policy;
            CarrierChain chain;
            SurfaceTopologySnapshot topology;
            ScopeResult scope;
            DatumTerminals terminals;
            DatumResult datumA;

            try
            {
                (policy, chain, topology) = ResolveTriagePolicyAndCarrier(worldSolid, facts, cancellation);
                scope = ScopeValidator.ValidateCore(worldSolid, policy, chain, topology);
                terminals = DatumResolver.ResolveTerminals(worldSolid, scope, policy);
                datumA = DatumResolver.ResolveFromTerminals(terminals, policy, PlaceholderSha, "A", 0.0);
            }
            catch (CadException ex)
            {
                if (!forceTubeOverride && IsRescuableCarrierException(ex.Code) && QualifiesForPartialBoreWarning(s1))
                {
                    double od = 2.0 * s1.CandidateOuterRadiusMm;
                    var partialRes = new TubeClassificationResult
                    {
                        SolidIndex = solidIndex,
                        Category = TubeCategories.PartialBoreTubeWarning,
                        FaceCount = s1.FaceCount,
                        VolumeMm3 = facts.VolumeMm3,
                        SurfaceAreaMm2 = s1.TotalAreaMm2,
                        OuterDiameterMm = od,
                        InnerDiameterMm = null,
                        WallThicknessMm = null,
                        BendCount = EstimateBendCountFromTori(s1, s1.CandidateOuterRadiusMm),
                        DevelopedLengthMm = s1.TorusCount == 0 ? s1.SpanMm : (double?)null,
                        Note = "Incomplete/blind bore or interrupted carrier (" + ex.Code + ") — cannot unbend without continuous through-bore"
                    };
                    TryPopulateSolidCoreOuterCarrier(worldSolid, s1, partialRes, cancellation);
                    return partialRes;
                }

                // Also check if solid-core warning applies when a spurious small hole caused Stage 1 candidate match
                if (!forceTubeOverride && s1.MatchesSolidCoreWarning)
                {
                    var solidFallbackRes = new TubeClassificationResult
                    {
                        SolidIndex = solidIndex,
                        Category = TubeCategories.SolidCoreTubeWarning,
                        FaceCount = s1.FaceCount,
                        VolumeMm3 = facts.VolumeMm3,
                        SurfaceAreaMm2 = s1.TotalAreaMm2,
                        OuterDiameterMm = s1.SolidCoreOuterDiameterMm,
                        InnerDiameterMm = null,
                        WallThicknessMm = null,
                        BendCount = s1.SolidCoreApproxBendCount,
                        DevelopedLengthMm = s1.SolidCoreApproxBendCount == 0 ? s1.SpanMm : (double?)null,
                        Note = s1.SolidCoreWarningNote
                    };
                    TryPopulateSolidCoreOuterCarrier(worldSolid, s1, solidFallbackRes, cancellation);
                    return solidFallbackRes;
                }

                return new TubeClassificationResult
                {
                    SolidIndex = solidIndex,
                    Category = TubeCategories.NonTube,
                    FaceCount = s1.FaceCount,
                    VolumeMm3 = facts.VolumeMm3,
                    SurfaceAreaMm2 = s1.TotalAreaMm2,
                    Note = ex.Code
                };
            }

            // =========================================================================
            // STAGE 3: Industrial Post-Carrier Discriminants (t/OD, L/OD, SkinArea, RadialExcess)
            // =========================================================================
            double recognizedOd = chain.OuterDiameterMm;
            double recognizedId = chain.InnerDiameterMm;
            double wallMm = 0.5 * (recognizedOd - recognizedId);
            double wallRatio = recognizedOd > 1e-9 ? wallMm / recognizedOd : 0.0;
            double minWallRatio = forceTubeOverride ? 0.002 : 0.005;
            double maxWallRatio = forceTubeOverride ? 0.45 : 0.22;

            if (wallRatio < minWallRatio || wallRatio > maxWallRatio)
            {
                return new TubeClassificationResult
                {
                    SolidIndex = solidIndex,
                    Category = TubeCategories.NonTube,
                    FaceCount = s1.FaceCount,
                    VolumeMm3 = facts.VolumeMm3,
                    SurfaceAreaMm2 = s1.TotalAreaMm2,
                    Note = string.Format(CultureInfo.InvariantCulture, "Wall ratio t/OD = {0:0.000} outside [{1:0.000}, {2:0.000}]", wallRatio, minWallRatio, maxWallRatio)
                };
            }

            double devLengthMm = datumA.TotalLengthMm;
            double slenderness = recognizedOd > 1e-9 ? devLengthMm / recognizedOd : 0.0;
            double minSlenderness = forceTubeOverride ? 0.8 : 1.5;
            if (slenderness < minSlenderness)
            {
                return new TubeClassificationResult
                {
                    SolidIndex = solidIndex,
                    Category = TubeCategories.NonTube,
                    FaceCount = s1.FaceCount,
                    VolumeMm3 = facts.VolumeMm3,
                    SurfaceAreaMm2 = s1.TotalAreaMm2,
                    Note = string.Format(CultureInfo.InvariantCulture, "Slenderness L/OD = {0:0.00} < {1:0.00}", slenderness, minSlenderness)
                };
            }

            double[] perFaceAreas = ComputeAllFaceAreas(worldSolid, s1.FaceCount);
            var skinFaces = new HashSet<int>();
            for (int segIdx = 0; segIdx < chain.Segments.Count; segIdx++)
            {
                var seg = chain.Segments[segIdx];
                foreach (int fi in seg.InnerFaceIndices) skinFaces.Add(fi);
                foreach (int fi in seg.OuterFaceIndices) skinFaces.Add(fi);
            }
            double carrierSkinArea = 0.0;
            foreach (int fi in skinFaces)
            {
                if (fi >= 0 && fi < perFaceAreas.Length)
                    carrierSkinArea += perFaceAreas[fi];
            }
            double totalArea = Math.Max(1e-9, s1.TotalAreaMm2);
            double skinRatio = carrierSkinArea / totalArea;
            double minSkinRatio = forceTubeOverride ? 0.35 : 0.60;
            if (skinRatio < minSkinRatio)
            {
                return new TubeClassificationResult
                {
                    SolidIndex = solidIndex,
                    Category = TubeCategories.NonTube,
                    FaceCount = s1.FaceCount,
                    VolumeMm3 = facts.VolumeMm3,
                    SurfaceAreaMm2 = s1.TotalAreaMm2,
                    SkinAreaRatio = skinRatio,
                    Note = string.Format(CultureInfo.InvariantCulture, "Carrier skin area {0:0.0}% < {1:0.0}%", skinRatio * 100.0, minSkinRatio * 100.0)
                };
            }

            double radialExcessMm = MeasureMaxRadialExcessMm(worldSolid, chain, scope);
            double maxAllowedExcess = Math.Max(0.25, 0.02 * recognizedOd);
            int bendCount = chain.Segments.Count(s => s.Kind == CarrierSegmentKind.Arc);

            if (!forceTubeOverride && radialExcessMm > maxAllowedExcess)
            {
                return new TubeClassificationResult
                {
                    SolidIndex = solidIndex,
                    Category = TubeCategories.TubeWithAttachedFeatureWarning,
                    FaceCount = s1.FaceCount,
                    VolumeMm3 = facts.VolumeMm3,
                    SurfaceAreaMm2 = s1.TotalAreaMm2,
                    OuterDiameterMm = recognizedOd,
                    InnerDiameterMm = recognizedId,
                    WallThicknessMm = wallMm,
                    BendCount = bendCount,
                    DevelopedLengthMm = devLengthMm,
                    SkinAreaRatio = skinRatio,
                    RadialExcessMm = radialExcessMm,
                    Note = string.Format(
                        CultureInfo.InvariantCulture,
                        "Attached tab/boss protrudes +{0:0.00} mm beyond OD {1:0.##} mm envelope",
                        radialExcessMm,
                        recognizedOd)
                };
            }

            string finalCat = bendCount > 0 ? TubeCategories.BentTube : TubeCategories.StraightTube;
            return new TubeClassificationResult
            {
                SolidIndex = solidIndex,
                Category = finalCat,
                FaceCount = s1.FaceCount,
                VolumeMm3 = facts.VolumeMm3,
                SurfaceAreaMm2 = s1.TotalAreaMm2,
                OuterDiameterMm = recognizedOd,
                InnerDiameterMm = recognizedId,
                WallThicknessMm = wallMm,
                BendCount = bendCount,
                DevelopedLengthMm = devLengthMm,
                SkinAreaRatio = skinRatio,
                RadialExcessMm = radialExcessMm,
                Note = bendCount > 0
                    ? string.Format(CultureInfo.InvariantCulture, "{0} bend(s), L = {1:0.00} mm", bendCount, devLengthMm)
                    : string.Format(CultureInfo.InvariantCulture, "Straight tube (0 bends), L = {0:0.00} mm", devLengthMm),
                TriagePolicy = policy,
                CarrierChain = chain,
                Topology = topology,
                Scope = scope,
                Terminals = terminals,
                CanonicalDatumA = datumA
            };
        }

        private static Stage1Summary RunStage1(TopoDS_Shape solid, bool forceTubeOverride)
        {
            var s1 = new Stage1Summary
            {
                MinTolMm = double.PositiveInfinity,
                MinX = double.PositiveInfinity,
                MinY = double.PositiveInfinity,
                MinZ = double.PositiveInfinity,
                MaxX = double.NegativeInfinity,
                MaxY = double.NegativeInfinity,
                MaxZ = double.NegativeInfinity
            };

            // Pass 1A: Ultra-fast surface-type scan without computing UV bounds or areas
            var faceTypes = new List<GeomAbs_SurfaceType>(32);
            using (var exp = new TopExp_Explorer(solid, TopAbs_ShapeEnum.FACE, TopAbs_ShapeEnum.SHAPE))
            {
                for (; exp.More(); exp.Next())
                {
                    s1.FaceCount++;
                    using var fs = exp.Current();
                    using var face = fs.ToFace();
                    using var adaptor = new BRepAdaptor_Surface(face, false);
                    var st = adaptor.GetSurfaceType();
                    faceTypes.Add(st);
                    if (st == GeomAbs_SurfaceType.Sphere) s1.SphereCount++;
                    else if (st == GeomAbs_SurfaceType.Cone) s1.ConeCount++;
                    else if (st == GeomAbs_SurfaceType.Cylinder) s1.CylinderCount++;
                    else if (st == GeomAbs_SurfaceType.Torus) s1.TorusCount++;
                }
            }

            int maxAllowedCones = forceTubeOverride ? 8 : 4;
            if (s1.SphereCount > 0 || s1.ConeCount > maxAllowedCones || s1.CylinderCount == 0)
            {
                s1.ImmediateReject = true;
                return s1;
            }

            // Pass 1B: Face areas + Cylinder/Torus geometry + Vertex bounds/tolerances
            s1.Cylinders = new List<CylinderFaceObs>(s1.CylinderCount);
            s1.Tori = new List<TorusFaceObs>(s1.TorusCount);
            using (var props = new GProp_GProps())
            using (var exp = new TopExp_Explorer(solid, TopAbs_ShapeEnum.FACE, TopAbs_ShapeEnum.SHAPE))
            {
                int idx = 0;
                for (; exp.More(); exp.Next(), idx++)
                {
                    using var fs = exp.Current();
                    using var face = fs.ToFace();
                    double fTol = BRep_Tool.Tolerance(face);
                    if (fTol < s1.MinTolMm) s1.MinTolMm = fTol;
                    if (fTol > s1.MaxTolMm) s1.MaxTolMm = fTol;

                    BRepGProp.SurfaceProperties(face, props, false, false);
                    double area = Math.Max(0.0, props.Mass());
                    s1.TotalAreaMm2 += area;

                    var st = faceTypes[idx];
                    if (st == GeomAbs_SurfaceType.Plane)
                    {
                        s1.PlaneAreaMm2 += area;
                    }
                    else if (st == GeomAbs_SurfaceType.BSplineSurface || st == GeomAbs_SurfaceType.BezierSurface)
                    {
                        s1.BSplineAreaMm2 += area;
                    }
                    else if (st == GeomAbs_SurfaceType.Cylinder)
                    {
                        using var adaptor = new BRepAdaptor_Surface(face, false);
                        using var cyl = adaptor.Cylinder();
                        var ax = cyl.Axis();
                        var loc = ax.Location;
                        var dir = ax.Direction;
                        s1.Cylinders.Add(new CylinderFaceObs
                        {
                            FaceIndex = idx,
                            Radius = cyl.Radius(),
                            AxisOrigin = new Vec3(loc.X, loc.Y, loc.Z),
                            AxisDir = new Vec3(dir.X, dir.Y, dir.Z),
                            Area = area
                        });
                    }
                    else if (st == GeomAbs_SurfaceType.Torus)
                    {
                        using var adaptor = new BRepAdaptor_Surface(face, false);
                        using var tor = adaptor.Torus();
                        s1.Tori.Add(new TorusFaceObs
                        {
                            FaceIndex = idx,
                            MajorRadius = tor.MajorRadius(),
                            MinorRadius = tor.MinorRadius(),
                            Area = area
                        });
                    }
                }
            }

            using (var eExp = new TopExp_Explorer(solid, TopAbs_ShapeEnum.EDGE, TopAbs_ShapeEnum.SHAPE))
            {
                for (; eExp.More(); eExp.Next())
                {
                    using var es = eExp.Current();
                    using var edge = es.ToEdge();
                    double tol = BRep_Tool.Tolerance(edge);
                    if (tol < s1.MinTolMm) s1.MinTolMm = tol;
                    if (tol > s1.MaxTolMm) s1.MaxTolMm = tol;
                }
            }

            var sampleVerts = new List<Vec3>(64);
            using (var vExp = new TopExp_Explorer(solid, TopAbs_ShapeEnum.VERTEX, TopAbs_ShapeEnum.SHAPE))
            {
                for (; vExp.More(); vExp.Next())
                {
                    using var vs = vExp.Current();
                    using var v = vs.ToVertex();
                    double tol = BRep_Tool.Tolerance(v);
                    if (tol < s1.MinTolMm) s1.MinTolMm = tol;
                    if (tol > s1.MaxTolMm) s1.MaxTolMm = tol;
                    var p = BRep_Tool.Pnt(v);
                    if (p.X < s1.MinX) s1.MinX = p.X;
                    if (p.Y < s1.MinY) s1.MinY = p.Y;
                    if (p.Z < s1.MinZ) s1.MinZ = p.Z;
                    if (p.X > s1.MaxX) s1.MaxX = p.X;
                    if (p.Y > s1.MaxY) s1.MaxY = p.Y;
                    if (p.Z > s1.MaxZ) s1.MaxZ = p.Z;
                    if (sampleVerts.Count < 256)
                        sampleVerts.Add(new Vec3(p.X, p.Y, p.Z));
                }
            }

            // Also pad bounding box with fast non-optimal Bnd_Box so curved cylinders/tori without extreme vertices are enclosed
            using (var fastBox = new Bnd_Box())
            {
                BRepBndLib.Add(solid, fastBox, false);
                if (!fastBox.IsVoid() && !fastBox.IsOpen())
                {
                    double bx0 = 0, by0 = 0, bz0 = 0, bx1 = 0, by1 = 0, bz1 = 0;
                    fastBox.Get(ref bx0, ref by0, ref bz0, ref bx1, ref by1, ref bz1);
                    if (bx0 < s1.MinX) s1.MinX = bx0;
                    if (by0 < s1.MinY) s1.MinY = by0;
                    if (bz0 < s1.MinZ) s1.MinZ = bz0;
                    if (bx1 > s1.MaxX) s1.MaxX = bx1;
                    if (by1 > s1.MaxY) s1.MaxY = by1;
                    if (bz1 > s1.MaxZ) s1.MaxZ = bz1;
                }
            }

            double dx = Math.Max(0.0, s1.MaxX - s1.MinX);
            double dy = Math.Max(0.0, s1.MaxY - s1.MinY);
            double dz = Math.Max(0.0, s1.MaxZ - s1.MinZ);
            double maxChord = Math.Max(dx, Math.Max(dy, dz));
            for (int a = 0; a < sampleVerts.Count; a++)
            {
                for (int b = a + 1; b < sampleVerts.Count; b++)
                {
                    double d = (sampleVerts[b] - sampleVerts[a]).Length;
                    if (d > maxChord) maxChord = d;
                }
            }
            s1.SpanMm = maxChord;

            if (s1.TotalAreaMm2 <= 1e-6)
            {
                s1.ImmediateReject = true;
                return s1;
            }

            double minWallRatio = forceTubeOverride ? 0.002 : 0.005;
            double maxWallRatio = forceTubeOverride ? 0.45 : 0.22;
            double minPairSkinShare = forceTubeOverride ? 0.15 : 0.30;

            // Search for coaxial cylinder pairs (R_out, R_in)
            double bestPairAreaRatio = 0.0;
            for (int i = 0; i < s1.Cylinders.Count; i++)
            {
                var c1 = s1.Cylinders[i];
                for (int j = i + 1; j < s1.Cylinders.Count; j++)
                {
                    var c2 = s1.Cylinders[j];
                    double rOut = Math.Max(c1.Radius, c2.Radius);
                    double rIn = Math.Min(c1.Radius, c2.Radius);
                    if (rOut <= 1e-4 || rOut - rIn <= 0.02)
                        continue;

                    double ratio = (rOut - rIn) / (2.0 * rOut);
                    if (ratio < minWallRatio || ratio > maxWallRatio)
                        continue;

                    if (!AreCoaxial(c1.AxisOrigin, c1.AxisDir, c2.AxisOrigin, c2.AxisDir))
                        continue;

                    double skinArea = SumCylAndTorusAreaForPair(s1, rOut, rIn);
                    double areaShare = skinArea / s1.TotalAreaMm2;
                    if (areaShare >= minPairSkinShare && areaShare > bestPairAreaRatio)
                    {
                        bestPairAreaRatio = areaShare;
                        s1.HasHollowCandidate = true;
                        s1.CandidateOuterRadiusMm = rOut;
                        s1.CandidateInnerRadiusMm = rIn;
                        s1.CandidateSkinAreaRatio = areaShare;
                    }
                }
            }

            // Evaluate SolidCoreTubeWarning (ID = 0 solid rod / bent sweep where CAD author forgot Thin Feature)
            if (s1.SphereCount == 0 && s1.ConeCount == 0 && (s1.BSplineAreaMm2 / s1.TotalAreaMm2) < 0.10)
            {
                var radiusClusters = ClusterRadii(s1);
                foreach (var (rDom, domSkinArea, domTorusFaces) in radiusClusters)
                {
                    double od = 2.0 * rDom;
                    if (od < 8.0) continue;
                    double slenderness = s1.SpanMm / od;
                    // Straight 0-bend solid cylinders require structural bar slenderness >= 8.0 and OD >= 12 mm
                    // so short mechanical pins/bushings/shock shafts stay NonTube; bent sweeps (domTorusFaces >= 1) allow >= 3.0.
                    double minSolidCoreSlenderness = domTorusFaces >= 1 ? 3.0 : 8.0;
                    if (slenderness < minSolidCoreSlenderness || (domTorusFaces == 0 && od < 12.0))
                        continue;

                    double skinShare = domSkinArea / s1.TotalAreaMm2;
                    double planeShare = s1.PlaneAreaMm2 / s1.TotalAreaMm2;
                    bool isCleanSolidRod = skinShare >= 0.75;
                    bool isBentSolidRodWithTabs = domTorusFaces >= 2 && skinShare >= 0.55 && planeShare >= 0.05;

                    if (isCleanSolidRod || isBentSolidRodWithTabs)
                    {
                        s1.MatchesSolidCoreWarning = true;
                        s1.SolidCoreOuterDiameterMm = od;
                        s1.SolidCoreApproxBendCount = EstimateBendCountFromTori(s1, rDom);
                        s1.SolidCoreWarningNote = isBentSolidRodWithTabs
                            ? "Solid-core swept tube (ID = 0) with attached mounting tabs — wall thickness t missing in CAD"
                            : "Solid-core cylindrical/swept bar (ID = 0, no inner bore) — wall thickness t missing in CAD";
                        break;
                    }
                }
            }

            return s1;
        }

        private static bool AreCoaxial(Vec3 o1, Vec3 d1, Vec3 o2, Vec3 d2)
        {
            var cross = d1.Cross(d2);
            if (cross.Length > SinHalfDegree)
                return false;
            var delta = o2 - o1;
            double perpDist = delta.Cross(d1).Length;
            return perpDist <= 0.05;
        }

        private static double SumCylAndTorusAreaForPair(Stage1Summary s1, double rOut, double rIn)
        {
            double sum = 0.0;
            for (int k = 0; k < s1.Cylinders.Count; k++)
            {
                double r = s1.Cylinders[k].Radius;
                if (Math.Abs(r - rOut) <= 0.03 || Math.Abs(r - rIn) <= 0.03)
                    sum += s1.Cylinders[k].Area;
            }
            for (int k = 0; k < s1.Tori.Count; k++)
            {
                double mr = s1.Tori[k].MinorRadius;
                if (Math.Abs(mr - rOut) <= 0.03 || Math.Abs(mr - rIn) <= 0.03)
                    sum += s1.Tori[k].Area;
            }
            return sum;
        }

        private static List<(double Radius, double SkinArea, int TorusFaces)> ClusterRadii(Stage1Summary s1)
        {
            var distinct = new List<double>();
            for (int i = 0; i < s1.Cylinders.Count; i++)
            {
                double r = s1.Cylinders[i].Radius;
                if (!distinct.Any(x => Math.Abs(x - r) <= 0.03))
                    distinct.Add(r);
            }

            var list = new List<(double Radius, double SkinArea, int TorusFaces)>(distinct.Count);
            foreach (double r in distinct)
            {
                double area = 0.0;
                int tCount = 0;
                for (int i = 0; i < s1.Cylinders.Count; i++)
                    if (Math.Abs(s1.Cylinders[i].Radius - r) <= 0.03)
                        area += s1.Cylinders[i].Area;
                for (int i = 0; i < s1.Tori.Count; i++)
                    if (Math.Abs(s1.Tori[i].MinorRadius - r) <= 0.03)
                    {
                        area += s1.Tori[i].Area;
                        tCount++;
                    }
                list.Add((r, area, tCount));
            }
            list.Sort((a, b) => b.SkinArea.CompareTo(a.SkinArea));
            return list;
        }

        private static int EstimateBendCountFromTori(Stage1Summary s1, double outerRadius)
        {
            int domTori = 0;
            for (int i = 0; i < s1.Tori.Count; i++)
            {
                if (Math.Abs(s1.Tori[i].MinorRadius - outerRadius) <= 0.05)
                    domTori++;
            }
            // SOLIDWORKS splits each toroidal bend into 2 or 4 faces
            if (domTori == 0) return 0;
            if (domTori % 4 == 0) return domTori / 4;
            if (domTori % 2 == 0) return domTori / 2;
            return domTori;
        }

        private static bool IsRescuableCarrierException(string code) =>
            code == "CarrierNotFound" ||
            code == "AmbiguousCarrier" ||
            code == "BranchCarrier" ||
            code == "FeatureInBend" ||
            code == "FeatureTouchesInterface" ||
            code == "AmbiguousRegionOwnership" ||
            code == "UnsupportedPolicyDiscovery";

        private static bool QualifiesForPartialBoreWarning(Stage1Summary s1)
        {
            if (s1.ConeCount > 0)
                return false;
            double od = 2.0 * s1.CandidateOuterRadiusMm;
            double minSlenderness = s1.TorusCount > 0 ? 3.0 : 8.0;
            if (od < 12.0 || (s1.SpanMm / od) < minSlenderness)
                return false;
            if (s1.TorusCount == 0 && s1.FaceCount > 45)
                return false; // multi-stepped/grooved machined hydraulic or steering housing
            if ((s1.BSplineAreaMm2 / Math.Max(1e-9, s1.TotalAreaMm2)) >= 0.10)
                return false;

            double outerSkin = 0.0;
            for (int i = 0; i < s1.Cylinders.Count; i++)
                if (Math.Abs(s1.Cylinders[i].Radius - s1.CandidateOuterRadiusMm) <= 0.03)
                    outerSkin += s1.Cylinders[i].Area;
            for (int i = 0; i < s1.Tori.Count; i++)
                if (Math.Abs(s1.Tori[i].MinorRadius - s1.CandidateOuterRadiusMm) <= 0.03)
                    outerSkin += s1.Tori[i].Area;

            return (outerSkin / Math.Max(1e-9, s1.TotalAreaMm2)) >= 0.65;
        }

        private static SolidFacts BuildLightweightFacts(TopoDS_Shape shape, Stage1Summary s1)
        {
            bool valid;
            using (var analyzer = new BRepCheck_Analyzer(shape))
                valid = analyzer.IsValid();

            double vol = ComputeVolumeSafe(shape);
            return new SolidFacts
            {
                Valid = valid,
                ExactValid = false,
                SolidCount = 1,
                FaceCount = s1.FaceCount,
                VolumeMm3 = vol,
                MinToleranceMm = double.IsFinite(s1.MinTolMm) ? s1.MinTolMm : 1e-7,
                MaxToleranceMm = double.IsFinite(s1.MaxTolMm) ? s1.MaxTolMm : 1e-5,
                NativeLinearResolutionMm = Precision.Confusion(),
                MinX = s1.MinX,
                MinY = s1.MinY,
                MinZ = s1.MinZ,
                MaxX = s1.MaxX,
                MaxY = s1.MaxY,
                MaxZ = s1.MaxZ
            };
        }

        private static double ComputeVolumeSafe(TopoDS_Shape shape)
        {
            using (var props = new GProp_GProps())
            {
                BRepGProp.VolumeProperties(shape, props, true, false, false);
                double m = props.Mass();
                return double.IsFinite(m) ? m : 0.0;
            }
        }

        private static (NumericalPolicy Policy, CarrierChain Chain, SurfaceTopologySnapshot Topology) ResolveTriagePolicyAndCarrier(
            TopoDS_Shape shape,
            SolidFacts f,
            CancellationToken cancellation)
        {
            var magnitude = new[] { f.MinX, f.MinY, f.MinZ, f.MaxX, f.MaxY, f.MaxZ }.Max(x => Math.Abs(x));
            var preextracted = CarrierObservationReader.Preextract(shape, f, inspectIfNull: false);
            var candidates = preextracted.Topology.Patches
                .Where(p => p.Support != null)
                .Select(p => 2 * p.Support.RadiusMm)
                .Distinct()
                .OrderBy(x => x)
                .ToArray();
            if (candidates.Length == 0 || candidates.Length > 64)
                throw new CadException("UnsupportedPolicyDiscovery", "OD discovery requires 1..64 distinct analytic radius candidates.");

            NumericalPolicy accepted = null;
            CarrierChain acceptedChain = null;
            double acceptedCandidateDiameter = double.NaN;
            Exception last = null;

            foreach (var diameter in candidates)
            {
                cancellation.ThrowIfCancellationRequested();
                NumericalPolicy candidate;
                try
                {
                    candidate = NumericalPolicy.Create(f.MaxToleranceMm, f.NativeLinearResolutionMm, magnitude, diameter);
                }
                catch (ArgumentOutOfRangeException error)
                {
                    throw new CadException("QualityFailure", "Entity tolerance exceeds working guard: " + error.Message, error);
                }

                CarrierChain chain;
                try
                {
                    chain = CarrierRecognizer.RecognizeForTriage(preextracted, candidate);
                }
                catch (CadException error)
                {
                    last = error;
                    continue;
                }

                if (Math.Abs(chain.OuterDiameterMm - diameter) > candidate.RecognizeLinearMm)
                    continue;
                if (accepted != null && Math.Abs(accepted.NominalOdMm - chain.OuterDiameterMm) > candidate.RecognizeLinearMm)
                    throw new CadException("AmbiguousCarrier", "Multiple OD policies admit different carriers.");

                try
                {
                    accepted = NumericalPolicy.Create(f.MaxToleranceMm, f.NativeLinearResolutionMm, magnitude, chain.OuterDiameterMm);
                }
                catch (ArgumentOutOfRangeException error)
                {
                    throw new CadException("QualityFailure", "Carrier policy exceeds working guard: " + error.Message, error);
                }
                acceptedChain = chain;
                acceptedCandidateDiameter = diameter;
            }

            if (accepted == null)
                throw new CadException(last is CadException ce ? ce.Code : "UnsupportedPolicyDiscovery", "No analytic OD candidate admits a self-consistent carrier policy. " + last?.Message);
            if (accepted.NominalOdMm != acceptedCandidateDiameter)
                acceptedChain = CarrierRecognizer.RecognizeForTriage(preextracted, accepted);

            return (accepted, acceptedChain, preextracted.Topology);
        }

        private static double[] ComputeAllFaceAreas(TopoDS_Shape shape, int expectedCount)
        {
            var areas = new double[expectedCount];
            using (var props = new GProp_GProps())
            using (var exp = new TopExp_Explorer(shape, TopAbs_ShapeEnum.FACE, TopAbs_ShapeEnum.SHAPE))
            {
                int i = 0;
                for (; exp.More() && i < expectedCount; exp.Next(), i++)
                {
                    using var fs = exp.Current();
                    BRepGProp.SurfaceProperties(fs, props, false, false);
                    areas[i] = Math.Max(0.0, props.Mass());
                }
            }
            return areas;
        }

        private static double MeasureMaxRadialExcessMm(TopoDS_Shape shape, CarrierChain chain, ScopeResult scope)
        {
            double outerRadius = 0.5 * chain.OuterDiameterMm;
            double maxExcess = 0.0;
            var faceOwners = scope.FaceSegmentIndices;

            using (var fExp = new TopExp_Explorer(shape, TopAbs_ShapeEnum.FACE, TopAbs_ShapeEnum.SHAPE))
            {
                int fIdx = 0;
                for (; fExp.More(); fExp.Next(), fIdx++)
                {
                    int segIdx = fIdx < faceOwners.Count ? faceOwners[fIdx] : -1;
                    if (segIdx < 0 || segIdx >= chain.Segments.Count)
                        continue;

                    var seg = chain.Segments[segIdx];
                    Vec3 lineOrigin = default;
                    Vec3 lineAxis = default;
                    if (seg.Kind == CarrierSegmentKind.Line)
                    {
                        lineOrigin = chain.SourcePatches[seg.OuterFaceIndices[0]].Support.Location;
                        lineAxis = seg.StartTangent.Normalize(1e-12);
                    }

                    using var fs = fExp.Current();
                    using var vExp = new TopExp_Explorer(fs, TopAbs_ShapeEnum.VERTEX, TopAbs_ShapeEnum.SHAPE);
                    for (; vExp.More(); vExp.Next())
                    {
                        using var vs = vExp.Current();
                        using var v = vs.ToVertex();
                        var p = BRep_Tool.Pnt(v);
                        var pt = new Vec3(p.X, p.Y, p.Z);

                        double radialDist;
                        if (seg.Kind == CarrierSegmentKind.Line)
                        {
                            radialDist = (pt - lineOrigin).Cross(lineAxis).Length;
                        }
                        else
                        {
                            var center = seg.Center.Value;
                            var k = seg.BendAxis.Value.Normalize(1e-12);
                            var d = pt - center;
                            double h = d.Dot(k);
                            var inPlane = d - k * h;
                            double dr = inPlane.Length - seg.RadiusMm.Value;
                            radialDist = Math.Sqrt(dr * dr + h * h);
                        }

                        double excess = radialDist - outerRadius;
                        if (excess > maxExcess)
                            maxExcess = excess;
                    }
                }
            }
            return maxExcess;
        }

        private static void TryPopulateSolidCoreOuterCarrier(
            TopoDS_Shape worldSolid,
            Stage1Summary s1,
            TubeClassificationResult target,
            CancellationToken cancellation)
        {
            if (worldSolid == null || worldSolid.IsNull() || target == null)
                return;

            try
            {
                var facts = BuildLightweightFacts(worldSolid, s1);
                if (!facts.Valid || facts.SolidCount != 1 || facts.VolumeMm3 <= 0)
                    return;

                var preextracted = CarrierObservationReader.Preextract(worldSolid, facts, inspectIfNull: false);
                var (policy, chain, topology) = SolidCoreCarrierRecognizer.ResolvePolicyAndOuterCarrier(worldSolid, preextracted, facts, cancellation);
                var scope = ScopeValidator.ValidateCore(worldSolid, policy, chain, topology);
                var terminals = DatumResolver.ResolveTerminals(worldSolid, scope, policy);
                var datumA = DatumResolver.ResolveFromTerminals(terminals, policy, PlaceholderSha, "A", 0.0);

                double od = chain.OuterDiameterMm;
                double devLen = datumA.TotalLengthMm;
                if (od < 6.0 || (devLen / od) < 2.5)
                    return;

                double[] faceAreas = ComputeAllFaceAreas(worldSolid, s1.FaceCount);
                double outerCarrierArea = 0.0;
                for (int segIdx = 0; segIdx < chain.Segments.Count; segIdx++)
                {
                    foreach (int fi in chain.Segments[segIdx].OuterFaceIndices)
                    {
                        if (fi >= 0 && fi < faceAreas.Length)
                            outerCarrierArea += faceAreas[fi];
                    }
                }
                double skinShare = outerCarrierArea / Math.Max(1e-9, s1.TotalAreaMm2);
                if (skinShare < 0.45)
                    return;

                int bendCount = chain.Segments.Count(s => s.Kind == CarrierSegmentKind.Arc);
                target.IsSolidCoreOrigin = true;
                target.OuterDiameterMm = od;
                target.BendCount = bendCount;
                target.DevelopedLengthMm = devLen;
                target.SkinAreaRatio = skinShare;
                target.RadialExcessMm = MeasureMaxRadialExcessMm(worldSolid, chain, scope);
                target.TriagePolicy = policy;
                target.CarrierChain = chain;
                target.Topology = topology;
                target.Scope = scope;
                target.Terminals = terminals;
                target.CanonicalDatumA = datumA;
            }
            catch
            {
                // Genuinely non-unbendable warning solids (e.g., features cutting into bends or disconnected carrier) keep IsSolidCoreOrigin = false.
            }
        }

        private static TubeClassificationResult CloneMetadataOnly(TubeClassificationResult src, int newSolidIndex) => new TubeClassificationResult
        {
            SolidIndex = newSolidIndex,
            Category = src.Category,
            FaceCount = src.FaceCount,
            VolumeMm3 = src.VolumeMm3,
            SurfaceAreaMm2 = src.SurfaceAreaMm2,
            OuterDiameterMm = src.OuterDiameterMm,
            InnerDiameterMm = src.InnerDiameterMm,
            WallThicknessMm = src.WallThicknessMm,
            IsSolidCoreOrigin = src.IsSolidCoreOrigin,
            HasAssumedWall = src.HasAssumedWall,
            AssumedWallThicknessMm = src.AssumedWallThicknessMm,
            BendCount = src.BendCount,
            DevelopedLengthMm = src.DevelopedLengthMm,
            SkinAreaRatio = src.SkinAreaRatio,
            RadialExcessMm = src.RadialExcessMm,
            Note = src.Note
        };
    }
}
