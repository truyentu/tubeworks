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
            double angularOffsetDegrees = 0.0)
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
