using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using Tube.Cad;
using Tube.Testing;

namespace Tube.Checks
{
    internal static class TrigPhaseChecks
    {
        internal static readonly string[] B90Regions = {
            "piece-6/final-35/assembly", "piece-6/final-35/source-15",
            "piece-6/final-1/assembly", "piece-6/final-1/source-16"
        };

        internal static void Add(IDictionary<string, Action> cases)
        {
            cases.Add("Validation.CirclePhaseRationalAnchors", () =>
            {
                using var anchors = JsonDocument.Parse(File.ReadAllText(Path.Combine(Program.Root, "docs", "trig-phase-anchors.json")));
                var results = new List<object>();
                foreach (var row in anchors.RootElement.GetProperty("anchors").EnumerateArray())
                {
                    double x = row.GetProperty("x").GetDouble();
                    var (s, c) = IntervalTrig.SinCosPhase(BoundInterval.Exact(x));
                    Check.True(s.Lo <= row.GetProperty("sinLo").GetDouble() && s.Hi >= row.GetProperty("sinHi").GetDouble(), "Independent rational sine enclosure at " + x);
                    Check.True(c.Lo <= row.GetProperty("cosLo").GetDouble() && c.Hi >= row.GetProperty("cosHi").GetDouble(), "Independent rational cosine enclosure at " + x);
                    Check.True(s.Hi - s.Lo < 1e-9 && c.Hi - c.Lo < 1e-9, "Moderate phases retain useful outward enclosures");
                    results.Add(new { x, sinLo = s.Lo, sinHi = s.Hi, cosLo = c.Lo, cosHi = c.Hi });
                }
                File.WriteAllText(Path.Combine(Program.Artifacts, "phase-rational-anchors.json"), JsonSerializer.Serialize(results));
            });
            cases.Add("Validation.CirclePhaseIntervalsAndGuards", () =>
            {
                void Contains(BoundInterval bound, double value, string message) => Check.True(bound.Lo <= value && value <= bound.Hi, message);
                var aroundPi = IntervalTrig.SinCosPhase(new BoundInterval(9, 10));
                Contains(aroundPi.Sin, 0, "Interval includes interior sine zero at3pi");
                Contains(aroundPi.Cos, -1, "Interval includes interior cosine minimum at3pi");
                var aroundPeak = IntervalTrig.SinCosPhase(new BoundInterval(13, 15));
                Contains(aroundPeak.Sin, 1, "Interval includes interior sine maximum at9pi/2");
                Contains(aroundPeak.Cos, 0, "Interval includes interior cosine zero at9pi/2");
                var broad = IntervalTrig.SinCosPhase(new BoundInterval(-32, 32));
                foreach (var bound in new[] { broad.Sin, broad.Cos })
                {
                    Contains(bound, -1, "Broad interval must retain the full negative extremum");
                    Contains(bound, 1, "Broad interval must retain the full positive extremum");
                }
                var underflow = IntervalTrig.SinCosPhase(new BoundInterval(-double.Epsilon, 16));
                Contains(underflow.Sin, 0, "Outward scaling preserves a subnormal lower endpoint");
                Contains(underflow.Cos, 1, "Outward scaling preserves the interior zero phase");
                foreach (double x in new[] { 1048576.0, -1048576.0, Math.BitDecrement(1048576.0), -Math.BitDecrement(1048576.0) })
                {
                    var (s, c) = IntervalTrig.SinCosPhase(BoundInterval.Exact(x));
                    // libm is a sanity witness here, not a bound/certification oracle.
                    Contains(s, Math.Sin(x), "Sanity at the inclusive phase guard"); Contains(c, Math.Cos(x), "Sanity at the inclusive phase guard");
                    Check.True(s.Lo >= -1 && s.Hi <= 1 && c.Lo >= -1 && c.Hi <= 1, "Every lift intersects the independently known unit range");
                }
                foreach (var interval in new[] { BoundInterval.Exact(Math.BitIncrement(1048576.0)), BoundInterval.Exact(-Math.BitIncrement(1048576.0)), new BoundInterval(-1e300, 1e300) })
                {
                    bool rejected = false;
                    try { IntervalTrig.SinCosPhase(interval); } catch (BoundUnavailable) { rejected = true; }
                    Check.True(rejected, "Unsupported phase range fails closed");
                }
                bool baseRejected = false;
                try { IntervalTrig.SinCos(new BoundInterval(8, 8.01)); } catch (BoundUnavailable) { baseRejected = true; }
                Check.True(baseRejected, "Existing audited base trig contract remains unchanged");
            });
            cases.Add("Validation.CylinderPhaseSuppliedB90", () => ScopeChecks.Run(() =>
            {
                using var input = ScopeChecks.Import("3dtube_cut.STEP");
                var hash = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(input.SourcePath))).ToLowerInvariant();
                var source = PartitionTopology.Fingerprint(input.Shape);
                using var pieces = TubeUnbender.Unbend(input.Shape, CarrierChecks.Policy(input.Facts), hash, "B", Math.PI / 2);
                using var joined = SolidAssembler.Join(pieces);
                var before = PartitionTopology.Fingerprint(joined.Shape);
                var result = GeometryVerifier.Verify(joined);
                File.WriteAllText(Path.Combine(Program.Artifacts, "cut.phase-b90.json"), JsonSerializer.Serialize(result));
                Check.Equal(source, PartitionTopology.Fingerprint(input.Shape), "Phase verification cannot mutate source geometry");
                Check.Equal(before, PartitionTopology.Fingerprint(joined.Shape), "Phase verification cannot mutate final geometry");
                Check.Equal(hash, result.SourceSha256, "Actual B90 result retains input identity");
                Check.True(result.Status == "Unverified" && !result.GeometryCertified && result.MaximumErrorUpperBoundMm == null,
                    "Local boundary bounds cannot certify unresolved full-job references");
                Check.True(result.Metrics.All(m => m.Status != "Failed"), "Nominal B90 has no Failed metric");
                foreach (string region in B90Regions)
                foreach (string suffix in new[] { "/trim", "/surface", "/3d-trims" })
                {
                    var metric = result.Metrics.Single(m => m.Region == region + suffix);
                    Check.True(metric.Status == "Verified" && metric.UpperBoundMm.HasValue && metric.UpperBoundMm < 1e-8,
                        "Actual B90 matched domain needs an independent tight bound: " + region + suffix + ": " + metric.Reason);
                }
                Check.Equal(54, result.Metrics.Count(m => m.Region.EndsWith("/trim", StringComparison.Ordinal) && m.Status == "Verified"),
                    "Phase bounds do not change exact UV correspondence acceptance");
            }));
        }
    }
}
