using System;
using System.Collections.Generic;
using Tube.Domain;
using Tube.Testing;

namespace Tube.Checks
{
    internal static class MathChecks
    {
        private static readonly NumericalPolicy Policy = NumericalPolicy.Create(1e-7, 1e-7, 1500, 34);
        internal static void Add(IDictionary<string, Action> cases)
        {
            cases.Add("Math.NonIdentityForwardInverseOracle", () =>
            {
                var frame = new Frame(new Vec3(10, 20, 30), Vec3.YAxis, Vec3.ZAxis, Vec3.XAxis, Policy);
                var transform = new StationedTransform(frame, 100);
                var source = new Vec3(12, 23, 34);
                Near(new Vec3(3, 4, 102), transform.ToStraight(source));
                Near(source, transform.ToSource(new Vec3(3, 4, 102)));
                Check.True((transform.ToSource(source) - source).Length > 1, "Inverse(source) must not masquerade as inverse(output)");
                var other = new Vec3(-3, 50, 27);
                Check.Near((other - source).Length, (transform.ToStraight(other) - transform.ToStraight(source)).Length, 1e-10, "Rigid distance preservation");
            });
            cases.Add("Math.InitialDatumAndOffset", () =>
            {
                var frame = Frame.Initial(Vec3.Zero, Vec3.ZAxis, 0, Policy);
                Near(Vec3.XAxis, frame.R); Near(Vec3.YAxis, frame.S);
                var offset = Frame.Initial(Vec3.Zero, Vec3.ZAxis, Math.PI / 2, Policy);
                Near(new Vec3(0, -17, 30), new StationedTransform(offset, 0).ToStraight(new Vec3(17, 0, 30)));
                Check.Near(1, offset.R.Cross(offset.S).Dot(offset.T), 1e-12, "Proper rotation determinant");
                PolicyChecks.ExpectFailure(() => new Frame(Vec3.Zero, Vec3.XAxis, Vec3.YAxis, -Vec3.ZAxis, Policy));
            });
            cases.Add("Math.RodriguesAndBendLength", () =>
            {
                Near(Vec3.YAxis, Vec3.Rotate(Vec3.XAxis, Vec3.ZAxis, Math.PI / 2, Policy));
                Check.Near(157.07963267948966, GeometryMath.BendLength(100, Math.PI / 2), 1e-10, "CLR times angle, not chord");
                Check.Near(0.168517, 2 * Math.Asin(0.05 / 34) * 180 / Math.PI, 5e-7, "Clocking chord oracle");
                PolicyChecks.ExpectFailure(() => GeometryMath.BendLength(0, 1));
                PolicyChecks.ExpectFailure(() => GeometryMath.BendLength(100, 0));
                PolicyChecks.ExpectFailure(() => GeometryMath.BendLength(100, double.NaN));
            });
            cases.Add("Math.NonPlanarDownstreamMarkers", () =>
            {
                var first = Frame.Initial(new Vec3(0, 0, 100), Vec3.ZAxis, 0, Policy);
                var second = first.AroundArc(new Vec3(100, 0, 100), Vec3.YAxis, Math.PI / 2, Policy);
                var third = second.At(new Vec3(300, 0, 200), Policy).AroundArc(new Vec3(300, 100, 200), Vec3.ZAxis, Math.PI / 2, Policy);
                Near(new Vec3(100, 0, 200), second.Origin); Near(new Vec3(400, 100, 200), third.Origin);
                var t2 = new StationedTransform(second, 257.07963267948966);
                var t3 = new StationedTransform(third, 614.1592653589793);
                Near(new Vec3(17, 0, 287.07963267948966), t2.ToStraight(new Vec3(130, 0, 183)));
                Near(new Vec3(0, 17, 317.07963267948966), t2.ToStraight(new Vec3(160, 17, 200)));
                Near(new Vec3(17, 0, 644.1592653589793), t3.ToStraight(new Vec3(400, 130, 183)));
                Near(new Vec3(0, 17, 674.1592653589793), t3.ToStraight(new Vec3(383, 160, 200)));
                var badReset = Frame.Initial(third.Origin, third.T, 0, Policy);
                Check.True((new StationedTransform(badReset, t3.StationMm).ToStraight(new Vec3(400, 130, 183)) - new Vec3(17, 0, 644.1592653589793)).Length > 1, "Frame reset mutation detected");
            });
            cases.Add("Math.ReverseEndAndOffsetMarkers", () =>
            {
                var reverse = Frame.Initial(new Vec3(400, 200, 200), -Vec3.YAxis, 0, Policy);
                Near(new Vec3(-17, 0, 70), new StationedTransform(reverse, 0).ToStraight(new Vec3(400, 130, 183)));
                Near(new Vec3(0, 17, 40), new StationedTransform(reverse, 0).ToStraight(new Vec3(383, 160, 200)));
                var offset = Frame.Initial(reverse.Origin, reverse.T, Math.PI / 2, Policy);
                Near(new Vec3(0, 17, 70), new StationedTransform(offset, 0).ToStraight(new Vec3(400, 130, 183)));
                var previous = reverse.At(new Vec3(400, 100, 200), Policy).AroundArc(new Vec3(300, 100, 200), Vec3.ZAxis, -Math.PI / 2, Policy);
                var transform = new StationedTransform(previous, 257.07963267948966);
                Near(new Vec3(-17, 0, 427.07963267948966), transform.ToStraight(new Vec3(130, 0, 183)));
                Near(new Vec3(0, 17, 397.07963267948966), transform.ToStraight(new Vec3(160, 17, 200)));
            });
            cases.Add("Math.Bend180AndInvalidVectors", () =>
            {
                var frame = Frame.Initial(new Vec3(0, 0, 100), Vec3.ZAxis, 0, Policy).AroundArc(new Vec3(100, 0, 100), Vec3.YAxis, Math.PI, Policy);
                Near(new Vec3(200, 0, 100), frame.Origin); Near(-Vec3.ZAxis, frame.T);
                PolicyChecks.ExpectFailure(() => new Vec3(double.NaN, 0, 0));
                PolicyChecks.ExpectFailure(() => Vec3.Zero.Normalize(Policy.RelativeFloor));
            });
            cases.Add("Math.StationAccumulationUsesArcLength", () =>
            {
                double station = 0;
                station = GeometryMath.AdvanceLineStation(station, 100);
                station = GeometryMath.AdvanceBendStation(station, 100, Math.PI / 2);
                station = GeometryMath.AdvanceLineStation(station, 200);
                station = GeometryMath.AdvanceBendStation(station, 100, Math.PI / 2);
                station = GeometryMath.AdvanceLineStation(station, 100);
                Check.Near(714.1592653589793, station, 1e-10, "Independent nonplanar developed length");
                PolicyChecks.ExpectFailure(() => GeometryMath.AdvanceLineStation(-1, 100));
                PolicyChecks.ExpectFailure(() => GeometryMath.AdvanceLineStation(0, 0));
                PolicyChecks.ExpectFailure(() => GeometryMath.AdvanceLineStation(0, double.NaN));
            });
        }
        private static void Near(Vec3 expected, Vec3 actual)
        {
            Check.Near(expected.X, actual.X, 1e-10, "X"); Check.Near(expected.Y, actual.Y, 1e-10, "Y"); Check.Near(expected.Z, actual.Z, 1e-10, "Z");
        }
    }
}
