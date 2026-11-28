using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using Tube.Contracts;

namespace Tube.Transport
{
    public static class PreviewArtifactLoader
    {
        public const int MaxPreviewArtifactBytes = 64 * 1024 * 1024;
        private const int MaxPreviewGraphItems = 16 * 1000 * 1000;
        private const int MaxJsonDepth = 64;
        private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);
        private static readonly string ExactDoubleFormat =
            double.Parse(0.84551240822557006d.ToString("R", CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture) == 0.84551240822557006d
                ? "R"
                : "G17";

        public static string Serialize(PreviewArtifact artifact)
        {
            if (artifact == null)
                throw new ProtocolException("InvalidPreviewJson", "Null preview artifact cannot be serialized.");
            artifact.Validate();
            try
            {
                int approxCapacity = 512
                    + artifact.Positions.Length * 18
                    + artifact.Normals.Length * 18
                    + artifact.TriangleIndices.Length * 7
                    + (artifact.TriangleSegmentIndices != null ? artifact.TriangleSegmentIndices.Length * 3 : 0)
                    + (artifact.TriangleSolidIndices != null ? artifact.TriangleSolidIndices.Length * 4 : 0);
                var sb = new StringBuilder(Math.Min(approxCapacity, 16 * 1024 * 1024));

                sb.Append("{\"SchemaVersion\":");
                sb.Append(artifact.SchemaVersion.ToString(CultureInfo.InvariantCulture));
                sb.Append(",\"JobId\":");
                AppendJsonString(sb, artifact.JobId);
                sb.Append(",\"InputSha256\":");
                AppendJsonString(sb, artifact.InputSha256);
                sb.Append(",\"CoordinateSpace\":");
                AppendJsonString(sb, artifact.CoordinateSpace);
                sb.Append(",\"Units\":");
                AppendJsonString(sb, artifact.Units);
                sb.Append(",\"IsApproximation\":");
                sb.Append(artifact.IsApproximation ? "true" : "false");
                sb.Append(",\"LinearDeflectionMm\":");
                AppendDouble(sb, artifact.LinearDeflectionMm);

                sb.Append(",\"Positions\":");
                AppendDoubleArray(sb, artifact.Positions);
                sb.Append(",\"Normals\":");
                AppendDoubleArray(sb, artifact.Normals);
                sb.Append(",\"TriangleIndices\":");
                AppendIntArray(sb, artifact.TriangleIndices);

                if (artifact.TriangleSegmentIndices != null)
                {
                    sb.Append(",\"TriangleSegmentIndices\":");
                    AppendIntArray(sb, artifact.TriangleSegmentIndices);
                }

                if (artifact.TriangleSolidIndices != null)
                {
                    sb.Append(",\"TriangleSolidIndices\":");
                    AppendIntArray(sb, artifact.TriangleSolidIndices);
                }

                sb.Append(",\"BoundsMin\":");
                AppendVec3(sb, artifact.BoundsMin);
                sb.Append(",\"BoundsMax\":");
                AppendVec3(sb, artifact.BoundsMax);

                if (artifact.Markers != null)
                {
                    sb.Append(",\"Markers\":[");
                    for (int i = 0; i < artifact.Markers.Length; i++)
                    {
                        if (i > 0) sb.Append(',');
                        var m = artifact.Markers[i];
                        sb.Append("{\"Id\":");
                        AppendJsonString(sb, m.Id);
                        sb.Append(",\"Selected\":");
                        sb.Append(m.Selected ? "true" : "false");
                        sb.Append(",\"Position\":");
                        AppendVec3(sb, m.Position);
                        sb.Append(",\"OutwardTangent\":");
                        AppendVec3(sb, m.OutwardTangent);
                        sb.Append('}');
                    }
                    sb.Append(']');
                }

                if (artifact.InitialTriad != null)
                {
                    var t = artifact.InitialTriad;
                    sb.Append(",\"InitialTriad\":{\"Origin\":");
                    AppendVec3(sb, t.Origin);
                    sb.Append(",\"AxisR\":");
                    AppendVec3(sb, t.AxisR);
                    sb.Append(",\"AxisS\":");
                    AppendVec3(sb, t.AxisS);
                    sb.Append(",\"AxisT\":");
                    AppendVec3(sb, t.AxisT);
                    sb.Append(",\"ScaleMm\":");
                    AppendDouble(sb, t.ScaleMm);
                    sb.Append('}');
                }

                if (artifact.Centerline != null)
                {
                    sb.Append(",\"Centerline\":[");
                    for (int i = 0; i < artifact.Centerline.Length; i++)
                    {
                        if (i > 0) sb.Append(',');
                        var c = artifact.Centerline[i];
                        sb.Append("{\"Kind\":");
                        AppendJsonString(sb, c.Kind);
                        sb.Append(",\"SegmentIndex\":");
                        sb.Append(c.SegmentIndex.ToString(CultureInfo.InvariantCulture));
                        sb.Append(",\"Points\":");
                        AppendDoubleArray(sb, c.Points);
                        sb.Append('}');
                    }
                    sb.Append(']');
                }

                sb.Append('}');
                var json = sb.ToString();
                if (Utf8.GetByteCount(json) > MaxPreviewArtifactBytes)
                    throw new ProtocolException("InvalidPreviewArtifactSize", "Serialized preview artifact exceeds 64 MiB limit.");
                return json;
            }
            catch (ProtocolException) { throw; }
            catch (Exception error)
            {
                throw new ProtocolException("InvalidPreviewJson", "Preview artifact could not be serialized.", error);
            }
        }

        public static PreviewArtifact LoadVerified(
            string artifactPath,
            string allowedRootDirectory,
            string expectedJobId,
            string expectedInputSha256,
            string expectedFileSha256 = null)
        {
            if (string.IsNullOrWhiteSpace(artifactPath) || string.IsNullOrWhiteSpace(allowedRootDirectory))
                throw new ProtocolException("InvalidArtifactPath", "Preview path and allowed root directory are required.");
            if (artifactPath.StartsWith("\\\\", StringComparison.Ordinal) || allowedRootDirectory.StartsWith("\\\\", StringComparison.Ordinal))
                throw new ProtocolException("InvalidArtifactPath", "UNC network preview paths are rejected.");
            if (!Path.IsPathRooted(artifactPath) || !Path.IsPathRooted(allowedRootDirectory))
                throw new ProtocolException("InvalidArtifactPath", "Preview path and root directory must be rooted local paths.");

            var fullPath = Path.GetFullPath(artifactPath);
            var fullRoot = Path.GetFullPath(allowedRootDirectory).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                + Path.DirectorySeparatorChar;
            if (!fullPath.StartsWith(fullRoot, StringComparison.OrdinalIgnoreCase))
                throw new ProtocolException("InvalidArtifactPath", "Preview artifact escapes the controlled session directory.");
            if (!File.Exists(fullPath))
                throw new ProtocolException("MissingPreviewArtifact", "Preview artifact file does not exist.");

            byte[] bytes;
            try
            {
                bytes = File.ReadAllBytes(fullPath);
            }
            catch (Exception error)
            {
                throw new ProtocolException("UnreadablePreviewArtifact", "Cannot read preview artifact file.", error);
            }

            if (bytes.Length == 0 || bytes.Length > MaxPreviewArtifactBytes)
                throw new ProtocolException("InvalidPreviewArtifactSize", "Preview artifact is empty or exceeds 64 MiB limit.");

            if (!string.IsNullOrEmpty(expectedFileSha256))
            {
                string actualHash;
                using (var sha = SHA256.Create())
                    actualHash = BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
                if (!string.Equals(actualHash, expectedFileSha256, StringComparison.OrdinalIgnoreCase))
                    throw new ProtocolException("PreviewHashMismatch", "Preview artifact content does not match manifest SHA-256.");
            }

            try
            {
                string json = Utf8.GetString(bytes);
                var parser = new PreviewJsonParser(json);
                var artifact = parser.ParseRootArtifact();
                if (artifact == null)
                    throw new ProtocolException("InvalidPreviewJson", "Preview artifact deserialized to null.");
                artifact.Validate(expectedJobId, expectedInputSha256);
                return artifact;
            }
            catch (ProtocolException) { throw; }
            catch (Exception error)
            {
                throw new ProtocolException("InvalidPreviewJson", "Malformed or incompatible preview artifact JSON.", error);
            }
        }

        private static void AppendVec3(StringBuilder sb, PreviewVec3 v)
        {
            sb.Append("{\"X\":");
            AppendDouble(sb, v.X);
            sb.Append(",\"Y\":");
            AppendDouble(sb, v.Y);
            sb.Append(",\"Z\":");
            AppendDouble(sb, v.Z);
            sb.Append('}');
        }

        private static void AppendDouble(StringBuilder sb, double value)
        {
            if (BitConverter.DoubleToInt64Bits(value) == 0L)
            {
                sb.Append('0');
                return;
            }
            if (value == 1.0)
            {
                sb.Append('1');
                return;
            }
            if (value == -1.0)
            {
                sb.Append("-1");
                return;
            }
            sb.Append(value.ToString(ExactDoubleFormat, CultureInfo.InvariantCulture));
        }

        private static void AppendDoubleArray(StringBuilder sb, double[] values)
        {
            sb.Append('[');
            for (int i = 0; i < values.Length; i++)
            {
                if (i > 0) sb.Append(',');
                AppendDouble(sb, values[i]);
            }
            sb.Append(']');
        }

        private static void AppendIntArray(StringBuilder sb, int[] values)
        {
            sb.Append('[');
            for (int i = 0; i < values.Length; i++)
            {
                if (i > 0) sb.Append(',');
                sb.Append(values[i].ToString(CultureInfo.InvariantCulture));
            }
            sb.Append(']');
        }

        private static void AppendJsonString(StringBuilder sb, string value)
        {
            if (value == null)
            {
                sb.Append("null");
                return;
            }
            sb.Append('"');
            for (int i = 0; i < value.Length; i++)
            {
                char c = value[i];
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\b': sb.Append("\\b"); break;
                    case '\f': sb.Append("\\f"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < 0x20)
                        {
                            sb.Append("\\u");
                            sb.Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                        }
                        else if (char.IsSurrogate(c))
                        {
                            if (char.IsHighSurrogate(c) && i + 1 < value.Length && char.IsLowSurrogate(value[i + 1]))
                            {
                                sb.Append(c);
                                sb.Append(value[++i]);
                            }
                            else
                            {
                                throw new ProtocolException("InvalidPreviewJson", "Unpaired UTF-16 surrogate in preview string.");
                            }
                        }
                        else
                        {
                            sb.Append(c);
                        }
                        break;
                }
            }
            sb.Append('"');
        }

        private struct PreviewJsonParser
        {
            private readonly string _s;
            private int _pos;
            private int _items;

            public PreviewJsonParser(string json)
            {
                _s = json ?? string.Empty;
                _pos = 0;
                _items = 0;
            }

            public PreviewArtifact ParseRootArtifact()
            {
                SkipWhitespace();
                if (_pos >= _s.Length || _s[_pos] != '{')
                    throw Invalid("Expected root JSON object.");

                var artifact = new PreviewArtifact
                {
                    SchemaVersion = 0,
                    Units = null,
                    IsApproximation = false,
                    LinearDeflectionMm = 0.0
                };

                _pos++; // '{'
                SkipWhitespace();
                if (_pos < _s.Length && _s[_pos] == '}')
                {
                    _pos++;
                    EnsureEndOfDocument();
                    return artifact;
                }

                while (true)
                {
                    CountItem();
                    string key = ReadString();
                    ExpectColon();
                    switch (key)
                    {
                        case "SchemaVersion":
                            artifact.SchemaVersion = ReadInt();
                            break;
                        case "JobId":
                            artifact.JobId = ReadNullableString();
                            break;
                        case "InputSha256":
                            artifact.InputSha256 = ReadNullableString();
                            break;
                        case "CoordinateSpace":
                            artifact.CoordinateSpace = ReadNullableString();
                            break;
                        case "Units":
                            artifact.Units = ReadNullableString();
                            break;
                        case "IsApproximation":
                            artifact.IsApproximation = ReadBool();
                            break;
                        case "LinearDeflectionMm":
                            artifact.LinearDeflectionMm = ReadDouble();
                            break;
                        case "Positions":
                            artifact.Positions = ReadNullableDoubleArray();
                            break;
                        case "Normals":
                            artifact.Normals = ReadNullableDoubleArray();
                            break;
                        case "TriangleIndices":
                            artifact.TriangleIndices = ReadNullableIntArray();
                            break;
                        case "TriangleSegmentIndices":
                            artifact.TriangleSegmentIndices = ReadNullableIntArray();
                            break;
                        case "TriangleSolidIndices":
                            artifact.TriangleSolidIndices = ReadNullableIntArray();
                            break;
                        case "BoundsMin":
                            artifact.BoundsMin = ReadNullableVec3();
                            break;
                        case "BoundsMax":
                            artifact.BoundsMax = ReadNullableVec3();
                            break;
                        case "Markers":
                            artifact.Markers = ReadNullableMarkerArray();
                            break;
                        case "InitialTriad":
                            artifact.InitialTriad = ReadNullableTriad();
                            break;
                        case "Centerline":
                            artifact.Centerline = ReadNullablePolylineArray();
                            break;
                        default:
                            SkipValue(1);
                            break;
                    }

                    SkipWhitespace();
                    if (_pos >= _s.Length)
                        throw Invalid("Unterminated root JSON object.");
                    char sep = _s[_pos++];
                    if (sep == '}')
                        break;
                    if (sep != ',')
                        throw Invalid("Expected ',' or '}' in root JSON object.");
                    SkipWhitespace();
                }

                EnsureEndOfDocument();
                return artifact;
            }

            private PreviewVec3 ReadNullableVec3()
            {
                if (TryConsumeNull()) return null;
                ExpectChar('{');
                var v = new PreviewVec3();
                SkipWhitespace();
                if (_pos < _s.Length && _s[_pos] == '}')
                {
                    _pos++;
                    return v;
                }
                while (true)
                {
                    CountItem();
                    string key = ReadString();
                    ExpectColon();
                    switch (key)
                    {
                        case "X": v.X = ReadDouble(); break;
                        case "Y": v.Y = ReadDouble(); break;
                        case "Z": v.Z = ReadDouble(); break;
                        default: SkipValue(2); break;
                    }
                    if (!ConsumeCommaOrEndObject())
                        break;
                }
                return v;
            }

            private PreviewMarker[] ReadNullableMarkerArray()
            {
                if (TryConsumeNull()) return null;
                ExpectChar('[');
                SkipWhitespace();
                if (_pos < _s.Length && _s[_pos] == ']')
                {
                    _pos++;
                    return Array.Empty<PreviewMarker>();
                }
                var list = new List<PreviewMarker>(2);
                while (true)
                {
                    CountItem();
                    if (TryConsumeNull())
                    {
                        list.Add(null);
                    }
                    else
                    {
                        ExpectChar('{');
                        var m = new PreviewMarker();
                        SkipWhitespace();
                        if (_pos < _s.Length && _s[_pos] == '}')
                        {
                            _pos++;
                        }
                        else
                        {
                            while (true)
                            {
                                CountItem();
                                string key = ReadString();
                                ExpectColon();
                                switch (key)
                                {
                                    case "Id": m.Id = ReadNullableString(); break;
                                    case "Selected": m.Selected = ReadBool(); break;
                                    case "Position": m.Position = ReadNullableVec3(); break;
                                    case "OutwardTangent": m.OutwardTangent = ReadNullableVec3(); break;
                                    default: SkipValue(3); break;
                                }
                                if (!ConsumeCommaOrEndObject())
                                    break;
                            }
                        }
                        list.Add(m);
                    }
                    if (!ConsumeCommaOrEndArray())
                        break;
                }
                return list.ToArray();
            }

            private PreviewTriad ReadNullableTriad()
            {
                if (TryConsumeNull()) return null;
                ExpectChar('{');
                var t = new PreviewTriad { ScaleMm = 0.0 };
                SkipWhitespace();
                if (_pos < _s.Length && _s[_pos] == '}')
                {
                    _pos++;
                    return t;
                }
                while (true)
                {
                    CountItem();
                    string key = ReadString();
                    ExpectColon();
                    switch (key)
                    {
                        case "Origin": t.Origin = ReadNullableVec3(); break;
                        case "AxisR": t.AxisR = ReadNullableVec3(); break;
                        case "AxisS": t.AxisS = ReadNullableVec3(); break;
                        case "AxisT": t.AxisT = ReadNullableVec3(); break;
                        case "ScaleMm": t.ScaleMm = ReadDouble(); break;
                        default: SkipValue(2); break;
                    }
                    if (!ConsumeCommaOrEndObject())
                        break;
                }
                return t;
            }

            private PreviewPolyline[] ReadNullablePolylineArray()
            {
                if (TryConsumeNull()) return null;
                ExpectChar('[');
                SkipWhitespace();
                if (_pos < _s.Length && _s[_pos] == ']')
                {
                    _pos++;
                    return Array.Empty<PreviewPolyline>();
                }
                var list = new List<PreviewPolyline>(8);
                while (true)
                {
                    CountItem();
                    if (TryConsumeNull())
                    {
                        list.Add(null);
                    }
                    else
                    {
                        ExpectChar('{');
                        var p = new PreviewPolyline();
                        SkipWhitespace();
                        if (_pos < _s.Length && _s[_pos] == '}')
                        {
                            _pos++;
                        }
                        else
                        {
                            while (true)
                            {
                                CountItem();
                                string key = ReadString();
                                ExpectColon();
                                switch (key)
                                {
                                    case "Kind": p.Kind = ReadNullableString(); break;
                                    case "SegmentIndex": p.SegmentIndex = ReadInt(); break;
                                    case "Points": p.Points = ReadNullableDoubleArray(); break;
                                    default: SkipValue(3); break;
                                }
                                if (!ConsumeCommaOrEndObject())
                                    break;
                            }
                        }
                        list.Add(p);
                    }
                    if (!ConsumeCommaOrEndArray())
                        break;
                }
                return list.ToArray();
            }

            private double[] ReadNullableDoubleArray()
            {
                if (TryConsumeNull()) return null;
                ExpectChar('[');
                SkipWhitespace();
                if (_pos < _s.Length && _s[_pos] == ']')
                {
                    _pos++;
                    return Array.Empty<double>();
                }
                var list = new List<double>(4096);
                while (true)
                {
                    CountItem();
                    list.Add(ReadDouble());
                    if (!ConsumeCommaOrEndArray())
                        break;
                }
                return list.ToArray();
            }

            private int[] ReadNullableIntArray()
            {
                if (TryConsumeNull()) return null;
                ExpectChar('[');
                SkipWhitespace();
                if (_pos < _s.Length && _s[_pos] == ']')
                {
                    _pos++;
                    return Array.Empty<int>();
                }
                var list = new List<int>(4096);
                while (true)
                {
                    CountItem();
                    list.Add(ReadInt());
                    if (!ConsumeCommaOrEndArray())
                        break;
                }
                return list.ToArray();
            }

            private string ReadNullableString()
            {
                if (TryConsumeNull()) return null;
                return ReadString();
            }

            private string ReadString()
            {
                SkipWhitespace();
                if (_pos >= _s.Length || _s[_pos] != '"')
                    throw Invalid("Expected JSON string.");
                _pos++; // '"'
                int start = _pos;
                bool hasEscape = false;
                while (_pos < _s.Length)
                {
                    char c = _s[_pos];
                    if (c == '"')
                    {
                        if (!hasEscape)
                        {
                            string plain = _s.Substring(start, _pos - start);
                            _pos++;
                            return plain;
                        }
                        break;
                    }
                    if (c == '\\')
                    {
                        hasEscape = true;
                        _pos += 2;
                        continue;
                    }
                    if (c < 0x20)
                        throw Invalid("Unescaped control character in JSON string.");
                    _pos++;
                }

                if (_pos >= _s.Length)
                    throw Invalid("Unterminated JSON string.");

                _pos = start;
                var sb = new StringBuilder();
                while (_pos < _s.Length)
                {
                    char c = _s[_pos++];
                    if (c == '"')
                        return sb.ToString();
                    if (c < 0x20)
                        throw Invalid("Unescaped control character in JSON string.");
                    if (c != '\\')
                    {
                        sb.Append(c);
                        continue;
                    }
                    if (_pos >= _s.Length)
                        throw Invalid("Unterminated escape sequence in JSON string.");
                    char esc = _s[_pos++];
                    switch (esc)
                    {
                        case '"': sb.Append('"'); break;
                        case '\\': sb.Append('\\'); break;
                        case '/': sb.Append('/'); break;
                        case 'b': sb.Append('\b'); break;
                        case 'f': sb.Append('\f'); break;
                        case 'n': sb.Append('\n'); break;
                        case 'r': sb.Append('\r'); break;
                        case 't': sb.Append('\t'); break;
                        case 'u':
                            if (_pos + 4 > _s.Length || !TryParseHex4(_s, _pos, out int codeUnit))
                                throw Invalid("Invalid unicode escape in JSON string.");
                            _pos += 4;
                            if (codeUnit >= 0xD800 && codeUnit <= 0xDBFF)
                            {
                                if (_pos + 6 > _s.Length || _s[_pos] != '\\' || _s[_pos + 1] != 'u' ||
                                    !TryParseHex4(_s, _pos + 2, out int lowUnit) ||
                                    lowUnit < 0xDC00 || lowUnit > 0xDFFF)
                                    throw Invalid("Unpaired high surrogate escape in JSON string.");
                                sb.Append((char)codeUnit);
                                sb.Append((char)lowUnit);
                                _pos += 6;
                            }
                            else if (codeUnit >= 0xDC00 && codeUnit <= 0xDFFF)
                            {
                                throw Invalid("Unpaired low surrogate escape in JSON string.");
                            }
                            else
                            {
                                sb.Append((char)codeUnit);
                            }
                            break;
                        default:
                            throw Invalid("Unsupported escape character in JSON string.");
                    }
                }
                throw Invalid("Unterminated JSON string.");
            }

            private static bool TryParseHex4(string s, int offset, out int value)
            {
                value = 0;
                for (int i = 0; i < 4; i++)
                {
                    char ch = s[offset + i];
                    int digit;
                    if (ch >= '0' && ch <= '9') digit = ch - '0';
                    else if (ch >= 'a' && ch <= 'f') digit = 10 + (ch - 'a');
                    else if (ch >= 'A' && ch <= 'F') digit = 10 + (ch - 'A');
                    else return false;
                    value = (value << 4) | digit;
                }
                return true;
            }

            private bool ReadBool()
            {
                SkipWhitespace();
                if (MatchLiteral("true")) return true;
                if (MatchLiteral("false")) return false;
                throw Invalid("Expected JSON boolean.");
            }

            private int ReadInt()
            {
                SkipWhitespace();
                if (_pos >= _s.Length)
                    throw Invalid("Expected JSON integer.");
                bool neg = false;
                if (_s[_pos] == '-')
                {
                    neg = true;
                    _pos++;
                }
                if (_pos >= _s.Length || _s[_pos] < '0' || _s[_pos] > '9')
                    throw Invalid("Invalid JSON integer.");
                if (_s[_pos] == '0' && _pos + 1 < _s.Length && _s[_pos + 1] >= '0' && _s[_pos + 1] <= '9')
                    throw Invalid("Leading zeros are not permitted in JSON integers.");
                long acc = 0;
                while (_pos < _s.Length)
                {
                    char c = _s[_pos];
                    if (c >= '0' && c <= '9')
                    {
                        acc = acc * 10 + (c - '0');
                        if ((!neg && acc > int.MaxValue) || (neg && -acc < int.MinValue))
                            throw Invalid("JSON integer out of Int32 range.");
                        _pos++;
                    }
                    else if (c == '.' || c == 'e' || c == 'E')
                    {
                        throw Invalid("Expected integer but found floating-point token.");
                    }
                    else
                    {
                        break;
                    }
                }
                return neg ? (int)(-acc) : (int)acc;
            }

            private double ReadDouble()
            {
                SkipWhitespace();
                int start = _pos;
                if (_pos < _s.Length && _s[_pos] == '-')
                    _pos++;
                int firstDigitPos = _pos;
                int intDigits = 0;
                while (_pos < _s.Length && _s[_pos] >= '0' && _s[_pos] <= '9')
                {
                    _pos++;
                    intDigits++;
                }
                if (intDigits == 0 || (intDigits > 1 && _s[firstDigitPos] == '0'))
                    throw Invalid("Invalid JSON number.");
                if (_pos < _s.Length && _s[_pos] == '.')
                {
                    _pos++;
                    int fracDigits = 0;
                    while (_pos < _s.Length && _s[_pos] >= '0' && _s[_pos] <= '9')
                    {
                        _pos++;
                        fracDigits++;
                    }
                    if (fracDigits == 0)
                        throw Invalid("Invalid fractional JSON number.");
                }
                if (_pos < _s.Length && (_s[_pos] == 'e' || _s[_pos] == 'E'))
                {
                    _pos++;
                    if (_pos < _s.Length && (_s[_pos] == '+' || _s[_pos] == '-'))
                        _pos++;
                    int expDigits = 0;
                    while (_pos < _s.Length && _s[_pos] >= '0' && _s[_pos] <= '9')
                    {
                        _pos++;
                        expDigits++;
                    }
                    if (expDigits == 0)
                        throw Invalid("Invalid exponent in JSON number.");
                }

                int len = _pos - start;
                if (len == 1)
                {
                    char c = _s[start];
                    if (c == '0') return 0.0;
                    if (c == '1') return 1.0;
                }
                else if (len == 2 && _s[start] == '-' && _s[start + 1] == '1')
                {
                    return -1.0;
                }

                string token = _s.Substring(start, len);
                if (!double.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out double value) ||
                    double.IsNaN(value) || double.IsInfinity(value))
                {
                    throw Invalid("Invalid or non-finite JSON number.");
                }
                return value;
            }

            private void SkipValue(int depth)
            {
                if (depth > MaxJsonDepth)
                    throw Invalid("JSON nesting depth exceeds limit.");
                SkipWhitespace();
                if (_pos >= _s.Length)
                    throw Invalid("Unexpected end of JSON.");
                char c = _s[_pos];
                if (c == '"')
                {
                    ReadString();
                    return;
                }
                if (c == '{')
                {
                    _pos++;
                    SkipWhitespace();
                    if (_pos < _s.Length && _s[_pos] == '}')
                    {
                        _pos++;
                        return;
                    }
                    while (true)
                    {
                        CountItem();
                        ReadString();
                        ExpectColon();
                        SkipValue(depth + 1);
                        if (!ConsumeCommaOrEndObject())
                            break;
                    }
                    return;
                }
                if (c == '[')
                {
                    _pos++;
                    SkipWhitespace();
                    if (_pos < _s.Length && _s[_pos] == ']')
                    {
                        _pos++;
                        return;
                    }
                    while (true)
                    {
                        CountItem();
                        SkipValue(depth + 1);
                        if (!ConsumeCommaOrEndArray())
                            break;
                    }
                    return;
                }
                if (MatchLiteral("true") || MatchLiteral("false") || MatchLiteral("null"))
                    return;
                ReadDouble();
            }

            private bool TryConsumeNull()
            {
                SkipWhitespace();
                return MatchLiteral("null");
            }

            private bool MatchLiteral(string literal)
            {
                if (_pos + literal.Length > _s.Length)
                    return false;
                for (int i = 0; i < literal.Length; i++)
                {
                    if (_s[_pos + i] != literal[i])
                        return false;
                }
                int nextIdx = _pos + literal.Length;
                if (nextIdx < _s.Length)
                {
                    char next = _s[nextIdx];
                    if ((next >= 'a' && next <= 'z') || (next >= 'A' && next <= 'Z') || (next >= '0' && next <= '9') || next == '_')
                        return false;
                }
                _pos = nextIdx;
                return true;
            }

            private void ExpectChar(char expected)
            {
                SkipWhitespace();
                if (_pos >= _s.Length || _s[_pos] != expected)
                    throw Invalid("Expected '" + expected + "' in JSON.");
                _pos++;
            }

            private void ExpectColon() => ExpectChar(':');

            private bool ConsumeCommaOrEndObject()
            {
                SkipWhitespace();
                if (_pos >= _s.Length)
                    throw Invalid("Unterminated JSON object.");
                char c = _s[_pos++];
                if (c == '}') return false;
                if (c == ',')
                {
                    SkipWhitespace();
                    return true;
                }
                throw Invalid("Expected ',' or '}' in JSON object.");
            }

            private bool ConsumeCommaOrEndArray()
            {
                SkipWhitespace();
                if (_pos >= _s.Length)
                    throw Invalid("Unterminated JSON array.");
                char c = _s[_pos++];
                if (c == ']') return false;
                if (c == ',')
                {
                    SkipWhitespace();
                    return true;
                }
                throw Invalid("Expected ',' or ']' in JSON array.");
            }

            private void CountItem()
            {
                if (++_items > MaxPreviewGraphItems)
                    throw Invalid("Preview JSON graph exceeds item limit.");
            }

            private void SkipWhitespace()
            {
                while (_pos < _s.Length)
                {
                    char c = _s[_pos];
                    if (c == ' ' || c == '\t' || c == '\r' || c == '\n')
                        _pos++;
                    else
                        break;
                }
            }

            private void EnsureEndOfDocument()
            {
                SkipWhitespace();
                if (_pos != _s.Length)
                    throw new ProtocolException("InvalidPreviewJson", "Trailing content in preview artifact.");
            }

            private static ProtocolException Invalid(string message) =>
                new ProtocolException("InvalidPreviewJson", message);
        }
    }
}
