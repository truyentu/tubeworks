using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace Tube.Cad
{
    // Restricted Part21 profile parser; it never resolves external resources.
    public sealed class StepValue
    {
        private string text;
        private List<StepValue> items;
        internal double ParsedNumber;
        internal bool HasParsedNumber;

        public string Kind { get; internal set; }
        public string Text
        {
            get => text ?? (HasParsedNumber ? (text = ParsedNumber.ToString("R", CultureInfo.InvariantCulture)) : null);
            internal set => text = value;
        }
        public int Reference { get; internal set; }
        public List<StepValue> Items
        {
            get => items ?? (items = new List<StepValue>(0));
            internal set => items = value;
        }
        public double Number => HasParsedNumber
            ? ParsedNumber
            : double.Parse(Text.Replace('D', 'E'), NumberStyles.Float, CultureInfo.InvariantCulture);
    }

    public sealed class StepRecord
    {
        public int Id { get; internal set; }
        public Dictionary<string, List<StepValue>> Components { get; } = new Dictionary<string, List<StepValue>>(1, StringComparer.Ordinal);
    }

    public sealed class StepAssemblyTransform
    {
        // Row-major 3x3 rotation/reflection matrix R and translation T (in mm): p' = R * p + T
        public double R00 { get; }
        public double R01 { get; }
        public double R02 { get; }
        public double R10 { get; }
        public double R11 { get; }
        public double R12 { get; }
        public double R20 { get; }
        public double R21 { get; }
        public double R22 { get; }
        public double TxMm { get; }
        public double TyMm { get; }
        public double TzMm { get; }

        public static readonly StepAssemblyTransform Identity = new StepAssemblyTransform(
            1, 0, 0,
            0, 1, 0,
            0, 0, 1,
            0, 0, 0);

        public StepAssemblyTransform(
            double r00, double r01, double r02,
            double r10, double r11, double r12,
            double r20, double r21, double r22,
            double txMm, double tyMm, double tzMm)
        {
            R00 = r00; R01 = r01; R02 = r02;
            R10 = r10; R11 = r11; R12 = r12;
            R20 = r20; R21 = r21; R22 = r22;
            TxMm = txMm; TyMm = tyMm; TzMm = tzMm;
        }

        public double Determinant =>
            R00 * (R11 * R22 - R12 * R21) -
            R01 * (R10 * R22 - R12 * R20) +
            R02 * (R10 * R21 - R11 * R20);

        public StepAssemblyTransform InverseRigid()
        {
            // For orthogonal R (or uniform scaled s*R with s > 0), (s*R)^-1 = (1/s^2)*(s*R)^T and t' = -(s*R)^-1 * t
            double colNormSq = R00 * R00 + R10 * R10 + R20 * R20;
            double invScaleSq = colNormSq > 1e-18 && Math.Abs(colNormSq - 1.0) > 1e-12 ? 1.0 / colNormSq : 1.0;
            double i00 = R00 * invScaleSq, i01 = R10 * invScaleSq, i02 = R20 * invScaleSq;
            double i10 = R01 * invScaleSq, i11 = R11 * invScaleSq, i12 = R21 * invScaleSq;
            double i20 = R02 * invScaleSq, i21 = R12 * invScaleSq, i22 = R22 * invScaleSq;
            double itx = -(i00 * TxMm + i01 * TyMm + i02 * TzMm);
            double ity = -(i10 * TxMm + i11 * TyMm + i12 * TzMm);
            double itz = -(i20 * TxMm + i21 * TyMm + i22 * TzMm);
            return new StepAssemblyTransform(
                i00, i01, i02,
                i10, i11, i12,
                i20, i21, i22,
                itx, ity, itz);
        }

        public static StepAssemblyTransform Multiply(StepAssemblyTransform left, StepAssemblyTransform right)
        {
            return new StepAssemblyTransform(
                left.R00 * right.R00 + left.R01 * right.R10 + left.R02 * right.R20,
                left.R00 * right.R01 + left.R01 * right.R11 + left.R02 * right.R21,
                left.R00 * right.R02 + left.R01 * right.R12 + left.R02 * right.R22,
                left.R10 * right.R00 + left.R11 * right.R10 + left.R12 * right.R20,
                left.R10 * right.R01 + left.R11 * right.R11 + left.R12 * right.R21,
                left.R10 * right.R02 + left.R11 * right.R12 + left.R12 * right.R22,
                left.R20 * right.R00 + left.R21 * right.R10 + left.R22 * right.R20,
                left.R20 * right.R01 + left.R21 * right.R11 + left.R22 * right.R21,
                left.R20 * right.R02 + left.R21 * right.R12 + left.R22 * right.R22,
                left.R00 * right.TxMm + left.R01 * right.TyMm + left.R02 * right.TzMm + left.TxMm,
                left.R10 * right.TxMm + left.R11 * right.TyMm + left.R12 * right.TzMm + left.TyMm,
                left.R20 * right.TxMm + left.R21 * right.TyMm + left.R22 * right.TzMm + left.TzMm);
        }

        public (double X, double Y, double Z) TransformPoint(double x, double y, double z) => (
            R00 * x + R01 * y + R02 * z + TxMm,
            R10 * x + R11 * y + R12 * z + TyMm,
            R20 * x + R21 * y + R22 * z + TzMm);
    }

    public sealed class StepSolidNode
    {
        public int SolidIndex { get; internal set; }
        public int ManifoldSolidEntityId { get; internal set; }
        public int ProductDefinitionEntityId { get; internal set; }
        public string RawStepName { get; internal set; }
        public string AssemblyPath { get; internal set; }
        public string CleanPartName { get; internal set; }
        public string InstanceTag { get; internal set; }
        public int ExpectedFaceCount { get; internal set; }
        public StepAssemblyTransform WorldTransform { get; internal set; } = StepAssemblyTransform.Identity;
        internal StepAssemblyTransform OcctWorldTransform { get; set; }
        internal double LocalLengthScaleToMm { get; set; } = 1.0;
    }

    public sealed class StepAssemblyProfile
    {
        public string Schema { get; internal set; }
        public string NormalizedProtocol { get; internal set; }
        public double LengthUnitToMm { get; internal set; }
        public bool IsHierarchicalAssembly { get; internal set; }
        public int ProductCount { get; internal set; }
        public int NauoCount { get; internal set; }
        public int ManifoldSolidEntityCount { get; internal set; }
        public IReadOnlyList<StepSolidNode> SolidNodes { get; internal set; }
    }

    public sealed class StepDocument
    {
        public const int DefaultMaxRecords = 500_000;
        public const int AssemblyMaxRecords = 2_500_000;

        public string Schema { get; private set; }
        public string ImplementationLevel { get; private set; }
        public double LengthUnitToMm { get; private set; }
        public Dictionary<int, StepRecord> Records { get; } = new Dictionary<int, StepRecord>(1024);

        public static StepDocument ParseFile(string path) => ParseFile(path, DefaultMaxRecords);

        public static StepDocument ParseFile(string path, int maxRecords)
        {
            if (maxRecords < 1) throw new ArgumentOutOfRangeException(nameof(maxRecords));
            var source = Path.GetFullPath(path);
            var file = new FileInfo(source);
            if (!file.Exists) throw new CadException("InputNotFound", "STEP source not found.");
            if (file.Length > 256L * 1024 * 1024) throw new CadException("InputTooLarge", "STEP preflight file limit is256MiB.");
            string text;
            using (var stream = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, FileOptions.SequentialScan))
            using (var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true, bufferSize: 65536))
            {
                text = reader.ReadToEnd();
            }
            return Parse(text, maxRecords);
        }

        public static StepDocument Parse(string text) => Parse(text, DefaultMaxRecords);

        public static StepDocument Parse(string text, int maxRecords)
        {
            if (maxRecords < 1) throw new ArgumentOutOfRangeException(nameof(maxRecords));
            try { return new Parser(text, maxRecords).Document(); }
            catch (CadException) { throw; }
            catch (Exception error) when (error is FormatException || error is OverflowException || error is ArgumentException || error is InvalidOperationException)
            { throw new CadException("InvalidStep", "Invalid Part21 structure: " + error.Message, error); }
        }

        public void CheckInputProfile()
        {
            if (!string.Equals(Schema, "CONFIG_CONTROL_DESIGN", StringComparison.OrdinalIgnoreCase)) throw new CadException("UnsupportedInputSchema", "MVP requires classic AP203 CONFIG_CONTROL_DESIGN; found " + Schema);
            var types = new HashSet<string>(StringComparer.Ordinal);
            int products = 0;
            int manifoldSolids = 0;
            var contextSet = new HashSet<int>();
            foreach (var rec in Records.Values)
            {
                foreach (var kv in rec.Components)
                {
                    types.Add(kv.Key);
                    if (kv.Key == "PRODUCT") products++;
                    else if (kv.Key == "MANIFOLD_SOLID_BREP") manifoldSolids++;
                    else if (kv.Key == "ADVANCED_BREP_SHAPE_REPRESENTATION")
                        contextSet.Add(kv.Value.Count == 3 ? kv.Value[2].Reference : 0);
                }
            }

            // Classic AP203 links CAD filenames through associated DOCUMENT records;
            // that graph need not contain an entity whose name includes EXTERNAL.
            if (types.Any(x => x.Contains("EXTERNAL", StringComparison.Ordinal) || x == "DOCUMENT_FILE" || x == "DOCUMENT_REPRESENTATION_TYPE" || x == "PRODUCT_DEFINITION_WITH_ASSOCIATED_DOCUMENTS")) throw new CadException("UnsupportedExternalReference", "External/document references are outside the supported single-file part profile.");
            if (types.Contains("NEXT_ASSEMBLY_USAGE_OCCURRENCE") || types.Contains("ASSEMBLY_COMPONENT_USAGE") || types.Contains("CONTEXT_DEPENDENT_SHAPE_REPRESENTATION") || types.Contains("SPECIFIED_HIGHER_USAGE_OCCURRENCE")) throw new CadException("UnsupportedAssembly", "Assembly occurrences are outside the single-part input profile.");
            if (products != 1) throw new CadException("UnsupportedProductStructure", "Expected exactly one product definition; found " + products);
            if (!types.Contains("ADVANCED_BREP_SHAPE_REPRESENTATION") || !types.Contains("MANIFOLD_SOLID_BREP") || types.Any(x => x.Contains("WIREFRAME", StringComparison.Ordinal) || x == "SHELL_BASED_SURFACE_MODEL" || x == "GEOMETRICALLY_BOUNDED_SURFACE_SHAPE_REPRESENTATION"))
                throw new CadException("UnsupportedRepresentation", "Expected an advanced solid B-rep part representation.");
            if (manifoldSolids != 1) throw new CadException("MultipleBodies", "Expected exactly one manifold solid representation.");

            var scales = new List<double>(contextSet.Count);
            foreach (var contextId in contextSet)
            {
                if (!Records.TryGetValue(contextId, out var context) || !context.Components.TryGetValue("GLOBAL_UNIT_ASSIGNED_CONTEXT", out var unitContext) || unitContext.Count != 1)
                    throw new CadException("UnsupportedUnits", "Representation lacks an assigned unit context.");
                var lengthIds = unitContext[0].Items.Where(x => x.Kind == "reference" && Records[x.Reference].Components.ContainsKey("LENGTH_UNIT")).Select(x => x.Reference).ToArray();
                if (lengthIds.Length != 1) throw new CadException("UnsupportedUnits", "Expected one assigned length unit per representation context.");
                scales.Add(UnitScale(lengthIds[0], new HashSet<int>()));
            }
            if (scales.Count == 0 || scales.Any(x => !double.IsFinite(x) || x <= 0 || Math.Abs(x - scales[0]) > 1e-12 * Math.Max(1, scales[0]))) throw new CadException("UnsupportedUnits", "Length units are absent, inconsistent or unsupported.");
            LengthUnitToMm = scales[0];
        }

        public StepAssemblyProfile InspectAssemblyProfile()
        {
            string protocol = ClassifySupportedAssemblySchema(Schema);
            if (protocol == null)
                throw new CadException("UnsupportedInputSchema", "Assembly STEP requires AP203, AP203e2, AP214 or AP242; found " + Schema);

            var types = new HashSet<string>(StringComparer.Ordinal);
            int products = 0;
            int nauoCount = 0;
            int mappedItemCount = 0;
            int manifoldSolids = 0;
            var contextSet = new HashSet<int>();
            var orderedIds = Records.Keys.OrderBy(k => k).ToArray();

            foreach (int recId in orderedIds)
            {
                var rec = Records[recId];
                bool isSolidRecord = false;
                foreach (var kv in rec.Components)
                {
                    types.Add(kv.Key);
                    if (kv.Key == "PRODUCT") products++;
                    else if (kv.Key == "NEXT_ASSEMBLY_USAGE_OCCURRENCE") nauoCount++;
                    else if (kv.Key == "MAPPED_ITEM") mappedItemCount++;
                    else if (kv.Key == "MANIFOLD_SOLID_BREP" || kv.Key == "BREP_WITH_VOIDS") isSolidRecord = true;
                    else if ((kv.Key == "ADVANCED_BREP_SHAPE_REPRESENTATION" || kv.Key == "SHAPE_REPRESENTATION" || kv.Key == "REPRESENTATION") &&
                             kv.Value.Count >= 3 && kv.Value[2].Kind == "reference")
                    {
                        contextSet.Add(kv.Value[2].Reference);
                    }
                    else if (kv.Key == "REPRESENTATION" && kv.Value.Count >= 2 && kv.Value[kv.Value.Count - 1].Kind == "reference" &&
                             (rec.Components.ContainsKey("SHAPE_REPRESENTATION") || rec.Components.ContainsKey("ADVANCED_BREP_SHAPE_REPRESENTATION")))
                    {
                        contextSet.Add(kv.Value[kv.Value.Count - 1].Reference);
                    }
                }
                if (isSolidRecord) manifoldSolids++;
            }

            if (types.Any(x => x.Contains("EXTERNAL", StringComparison.Ordinal) ||
                               x == "DOCUMENT_FILE" ||
                               x == "DOCUMENT_REPRESENTATION_TYPE" ||
                               x == "PRODUCT_DEFINITION_WITH_ASSOCIATED_DOCUMENTS"))
            {
                throw new CadException("UnsupportedExternalReference", "External/document references are prohibited in STEP assembly import.");
            }

            if (manifoldSolids < 1 || (!types.Contains("ADVANCED_BREP_SHAPE_REPRESENTATION") && !types.Contains("SHAPE_REPRESENTATION")))
                throw new CadException("UnsupportedRepresentation", "Expected at least one solid B-rep representation in STEP input.");

            var contextScaleById = new Dictionary<int, double>(Math.Max(1, contextSet.Count));
            var scales = new List<double>(contextSet.Count);
            foreach (var contextId in contextSet)
            {
                if (!Records.TryGetValue(contextId, out var context) ||
                    !context.Components.TryGetValue("GLOBAL_UNIT_ASSIGNED_CONTEXT", out var unitContext) ||
                    unitContext.Count != 1)
                {
                    throw new CadException("UnsupportedUnits", "Representation lacks an assigned unit context.");
                }
                var lengthIds = unitContext[0].Items
                    .Where(x => x.Kind == "reference" && Records.TryGetValue(x.Reference, out var uRec) && uRec.Components.ContainsKey("LENGTH_UNIT"))
                    .Select(x => x.Reference)
                    .ToArray();
                if (lengthIds.Length != 1)
                    throw new CadException("UnsupportedUnits", "Expected one assigned length unit per representation context.");
                double sc = UnitScale(lengthIds[0], new HashSet<int>());
                if (!double.IsFinite(sc) || sc <= 0)
                    throw new CadException("UnsupportedUnits", "Length unit scale is non-finite or non-positive.");
                contextScaleById[contextId] = sc;
                scales.Add(sc);
            }
            if (scales.Count == 0)
                throw new CadException("UnsupportedUnits", "Length units are absent.");
            LengthUnitToMm = scales[0];

            bool usedMappedHierarchy = false;
            List<StepSolidNode> solidNodes;
            if (nauoCount > 0)
            {
                solidNodes = ExtractHierarchicalSolidNodes(orderedIds, contextScaleById);
            }
            else if (mappedItemCount > 0)
            {
                solidNodes = ExtractMappedRepresentationSolidNodes(orderedIds, products, contextScaleById, out usedMappedHierarchy);
            }
            else
            {
                solidNodes = ExtractFlattenedSolidNodes(orderedIds, products, contextScaleById);
            }

            if (solidNodes.Count == 0)
                throw new CadException("UnsupportedRepresentation", "No manifold solids resolved from STEP representation graph.");

            return new StepAssemblyProfile
            {
                Schema = Schema,
                NormalizedProtocol = protocol,
                LengthUnitToMm = LengthUnitToMm,
                IsHierarchicalAssembly = nauoCount > 0 || usedMappedHierarchy,
                ProductCount = products,
                NauoCount = nauoCount,
                ManifoldSolidEntityCount = manifoldSolids,
                SolidNodes = Array.AsReadOnly(solidNodes.ToArray())
            };
        }

        private static string ClassifySupportedAssemblySchema(string schema)
        {
            if (string.IsNullOrWhiteSpace(schema)) return null;
            string trimmed = schema.Trim();
            static bool HasPrefix(string s, string prefix)
            {
                if (!s.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return false;
                if (s.Length == prefix.Length) return true;
                char next = s[prefix.Length];
                return char.IsWhiteSpace(next) || next == '{';
            }

            if (HasPrefix(trimmed, "CONFIG_CONTROL_DESIGN")) return "AP203";
            if (HasPrefix(trimmed, "AP203_CONFIGURATION_CONTROLLED_3D_DESIGN_OF_MECHANICAL_PARTS_AND_ASSEMBLIES_MIM_LF")) return "AP203e2";
            if (HasPrefix(trimmed, "AUTOMOTIVE_DESIGN")) return "AP214";
            if (HasPrefix(trimmed, "AP242_MANAGED_MODEL_BASED_3D_ENGINEERING_MIM_LF")) return "AP242";
            return null;
        }

        private List<StepSolidNode> ExtractFlattenedSolidNodes(int[] orderedIds, int productCount, Dictionary<int, double> contextScaleById = null)
        {
            string fallbackProductName = null;
            if (productCount == 1)
            {
                foreach (int id in orderedIds)
                {
                    if (Records[id].Components.TryGetValue("PRODUCT", out var pVals) && pVals.Count >= 2)
                    {
                        fallbackProductName = ChooseNonEmptyStepLabel(pVals[0], pVals[1]);
                        break;
                    }
                }
            }

            var rawEntries = new List<(int SolidId, string RawName, int FaceCount, double RepScaleMm)>();
            var visitedSolids = new HashSet<int>();

            foreach (int id in orderedIds)
            {
                var rec = Records[id];
                if (!rec.Components.TryGetValue("ADVANCED_BREP_SHAPE_REPRESENTATION", out var absrVals) &&
                    !rec.Components.TryGetValue("SHAPE_REPRESENTATION", out absrVals))
                {
                    continue;
                }
                if (absrVals.Count < 2 || absrVals[1].Kind != "list") continue;
                double repScale = (contextScaleById != null && absrVals.Count >= 3 && absrVals[2].Kind == "reference" && contextScaleById.TryGetValue(absrVals[2].Reference, out double sc))
                    ? sc
                    : LengthUnitToMm;
                foreach (var item in absrVals[1].Items)
                {
                    if (item.Kind != "reference") continue;
                    int solidId = item.Reference;
                    if (!Records.TryGetValue(solidId, out var solidRec)) continue;
                    if (!TryReadManifoldSolidInfo(solidRec, out string rawName, out int faceCount)) continue;
                    if (!visitedSolids.Add(solidId)) continue;
                    rawEntries.Add((solidId, rawName, faceCount, repScale));
                }
            }

            // Count how many solids belong to the same part-instance stem (before -solidK) so multi-body parts retain distinct body tags
            var stemBodyCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (var e in rawEntries)
            {
                string stem = ExtractPartStemBeforeSolidSuffix(e.RawName);
                if (!string.IsNullOrEmpty(stem))
                    stemBodyCounts[stem] = stemBodyCounts.TryGetValue(stem, out int c) ? c + 1 : 1;
            }

            var nodes = new List<StepSolidNode>(rawEntries.Count);
            for (int i = 0; i < rawEntries.Count; i++)
            {
                var e = rawEntries[i];
                string stem = ExtractPartStemBeforeSolidSuffix(e.RawName);
                bool partHasMultipleBodies = !string.IsNullOrEmpty(stem) && stemBodyCounts.TryGetValue(stem, out int cnt) && cnt > 1;
                ParseStepSolidName(
                    e.RawName,
                    rawEntries.Count == 1 ? fallbackProductName : null,
                    i,
                    partHasMultipleBodies,
                    out string assemblyPath,
                    out string cleanPartName,
                    out string instanceTag);

                nodes.Add(new StepSolidNode
                {
                    SolidIndex = i,
                    ManifoldSolidEntityId = e.SolidId,
                    ProductDefinitionEntityId = 0,
                    RawStepName = e.RawName ?? string.Empty,
                    AssemblyPath = assemblyPath,
                    CleanPartName = cleanPartName,
                    InstanceTag = instanceTag,
                    ExpectedFaceCount = e.FaceCount,
                    WorldTransform = StepAssemblyTransform.Identity,
                    OcctWorldTransform = StepAssemblyTransform.Identity,
                    LocalLengthScaleToMm = e.RepScaleMm
                });
            }
            return nodes;
        }

        private List<StepSolidNode> ExtractMappedRepresentationSolidNodes(
            int[] orderedIds,
            int productCount,
            Dictionary<int, double> contextScaleById,
            out bool usedMappedTree)
        {
            usedMappedTree = false;
            var repScaleById = new Dictionary<int, double>();
            var repMapById = new Dictionary<int, (int OriginItemId, int MappedRepId)>();
            var srrLinks = new Dictionary<int, List<int>>();
            var allRepIds = new List<int>();
            var repLabelById = new Dictionary<int, string>();

            // Also map representation -> product name via SDR -> PDS -> PD -> PDF -> PRODUCT when available
            var productNameById = new Dictionary<int, string>();
            var pdfToProduct = new Dictionary<int, int>();
            var pdToPdf = new Dictionary<int, int>();
            var pdsToDef = new Dictionary<int, int>();
            var repToProductLabel = new Dictionary<int, string>();

            foreach (int id in orderedIds)
            {
                var rec = Records[id];
                if (rec.Components.TryGetValue("PRODUCT", out var prodVals) && prodVals.Count >= 2)
                    productNameById[id] = ChooseNonEmptyStepLabel(prodVals[0], prodVals[1]);
                foreach (var kv in rec.Components)
                {
                    if (kv.Key.StartsWith("PRODUCT_DEFINITION_FORMATION", StringComparison.Ordinal) &&
                        kv.Value.Count >= 3 && kv.Value[2].Kind == "reference")
                    {
                        pdfToProduct[id] = kv.Value[2].Reference;
                    }
                }
                if (rec.Components.TryGetValue("PRODUCT_DEFINITION", out var pdVals) &&
                    pdVals.Count >= 3 && pdVals[2].Kind == "reference")
                {
                    pdToPdf[id] = pdVals[2].Reference;
                }
                if (rec.Components.TryGetValue("PRODUCT_DEFINITION_SHAPE", out var pdsVals) &&
                    pdsVals.Count >= 3 && pdsVals[2].Kind == "reference")
                {
                    pdsToDef[id] = pdsVals[2].Reference;
                }
                if (rec.Components.TryGetValue("REPRESENTATION_MAP", out var rmVals) &&
                    rmVals.Count >= 2 && rmVals[0].Kind == "reference" && rmVals[1].Kind == "reference")
                {
                    repMapById[id] = (rmVals[0].Reference, rmVals[1].Reference);
                }
                if (rec.Components.TryGetValue("ADVANCED_BREP_SHAPE_REPRESENTATION", out var repVals) ||
                    rec.Components.TryGetValue("SHAPE_REPRESENTATION", out repVals))
                {
                    allRepIds.Add(id);
                    if (repVals.Count >= 1 && repVals[0].Kind == "string")
                        repLabelById[id] = ChooseNonEmptyString(repVals[0].Text);
                    if (repVals.Count >= 3 && repVals[2].Kind == "reference" &&
                        contextScaleById.TryGetValue(repVals[2].Reference, out double sc))
                    {
                        repScaleById[id] = sc;
                    }
                }
                if (!rec.Components.ContainsKey("REPRESENTATION_RELATIONSHIP_WITH_TRANSFORMATION") &&
                    (rec.Components.TryGetValue("SHAPE_REPRESENTATION_RELATIONSHIP", out var srrVals) ||
                     rec.Components.TryGetValue("REPRESENTATION_RELATIONSHIP", out srrVals)) &&
                    srrVals.Count >= 4 && srrVals[2].Kind == "reference" && srrVals[3].Kind == "reference")
                {
                    int r1 = srrVals[2].Reference, r2 = srrVals[3].Reference;
                    if (!srrLinks.TryGetValue(r1, out var l1)) srrLinks[r1] = l1 = new List<int>(2);
                    if (!l1.Contains(r2)) l1.Add(r2);
                    if (!srrLinks.TryGetValue(r2, out var l2)) srrLinks[r2] = l2 = new List<int>(2);
                    if (!l2.Contains(r1)) l2.Add(r1);
                }
            }

            if (repMapById.Count == 0)
                return ExtractFlattenedSolidNodes(orderedIds, productCount, contextScaleById);

            foreach (int id in orderedIds)
            {
                var rec = Records[id];
                if (rec.Components.TryGetValue("SHAPE_DEFINITION_REPRESENTATION", out var sdrVals) &&
                    sdrVals.Count >= 2 && sdrVals[0].Kind == "reference" && sdrVals[1].Kind == "reference")
                {
                    int defRef = sdrVals[0].Reference;
                    int pdId = pdsToDef.TryGetValue(defRef, out int mappedPd) ? mappedPd : defRef;
                    if (pdToPdf.TryGetValue(pdId, out int pdfId) &&
                        pdfToProduct.TryGetValue(pdfId, out int prodId) &&
                        productNameById.TryGetValue(prodId, out string pName) &&
                        !string.IsNullOrWhiteSpace(pName))
                    {
                        repToProductLabel[sdrVals[1].Reference] = pName;
                    }
                }
            }

            HashSet<int> ExpandRepCluster(int seedRep)
            {
                var cluster = new HashSet<int>();
                var q = new Queue<int>();
                q.Enqueue(seedRep);
                while (q.Count > 0)
                {
                    int cur = q.Dequeue();
                    if (!cluster.Add(cur)) continue;
                    if (srrLinks.TryGetValue(cur, out var nbList))
                    {
                        foreach (int nb in nbList)
                            if (!cluster.Contains(nb)) q.Enqueue(nb);
                    }
                }
                return cluster;
            }

            var nonRootReps = new HashSet<int>();
            foreach (var rm in repMapById.Values)
            {
                foreach (int r in ExpandRepCluster(rm.MappedRepId))
                    nonRootReps.Add(r);
            }

            var rootClusters = new List<int[]>();
            var visitedRoots = new HashSet<int>();
            foreach (int repId in allRepIds)
            {
                if (nonRootReps.Contains(repId) || visitedRoots.Contains(repId))
                    continue;
                var cluster = ExpandRepCluster(repId).OrderBy(x => x).ToArray();
                foreach (int r in cluster) visitedRoots.Add(r);
                rootClusters.Add(cluster);
            }

            if (rootClusters.Count == 0)
                throw new CadException("InvalidStep", "Cyclic MAPPED_ITEM / REPRESENTATION_MAP graph has no root shape representation.");

            var nodes = new List<StepSolidNode>();
            var activeClusterStack = new HashSet<int>();
            bool traversedAnyMappedItem = false;

            void WalkRepCluster(int[] clusterReps, string pathPrefix, string instanceLabel, StepAssemblyTransform worldTrsf, StepAssemblyTransform occtWorldTrsf)
            {
                int canonicalRep = clusterReps[0];
                if (!activeClusterStack.Add(canonicalRep))
                    throw new CadException("InvalidStep", "Cyclic MAPPED_ITEM / REPRESENTATION_MAP graph detected at #" + canonicalRep);

                try
                {
                    string repLabel = null;
                    foreach (int r in clusterReps)
                    {
                        if (repToProductLabel.TryGetValue(r, out string pl) && !string.IsNullOrWhiteSpace(pl)) { repLabel = pl; break; }
                        if (repLabel == null && repLabelById.TryGetValue(r, out string rl) && !string.IsNullOrWhiteSpace(rl)) repLabel = rl;
                    }
                    string cleanClusterName = SanitizeDisplayPartName(repLabel ?? string.Empty);
                    string stepLabel = !string.IsNullOrEmpty(instanceLabel) ? instanceLabel : cleanClusterName;
                    string currentPath = string.IsNullOrEmpty(pathPrefix)
                        ? stepLabel
                        : (!string.IsNullOrEmpty(stepLabel) ? pathPrefix + "/" + stepLabel : pathPrefix);

                    var seenDirectSolids = new HashSet<int>();
                    foreach (int repId in clusterReps)
                    {
                        if (!Records.TryGetValue(repId, out var repRec)) continue;
                        if (!repRec.Components.TryGetValue("ADVANCED_BREP_SHAPE_REPRESENTATION", out var vals) &&
                            !repRec.Components.TryGetValue("SHAPE_REPRESENTATION", out vals))
                            continue;
                        if (vals.Count < 2 || vals[1].Kind != "list") continue;
                        double parentScale = repScaleById.TryGetValue(repId, out double ps) ? ps : LengthUnitToMm;

                        foreach (var item in vals[1].Items)
                        {
                            if (item.Kind != "reference" || !Records.TryGetValue(item.Reference, out var itemRec))
                                continue;

                            if (TryReadManifoldSolidInfo(itemRec, out string rawSolidName, out int fCount))
                            {
                                if (!seenDirectSolids.Add(item.Reference)) continue;
                                string solidClean = ChooseNonEmptyString(rawSolidName);
                                string displayPart = !string.IsNullOrEmpty(cleanClusterName)
                                    ? cleanClusterName
                                    : (!string.IsNullOrEmpty(solidClean) ? SanitizeDisplayPartName(solidClean) : (!string.IsNullOrEmpty(instanceLabel) ? SanitizeDisplayPartName(instanceLabel) : "Body_" + (nodes.Count + 1).ToString("D3", CultureInfo.InvariantCulture)));
                                string finalPath = !string.IsNullOrEmpty(currentPath) ? currentPath : displayPart;
                                string instTag = !string.IsNullOrEmpty(instanceLabel) ? instanceLabel : displayPart;

                                nodes.Add(new StepSolidNode
                                {
                                    SolidIndex = nodes.Count,
                                    ManifoldSolidEntityId = item.Reference,
                                    ProductDefinitionEntityId = 0,
                                    RawStepName = rawSolidName ?? string.Empty,
                                    AssemblyPath = finalPath,
                                    CleanPartName = displayPart,
                                    InstanceTag = instTag,
                                    ExpectedFaceCount = fCount,
                                    WorldTransform = worldTrsf,
                                    OcctWorldTransform = occtWorldTrsf,
                                    LocalLengthScaleToMm = parentScale
                                });
                            }
                            else if (itemRec.Components.TryGetValue("MAPPED_ITEM", out var miVals) &&
                                     miVals.Count >= 3 && miVals[1].Kind == "reference" && miVals[2].Kind == "reference" &&
                                     repMapById.TryGetValue(miVals[1].Reference, out var rm))
                            {
                                traversedAnyMappedItem = true;
                                string miOcc = miVals[0].Kind == "string" ? ChooseNonEmptyString(miVals[0].Text) : null;
                                double childScale = repScaleById.TryGetValue(rm.MappedRepId, out double cs) ? cs : parentScale;
                                var localToParent = ResolveMappedItemLocalToParent(rm.OriginItemId, miVals[2].Reference, parentScale, childScale, out var occtLocalToParent);
                                var childWorld = StepAssemblyTransform.Multiply(worldTrsf, localToParent);
                                var childOcctWorld = StepAssemblyTransform.Multiply(occtWorldTrsf, occtLocalToParent);
                                var childCluster = ExpandRepCluster(rm.MappedRepId).OrderBy(x => x).ToArray();
                                WalkRepCluster(childCluster, currentPath, miOcc, childWorld, childOcctWorld);
                            }
                        }
                    }
                }
                finally
                {
                    activeClusterStack.Remove(canonicalRep);
                }
            }

            foreach (var rootCluster in rootClusters)
            {
                WalkRepCluster(rootCluster, string.Empty, null, StepAssemblyTransform.Identity, StepAssemblyTransform.Identity);
            }

            if (!traversedAnyMappedItem || nodes.Count == 0)
                return ExtractFlattenedSolidNodes(orderedIds, productCount, contextScaleById);

            usedMappedTree = true;
            return nodes;
        }

        private StepAssemblyTransform ResolveMappedItemLocalToParent(
            int originItemId,
            int targetItemId,
            double parentScaleToMm,
            double childScaleToMm,
            out StepAssemblyTransform occtLocalToParent)
        {
            var tOrigin = ReadAxis2PlacementTransform(originItemId, childScaleToMm);
            if (!Records.TryGetValue(targetItemId, out var targetRec))
            {
                occtLocalToParent = StepAssemblyTransform.Identity;
                return StepAssemblyTransform.Identity;
            }

            if (targetRec.Components.ContainsKey("AXIS2_PLACEMENT_3D"))
            {
                var tTarget = ReadAxis2PlacementTransform(targetItemId, parentScaleToMm);
                var composed = StepAssemblyTransform.Multiply(tTarget, tOrigin.InverseRigid());
                occtLocalToParent = composed;
                return composed;
            }

            if (targetRec.Components.ContainsKey("CARTESIAN_TRANSFORMATION_OPERATOR_3D") ||
                targetRec.Components.ContainsKey("CARTESIAN_TRANSFORMATION_OPERATOR"))
            {
                double unitRatio = childScaleToMm > 1e-18 ? parentScaleToMm / childScaleToMm : 1.0;
                var tTarget = ReadCartesianTransformationOperator3D(targetRec, parentScaleToMm, unitRatio, out var occtTarget);
                var invOrigin = tOrigin.InverseRigid();
                occtLocalToParent = StepAssemblyTransform.Multiply(occtTarget, invOrigin);
                return StepAssemblyTransform.Multiply(tTarget, invOrigin);
            }

            occtLocalToParent = StepAssemblyTransform.Identity;
            return StepAssemblyTransform.Identity;
        }

        private List<StepSolidNode> ExtractHierarchicalSolidNodes(int[] orderedIds, Dictionary<int, double> contextScaleById)
        {
            var productNameById = new Dictionary<int, string>();
            var pdfToProduct = new Dictionary<int, int>();
            var pdToPdf = new Dictionary<int, int>();
            var pdsToDef = new Dictionary<int, int>();
            var defToReps = new Dictionary<int, List<int>>();
            var repScaleById = new Dictionary<int, double>();
            var repMapById = new Dictionary<int, (int OriginItemId, int MappedRepId)>();
            var mappedItemsByParentRep = new Dictionary<int, List<(int MappedItemId, string OccName, int OriginItemId, int TargetItemId, int MappedRepId)>>();
            var nonCdsrSrrLinks = new Dictionary<int, List<int>>();
            var cdsrRepRels = new HashSet<int>();
            var nauoPlacementById = new Dictionary<int, (int RepRelId, int TransId, int Rep1, int Rep2)>();
            var nauoList = new List<(int Id, string OccName, int RelatingPd, int RelatedPd)>();

            foreach (int id in orderedIds)
            {
                var rec = Records[id];
                if (rec.Components.TryGetValue("PRODUCT", out var prodVals) && prodVals.Count >= 2)
                {
                    productNameById[id] = ChooseNonEmptyStepLabel(prodVals[0], prodVals[1]);
                }
                foreach (var kv in rec.Components)
                {
                    if (kv.Key.StartsWith("PRODUCT_DEFINITION_FORMATION", StringComparison.Ordinal) &&
                        kv.Value.Count >= 3 && kv.Value[2].Kind == "reference")
                    {
                        pdfToProduct[id] = kv.Value[2].Reference;
                    }
                }
                if (rec.Components.TryGetValue("PRODUCT_DEFINITION", out var pdVals) &&
                    pdVals.Count >= 3 && pdVals[2].Kind == "reference")
                {
                    pdToPdf[id] = pdVals[2].Reference;
                }
                if (rec.Components.TryGetValue("PRODUCT_DEFINITION_SHAPE", out var pdsVals) &&
                    pdsVals.Count >= 3 && pdsVals[2].Kind == "reference")
                {
                    pdsToDef[id] = pdsVals[2].Reference;
                }
                if (rec.Components.TryGetValue("REPRESENTATION_MAP", out var rmVals) &&
                    rmVals.Count >= 2 && rmVals[0].Kind == "reference" && rmVals[1].Kind == "reference")
                {
                    repMapById[id] = (rmVals[0].Reference, rmVals[1].Reference);
                }
                if ((rec.Components.TryGetValue("ADVANCED_BREP_SHAPE_REPRESENTATION", out var repVals) ||
                     rec.Components.TryGetValue("SHAPE_REPRESENTATION", out repVals)) &&
                    repVals.Count >= 3 && repVals[2].Kind == "reference" &&
                    contextScaleById.TryGetValue(repVals[2].Reference, out double sc))
                {
                    repScaleById[id] = sc;
                }
                if (rec.Components.TryGetValue("NEXT_ASSEMBLY_USAGE_OCCURRENCE", out var nauoVals))
                {
                    List<StepValue> relAttrs = nauoVals;
                    if (relAttrs.Count < 5 && rec.Components.TryGetValue("PRODUCT_DEFINITION_RELATIONSHIP", out var pdrVals))
                        relAttrs = pdrVals;
                    if (relAttrs.Count >= 5 && relAttrs[3].Kind == "reference" && relAttrs[4].Kind == "reference")
                    {
                        string occName = ChooseNonEmptyStepLabel(relAttrs[0], relAttrs[1]);
                        nauoList.Add((id, occName, relAttrs[3].Reference, relAttrs[4].Reference));
                    }
                }
                if (rec.Components.TryGetValue("CONTEXT_DEPENDENT_SHAPE_REPRESENTATION", out var cdsrVals) &&
                    cdsrVals.Count >= 2 && cdsrVals[0].Kind == "reference" && cdsrVals[1].Kind == "reference")
                {
                    cdsrRepRels.Add(cdsrVals[0].Reference);
                }
            }

            foreach (int id in orderedIds)
            {
                var rec = Records[id];
                if ((rec.Components.TryGetValue("ADVANCED_BREP_SHAPE_REPRESENTATION", out var srItemsVals) ||
                     rec.Components.TryGetValue("SHAPE_REPRESENTATION", out srItemsVals)) &&
                    srItemsVals.Count >= 2 && srItemsVals[1].Kind == "list")
                {
                    foreach (var item in srItemsVals[1].Items)
                    {
                        if (item.Kind == "reference" &&
                            Records.TryGetValue(item.Reference, out var miRec) &&
                            miRec.Components.TryGetValue("MAPPED_ITEM", out var miVals) &&
                            miVals.Count >= 3 && miVals[1].Kind == "reference" && miVals[2].Kind == "reference" &&
                            repMapById.TryGetValue(miVals[1].Reference, out var rm))
                        {
                            if (!mappedItemsByParentRep.TryGetValue(id, out var miList))
                                mappedItemsByParentRep[id] = miList = new List<(int, string, int, int, int)>(4);
                            string miName = miVals[0].Kind == "string" ? ChooseNonEmptyString(miVals[0].Text) : null;
                            miList.Add((item.Reference, miName, rm.OriginItemId, miVals[2].Reference, rm.MappedRepId));
                        }
                    }
                }

                if (rec.Components.TryGetValue("SHAPE_DEFINITION_REPRESENTATION", out var sdrVals) &&
                    sdrVals.Count >= 2 && sdrVals[0].Kind == "reference" && sdrVals[1].Kind == "reference")
                {
                    int defRef = sdrVals[0].Reference;
                    int targetDef = pdsToDef.TryGetValue(defRef, out int mappedDef) ? mappedDef : defRef;
                    if (!defToReps.TryGetValue(targetDef, out var list))
                    {
                        list = new List<int>(2);
                        defToReps[targetDef] = list;
                    }
                    if (!list.Contains(sdrVals[1].Reference))
                        list.Add(sdrVals[1].Reference);
                }

                if (rec.Components.TryGetValue("CONTEXT_DEPENDENT_SHAPE_REPRESENTATION", out var cdsrVals) &&
                    cdsrVals.Count >= 2 && cdsrVals[0].Kind == "reference" && cdsrVals[1].Kind == "reference")
                {
                    int repRelId = cdsrVals[0].Reference;
                    int pdsId = cdsrVals[1].Reference;
                    if (pdsToDef.TryGetValue(pdsId, out int nauoId) && Records.TryGetValue(repRelId, out var rrRec))
                    {
                        int transId = 0, rep1 = 0, rep2 = 0;
                        if (rrRec.Components.TryGetValue("REPRESENTATION_RELATIONSHIP_WITH_TRANSFORMATION", out var rrwtVals))
                        {
                            if (rrwtVals.Count >= 1 && rrwtVals[0].Kind == "reference")
                            {
                                transId = rrwtVals[0].Reference;
                            }
                            else if (rrwtVals.Count >= 5 && rrwtVals[2].Kind == "reference" && rrwtVals[3].Kind == "reference" && rrwtVals[4].Kind == "reference")
                            {
                                rep1 = rrwtVals[2].Reference;
                                rep2 = rrwtVals[3].Reference;
                                transId = rrwtVals[4].Reference;
                            }
                        }
                        if ((rrRec.Components.TryGetValue("REPRESENTATION_RELATIONSHIP", out var rrVals) ||
                             rrRec.Components.TryGetValue("SHAPE_REPRESENTATION_RELATIONSHIP", out rrVals)) &&
                            rrVals.Count >= 4 && rrVals[2].Kind == "reference" && rrVals[3].Kind == "reference")
                        {
                            rep1 = rrVals[2].Reference;
                            rep2 = rrVals[3].Reference;
                        }
                        if (transId > 0 || rep1 > 0 || rep2 > 0)
                            nauoPlacementById[nauoId] = (repRelId, transId, rep1, rep2);
                    }
                }
                else if (!cdsrRepRels.Contains(id) &&
                         !rec.Components.ContainsKey("REPRESENTATION_RELATIONSHIP_WITH_TRANSFORMATION") &&
                         (rec.Components.TryGetValue("SHAPE_REPRESENTATION_RELATIONSHIP", out var srrVals) ||
                          rec.Components.TryGetValue("REPRESENTATION_RELATIONSHIP", out srrVals)) &&
                         srrVals.Count >= 4 && srrVals[2].Kind == "reference" && srrVals[3].Kind == "reference")
                {
                    int r1 = srrVals[2].Reference;
                    int r2 = srrVals[3].Reference;
                    if (!nonCdsrSrrLinks.TryGetValue(r1, out var l1)) nonCdsrSrrLinks[r1] = l1 = new List<int>(2);
                    if (!l1.Contains(r2)) l1.Add(r2);
                    if (!nonCdsrSrrLinks.TryGetValue(r2, out var l2)) nonCdsrSrrLinks[r2] = l2 = new List<int>(2);
                    if (!l2.Contains(r1)) l2.Add(r1);
                }
            }

            HashSet<int> GetExpandedRepsForPd(int pdId)
            {
                var result = new HashSet<int>();
                if (!defToReps.TryGetValue(pdId, out var direct)) return result;
                var queue = new Queue<int>(direct);
                while (queue.Count > 0)
                {
                    int r = queue.Dequeue();
                    if (!result.Add(r)) continue;
                    if (nonCdsrSrrLinks.TryGetValue(r, out var neighbors))
                    {
                        foreach (int nb in neighbors)
                            if (!result.Contains(nb)) queue.Enqueue(nb);
                    }
                }
                return result;
            }

            List<(int SolidId, string RawName, int FaceCount, double RepScaleMm)> GetDirectSolidsForPd(int pdId)
            {
                var repSet = GetExpandedRepsForPd(pdId);
                var solids = new List<(int SolidId, string RawName, int FaceCount, double RepScaleMm)>();
                var seen = new HashSet<int>();
                foreach (int repId in repSet.OrderBy(r => r))
                {
                    if (!Records.TryGetValue(repId, out var repRec)) continue;
                    if (!repRec.Components.TryGetValue("ADVANCED_BREP_SHAPE_REPRESENTATION", out var vals) &&
                        !repRec.Components.TryGetValue("SHAPE_REPRESENTATION", out vals))
                        continue;
                    if (vals.Count < 2 || vals[1].Kind != "list") continue;
                    double repScale = repScaleById.TryGetValue(repId, out double rs) ? rs : LengthUnitToMm;
                    foreach (var item in vals[1].Items)
                    {
                        if (item.Kind != "reference") continue;
                        if (Records.TryGetValue(item.Reference, out var sRec) &&
                            TryReadManifoldSolidInfo(sRec, out string rName, out int fCount) &&
                            seen.Add(item.Reference))
                        {
                            solids.Add((item.Reference, rName, fCount, repScale));
                        }
                    }
                }
                return solids;
            }

            string GetProductLabelForPd(int pdId)
            {
                if (pdToPdf.TryGetValue(pdId, out int pdfId) &&
                    pdfToProduct.TryGetValue(pdfId, out int prodId) &&
                    productNameById.TryGetValue(prodId, out string pName) &&
                    !string.IsNullOrWhiteSpace(pName))
                {
                    return pName;
                }
                return "Part_" + pdId.ToString(CultureInfo.InvariantCulture);
            }

            StepAssemblyTransform ResolveNauoTransform(int nauoId, string nauoOccName, int relatingPd, int relatedPd, HashSet<int> consumedMappedItems, out StepAssemblyTransform occtLocalToParent)
            {
                if (nauoPlacementById.TryGetValue(nauoId, out var pl) &&
                    pl.TransId > 0 &&
                    Records.TryGetValue(pl.TransId, out var transRec))
                {
                    double scale1 = pl.Rep1 > 0 && repScaleById.TryGetValue(pl.Rep1, out double s1) ? s1 : LengthUnitToMm;
                    double scale2 = pl.Rep2 > 0 && repScaleById.TryGetValue(pl.Rep2, out double s2) ? s2 : LengthUnitToMm;

                    if (transRec.Components.TryGetValue("ITEM_DEFINED_TRANSFORMATION", out var idtVals) &&
                        idtVals.Count >= 4 && idtVals[2].Kind == "reference" && idtVals[3].Kind == "reference")
                    {
                        var childReps = GetExpandedRepsForPd(relatedPd);
                        var parentReps = GetExpandedRepsForPd(relatingPd);
                        bool rep1IsChild = childReps.Contains(pl.Rep1) || (!parentReps.Contains(pl.Rep1) && parentReps.Contains(pl.Rep2));

                        var tItem1 = ReadAxis2PlacementTransform(idtVals[2].Reference, scale1);
                        var tItem2 = ReadAxis2PlacementTransform(idtVals[3].Reference, scale2);
                        var idtResult = rep1IsChild
                            ? StepAssemblyTransform.Multiply(tItem2, tItem1.InverseRigid())
                            : StepAssemblyTransform.Multiply(tItem1, tItem2.InverseRigid());
                        occtLocalToParent = idtResult;
                        return idtResult;
                    }

                    if (transRec.Components.ContainsKey("CARTESIAN_TRANSFORMATION_OPERATOR_3D") ||
                        transRec.Components.ContainsKey("CARTESIAN_TRANSFORMATION_OPERATOR"))
                    {
                        var childReps = GetExpandedRepsForPd(relatedPd);
                        var parentReps = GetExpandedRepsForPd(relatingPd);
                        bool rep1IsChild = childReps.Contains(pl.Rep1) || (!parentReps.Contains(pl.Rep1) && parentReps.Contains(pl.Rep2));

                        // ISO 10303-43 §4.4.8: transformation_operator maps rep_1 (scale1) -> rep_2 (scale2),
                        // with local_origin in rep_2 units (scale2) and unit ratio scale2 / scale1.
                        // When rep_1 is parent and rep_2 is child (!rep1IsChild), child -> parent is the inverse operator!
                        double ratio1To2 = scale1 > 1e-18 ? scale2 / scale1 : 1.0;
                        var t1To2 = ReadCartesianTransformationOperator3D(transRec, scale2, ratio1To2, out var occt1To2);
                        if (rep1IsChild)
                        {
                            occtLocalToParent = occt1To2;
                            return t1To2;
                        }
                        occtLocalToParent = occt1To2.InverseRigid();
                        return t1To2.InverseRigid();
                    }
                }

                // Fallback: AP214/AP242 MAPPED_ITEM + REPRESENTATION_MAP occurrence placement inside parent representation
                if (mappedItemsByParentRep.Count > 0)
                {
                    var parentReps = GetExpandedRepsForPd(relatingPd);
                    var childReps = GetExpandedRepsForPd(relatedPd);
                    string wantedName = ChooseNonEmptyString(nauoOccName);

                    for (int pass = 0; pass < 2; pass++)
                    {
                        if (pass == 0 && string.IsNullOrEmpty(wantedName))
                            continue;

                        foreach (int pRepId in parentReps.OrderBy(r => r))
                        {
                            if (!mappedItemsByParentRep.TryGetValue(pRepId, out var miList))
                                continue;
                            for (int k = 0; k < miList.Count; k++)
                            {
                                var mi = miList[k];
                                if (consumedMappedItems.Contains(mi.MappedItemId) || !childReps.Contains(mi.MappedRepId))
                                    continue;
                                if (pass == 0 && !string.Equals(mi.OccName, wantedName, StringComparison.OrdinalIgnoreCase))
                                    continue;

                                consumedMappedItems.Add(mi.MappedItemId);
                                double parentScale = repScaleById.TryGetValue(pRepId, out double ps) ? ps : LengthUnitToMm;
                                double childScale = repScaleById.TryGetValue(mi.MappedRepId, out double cs) ? cs : parentScale;
                                return ResolveMappedItemLocalToParent(mi.OriginItemId, mi.TargetItemId, parentScale, childScale, out occtLocalToParent);
                            }
                        }
                    }
                }

                occtLocalToParent = StepAssemblyTransform.Identity;
                return StepAssemblyTransform.Identity;
            }

            var childPdSet = new HashSet<int>(nauoList.Select(n => n.RelatedPd));
            var childrenByParent = new Dictionary<int, List<(int Id, string OccName, int RelatingPd, int RelatedPd)>>();
            foreach (var n in nauoList.OrderBy(x => x.Id))
            {
                if (!childrenByParent.TryGetValue(n.RelatingPd, out var list))
                    childrenByParent[n.RelatingPd] = list = new List<(int, string, int, int)>();
                list.Add(n);
            }

            var allPdIds = pdToPdf.Keys.OrderBy(k => k).ToArray();
            var rootPdIds = allPdIds
                .Where(pd => !childPdSet.Contains(pd) && (childrenByParent.ContainsKey(pd) || GetDirectSolidsForPd(pd).Count > 0))
                .ToArray();

            if (nauoList.Count > 0 && rootPdIds.Length == 0)
                throw new CadException("InvalidStep", "Cyclic NEXT_ASSEMBLY_USAGE_OCCURRENCE graph has no root product definition.");

            // Also detect any disconnected cycle among NAUO parent/child nodes not reachable from roots
            var visitedCycleCheck = new Dictionary<int, int>(); // 1 = visiting, 2 = done
            void VerifyAcyclic(int pd)
            {
                if (visitedCycleCheck.TryGetValue(pd, out int st))
                {
                    if (st == 1) throw new CadException("InvalidStep", "Cyclic NEXT_ASSEMBLY_USAGE_OCCURRENCE graph detected at #" + pd);
                    return;
                }
                visitedCycleCheck[pd] = 1;
                if (childrenByParent.TryGetValue(pd, out var kids))
                {
                    foreach (var k in kids)
                        VerifyAcyclic(k.RelatedPd);
                }
                visitedCycleCheck[pd] = 2;
            }
            foreach (var n in nauoList)
                VerifyAcyclic(n.RelatingPd);

            var nodes = new List<StepSolidNode>();
            var activeStack = new HashSet<int>();

            void WalkPd(int pdId, string pathPrefix, string instanceLabel, StepAssemblyTransform worldTrsf, StepAssemblyTransform occtWorldTrsf)
            {
                if (!activeStack.Add(pdId))
                    throw new CadException("InvalidStep", "Cyclic NEXT_ASSEMBLY_USAGE_OCCURRENCE graph detected at #" + pdId);
                try
                {
                    string partName = SanitizeDisplayPartName(GetProductLabelForPd(pdId));
                    string currentPath = string.IsNullOrEmpty(pathPrefix)
                        ? (!string.IsNullOrEmpty(instanceLabel) ? instanceLabel : partName)
                        : pathPrefix + "/" + (!string.IsNullOrEmpty(instanceLabel) ? instanceLabel : partName);

                    var directSolids = GetDirectSolidsForPd(pdId);
                    for (int s = 0; s < directSolids.Count; s++)
                    {
                        var ds = directSolids[s];
                        string cleanPart = partName;
                        if (directSolids.Count > 1)
                        {
                            string solidLabel = ChooseNonEmptyString(ds.RawName);
                            cleanPart = !string.IsNullOrEmpty(solidLabel)
                                ? partName + "_" + SanitizeDisplayPartName(solidLabel)
                                : partName + "_solid" + (s + 1).ToString(CultureInfo.InvariantCulture);
                        }
                        string instTag = !string.IsNullOrEmpty(instanceLabel)
                            ? instanceLabel
                            : cleanPart + "-" + (nodes.Count + 1).ToString(CultureInfo.InvariantCulture);

                        nodes.Add(new StepSolidNode
                        {
                            SolidIndex = nodes.Count,
                            ManifoldSolidEntityId = ds.SolidId,
                            ProductDefinitionEntityId = pdId,
                            RawStepName = ds.RawName ?? string.Empty,
                            AssemblyPath = currentPath,
                            CleanPartName = cleanPart,
                            InstanceTag = instTag,
                            ExpectedFaceCount = ds.FaceCount,
                            WorldTransform = worldTrsf,
                            OcctWorldTransform = occtWorldTrsf,
                            LocalLengthScaleToMm = ds.RepScaleMm
                        });
                    }

                    if (childrenByParent.TryGetValue(pdId, out var childNauos))
                    {
                        var consumedMappedItems = new HashSet<int>();
                        foreach (var nauo in childNauos)
                        {
                            var localToParent = ResolveNauoTransform(nauo.Id, nauo.OccName, nauo.RelatingPd, nauo.RelatedPd, consumedMappedItems, out var occtLocalToParent);
                            var childWorld = StepAssemblyTransform.Multiply(worldTrsf, localToParent);
                            var childOcctWorld = StepAssemblyTransform.Multiply(occtWorldTrsf, occtLocalToParent);
                            string childProd = SanitizeDisplayPartName(GetProductLabelForPd(nauo.RelatedPd));
                            string occLabel = !string.IsNullOrWhiteSpace(nauo.OccName) &&
                                              !string.Equals(nauo.OccName, "NONE", StringComparison.OrdinalIgnoreCase) &&
                                              !string.Equals(nauo.OccName, "UNKNOWN", StringComparison.OrdinalIgnoreCase)
                                ? nauo.OccName.Trim()
                                : childProd;
                            WalkPd(nauo.RelatedPd, currentPath, occLabel, childWorld, childOcctWorld);
                        }
                    }
                }
                finally
                {
                    activeStack.Remove(pdId);
                }
            }

            foreach (int rootPd in rootPdIds)
            {
                string rootLabel = SanitizeDisplayPartName(GetProductLabelForPd(rootPd));
                WalkPd(rootPd, string.Empty, rootLabel, StepAssemblyTransform.Identity, StepAssemblyTransform.Identity);
            }

            if (nodes.Count == 0)
                return ExtractFlattenedSolidNodes(orderedIds, pdToPdf.Count, contextScaleById);

            return nodes;
        }

        private bool TryReadManifoldSolidInfo(StepRecord rec, out string rawName, out int faceCount)
        {
            rawName = string.Empty;
            faceCount = 0;
            if (!rec.Components.TryGetValue("MANIFOLD_SOLID_BREP", out var vals) &&
                !rec.Components.TryGetValue("BREP_WITH_VOIDS", out vals))
            {
                return false;
            }
            if (vals.Count > 0 && vals[0].Kind == "string")
                rawName = vals[0].Text ?? string.Empty;
            if (vals.Count > 1 && vals[1].Kind == "reference" &&
                Records.TryGetValue(vals[1].Reference, out var shellRec) &&
                (shellRec.Components.TryGetValue("CLOSED_SHELL", out var sVals) ||
                 shellRec.Components.TryGetValue("ORIENTED_CLOSED_SHELL", out sVals)) &&
                sVals.Count > 1 && sVals[1].Kind == "list")
            {
                faceCount = sVals[1].Items.Count;
            }
            if (rec.Components.TryGetValue("BREP_WITH_VOIDS", out var voidVals) &&
                voidVals.Count > 2 && voidVals[2].Kind == "list")
            {
                foreach (var vItem in voidVals[2].Items)
                {
                    if (vItem.Kind == "reference" &&
                        Records.TryGetValue(vItem.Reference, out var vRec) &&
                        (vRec.Components.TryGetValue("ORIENTED_CLOSED_SHELL", out var ocVals) ||
                         vRec.Components.TryGetValue("CLOSED_SHELL", out ocVals)))
                    {
                        if (ocVals.Count > 2 && ocVals[2].Kind == "reference" &&
                            Records.TryGetValue(ocVals[2].Reference, out var innerShell) &&
                            innerShell.Components.TryGetValue("CLOSED_SHELL", out var innerVals) &&
                            innerVals.Count > 1 && innerVals[1].Kind == "list")
                        {
                            faceCount += innerVals[1].Items.Count;
                        }
                        else if (ocVals.Count > 1 && ocVals[1].Kind == "list")
                        {
                            faceCount += ocVals[1].Items.Count;
                        }
                    }
                }
            }
            return true;
        }

        private StepAssemblyTransform ReadAxis2PlacementTransform(int entityId, double lengthScaleToMm)
        {
            if (!Records.TryGetValue(entityId, out var rec) ||
                !rec.Components.TryGetValue("AXIS2_PLACEMENT_3D", out var vals) ||
                vals.Count < 2 || vals[1].Kind != "reference")
            {
                return StepAssemblyTransform.Identity;
            }

            var (tx, ty, tz) = ReadCartesianPoint(vals[1].Reference, lengthScaleToMm);
            var (zx, zy, zz) = (vals.Count >= 3 && vals[2].Kind == "reference")
                ? ReadUnitDirection(vals[2].Reference, 0, 0, 1)
                : (0.0, 0.0, 1.0);

            double rx, ry, rz;
            if (vals.Count >= 4 && vals[3].Kind == "reference")
            {
                (rx, ry, rz) = ReadUnitDirection(vals[3].Reference, 1, 0, 0);
            }
            else
            {
                (rx, ry, rz) = Math.Abs(zz) < 0.9 ? (1.0, 0.0, 0.0) : (0.0, 1.0, 0.0);
            }

            // Gram-Schmidt orthogonalization: xHat = normalize(r - (r·z)*z), yHat = zHat × xHat
            double dotRZ = rx * zx + ry * zy + rz * zz;
            double xx = rx - dotRZ * zx;
            double xy = ry - dotRZ * zy;
            double xz = rz - dotRZ * zz;
            double xLen = Math.Sqrt(xx * xx + xy * xy + xz * xz);
            if (xLen <= 1e-12)
            {
                var (fx, fy, fz) = Math.Abs(zz) < 0.9 ? (1.0, 0.0, 0.0) : (0.0, 1.0, 0.0);
                double d2 = fx * zx + fy * zy + fz * zz;
                xx = fx - d2 * zx; xy = fy - d2 * zy; xz = fz - d2 * zz;
                xLen = Math.Sqrt(xx * xx + xy * xy + xz * xz);
            }
            xx /= xLen; xy /= xLen; xz /= xLen;

            double yx = zy * xz - zz * xy;
            double yy = zz * xx - zx * xz;
            double yz = zx * xy - zy * xx;

            // Columns of R are [xHat, yHat, zHat]
            return new StepAssemblyTransform(
                xx, yx, zx,
                xy, yy, zy,
                xz, yz, zz,
                tx, ty, tz);
        }

        private StepAssemblyTransform ReadCartesianTransformationOperator3D(
            StepRecord rec,
            double lengthScaleToMm,
            double unitScaleFactor,
            out StepAssemblyTransform occtRightHandedTransform)
        {
            occtRightHandedTransform = StepAssemblyTransform.Identity;
            if (rec == null)
                return StepAssemblyTransform.Identity;

            int axis1Ref = 0, axis2Ref = 0, originRef = 0, axis3Ref = 0;
            double scale = 1.0;

            if (rec.Components.TryGetValue("CARTESIAN_TRANSFORMATION_OPERATOR", out var baseVals))
            {
                // External (complex entity) Part 21 mapping:
                // CARTESIAN_TRANSFORMATION_OPERATOR(axis1, axis2, local_origin, scale) + optional CARTESIAN_TRANSFORMATION_OPERATOR_3D(axis3)
                int originIdx = FindCartesianPointParamIndex(baseVals);
                if (originIdx >= 0)
                {
                    originRef = baseVals[originIdx].Reference;
                    if (originIdx - 2 >= 0 && baseVals[originIdx - 2].Kind == "reference")
                        axis1Ref = baseVals[originIdx - 2].Reference;
                    if (originIdx - 1 >= 0 && baseVals[originIdx - 1].Kind == "reference")
                        axis2Ref = baseVals[originIdx - 1].Reference;
                    if (originIdx + 1 < baseVals.Count && baseVals[originIdx + 1].Kind == "number")
                        scale = baseVals[originIdx + 1].Number;
                }
                if (rec.Components.TryGetValue("CARTESIAN_TRANSFORMATION_OPERATOR_3D", out var sub3dVals) &&
                    sub3dVals.Count >= 1 && sub3dVals[sub3dVals.Count - 1].Kind == "reference")
                {
                    axis3Ref = sub3dVals[sub3dVals.Count - 1].Reference;
                }
            }
            else if (rec.Components.TryGetValue("CARTESIAN_TRANSFORMATION_OPERATOR_3D", out var vals))
            {
                // Internal Part 21 mapping: leading label/text attributes ('name', optional 'description') precede (axis1, axis2, local_origin, scale, axis3).
                int originIdx = FindCartesianPointParamIndex(vals);
                if (originIdx >= 0)
                {
                    originRef = vals[originIdx].Reference;
                    if (originIdx - 2 >= 0 && vals[originIdx - 2].Kind == "reference")
                        axis1Ref = vals[originIdx - 2].Reference;
                    if (originIdx - 1 >= 0 && vals[originIdx - 1].Kind == "reference")
                        axis2Ref = vals[originIdx - 1].Reference;
                    if (originIdx + 1 < vals.Count && vals[originIdx + 1].Kind == "number")
                        scale = vals[originIdx + 1].Number;
                    if (originIdx + 2 < vals.Count && vals[originIdx + 2].Kind == "reference")
                        axis3Ref = vals[originIdx + 2].Reference;
                }
            }

            if (originRef <= 0)
                return StepAssemblyTransform.Identity;
            if (!double.IsFinite(scale) || Math.Abs(scale) <= 1e-12)
                scale = 1.0;
            if (!double.IsFinite(unitScaleFactor) || Math.Abs(unitScaleFactor) <= 1e-12)
                unitScaleFactor = 1.0;
            double effectiveScale = scale * unitScaleFactor;

            var (tx, ty, tz) = ReadCartesianPoint(originRef, lengthScaleToMm);
            var (u1x, u1y, u1z) = axis1Ref > 0 ? ReadUnitDirection(axis1Ref, 1, 0, 0) : (1.0, 0.0, 0.0);
            var (raw2x, raw2y, raw2z) = axis2Ref > 0
                ? ReadUnitDirection(axis2Ref, 0, 1, 0)
                : (Math.Abs(u1y) < 0.9 ? (0.0, 1.0, 0.0) : (0.0, 0.0, 1.0));

            // ISO 10303-42 base_axis(3, axis1, axis2, axis3) Gram-Schmidt orthogonalization (preserves left-handed mirror when axis3 opposes u1 x u2)
            double dot21 = raw2x * u1x + raw2y * u1y + raw2z * u1z;
            double u2x = raw2x - dot21 * u1x;
            double u2y = raw2y - dot21 * u1y;
            double u2z = raw2z - dot21 * u1z;
            double u2Len = Math.Sqrt(u2x * u2x + u2y * u2y + u2z * u2z);
            if (u2Len <= 1e-12)
            {
                var (fbx, fby, fbz) = Math.Abs(u1y) < 0.9 ? (0.0, 1.0, 0.0) : (0.0, 0.0, 1.0);
                double dFb = fbx * u1x + fby * u1y + fbz * u1z;
                u2x = fbx - dFb * u1x; u2y = fby - dFb * u1y; u2z = fbz - dFb * u1z;
                u2Len = Math.Sqrt(u2x * u2x + u2y * u2y + u2z * u2z);
            }
            u2x /= u2Len; u2y /= u2Len; u2z /= u2Len;

            double cx = u1y * u2z - u1z * u2y;
            double cy = u1z * u2x - u1x * u2z;
            double cz = u1x * u2y - u1y * u2x;

            double sgn = 1.0;
            double u3x = cx, u3y = cy, u3z = cz;
            if (axis3Ref > 0)
            {
                var (raw3x, raw3y, raw3z) = ReadUnitDirection(axis3Ref, cx, cy, cz);
                sgn = (raw3x * cx + raw3y * cy + raw3z * cz) < 0.0 ? -1.0 : 1.0;
                u3x = cx * sgn; u3y = cy * sgn; u3z = cz * sgn;
            }

            // OCCT StepToTopoDS_MakeTransformed constructs right-handed gp_Ax3(Origin, Z=u3, X=u1) -> Y_occt = u3 x u1 = sgn * u2
            double occt2x = u2x * sgn, occt2y = u2y * sgn, occt2z = u2z * sgn;
            occtRightHandedTransform = new StepAssemblyTransform(
                u1x * effectiveScale, occt2x * effectiveScale, u3x * effectiveScale,
                u1y * effectiveScale, occt2y * effectiveScale, u3y * effectiveScale,
                u1z * effectiveScale, occt2z * effectiveScale, u3z * effectiveScale,
                tx, ty, tz);

            return new StepAssemblyTransform(
                u1x * effectiveScale, u2x * effectiveScale, u3x * effectiveScale,
                u1y * effectiveScale, u2y * effectiveScale, u3y * effectiveScale,
                u1z * effectiveScale, u2z * effectiveScale, u3z * effectiveScale,
                tx, ty, tz);
        }

        internal bool TryComputeManifoldSolidLocalCentroidMm(
            int solidEntityId,
            double lengthScaleToMm,
            out (double X, double Y, double Z) centroid)
        {
            centroid = default;
            if (!Records.TryGetValue(solidEntityId, out var solidRec))
                return false;
            if (!solidRec.Components.TryGetValue("MANIFOLD_SOLID_BREP", out var sVals) &&
                !solidRec.Components.TryGetValue("BREP_WITH_VOIDS", out sVals))
                return false;

            double scale = double.IsFinite(lengthScaleToMm) && lengthScaleToMm > 0 ? lengthScaleToMm : LengthUnitToMm;
            var shellIds = new List<int>(2);
            if (sVals.Count > 1 && sVals[1].Kind == "reference")
                shellIds.Add(sVals[1].Reference);
            if (solidRec.Components.TryGetValue("BREP_WITH_VOIDS", out var voidVals) && voidVals.Count > 2 && voidVals[2].Kind == "list")
            {
                foreach (var vItem in voidVals[2].Items)
                {
                    if (vItem.Kind == "reference")
                        shellIds.Add(vItem.Reference);
                }
            }

            var seenVertices = new HashSet<int>();
            var seenPoints = new HashSet<int>();
            double sx = 0.0, sy = 0.0, sz = 0.0;
            int n = 0;

            void AddVertexEntity(int vertexId)
            {
                if (!seenVertices.Add(vertexId) || !Records.TryGetValue(vertexId, out var vRec))
                    return;
                if (vRec.Components.TryGetValue("VERTEX_POINT", out var vVals) && vVals.Count >= 2 && vVals[1].Kind == "reference")
                {
                    var (px, py, pz) = ReadCartesianPoint(vVals[1].Reference, scale);
                    sx += px; sy += py; sz += pz;
                    n++;
                }
            }

            foreach (int rawShellId in shellIds)
            {
                if (!Records.TryGetValue(rawShellId, out var shellRec))
                    continue;
                if (shellRec.Components.TryGetValue("ORIENTED_CLOSED_SHELL", out var ocsVals) &&
                    ocsVals.Count > 2 && ocsVals[2].Kind == "reference" &&
                    Records.TryGetValue(ocsVals[2].Reference, out var innerShellRec))
                {
                    shellRec = innerShellRec;
                }
                if ((!shellRec.Components.TryGetValue("CLOSED_SHELL", out var csVals) &&
                     !shellRec.Components.TryGetValue("ORIENTED_CLOSED_SHELL", out csVals)) ||
                    csVals.Count < 2 || csVals[1].Kind != "list")
                    continue;

                foreach (var fItem in csVals[1].Items)
                {
                    if (fItem.Kind != "reference" || !Records.TryGetValue(fItem.Reference, out var fRec))
                        continue;
                    if ((!fRec.Components.TryGetValue("ADVANCED_FACE", out var fVals) &&
                         !fRec.Components.TryGetValue("FACE_SURFACE", out fVals) &&
                         !fRec.Components.TryGetValue("FACE", out fVals)) ||
                        fVals.Count < 2 || fVals[1].Kind != "list")
                        continue;

                    foreach (var bItem in fVals[1].Items)
                    {
                        if (bItem.Kind != "reference" || !Records.TryGetValue(bItem.Reference, out var bRec))
                            continue;
                        if ((!bRec.Components.TryGetValue("FACE_OUTER_BOUND", out var bVals) &&
                             !bRec.Components.TryGetValue("FACE_BOUND", out bVals)) ||
                            bVals.Count < 2 || bVals[1].Kind != "reference" ||
                            !Records.TryGetValue(bVals[1].Reference, out var loopRec))
                            continue;

                        if (loopRec.Components.TryGetValue("EDGE_LOOP", out var elVals) && elVals.Count >= 2 && elVals[1].Kind == "list")
                        {
                            foreach (var oeItem in elVals[1].Items)
                            {
                                if (oeItem.Kind != "reference" || !Records.TryGetValue(oeItem.Reference, out var oeRec))
                                    continue;
                                int ecId = 0;
                                if (oeRec.Components.TryGetValue("ORIENTED_EDGE", out var oeVals))
                                {
                                    for (int k = 0; k < oeVals.Count; k++)
                                    {
                                        if (oeVals[k].Kind == "reference" && Records.TryGetValue(oeVals[k].Reference, out var candEc) && candEc.Components.ContainsKey("EDGE_CURVE"))
                                        {
                                            ecId = oeVals[k].Reference;
                                            break;
                                        }
                                    }
                                }
                                else if (oeRec.Components.ContainsKey("EDGE_CURVE"))
                                {
                                    ecId = oeItem.Reference;
                                }

                                if (ecId > 0 && Records.TryGetValue(ecId, out var ecRec) &&
                                    ecRec.Components.TryGetValue("EDGE_CURVE", out var ecVals) && ecVals.Count >= 3)
                                {
                                    if (ecVals[1].Kind == "reference") AddVertexEntity(ecVals[1].Reference);
                                    if (ecVals[2].Kind == "reference") AddVertexEntity(ecVals[2].Reference);
                                }
                            }
                        }
                        else if (loopRec.Components.TryGetValue("VERTEX_LOOP", out var vlVals) && vlVals.Count >= 2 && vlVals[1].Kind == "reference")
                        {
                            AddVertexEntity(vlVals[1].Reference);
                        }
                        else if (loopRec.Components.TryGetValue("POLY_LOOP", out var plVals) && plVals.Count >= 2 && plVals[1].Kind == "list")
                        {
                            foreach (var cpItem in plVals[1].Items)
                            {
                                if (cpItem.Kind == "reference" && seenPoints.Add(cpItem.Reference))
                                {
                                    var (px, py, pz) = ReadCartesianPoint(cpItem.Reference, scale);
                                    sx += px; sy += py; sz += pz;
                                    n++;
                                }
                            }
                        }
                    }
                }
            }

            if (n <= 0)
                return false;
            centroid = (sx / n, sy / n, sz / n);
            return true;
        }

        private int FindCartesianPointParamIndex(List<StepValue> vals)
        {
            if (vals == null) return -1;
            for (int i = 0; i < vals.Count; i++)
            {
                if (vals[i].Kind == "reference" &&
                    Records.TryGetValue(vals[i].Reference, out var r) &&
                    r.Components.ContainsKey("CARTESIAN_POINT"))
                {
                    return i;
                }
            }
            return -1;
        }

        private (double X, double Y, double Z) ReadCartesianPoint(int id, double scale)
        {
            if (Records.TryGetValue(id, out var rec) &&
                rec.Components.TryGetValue("CARTESIAN_POINT", out var vals) &&
                vals.Count >= 2 && vals[1].Kind == "list" && vals[1].Items.Count >= 3)
            {
                return (
                    vals[1].Items[0].Number * scale,
                    vals[1].Items[1].Number * scale,
                    vals[1].Items[2].Number * scale);
            }
            return (0.0, 0.0, 0.0);
        }

        private (double X, double Y, double Z) ReadUnitDirection(int id, double defX, double defY, double defZ)
        {
            if (Records.TryGetValue(id, out var rec) &&
                rec.Components.TryGetValue("DIRECTION", out var vals) &&
                vals.Count >= 2 && vals[1].Kind == "list" && vals[1].Items.Count >= 3)
            {
                double x = vals[1].Items[0].Number;
                double y = vals[1].Items[1].Number;
                double z = vals[1].Items[2].Number;
                double len = Math.Sqrt(x * x + y * y + z * z);
                if (len > 1e-12) return (x / len, y / len, z / len);
            }
            return (defX, defY, defZ);
        }

        private static string ChooseNonEmptyStepLabel(StepValue first, StepValue second)
        {
            string a = first.Kind == "string" ? ChooseNonEmptyString(first.Text) : null;
            if (!string.IsNullOrEmpty(a)) return a;
            string b = second.Kind == "string" ? ChooseNonEmptyString(second.Text) : null;
            return b ?? string.Empty;
        }

        private static string ChooseNonEmptyString(string s)
        {
            if (string.IsNullOrWhiteSpace(s)) return null;
            string t = s.Trim();
            if (string.Equals(t, "NONE", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(t, "UNKNOWN", StringComparison.OrdinalIgnoreCase))
                return null;
            return t;
        }

        private static string ExtractPartStemBeforeSolidSuffix(string rawStepName)
        {
            string raw = ChooseNonEmptyString(rawStepName);
            if (string.IsNullOrEmpty(raw)) return null;
            int slash = Math.Max(raw.LastIndexOf('/'), raw.LastIndexOf('\\'));
            string leaf = slash >= 0 ? raw.Substring(slash + 1).Trim() : raw;
            if (TryStripTrailingIndexedToken(leaf, "-solid", out string beforeSolid, out _) ||
                TryStripTrailingIndexedToken(leaf, "-body", out beforeSolid, out _))
            {
                return raw.Substring(0, slash + 1) + beforeSolid;
            }
            return null;
        }

        internal static void ParseStepSolidName(
            string rawStepName,
            string singleProductFallback,
            int zeroBasedIndex,
            bool preserveSolidBodySuffix,
            out string assemblyPath,
            out string cleanPartName,
            out string instanceTag)
        {
            string fallback = "Body_" + (zeroBasedIndex + 1).ToString("D3", CultureInfo.InvariantCulture);
            string raw = ChooseNonEmptyString(rawStepName) ?? ChooseNonEmptyString(singleProductFallback);
            if (string.IsNullOrEmpty(raw))
            {
                assemblyPath = fallback;
                cleanPartName = fallback;
                instanceTag = fallback;
                return;
            }

            string normalized = raw.Replace('\\', '/').Trim('/');
            assemblyPath = string.IsNullOrWhiteSpace(normalized) ? fallback : normalized;
            int slashIdx = assemblyPath.LastIndexOf('/');
            string leaf = slashIdx >= 0 ? assemblyPath.Substring(slashIdx + 1).Trim() : assemblyPath;
            if (string.IsNullOrEmpty(leaf) || string.Equals(leaf, "NONE", StringComparison.OrdinalIgnoreCase))
            {
                cleanPartName = fallback;
                instanceTag = fallback;
                return;
            }

            instanceTag = leaf;
            string work = leaf;
            string solidSuffix = string.Empty;
            if (TryStripTrailingIndexedToken(work, "-solid", out string withoutSolid, out int solidNum) ||
                TryStripTrailingIndexedToken(work, "-body", out withoutSolid, out solidNum))
            {
                work = withoutSolid;
                if (preserveSolidBodySuffix)
                    solidSuffix = "_solid" + solidNum.ToString(CultureInfo.InvariantCulture);
            }

            if (TryStripTrailingDashDigits(work, out string withoutInstance))
            {
                work = withoutInstance;
            }

            cleanPartName = SanitizeDisplayPartName(work + solidSuffix);
            if (string.IsNullOrWhiteSpace(cleanPartName))
                cleanPartName = fallback;
        }

        private static bool TryStripTrailingIndexedToken(string input, string tokenPrefix, out string stripped, out int number)
        {
            stripped = null;
            number = 0;
            int idx = input.LastIndexOf(tokenPrefix, StringComparison.OrdinalIgnoreCase);
            if (idx <= 0) return false;
            string tail = input.Substring(idx + tokenPrefix.Length);
            if (tail.Length == 0 || !tail.All(c => c >= '0' && c <= '9')) return false;
            if (!int.TryParse(tail, NumberStyles.None, CultureInfo.InvariantCulture, out number)) return false;
            stripped = input.Substring(0, idx).Trim();
            return stripped.Length > 0;
        }

        private static bool TryStripTrailingDashDigits(string input, out string stripped)
        {
            stripped = null;
            int dash = input.LastIndexOf('-');
            if (dash <= 0 || dash >= input.Length - 1) return false;
            string tail = input.Substring(dash + 1);
            if (!tail.All(c => c >= '0' && c <= '9')) return false;
            stripped = input.Substring(0, dash).Trim();
            return stripped.Length > 0;
        }

        private static string SanitizeDisplayPartName(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return string.Empty;
            return name.Trim();
        }

        private double UnitScale(int id, HashSet<int> visiting)
        {
            if (!visiting.Add(id) || !Records.TryGetValue(id, out var record)) throw new CadException("UnsupportedUnits", "Cyclic/missing unit definition.");
            if (record.Components.TryGetValue("SI_UNIT", out var si))
            {
                if (si.Count != 2 || si[1].Text != "METRE") throw new CadException("UnsupportedUnits", "Expected a metre-based length unit.");
                var prefix = si[0].Kind == "$" ? "" : si[0].Text;
                var factors = new Dictionary<string, double> { { "", 1000 }, { "MILLI", 1 }, { "CENTI", 10 }, { "DECI", 100 }, { "MICRO", 0.001 }, { "KILO", 1000000 } };
                if (!factors.TryGetValue(prefix, out var scale)) throw new CadException("UnsupportedUnits", "Unsupported SI prefix " + prefix);
                return scale;
            }
            if (record.Components.TryGetValue("CONVERSION_BASED_UNIT", out var conversion) && conversion.Count == 2 && Records.TryGetValue(conversion[1].Reference, out var measure))
            {
                var values = measure.Components.Values.FirstOrDefault(x => x.Count == 2 && x[1].Kind == "reference");
                if (values != null)
                {
                    var value = values[0].Kind == "typed" && values[0].Items.Count == 1 ? values[0].Items[0] : values[0];
                    return value.Number * UnitScale(values[1].Reference, visiting);
                }
            }
            throw new CadException("UnsupportedUnits", "Unsupported length unit record #" + id);
        }

        private sealed class Parser
        {
            private readonly string text;
            private readonly int maxRecords;
            private int position;
            private string token;
            private string value;
            private int refNumber;
            private double parsedNumber;
            private readonly List<int> references = new List<int>(4096);
            private readonly StringBuilder stringBuilder = new StringBuilder(64);
            private readonly Dictionary<int, List<string>> namePool = new Dictionary<int, List<string>>(128);

            internal Parser(string source, int maxRecords = DefaultMaxRecords)
            {
                text = source ?? throw new ArgumentNullException(nameof(source));
                this.maxRecords = maxRecords;
                if (text.Length > 256 * 1024 * 1024) throw new CadException("InputTooLarge", "STEP preflight limit is256Mi characters.");
                Next();
            }

            internal StepDocument Document()
            {
                var result = new StepDocument();
                TakeName("ISO-10303-21"); Take(";"); TakeName("HEADER"); Take(";");
                var headers = new Dictionary<string, List<StepValue>>(8, StringComparer.Ordinal);
                while (!(token == "name" && value == "ENDSEC"))
                {
                    var name = Name();
                    if (!headers.TryAdd(name, Values(0))) Fail("Duplicate header record");
                    Take(";");
                }
                TakeName("ENDSEC"); Take(";");
                if (!headers.TryGetValue("FILE_SCHEMA", out var schema) || schema.Count != 1 || schema[0].Items.Count != 1 || schema[0].Items[0].Kind != "string") Fail("Expected one FILE_SCHEMA");
                result.Schema = schema[0].Items[0].Text;
                if (!headers.TryGetValue("FILE_DESCRIPTION", out var description) || description.Count != 2 || description[1].Kind != "string" || !headers.ContainsKey("FILE_NAME")) Fail("Missing mandatory header record");
                result.ImplementationLevel = description[1].Text;
                if (result.ImplementationLevel != "1" && result.ImplementationLevel != "2;1") throw new CadException("UnsupportedStepEncoding", "Unsupported Part21 implementation level " + result.ImplementationLevel);
                TakeName("DATA"); Take(";");
                while (token == "reference")
                {
                    var id = refNumber; Next(); Take("=");
                    var record = new StepRecord { Id = id };
                    if (token == "(")
                    {
                        Take("(");
                        do { var name = Name(); if (!record.Components.TryAdd(name, Values(0))) Fail("Duplicate complex component"); } while (token == "name");
                        Take(")");
                    }
                    else { var name = Name(); record.Components.Add(name, Values(0)); }
                    Take(";");
                    if (id < 1 || !result.Records.TryAdd(id, record) || result.Records.Count > maxRecords) Fail("Invalid/duplicate entity ID or entity limit exceeded");
                }
                TakeName("ENDSEC"); Take(";"); TakeName("END-ISO-10303-21"); Take(";");
                if (token != "eof") Fail("Unexpected content after STEP end");
                for (int i = 0; i < references.Count; i++)
                {
                    if (!result.Records.ContainsKey(references[i]))
                        Fail("Dangling DATA reference");
                }
                return result;
            }

            private List<StepValue> Values(int depth)
            {
                if (depth > 128) Fail("Nesting limit exceeded");
                Take("("); var values = new List<StepValue>(4);
                if (token != ")")
                    while (true) { values.Add(Value(depth + 1)); if (token != ",") break; Take(","); }
                Take(")"); return values;
            }

            private StepValue Value(int depth)
            {
                if (token == "(") return new StepValue { Kind = "list", Items = Values(depth) };
                if (token == "reference")
                {
                    var id = refNumber;
                    references.Add(id);
                    Next();
                    return new StepValue { Kind = "reference", Reference = id };
                }
                if (token == "name")
                {
                    var name = Name();
                    return new StepValue { Kind = "typed", Text = name, Items = Values(depth) };
                }
                if (token == "number")
                {
                    var num = parsedNumber;
                    var raw = value;
                    Next();
                    return new StepValue { Kind = "number", Text = raw, ParsedNumber = num, HasParsedNumber = true };
                }
                var item = new StepValue { Kind = token, Text = value };
                if (token == "string" || token == "enum" || token == "$" || token == "*" || token == "binary") Next();
                else Fail("Expected a parameter");
                return item;
            }

            private string Name() { if (token != "name") Fail("Expected record name"); var name = value; Next(); return name; }
            private void TakeName(string expected) { if (token != "name" || value != expected) Fail("Expected " + expected); Next(); }
            private void Take(string expected) { if (token != expected) Fail("Expected " + expected); Next(); }
            private void Fail(string message) { throw new CadException("InvalidStep", message + " near character " + position.ToString(CultureInfo.InvariantCulture)); }

            private string InternUpperName(int start, int length, bool hasLower)
            {
                if (hasLower)
                    return text.Substring(start, length).ToUpperInvariant();
                var span = text.AsSpan(start, length);
                int hash = string.GetHashCode(span, StringComparison.Ordinal);
                if (namePool.TryGetValue(hash, out var bucket))
                {
                    for (int i = 0; i < bucket.Count; i++)
                    {
                        if (span.SequenceEqual(bucket[i].AsSpan()))
                            return bucket[i];
                    }
                    var created = new string(span);
                    if (bucket.Count < 8) bucket.Add(created);
                    return created;
                }
                var str = new string(span);
                if (namePool.Count < 512)
                    namePool[hash] = new List<string>(2) { str };
                return str;
            }

            private void Next()
            {
                string src = text;
                int len = src.Length;
                while (true)
                {
                    while (position < len)
                    {
                        char ws = src[position];
                        if (ws <= ' ' || char.IsWhiteSpace(ws) || ws == '\ufeff') position++;
                        else break;
                    }
                    if (position + 1 < len && src[position] == '/' && src[position + 1] == '*')
                    {
                        var end = src.IndexOf("*/", position + 2, StringComparison.Ordinal);
                        if (end < 0) Fail("Unterminated comment"); position = end + 2; continue;
                    }
                    break;
                }
                if (position >= len) { token = "eof"; value = ""; return; }
                char current = src[position++];
                switch (current)
                {
                    case '(': token = "("; value = "("; return;
                    case ')': token = ")"; value = ")"; return;
                    case ',': token = ","; value = ","; return;
                    case ';': token = ";"; value = ";"; return;
                    case '=': token = "="; value = "="; return;
                    case '$': token = "$"; value = "$"; return;
                    case '*': token = "*"; value = "*"; return;
                }
                if (current == '\'' || current == '"')
                {
                    int start = position;
                    int scan = start;
                    bool hasEscapedQuote = false;
                    while (true)
                    {
                        if (scan >= len) Fail("Unterminated string");
                        char next = src[scan++];
                        if (next == current)
                        {
                            if (current == '\'' && scan < len && src[scan] == current)
                            {
                                hasEscapedQuote = true;
                                scan++;
                                continue;
                            }
                            break;
                        }
                    }
                    int contentLen = (scan - 1) - start;
                    position = scan;
                    token = current == '\'' ? "string" : "binary";
                    if (!hasEscapedQuote)
                    {
                        value = contentLen == 0 ? string.Empty : (contentLen == 4 && src.AsSpan(start, 4).SequenceEqual("NONE".AsSpan()) ? "NONE" : src.Substring(start, contentLen));
                        return;
                    }
                    stringBuilder.Clear();
                    for (int k = start; k < scan - 1; k++)
                    {
                        char ch = src[k];
                        if (ch == '\'' && k + 1 < scan - 1 && src[k + 1] == '\'') k++;
                        stringBuilder.Append(ch);
                    }
                    value = stringBuilder.ToString();
                    return;
                }
                if (current == '#')
                {
                    int start = position;
                    long acc = 0;
                    while (position < len)
                    {
                        char d = src[position];
                        if ((uint)(d - '0') <= 9u)
                        {
                            acc = acc * 10 + (d - '0');
                            if (acc > int.MaxValue) Fail("Reference number overflow");
                            position++;
                        }
                        else if (char.IsDigit(d))
                        {
                            acc = -1;
                            position++;
                            while (position < len && char.IsDigit(src[position])) position++;
                            break;
                        }
                        else break;
                    }
                    if (start == position) Fail("Missing reference number");
                    refNumber = acc >= 0 ? (int)acc : int.Parse(src.AsSpan(start, position - start), NumberStyles.None, CultureInfo.InvariantCulture);
                    token = "reference";
                    value = null;
                    return;
                }
                if ((uint)(current - 'A') <= 25u || (uint)(current - 'a') <= 25u || current == '_' || char.IsLetter(current))
                {
                    int start = position - 1;
                    bool hasLower = (uint)(current - 'a') <= 25u || (current > 127 && char.IsLower(current));
                    while (position < len)
                    {
                        char c = src[position];
                        if ((uint)(c - 'A') <= 25u || (uint)(c - '0') <= 9u || c == '_' || c == '-')
                        {
                            position++;
                        }
                        else if ((uint)(c - 'a') <= 25u)
                        {
                            hasLower = true;
                            position++;
                        }
                        else if (c > 127 && char.IsLetterOrDigit(c))
                        {
                            hasLower = true;
                            position++;
                        }
                        else break;
                    }
                    token = "name";
                    value = InternUpperName(start, position - start, hasLower);
                    return;
                }
                if (current == '.' && position < len && (char.IsLetter(src[position]) || src[position] == '_'))
                {
                    int start = position;
                    bool hasLower = false;
                    while (position < len)
                    {
                        char c = src[position];
                        if ((uint)(c - 'A') <= 25u || (uint)(c - '0') <= 9u || c == '_') position++;
                        else if ((uint)(c - 'a') <= 25u || (c > 127 && char.IsLetterOrDigit(c))) { hasLower = true; position++; }
                        else break;
                    }
                    int enumLen = position - start;
                    if (position >= len || src[position++] != '.') Fail("Unterminated enumeration");
                    token = "enum";
                    if (enumLen == 1 && !hasLower)
                    {
                        char ec = src[start];
                        value = ec == 'T' ? "T" : (ec == 'F' ? "F" : InternUpperName(start, 1, false));
                    }
                    else
                    {
                        value = InternUpperName(start, enumLen, hasLower);
                    }
                    return;
                }
                if ((uint)(current - '0') <= 9u || current == '+' || current == '-' || current == '.' || char.IsDigit(current))
                {
                    int start = position - 1;
                    bool hasFortranD = false;
                    while (position < len)
                    {
                        char c = src[position];
                        if ((uint)(c - '0') <= 9u || c == '.' || c == 'E' || c == 'e' || c == '+' || c == '-')
                        {
                            position++;
                        }
                        else if (c == 'D' || c == 'd')
                        {
                            hasFortranD = true;
                            position++;
                        }
                        else if (c > 127 && char.IsDigit(c))
                        {
                            position++;
                        }
                        else break;
                    }
                    int numLen = position - start;
                    double number;
                    if (!hasFortranD)
                    {
                        var span = src.AsSpan(start, numLen);
                        if (!double.TryParse(span, NumberStyles.Float, CultureInfo.InvariantCulture, out number) || !double.IsFinite(number))
                            Fail("Invalid/non-finite number");
                        value = null;
                    }
                    else
                    {
                        value = src.Substring(start, numLen).ToUpperInvariant();
                        if (!double.TryParse(value.Replace('D', 'E'), NumberStyles.Float, CultureInfo.InvariantCulture, out number) || !double.IsFinite(number))
                            Fail("Invalid/non-finite number");
                    }
                    parsedNumber = number;
                    token = "number";
                    return;
                }
                Fail("Unexpected character");
            }
        }
    }
}
