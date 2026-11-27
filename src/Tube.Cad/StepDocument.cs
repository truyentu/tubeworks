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

    public sealed class StepDocument
    {
        public string Schema { get; private set; }
        public string ImplementationLevel { get; private set; }
        public double LengthUnitToMm { get; private set; }
        public Dictionary<int, StepRecord> Records { get; } = new Dictionary<int, StepRecord>(1024);

        public static StepDocument ParseFile(string path)
        {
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
            return Parse(text);
        }

        public static StepDocument Parse(string text)
        {
            try { return new Parser(text).Document(); }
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
            private int position;
            private string token;
            private string value;
            private int refNumber;
            private double parsedNumber;
            private readonly List<int> references = new List<int>(4096);
            private readonly StringBuilder stringBuilder = new StringBuilder(64);
            private readonly Dictionary<int, List<string>> namePool = new Dictionary<int, List<string>>(128);

            internal Parser(string source)
            {
                text = source ?? throw new ArgumentNullException(nameof(source));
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
                    if (id < 1 || !result.Records.TryAdd(id, record) || result.Records.Count > 500000) Fail("Invalid/duplicate entity ID or entity limit exceeded");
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
