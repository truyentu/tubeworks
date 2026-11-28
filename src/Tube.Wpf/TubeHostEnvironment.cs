using System;
using System.IO;
using Tube.Client;

namespace Tube.Wpf
{
    public static class TubeHostEnvironment
    {
        public static WorkerOptions DiscoverWorkerOptions(string startDirectory = null, string sessionDirectory = null, int maxJobsPerSession = 512)
        {
            var baseDir = Path.GetFullPath(string.IsNullOrWhiteSpace(startDirectory) ? AppDomain.CurrentDomain.BaseDirectory : startDirectory);
            var sessionRoot = string.IsNullOrWhiteSpace(sessionDirectory)
                ? Path.Combine(Path.GetTempPath(), "TubeWorks", "host-sessions")
                : Path.GetFullPath(sessionDirectory);
            int maxJobs = maxJobsPerSession > 0 ? maxJobsPerSession : 64;

            // 1. Check deployed side-by-side or ./worker subfolder layout
            foreach (var candidateWorker in new[]
            {
                Path.Combine(baseDir, "worker", "Tube.Worker.exe"),
                Path.Combine(baseDir, "Tube.Worker.exe")
            })
            {
                if (File.Exists(candidateWorker))
                {
                    string workerDir = Path.GetDirectoryName(candidateWorker) ?? baseDir;
                    bool selfContained = File.Exists(Path.Combine(workerDir, "coreclr.dll"));
                    string deployedDotnet = selfContained
                        ? null
                        : Directory.Exists(Path.Combine(baseDir, ".tools", "dotnet"))
                            ? Path.Combine(baseDir, ".tools", "dotnet")
                            : Directory.Exists(Path.Combine(baseDir, "dotnet"))
                                ? Path.Combine(baseDir, "dotnet")
                                : Environment.GetEnvironmentVariable("DOTNET_ROOT") ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "dotnet");

                    return new WorkerOptions
                    {
                        WorkerPath = candidateWorker,
                        DotnetRoot = deployedDotnet,
                        SessionDirectory = sessionRoot,
                        RequestTimeoutMs = 30000,
                        MaxJobsPerSession = maxJobs
                    };
                }
            }

            // 2. Walk up to workspace root containing docs/environment-lock.json
            var current = new DirectoryInfo(baseDir);
            while (current != null && !File.Exists(Path.Combine(current.FullName, "docs", "environment-lock.json")))
                current = current.Parent;

            if (current != null)
            {
                var root = current.FullName;
                var preferredConfig = Environment.GetEnvironmentVariable("TUBEWORKS_CONFIGURATION") ?? "Release";
                string workerExe = Path.Combine(root, "src", "Tube.Worker", "bin", preferredConfig, "net10.0-windows", "win-x64", "Tube.Worker.exe");
                if (!File.Exists(workerExe))
                {
                    var fallbackConfig = string.Equals(preferredConfig, "Release", StringComparison.OrdinalIgnoreCase) ? "Debug" : "Release";
                    var alt = Path.Combine(root, "src", "Tube.Worker", "bin", fallbackConfig, "net10.0-windows", "win-x64", "Tube.Worker.exe");
                    if (File.Exists(alt)) workerExe = alt;
                }

                return new WorkerOptions
                {
                    WorkerPath = workerExe,
                    DotnetRoot = Path.Combine(root, ".tools", "dotnet"),
                    SessionDirectory = sessionRoot,
                    RequestTimeoutMs = 30000,
                    MaxJobsPerSession = maxJobs
                };
            }

            throw new InvalidOperationException("Cannot locate Tube.Worker.exe in deployed './worker' folder or workspace root.");
        }

        public static string TryFindWorkspaceSample(string fileName, string startDirectory = null)
        {
            var current = new DirectoryInfo(string.IsNullOrWhiteSpace(startDirectory) ? AppDomain.CurrentDomain.BaseDirectory : startDirectory);
            while (current != null)
            {
                var candidate = Path.Combine(current.FullName, "docs", fileName);
                if (File.Exists(candidate))
                    return candidate;
                current = current.Parent;
            }
            return null;
        }
    }
}
