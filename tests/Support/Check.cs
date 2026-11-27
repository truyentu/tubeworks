using System;
using System.Collections.Generic;

namespace Tube.Testing
{
    internal static class Check
    {
        public static void True(bool value, string message)
        {
            if (!value) throw new InvalidOperationException(message);
        }

        public static void Equal<T>(T expected, T actual, string message)
        {
            if (!EqualityComparer<T>.Default.Equals(expected, actual))
                throw new InvalidOperationException(message + ": expected=" + expected + ", actual=" + actual);
        }

        public static void Near(double expected, double actual, double tolerance, string message)
        {
            if (double.IsNaN(expected) || double.IsInfinity(expected) ||
                double.IsNaN(actual) || double.IsInfinity(actual) ||
                double.IsNaN(tolerance) || double.IsInfinity(tolerance) ||
                tolerance < 0 || Math.Abs(expected - actual) > tolerance)
                throw new InvalidOperationException(message + ": expected=" + expected + ", actual=" + actual + ", tolerance=" + tolerance);
        }
    }
}
