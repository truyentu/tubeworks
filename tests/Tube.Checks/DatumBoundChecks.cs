using System;
using System.Collections.Generic;
using System.Linq;
using Tube.Cad;
using Tube.Domain;
using Tube.Testing;

namespace Tube.Checks
{
    internal static class DatumBoundChecks
    {
        private static NumericalPolicy Policy => DatumChecks.Policy;
        private static void Contains(BoundInterval interval, double value, string message)
        { Check.True(interval.Lo <= value && interval.Hi >= value, message); }
        private static CarrierSegment Line(Vec3? a, Vec3? b, Vec3 t) => new CarrierSegment(CarrierSegmentKind.Line, a, b, t, t, null, null, null, null, null, Array.Empty<int>(), Array.Empty<int>());
        private static CarrierSegment Arc(Vec3 a, Vec3 b, Vec3 t0, Vec3 t1, Vec3 c, Vec3 k) => new CarrierSegment(CarrierSegmentKind.Arc, a, b, t0, t1, c, k, 100, Math.PI / 2, null, Array.Empty<int>(), Array.Empty<int>());
        private static DatumResult Pack(CarrierSegment[] source, DatumSegment[] segments, Vec3 a, Vec3 b, Vec3 ta, Vec3 tb, string start = "A", double offset = 0)
        {
            var chain = new CarrierChain(16, 17, source, Array.Empty<CarrierInterface>(), Array.Empty<SurfacePatch>(), Array.Empty<int>());
            var range = new DirectionalRange(0, 1, 1e-7);
            return new DatumResult(new ScopeResult(chain, Array.Empty<int>()), new TerminalEnvelope("A", 0, a, -ta, range),
                new TerminalEnvelope("B", source.Length - 1, b, tb, range), start, DatumChecks.Hash, offset, false, segments);
        }
        private static DatumResult Nonplanar()
        {
            var p = new[] { Vec3.Zero, new Vec3(0, 0, 100), new Vec3(100, 0, 200), new Vec3(300, 0, 200), new Vec3(400, 100, 200), new Vec3(400, 200, 200) };
            var source = new[] { Line(null, p[1], Vec3.ZAxis), Arc(p[1], p[2], Vec3.ZAxis, Vec3.XAxis, new Vec3(100, 0, 100), Vec3.YAxis),
                Line(p[2], p[3], Vec3.XAxis), Arc(p[3], p[4], Vec3.XAxis, Vec3.YAxis, new Vec3(300, 100, 200), Vec3.ZAxis), Line(p[4], null, Vec3.YAxis) };
            // Fixed-coordinate oracle: no Initial/AroundArc/unbender supplies these axes.
            var r = new[] { Vec3.XAxis, Vec3.XAxis, -Vec3.ZAxis, -Vec3.ZAxis, -Vec3.ZAxis, -Vec3.ZAxis };
            var s = new[] { Vec3.YAxis, Vec3.YAxis, Vec3.YAxis, Vec3.YAxis, -Vec3.XAxis, -Vec3.XAxis };
            var t = new[] { Vec3.ZAxis, Vec3.ZAxis, Vec3.XAxis, Vec3.XAxis, Vec3.YAxis, Vec3.YAxis };
            var stations = new[] { 0.0, 100, 257.07963267948966, 457.07963267948966, 614.1592653589793, 714.1592653589793 };
            var segments = Enumerable.Range(0, 5).Select(i => new DatumSegment(i, source[i].Kind, p[i], p[i + 1], stations[i], stations[i + 1],
                new Frame(p[i], r[i], s[i], t[i], Policy), new Frame(p[i + 1], r[i + 1], s[i + 1], t[i + 1], Policy))).ToArray();
            return Pack(source, segments, p[0], p[5], Vec3.ZAxis, Vec3.YAxis);
        }
        private static DatumResult Change(DatumResult value, Func<DatumSegment, int, DatumSegment> change) => new DatumResult(value.Scope, value.EndA, value.EndB,
            value.StartEndId, value.SourceSha256, value.AngularOffsetRad, false, value.Segments.Select(change));
        internal static void Add(IDictionary<string, Action> cases)
        {
            cases.Add("Validation.DatumTrigIndependentAnchors", () =>
            {
                var anchors = new[] { (0.0, 0.0, 1.0), (1e-9, 1e-9, 1.0),
                    (Math.PI / 2, 1.0, 6.123233995736766e-17), (8.0, 0.9893582466233818, -0.14550003380861354), (-8.0, -0.9893582466233818, -0.14550003380861354) };
                foreach (var (x, sine, cosine) in anchors)
                {
                    var (a, b) = IntervalTrig.SinCos(BoundInterval.Exact(x));
                    // Decimal anchors have their own last-bit rounding uncertainty.
                    Check.True(a.Lo <= sine + 2e-16 && a.Hi >= sine - 2e-16 && a.Hi - a.Lo < 1e-9, "Independent sine anchor");
                    Check.True(b.Lo <= cosine + 2e-16 && b.Hi >= cosine - 2e-16 && b.Hi - b.Lo < 1e-9, "Independent cosine anchor");
                }
                var (sinRange, cosRange) = IntervalTrig.SinCos(new BoundInterval(-0.01, 0.01));
                Contains(sinRange, 0, "Whole-domain sine includes interior"); Contains(cosRange, 1, "Whole-domain cosine includes interior maximum");
                Check.True(sinRange.Lo < -0.009999 && sinRange.Hi > 0.009999, "Input interval, not endpoint sample");
                bool rejected = false;
                try { IntervalTrig.SinCos(new BoundInterval(8, 8.01)); } catch (BoundUnavailable) { rejected = true; }
                Check.True(rejected, "No unproved argument reduction");
            });
            cases.Add("Validation.DatumKnownNormAndStations", () =>
            {
                var end = new Vec3(3, 4, 0); var t = new Vec3(0.6, 0.8, 0);
                var f0 = new Frame(Vec3.Zero, Vec3.ZAxis, new Vec3(0.8, -0.6, 0), t, Policy);
                var f1 = f0.At(end, Policy);
                var datum = Pack(new[] { Line(null, null, t) }, new[] { new DatumSegment(0, CarrierSegmentKind.Line, Vec3.Zero, end, 0, 5, f0, f1) }, Vec3.Zero, end, t, t);
                var result = DatumBoundVerifier.Verify(datum, Policy);
                Check.Equal("Verified", result.Status, "Independent3-4-5station/frame arithmetic");
                Check.True(result.Metrics.Where(m => m.Kind == "Stations").All(m => m.UpperBoundMm < 1e-10), "Exact norm and zero-start bounds");
                Check.True(result.ReferenceScope.Contains("stored") && result.ReferenceScope.Contains("conditional"), "Reference limitation travels with report");
            });
            cases.Add("Validation.DatumNonplanarFrameOracle", () =>
            {
                var result = DatumBoundVerifier.Verify(Nonplanar(), Policy);
                Check.Equal("Verified", result.Status, "Fixed nonplanar stations and all transported frames");
                Check.True(result.Metrics.Count(m => m.Kind == "Clocking") == 10, "Both endpoints of every segment participate");
                Check.True(result.Metrics.All(m => m.UpperBoundMm < 1e-7), "Arithmetic has tight outward enclosures");
            });
            cases.Add("Validation.DatumStationMutations", () =>
            {
                foreach (var shift in new[] { 0.02, 0.06 })
                {
                    var datum = Change(Nonplanar(), (s, i) => new DatumSegment(s.SourceSegmentIndex, s.Kind, s.Start, s.End, s.StartStationMm + shift, s.EndStationMm + shift, s.StartFrame, s.EndFrame));
                    var result = DatumBoundVerifier.Verify(datum, Policy);
                    Check.Equal(shift < 0.05 ? "Verified" : "Failed", result.Status, "Station shift compared with independently summed carrier");
                    Check.True(result.Metrics.Where(m => m.Kind == "Stations").Any(m => m.LowerBoundMm > shift - 1e-8 && m.UpperBoundMm < shift + 1e-8), "Quantitative error, not only equality");
                }
            });
            cases.Add("Validation.DatumFrameResetAndOrderMutations", () =>
            {
                var reset = Change(Nonplanar(), (s, i) => i == 4 ? new DatumSegment(s.SourceSegmentIndex, s.Kind, s.Start, s.End, s.StartStationMm, s.EndStationMm,
                    new Frame(s.Start, Vec3.ZAxis, Vec3.XAxis, Vec3.YAxis, Policy), new Frame(s.End, Vec3.ZAxis, Vec3.XAxis, Vec3.YAxis, Policy)) : s);
                Check.Equal("Failed", DatumBoundVerifier.Verify(reset, Policy).Status, "Downstream180degree clock reset");
                var order = Change(Nonplanar(), (s, i) => new DatumSegment(i == 2 ? 0 : s.SourceSegmentIndex, s.Kind, s.Start, s.End, s.StartStationMm, s.EndStationMm, s.StartFrame, s.EndFrame));
                Check.Equal("Failed", DatumBoundVerifier.Verify(order, Policy).Status, "Source index duplicate is mandatory correspondence failure");
                var moved = Change(Nonplanar(), (s, i) => i != 4 ? s : new DatumSegment(s.SourceSegmentIndex, s.Kind, s.Start + new Vec3(1, 0, 0), s.End, s.StartStationMm, s.EndStationMm, s.StartFrame, s.EndFrame));
                Check.Equal("Failed", DatumBoundVerifier.Verify(moved, Policy).Status, "Stored start not used as its own reference");
            });
            cases.Add("Validation.DatumProjectionAmbiguity", () =>
            {
                var t = new Vec3(1e-6, 0, Math.Sqrt(1 - 1e-12)); var end = t * 100;
                var f = new Frame(Vec3.Zero, new Vec3(t.Z, 0, -t.X), Vec3.YAxis, t, Policy);
                var datum = Pack(new[] { Line(null, null, t) }, new[] { new DatumSegment(0, CarrierSegmentKind.Line, Vec3.Zero, end, 0, 100, f, f.At(end, Policy)) }, Vec3.Zero, end, t, t);
                var result = DatumBoundVerifier.Verify(datum, Policy);
                Check.Equal("Unverified", result.Status, "Projection threshold not resolvable from broad interval");
                Check.True(result.Metrics.Any(m => m.Reason != null && m.Reason.Contains("projection")), "Branch limitation explicit");
            });
            cases.Add("Validation.DatumNativeReverseOffsetBounds", () => ScopeChecks.Run(() =>
            {
                using (var tube = CarrierFixtureBuilder.Nonplanar())
                {
                    var policy = CarrierChecks.Policy(SolidInspector.Inspect(tube));
                    foreach (var end in new[] { "A", "B" }) foreach (var angle in new[] { 0.0, Math.PI / 2 })
                    {
                        var datum = DatumResolver.Resolve(tube, policy, DatumChecks.Hash, end, angle);
                        var result = DatumBoundVerifier.Verify(datum, policy);
                        Check.Equal("Verified", result.Status, "Actual native A/B+offset independent arithmetic");
                        Check.True(result.Metrics.All(m => m.UpperBoundMm < 1e-6), "Bounded transport roundoff");
                        System.IO.File.WriteAllText(System.IO.Path.Combine(Program.Artifacts, "datum-bound-" + end + "-" + angle + ".json"), System.Text.Json.JsonSerializer.Serialize(result));
                    }
                }
            }));
            cases.Add("Validation.DatumMalformedTerminalOwnership", () =>
            {
                var d = Nonplanar();
                var bad = new DatumResult(d.Scope, d.EndA, new TerminalEnvelope("B", 0, d.EndB.Marker, d.EndB.OutwardTangent, d.EndB.Projection), "A", d.SourceSha256, 0, false, d.Segments);
                Check.Equal("Failed", DatumBoundVerifier.Verify(bad, Policy).Status, "Duplicate terminal owners produce a report, not an unhandled LINQ exception");
            });
            cases.Add("Validation.DatumSingleLineReverseOffset", () =>
            {
                var a = Vec3.Zero; var b = new Vec3(0, 0, 100);
                var f = new Frame(b, -Vec3.YAxis, -Vec3.XAxis, -Vec3.ZAxis, Policy);
                var datum = Pack(new[] { Line(null, null, Vec3.ZAxis) }, new[] { new DatumSegment(0, CarrierSegmentKind.Line, b, a, 0, 100, f, f.At(a, Policy)) },
                    a, b, Vec3.ZAxis, Vec3.ZAxis, "B", Math.PI / 2);
                Check.Equal("Verified", DatumBoundVerifier.Verify(datum, Policy).Status, "Single-line reverse inferred from tangent, not identical terminal owner indices");
            });
        }
    }
}
