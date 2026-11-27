using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Macad.Occt;
using Tube.Contracts;

namespace Tube.Worker
{
    internal sealed class JobArtifacts
    {
        private readonly string directory;
        private readonly List<object> entries = new List<object>();
        internal JobArtifacts(string session, string id)
        {
            if (!Guid.TryParseExact(id, "N", out _)) throw new ProtocolException("InvalidJobId", "Artifact ownership requires a UUID-N job ID.");
            var root = Path.GetFullPath(session); directory = Path.GetFullPath(Path.Combine(root, id));
            if (!directory.StartsWith(root.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) throw new ProtocolException("InvalidPath", "Job directory escapes session.");
            if (Directory.Exists(directory) || File.Exists(directory)) throw new ProtocolException("ArtifactExists", "Refusing to reuse a diagnostic job directory.");
            Directory.CreateDirectory(directory);
        }
        internal string WriteJson(string name, object report)
        {
            var path = Child(name);
            using (var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read))
            using (var writer = new StreamWriter(stream, new UTF8Encoding(false))) writer.Write(JsonSerializer.Serialize(report));
            Record(path); return path;
        }
        internal string WriteRawJson(string name, string utf8Json) => WriteRawJson(name, utf8Json, out _);
        internal string WriteRawJson(string name, string utf8Json, out string sha256)
        {
            var path = Child(name);
            var bytes = new UTF8Encoding(false).GetBytes(utf8Json);
            sha256 = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
            using (var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read))
                stream.Write(bytes, 0, bytes.Length);
            entries.Add(new { File = Path.GetFileName(path), Sha256 = sha256, Bytes = (long)bytes.Length });
            return path;
        }
        internal string WriteBrep(TopoDS_Shape shape)
        {
            var path = Child("joined.candidate.brep");
            using (var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read))
            using (var writer = new StreamWriter(stream, new UTF8Encoding(false))) BRepTools.Write(shape, writer);
            Record(path); return path;
        }
        internal string CommitManifest(JobResult result)
        {
            // Final commit marker: all candidate files and report must already exist.
            // A failed write retains only a clearly staged diagnostic file.
            var staged = WriteJson("diagnostic-manifest.staging.json", new
            {
                SchemaVersion = 1,
                result.JobId,
                result.InputSha256,
                Status = "Unverified",
                GeometryCertified = false,
                MaximumErrorUpperBoundMm = result.ComposedErrorUpperBoundMm,
                ProductStepPublished = result.StepExportCompleted,
                result.CertificationStatus,
                result.OutputStepPath,
                result.OutputStepSha256,
                Artifacts = entries.ToArray()
            });
            var committed = ManifestPath;
            File.Move(staged, committed, false);
            return committed;
        }
        internal string ManifestPath => Child("diagnostic-manifest.json");
        internal static string Hash(string path)
        { using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read)) return Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant(); }
        private void Record(string path) { entries.Add(new { File = Path.GetFileName(path), Sha256 = Hash(path), Bytes = new FileInfo(path).Length }); }
        private string Child(string name)
        {
            if (Path.GetFileName(name) != name) throw new ProtocolException("InvalidPath", "Artifact names must be local filenames.");
            return Path.Combine(directory, name);
        }
    }
}
