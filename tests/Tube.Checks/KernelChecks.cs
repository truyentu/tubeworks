using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using Macad.Occt;
using Tube.Cad;
using Tube.Testing;

namespace Tube.Checks
{
    internal static class KernelChecks
    {
        internal static void Add(IDictionary<string, Action> cases)
        {
            cases.Add("GateA.MissingNativeDllDiagnostic", () => Program.ExpectCode("MissingNativeDependency", () => CadSession.ValidateDependencies(Program.Artifacts)));
            cases.Add("GateA.WrongArchitectureRejected", () =>
            {
                var path = Path.Combine(Program.Artifacts, "x86.dll");
                var bytes = new byte[128]; bytes[0] = 77; bytes[1] = 90; bytes[60] = 64;
                bytes[64] = 80; bytes[65] = 69; bytes[68] = 0x4c; bytes[69] = 1;
                File.WriteAllBytes(path, bytes);
                Program.ExpectCode("WrongArchitecture", () => CadSession.ValidatePeX64(path));
            });
            cases.Add("GateA.BridgeLoadsInWorkerRuntime", () => InSession(() =>
            {
                using (var outer = new BRepPrimAPI_MakeCylinder(17, 200))
                using (var inner = new BRepPrimAPI_MakeCylinder(16, 200))
                using (var os = outer.Shape())
                using (var ins = inner.Shape())
                using (var cut = new BRepAlgoAPI_Cut(os, ins))
                using (var shape = cut.Shape())
                {
                    Check.True(cut.IsDone(), "Primitive boolean");
                    var facts = SolidInspector.Inspect(shape);
                    Check.True(facts.Valid, "Primitive validity");
                    Check.Equal(1, facts.SolidCount, "Primitive solid count");
                    Check.Near(Math.PI * 33 * 200, facts.VolumeMm3, 1e-5, "Primitive analytical volume");
                    Check.Near(200, facts.MaxZ - facts.MinZ, 1e-5, "Primitive length");
                }
            }));
            cases.Add("GateA.OriginalImportsAsOneValidSolid", () => Import("3dtube_ori.STEP", "21f34cd663cef0e549a0cbe5e5fdb57c7c0fb53e2099a14d5eb87b0d09df14d8"));
            cases.Add("GateA.CutImportsAsOneValidSolid", () => Import("3dtube_cut.STEP", "eb2ceb68caf7431c8e9fd22c66e2d80263338dc832749446cf4a5f1a850ad882"));
            cases.Add("GateA.WriterProducesClassicAp203", () => InSession(() =>
            {
                using (var input = StepGateway.Import(Path.Combine(Program.Root, "docs", "3dtube_ori.STEP")))
                {
                    var path = Path.Combine(Program.Artifacts, "original-roundtrip.step");
                    StepGateway.Export(input.Shape, path);
                    using (var output = StepGateway.Import(path))
                    {
                        Check.Equal("CONFIG_CONTROL_DESIGN", output.Profile.Schema, "Actual written schema");
                        Check.Near(1, output.Profile.LengthUnitToMm, 1e-12, "Actual mm units");
                        Check.True(output.Facts.Valid && output.Facts.SolidCount == 1, "Roundtrip valid solid");
                        Check.Near(input.Facts.VolumeMm3, output.Facts.VolumeMm3, 0.005, "Smoke volume drift (not geometric certificate)");
                    }
                    Program.ExpectCode("OutputExists", () => StepGateway.Export(input.Shape, path));
                    Program.ExpectCode("OutputExists", () => StepGateway.Export(input.Shape, input.SourcePath));
                }
            }));
            cases.Add("GateA.InvalidStepHasDiagnostic", () => Program.ExpectCode("InvalidStep", () => StepDocument.Parse("ISO-10303-21; HEADER; FILE_SCHEMA(('CONFIG_CONTROL_DESIGN')); ENDSEC; DATA; #1=")));
            cases.Add("GateA.StrictCutValidityRemainsBlocked", () => InSession(() =>
            {
                using (var input = StepGateway.Import(Path.Combine(Program.Root, "docs", "3dtube_cut.STEP")))
                {
                    Check.True(input.Facts.Valid && !input.Facts.ExactValid, "Reproduce known default/exact validity difference, not a production acceptance");
                    Program.ExpectCode("InvalidSolid", () => StepGateway.Export(input.Shape, Path.Combine(Program.Artifacts, "blocked-cut.step")));
                }
            }));
            cases.Add("GateA.ExplicitCutNormalizationRoundTrip", () => InSession(() =>
            {
                var source = Path.Combine(Program.Root, "docs", "3dtube_cut.STEP");
                var sourceHash = Hash(source);
                using (var raw = StepGateway.Import(source)) Check.True(!raw.Facts.ExactValid, "Raw inspection must retain the importer finding");
                using (var input = StepGateway.ImportForProcessing(source))
                {
                    Check.True(input.Facts.Valid && input.Facts.ExactValid && input.Facts.SolidCount == 1, "Explicit normalization must produce an exact-valid solid");
                    Check.Equal(49, input.Facts.FaceCount, "All source faces retained");
                    Check.True(!input.SourceFacts.ExactValid && input.Normalization != null, "Raw facts and adjustment report retained");
                    Check.True(input.Normalization.PcurveRebuilds > 0 && !input.Normalization.GeometryCertified, "Reconstruction is reported without a geometry certificate");
                    Check.True(input.Facts.MaxToleranceMm <= 0.005, "Initial working guard respected");
                    File.WriteAllText(Path.Combine(Program.Artifacts, "cut-normalization.json"), System.Text.Json.JsonSerializer.Serialize(input.Normalization));
                    var path = Path.Combine(Program.Artifacts, "normalized-bent-cut.step");
                    StepGateway.Export(input.Shape, path);
                    using (var rawOutput = StepGateway.Import(path))
                        File.WriteAllText(Path.Combine(Program.Artifacts, "normalized-cut-raw-reimport.json"), System.Text.Json.JsonSerializer.Serialize(rawOutput.Facts));
                    using (var output = StepGateway.ImportForProcessing(path))
                    {
                        Check.Equal("CONFIG_CONTROL_DESIGN", output.Profile.Schema, "Actual classic AP203");
                        Check.Near(1, output.Profile.LengthUnitToMm, 1e-12, "Actual mm units");
                        Check.True(output.Facts.Valid && output.Facts.ExactValid && output.Facts.SolidCount == 1, "Clean processing re-import valid");
                        Check.True(output.Normalization == null || output.Normalization.PcurveRebuilds == 0, "Export must preserve reconstructed pcurves; only metadata correction allowed on re-import");
                        Check.Near(input.Facts.VolumeMm3, output.Facts.VolumeMm3, 1e-4, "Roundtrip volume smoke metric, not a geometry certificate");
                        File.WriteAllText(Path.Combine(Program.Artifacts, "cut-roundtrip-normalization.json"), System.Text.Json.JsonSerializer.Serialize(output.Normalization));
                    }
                }
                Check.Equal(sourceHash, Hash(source), "Immutable source preserved");
            }));
            cases.Add("GateA.NormalizationPreservesThreeDimensionalCurves", () => InSession(() =>
            {
                using (var raw = StepGateway.Import(Path.Combine(Program.Root, "docs", "3dtube_cut.STEP")))
                using (var normalized = PcurveNormalizer.Normalize(raw.Shape))
                {
                    var before = CurvePoints(raw.Shape); var after = CurvePoints(normalized.Shape);
                    Check.Equal(before.Count, after.Count, "Bounded 3D edge coverage");
                    for (int i = 0; i < before.Count; i++)
                    {
                        Check.Near(before[i].X, after[i].X, 1e-9, "3D curve X");
                        Check.Near(before[i].Y, after[i].Y, 1e-9, "3D curve Y");
                        Check.Near(before[i].Z, after[i].Z, 1e-9, "3D curve Z");
                    }
                    Check.True(!SolidInspector.Inspect(raw.Shape).ExactValid, "Input topology/metadata not mutated");
                }
            }));
            cases.Add("GateA.NormalizationGuardRejectsWithoutMutation", () => InSession(() =>
            {
                using (var raw = StepGateway.Import(Path.Combine(Program.Root, "docs", "3dtube_cut.STEP")))
                {
                    Program.ExpectCode("QualityFailure", () => { using (PcurveNormalizer.Normalize(raw.Shape, 0.0001)) { } });
                    Program.ExpectCode("InvalidNormalizationPolicy", () => { using (PcurveNormalizer.Normalize(raw.Shape, double.NaN)) { } });
                    Program.ExpectCode("InvalidNormalizationPolicy", () => { using (PcurveNormalizer.Normalize(raw.Shape, 0.006)) { } });
                    var after = SolidInspector.Inspect(raw.Shape);
                    Check.True(!after.ExactValid, "Failed normalization cannot change raw validity");
                    Check.Near(raw.Facts.VolumeMm3, after.VolumeMm3, 1e-9, "Failed normalization cannot change volume");
                    Check.Near(raw.Facts.MaxToleranceMm, after.MaxToleranceMm, 1e-12, "Failed normalization cannot inflate input tolerances");
                }
            }));
            cases.Add("GateA.ExactOriginalNeedsNoNormalization", () => InSession(() =>
            {
                using (var input = StepGateway.ImportForProcessing(Path.Combine(Program.Root, "docs", "3dtube_ori.STEP")))
                {
                    Check.True(input.Facts.ExactValid && input.SourceFacts.ExactValid, "Original remains exact valid");
                    Check.True(input.Normalization == null, "Exact-valid input is not repaired");
                }
            }));
            cases.Add("GateA.Ap203e2Rejected", () => Program.ExpectCode("UnsupportedInputSchema", () => StepDocument.Parse(File.ReadAllText(Path.Combine(Program.Root, "docs", "research-step203-sources", "ap203e2-color-example.txt"))).CheckInputProfile()));
            foreach (var schema in new[] { "AP214IS", "AP242DIS" })
            {
                var profile = schema;
                cases.Add("GateA." + (profile == "AP214IS" ? "Ap214Rejected" : "Ap242Rejected"), () => InSession(() =>
                {
                    var file = Generate(profile, "MM");
                    var document = StepDocument.Parse(File.ReadAllText(file));
                    Check.True(profile == "AP214IS" ? document.Schema.Contains("AUTOMOTIVE_DESIGN") : document.Schema.Contains("AP242"), "Writer generated the real requested protocol");
                    Program.ExpectCode("UnsupportedInputSchema", () => StepGateway.Import(file));
                }));
            }
            cases.Add("GateA.UnitsNormalizedToMm", () => InSession(() =>
            {
                using (var input = StepGateway.Import(Generate("AP203", "INCH")))
                {
                    Check.Near(25.4, input.Profile.LengthUnitToMm, 1e-12, "Declared inch conversion factor");
                    Check.Near(34, input.Facts.MaxX - input.Facts.MinX, 1e-5, "Normalized diameter mm");
                    Check.Near(200, input.Facts.MaxZ - input.Facts.MinZ, 1e-5, "Normalized length mm");
                }
            }));
            cases.Add("GateA.Part21LexicalAndPreflightUnitChecks", () =>
            {
                string Header(string body) => "ISO-10303-21; HEADER; FILE_DESCRIPTION(('test'),'2;1'); FILE_NAME('','','','','','',''); FILE_SCHEMA(('CONFIG_CONTROL_DESIGN')); ENDSEC; DATA; " + body + " ENDSEC; END-ISO-10303-21;";
                var validSyntax = Header("/* NEXT_ASSEMBLY_USAGE_OCCURRENCE('fake') */ #1=PRODUCT('semi; quote '' EXTERNAL_SOURCE', '', '', ());");
                var parsed = StepDocument.Parse(validSyntax);
                Program.ExpectCode("UnsupportedRepresentation", parsed.CheckInputProfile);
                Program.ExpectCode("InvalidStep", () => StepDocument.Parse(Header("#1=PRODUCT('','','',(#2));")));
                Program.ExpectCode("InvalidStep", () => StepDocument.Parse(Header("#1=PRODUCT('','','',()); #1=PRODUCT('','','',());")));
                Program.ExpectCode("UnsupportedAssembly", () => StepDocument.Parse(Header("#1=NEXT_ASSEMBLY_USAGE_OCCURRENCE('','','',$,$,$);")).CheckInputProfile());
                Program.ExpectCode("UnsupportedExternalReference", () => StepDocument.Parse(Header("#1=EXTERNAL_SOURCE('never-open-this-file.step');")).CheckInputProfile());
                Program.ExpectCode("UnsupportedRepresentation", () => StepDocument.Parse(Header("#1=PRODUCT('','','',()); #2=GEOMETRICALLY_BOUNDED_WIREFRAME_SHAPE_REPRESENTATION('',(),$);")).CheckInputProfile());
            });
            cases.Add("GateA.ClassicExternalDocumentsRejected", () =>
            {
                // Adversarial parser fixture based on OCCT's classic AP203 mapping.
                // This is not an independent exporter-generated acceptance fixture.
                var text = File.ReadAllText(Path.Combine(Program.Root, "docs", "3dtube_ori.STEP"));
                var definition = "PRODUCT_DEFINITION ( 'UNKNOWN', '', #548, #7 )";
                Check.True(text.Contains(definition), "Pinned source product definition");
                text = text.Replace(definition, "PRODUCT_DEFINITION_WITH_ASSOCIATED_DOCUMENTS ( 'UNKNOWN', '', #548, #7, (#900001) )");
                var end = text.LastIndexOf("ENDSEC;", StringComparison.Ordinal);
                text = text.Insert(end, "#900000=DOCUMENT_TYPE('cad_filename');\n#900001=DOCUMENT('','must-not-resolve.step','CAD Model associated to the part',#900000);\n");
                var document = StepDocument.Parse(text);
                Check.Equal("CONFIG_CONTROL_DESIGN", document.Schema, "Classic schema retained");
                var path = Path.Combine(Program.Artifacts, "synthetic-classic-external.step");
                File.WriteAllText(path, text);
                Program.ExpectCode("UnsupportedExternalReference", () => StepGateway.Import(path));
            });
            cases.Add("GateA.ExternalReferenceRejected", () =>
            {
                var directory = Path.Combine(Program.Root, "tests", "fixtures", "external-reference");
                var root = Path.Combine(directory, "external-root.step");
                var linked = Path.Combine(directory, "linked_SOLID.stp");
                Check.Equal("20fea2e6a5813aed5af402a772e24a98ede7f569fd3a3f0015981880fc8b817b", Hash(root), "Unedited native-exporter root hash");
                Check.Equal("c472f5e357c5f87d669f3784d29ff9df1da6afba79e082fce5935a30e63127c6", Hash(linked), "Unedited native-exporter linked solid hash");
                using (var provenance = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(directory, "provenance.json"))))
                {
                    Check.Equal("OCCT DRAW 7.9.1 official prebuilt", provenance.RootElement.GetProperty("generator").GetString(), "Independent native exporter provenance");
                    Check.Equal(Hash(root), provenance.RootElement.GetProperty("rootSha256").GetString(), "Provenance root identity");
                    Check.Equal(Hash(linked), provenance.RootElement.GetProperty("linkedSha256").GetString(), "Provenance linked identity");
                    Check.Equal(Hash(Path.Combine(directory, "generate.tcl")), provenance.RootElement.GetProperty("recipeSha256").GetString(), "Audited generator recipe identity");
                }
                var document = StepDocument.Parse(File.ReadAllText(root));
                Check.Equal("CONFIG_CONTROL_DESIGN", document.Schema, "Actual native-written AP203 schema");
                Check.True(document.Records[5].Components.ContainsKey("PRODUCT_DEFINITION_WITH_ASSOCIATED_DOCUMENTS"), "Actual associated-document product graph");
                Check.Equal("linked_SOLID.stp", document.Records[51].Components["DOCUMENT"][1].Text, "Actual linked file name");
                Check.Equal("cad_filename", document.Records[52].Components["DOCUMENT_TYPE"][0].Text, "Actual AP203 external CAD document type");
                InSession(() =>
                {
                    var facts = ReadFixtureFacts(linked);
                    Check.True(facts.Valid && facts.ExactValid && facts.SolidCount == 1, "Linked component is a real valid solid");
                    Check.Near(Math.PI * 17 * 17 * 200, facts.VolumeMm3, 1e-5, "Linked native-exported cylinder analytical volume");
                });
                var isolated = Path.Combine(Program.Artifacts, "external-without-dependency");
                Directory.CreateDirectory(isolated);
                var isolatedRoot = Path.Combine(isolated, "external-root.step");
                File.Copy(root, isolatedRoot, false);
                Check.True(!File.Exists(Path.Combine(isolated, "linked_SOLID.stp")), "Reference is deliberately absent");
                Program.ExpectCode("UnsupportedExternalReference", () => StepGateway.Import(isolatedRoot));
                Check.Equal(1, Directory.GetFiles(isolated).Length, "Preflight creates no dependency artifacts");
            });
            cases.Add("GateA.AssemblyOneSolidRejected", () => InSession(() =>
            {
                using (var maker = new BRepPrimAPI_MakeCylinder(17, 200))
                using (var cylinder = maker.Shape())
                using (var compound = new TopoDS_Compound())
                using (var builder = new BRep_Builder())
                {
                    builder.MakeCompound(compound); builder.Add(compound, cylinder);
                    NativeProfile.Configure(); NativeProfile.SetAssemblyMode(true);
                    string path;
                    try { path = WriteFixture(compound, "AssemblyOneSolid"); }
                    finally { NativeProfile.SetAssemblyMode(false); }
                    var document = StepDocument.Parse(File.ReadAllText(path));
                    Check.True(System.Linq.Enumerable.Any(document.Records.Values, x => x.Components.ContainsKey("NEXT_ASSEMBLY_USAGE_OCCURRENCE")), "Actual assembly occurrence graph");
                    Check.Equal(1, ReadFixtureFacts(path).SolidCount, "Assembly really contains exactly one solid");
                    Program.ExpectCode("UnsupportedAssembly", () => StepGateway.Import(path));
                }
            }));
            cases.Add("GateA.WireframeRejected", () => InSession(() =>
            {
                NativeProfile.Configure();
                using (var edge = new BRepBuilderAPI_MakeEdge(new Pnt(0, 0, 0), new Pnt(0, 0, 100)))
                using (var shape = edge.Shape())
                {
                    var path = WriteFixture(shape, "Wireframe");
                    var document = StepDocument.Parse(File.ReadAllText(path));
                    Check.True(System.Linq.Enumerable.Any(document.Records.Values, x => System.Linq.Enumerable.Any(x.Components.Keys, key => key.Contains("WIREFRAME"))), "Actual wireframe representation");
                    Check.Equal(0, ReadFixtureFacts(path).SolidCount, "Actual wireframe has no solids");
                    Program.ExpectCode("UnsupportedRepresentation", () => StepGateway.Import(path));
                }
            }));
        }

        private static void Import(string name, string expectedHash)
        {
            var path = Path.Combine(Program.Root, "docs", name);
            Check.Equal(expectedHash, Hash(path), "Source hash before");
            InSession(() =>
            {
                using (var imported = StepGateway.Import(path))
                {
                    Check.True(imported.Facts.Valid, "Source validity");
                    Check.Equal("1", imported.Profile.ImplementationLevel, "Actual legacy implementation level");
                    Check.Equal(1, imported.Facts.SolidCount, "Source solid count");
                    Check.True(imported.Facts.MaxToleranceMm >= imported.Facts.MinToleranceMm && imported.Facts.MinToleranceMm >= 0, "Measured tolerances");
                    File.WriteAllText(Path.Combine(Program.Artifacts, name + ".inspection.json"), System.Text.Json.JsonSerializer.Serialize(imported.Facts));
                }
            });
            Check.Equal(expectedHash, Hash(path), "Source hash after");
        }

        private static string Hash(string path)
        {
            using (var stream = File.OpenRead(path)) return Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
        }
        private static string Generate(string schema, string unit)
        {
            var path = Path.Combine(Program.Artifacts, schema + "-" + unit + "-" + Guid.NewGuid().ToString("N") + ".step");
            NativeProfile.Configure(schema, unit);
            using (var primitive = new BRepPrimAPI_MakeCylinder(17, 200))
            using (var shape = primitive.Shape())
            using (var writer = new Macad.Occt.Helper.StepWriter())
                Check.True(writer.AddSolid(shape) && writer.WriteToFile(path), "Native negative/unit fixture generation");
            SaveFixtureFacts(path, "Cylinder R17 H200; requested " + schema + "/" + unit);
            return path;
        }
        private static string WriteFixture(TopoDS_Shape shape, string name)
        {
            var path = Path.Combine(Program.Artifacts, name + ".step");
            using (var writer = new Macad.Occt.Helper.StepWriter()) Check.True(writer.AddSolid(shape) && writer.WriteToFile(path), "Native fixture write");
            SaveFixtureFacts(path, name); return path;
        }
        private static SolidFacts ReadFixtureFacts(string path)
        {
            using (var reader = new Macad.Occt.Helper.StepReader())
            {
                Check.True(reader.ReadFromFile(path), "Independent native fixture read");
                using (var shape = reader.GetRootShape()) return SolidInspector.Inspect(shape);
            }
        }
        private static void SaveFixtureFacts(string path, string recipe)
        {
            var document = StepDocument.Parse(File.ReadAllText(path));
            File.WriteAllText(path + ".facts.json", System.Text.Json.JsonSerializer.Serialize(new { schemaVersion = 1, sha256 = Hash(path), actualSchema = document.Schema, generator = "Macad4.4.2193/OCCT7.9.1 STEPControl AsIs", sourceRevision = "f67b25223fe9f35219e1d1f43d8eb19284f79be9", recipe, products = System.Linq.Enumerable.Count(document.Records.Values, x => x.Components.ContainsKey("PRODUCT")), geometry = ReadFixtureFacts(path) }));
        }
        private static void InSession(Action action) { using (var session = new CadSession()) session.Run(action); }
        private static List<Pnt> CurvePoints(TopoDS_Shape shape)
        {
            var points = new List<Pnt>();
            using (var edges = new TopExp_Explorer(shape, TopAbs_ShapeEnum.EDGE, TopAbs_ShapeEnum.SHAPE))
            for (; edges.More(); edges.Next())
            using (var es = edges.Current())
            using (var edge = es.ToEdge())
            using (var curve = new BRepAdaptor_Curve(edge))
                for (int i = 0; i <= 16; i++) points.Add(curve.Value(curve.FirstParameter() + (curve.LastParameter() - curve.FirstParameter()) * i / 16.0));
            return points;
        }
    }
}
