using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Tube.Contracts;

namespace Tube.Transport
{
    public static class YbcExportFormatter
    {
        public static string FormatCalYbcJson(
            IReadOnlyList<YbcRowDto> rows,
            double outerDiameterMm,
            double innerDiameterMm,
            double developedLengthMm,
            string sourceFile = null,
            string startEndId = "A",
            double angularOffsetDegrees = 0.0,
            bool isSolidCoreOrigin = false,
            double? assumedWallThicknessMm = null)
        {
            if (rows == null)
                throw new ArgumentNullException(nameof(rows));

            var sb = new StringBuilder(512);
            sb.Append("{\n");
            sb.Append("  \"mode\": \"discrete\",\n");
            if (!string.IsNullOrEmpty(sourceFile))
            {
                sb.Append("  \"sourceFile\": \"");
                AppendJsonEscaped(sb, sourceFile);
                sb.Append("\",\n");
            }
            if (!string.IsNullOrEmpty(startEndId))
            {
                sb.Append("  \"startEnd\": \"");
                AppendJsonEscaped(sb, startEndId);
                sb.Append("\",\n");
            }
            sb.Append("  \"angularOffsetDeg\": ").Append(FormatNumber(angularOffsetDegrees, 4)).Append(",\n");
            sb.Append("  \"Diameter\": ").Append(FormatNumber(outerDiameterMm, 4)).Append(",\n");
            sb.Append("  \"InnerDiameter\": ").Append(FormatNumber(innerDiameterMm, 4)).Append(",\n");
            if (isSolidCoreOrigin || assumedWallThicknessMm.HasValue)
            {
                string coreMode = !assumedWallThicknessMm.HasValue
                    ? "SolidCoreOuterSkinOnly"
                    : (assumedWallThicknessMm.Value > 0.0 ? "SolidCoreAssumedWall" : "SolidCoreZeroBoreRod");
                sb.Append("  \"sourceCoreMode\": \"").Append(coreMode).Append("\",\n");
                if (assumedWallThicknessMm.HasValue)
                    sb.Append("  \"assumedWallThicknessMm\": ").Append(FormatNumber(assumedWallThicknessMm.Value, 4)).Append(",\n");
            }
            sb.Append("  \"Lsum\": ").Append(FormatNumber(developedLengthMm, 4)).Append(",\n");
            sb.Append("  \"YBC\": [");

            for (int i = 0; i < rows.Count; i++)
            {
                var r = rows[i];
                if (r == null) continue;
                sb.Append(i == 0 ? "\n" : ",\n");
                sb.Append("    {\n");
                sb.Append("      \"Y\": ").Append(FormatNumber(r.Y, 4)).Append(",\n");
                sb.Append("      \"B\": ").Append(FormatNumber(r.B, 4)).Append(",\n");
                sb.Append("      \"C\": ").Append(FormatNumber(r.C, 4)).Append(",\n");
                sb.Append("      \"Larc\": ").Append(FormatNumber(r.Larc, 4)).Append(",\n");
                sb.Append("      \"Radius\": ").Append(FormatNumber(r.ClrMm, 4)).Append(",\n");
                sb.Append("      \"ToolID\": 0\n");
                sb.Append("    }");
            }

            if (rows.Count > 0)
                sb.Append('\n').Append("  ");
            sb.Append("]\n");
            sb.Append("}\n");
            return sb.ToString();
        }

        public static string FormatCsv(IReadOnlyList<YbcRowDto> rows)
        {
            if (rows == null)
                throw new ArgumentNullException(nameof(rows));

            var sb = new StringBuilder(256);
            sb.Append("Step,Y_mm,B_deg,C_deg,Larc_mm,CLR_mm,StartStation_mm,EndStation_mm\n");
            for (int i = 0; i < rows.Count; i++)
            {
                var r = rows[i];
                if (r == null) continue;
                sb.Append(r.StepNumber.ToString(CultureInfo.InvariantCulture)).Append(',')
                  .Append(FormatFixed(r.Y, 3)).Append(',')
                  .Append(FormatFixed(r.B, 3)).Append(',')
                  .Append(FormatFixed(r.C, 3)).Append(',')
                  .Append(FormatFixed(r.Larc, 3)).Append(',')
                  .Append(FormatFixed(r.ClrMm, 3)).Append(',')
                  .Append(FormatFixed(r.StartStationMm, 3)).Append(',')
                  .Append(FormatFixed(r.EndStationMm, 3)).Append('\n');
            }
            return sb.ToString();
        }

        public static string FormatAssemblyCutListCsv(IReadOnlyList<BatchUnbendItemResultDto> items)
        {
            if (items == null)
                throw new ArgumentNullException(nameof(items));

            var sb = new StringBuilder(512);
            sb.Append("BomGroupId,CleanPartName,Category,Quantity,OD_mm,ID_mm,Wall_mm,BendCount,DevelopedLength_mm,TotalCutLength_mm,Succeeded,ComposedErrorUpperBound_mm,AdoptedFaces,TotalFaces,OutputStepFile,CalYbcJsonFile,YbcCsvFile,ErrorMessage\n");
            for (int i = 0; i < items.Count; i++)
            {
                var it = items[i];
                if (it == null) continue;
                double wall = Math.Max(0.0, 0.5 * (it.OuterDiameterMm - it.InnerDiameterMm));
                double totalLen = it.DevelopedLengthMm * Math.Max(1, it.Quantity);
                AppendCsvCell(sb, it.BomGroupId ?? string.Empty); sb.Append(',');
                AppendCsvCell(sb, it.CleanPartName ?? string.Empty); sb.Append(',');
                AppendCsvCell(sb, it.Category ?? string.Empty); sb.Append(',');
                sb.Append(it.Quantity.ToString(CultureInfo.InvariantCulture)).Append(',');
                sb.Append(FormatFixed(it.OuterDiameterMm, 3)).Append(',');
                sb.Append(FormatFixed(it.InnerDiameterMm, 3)).Append(',');
                sb.Append(FormatFixed(wall, 3)).Append(',');
                sb.Append(it.BendCount.ToString(CultureInfo.InvariantCulture)).Append(',');
                sb.Append(FormatFixed(it.DevelopedLengthMm, 3)).Append(',');
                sb.Append(FormatFixed(totalLen, 3)).Append(',');
                sb.Append(it.Succeeded ? "true" : "false").Append(',');
                sb.Append(it.ComposedErrorUpperBoundMm.HasValue ? FormatFixed(it.ComposedErrorUpperBoundMm.Value, 6) : string.Empty).Append(',');
                sb.Append(it.AdoptedFaceCount.ToString(CultureInfo.InvariantCulture)).Append(',');
                sb.Append(it.TotalEvaluatedFaceCount.ToString(CultureInfo.InvariantCulture)).Append(',');
                AppendCsvCell(sb, string.IsNullOrEmpty(it.OutputStepPath) ? string.Empty : System.IO.Path.GetFileName(it.OutputStepPath)); sb.Append(',');
                AppendCsvCell(sb, string.IsNullOrEmpty(it.CalYbcJsonPath) ? string.Empty : System.IO.Path.GetFileName(it.CalYbcJsonPath)); sb.Append(',');
                AppendCsvCell(sb, string.IsNullOrEmpty(it.YbcCsvPath) ? string.Empty : System.IO.Path.GetFileName(it.YbcCsvPath)); sb.Append(',');
                string trailingNote = it.ErrorMessage ?? string.Empty;
                if (it.HasAssumedWall)
                {
                    string wallTag = it.AssumedWallThicknessMm.GetValueOrDefault() > 0.0
                        ? string.Format(CultureInfo.InvariantCulture, "[Assumed Wall t={0:F3}mm]", it.AssumedWallThicknessMm.Value)
                        : "[Solid Rod ID=0]";
                    trailingNote = string.IsNullOrEmpty(trailingNote) ? wallTag : (wallTag + " " + trailingNote);
                }
                AppendCsvCell(sb, trailingNote);
                sb.Append('\n');
            }
            return sb.ToString();
        }

        private static void AppendCsvCell(StringBuilder sb, string text)
        {
            if (string.IsNullOrEmpty(text))
                return;
            bool mustQuote = text.IndexOfAny(new[] { ',', '"', '\r', '\n' }) >= 0;
            if (!mustQuote)
            {
                sb.Append(text);
                return;
            }
            sb.Append('"');
            for (int i = 0; i < text.Length; i++)
            {
                if (text[i] == '"') sb.Append("\"\"");
                else sb.Append(text[i]);
            }
            sb.Append('"');
        }

        private static string FormatNumber(double value, int decimals)
        {
            RequireFinite(value);
            double rounded = Math.Round(value, decimals, MidpointRounding.AwayFromZero);
            if (Math.Abs(rounded) < 1e-12)
                rounded = 0.0;
            return rounded.ToString("0.####", CultureInfo.InvariantCulture);
        }

        private static string FormatFixed(double value, int decimals)
        {
            RequireFinite(value);
            double rounded = Math.Round(value, decimals, MidpointRounding.AwayFromZero);
            if (Math.Abs(rounded) < 1e-12)
                rounded = 0.0;
            return rounded.ToString("F" + decimals.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);
        }

        private static void RequireFinite(double value)
        {
            if (double.IsNaN(value) || double.IsInfinity(value))
                throw new ArgumentOutOfRangeException(nameof(value), "YBC export requires finite numeric values.");
        }

        private static void AppendJsonEscaped(StringBuilder sb, string text)
        {
            for (int i = 0; i < text.Length; i++)
            {
                char ch = text[i];
                switch (ch)
                {
                    case '\\': sb.Append("\\\\"); break;
                    case '"': sb.Append("\\\""); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (ch < 0x20)
                            sb.AppendFormat(CultureInfo.InvariantCulture, "\\u{0:x4}", (int)ch);
                        else
                            sb.Append(ch);
                        break;
                }
            }
        }
    }
}
