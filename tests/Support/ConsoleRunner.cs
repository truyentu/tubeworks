using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;

namespace Tube.Testing
{
    [DataContract]
    internal sealed class CaseReport
    {
        [DataMember] public string Name;
        [DataMember] public bool Passed;
        [DataMember] public string Detail;
        [DataMember] public long ElapsedMs;
    }

    [DataContract]
    internal sealed class SuiteReport
    {
        [DataMember] public int SchemaVersion = 1;
        [DataMember] public string Suite;
        [DataMember] public string Error;
        [DataMember] public List<CaseReport> Cases = new List<CaseReport>();
    }

    internal static class ConsoleRunner
    {
        public static int Run(string[] arguments, string[] supportedSuites, IDictionary<string, Action> cases)
        {
            var report = new SuiteReport();
            string suite = null, filter = null, reportPath = null;
            try
            {
                if (arguments.Length == 1 && arguments[0] == "--list")
                {
                    foreach (var name in cases.Keys.OrderBy(x => x, StringComparer.Ordinal)) Console.WriteLine(name);
                    return 0;
                }
                for (int i = 0; i < arguments.Length; i += 2)
                {
                    if (i + 1 >= arguments.Length) throw new ArgumentException("Missing CLI value.");
                    switch (arguments[i])
                    {
                        case "--suite": if (suite != null) throw new ArgumentException("Duplicate suite."); suite = arguments[i + 1]; break;
                        case "--case": if (filter != null) throw new ArgumentException("Duplicate case."); filter = arguments[i + 1]; break;
                        case "--report": if (reportPath != null) throw new ArgumentException("Duplicate report."); reportPath = arguments[i + 1]; break;
                        default: throw new ArgumentException("Unknown CLI option.");
                    }
                }
                report.Suite = suite;
                if (!supportedSuites.Contains(suite, StringComparer.Ordinal)) throw new ArgumentException("Unknown suite.");
                var selected = cases.Where(x => x.Key.StartsWith(suite + ".", StringComparison.Ordinal) &&
                    (filter == null || x.Key == filter)).OrderBy(x => x.Key, StringComparer.Ordinal).ToArray();
                if (selected.Length == 0) throw new ArgumentException("Empty suite or unknown case.");
                foreach (var item in selected)
                {
                    var timer = Stopwatch.StartNew();
                    var result = new CaseReport { Name = item.Key };
                    try { item.Value(); result.Passed = true; result.Detail = "PASS"; }
                    catch (Exception error) { result.Passed = false; result.Detail = error.ToString(); }
                    timer.Stop(); result.ElapsedMs = timer.ElapsedMilliseconds; report.Cases.Add(result);
                }
                WriteReport(report, reportPath);
                return report.Cases.All(x => x.Passed) ? 0 : 1;
            }
            catch (Exception error)
            {
                report.Error = error.Message;
                try { WriteReport(report, reportPath); }
                catch (Exception writeError) { Console.Error.WriteLine(writeError.Message); }
                return 2;
            }
        }

        private static void WriteReport(SuiteReport report, string path)
        {
            var serializer = new DataContractJsonSerializer(typeof(SuiteReport));
            using (var buffer = new MemoryStream())
            {
                serializer.WriteObject(buffer, report);
                var bytes = buffer.ToArray();
                if (path != null)
                {
                    var absolute = Path.GetFullPath(path);
                    Directory.CreateDirectory(Path.GetDirectoryName(absolute));
                    using (var file = new FileStream(absolute, FileMode.CreateNew, FileAccess.Write)) file.Write(bytes, 0, bytes.Length);
                }
                var stdout = Console.OpenStandardOutput();
                stdout.Write(bytes, 0, bytes.Length); stdout.Flush(); Console.WriteLine();
            }
        }
    }
}
