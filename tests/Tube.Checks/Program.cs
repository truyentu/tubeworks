using System;
using System.Collections.Generic;
using System.IO;
using Tube.Testing;

namespace Tube.Checks
{
    internal static class Program
    {
        internal static string Root { get; private set; }
        internal static string Artifacts { get; private set; }
        private static int Main(string[] args)
        {
            var directory = new DirectoryInfo(AppContext.BaseDirectory);
            while (directory != null && !File.Exists(Path.Combine(directory.FullName, "docs", "environment-lock.json"))) directory = directory.Parent;
            if (directory == null) { Console.Error.WriteLine("Project root not found."); return 2; }
            Root = directory.FullName;
            Artifacts = Path.Combine(Root, "debug_output", "kernel-checks", DateTime.UtcNow.ToString("yyyyMMddTHHmmssfff") + "-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Artifacts);
            var cases = new Dictionary<string, Action>();
            KernelChecks.Add(cases);
            ProtocolChecks.Add(cases);
            PolicyChecks.Add(cases);
            MathChecks.Add(cases);
            SupportChecks.Add(cases);
            CarrierChecks.Add(cases);
            ScopeChecks.Add(cases);
            DatumChecks.Add(cases);
            ComparatorChecks.Add(cases);
            PartitionChecks.Add(cases);
            UnbendChecks.Add(cases);
            JoinChecks.Add(cases);
            ValidationChecks.Add(cases);
            DatumBoundChecks.Add(cases);
            TrimEnvelopeBoundChecks.Add(cases);
            TrimReferenceBudgetChecks.Add(cases);
            PlanarTrimTransportChecks.Add(cases);
            CylindricalTrimChecks.Add(cases);
            TrigPhaseChecks.Add(cases);
            TrimClosureChecks.Add(cases);
            ReferenceCycleChecks.Add(cases);
            ReferenceResidualChecks.Add(cases);
            ReferenceHomotopyChecks.Add(cases);
            NativeAdoptionChecks.Add(cases);
            NonlinearAdoptionChecks.Add(cases);
            PlanarNonlinearAdoptionChecks.Add(cases);
            ErrorBudgetAnalyticalChecks.Add(cases);
            P12Checks.Add(cases);
            PreviewChecks.Add(cases);
            RoundTripChecks.Add(cases);
            YbcChecks.Add(cases);
            RecoveryChecks.Add(cases);
            ParallelIntervalChecks.Add(cases);
            AssemblyChecks.Add(cases);
            return ConsoleRunner.Run(args, new[] { "GateA", "Policy", "Math", "Support", "Carrier", "Scope", "Datum", "Comparator", "Partition", "Unbend", "Join", "Validation", "P12", "Preview", "RoundTrip", "Recovery" }, cases);
        }

        internal static void ExpectCode(string code, Action action)
        {
            try { action(); }
            catch (Cad.CadException error) { Check.Equal(code, error.Code, error.Message); return; }
            throw new InvalidOperationException("Expected CAD diagnostic " + code);
        }
    }
}
