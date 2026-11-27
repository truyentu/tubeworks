using System;
using System.Collections.Generic;
using Tube.Domain;
using Tube.Testing;

namespace Tube.Checks
{
    internal static class PolicyChecks
    {
        internal static void Add(IDictionary<string, Action> cases)
        {
            cases.Add("Policy.FormulasAndThresholds", () =>
            {
                var policy = NumericalPolicy.Create(0.0001, 1e-7, 1500, 34);
                Check.Near(0.0004, policy.RecognizeLinearMm, 1e-15, "Recognition threshold mm");
                Check.Near(0.0008, policy.InterfaceClearanceMm, 1e-15, "Interface clearance mm");
                Check.Near(Math.Atan2(0.0004, 34), policy.RecognizeAngularRad, 1e-15, "Angular threshold radians");
                Check.True(policy.DistanceWithin(0.0003999) && !policy.DistanceWithin(0.0004001), "Distance threshold sides");
                Check.True(policy.AngleWithin(policy.RecognizeAngularRad * 0.999) && !policy.AngleWithin(policy.RecognizeAngularRad * 1.001), "Angular threshold sides");
                Check.Near(0, policy.BooleanFuzzyMm, 0, "No additive fuzzy");
            });
            cases.Add("Policy.MeasuredCutTolerance", () =>
            {
                var policy = NumericalPolicy.Create(0.000941911518231412, 1e-7, 1175, 34);
                Check.Near(0.003767646072925648, policy.RecognizeLinearMm, 1e-15, "Measured input-derived threshold");
                ExpectFailure(() => policy.RequireOperationTolerance(0.0080449038352796));
            });
            cases.Add("Policy.NonFiniteAndInvalidInputsRejected", () =>
            {
                foreach (var bad in new[] { double.NaN, double.PositiveInfinity, double.NegativeInfinity, -0.01 })
                {
                    ExpectFailure(() => NumericalPolicy.Create(bad, 1e-7, 100, 34));
                    ExpectFailure(() => NumericalPolicy.Create(1e-7, bad, 100, 34));
                    ExpectFailure(() => NumericalPolicy.Create(1e-7, 1e-7, bad, 34));
                    ExpectFailure(() => NumericalPolicy.Create(1e-7, 1e-7, 100, bad));
                }
                ExpectFailure(() => NumericalPolicy.Create(0, 1e-7, 100, 0));
            });
            cases.Add("Policy.LargeCoordinateAndWorkingGuard", () =>
            {
                ExpectFailure(() => NumericalPolicy.Create(1e-7, 1e-7, 1e13, 34));
                ExpectFailure(() => NumericalPolicy.Create(0.002, 1e-7, 100, 34));
                NumericalPolicy.Create(0.001, 1e-7, 100, 34).RequireOperationTolerance(0.005);
            });
            cases.Add("Policy.NormalizedUnitEquivalence", () =>
            {
                var mm = NumericalPolicy.Create(0.0001, 1e-7, 254, 34);
                var inchNormalized = NumericalPolicy.Create((0.0001 / 25.4) * 25.4, 1e-7, 10 * 25.4, (34.0 / 25.4) * 25.4);
                Check.Near(mm.RecognizeLinearMm, inchNormalized.RecognizeLinearMm, 1e-15, "Physical unit equivalence");
                Check.True(mm.RoundoffMm > double.Epsilon, "Use machine epsilon, not double.Epsilon");
            });
        }
        internal static void ExpectFailure(Action action)
        {
            try { action(); } catch (ArgumentException) { return; }
            throw new InvalidOperationException("Expected invalid geometry/policy input.");
        }
    }
}
