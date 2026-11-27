using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Tube.Domain;

namespace Tube.Cad
{
    public sealed class DatumArithmeticVerification
    {
        public string MethodVersion => "p11b-datum-interval-1";
        public string ReferenceScope => "Exact real values of stored carrier/terminal data; conditional on separate source recognition and CutEnvelope bounds";
        public IReadOnlyList<ValidationMetric> Metrics { get; }
        public string Status => Metrics.Any(m => m.Status == "Failed") ? "Failed" : Metrics.All(m => m.Status == "Verified") ? "Verified" : "Unverified";
        internal DatumArithmeticVerification(IEnumerable<ValidationMetric> metrics)
        { var rows = metrics.ToArray(); if (rows.Length == 0 || rows.Any(m => m == null)) throw new ArgumentException("Datum metrics required."); Metrics = Array.AsReadOnly(rows); }
    }
    public static class DatumBoundVerifier
    {
        public static DatumArithmeticVerification Verify(DatumResult datum, NumericalPolicy policy)
        {
            if (datum == null) throw new ArgumentNullException(nameof(datum));
            if (policy == null) throw new ArgumentNullException(nameof(policy));
            var rows = new List<ValidationMetric>();
            try { VerifyCore(datum, policy, rows); }
            catch (BoundUnavailable e)
            {
                foreach (var kind in new[] { "Stations", "Clocking", "DatumPose" })
                    rows.Add(new ValidationMetric(kind, "datum/unresolved", 0, null, "Independent interval reconstruction incomplete", e.Message));
            }
            return new DatumArithmeticVerification(rows);
        }
        private static void VerifyCore(DatumResult datum, NumericalPolicy policy, List<ValidationMetric> rows)
        {
            var chain = datum.Scope.Chain; int n = chain.Segments.Count;
            void Fail(string reason) => rows.Add(new ValidationMetric("DatumPose", "datum/correspondence", 0, 0, "Independent traversal structure", reason, true));
            if (n == 0 || datum.Segments.Count != n || datum.StartEndId != "A" && datum.StartEndId != "B"
                || datum.EndA == null || datum.EndB == null || datum.EndA.Id != "A" || datum.EndB.Id != "B"
                || chain.Segments[0].Kind != CarrierSegmentKind.Line || chain.Segments[n - 1].Kind != CarrierSegmentKind.Line)
            { Fail("Malformed source chain, terminal labels or traversal count."); return; }
            var ends = new[] { datum.EndA, datum.EndB };
            TerminalEnvelope first, last;
            if (n == 1)
            {
                var t = BoundVector.From(chain.Segments[0].StartTangent).Unit(policy.RelativeFloor);
                var direction = BoundVector.From(ends[0].OutwardTangent).Dot(t);
                if (direction.Hi < 0) { first = ends[0]; last = ends[1]; }
                else if (direction.Lo > 0) { first = ends[1]; last = ends[0]; }
                else throw new BoundUnavailable("Single-line terminal orientation includes zero.");
                if (first.SourceSegmentIndex != 0 || last.SourceSegmentIndex != 0) { Fail("Single-line terminal owner changed."); return; }
            }
            else
            {
                if (ends.Count(e => e.SourceSegmentIndex == 0) != 1 || ends.Count(e => e.SourceSegmentIndex == n - 1) != 1)
                { Fail("Terminals must belong to opposite source-chain ends."); return; }
                first = ends.Single(e => e.SourceSegmentIndex == 0);
                last = ends.Single(e => e.SourceSegmentIndex == n - 1);
            }
            var selected = datum.StartEndId == "A" ? datum.EndA : datum.EndB;
            bool reverse = ReferenceEquals(selected, last);
            var t0 = BoundVector.From(selected.OutwardTangent) * BoundInterval.Exact(-1);
            var frame = Initial(t0, datum.AngularOffsetRad, policy); var station = BoundInterval.Exact(0);
            for (int position = 0; position < n; position++)
            {
                int index = reverse ? n - 1 - position : position; var source = chain.Segments[index]; var actual = datum.Segments[position];
                if (actual == null || actual.SourceSegmentIndex != index || actual.Kind != source.Kind || actual.StartFrame == null || actual.EndFrame == null)
                { Fail("Changed source index, kind, order or missing frame at position" + position + "."); return; }
                if ((!source.Start.HasValue && index != 0) || (!source.End.HasValue && index != n - 1))
                { Fail("Missing nonterminal source endpoint."); return; }
                var a = BoundVector.From(source.Start ?? first.Marker); var b = BoundVector.From(source.End ?? last.Marker);
                var start = reverse ? b : a; var end = reverse ? a : b;
                var startFrame = frame; BoundInterval length;
                string region = "datum/segment-" + index;
                if (source.Kind == CarrierSegmentKind.Line)
                {
                    length = (end - start).Norm;
                    var direction = (end - start).Unit(policy.RecognizeLinearMm);
                    Add(rows, "DatumPose", region + "/line-tangent", (direction - frame.T).Norm * length,
                        "Conditional stored line traversal: unit endpoint direction versus independently transported tangent, displacement over full line length");
                }
                else
                {
                    if (!source.RadiusMm.HasValue || source.RadiusMm <= 0 || !source.SignedAngleRad.HasValue || !source.BendAxis.HasValue || !source.Center.HasValue)
                        throw new BoundUnavailable("Missing positive CLR, signed sweep, center or bend axis.");
                    double angle = source.SignedAngleRad.Value * (reverse ? -1 : 1);
                    if (!double.IsFinite(angle) || Math.Abs(angle) <= 0) throw new BoundUnavailable("Nonfinite or zero source sweep.");
                    length = BoundInterval.Exact(source.RadiusMm.Value) * BoundInterval.Exact(Math.Abs(angle));
                    var k = BoundVector.From(source.BendAxis.Value).Unit(policy.RelativeFloor); var trig = IntervalTrig.SinCos(BoundInterval.Exact(angle));
                    var center = BoundVector.From(source.Center.Value);
                    Add(rows, "DatumPose", region + "/arc-closure", (center + Rotate(start - center, k, trig) - end).Norm,
                        "Conditional stored arc endpoints versus independently bounded Rodrigues rotation");
                    frame = new Axes(Rotate(frame.R, k, trig), Rotate(frame.S, k, trig), Rotate(frame.T, k, trig));
                }
                if (length.Lo <= 0) throw new BoundUnavailable("No positive conditional segment length.");
                var next = station + length;
                var errors = new[] { Abs(BoundInterval.Exact(actual.StartStationMm) - station), Abs(BoundInterval.Exact(actual.EndStationMm) - next),
                    Abs((BoundInterval.Exact(actual.EndStationMm) - BoundInterval.Exact(actual.StartStationMm)) - length) };
                Add(rows, "Stations", region, Maximum(errors), "Conditional stored carrier/endpoints: outward line norms or CLR*absolute sweep and independent station sums");
                if (!double.IsFinite(chain.OuterDiameterMm) || chain.OuterDiameterMm <= 0) throw new BoundUnavailable("Positive nominal OD required for datum displacement.");
                var radius = BoundInterval.Exact(chain.OuterDiameterMm) / BoundInterval.Exact(2);
                var rho = length + radius;
                Endpoint(rows, actual.Start, actual.StartFrame, actual.StartStationMm, start, startFrame, station, radius, rho, region + "/start");
                Endpoint(rows, actual.End, actual.EndFrame, actual.EndStationMm, end, frame, next, radius, rho, region + "/end");
                station = next;
            }
        }
        private readonly struct Axes
        {
            internal readonly BoundVector R, S, T;
            internal Axes(BoundVector r, BoundVector s, BoundVector t) { R = r; S = s; T = t; }
        }
        private static Axes Initial(BoundVector tangent, double offset, NumericalPolicy policy)
        {
            var t = tangent.Unit(policy.RelativeFloor); var z = BoundVector.From(0, 0, 1);
            var projection = z - t * t.Dot(z); var norm = projection.Norm;
            if (norm.Hi < policy.ReferenceProjectionFloor)
            { var x = BoundVector.From(1, 0, 0); projection = x - t * t.Dot(x); }
            else if (norm.Lo < policy.ReferenceProjectionFloor) throw new BoundUnavailable("Initial reference projection interval straddles branch threshold.");
            var r = projection.Unit(policy.RelativeFloor); var s = t.Cross(r).Unit(policy.RelativeFloor);
            var (sin, cos) = IntervalTrig.SinCos(BoundInterval.Exact(offset));
            return new Axes(r * cos + s * sin, s * cos - r * sin, t);
        }
        private static BoundVector Rotate(BoundVector v, BoundVector k, (BoundInterval Sin, BoundInterval Cos) angle)
            => v * angle.Cos + k.Cross(v) * angle.Sin + k * (k.Dot(v) * (BoundInterval.Exact(1) - angle.Cos));
        private static BoundInterval Abs(BoundInterval v) => new BoundInterval(v.AbsMin, v.AbsMax);
        private static BoundInterval Maximum(params BoundInterval[] values) => new BoundInterval(values.Max(v => v.Lo), values.Max(v => v.Hi));
        private static void Add(List<ValidationMetric> rows, string kind, string region, BoundInterval error, string method)
            => rows.Add(new ValidationMetric(kind, region, Math.Max(0, error.Lo), error.Hi, method));
        private static void Endpoint(List<ValidationMetric> rows, Vec3 point, Frame actual, double actualStation, BoundVector idealOrigin, Axes ideal,
            BoundInterval station, BoundInterval radius, BoundInterval rho, string region)
        {
            var dr = (BoundVector.From(actual.R) - ideal.R).Norm; var ds = (BoundVector.From(actual.S) - ideal.S).Norm; var dt = (BoundVector.From(actual.T) - ideal.T).Norm;
            var clockLower = radius * BoundInterval.Exact(Math.Max(dr.Lo, ds.Lo)); var clockUpper = radius * (dr + ds);
            Add(rows, "Clocking", region, new BoundInterval(Math.Max(0, clockLower.Lo), clockUpper.Hi),
                "Conditional nominal-radius parameter-corresponded radial displacement; independent interval axes, full angular domain (not circle Hausdorff)");
            var originError = (BoundVector.From(actual.Origin) - idealOrigin).Norm;
            var stationError = Abs(BoundInterval.Exact(actualStation) - station);
            var upper = originError + stationError + rho * (dr + ds + dt);
            // q=p-actual.Origin with |q|<=rho; independent ideal axes form a proper
            // orthonormal frame over the reals. This is a declared ball domain,
            // not a proof that arbitrary source cuts lie inside it.
            Add(rows, "DatumPose", region, new BoundInterval(0, upper.Hi),
                "Conditional rigid-pose displacement for |p-actual frame origin|<=rho=" + rho.Hi.ToString("R", CultureInfo.InvariantCulture) + "mm; source membership requires CarrierReference/Section");
            Add(rows, "DatumPose", region + "/endpoint", (BoundVector.From(point) - idealOrigin).Norm,
                "Datum endpoint against stored source-chain endpoint, independently of its frame origin");
        }
    }
}
