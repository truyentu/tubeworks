using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using Tube.Testing;

namespace Tube.RunnerChecks
{
    internal static class Program
    {
        private static int Main(string[] arguments)
        {
            if (arguments.Length == 2 && arguments[0] == "--probe")
            {
                if (arguments[1] == "empty") return ConsoleRunner.Run(new[] { "--suite", "Empty" }, new[] { "Empty" }, new Dictionary<string, Action>());
                if (arguments[1] == "assert") return ConsoleRunner.Run(new[] { "--suite", "Probe" }, new[] { "Probe" },
                    new Dictionary<string, Action> { { "Probe.IntentionalFailure", () => Check.True(false, "intentional assertion") } });
                return 2;
            }
            var cases = new Dictionary<string, Action>
            {
                { "Runner.UnknownSuiteFails", () => Child("--suite Unknown", 2, "Unknown suite") },
                { "Runner.EmptySuiteFails", () => Child("--probe empty", 2, "Empty suite") },
                { "Runner.AssertionFailsExitNonzero", () => Child("--probe assert", 1, "intentional assertion") },
                { "Runner.NonFiniteNearFails", () =>
                    {
                        ExpectInvalid(() => Check.Near(0, double.NaN, 0.01, "NaN must fail"));
                        ExpectInvalid(() => Check.Near(0, double.PositiveInfinity, 0.01, "Infinity must fail"));
                        Check.Near(1, 1.001, 0.01, "Finite control");
                    }
                },
                { "Runner.SourceHashMismatchFails", () =>
                    {
                        var bytes = Encoding.UTF8.GetBytes("abc");
                        ExpectInvalid(() => VerifyHash(bytes, new string('0', 64)));
                        VerifyHash(bytes, "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad");
                    }
                }
            };
            return ConsoleRunner.Run(arguments, new[] { "Runner" }, cases);
        }

        private static void VerifyHash(byte[] bytes, string expected)
        {
            using (var sha = SHA256.Create())
            {
                var actual = BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
                Check.Equal(expected, actual, "Hash mismatch");
            }
        }

        private static void ExpectInvalid(Action action)
        {
            try { action(); }
            catch (InvalidOperationException) { return; }
            throw new InvalidOperationException("Expected assertion failure did not occur.");
        }

        private static void Child(string arguments, int expectedExit, string expectedText)
        {
            var executable = Path.ChangeExtension(Assembly.GetExecutingAssembly().Location, ".exe");
            using (var process = new Process())
            {
                process.StartInfo = new ProcessStartInfo(executable, arguments)
                {
                    UseShellExecute = false, CreateNoWindow = true,
                    RedirectStandardOutput = true, RedirectStandardError = true
                };
                process.Start();
                var stdout = process.StandardOutput.ReadToEndAsync();
                var stderr = process.StandardError.ReadToEndAsync();
                if (!process.WaitForExit(10000))
                {
                    process.Kill(); process.WaitForExit(3000);
                    throw new InvalidOperationException("Owned runner child timed out.");
                }
                if (!Task.WaitAll(new Task[] { stdout, stderr }, 3000)) throw new InvalidOperationException("Child output timeout.");
                Check.Equal(expectedExit, process.ExitCode, "Child exit code");
                Check.True(stdout.Result.Contains(expectedText), "Missing child diagnostic: " + stdout.Result + stderr.Result);
            }
        }
    }
}
