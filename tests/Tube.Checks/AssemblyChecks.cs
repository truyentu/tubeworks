using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using Macad.Occt;
using Macad.Occt.Helper;
using Tube.Cad;
using Tube.Contracts;
using Tube.Domain;
using Tube.Testing;

namespace Tube.Checks
{
    internal static class AssemblyChecks
    {
        internal static void Add(IDictionary<string, Action> cases)
        {
            cases.Add("GateA.AssemblyProfileDualModeAndSecurity", AssemblyProfileDualModeAndSecurity);
            cases.Add("Validation.AssemblyKernelPatchesPiSeamAndPlanarCircleStage2", AssemblyKernelPatchesPiSeamAndPlanarCircleStage2);
            cases.Add("Carrier.AssemblyTubeOnlyAndMixTypeClassificationAndBom", AssemblyTubeOnlyAndMixTypeClassificationAndBom);
            cases.Add("Carrier.AssemblyHierarchicalAp214NauoAndMirrorChiralityGuard", AssemblyHierarchicalAp214NauoAndMirrorChiralityGuard);
            cases.Add("Carrier.AssemblyMappedItemAndForceInspectBomGuard", AssemblyMappedItemAndForceInspectBomGuard);
            cases.Add("Carrier.SolidCoreOuterSkinYbcAndMaterialNormalTriage", SolidCoreOuterSkinYbcAndMaterialNormalTriage);
            cases.Add("RoundTrip.SolidCoreAssumedWallAndSolidRodUnbend", SolidCoreAssumedWallAndSolidRodUnbend);
        }

        private static void AssemblyProfileDualModeAndSecurity()
        {
            string tubeOnlyPath = Path.Combine(Program.Root, "docs", "step_files", "tube_only.STEP");
            string mixTypePath = Path.Combine(Program.Root, "docs", "step_files", "mix_type.STEP");

            // 1. Classic single-part GateA profile still strictly rejects multi-body files
            Program.ExpectCode("MultipleBodies", () => StepDocument.ParseFile(tubeOnlyPath).CheckInputProfile());

            // 2. Mode A (Flattened Multi-Body, 0 NAUO): exact ABSR.items order on tube_only.STEP (19) & mix_type.STEP (147)
            var tubeDoc = StepDocument.ParseFile(tubeOnlyPath, StepDocument.AssemblyMaxRecords);
            var tubeProf = tubeDoc.InspectAssemblyProfile();
            Check.Equal("AP203", tubeProf.NormalizedProtocol, "tube_only normalized protocol");
            Check.True(!tubeProf.IsHierarchicalAssembly && tubeProf.NauoCount == 0, "tube_only is flattened multi-body");
            Check.Equal(19, tubeProf.SolidNodes.Count, "tube_only contains 19 manifold solids");
            Check.Equal("26.7 1660", tubeProf.SolidNodes[0].CleanPartName, "ABSR[0] clean part name (#9574, not #id order)");
            Check.Equal("gia co than_frame assy 26.7", tubeProf.SolidNodes[4].CleanPartName, "ABSR[4] clean part name");
            Check.Equal("be buoc frame assy trai", tubeProf.SolidNodes[7].CleanPartName, "ABSR[7] clean part name");
            Check.Equal("26.7 515", tubeProf.SolidNodes[13].CleanPartName, "ABSR[13] clean part name");
            Check.Equal("26.7 375", tubeProf.SolidNodes[18].CleanPartName, "ABSR[18] clean part name");
            Check.Equal(6, tubeProf.SolidNodes[4].ExpectedFaceCount, "ABSR[4] Part21 face count");
            Check.Equal(24, tubeProf.SolidNodes[7].ExpectedFaceCount, "ABSR[7] Part21 face count");

            var mixDoc = StepDocument.ParseFile(mixTypePath, StepDocument.AssemblyMaxRecords);
            var mixProf = mixDoc.InspectAssemblyProfile();
            Check.Equal(147, mixProf.SolidNodes.Count, "mix_type contains 147 manifold solids");
            Check.Equal("ong_swingarm 2", mixProf.SolidNodes[81].CleanPartName, "Nested path clean part name extraction");
            Check.True(mixProf.SolidNodes[81].AssemblyPath.StartsWith("front swingarm assy-", StringComparison.OrdinalIgnoreCase), "Preserves SOLIDWORKS sub-assembly path");
            Check.Equal("Body_122", mixProf.SolidNodes[121].CleanPartName, "NONE solid name falls back to Body_122");
            Check.Equal("Body_131", mixProf.SolidNodes[130].CleanPartName, "NONE solid name falls back to Body_131");

            // 3. Supported schema prefixes (AP203e2, AP214 with ASN.1 suffix, AP242) + strict External Reference & Cyclic NAUO rejection
            string MakeMinimalSolidStep(string schemaText, string extraEntities = "")
            {
                return
                    "ISO-10303-21; HEADER; FILE_DESCRIPTION(('p21'),'2;1'); FILE_NAME('t.step','','','','','',''); " +
                    "FILE_SCHEMA(('" + schemaText + "')); ENDSEC; DATA; " +
                    "#1=PRODUCT('P1','P1','',()); " +
                    "#2=PRODUCT_DEFINITION_FORMATION('1','',#1); " +
                    "#3=PRODUCT_DEFINITION('design','',#2,#4); " +
                    "#4=PRODUCT_DEFINITION_CONTEXT('part definition',#5,'design'); " +
                    "#5=APPLICATION_CONTEXT('automotive design'); " +
                    "#10=( LENGTH_UNIT() NAMED_UNIT(*) SI_UNIT(.MILLI.,.METRE.) ); " +
                    "#11=( GLOBAL_UNIT_ASSIGNED_CONTEXT((#10)) REPRESENTATION_CONTEXT('ctx','3D') ); " +
                    "#20=CLOSED_SHELL('',()); " +
                    "#21=MANIFOLD_SOLID_BREP('TubeBody-1-solid1',#20); " +
                    "#22=ADVANCED_BREP_SHAPE_REPRESENTATION('',(#21),#11); " +
                    extraEntities +
                    " ENDSEC; END-ISO-10303-21;";
            }

            foreach (var (schemaStr, expectedProto) in new[]
            {
                ("AP203_CONFIGURATION_CONTROLLED_3D_DESIGN_OF_MECHANICAL_PARTS_AND_ASSEMBLIES_MIM_LF { 1 0 10303 203 2 1 1 }", "AP203e2"),
                ("AUTOMOTIVE_DESIGN { 1 0 10303 214 1 1 1 1 }", "AP214"),
                ("AP242_MANAGED_MODEL_BASED_3D_ENGINEERING_MIM_LF { 1 0 10303 242 1 1 4 }", "AP242")
            })
            {
                var p = StepDocument.Parse(MakeMinimalSolidStep(schemaStr), StepDocument.AssemblyMaxRecords).InspectAssemblyProfile();
                Check.Equal(expectedProto, p.NormalizedProtocol, "Accepted schema prefix " + expectedProto);
                Check.Equal("TubeBody", p.SolidNodes[0].CleanPartName, "Single solid name parsed under " + expectedProto);
            }

            Program.ExpectCode("UnsupportedInputSchema", () =>
                StepDocument.Parse(MakeMinimalSolidStep("STRUCTURAL_ANALYSIS_DESIGN")).InspectAssemblyProfile());

            Program.ExpectCode("UnsupportedExternalReference", () =>
                StepDocument.Parse(MakeMinimalSolidStep("AUTOMOTIVE_DESIGN { 1 0 10303 214 1 1 1 1 }", "#90=EXTERNAL_SOURCE('ext.step');")).InspectAssemblyProfile());

            Program.ExpectCode("UnsupportedExternalReference", () =>
                StepDocument.Parse(MakeMinimalSolidStep("AUTOMOTIVE_DESIGN", "#90=DOCUMENT_FILE('ext.step','','',#91,'',''); #91=DOCUMENT_TYPE('cad');")).InspectAssemblyProfile());

            Program.ExpectCode("InvalidStep", () =>
                StepDocument.Parse(MakeMinimalSolidStep("AUTOMOTIVE_DESIGN",
                    "#30=PRODUCT_DEFINITION_SHAPE('','',#3); #31=SHAPE_DEFINITION_REPRESENTATION(#30,#22); " +
                    "#40=NEXT_ASSEMBLY_USAGE_OCCURRENCE('u1','u1','',#3,#3,$);")).InspectAssemblyProfile());
        }

        private static void AssemblyKernelPatchesPiSeamAndPlanarCircleStage2()
        {
            ScopeChecks.Run(() =>
            {
                // 1. Verify StepRoundTripVerifier.ResolvePolicyAndCarrier wraps MaxToleranceMm > 0.00125 mm into CadException("QualityFailure")
                using (var cylMaker = new BRepPrimAPI_MakeCylinder(15.0, 120.0))
                using (var innerMaker = new BRepPrimAPI_MakeCylinder(12.0, 120.0))
                using (var cutMaker = new BRepAlgoAPI_Cut(cylMaker.Shape(), innerMaker.Shape()))
                using (var tubeShape = cutMaker.Shape())
                {
                    var looseFacts = SolidInspector.Inspect(tubeShape);
                    looseFacts.MaxToleranceMm = 0.0049; // > 0.00125 mm -> 4 * BaseMm > 0.005 mm guard
                    Program.ExpectCode("QualityFailure", () =>
                        StepRoundTripVerifier.ResolvePolicyAndCarrier(tubeShape, looseFacts, CancellationToken.None));
                }

                // 2. Verify tube_only[04, 06] (U = pi fishmouth cylinders, 2-edge wires) achieve 6/6 face adoption & Stage 1-5 <= 0.05 mm,
                //    and tube_only[07, 13, 17] (bent + planar Geom2d_Circle endcaps) achieve 100% adoption & Stage 1-5 <= 0.05 mm!
                string tubeOnlyPath = Path.Combine(Program.Root, "docs", "step_files", "tube_only.STEP");
                string fileSha = ComputeFileSha256(tubeOnlyPath);
                var doc = StepDocument.ParseFile(tubeOnlyPath, StepDocument.AssemblyMaxRecords);
                doc.InspectAssemblyProfile();

                NativeProfile.Configure();
                using (var reader = new StepReader())
                {
                    Check.True(reader.ReadFromFile(tubeOnlyPath), "OCCT StepReader reads tube_only.STEP");
                    using (var rootShape = reader.GetRootShape())
                    {
                        var solids = PartitionTopology.Items(rootShape, TopAbs_ShapeEnum.SOLID);
                        try
                        {
                            Check.Equal(19, solids.Count, "19 solids extracted from tube_only.STEP");

                            var targets = new (int Index, int ExpectedFinalFaces, string Desc)[]
                            {
                                (4, 6, "gia co than 26.7 (fishmouth across U=pi)"),
                                (6, 6, "gia co than doi dien (fishmouth across U=pi)"),
                                (7, 20, "be buoc frame assy trai (2x90 deg bent tube)"),
                                (13, 6, "26.7 515 (planar Geom2d_Circle endcaps)"),
                                (17, 7, "26.7 375 (planar Geom2d_Circle + fishmouth)")
                            };

                            foreach (var t in targets)
                            {
                                var rawSolid = solids[t.Index];
                                var rawFacts = SolidInspector.Inspect(rawSolid);
                                Check.True(rawFacts.Valid && rawFacts.SolidCount == 1, t.Desc + " raw valid");

                                using (var norm = PcurveNormalizer.NormalizeCore(rawSolid, rawFacts, auditClosedReferences: true, cancellation: CancellationToken.None))
                                {
                                    Check.Equal(0, norm.Report.PcurveRebuilds, t.Desc + " zero pcurve rebuilds");
                                    var (policy, chain, topo) = StepRoundTripVerifier.ResolvePolicyAndCarrier(norm.Shape, norm.Report.NormalizedFacts, CancellationToken.None);
                                    var scope = ScopeValidator.ValidateCore(norm.Shape, policy, chain, topo);
                                    var terminals = DatumResolver.ResolveTerminals(norm.Shape, scope, policy);
                                    var datum = DatumResolver.ResolveFromTerminals(terminals, policy, fileSha, "A", 0.0);

                                    using (var pieces = TubeUnbender.UnbendCore(norm.Shape, policy, fileSha, "A", 0.0, datum, norm.Report.NormalizedFacts, CancellationToken.None))
                                    using (var joined = SolidAssembler.JoinCore(pieces, CancellationToken.None))
                                    {
                                        var geomVer = GeometryVerifier.Verify(joined, norm.Report.ReferenceVerification, CancellationToken.None);
                                        Check.True(geomVer.Status != "Failed", t.Desc + " GeometryVerifier passed");

                                        using (var repaired = RepairedSolidBuilder.Build(joined, Math.Min(0.005, policy.MaxWorkingLinearMm), CancellationToken.None))
                                        {
                                            int totalFaces = repaired.FaceReports.Length;
                                            int adoptedFaces = repaired.FaceReports.Count(r => r.Complete);
                                            Check.Equal(t.ExpectedFinalFaces, totalFaces, t.Desc + " final face count");
                                            Check.Equal(totalFaces, adoptedFaces, t.Desc + " 100% face adoption");

                                            string stagePath = Path.Combine(Program.Artifacts, $"p211_solid_{t.Index}.step");
                                            var exportedProfile = StepGateway.ExportVerified(repaired.Shape, repaired.VerificationFacts, stagePath);
                                            double p12Bound;
                                            using (var reimp = StepGateway.ReimportVerifiedExport(stagePath, exportedProfile, CancellationToken.None))
                                            {
                                                p12Bound = StepRoundTripVerifier.MeasureRoundTripBoundMm(repaired.Shape, reimp.Shape, reimp.Facts, exportedExactValid: true);
                                            }

                                            var budgetRows = ErrorBudgetLedger.Verify(
                                                joined,
                                                norm.Report.ReferenceVerification,
                                                p12Bound,
                                                rawFacts,
                                                repaired.FaceReports).ToList();

                                            var stageRows = budgetRows.Where(m => m.Region.StartsWith("budget/stage/", StringComparison.Ordinal)).ToList();
                                            Check.Equal(5, stageRows.Count, t.Desc + " 5 budget stages");
                                            foreach (var sRow in stageRows)
                                            {
                                                Check.True(sRow.UpperBoundMm.HasValue && sRow.UpperBoundMm.Value >= 0.0 && sRow.UpperBoundMm.Value <= 0.05,
                                                    $"{t.Desc} {sRow.Region} finite <= 0.05 mm, got {sRow.UpperBoundMm} ({sRow.Reason})");
                                            }

                                            var composed = budgetRows.Single(m => m.Region == "budget/job-path");
                                            Check.True(composed.UpperBoundMm.HasValue && composed.UpperBoundMm.Value > 0.0 && composed.UpperBoundMm.Value <= 0.05,
                                                $"{t.Desc} composed 5-stage error bound <= 0.05 mm, got {composed.UpperBoundMm}");
                                        }
                                    }
                                }
                            }
                        }
                        finally
                        {
                            PartitionTopology.Dispose(solids);
                        }
                    }
                }
            });
        }

        private static void AssemblyTubeOnlyAndMixTypeClassificationAndBom()
        {
            ScopeChecks.Run(() =>
            {
                string tubeOnlyPath = Path.Combine(Program.Root, "docs", "step_files", "tube_only.STEP");
                string tubeOnlySha = ComputeFileSha256(tubeOnlyPath);
                string mixTypePath = Path.Combine(Program.Root, "docs", "step_files", "mix_type.STEP");
                string mixTypeSha = ComputeFileSha256(mixTypePath);

                using (var asmCache = new AssemblySessionCache(maxEntries: 2))
                using (var cadCache = new CadInputSessionCache(maxEntries: 32))
                {
                    // ===============================================================
                    // 1. Sample 1: tube_only.STEP (19 solids -> 4 Bent + 9 Straight + 6 Warn + 0 NonTube, 8 true SE(3) BOM groups)
                    // ===============================================================
                    var tubeEntry = asmCache.GetOrInspect(tubeOnlyPath, tubeOnlySha, null, CancellationToken.None);
                    var tm = tubeEntry.Manifest;
                    string bomDump = string.Join(" || ", tm.BomGroups.Select(g =>
                        $"{g.BomGroupId}:[{string.Join(",", g.MemberSolidIndices)}]({g.CleanPartName},dev={g.MaxCongruenceDeviationMm:F5})"));
                    Check.Equal(19, tm.TotalSolidCount, "tube_only TotalSolidCount");
                    Check.Equal(4, tm.BentTubeCount, "tube_only BentTubeCount");
                    Check.Equal(9, tm.StraightTubeCount, "tube_only StraightTubeCount");
                    Check.Equal(13, tm.HollowTubeCount, "tube_only HollowTubeCount");
                    Check.Equal(6, tm.WarningCount, "tube_only WarningCount");
                    Check.Equal(0, tm.NonTubeCount, "tube_only NonTubeCount");
                    Check.Equal(8, tm.BomGroupCount, "tube_only 8 true SE(3) BOM groups -> " + bomDump);
                    Check.Equal(13, tm.BomGroups.Sum(g => g.Quantity), "Sum of BOM quantities equals all 13 hollow tubes");

                    Check.Equal(TubeCategories.SolidCoreTubeWarning, tm.Items[0].Category, "tube_only[0] 26.7 1660 is SolidCoreTubeWarning");
                    Check.Equal(TubeCategories.PartialBoreTubeWarning, tm.Items[2].Category, "tube_only[2] 42.2 960 rescued as PartialBoreTubeWarning");
                    Check.Equal(TubeCategories.SolidCoreTubeWarning, tm.Items[15].Category, "tube_only[15] cang truoc is SolidCoreTubeWarning");
                    Check.Equal(TubeCategories.SolidCoreTubeWarning, tm.Items[16].Category, "tube_only[16] can_sau is SolidCoreTubeWarning");

                    // Verify exact SE(3) congruence pairs (det(R) = +1, BRepExtrema surface deviation <= 0.005 mm)
                    Check.Equal(tm.Items[7].BomGroupId, tm.Items[8].BomGroupId, "be buoc trai/phai [7, 8] share BOM-01");
                    Check.Equal(2, tm.Items[7].BomQuantity, "BOM-01 quantity is 2");
                    Check.Equal(tm.Items[9].BomGroupId, tm.Items[10].BomGroupId, "thanh giang trai/phai [9, 10] are 180-deg SE(3) congruent planar U-tubes (dev <= 0.005 mm)");
                    Check.Equal(tm.Items[11].BomGroupId, tm.Items[12].BomGroupId, "Part1/Part2 [11, 12] are SE(3) clocking-congruent straight tubes (dev <= 0.005 mm)");
                    Check.Equal(tm.Items[13].BomGroupId, tm.Items[14].BomGroupId, "26.7 515 [13, 14] share BOM-07");
                    Check.Equal(tm.Items[17].BomGroupId, tm.Items[18].BomGroupId, "26.7 375 [17, 18] share BOM-08");
                    Check.True(tm.BomGroups.All(g => g.MaxCongruenceDeviationMm <= 0.015), "All tube_only SE(3) BOM groups satisfy surface congruence <= 0.015 mm");

                    // Verify full 5-stage audited Unbend on ALL BOM representatives AND individual [10, 12] members of tube_only.STEP
                    string tubeOutDir = Path.Combine(Program.Artifacts, "p212-tube-only-out");
                    foreach (int solidIdx in tm.BomGroups.Select(g => g.RepresentativeSolidIndex).Concat(new[] { 10, 12 }).Distinct())
                    {
                        var item = tm.Items[solidIdx];
                        var exec = StepRoundTripVerifier.Execute(
                            tubeOnlyPath,
                            tubeOnlySha,
                            tubeOutDir,
                            Guid.NewGuid().ToString("N"),
                            "A",
                            0.0,
                            auditClosedReferences: true,
                            onState: null,
                            cancellation: CancellationToken.None,
                            sessionCache: cadCache,
                            skipSourcePreview: true,
                            assemblyCache: asmCache,
                            assemblySolidIndex: solidIdx,
                            forceTubeOverride: false,
                            customOutputStem: item.CleanPartName + "_Idx" + solidIdx);

                        Check.True(exec.StepExportCompleted && File.Exists(exec.OutputStepPath), $"Unbent solid[{solidIdx}] ({item.CleanPartName})");
                        Check.Equal(exec.TotalEvaluatedFaceCount, exec.AdoptedFaceCount, $"100% face adoption on solid[{solidIdx}] ({item.CleanPartName})");
                        Check.True(exec.ComposedErrorUpperBoundMm.HasValue && exec.ComposedErrorUpperBoundMm.Value <= 0.05,
                            $"solid[{solidIdx}] ({item.CleanPartName}) composed 5-stage bound <= 0.05 mm, got {exec.ComposedErrorUpperBoundMm}");
                    }

                    // ===============================================================
                    // 2. Sample 2: mix_type.STEP (147 solids -> 4 Bent + 21 Straight + 6 Warn + 116 NonTube, 10 true SE(3) BOM groups)
                    // ===============================================================
                    var mixEntry = asmCache.GetOrInspect(mixTypePath, mixTypeSha, null, CancellationToken.None);
                    var mm = mixEntry.Manifest;
                    string diagNonExpected = string.Join(" | ", mm.Items
                        .Where(x => x.IsHollowTube || x.IsWarning)
                        .Select(x => $"[{x.SolidIndex}]{x.CleanPartName}:{x.Category}"));

                    Check.Equal(147, mm.TotalSolidCount, "mix_type TotalSolidCount");
                    Check.Equal(4, mm.BentTubeCount, "mix_type BentTubeCount: " + diagNonExpected);
                    Check.Equal(21, mm.StraightTubeCount, "mix_type StraightTubeCount: " + diagNonExpected);
                    Check.Equal(25, mm.HollowTubeCount, "mix_type HollowTubeCount: " + diagNonExpected);
                    Check.Equal(6, mm.WarningCount, "mix_type WarningCount: " + diagNonExpected);
                    Check.Equal(116, mm.NonTubeCount, "mix_type NonTubeCount (zero false positives across 116 mechanical parts): " + diagNonExpected);
                    Check.Equal(10, mm.BomGroupCount, "mix_type 10 true SE(3) BOM groups");
                    Check.Equal(25, mm.BomGroups.Sum(g => g.Quantity), "Sum of mix_type BOM quantities equals all 25 hollow tubes");

                    // Verify cang truoc [34] with attached tabs is classified as SolidCoreTubeWarning
                    Check.Equal(TubeCategories.SolidCoreTubeWarning, mm.Items[34].Category, "mix_type[34] cang truoc with attached tabs is SolidCoreTubeWarning");

                    // Verify A-arm swingarm tubes: ong_swingarm 1 + 2 (8 SE(3)-congruent angled struts, dev=0.0136 mm) and ong_swingarm 3 (4 cross-tubes)
                    var sw12 = mm.BomGroups.Single(g => g.CleanPartName == "ong_swingarm 1");
                    var sw3 = mm.BomGroups.Single(g => g.CleanPartName == "ong_swingarm 3");
                    Check.Equal(8, sw12.Quantity, "ong_swingarm 1+2 SE(3)-congruent BOM Qty == 8");
                    Check.Equal(4, sw3.Quantity, "ong_swingarm 3 BOM Qty == 4");
                    Check.True(sw12.BomGroupId != sw3.BomGroupId, "ong_swingarm 1/2 and ong_swingarm 3 stay in separate SE(3) BOM groups");

                    // Verify audited Unbend on ALL 10 SE(3) BOM representatives of mix_type.STEP + ong_swingarm 2 [81] (covering all 25/25 hollow tubes!)
                    string mixOutDir = Path.Combine(Program.Artifacts, "p212-mix-swingarm-out");
                    foreach (int swIdx in mm.BomGroups.Select(g => g.RepresentativeSolidIndex).Concat(new[] { 81 }).Distinct())
                    {
                        var swItem = mm.Items[swIdx];
                        var execSw = StepRoundTripVerifier.Execute(
                            mixTypePath,
                            mixTypeSha,
                            mixOutDir,
                            Guid.NewGuid().ToString("N"),
                            "A",
                            0.0,
                            auditClosedReferences: true,
                            onState: null,
                            cancellation: CancellationToken.None,
                            sessionCache: cadCache,
                            skipSourcePreview: true,
                            assemblyCache: asmCache,
                            assemblySolidIndex: swIdx);

                        Check.Equal(execSw.TotalEvaluatedFaceCount, execSw.AdoptedFaceCount, $"100% face adoption on {swItem.CleanPartName} [{swIdx}]");
                        Check.True(execSw.ComposedErrorUpperBoundMm.HasValue && execSw.ComposedErrorUpperBoundMm.Value <= 0.05,
                            $"{swItem.CleanPartName} [{swIdx}] composed bound <= 0.05 mm, got {execSw.ComposedErrorUpperBoundMm}");
                    }

                    // Verify Target-Budget Adaptive Rossignac-Borrel Ghost Mesh Clustering on mix_type.STEP (147 solids, 12 SKF bearings + 4 tyres):
                    // Hard guarantee: GhostNonTubeTriangleCount <= 35,000 and full PreviewArtifactLoader round-trip!
                    string ctxJobId = Guid.NewGuid().ToString("N");
                    var ctxPreview = PreviewMesher.BuildAssemblyContextPreview(mixEntry, ctxJobId, mixTypeSha, CancellationToken.None);
                    Check.True(mixEntry.BaseContextMesh != null, "BaseContextMesh cached on CachedAssemblyEntry");
                    Check.True(mixEntry.BaseContextMesh.SelectableTubeTriangleCount > 100, "Selectable hollow tubes tessellated cleanly");
                    Check.True(mixEntry.BaseContextMesh.GhostNonTubeTriangleCount > 100 &&
                               mixEntry.BaseContextMesh.GhostNonTubeTriangleCount <= PreviewMesher.MaxGhostNonTubeTriangles,
                        $"Adaptive Ghost clustering kept NonTube+Warning triangles <= 35,000, got {mixEntry.BaseContextMesh.GhostNonTubeTriangleCount}");

                    string ctxDir = Path.Combine(Program.Artifacts, ctxJobId);
                    Directory.CreateDirectory(ctxDir);
                    string ctxJson = Tube.Transport.PreviewArtifactLoader.Serialize(ctxPreview);
                    Check.True(Encoding.UTF8.GetByteCount(ctxJson) < 8 * 1024 * 1024, $"Serialized AssemblyContext JSON stays compact (< 8 MiB), got {Encoding.UTF8.GetByteCount(ctxJson)} bytes");
                    string ctxPath = Path.Combine(ctxDir, "preview-assembly-context.json");
                    File.WriteAllText(ctxPath, ctxJson, new UTF8Encoding(false));
                    var reloadedCtx = Tube.Transport.PreviewArtifactLoader.LoadVerified(ctxPath, Program.Artifacts, ctxJobId, mixTypeSha);
                    Check.Equal("AssemblyContext", reloadedCtx.CoordinateSpace, "Reloaded AssemblyContext coordinate space");
                    Check.Equal(reloadedCtx.TriangleIndices.Length / 3, reloadedCtx.TriangleSolidIndices.Length, "TriangleSolidIndices matches triangle count");
                }
            });
        }

        private static void AssemblyHierarchicalAp214NauoAndMirrorChiralityGuard()
        {
            ScopeChecks.Run(() =>
            {
                // ===============================================================
                // 1. Real 2-level nested AP214 NAUO / CDSR / IDT assembly with shared TShape instances
                // ===============================================================
                string ap214Path = Path.Combine(Program.Artifacts, "nested_ap214_assy.step");
                using (var protoTube = CarrierFixtureBuilder.BentTube(90.0, Math.PI / 3.0))
                using (var plateBox = new BRepPrimAPI_MakeBox(new Pnt(-50, -50, -250), 200, 120, 6))
                using (var plateShape = plateBox.Shape())
                using (var subAssy1 = new TopoDS_Compound())
                using (var subAssy2 = new TopoDS_Compound())
                using (var rootAssy = new TopoDS_Compound())
                using (var builder = new BRep_Builder())
                {
                    builder.MakeCompound(subAssy1);
                    builder.MakeCompound(subAssy2);
                    builder.MakeCompound(rootAssy);

                    var localShiftA = new Trsf();
                    localShiftA.SetTranslation(new Vec(0, 0, 0));
                    var localShiftB = new Trsf();
                    localShiftB.SetRotation(new Ax1(new Pnt(0, 0, 0), new Dir(0, 0, 1)), Math.PI / 4.0);
                    localShiftB.SetTranslationPart(new Vec(120, 40, 0));

                    using var locA = new TopLoc_Location(localShiftA);
                    using var locB = new TopLoc_Location(localShiftB);
                    using var instA = protoTube.Located(locA);
                    using var instB = protoTube.Located(locB);
                    builder.Add(subAssy1, instA);
                    builder.Add(subAssy1, instB);

                    // Place subAssy1 twice inside rootAssy at two different 3D poses + 1 NonTube plate = 5 solids total
                    var subPose1 = new Trsf();
                    subPose1.SetTranslation(new Vec(0, 0, 0));
                    var subPose2 = new Trsf();
                    subPose2.SetRotation(new Ax1(new Pnt(0, 0, 0), new Dir(1, 0, 0)), Math.PI / 6.0);
                    subPose2.SetTranslationPart(new Vec(0, 350, 80));

                    using var subLoc1 = new TopLoc_Location(subPose1);
                    using var subLoc2 = new TopLoc_Location(subPose2);
                    using var placedSub1 = subAssy1.Located(subLoc1);
                    using var placedSub2 = subAssy1.Located(subLoc2);

                    builder.Add(rootAssy, placedSub1);
                    builder.Add(rootAssy, placedSub2);
                    builder.Add(rootAssy, plateShape);

                    NativeProfile.Configure("AP214IS", "MM");
                    NativeProfile.SetAssemblyMode(true);
                    try
                    {
                        using var writer = new StepWriter();
                        Check.True(writer.AddSolid(rootAssy) && writer.WriteToFile(ap214Path), "Wrote 2-level nested AP214 NAUO assembly");
                    }
                    finally
                    {
                        NativeProfile.SetAssemblyMode(false);
                        NativeProfile.Configure();
                    }
                }

                string ap214Sha = ComputeFileSha256(ap214Path);
                using (var asmCache = new AssemblySessionCache())
                using (var cadCache = new CadInputSessionCache())
                {
                    var entry = asmCache.GetOrInspect(ap214Path, ap214Sha, null, CancellationToken.None);
                    var mf = entry.Manifest;
                    Check.Equal("AP214", mf.NormalizedProtocol, "Nested assembly parsed as AP214");
                    Check.True(mf.IsHierarchicalAssembly && entry.Profile.NauoCount >= 3, "Hierarchical NAUO assembly graph detected");
                    Check.Equal(5, mf.TotalSolidCount, "4 nested tube instances + 1 plate = 5 solids");
                    Check.Equal(4, mf.BentTubeCount, "All 4 nested instances recognized as BentTube");
                    Check.Equal(1, mf.NonTubeCount, "Flat box plate recognized as NonTube");
                    Check.Equal(1, mf.BomGroupCount, "All 4 proper rigid instances merged into 1 BOM group");
                    Check.Equal(4, mf.BomGroups[0].Quantity, "BOM-01 quantity == 4");

                    // Verify TShape sharing was detected before baking, AND every WorldSolid now has Identity location everywhere!
                    var tubeProtos = entry.Solids.Where((s, idx) => mf.Items[idx].IsHollowTube).Select(s => s.PrototypeGroupIndex).Distinct().ToArray();
                    Check.Equal(1, tubeProtos.Length, "IsPartner() TShape sharing preserved across 2-level nested AP214 NAUO occurrences");

                    for (int i = 0; i < entry.Solids.Count; i++)
                    {
                        using var loc = entry.Solids[i].WorldSolid.Location();
                        Check.True(loc.IsIdentity(), $"Baked WorldSolid[{i}] root location is Identity");
                    }

                    // Unbend one rotated nested instance (solid index 3) and verify full 5-stage <= 0.05 mm!
                    int rotatedInstIdx = mf.BomGroups[0].MemberSolidIndices.Last();
                    var execAp214 = StepRoundTripVerifier.Execute(
                        ap214Path,
                        ap214Sha,
                        Path.Combine(Program.Artifacts, "p212-ap214-out"),
                        Guid.NewGuid().ToString("N"),
                        "A",
                        0.0,
                        auditClosedReferences: true,
                        onState: null,
                        cancellation: CancellationToken.None,
                        sessionCache: cadCache,
                        skipSourcePreview: false,
                        assemblyCache: asmCache,
                        assemblySolidIndex: rotatedInstIdx);
                    Check.True(execAp214.StepExportCompleted && execAp214.ComposedErrorUpperBoundMm <= 0.05,
                        "Rotated nested AP214 tube instance unbent with 5-stage error <= 0.05 mm");
                }

                // ===============================================================
                // 2. Adversarial Chirality Guard (det(R) = -1 Mirror MUST NOT merge!)
                //    + Force Inspect as Tube on thick-walled hollow bush (t/OD = 0.30)
                //    + SolidCore ID=0 strict refusal + SessionCache Fast->Audited RAM upgrade
                // ===============================================================
                string chiralPath = Path.Combine(Program.Artifacts, "chiral_mirror_and_thickbush.step");
                string oriStep = Path.Combine(Program.Root, "docs", "3dtube_ori.STEP");
                using (var importedOri = StepGateway.Import(oriStep))
                using (var outerBush = new BRepPrimAPI_MakeCylinder(new Ax2(new Pnt(0, 600, 0), new Dir(0, 0, 1)), 15.0, 90.0)) // OD = 30
                using (var innerBush = new BRepPrimAPI_MakeCylinder(new Ax2(new Pnt(0, 600, 0), new Dir(0, 0, 1)), 6.0, 90.0))  // ID = 12 -> t = 9, t/OD = 0.30 > 0.22!
                using (var bushCut = new BRepAlgoAPI_Cut(outerBush.Shape(), innerBush.Shape()))
                using (var thickBush = bushCut.Shape())
                using (var compound = new TopoDS_Compound())
                using (var builder = new BRep_Builder())
                {
                    // Solid 0: Original chiral 3D bent tube (det = +1)
                    // Solid 1: Mirror reflection across plane Y = -350 (det = -1 -> opposite chirality!)
                    var mirrorTrsf = new Trsf();
                    mirrorTrsf.SetMirror(new Ax2(new Pnt(0, -350, 0), new Dir(0, 1, 0)));
                    Check.True(mirrorTrsf.IsNegative(), "Mirror transform has det = -1");
                    using var mirrorXform = new BRepBuilderAPI_Transform(importedOri.Shape, mirrorTrsf, true);
                    using var mirroredRightTube = mirrorXform.Shape();

                    // Solid 2: Proper rigid rotated + translated copy of Solid 0 (det = +1 -> MUST merge with Solid 0!)
                    var properTrsf = new Trsf();
                    properTrsf.SetRotation(new Ax1(new Pnt(0, 0, 0), new Dir(0, 0, 1)), 1.15);
                    properTrsf.SetTranslationPart(new Vec(500, 250, -120));
                    Check.True(!properTrsf.IsNegative(), "Proper rigid transform has det = +1");
                    using var properXform = new BRepBuilderAPI_Transform(importedOri.Shape, properTrsf, true);
                    using var properRotatedCopy = properXform.Shape();

                    builder.MakeCompound(compound);
                    builder.Add(compound, importedOri.Shape);
                    builder.Add(compound, mirroredRightTube);
                    builder.Add(compound, properRotatedCopy);
                    builder.Add(compound, thickBush);

                    NativeProfile.Configure();
                    using var writer = new StepWriter();
                    Check.True(writer.AddSolid(compound) && writer.WriteToFile(chiralPath), "Wrote chiral mirror + thick bush STEP");
                }

                string chiralSha = ComputeFileSha256(chiralPath);
                using (var asmCache = new AssemblySessionCache())
                using (var cadCache = new CadInputSessionCache())
                {
                    var cEntry = asmCache.GetOrInspect(chiralPath, chiralSha, null, CancellationToken.None);
                    var cm = cEntry.Manifest;
                    Check.Equal(4, cm.TotalSolidCount, "4 solids in chiral fixture");
                    Check.Equal(3, cm.BentTubeCount, "3 chiral bent tubes recognized");
                    Check.Equal(1, cm.NonTubeCount, "Thick-walled bush (t/OD = 0.30 > 0.22) defaults to NonTube");

                    // CRITICAL: Solid 0 and Solid 2 (det = +1) MUST merge (Qty = 2), while Solid 1 (det = -1 mirror) MUST stay separate (Qty = 1)!
                    Check.Equal(2, cm.BomGroupCount, "Left-hand (x2) and Mirror Right-hand (x1) MUST separate into 2 BOM groups!");
                    Check.Equal(cm.Items[0].BomGroupId, cm.Items[2].BomGroupId, "Proper rigid copy [2] merges with [0]");
                    Check.True(cm.Items[0].BomGroupId != cm.Items[1].BomGroupId, "Mirror-reflected chiral tube [1] (det = -1) NEVER merges with [0]!");
                    Check.Equal(2, cm.Items[0].BomQuantity, "Left-hand BOM quantity == 2");
                    Check.Equal(1, cm.Items[1].BomQuantity, "Right-hand mirror BOM quantity == 1");

                    // Thick bush [3]: blocked without ForceTubeOverride, succeeds WITH ForceTubeOverride!
                    Program.ExpectCode("NonTubeSelected", () =>
                        StepRoundTripVerifier.PreviewDatum(chiralPath, chiralSha, Guid.NewGuid().ToString("N"), "A", 0.0, null, CancellationToken.None, cadCache, asmCache, 3, forceTubeOverride: false));

                    var forcedPreview = StepRoundTripVerifier.PreviewDatum(chiralPath, chiralSha, Guid.NewGuid().ToString("N"), "A", 0.0, null, CancellationToken.None, cadCache, asmCache, 3, forceTubeOverride: true);
                    Check.Near(30.0, forcedPreview.Datum.OuterDiameterMm, 1e-3, "Force Inspect as Tube recognized OD = 30 mm");
                    Check.Near(12.0, forcedPreview.Datum.InnerDiameterMm, 1e-3, "Force Inspect as Tube recognized ID = 12 mm");
                    Check.Equal(TubeCategories.StraightTube, cm.Items[3].Category, "Force Inspect promoted thick hollow bush item category");
                    Check.Equal(4, cm.HollowTubeCount, "Manifest HollowTubeCount updated to 4 after Force Inspect promotion");
                    Check.Equal(0, cm.NonTubeCount, "Manifest NonTubeCount updated to 0 after Force Inspect promotion");

                    // Simulate cold worker session restart: fresh caches re-promote ForceOverrideSolidIndices=[3] and unbend cleanly!
                    using (var freshAsmCache = new AssemblySessionCache())
                    using (var freshCadCache = new CadInputSessionCache())
                    {
                        var coldEntry = freshAsmCache.GetOrInspect(chiralPath, chiralSha, null, CancellationToken.None);
                        Check.Equal(TubeCategories.NonTube, coldEntry.Manifest.Items[3].Category, "Fresh cold worker starts with [3] as NonTube");
                        StepRoundTripVerifier.EnsureForcedOverridesPromoted(chiralPath, chiralSha, new[] { 3 }, freshCadCache, freshAsmCache, CancellationToken.None);
                        Check.Equal(TubeCategories.StraightTube, coldEntry.Manifest.Items[3].Category, "EnsureForcedOverridesPromoted restored [3] on cold worker");
                        Check.Equal(4, coldEntry.Manifest.HollowTubeCount, "Cold worker manifest HollowTubeCount synchronized to 4");
                        var coldForcedExec = StepRoundTripVerifier.Execute(
                            chiralPath,
                            chiralSha,
                            Path.Combine(Program.Artifacts, "p212-cold-forced-out"),
                            Guid.NewGuid().ToString("N"),
                            "A",
                            0.0,
                            auditClosedReferences: true,
                            onState: null,
                            cancellation: CancellationToken.None,
                            sessionCache: freshCadCache,
                            skipSourcePreview: true,
                            assemblyCache: freshAsmCache,
                            assemblySolidIndex: 3,
                            forceTubeOverride: true);
                        Check.True(coldForcedExec.StepExportCompleted && coldForcedExec.ComposedErrorUpperBoundMm <= 0.05,
                            "Promoted thick hollow bush unbends with <= 0.05 mm bound on fresh cold worker session");
                    }

                    // SolidCore ID=0 bar in tube_only[0] is strictly refused even with ForceTubeOverride == true!
                    string tubeOnlyPath = Path.Combine(Program.Root, "docs", "step_files", "tube_only.STEP");
                    string tubeOnlySha = ComputeFileSha256(tubeOnlyPath);
                    Program.ExpectCode("SolidCoreTubeUnsupported", () =>
                        StepRoundTripVerifier.PreviewDatum(tubeOnlyPath, tubeOnlySha, Guid.NewGuid().ToString("N"), "A", 0.0, null, CancellationToken.None, cadCache, asmCache, 0, forceTubeOverride: true));

                    // Verify CadInputSessionCache composite key (InputSha256, SolidIndex) + Fast->Audited in-RAM upgrade!
                    StepRoundTripVerifier.PreviewDatum(tubeOnlyPath, tubeOnlySha, Guid.NewGuid().ToString("N"), "A", 0.0, null, CancellationToken.None, cadCache, asmCache, 7);
                    StepRoundTripVerifier.PreviewDatum(tubeOnlyPath, tubeOnlySha, Guid.NewGuid().ToString("N"), "A", 0.0, null, CancellationToken.None, cadCache, asmCache, 13);
                    Check.True(cadCache.Contains(tubeOnlyPath.Length > 0 ? tubeOnlySha : "", 7) && cadCache.Contains(tubeOnlySha, 13), "Composite cache holds both solid 7 and solid 13 simultaneously");
                    Check.True(cadCache.GetMasterFingerprintForTesting(tubeOnlySha, 7) != cadCache.GetMasterFingerprintForTesting(tubeOnlySha, 13), "Distinct cached master fingerprints per solid index");

                    int upgradesBefore = cadCache.AuditUpgradeCount;
                    var upgradedExec = StepRoundTripVerifier.Execute(
                        tubeOnlyPath,
                        tubeOnlySha,
                        Path.Combine(Program.Artifacts, "p212-upgrade-out"),
                        Guid.NewGuid().ToString("N"),
                        "A",
                        0.0,
                        auditClosedReferences: true,
                        onState: null,
                        cancellation: CancellationToken.None,
                        sessionCache: cadCache,
                        skipSourcePreview: true,
                        assemblyCache: asmCache,
                        assemblySolidIndex: 7);
                    Check.Equal(upgradesBefore + 1, cadCache.AuditUpgradeCount, "Fast cached assembly solid upgraded to Audited via RawSourceShapeForAudit in RAM");
                    Check.True(upgradedExec.ComposedErrorUpperBoundMm.HasValue && upgradedExec.ComposedErrorUpperBoundMm.Value <= 0.05, "Upgraded assembly solid has finite <= 0.05 mm bound");
                }
            });
        }

        private static void AssemblyMappedItemAndForceInspectBomGuard()
        {
            ScopeChecks.Run(() =>
            {
                // ===============================================================
                // 1. Real OCCT MAPPED_ITEM + REPRESENTATION_MAP Assembly (both 0-NAUO and NAUO+MAPPED_ITEM + cycle guard)
                // ===============================================================
                string rawBaseStep = Path.Combine(Program.Artifacts, "mapped_base_seed.step");
                using (var protoTube = CarrierFixtureBuilder.BentTube(85.0, Math.PI / 3.0))
                using (var plateBox = new BRepPrimAPI_MakeBox(new Pnt(-40, -40, -180), 160, 100, 6))
                using (var plateShape = plateBox.Shape())
                using (var seedCompound = new TopoDS_Compound())
                using (var builder = new BRep_Builder())
                {
                    builder.MakeCompound(seedCompound);
                    builder.Add(seedCompound, protoTube);
                    builder.Add(seedCompound, plateShape);
                    NativeProfile.Configure("AP214IS", "MM");
                    try
                    {
                        using var writer = new StepWriter();
                        Check.True(writer.AddSolid(seedCompound) && writer.WriteToFile(rawBaseStep), "Wrote seed STEP for MAPPED_ITEM fixture");
                    }
                    finally
                    {
                        NativeProfile.Configure();
                    }
                }

                var seedDoc = StepDocument.ParseFile(rawBaseStep, StepDocument.AssemblyMaxRecords);
                var origRepEntry = seedDoc.Records.Single(kv =>
                    kv.Value.Components.ContainsKey("ADVANCED_BREP_SHAPE_REPRESENTATION") ||
                    kv.Value.Components.ContainsKey("SHAPE_REPRESENTATION"));
                int origAbsrId = origRepEntry.Key;
                var origAbsrVals = origRepEntry.Value.Components.TryGetValue("ADVANCED_BREP_SHAPE_REPRESENTATION", out var abVals)
                    ? abVals
                    : origRepEntry.Value.Components["SHAPE_REPRESENTATION"];
                int ctxId = origAbsrVals[2].Reference;
                var seedSolids = origAbsrVals[1].Items
                    .Where(it => it.Kind == "reference" && seedDoc.Records[it.Reference].Components.ContainsKey("MANIFOLD_SOLID_BREP"))
                    .Select(it => it.Reference)
                    .ToArray();
                Check.Equal(2, seedSolids.Length, "Seed STEP has 2 MANIFOLD_SOLID_BREPs");
                int tubeSolidId = seedSolids[0];
                int plateSolidId = seedSolids[1];

                string rawText = File.ReadAllText(rawBaseStep);
                var absrLineRegex = new System.Text.RegularExpressions.Regex(
                    @"#" + origAbsrId + @"\s*=\s*(?:ADVANCED_BREP_)?SHAPE_REPRESENTATION\s*\([^;]*\)\s*;");
                Check.True(absrLineRegex.IsMatch(rawText), "Located seed root shape representation record");

                // 1A: 0-NAUO MAPPED_ITEM + REPRESENTATION_MAP assembly (2 rotated/translated tube instances + 1 plate = 3 solids)
                string mapped0NauoReplacement =
                    "#900001=CARTESIAN_POINT('',(0.,0.,0.));\n" +
                    "#900002=DIRECTION('',(0.,0.,1.));\n" +
                    "#900003=DIRECTION('',(1.,0.,0.));\n" +
                    "#900004=AXIS2_PLACEMENT_3D('',#900001,#900002,#900003);\n" +
                    "#900005=CARTESIAN_POINT('',(240.,110.,35.));\n" +
                    "#900006=DIRECTION('',(0.,0.,1.));\n" +
                    "#900007=DIRECTION('',(0.,1.,0.));\n" +
                    "#900008=AXIS2_PLACEMENT_3D('',#900005,#900006,#900007);\n" +
                    $"#900010=ADVANCED_BREP_SHAPE_REPRESENTATION('MappedBentRail',(#900004,#{tubeSolidId}),#{ctxId});\n" +
                    "#900011=REPRESENTATION_MAP(#900004,#900010);\n" +
                    "#900012=MAPPED_ITEM('MappedRail_Left',#900011,#900004);\n" +
                    "#900013=MAPPED_ITEM('MappedRail_RightRot',#900011,#900008);\n" +
                    $"#{origAbsrId}=SHAPE_REPRESENTATION('RootMappedAssy',(#900004,#900012,#900013,#{plateSolidId}),#{ctxId});";

                string mapped0NauoPath = Path.Combine(Program.Artifacts, "mapped_0nauo_assy.step");
                File.WriteAllText(mapped0NauoPath, absrLineRegex.Replace(rawText, mapped0NauoReplacement, 1), new UTF8Encoding(false));
                string mapped0NauoSha = ComputeFileSha256(mapped0NauoPath);

                using (var asmCache = new AssemblySessionCache())
                using (var cadCache = new CadInputSessionCache())
                {
                    var mEntry = asmCache.GetOrInspect(mapped0NauoPath, mapped0NauoSha, null, CancellationToken.None);
                    var mm = mEntry.Manifest;
                    Check.True(mEntry.Profile.IsHierarchicalAssembly && mEntry.Profile.NauoCount == 0, "0-NAUO MAPPED_ITEM assembly detected as hierarchical");
                    Check.Equal(3, mm.TotalSolidCount, "OCCT + Part21 resolved 2 MAPPED_ITEM tubes + 1 plate = 3 solids");
                    Check.Equal(2, mm.BentTubeCount, "Both MAPPED_ITEM occurrences classified as BentTube");
                    Check.Equal(1, mm.NonTubeCount, "Plate classified as NonTube");
                    Check.Equal(1, mm.BomGroupCount, "Both proper-rigid MAPPED_ITEM tubes merged into 1 SE(3) BOM group");
                    Check.Equal(2, mm.BomGroups[0].Quantity, "MAPPED_ITEM BOM Qty == 2");
                    Check.Equal("MappedRail_Left", mm.Items[0].InstanceTag, "First MAPPED_ITEM occurrence tag preserved");
                    Check.Equal("MappedRail_RightRot", mm.Items[1].InstanceTag, "Second MAPPED_ITEM occurrence tag preserved");
                    Check.Equal(mEntry.Solids[0].PrototypeGroupIndex, mEntry.Solids[1].PrototypeGroupIndex, "IsPartner() TShape sharing preserved on MAPPED_ITEM instances");

                    var execMapped = StepRoundTripVerifier.Execute(
                        mapped0NauoPath,
                        mapped0NauoSha,
                        Path.Combine(Program.Artifacts, "p21-mapped-out"),
                        Guid.NewGuid().ToString("N"),
                        "A",
                        0.0,
                        auditClosedReferences: true,
                        onState: null,
                        cancellation: CancellationToken.None,
                        sessionCache: cadCache,
                        skipSourcePreview: true,
                        assemblyCache: asmCache,
                        assemblySolidIndex: 1);
                    Check.True(execMapped.StepExportCompleted && execMapped.ComposedErrorUpperBoundMm <= 0.05,
                        "Rotated MAPPED_ITEM occurrence [1] unbent with 5-stage bound <= 0.05 mm");
                }

                // 1B: NAUO + MAPPED_ITEM (without ITEM_DEFINED_TRANSFORMATION) profile transform resolution + cyclic MAPPED_ITEM rejection
                int origPdId = seedDoc.Records.Single(kv => kv.Value.Components.ContainsKey("PRODUCT_DEFINITION")).Key;
                int origPdcId = seedDoc.Records[origPdId].Components["PRODUCT_DEFINITION"][3].Reference;
                string nauoMappedExtra =
                    "#910001=PRODUCT('ChildMappedTube','ChildMappedTube','',());\n" +
                    "#910002=PRODUCT_DEFINITION_FORMATION('1','',#910001);\n" +
                    $"#910003=PRODUCT_DEFINITION('design','',#910002,#{origPdcId});\n" +
                    "#910004=PRODUCT_DEFINITION_SHAPE('','',#910003);\n" +
                    "#910005=SHAPE_DEFINITION_REPRESENTATION(#910004,#900010);\n" +
                    $"#910010=NEXT_ASSEMBLY_USAGE_OCCURRENCE('MappedRail_Left','MappedRail_Left','',#{origPdId},#910003,$);\n" +
                    $"#910011=NEXT_ASSEMBLY_USAGE_OCCURRENCE('MappedRail_RightRot','MappedRail_RightRot','',#{origPdId},#910003,$);\n" +
                    "#910012=PRODUCT_DEFINITION_SHAPE('','',#910010);\n" +
                    "#910013=PRODUCT_DEFINITION_SHAPE('','',#910011);\n" +
                    $"#910014=SHAPE_REPRESENTATION_RELATIONSHIP('','',#{origAbsrId},#900010);\n" +
                    "#910015=CONTEXT_DEPENDENT_SHAPE_REPRESENTATION(#910014,#910012);\n" +
                    $"#910016=SHAPE_REPRESENTATION_RELATIONSHIP('','',#{origAbsrId},#900010);\n" +
                    "#910017=CONTEXT_DEPENDENT_SHAPE_REPRESENTATION(#910016,#910013);\n";

                string nauoMappedText = absrLineRegex
                    .Replace(rawText, mapped0NauoReplacement + "\n" + nauoMappedExtra, 1);
                var nauoMappedProf = StepDocument.Parse(nauoMappedText, StepDocument.AssemblyMaxRecords).InspectAssemblyProfile();
                Check.True(nauoMappedProf.IsHierarchicalAssembly && nauoMappedProf.NauoCount == 2, "NAUO + MAPPED_ITEM profile parsed");
                Check.Equal(3, nauoMappedProf.SolidNodes.Count, "NAUO + MAPPED_ITEM resolved 1 parent plate + 2 child occurrences = 3 nodes");
                var rotNode = nauoMappedProf.SolidNodes.Single(n => n.InstanceTag == "MappedRail_RightRot");
                Check.Near(240.0, rotNode.WorldTransform.TxMm, 1e-6, "NAUO + MAPPED_ITEM resolved Tx = 240 mm without IDT");
                Check.Near(110.0, rotNode.WorldTransform.TyMm, 1e-6, "NAUO + MAPPED_ITEM resolved Ty = 110 mm without IDT");
                Check.Near(35.0, rotNode.WorldTransform.TzMm, 1e-6, "NAUO + MAPPED_ITEM resolved Tz = 35 mm without IDT");
                Check.Near(1.0, rotNode.WorldTransform.Determinant, 1e-6, "NAUO + MAPPED_ITEM rotation det(R) == +1");

                // 1C: ISO 10303-42 CARTESIAN_TRANSFORMATION_OPERATOR_3D('name','desc',axis1,axis2,local_origin,scale,axis3)
                //     Verify both 7-arg right-handed rotation, left-handed mirror (det = -1), and omitted ($) axes!
                string ctoMappedStep =
                    "ISO-10303-21; HEADER; FILE_DESCRIPTION(('cto'),'2;1'); FILE_NAME('cto.step','','','','','',''); " +
                    "FILE_SCHEMA(('AUTOMOTIVE_DESIGN')); ENDSEC; DATA; " +
                    "#1=PRODUCT('RootP','RootP','',()); #2=PRODUCT_DEFINITION_FORMATION('1','',#1); #3=PRODUCT_DEFINITION('d','',#2,#4); " +
                    "#4=PRODUCT_DEFINITION_CONTEXT('p',#5,'d'); #5=APPLICATION_CONTEXT('a'); " +
                    "#10=( LENGTH_UNIT() NAMED_UNIT(*) SI_UNIT(.MILLI.,.METRE.) ); " +
                    "#11=( GLOBAL_UNIT_ASSIGNED_CONTEXT((#10)) REPRESENTATION_CONTEXT('ctx','3D') ); " +
                    "#12=CARTESIAN_POINT('',(0.,0.,0.)); #13=DIRECTION('',(0.,0.,1.)); #14=DIRECTION('',(1.,0.,0.)); " +
                    "#15=AXIS2_PLACEMENT_3D('',#12,#13,#14); " +
                    "#16=DIRECTION('',(0.,1.,0.)); #17=DIRECTION('',(-1.,0.,0.)); #18=DIRECTION('',(0.,0.,-1.)); " +
                    "#19=CARTESIAN_POINT('',(310.,-145.,72.5)); " +
                    "#20=CLOSED_SHELL('',()); #21=MANIFOLD_SOLID_BREP('CtoTube',#20); " +
                    "#22=ADVANCED_BREP_SHAPE_REPRESENTATION('ChildRep',(#15,#21),#11); " +
                    "#23=REPRESENTATION_MAP(#15,#22); " +
                    "#24=CARTESIAN_TRANSFORMATION_OPERATOR_3D('cto_rot90','90deg Z rot',#16,#17,#19,1.0,#13); " +
                    "#25=CARTESIAN_TRANSFORMATION_OPERATOR_3D('cto_mirror','Z mirror',$,$,#19,1.0,#18); " +
                    "#26=MAPPED_ITEM('Inst_Rot90',#23,#24); " +
                    "#27=MAPPED_ITEM('Inst_MirrorZ',#23,#25); " +
                    "#28=SHAPE_REPRESENTATION('RootRep',(#15,#26,#27),#11); " +
                    "ENDSEC; END-ISO-10303-21;";
                var ctoProf = StepDocument.Parse(ctoMappedStep, StepDocument.AssemblyMaxRecords).InspectAssemblyProfile();
                Check.Equal(2, ctoProf.SolidNodes.Count, "CTO_3D MAPPED_ITEM resolved 2 occurrences");
                var ctoRot = ctoProf.SolidNodes.Single(n => n.InstanceTag == "Inst_Rot90");
                Check.Near(310.0, ctoRot.WorldTransform.TxMm, 1e-6, "CTO_3D 7-arg parsed TxMm = 310.0 (not shifted by name/desc strings)");
                Check.Near(-145.0, ctoRot.WorldTransform.TyMm, 1e-6, "CTO_3D 7-arg parsed TyMm = -145.0");
                Check.Near(72.5, ctoRot.WorldTransform.TzMm, 1e-6, "CTO_3D 7-arg parsed TzMm = 72.5");
                Check.Near(1.0, ctoRot.WorldTransform.Determinant, 1e-6, "CTO_3D right-handed det == +1");
                var ctoMir = ctoProf.SolidNodes.Single(n => n.InstanceTag == "Inst_MirrorZ");
                Check.Near(310.0, ctoMir.WorldTransform.TxMm, 1e-6, "CTO_3D omitted-axes ($) parsed TxMm = 310.0");
                Check.Near(-1.0, ctoMir.WorldTransform.Determinant, 1e-6, "CTO_3D opposing axis3 preserved mirror det == -1");

                string ctoMixedUnitStep =
                    "ISO-10303-21; HEADER; FILE_DESCRIPTION(('cto_inch_mm'),'2;1'); FILE_NAME('cto_mix.step','','','','','',''); " +
                    "FILE_SCHEMA(('AUTOMOTIVE_DESIGN')); ENDSEC; DATA; " +
                    "#1=PRODUCT('RootP','RootP','',()); #2=PRODUCT_DEFINITION_FORMATION('1','',#1); #3=PRODUCT_DEFINITION('d','',#2,#4); " +
                    "#4=PRODUCT_DEFINITION_CONTEXT('p',#5,'d'); #5=APPLICATION_CONTEXT('a'); " +
                    "#10=( LENGTH_UNIT() NAMED_UNIT(*) SI_UNIT(.MILLI.,.METRE.) ); " +
                    "#11=( GLOBAL_UNIT_ASSIGNED_CONTEXT((#10)) REPRESENTATION_CONTEXT('ctx_mm','3D') ); " +
                    "#30=LENGTH_MEASURE_WITH_UNIT(LENGTH_MEASURE(25.4),#10); " +
                    "#31=( CONVERSION_BASED_UNIT('INCH',#30) LENGTH_UNIT() NAMED_UNIT(#32) ); " +
                    "#32=DIMENSIONAL_EXPONENTS(1.,0.,0.,0.,0.,0.,0.); " +
                    "#33=( GLOBAL_UNIT_ASSIGNED_CONTEXT((#31)) REPRESENTATION_CONTEXT('ctx_in','3D') ); " +
                    "#12=CARTESIAN_POINT('',(0.,0.,0.)); #13=DIRECTION('',(0.,0.,1.)); #14=DIRECTION('',(1.,0.,0.)); " +
                    "#15=AXIS2_PLACEMENT_3D('',#12,#13,#14); " +
                    "#19=CARTESIAN_POINT('',(310.,-145.,72.5)); " +
                    "#20=CLOSED_SHELL('',()); #21=MANIFOLD_SOLID_BREP('CtoInchTube',#20); " +
                    "#22=ADVANCED_BREP_SHAPE_REPRESENTATION('ChildInchRep',(#15,#21),#33); " +
                    "#23=REPRESENTATION_MAP(#15,#22); " +
                    "#24=CARTESIAN_TRANSFORMATION_OPERATOR_3D('cto_inch_to_mm','25.4 unit ratio',#14,$,#19,25.4,#13); " +
                    "#26=MAPPED_ITEM('Inst_InchToMm',#23,#24); " +
                    "#28=SHAPE_REPRESENTATION('RootMmRep',(#15,#26),#11); " +
                    "ENDSEC; END-ISO-10303-21;";
                var ctoMixProf = StepDocument.Parse(ctoMixedUnitStep, StepDocument.AssemblyMaxRecords).InspectAssemblyProfile();
                var ctoInchNode = ctoMixProf.SolidNodes.Single();
                Check.Near(1.0, ctoInchNode.WorldTransform.Determinant, 1e-6, "Mixed-unit INCH->MM CTO_3D normalized mm-to-mm det == +1 (not 25.4^3)");
                var mappedInchPt = ctoInchNode.WorldTransform.TransformPoint(50.8, 0.0, 0.0);
                Check.Near(360.8, mappedInchPt.X, 1e-6, "Mixed-unit INCH->MM CTO_3D places 2-inch (50.8 mm) child point at 360.8 mm");

                string cyclicMappedStep =
                    "ISO-10303-21; HEADER; FILE_DESCRIPTION(('c'),'2;1'); FILE_NAME('c.step','','','','','',''); " +
                    "FILE_SCHEMA(('AUTOMOTIVE_DESIGN')); ENDSEC; DATA; " +
                    "#1=PRODUCT('P','P','',()); #2=PRODUCT_DEFINITION_FORMATION('1','',#1); #3=PRODUCT_DEFINITION('d','',#2,#4); " +
                    "#4=PRODUCT_DEFINITION_CONTEXT('p',#5,'d'); #5=APPLICATION_CONTEXT('a'); " +
                    "#10=( LENGTH_UNIT() NAMED_UNIT(*) SI_UNIT(.MILLI.,.METRE.) ); " +
                    "#11=( GLOBAL_UNIT_ASSIGNED_CONTEXT((#10)) REPRESENTATION_CONTEXT('ctx','3D') ); " +
                    "#12=CARTESIAN_POINT('',(0.,0.,0.)); #13=DIRECTION('',(0.,0.,1.)); #14=DIRECTION('',(1.,0.,0.)); " +
                    "#15=AXIS2_PLACEMENT_3D('',#12,#13,#14); " +
                    "#20=CLOSED_SHELL('',()); #21=MANIFOLD_SOLID_BREP('S1',#20); " +
                    "#22=ADVANCED_BREP_SHAPE_REPRESENTATION('R1',(#15,#21,#24),#11); " +
                    "#23=REPRESENTATION_MAP(#15,#22); #24=MAPPED_ITEM('self',#23,#15); " +
                    "ENDSEC; END-ISO-10303-21;";
                Program.ExpectCode("InvalidStep", () => StepDocument.Parse(cyclicMappedStep, StepDocument.AssemblyMaxRecords).InspectAssemblyProfile());

                // 1D: Real OCCT NAUO + CDSR + RRWT with 8-arg CARTESIAN_TRANSFORMATION_OPERATOR_3D:
                //     - CAx-IF parent-first RRWT (rep_1=Parent, rep_2=Child -> !rep1IsChild MUST invert CTO_3D!)
                //     - Child-first RRWT (rep_1=Child, rep_2=Parent -> rep1IsChild forward CTO_3D)
                //     - 2-level nested CTO_3D mirror composition (det = (-1) * (-1) == +1!)
                int rootPdSeed = seedDoc.Records.Single(kv => kv.Value.Components.ContainsKey("PRODUCT_DEFINITION")).Key;
                int rootPdcSeed = seedDoc.Records[rootPdSeed].Components["PRODUCT_DEFINITION"][3].Reference;
                string nauoCtoReplacement =
                    "#920001=CARTESIAN_POINT('',(0.,0.,0.));\n" +
                    "#920002=DIRECTION('',(0.,0.,1.));\n" +
                    "#920003=DIRECTION('',(1.,0.,0.));\n" +
                    "#920004=AXIS2_PLACEMENT_3D('',#920001,#920002,#920003);\n" +
                    "#920005=DIRECTION('',(0.,1.,0.));\n" +
                    "#920006=DIRECTION('',(-1.,0.,0.));\n" +
                    "#920007=DIRECTION('',(0.,0.,-1.));\n" +
                    "#920008=CARTESIAN_POINT('',(310.,-145.,72.5));\n" +
                    "#920009=CARTESIAN_POINT('',(0.,-260.,40.));\n" +
                    $"#920010=ADVANCED_BREP_SHAPE_REPRESENTATION('CtoLeafRep',(#920004,#{tubeSolidId}),#{ctxId});\n" +
                    "#920012=CARTESIAN_TRANSFORMATION_OPERATOR_3D('rot90','rot90','',#920005,#920006,#920008,1.0,#920002);\n" +
                    "#920013=CARTESIAN_TRANSFORMATION_OPERATOR_3D('mirZ','mirZ','',#920003,#920005,#920009,1.0,#920007);\n" +
                    "#920020=PRODUCT('LeafTubeP','LeafTubeP','',());\n" +
                    "#920021=PRODUCT_DEFINITION_FORMATION('1','',#920020);\n" +
                    $"#920022=PRODUCT_DEFINITION('design','',#920021,#{rootPdcSeed});\n" +
                    "#920023=PRODUCT_DEFINITION_SHAPE('','',#920022);\n" +
                    "#920024=SHAPE_DEFINITION_REPRESENTATION(#920023,#920010);\n" +
                    "#920025=PRODUCT('MidSubP','MidSubP','',());\n" +
                    "#920026=PRODUCT_DEFINITION_FORMATION('1','',#920025);\n" +
                    $"#920027=PRODUCT_DEFINITION('design','',#920026,#{rootPdcSeed});\n" +
                    "#920028=PRODUCT_DEFINITION_SHAPE('','',#920027);\n" +
                    $"#920029=SHAPE_REPRESENTATION('MidSubRep',(#920004),#{ctxId});\n" +
                    "#920030=SHAPE_DEFINITION_REPRESENTATION(#920028,#920029);\n" +
                    $"#920031=NEXT_ASSEMBLY_USAGE_OCCURRENCE('Occ_ParentFirst','Occ_ParentFirst','',#{rootPdSeed},#920022,$);\n" +
                    $"#920032=NEXT_ASSEMBLY_USAGE_OCCURRENCE('Occ_ChildFirst','Occ_ChildFirst','',#{rootPdSeed},#920022,$);\n" +
                    $"#920033=NEXT_ASSEMBLY_USAGE_OCCURRENCE('Occ_MidMir1','Occ_MidMir1','',#{rootPdSeed},#920027,$);\n" +
                    "#920034=NEXT_ASSEMBLY_USAGE_OCCURRENCE('Occ_LeafMir2','Occ_LeafMir2','',#920027,#920022,$);\n" +
                    "#920041=PRODUCT_DEFINITION_SHAPE('','',#920031);\n" +
                    "#920042=PRODUCT_DEFINITION_SHAPE('','',#920032);\n" +
                    "#920043=PRODUCT_DEFINITION_SHAPE('','',#920033);\n" +
                    "#920044=PRODUCT_DEFINITION_SHAPE('','',#920034);\n" +
                    $"#920051=( REPRESENTATION_RELATIONSHIP('','',#{origAbsrId},#920010) REPRESENTATION_RELATIONSHIP_WITH_TRANSFORMATION(#920012) SHAPE_REPRESENTATION_RELATIONSHIP() );\n" +
                    "#920052=CONTEXT_DEPENDENT_SHAPE_REPRESENTATION(#920051,#920041);\n" +
                    $"#920053=( REPRESENTATION_RELATIONSHIP('','',#920010,#{origAbsrId}) REPRESENTATION_RELATIONSHIP_WITH_TRANSFORMATION(#920012) SHAPE_REPRESENTATION_RELATIONSHIP() );\n" +
                    "#920054=CONTEXT_DEPENDENT_SHAPE_REPRESENTATION(#920053,#920042);\n" +
                    $"#920055=( REPRESENTATION_RELATIONSHIP('','',#{origAbsrId},#920029) REPRESENTATION_RELATIONSHIP_WITH_TRANSFORMATION(#920013) SHAPE_REPRESENTATION_RELATIONSHIP() );\n" +
                    "#920056=CONTEXT_DEPENDENT_SHAPE_REPRESENTATION(#920055,#920043);\n" +
                    "#920057=( REPRESENTATION_RELATIONSHIP('','',#920029,#920010) REPRESENTATION_RELATIONSHIP_WITH_TRANSFORMATION(#920013) SHAPE_REPRESENTATION_RELATIONSHIP() );\n" +
                    "#920058=CONTEXT_DEPENDENT_SHAPE_REPRESENTATION(#920057,#920044);\n" +
                    $"#{origAbsrId}=SHAPE_REPRESENTATION('RootCtoAssy',(#920004),#{ctxId});";

                string nauoCtoPath = Path.Combine(Program.Artifacts, "nauo_cto_parent_child_and_double_mirror.step");
                File.WriteAllText(
                    nauoCtoPath,
                    absrLineRegex.Replace(rawText.Replace("CONFIG_CONTROL_DESIGN", "AUTOMOTIVE_DESIGN"), nauoCtoReplacement, 1),
                    new UTF8Encoding(false));
                string nauoCtoSha = ComputeFileSha256(nauoCtoPath);

                using (var ctoAsmCache = new AssemblySessionCache())
                using (var ctoCadCache = new CadInputSessionCache())
                {
                    var ncEntry = ctoAsmCache.GetOrInspect(nauoCtoPath, nauoCtoSha, null, CancellationToken.None);
                    Check.Equal(3, ncEntry.Manifest.TotalSolidCount, "OCCT + Part21 resolved all 3 NAUO CTO_3D occurrences");
                    var ndParentFirst = ncEntry.Profile.SolidNodes.Single(n => n.InstanceTag == "Occ_ParentFirst");
                    var ndChildFirst = ncEntry.Profile.SolidNodes.Single(n => n.InstanceTag == "Occ_ChildFirst");
                    var ndDoubleMir = ncEntry.Profile.SolidNodes.Single(n => n.InstanceTag == "Occ_LeafMir2");

                    Check.Near(145.0, ndParentFirst.WorldTransform.TxMm, 1e-6, "Parent-first RRWT CTO_3D inverted TxMm == 145.0 mm");
                    Check.Near(310.0, ndParentFirst.WorldTransform.TyMm, 1e-6, "Parent-first RRWT CTO_3D inverted TyMm == 310.0 mm");
                    Check.Near(-72.5, ndParentFirst.WorldTransform.TzMm, 1e-6, "Parent-first RRWT CTO_3D inverted TzMm == -72.5 mm");
                    Check.Near(310.0, ndChildFirst.WorldTransform.TxMm, 1e-6, "Child-first RRWT CTO_3D forward TxMm == 310.0 mm");
                    Check.Near(-145.0, ndChildFirst.WorldTransform.TyMm, 1e-6, "Child-first RRWT CTO_3D forward TyMm == -145.0 mm");
                    Check.Near(1.0, ndDoubleMir.WorldTransform.Determinant, 1e-6, "2-level nested CTO_3D mirror det = (-1)*(-1) == +1");

                    Check.Equal("Occ_ParentFirst", ncEntry.Manifest.Items[0].InstanceTag, "MatchNodesToSolids matched Occ_ParentFirst without swap");
                    Check.Equal("Occ_ChildFirst", ncEntry.Manifest.Items[1].InstanceTag, "MatchNodesToSolids matched Occ_ChildFirst without swap");
                    Check.Equal("Occ_LeafMir2", ncEntry.Manifest.Items[2].InstanceTag, "MatchNodesToSolids matched 2-level Occ_LeafMir2 without swap");
                }

                // 1E: Partial transfer resilience (nodes.Count != rawSolids.Count):
                //     Node[0] uses non-OCCT 7-arg CTO_3D at (-310, 200, -50) so OCCT drops it, while Node[1] at (0,0,0) and Node[2] at (310,-145,72.5) succeed.
                // 1E: Partial OCCT transfer (nodes.Count = 4 != rawSolids.Count = 3) where Node[0] is an invalid 6-face shell dropped by OCCT!
                //     All 4 nodes have ExpectedFaceCount == 6, so naive index or face-count-only matching would shift every tag off-by-one.
                //     MatchNodesToSolids MUST match Solid[0]->TRUE_ORIG_TAG and Solid[1]->TRUE_ROT90_TAG by spatial centroid!
                string partialMappedReplacement =
                    "#930001=CARTESIAN_POINT('',(0.,0.,0.));\n" +
                    "#930002=DIRECTION('',(0.,0.,1.));\n" +
                    "#930003=DIRECTION('',(1.,0.,0.));\n" +
                    "#930004=AXIS2_PLACEMENT_3D('',#930001,#930002,#930003);\n" +
                    "#930005=DIRECTION('',(0.,1.,0.));\n" +
                    "#930006=DIRECTION('',(-1.,0.,0.));\n" +
                    "#930008=CARTESIAN_POINT('',(310.,-145.,72.5));\n" +
                    "#930009=CARTESIAN_POINT('',(-310.,200.,-50.));\n" +
                    $"#930010=ADVANCED_BREP_SHAPE_REPRESENTATION('PartialProto',(#930004,#{tubeSolidId}),#{ctxId});\n" +
                    "#930011=REPRESENTATION_MAP(#930004,#930010);\n" +
                    "#930012=CARTESIAN_TRANSFORMATION_OPERATOR_3D('rot90','rot90','',#930005,#930006,#930008,1.0,#930002);\n" +
                    "#930015=MAPPED_ITEM('TRUE_ORIG_TAG',#930011,#930004);\n" +
                    "#930016=MAPPED_ITEM('TRUE_ROT90_TAG',#930011,#930012);\n" +
                    "#930022=VERTEX_POINT('',#930009);\n" +
                    "#930023=EDGE_CURVE('',#930022,#930022,$,.T.);\n" +
                    "#930024=ORIENTED_EDGE('',*,*,#930023,.T.);\n" +
                    "#930025=EDGE_LOOP('',(#930024));\n" +
                    "#930026=FACE_OUTER_BOUND('',#930025,.T.);\n" +
                    "#930027=ADVANCED_FACE('',(#930026),$,.T.);\n" +
                    "#930020=CLOSED_SHELL('',(#930027,#930027,#930027,#930027,#930027,#930027));\n" +
                    "#930021=MANIFOLD_SOLID_BREP('SKIPPED_FIRST_NODE',#930020);\n" +
                    $"#{origAbsrId}=SHAPE_REPRESENTATION('RootPartialMapped',(#930004,#930021,#930015,#930016,#{plateSolidId}),#{ctxId});";

                string partialPath = Path.Combine(Program.Artifacts, "partial_mapped_transfer.step");
                File.WriteAllText(
                    partialPath,
                    absrLineRegex.Replace(rawText.Replace("CONFIG_CONTROL_DESIGN", "AUTOMOTIVE_DESIGN"), partialMappedReplacement, 1),
                    new UTF8Encoding(false));
                string partialSha = ComputeFileSha256(partialPath);

                using (var partAsmCache = new AssemblySessionCache())
                {
                    var pEntry = partAsmCache.GetOrInspect(partialPath, partialSha, null, CancellationToken.None);
                    Check.Equal(4, pEntry.Profile.SolidNodes.Count, "Part 21 parsed 4 nodes (3 MAPPED_ITEM + 1 plate)");
                    Check.Equal(3, pEntry.Manifest.TotalSolidCount, "OCCT transferred 3 valid solids after dropping invalid Node[0]");
                    Check.Equal("TRUE_ORIG_TAG", pEntry.Manifest.Items[0].InstanceTag, "Spatial centroid matching assigned TRUE_ORIG_TAG to Solid[0] despite skipped same-face-count Node[0]");
                    Check.Equal("TRUE_ROT90_TAG", pEntry.Manifest.Items[1].InstanceTag, "Spatial centroid matching assigned TRUE_ROT90_TAG to Solid[1] despite skipped same-face-count Node[0]");
                }

                // ===============================================================
                // 2. Force Inspect as Tube MUST reject non-tube mechanical traps (flat laser bracket, sprocket, tyre, blind bore)
                // ===============================================================
                string mixTypePath = Path.Combine(Program.Root, "docs", "step_files", "mix_type.STEP");
                string mixTypeSha = ComputeFileSha256(mixTypePath);
                using (var mixAsmCache = new AssemblySessionCache())
                using (var mixCadCache = new CadInputSessionCache())
                {
                    var mixEntry = mixAsmCache.GetOrInspect(mixTypePath, mixTypeSha, null, CancellationToken.None);
                    var mixItems = mixEntry.Manifest.Items;

                    int flatBracketIdx = mixItems.First(x => x.CleanPartName.StartsWith("bat cang sau", StringComparison.OrdinalIgnoreCase)).SolidIndex;
                    int sprocketIdx = mixItems.First(x => x.CleanPartName.StartsWith("differ", StringComparison.OrdinalIgnoreCase) && x.FaceCount > 80).SolidIndex;
                    int tyreIdx = mixItems.First(x => x.CleanPartName.StartsWith("tyre", StringComparison.OrdinalIgnoreCase)).SolidIndex;
                    int blindBoreIdx = mixItems.First(x => x.Category == TubeCategories.PartialBoreTubeWarning).SolidIndex;

                    foreach (int trapIdx in new[] { flatBracketIdx, sprocketIdx, tyreIdx, blindBoreIdx })
                    {
                        Program.ExpectCode("NonTubeSelected", () =>
                            StepRoundTripVerifier.PreviewDatum(
                                mixTypePath, mixTypeSha, Guid.NewGuid().ToString("N"), "A", 0.0, null,
                                CancellationToken.None, mixCadCache, mixAsmCache, trapIdx, forceTubeOverride: true));
                    }
                    Check.Equal(25, mixEntry.Manifest.HollowTubeCount, "Rejected Force Inspect traps did not pollute mix_type HollowTubeCount");
                    Check.Equal(10, mixEntry.Manifest.BomGroupCount, "Rejected Force Inspect traps did not pollute mix_type BomGroupCount");
                }

                // ===============================================================
                // 3. Promoting 2 SE(3)-congruent thick-walled hollow tubes (t/OD = 0.30) merges them into 1 BOM group (Qty = 2)!
                // ===============================================================
                string twinThickPath = Path.Combine(Program.Artifacts, "twin_thick_hollow_tubes.step");
                using (var o1 = new BRepPrimAPI_MakeCylinder(new Ax2(new Pnt(0, 0, 0), new Dir(0, 0, 1)), 15.0, 96.0))
                using (var i1 = new BRepPrimAPI_MakeCylinder(new Ax2(new Pnt(0, 0, 0), new Dir(0, 0, 1)), 6.0, 96.0))
                using (var cut1 = new BRepAlgoAPI_Cut(o1.Shape(), i1.Shape()))
                using (var bush1 = cut1.Shape())
                using (var comp = new TopoDS_Compound())
                using (var b = new BRep_Builder())
                {
                    var trsf2 = new Trsf();
                    trsf2.SetRotation(new Ax1(new Pnt(0, 0, 0), new Dir(1, 0, 0)), Math.PI / 3.0);
                    trsf2.SetTranslationPart(new Vec(180, -75, 40));
                    using var xform2 = new BRepBuilderAPI_Transform(bush1, trsf2, true);
                    using var bush2 = xform2.Shape();

                    b.MakeCompound(comp);
                    b.Add(comp, bush1);
                    b.Add(comp, bush2);

                    NativeProfile.Configure();
                    using var writer = new StepWriter();
                    Check.True(writer.AddSolid(comp) && writer.WriteToFile(twinThickPath), "Wrote twin thick-walled hollow tubes STEP");
                }

                string twinSha = ComputeFileSha256(twinThickPath);
                using (var asmCache = new AssemblySessionCache())
                using (var cadCache = new CadInputSessionCache())
                {
                    var tEntry = asmCache.GetOrInspect(twinThickPath, twinSha, null, CancellationToken.None);
                    Check.Equal(0, tEntry.Manifest.HollowTubeCount, "Twin t/OD=0.30 tubes start as NonTube");
                    Check.Equal(0, tEntry.Manifest.BomGroupCount, "Twin t/OD=0.30 tubes start with 0 BOM groups");

                    // Build initial AssemblyContext mesh while both are NonTube -> SelectableTubeTriangleCount == 0
                    PreviewMesher.BuildAssemblyContextPreview(tEntry, Guid.NewGuid().ToString("N"), twinSha, CancellationToken.None);
                    Check.Equal(0, tEntry.BaseContextMesh.SelectableTubeTriangleCount, "Before promotion, SelectableTubeTriangleCount == 0");

                    // Promote first thick tube [0] -> BOM-01 Qty=1 and BaseContextMesh invalidated!
                    StepRoundTripVerifier.PreviewDatum(twinThickPath, twinSha, Guid.NewGuid().ToString("N"), "A", 0.0, null, CancellationToken.None, cadCache, asmCache, 0, forceTubeOverride: true);
                    Check.True(tEntry.BaseContextMesh == null, "PromoteForcedSolidAndRebuildBom invalidated stale BaseContextMesh");
                    Check.Equal(1, tEntry.Manifest.HollowTubeCount, "After promoting [0], HollowTubeCount == 1");
                    Check.Equal(1, tEntry.Manifest.BomGroupCount, "After promoting [0], BomGroupCount == 1");
                    Check.Equal(1, tEntry.Manifest.Items[0].BomQuantity, "Promoted [0] has BomQuantity == 1");

                    // Promote second SE(3)-congruent thick tube [1] -> MUST merge into BOM-01 with Qty == 2!
                    StepRoundTripVerifier.PreviewDatum(twinThickPath, twinSha, Guid.NewGuid().ToString("N"), "A", 0.0, null, CancellationToken.None, cadCache, asmCache, 1, forceTubeOverride: true);
                    Check.Equal(2, tEntry.Manifest.HollowTubeCount, "After promoting [1], HollowTubeCount == 2");
                    Check.Equal(1, tEntry.Manifest.BomGroupCount, "Both SE(3)-congruent promoted thick tubes merged into 1 BOM group!");
                    Check.Equal(tEntry.Manifest.Items[0].BomGroupId, tEntry.Manifest.Items[1].BomGroupId, "[0] and [1] share BOM-01");
                    Check.Equal(2, tEntry.Manifest.Items[0].BomQuantity, "Merged BOM-01 has Qty == 2");
                    Check.Equal(2, tEntry.Manifest.BomGroups[0].Quantity, "Manifest BomGroups[0].Quantity == 2");

                    PreviewMesher.BuildAssemblyContextPreview(tEntry, Guid.NewGuid().ToString("N"), twinSha, CancellationToken.None);
                    Check.True(tEntry.BaseContextMesh.SelectableTubeTriangleCount > 0 && tEntry.BaseContextMesh.GhostNonTubeTriangleCount == 0,
                        "Rebuilt BaseContextMesh upgraded both promoted thick tubes to 0.1 mm selectable tube triangles");
                }
            });
        }

        private static void SolidCoreOuterSkinYbcAndMaterialNormalTriage()
        {
            ScopeChecks.Run(() =>
            {
                string tubeOnlyPath = Path.Combine(Program.Root, "docs", "step_files", "tube_only.STEP");
                string tubeOnlySha = ComputeFileSha256(tubeOnlyPath);
                string mixTypePath = Path.Combine(Program.Root, "docs", "step_files", "mix_type.STEP");
                string mixTypeSha = ComputeFileSha256(mixTypePath);

                using (var asmCache = new AssemblySessionCache(maxEntries: 2))
                using (var cadCache = new CadInputSessionCache(maxEntries: 32))
                {
                    var tubeEntry = asmCache.GetOrInspect(tubeOnlyPath, tubeOnlySha, null, CancellationToken.None);
                    var items = tubeEntry.Manifest.Items;

                    // All 6 warning bars in tube_only.STEP ([0, 1, 2, 3, 15, 16]) must resolve outer-skin carriers (IsSolidCoreOrigin == true)
                    int[] solidCoreIndices = { 0, 1, 2, 3, 15, 16 };
                    foreach (int idx in solidCoreIndices)
                    {
                        Check.True(items[idx].IsSolidCoreOrigin, $"tube_only[{idx}] ({items[idx].CleanPartName}) flagged IsSolidCoreOrigin == true");
                        Check.True(items[idx].DevelopedLengthMm.HasValue && items[idx].DevelopedLengthMm.Value > 100.0,
                            $"tube_only[{idx}] ({items[idx].CleanPartName}) has exact outer-skin DevelopedLengthMm");

                        // Immediate PreviewDatum without wall thickness t MUST succeed and return full YBC rows + SourcePreview!
                        var prev = StepRoundTripVerifier.PreviewDatum(
                            tubeOnlyPath, tubeOnlySha, Guid.NewGuid().ToString("N"),
                            "A", 0.0, null, CancellationToken.None, cadCache, asmCache, idx, forceTubeOverride: false);
                        Check.True(prev.YbcRows != null && prev.YbcRows.Length > 0, $"tube_only[{idx}] PreviewDatum returned YBC rows");
                        Check.Near(0.0, prev.Datum.InnerDiameterMm, 1e-9, $"tube_only[{idx}] PreviewDatum reports InnerDiameterMm == 0 before wall assignment");
                        Check.True(prev.SourcePreview != null && prev.SourcePreview.Markers != null && prev.SourcePreview.Markers.Length == 2,
                            $"tube_only[{idx}] SourcePreview includes Markers A & B");
                    }

                    Check.Equal(0, items[0].BendCount, "26.7 1660 outer-skin BendCount == 0");
                    Check.Equal(0, items[2].BendCount, "42.2 960 outer-skin BendCount == 0");
                    Check.Equal(8, items[15].BendCount, "cang truoc closed-hoop outer-skin BendCount == 8");
                    Check.Equal(4, items[16].BendCount, "can_sau closed-hoop outer-skin BendCount == 4");

                    // mix_type.STEP: verify cang truoc [34] closed hoop with 2 welded mounting tabs on straight segment resolves outer-skin YBC!
                    var mixEntry = asmCache.GetOrInspect(mixTypePath, mixTypeSha, null, CancellationToken.None);
                    Check.Equal(116, mixEntry.Manifest.NonTubeCount, "mix_type NonTubeCount stays 116");
                    Check.True(mixEntry.Manifest.Items[34].IsSolidCoreOrigin, "mix_type[34] cang truoc with tabs is IsSolidCoreOrigin");
                    Check.Equal(8, mixEntry.Manifest.Items[34].BendCount, "mix_type[34] cang truoc closed-hoop BendCount == 8");
                    var prevMixBumper = StepRoundTripVerifier.PreviewDatum(
                        mixTypePath, mixTypeSha, Guid.NewGuid().ToString("N"),
                        "A", 0.0, null, CancellationToken.None, cadCache, asmCache, 34, forceTubeOverride: false);
                    Check.Equal(9, prevMixBumper.YbcRows.Length, "mix_type[34] cang truoc YBC has 8 bends + 1 terminal straight = 9 rows");
                }
            });
        }

        private static void SolidCoreAssumedWallAndSolidRodUnbend()
        {
            ScopeChecks.Run(() =>
            {
                string tubeOnlyPath = Path.Combine(Program.Root, "docs", "step_files", "tube_only.STEP");
                string tubeOnlySha = ComputeFileSha256(tubeOnlyPath);
                string mixTypePath = Path.Combine(Program.Root, "docs", "step_files", "mix_type.STEP");
                string mixTypeSha = ComputeFileSha256(mixTypePath);
                string outDir = Path.Combine(Program.Artifacts, "p222-solidcore-out");

                using (var asmCache = new AssemblySessionCache(maxEntries: 2))
                using (var cadCache = new CadInputSessionCache(maxEntries: 32))
                {
                    // 1. Unassigned solid-core unbend MUST still reject with SolidCoreTubeUnsupported
                    Program.ExpectCode("SolidCoreTubeUnsupported", () =>
                        StepRoundTripVerifier.Execute(
                            tubeOnlyPath, tubeOnlySha, outDir, Guid.NewGuid().ToString("N"),
                            "A", 0.0, false, null, CancellationToken.None, cadCache, true, asmCache, 0, false, "unassigned", assumedWallThicknessMm: null));

                    // 2. Out-of-range wall thickness (t/OD > 0.45) MUST reject with InvalidAssumedWallThickness
                    Program.ExpectCode("InvalidAssumedWallThickness", () =>
                        StepRoundTripVerifier.Execute(
                            tubeOnlyPath, tubeOnlySha, outDir, Guid.NewGuid().ToString("N"),
                            "A", 0.0, false, null, CancellationToken.None, cadCache, true, asmCache, 0, false, "bad_t", assumedWallThicknessMm: 13.0));

                    // 3. Straight fishmouth solid bar [0] (26.7 1660) with t = 2.0 mm -> hollow +Z AP203 STEP (ID = 22.7 mm)
                    var ex0 = StepRoundTripVerifier.Execute(
                        tubeOnlyPath, tubeOnlySha, outDir, Guid.NewGuid().ToString("N"),
                        "A", 0.0, false, null, CancellationToken.None, cadCache, false, asmCache, 0, false, "bar_26_7_t2", assumedWallThicknessMm: 2.0);
                    Check.True(ex0.StepExportCompleted && File.Exists(ex0.OutputStepPath), "26.7 1660 unbent & exported with t=2.0 mm");
                    Check.Near(22.7, ex0.Datum.InnerDiameterMm, 1e-6, "26.7 1660 Datum InnerDiameterMm == 22.7 mm");
                    Check.Equal("AssumedWallSolidCore_Unverified", ex0.CertificationStatus, "26.7 1660 honest AssumedWallSolidCore_Unverified status");
                    Check.True(ex0.StraightPreview != null && ex0.StraightPreview.TriangleIndices.Length > 0, "26.7 1660 StraightPreview populated");

                    // 4. Notched bar [2] (42.2 960, 4 notches at R=19.1 mm) at exact tangency t = 2.0 mm, thicker t = 3.0 mm, and Solid Rod t = 0.0 mm!
                    var ex2Tang = StepRoundTripVerifier.Execute(
                        tubeOnlyPath, tubeOnlySha, outDir, Guid.NewGuid().ToString("N"),
                        "A", 0.0, false, null, CancellationToken.None, cadCache, true, asmCache, 2, false, "bar_42_2_t2_tangent", assumedWallThicknessMm: 2.0);
                    Check.True(ex2Tang.StepExportCompleted && ex2Tang.ReimportedFacts.ExactValid && ex2Tang.ReimportedFacts.SolidCount == 1,
                        "42.2 960 at exact notch tangency t=2.0 mm exported & re-imported as 1 exact-valid hollow solid");

                    var ex2Thick = StepRoundTripVerifier.Execute(
                        tubeOnlyPath, tubeOnlySha, outDir, Guid.NewGuid().ToString("N"),
                        "A", 0.0, false, null, CancellationToken.None, cadCache, true, asmCache, 2, false, "bar_42_2_t3", assumedWallThicknessMm: 3.0);
                    Check.True(ex2Thick.StepExportCompleted && ex2Thick.ReimportedFacts.ExactValid, "42.2 960 at t=3.0 mm (blind outer notches) exact-valid");

                    var ex2SolidRod = StepRoundTripVerifier.Execute(
                        tubeOnlyPath, tubeOnlySha, outDir, Guid.NewGuid().ToString("N"),
                        "A", 0.0, false, null, CancellationToken.None, cadCache, true, asmCache, 2, false, "bar_42_2_solidrod", assumedWallThicknessMm: 0.0);
                    Check.Equal("SolidRodUnbend_Unverified", ex2SolidRod.CertificationStatus, "t=0.0 mm produces SolidRodUnbend_Unverified");
                    Check.Near(0.0, ex2SolidRod.Datum.InnerDiameterMm, 1e-9, "t=0.0 mm keeps InnerDiameterMm == 0");

                    // 5. Closed-hoop 8-bend cang truoc [15] and 4-bend can_sau [16] with t = 2.0 mm
                    var ex15 = StepRoundTripVerifier.Execute(
                        tubeOnlyPath, tubeOnlySha, outDir, Guid.NewGuid().ToString("N"),
                        "A", 0.0, false, null, CancellationToken.None, cadCache, true, asmCache, 15, false, "cang_truoc_t2", assumedWallThicknessMm: 2.0);
                    Check.True(ex15.StepExportCompleted && ex15.ReimportedFacts.ExactValid && ex15.YbcRows.Length == 9,
                        "cang truoc (8 bends closed hoop) unbent & hollowed to exact-valid +Z AP203 STEP");

                    var ex16 = StepRoundTripVerifier.Execute(
                        tubeOnlyPath, tubeOnlySha, outDir, Guid.NewGuid().ToString("N"),
                        "A", 0.0, false, null, CancellationToken.None, cadCache, true, asmCache, 16, false, "can_sau_t2", assumedWallThicknessMm: 2.0);
                    Check.True(ex16.StepExportCompleted && ex16.ReimportedFacts.ExactValid && ex16.YbcRows.Length == 5,
                        "can_sau (4 bends closed hoop) unbent & hollowed to exact-valid +Z AP203 STEP");

                    // 6. mix_type[34] cang truoc with 2 welded mounting tabs on straight segment + t = 2.0 mm!
                    var exMix34 = StepRoundTripVerifier.Execute(
                        mixTypePath, mixTypeSha, outDir, Guid.NewGuid().ToString("N"),
                        "A", 0.0, false, null, CancellationToken.None, cadCache, true, asmCache, 34, false, "mix_cang_truoc_tabs_t2", assumedWallThicknessMm: 2.0);
                    Check.True(exMix34.StepExportCompleted && exMix34.ReimportedFacts.ExactValid && exMix34.ReimportedFacts.FaceCount > 15,
                        "mix_type[34] cang truoc unbent + hollowed while preserving both welded mounting tabs on +Z");
                }
            });
        }

        private static string ComputeFileSha256(string path)
        {
            using (var stream = File.OpenRead(path))
                return Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
        }
    }
}
