using System;
using System.IO;
using System.Threading.Tasks;
using Macad.Occt;
using Tube.Cad;
using Tube.Contracts;
using Tube.Transport;

namespace Tube.Worker
{
    internal static class Program
    {
        private static async Task<int> Main(string[] args)
        {
            try
            {
                CadSession.ValidateDependencies(AppContext.BaseDirectory);
                if (args.Length == 1 && args[0] == "--probe")
                {
                    Probe();
                    Console.WriteLine(JsonCodec.Serialize(Capabilities()));
                    return 0;
                }
                if ((args.Length != 4 && args.Length != 6) || args[0] != "--pipe" || args[2] != "--jobs")
                    throw new ProtocolException("InvalidArguments", "Expected --probe or --pipe <name> --jobs <absolute-session-directory> [--max-jobs <n>].");
                if (!Path.IsPathFullyQualified(args[3]) || args[3].StartsWith("\\\\", StringComparison.Ordinal))
                    throw new ProtocolException("InvalidPath", "Session artifacts require an absolute local directory.");
                int maxJobs = 64;
                if (args.Length == 6)
                {
                    if (args[4] != "--max-jobs" || !int.TryParse(args[5], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out maxJobs) || maxJobs < 1 || maxJobs > 10000)
                        throw new ProtocolException("InvalidArguments", "Expected --max-jobs <1..10000>.");
                }
                using (var jobs = new JobCoordinator(args[3], maxJobs)) await PipeServer.RunAsync(args[1], jobs).ConfigureAwait(false);
                return 0;
            }
            catch (Exception error)
            {
                Console.Error.WriteLine(JsonCodec.Serialize(new JobError { Code = error is CadException cad ? cad.Code : error is ProtocolException protocol ? protocol.Code : "WorkerFailure", Message = error.Message }));
                return 1;
            }
        }
        private static void Probe()
        {
            using (var session = new CadSession()) session.Run(() =>
            {
                using (var maker = new BRepPrimAPI_MakeCylinder(17, 200))
                using (var shape = maker.Shape())
                {
                    var facts = SolidInspector.Inspect(shape);
                    if (!facts.Valid || !facts.ExactValid || facts.SolidCount != 1) throw new CadException("NativeProbeFailure", "Primitive kernel check failed.");
                }
            });
        }
        internal static WorkerCapabilities Capabilities() => new WorkerCapabilities
        {
            Runtime = Environment.Version.ToString(),
            Bridge = typeof(TopoDS_Shape).Assembly.GetName().Version.ToString(),
            Kernel = "7.9.1 (locked Macad4.4 distribution)",
            AssemblyDiagnosticAvailable = true,
            PreviewDatumAvailable = true,
            UnbendExportAvailable = true,
            InspectAssemblyAvailable = true,
            BatchUnbendAvailable = true
        };
    }
}
