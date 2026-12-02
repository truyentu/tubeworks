using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using Tube.Cad;
using Tube.Contracts;
using Tube.Domain;
using Tube.Testing;
using Tube.Transport;

namespace Tube.Checks
{
    internal static class YbcChecks
    {
        private static readonly NumericalPolicy Policy = NumericalPolicy.Create(1e-7, 1e-7, 2000, 34);

        internal static void Add(IDictionary<string, Action> cases)
        {
            cases.Add("Math.YbcForwardKinematicsClosedLoopAndEdgeCases", () =>
            {
                // 1. General 3D multi-bend chain with C = +90, -90, +180, -180 (multiple coplanar S-bends) + trailing straight
                var spec1 = new[]
                {
                    new YbcSpecRow(180.0, 60.0, +90.0, 100.0),
                    new YbcSpecRow(140.0, 75.0, -90.0, 120.0),
                    new YbcSpecRow(210.0, 45.0, 180.0, 100.0),
                    new YbcSpecRow(160.0, 90.0, -180.0, 150.0),
                    new YbcSpecRow(125.0, 50.0, 0.0, 150.0),
                    new YbcSpecRow(95.0, 0.0, 0.0, 150.0)
                };
                VerifySyntheticClosedLoop(spec1, new Vec3(35, -80, 120), new Vec3(1, 2, -0.5), new Vec3(-0.4, 0.5, 1.3));

                // Check chuck-unwinding alternating +-180 rule on spec1
                var world1 = BuildWorldSegmentsFromYbc(spec1, Vec3.Zero, Vec3.XAxis, Vec3.ZAxis);
                var calc1 = YbcCalculator.ComputeFromSegments(world1, 34.0, 32.0, Policy);
                Check.Equal(6, calc1.Rows.Count, "5 bends + 1 trailing straight = 6 YBC rows");
                Check.Equal(5, calc1.BendCount, "5 bends counted");
                Check.Near(+90.0, calc1.Rows[0].CDegrees, 1e-7, "Shifted C[0] == +90 deg");
                Check.Near(-90.0, calc1.Rows[1].CDegrees, 1e-7, "Shifted C[1] == -90 deg");
                Check.Near(+180.0, calc1.Rows[2].CDegrees, 1e-7, "First 180 S-bend canonicalized to +180 deg");
                Check.Near(-180.0, calc1.Rows[3].CDegrees, 1e-7, "Second 180 S-bend alternates to -180 deg");
                Check.Near(0.0, calc1.Rows[4].CDegrees, 1e-7, "Final bend C == 0 deg");
                Check.True(calc1.Rows[5].IsTerminalStraight, "Row 6 is terminal straight");
                Check.Near(95.0, calc1.Rows[5].YMm, 1e-7, "Terminal straight Y");
                Check.Near(0.0, calc1.Rows[5].BDegrees, 1e-9, "Terminal straight B == 0");
                Check.Near(0.0, calc1.Rows[5].CDegrees, 1e-9, "Terminal straight C == 0");
                Check.Near(0.0, calc1.Rows[5].LarcMm, 1e-9, "Terminal straight Larc == 0");
                Check.Near(150.0, calc1.Rows[5].ClrMm, 1e-7, "Terminal straight inherits last CLR");
                Check.Near(calc1.LsumMm, calc1.Rows.Sum(r => r.YMm + r.LarcMm), 1e-9, "Sum(Y + Larc) == Lsum");

                // 2. Compound adjacent bends with Y = 0 AND a 180-degree U-bend (sin(B) == 0) AND no trailing straight
                var specZeroYAnd180Bend = new[]
                {
                    new YbcSpecRow(120.0, 180.0, -90.0, 80.0), // 180-deg U-bend!
                    new YbcSpecRow(0.0, 90.0, +180.0, 100.0),  // Compound bend Y = 0!
                    new YbcSpecRow(0.0, 65.0, 0.0, 110.0)      // Another Y = 0 bend, ending directly on bend!
                };
                VerifySyntheticClosedLoop(specZeroYAnd180Bend, new Vec3(-200, 50, 10), new Vec3(0, 1, 0), new Vec3(0, 0, 1));
                var worldZeroY = BuildWorldSegmentsFromYbc(specZeroYAnd180Bend, Vec3.Zero, Vec3.XAxis, Vec3.ZAxis);
                var calcZeroY = YbcCalculator.ComputeFromSegments(worldZeroY, 34.0, 32.0, Policy);
                Check.Equal(3, calcZeroY.Rows.Count, "No trailing straight when tube ends on bend");
                Check.Near(180.0, calcZeroY.Rows[0].BDegrees, 1e-7, "180-deg U-bend angle preserved");
                Check.Near(0.0, calcZeroY.Rows[1].YMm, 1e-9, "Compound bend Y == 0");
                Check.Equal(-1, calcZeroY.Rows[1].LineSegmentPositionIndex, "Y == 0 bend has LineSegmentPositionIndex == -1");
                Check.Near(-90.0, calcZeroY.Rows[0].CDegrees, 1e-7, "C across 180-deg U-bend into Y=0 bend");
                Check.Near(+180.0, calcZeroY.Rows[1].CDegrees, 1e-7, "C across Y=0 bend");

                // 3. Pure straight tube (0 bends)
                var straightOnly = new[]
                {
                    new YbcInputSegment(0, CarrierSegmentKind.Line, new Vec3(0, 0, 0), new Vec3(0, 0, 250), Vec3.ZAxis, Vec3.ZAxis, null, null, null, null, "Plain Straight")
                };
                var calcStraight = YbcCalculator.ComputeFromSegments(straightOnly, 34.0, 32.0, Policy);
                Check.Equal(1, calcStraight.Rows.Count, "Straight-only tube produces 1 YBC row");
                Check.Equal(0, calcStraight.BendCount, "0 bends on straight tube");
                Check.True(calcStraight.Rows[0].IsTerminalStraight, "Straight-only row marked terminal straight");
                Check.Near(250.0, calcStraight.Rows[0].YMm, 1e-9, "Straight-only Y == 250");
                Check.Near(250.0, calcStraight.LsumMm, 1e-9, "Straight-only Lsum == 250");

                // 4. Genuine near-180 non-coplanar bend (179.993 deg under 0.001 mm STEP tolerance) must NOT snap to 180.0 deg
                var coarseTolPolicy = NumericalPolicy.Create(0.001, 1e-7, 2000, 34);
                var specNear180 = new[]
                {
                    new YbcSpecRow(120.0, 90.0, 179.993, 100.0),
                    new YbcSpecRow(500.0, 90.0, 0.0, 100.0),
                    new YbcSpecRow(500.0, 0.0, 0.0, 100.0)
                };
                var worldNear180 = BuildWorldSegmentsFromYbc(specNear180, Vec3.Zero, Vec3.XAxis, Vec3.ZAxis);
                var calcNear180 = YbcCalculator.ComputeFromSegments(worldNear180, 34.0, 32.0, coarseTolPolicy);
                Check.Near(179.993, calcNear180.Rows[0].CDegrees, 1e-7, "Near-180 non-coplanar bend preserves exact 179.993 deg without snapping");
                AssertSegmentsMatchForwardKinematics(worldNear180, calcNear180, 1e-6, "Near-180 non-coplanar closed-loop");
            });

            cases.Add("Datum.YbcAnalyticalOnOriAndCutSamplesAndSwapEnd", () => ScopeChecks.Run(() =>
            {
                foreach (var sampleName in new[] { "3dtube_ori.STEP", "3dtube_cut.STEP" })
                {
                    var samplePath = Path.Combine(Program.Root, "docs", sampleName);
                    var sampleSha = Sha256File(samplePath);
                    using (var imported = ScopeChecks.Import(sampleName))
                    {
                        var policy = CarrierChecks.Policy(imported.Facts);
                        var datumA = DatumResolver.Resolve(imported.Shape, policy, sampleSha, "A", 0.0);
                        var datumB = DatumResolver.Resolve(imported.Shape, policy, sampleSha, "B", 0.0);

                        var ybcA = YbcAnalyzer.BuildSchedule(datumA, policy);
                        var ybcB = YbcAnalyzer.BuildSchedule(datumB, policy);

                        Check.Equal(4, ybcA.Rows.Count, sampleName + " StartEnd A has 3 bends + 1 final straight");
                        Check.Equal(4, ybcB.Rows.Count, sampleName + " StartEnd B has 3 bends + 1 final straight");
                        Check.Equal(3, ybcA.BendCount, sampleName + " StartEnd A BendCount == 3");
                        Check.Equal(3, ybcB.BendCount, sampleName + " StartEnd B BendCount == 3");

                        // Sum(Y + Larc) == Lsum == DevelopedLengthMm
                        Check.Near(datumA.TotalLengthMm, ybcA.LsumMm, 1e-8, sampleName + " A Lsum matches DevelopedLengthMm");
                        Check.Near(datumA.TotalLengthMm, ybcA.Rows.Sum(r => r.YMm + r.LarcMm), 1e-8, sampleName + " A Sum(Y+Larc) == TotalLengthMm");
                        Check.Near(datumB.TotalLengthMm, ybcB.Rows.Sum(r => r.YMm + r.LarcMm), 1e-8, sampleName + " B Sum(Y+Larc) == TotalLengthMm");
                        Check.Near(ybcA.LsumMm, ybcB.LsumMm, 1e-6, sampleName + " A and B developed lengths match");

                        // Reversed order correspondence: A's first feed == B's final straight, A's final straight == B's first feed
                        Check.Near(ybcA.Rows[0].YMm, ybcB.Rows[3].YMm, 1e-5, sampleName + " A[0].Y == B[3].Y");
                        Check.Near(ybcA.Rows[3].YMm, ybcB.Rows[0].YMm, 1e-5, sampleName + " A[3].Y == B[0].Y");
                        Check.Near(ybcA.Rows[0].BDegrees, ybcB.Rows[2].BDegrees, 1e-5, sampleName + " Bend 1(A) == Bend 3(B)");
                        Check.Near(ybcA.Rows[1].BDegrees, ybcB.Rows[1].BDegrees, 1e-5, sampleName + " Bend 2(A) == Bend 2(B)");
                        Check.Near(ybcA.Rows[2].BDegrees, ybcB.Rows[0].BDegrees, 1e-5, sampleName + " Bend 3(A) == Bend 1(B)");

                        // Segment position indices align with 0-based Datum.Segments
                        Check.Equal(0, ybcA.Rows[0].LineSegmentPositionIndex, "Row 1 line pos index == 0");
                        Check.Equal(1, ybcA.Rows[0].ArcSegmentPositionIndex, "Row 1 arc pos index == 1");
                        Check.Equal(2, ybcA.Rows[1].LineSegmentPositionIndex, "Row 2 line pos index == 2");
                        Check.Equal(3, ybcA.Rows[1].ArcSegmentPositionIndex, "Row 2 arc pos index == 3");
                        Check.Equal(4, ybcA.Rows[2].LineSegmentPositionIndex, "Row 3 line pos index == 4");
                        Check.Equal(5, ybcA.Rows[2].ArcSegmentPositionIndex, "Row 3 arc pos index == 5");
                        Check.Equal(6, ybcA.Rows[3].LineSegmentPositionIndex, "Row 4 line pos index == 6");
                        Check.Equal(-1, ybcA.Rows[3].ArcSegmentPositionIndex, "Row 4 arc pos index == -1");

                        // Closed-loop 3D forward kinematics congruence against actual OCCT DatumResult for BOTH A and B!
                        AssertDatumMatchesForwardKinematics(datumA, ybcA, policy, sampleName + " [Start A]");
                        AssertDatumMatchesForwardKinematics(datumB, ybcB, policy, sampleName + " [Start B]");

                        if (sampleName == "3dtube_cut.STEP")
                        {
                            Check.True(ybcA.Rows.Any(r => r.Notes != null && r.Notes.IndexOf("Cut", StringComparison.OrdinalIgnoreCase) >= 0),
                                "Cut sample YBC rows include laser cut notes");
                        }
                    }
                }
            }));

            cases.Add("RoundTrip.YbcWorkerPreviewExportAndJsonCsvSchema", () => ScopeChecks.Run(() =>
            {
                var cutPath = Path.Combine(Program.Root, "docs", "3dtube_cut.STEP");
                var cutSha = Sha256File(cutPath);
                var outDir = Path.Combine(Program.Artifacts, "ybc-rt");
                Directory.CreateDirectory(outDir);

                var previewA = StepRoundTripVerifier.PreviewDatum(cutPath, cutSha, Guid.NewGuid().ToString("N"), "A", 0.0);
                var previewB = StepRoundTripVerifier.PreviewDatum(cutPath, cutSha, Guid.NewGuid().ToString("N"), "B", 90.0);
                var execB = StepRoundTripVerifier.Execute(cutPath, cutSha, outDir, Guid.NewGuid().ToString("N"), "B", 90.0, false);

                Check.True(previewA.YbcRows != null && previewA.YbcRows.Length == 4, "PreviewDatum A populates 4 YbcRows");
                Check.True(previewB.YbcRows != null && previewB.YbcRows.Length == 4, "PreviewDatum B populates 4 YbcRows");
                Check.True(execB.YbcRows != null && execB.YbcRows.Length == 4, "UnbendExport B populates 4 YbcRows");

                for (int i = 0; i < 4; i++)
                {
                    Check.Near(previewB.YbcRows[i].Y, execB.YbcRows[i].Y, 1e-9, "PreviewDatum and UnbendExport Y match");
                    Check.Near(previewB.YbcRows[i].B, execB.YbcRows[i].B, 1e-9, "PreviewDatum and UnbendExport B match");
                    Check.Near(previewB.YbcRows[i].C, execB.YbcRows[i].C, 1e-9, "PreviewDatum and UnbendExport C match");
                }

                // Verify CalYBC.json formatting & G60BMT / readstep schema compatibility
                string jsonText = YbcExportFormatter.FormatCalYbcJson(
                    execB.YbcRows,
                    execB.Datum.OuterDiameterMm,
                    execB.Datum.InnerDiameterMm,
                    execB.Datum.DevelopedLengthMm,
                    cutPath,
                    execB.Datum.StartEndId,
                    execB.Datum.AngularOffsetDegrees);

                using (var doc = JsonDocument.Parse(jsonText))
                {
                    var root = doc.RootElement;
                    Check.Equal("discrete", root.GetProperty("mode").GetString(), "CalYBC.json mode == discrete");
                    Check.Near(34.0, root.GetProperty("Diameter").GetDouble(), 1e-4, "CalYBC.json Diameter == OD 34");
                    Check.Near(32.0, root.GetProperty("InnerDiameter").GetDouble(), 1e-4, "CalYBC.json InnerDiameter == ID 32");
                    Check.Near(execB.Datum.DevelopedLengthMm, root.GetProperty("Lsum").GetDouble(), 1e-2, "CalYBC.json Lsum matches DevelopedLengthMm");

                    var arr = root.GetProperty("YBC");
                    Check.Equal(4, arr.GetArrayLength(), "CalYBC.json YBC array length == 4");
                    for (int i = 0; i < 4; i++)
                    {
                        var el = arr[i];
                        Check.Near(execB.YbcRows[i].Y, el.GetProperty("Y").GetDouble(), 1e-3, "JSON row Y");
                        Check.Near(execB.YbcRows[i].B, el.GetProperty("B").GetDouble(), 1e-3, "JSON row B");
                        Check.Near(execB.YbcRows[i].C, el.GetProperty("C").GetDouble(), 1e-3, "JSON row C");
                        Check.Near(execB.YbcRows[i].Larc, el.GetProperty("Larc").GetDouble(), 1e-3, "JSON row Larc");
                        Check.Near(execB.YbcRows[i].ClrMm, el.GetProperty("Radius").GetDouble(), 1e-3, "JSON row Radius");
                        Check.Equal(0, el.GetProperty("ToolID").GetInt32(), "JSON row ToolID == 0");
                    }
                }

                // Verify CSV formatting
                string csvText = YbcExportFormatter.FormatCsv(execB.YbcRows);
                var csvLines = csvText.Split(new[] { "\r\n", "\n" }, StringSplitOptions.RemoveEmptyEntries);
                Check.Equal(5, csvLines.Length, "CSV header + 4 data rows");
                Check.Equal("Step,Y_mm,B_deg,C_deg,Larc_mm,CLR_mm,StartStation_mm,EndStation_mm", csvLines[0], "Exact CSV header");
                var row1Cols = csvLines[1].Split(',');
                Check.Equal(8, row1Cols.Length, "8 CSV columns per row");
                Check.Near(execB.YbcRows[0].Y, double.Parse(row1Cols[1], CultureInfo.InvariantCulture), 1e-2, "CSV row 1 Y_mm parses invariant");

                // Verify negative-zero canonicalization (-0.0004 -> "0.000"), non-finite guard, and Vietnamese Unicode JSON escaping
                var negZeroRow = new[]
                {
                    new YbcRowDto { StepNumber = 1, Y = 100.0, B = 45.0, C = -0.0004, Larc = 78.54, ClrMm = 100.0, StartStationMm = -0.0001, EndStationMm = 178.54 }
                };
                string negCsv = YbcExportFormatter.FormatCsv(negZeroRow);
                Check.True(!negCsv.Contains("-0.000", StringComparison.Ordinal), "CSV canonicalizes -0.0004 to 0.000 without negative zero");

                string vnPath = @"C:\Dự Án Ống\ống_cắt_laser_""#1"".STEP";
                string vnJson = YbcExportFormatter.FormatCalYbcJson(negZeroRow, 34.0, 32.0, 178.54, vnPath, "A", -0.00001);
                using (var vnDoc = JsonDocument.Parse(vnJson))
                {
                    Check.Equal(vnPath, vnDoc.RootElement.GetProperty("sourceFile").GetString(), "Vietnamese Unicode & quoted sourceFile round-trips cleanly");
                }

                bool rejectedNaN = false;
                try { YbcExportFormatter.FormatCalYbcJson(negZeroRow, double.NaN, 32.0, 178.54); }
                catch (ArgumentOutOfRangeException) { rejectedNaN = true; }
                Check.True(rejectedNaN, "FormatCalYbcJson rejects non-finite NaN values");
            }));

            cases.Add("Datum.InitialBendRollLinearAndZeroAlignAndCutFeatureDetection", () => ScopeChecks.Run(() =>
            {
                static double Wrap180(double deg)
                {
                    double w = ((deg + 180.0) % 360.0 + 360.0) % 360.0 - 180.0;
                    if (Math.Abs(w + 180.0) <= 1e-12) return 180.0;
                    return Math.Abs(w) <= 1e-12 ? 0.0 : w;
                }

                var cutPath = Path.Combine(Program.Root, "docs", "3dtube_cut.STEP");
                var cutSha = Sha256File(cutPath);
                var oriPath = Path.Combine(Program.Root, "docs", "3dtube_ori.STEP");
                var oriSha = Sha256File(oriPath);
                var outDir = Path.Combine(Program.Artifacts, "ybc-c0-align");
                Directory.CreateDirectory(outDir);

                var oriPrev = StepRoundTripVerifier.PreviewDatum(oriPath, oriSha, Guid.NewGuid().ToString("N"), "A", 0.0);
                Check.True(!oriPrev.Datum.HasLaserCutFeatures, "3dtube_ori.STEP has no laser cut features");

                foreach (var startEnd in new[] { "A", "B" })
                {
                    var p0 = StepRoundTripVerifier.PreviewDatum(cutPath, cutSha, Guid.NewGuid().ToString("N"), startEnd, 0.0);
                    Check.True(p0.Datum.HasLaserCutFeatures, "3dtube_cut.STEP reports HasLaserCutFeatures == true (" + startEnd + ")");
                    double baseDeltaC0 = p0.Datum.InitialBendRollDegrees;
                    Check.True(baseDeltaC0 > -180.0 && baseDeltaC0 <= 180.0, "InitialBendRollDegrees in (-180, 180]");

                    foreach (double theta in new[] { 37.5, -112.25, 180.0 })
                    {
                        var pTheta = StepRoundTripVerifier.PreviewDatum(cutPath, cutSha, Guid.NewGuid().ToString("N"), startEnd, theta);
                        double expected = Wrap180(baseDeltaC0 - theta);
                        double diff = Wrap180(pTheta.Datum.InitialBendRollDegrees - expected);
                        Check.Near(0.0, diff, 1e-9, "InitialBendRollDegrees varies linearly 1:1 with AngularOffsetDegrees (" + startEnd + ", theta=" + theta + ")");
                    }

                    var pSample = StepRoundTripVerifier.PreviewDatum(cutPath, cutSha, Guid.NewGuid().ToString("N"), startEnd, 37.5);
                    double alignedOffset = Wrap180(37.5 + pSample.Datum.InitialBendRollDegrees);
                    var pAligned = StepRoundTripVerifier.PreviewDatum(cutPath, cutSha, Guid.NewGuid().ToString("N"), startEnd, alignedOffset);
                    Check.Near(0.0, pAligned.Datum.InitialBendRollDegrees, 1e-6, "One-tap C0 alignment drives |DeltaC0'| < 1e-6 deg on PreviewDatum (" + startEnd + ")");

                    var execAligned = StepRoundTripVerifier.Execute(cutPath, cutSha, outDir, Guid.NewGuid().ToString("N"), startEnd, alignedOffset, false);
                    Check.Near(0.0, execAligned.Datum.InitialBendRollDegrees, 1e-6, "One-tap C0 alignment drives |DeltaC0'| < 1e-6 deg on UnbendExport (" + startEnd + ")");
                    Check.True(execAligned.Datum.HasLaserCutFeatures, "UnbendExport preserves HasLaserCutFeatures (" + startEnd + ")");
                }

                // Pure straight tube (0 bends) => DeltaC0 == 0.0
                var straightSegs = new[]
                {
                    new YbcInputSegment(0, CarrierSegmentKind.Line, Vec3.Zero, new Vec3(0, 0, 200), Vec3.ZAxis, Vec3.ZAxis, null, null, null, null, "Plain Straight")
                };
                var straightSched = YbcCalculator.ComputeFromSegments(straightSegs, 34.0, 32.0, Policy);
                Check.Near(0.0, YbcAnalyzer.ComputeInitialBendRollDegrees(null, straightSched), 1e-12, "Straight tube (0 bends) has InitialBendRollDegrees == 0");
            }));
        }

        private readonly struct YbcSpecRow
        {
            public readonly double Y;
            public readonly double BDeg;
            public readonly double CDeg;
            public readonly double Clr;
            public YbcSpecRow(double y, double bDeg, double cDeg, double clr)
            {
                Y = y; BDeg = bDeg; CDeg = cDeg; Clr = clr;
            }
        }

        private static List<YbcInputSegment> BuildWorldSegmentsFromYbc(
            IReadOnlyList<YbcSpecRow> rows,
            Vec3 worldOrigin,
            Vec3 rawFeedDir,
            Vec3 rawUpHint)
        {
            var feed = rawFeedDir.Normalize(1e-12);
            var upProj = rawUpHint - feed * rawUpHint.Dot(feed);
            var up = upProj.Normalize(1e-12);
            var pos = worldOrigin;
            var list = new List<YbcInputSegment>();
            int posIdx = 0;

            for (int i = 0; i < rows.Count; i++)
            {
                var r = rows[i];
                var dirBeforeBend = feed;
                var upForBend = up;

                if (r.Y > 1e-9)
                {
                    var nextPos = pos + feed * r.Y;
                    list.Add(new YbcInputSegment(
                        posIdx++,
                        CarrierSegmentKind.Line,
                        pos,
                        nextPos,
                        feed,
                        feed,
                        null,
                        null,
                        null,
                        null,
                        "Line"));
                    pos = nextPos;
                }

                if (r.BDeg > 1e-9)
                {
                    double bRad = r.BDeg * Math.PI / 180.0;
                    var perp = dirBeforeBend.Cross(upForBend).Normalize(1e-12);
                    var center = pos - perp * r.Clr;
                    var r0 = pos - center;
                    var endPos = center + Vec3.Rotate(r0, upForBend, bRad, Policy);
                    var endFeed = Vec3.Rotate(dirBeforeBend, upForBend, bRad, Policy).Normalize(1e-12);

                    list.Add(new YbcInputSegment(
                        posIdx++,
                        CarrierSegmentKind.Arc,
                        pos,
                        endPos,
                        dirBeforeBend,
                        endFeed,
                        center,
                        upForBend,
                        r.Clr,
                        bRad,
                        "Arc"));

                    pos = endPos;
                    feed = endFeed;
                }

                if (Math.Abs(r.CDeg) > 1e-9)
                {
                    double cRad = r.CDeg * Math.PI / 180.0;
                    var rotUp = Vec3.Rotate(upForBend, feed, cRad, Policy);
                    up = (rotUp - feed * rotUp.Dot(feed)).Normalize(1e-12);
                }
                else
                {
                    up = upForBend;
                }
            }

            return list;
        }

        private static void VerifySyntheticClosedLoop(
            IReadOnlyList<YbcSpecRow> spec,
            Vec3 origin,
            Vec3 rawFeed,
            Vec3 rawUp)
        {
            var forwardSegs = BuildWorldSegmentsFromYbc(spec, origin, rawFeed, rawUp);
            var scheduleFwd = YbcCalculator.ComputeFromSegments(forwardSegs, 34.0, 32.0, Policy);
            AssertSegmentsMatchForwardKinematics(forwardSegs, scheduleFwd, 1e-8, "Synthetic forward");

            // Reverse the exact same 3D segments and verify closed-loop reconstruction from the opposite end!
            var reversedSegs = new List<YbcInputSegment>(forwardSegs.Count);
            for (int i = 0; i < forwardSegs.Count; i++)
            {
                var s = forwardSegs[forwardSegs.Count - 1 - i];
                reversedSegs.Add(new YbcInputSegment(
                    i,
                    s.Kind,
                    s.End,
                    s.Start,
                    -s.EndTangent,
                    -s.StartTangent,
                    s.Center,
                    s.BendAxis,
                    s.RadiusMm,
                    s.SignedAngleRad.HasValue ? -s.SignedAngleRad.Value : (double?)null,
                    s.Note));
            }
            var scheduleRev = YbcCalculator.ComputeFromSegments(reversedSegs, 34.0, 32.0, Policy);
            AssertSegmentsMatchForwardKinematics(reversedSegs, scheduleRev, 1e-8, "Synthetic reversed");
        }

        private static void AssertSegmentsMatchForwardKinematics(
            IReadOnlyList<YbcInputSegment> worldSegments,
            YbcSchedule schedule,
            double tolMm,
            string label)
        {
            var recon = YbcForwardKinematics.Reconstruct(schedule, Policy);
            Check.Equal(worldSegments.Count, recon.Segments.Count, label + ": reconstructed segment count matches");

            // Build exact proper SE(3) frame [X_world, Y_world, Z_world] from world initial tangent and initial bend plane
            var p0 = worldSegments[0].Start;
            var xWorld = schedule.InitialFeedDirection;
            var zWorld = schedule.InitialBendAxis;
            var yWorld = zWorld.Cross(xWorld).Normalize(1e-12);
            Check.Near(1.0, xWorld.Cross(yWorld).Dot(zWorld), 1e-10, label + ": proper right-handed SE(3) basis (det == +1)");

            Vec3 ToWorld(Vec3 can) => p0 + xWorld * can.X + yWorld * can.Y + zWorld * can.Z;

            for (int i = 0; i < worldSegments.Count; i++)
            {
                var w = worldSegments[i];
                var c = recon.Segments[i];
                Check.Equal(w.Kind, c.Kind, label + ": segment kind at " + i);
                Check.True((ToWorld(c.Start) - w.Start).Length <= tolMm, label + ": start point match at " + i);
                Check.True((ToWorld(c.End) - w.End).Length <= tolMm, label + ": end point match at " + i);
                if (w.Kind == CarrierSegmentKind.Arc)
                {
                    Check.True((ToWorld(c.Center.Value) - w.Center.Value).Length <= tolMm, label + ": bend center match at " + i);
                }
            }
        }

        private static void AssertDatumMatchesForwardKinematics(
            DatumResult datum,
            YbcSchedule schedule,
            NumericalPolicy policy,
            string label)
        {
            var recon = YbcForwardKinematics.Reconstruct(schedule, policy);
            Check.Equal(datum.Segments.Count, recon.Segments.Count, label + ": datum segment count matches reconstructed");

            var p0 = datum.Segments[0].Start;
            var xWorld = schedule.InitialFeedDirection;
            var zWorld = schedule.InitialBendAxis;
            var yWorld = zWorld.Cross(xWorld).Normalize(1e-12);
            Check.Near(1.0, xWorld.Cross(yWorld).Dot(zWorld), 1e-10, label + ": proper SE(3) determinant == +1");

            Vec3 ToWorld(Vec3 can) => p0 + xWorld * can.X + yWorld * can.Y + zWorld * can.Z;

            double maxErr = 0.0;
            for (int i = 0; i < datum.Segments.Count; i++)
            {
                var dseg = datum.Segments[i];
                var rseg = recon.Segments[i];
                maxErr = Math.Max(maxErr, (ToWorld(rseg.Start) - dseg.Start).Length);
                maxErr = Math.Max(maxErr, (ToWorld(rseg.End) - dseg.End).Length);
                if (dseg.Kind == CarrierSegmentKind.Arc)
                {
                    var cseg = datum.Scope.Chain.Segments[dseg.SourceSegmentIndex];
                    maxErr = Math.Max(maxErr, (ToWorld(rseg.Center.Value) - cseg.Center.Value).Length);

                    // Also check arc midpoint!
                    double sweep = cseg.SignedAngleRad.Value * (datum.Segments[0].SourceSegmentIndex != 0 ? -1.0 : 1.0);
                    var worldMid = cseg.Center.Value + Vec3.Rotate(dseg.Start - cseg.Center.Value, cseg.BendAxis.Value, 0.5 * sweep, policy);
                    maxErr = Math.Max(maxErr, (ToWorld(rseg.Midpoint) - worldMid).Length);
                }
            }
            Check.True(maxErr <= 5e-4, label + ": 3D forward kinematics closed-loop max error " + maxErr.ToString("E4", CultureInfo.InvariantCulture) + " mm <= 0.0005 mm");
        }

        private static string Sha256File(string path)
        {
            using (var stream = File.OpenRead(path))
                return Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
        }
    }
}
