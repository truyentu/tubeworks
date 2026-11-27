using System;

namespace Tube.Domain
{
    public sealed class NumericalPolicy
    {
        public const double MachineEpsilon = 2.220446049250313e-16;
        public const double InitialMaxWorkingLinearMm = 0.005;
        public string Version => "initial-1";
        public double InputMaxToleranceMm { get; private set; }
        public double NativeLinearResolutionMm { get; private set; }
        public double CoordinateMagnitudeMm { get; private set; }
        public double NominalOdMm { get; private set; }
        public double RoundoffMm { get; private set; }
        public double BaseMm { get; private set; }
        public double RecognizeLinearMm { get; private set; }
        public double InterfaceClearanceMm { get; private set; }
        public double RecognizeAngularRad { get; private set; }
        public double RelativeFloor => 64 * MachineEpsilon;
        public double ReferenceProjectionFloor => 1e-6;
        public double MaxWorkingLinearMm => InitialMaxWorkingLinearMm;
        public double GeometryAcceptanceMm => 0.05;
        public double BooleanFuzzyMm => 0;
        public double SewingToleranceMm => RecognizeLinearMm;
        private NumericalPolicy() { }
        public static NumericalPolicy Create(double inputMaxToleranceMm, double nativeLinearResolutionMm, double coordinateMagnitudeMm, double nominalOdMm)
        {
            RequireNonnegative(inputMaxToleranceMm); RequireNonnegative(nativeLinearResolutionMm); RequireNonnegative(coordinateMagnitudeMm); RequireNonnegative(nominalOdMm);
            if (nominalOdMm <= 0 || nativeLinearResolutionMm <= 0) throw new ArgumentOutOfRangeException(nameof(nominalOdMm), "Positive OD and native resolution are required.");
            var result = new NumericalPolicy { InputMaxToleranceMm = inputMaxToleranceMm, NativeLinearResolutionMm = nativeLinearResolutionMm, CoordinateMagnitudeMm = coordinateMagnitudeMm, NominalOdMm = nominalOdMm };
            result.RoundoffMm = 32 * MachineEpsilon * Math.Max(1, coordinateMagnitudeMm);
            result.BaseMm = Math.Max(Math.Max(inputMaxToleranceMm, nativeLinearResolutionMm), result.RoundoffMm);
            result.RecognizeLinearMm = 4 * result.BaseMm;
            result.InterfaceClearanceMm = 8 * result.BaseMm;
            result.RecognizeAngularRad = Math.Atan2(result.RecognizeLinearMm, nominalOdMm);
            result.RequireOperationTolerance(result.RecognizeLinearMm);
            return result;
        }
        public void RequireOperationTolerance(double toleranceMm)
        {
            RequireNonnegative(toleranceMm);
            if (toleranceMm > MaxWorkingLinearMm) throw new ArgumentOutOfRangeException(nameof(toleranceMm), "QualityFailure: required working tolerance exceeds initial0.005mm guard.");
        }
        public bool DistanceWithin(double distanceMm) { RequireNonnegative(distanceMm); return distanceMm <= RecognizeLinearMm; }
        public bool AngleWithin(double angleRad) { RequireFinite(angleRad); return Math.Abs(angleRad) <= RecognizeAngularRad; }
        internal static void RequireFinite(double value) { if (double.IsNaN(value) || double.IsInfinity(value)) throw new ArgumentOutOfRangeException(nameof(value), "Finite geometry values required."); }
        private static void RequireNonnegative(double value) { RequireFinite(value); if (value < 0) throw new ArgumentOutOfRangeException(nameof(value), "Nonnegative geometry values required."); }
    }
}
