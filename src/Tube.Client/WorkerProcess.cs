using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Tube.Contracts;

namespace Tube.Client
{
    public sealed class WorkerOptions
    {
        public string WorkerPath { get; set; }
        public string DotnetRoot { get; set; }
        public string SessionDirectory { get; set; }
        public int RequestTimeoutMs { get; set; } = 15000;
        public int MaxJobsPerSession { get; set; } = 64;

        internal void Validate()
        {
            foreach (var path in new[] { WorkerPath, SessionDirectory })
            {
                if (string.IsNullOrWhiteSpace(path) || !Path.IsPathRooted(path) || path.StartsWith("\\\\", StringComparison.Ordinal))
                    throw new ProtocolException("InvalidWorkerConfiguration", "Worker/session paths must be absolute local paths.");
            }

            if (!File.Exists(WorkerPath) || RequestTimeoutMs < 100 || RequestTimeoutMs > 300000 || MaxJobsPerSession < 1 || MaxJobsPerSession > 10000)
                throw new ProtocolException("InvalidWorkerConfiguration", "Worker executable is missing or request timeout / max jobs per session is invalid.");

            string workerDir = Path.GetDirectoryName(Path.GetFullPath(WorkerPath)) ?? string.Empty;
            bool isSelfContained = File.Exists(Path.Combine(workerDir, "coreclr.dll"));
            if (!isSelfContained)
            {
                if (string.IsNullOrWhiteSpace(DotnetRoot) ||
                    !Path.IsPathRooted(DotnetRoot) ||
                    DotnetRoot.StartsWith("\\\\", StringComparison.Ordinal) ||
                    !File.Exists(Path.Combine(DotnetRoot, "dotnet.exe")))
                {
                    throw new ProtocolException("InvalidWorkerConfiguration", "Framework-dependent worker requires a valid local DotnetRoot containing dotnet.exe.");
                }
            }
            else if (!string.IsNullOrWhiteSpace(DotnetRoot) && (!Path.IsPathRooted(DotnetRoot) || DotnetRoot.StartsWith("\\\\", StringComparison.Ordinal)))
            {
                throw new ProtocolException("InvalidWorkerConfiguration", "DotnetRoot, when specified, must be an absolute local path.");
            }
        }
    }

    internal sealed class WorkerProcess : IDisposable
    {
        private readonly Process process;
        private readonly FileStream stdoutFile, stderrFile;
        private readonly Task stdout, stderr;
        private int disposed;

        internal string PipeName { get; }
        internal int ProcessId { get; }

        internal WorkerProcess(WorkerOptions options)
        {
            options.Validate();
            PipeName = "TubeWorks_" + Guid.NewGuid().ToString("N");
            Directory.CreateDirectory(options.SessionDirectory);
            stdoutFile = new FileStream(Path.Combine(options.SessionDirectory, "worker.stdout.log"), FileMode.CreateNew, FileAccess.Write, FileShare.Read);
            try
            {
                stderrFile = new FileStream(Path.Combine(options.SessionDirectory, "worker.stderr.log"), FileMode.CreateNew, FileAccess.Write, FileShare.Read);
                string workerArgs = "--pipe " + Quote(PipeName) + " --jobs " + Quote(Path.GetFullPath(options.SessionDirectory));
                if (options.MaxJobsPerSession != 64)
                    workerArgs += " --max-jobs " + options.MaxJobsPerSession.ToString(System.Globalization.CultureInfo.InvariantCulture);
                process = new Process
                {
                    StartInfo = new ProcessStartInfo(options.WorkerPath, workerArgs)
                    {
                        UseShellExecute = false,
                        CreateNoWindow = true,
                        WorkingDirectory = Path.GetDirectoryName(options.WorkerPath),
                        RedirectStandardOutput = true,
                        RedirectStandardError = true
                    }
                };
                if (!string.IsNullOrWhiteSpace(options.DotnetRoot))
                {
                    process.StartInfo.EnvironmentVariables["DOTNET_ROOT"] = options.DotnetRoot;
                    process.StartInfo.EnvironmentVariables["DOTNET_ROOT_X64"] = options.DotnetRoot;
                }
                if (!process.Start())
                    throw new ProtocolException("WorkerStartFailure", "Worker process did not start.");
                ProcessId = process.Id;
                stdout = process.StandardOutput.BaseStream.CopyToAsync(stdoutFile);
                stderr = process.StandardError.BaseStream.CopyToAsync(stderrFile);
            }
            catch
            {
                process?.Dispose();
                stdoutFile.Dispose();
                stderrFile?.Dispose();
                throw;
            }
        }

        private static string Quote(string value)
        {
            var result = new StringBuilder("\"");
            int backslashes = 0;
            foreach (char c in value)
            {
                if (c == '\\') { backslashes++; continue; }
                if (c == '"') { result.Append('\\', 2 * backslashes + 1).Append(c); backslashes = 0; continue; }
                result.Append('\\', backslashes).Append(c);
                backslashes = 0;
            }
            return result.Append('\\', 2 * backslashes).Append('"').ToString();
        }

        public void Dispose()
        {
            if (Interlocked.Exchange(ref disposed, 1) != 0) return;
            try
            {
                if (!process.WaitForExit(6000))
                {
                    try { process.Kill(); } catch { }
                    process.WaitForExit(3000);
                }
                Task.WaitAll(new[] { stdout, stderr }.Where(x => x != null).ToArray(), 3000);
            }
            finally
            {
                process.Dispose();
                stdoutFile.Dispose();
                stderrFile.Dispose();
            }
        }
    }
}
