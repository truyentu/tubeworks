using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading.Tasks;

namespace Tube.Cad
{
    public sealed class CadSession : IDisposable
    {
        private static readonly object Sync = new object();
        private static volatile string validatedBaseDirectory;
        private static int lastVerifiedModuleCount = -1;
        private bool disposed;

        public CadSession()
        {
            EnsureBaseDirectoryValidated();
        }

        private static void EnsureBaseDirectoryValidated()
        {
            var baseDir = Path.GetFullPath(AppContext.BaseDirectory);
            if (string.Equals(validatedBaseDirectory, baseDir, StringComparison.OrdinalIgnoreCase))
                return;
            ValidateDependencies(baseDir);
            validatedBaseDirectory = baseDir;
        }

        public void Run(Action operation) { Run(() => { operation(); return 0; }); }

        public T Run<T>(Func<T> operation)
        {
            lock (Sync)
            {
                ObjectDisposedException.ThrowIf(disposed, this);
                var result = operation();
                VerifyLoadedPaths();
                return result;
            }
        }

        public void Dispose() { lock (Sync) disposed = true; }

        public static void ValidateDependencies(string directory)
        {
            if (!Environment.Is64BitProcess) throw new CadException("WrongArchitecture", "CAD worker must run as Windows x64.");
            var fullDir = Path.GetFullPath(directory);
            List<Dependency> manifest;
            using (var resource = typeof(CadSession).Assembly.GetManifestResourceStream("Tube.Cad.NativeDependencies.json"))
            {
                if (resource == null) throw new CadException("MissingNativeDependency", "Embedded dependency lock is missing.");
                using (var reader = new StreamReader(resource)) manifest = JsonSerializer.Deserialize<List<Dependency>>(reader.ReadToEnd());
            }
            if (manifest == null || manifest.Count < 3) throw new CadException("MissingNativeDependency", "Native dependency manifest is empty.");

            var paths = new string[manifest.Count];
            for (int i = 0; i < manifest.Count; i++)
            {
                var dependency = manifest[i];
                if (string.IsNullOrEmpty(dependency.file) || Path.GetFileName(dependency.file) != dependency.file)
                    throw new CadException("InvalidDependencyManifest", "Dependency name is not a local filename.");
                var path = Path.Combine(fullDir, dependency.file);
                if (!File.Exists(path))
                    throw new CadException("MissingNativeDependency", "Required local native dependency is missing: " + path);
                paths[i] = path;
            }

            var errors = new CadException[manifest.Count];
            Parallel.For(0, manifest.Count, new ParallelOptions { MaxDegreeOfParallelism = 4 }, i =>
            {
                var path = paths[i];
                var expectedSha = manifest[i].sha256;
                try
                {
                    using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 16384, FileOptions.SequentialScan))
                    {
                        ValidatePeX64Stream(stream, path);
                        stream.Position = 0;
                        var hash = Convert.ToHexString(SHA256.HashData(stream));
                        if (!string.Equals(hash, expectedSha, StringComparison.OrdinalIgnoreCase))
                            errors[i] = new CadException("NativeDependencyMismatch", "Dependency does not match the locked binary: " + path);
                    }
                }
                catch (CadException ce)
                {
                    errors[i] = ce;
                }
                catch (Exception error)
                {
                    errors[i] = new CadException("NativeDependencyUnreadable", "Cannot inspect native dependency: " + path, error);
                }
            });

            for (int i = 0; i < errors.Length; i++)
            {
                if (errors[i] != null)
                    throw errors[i];
            }

            if (string.Equals(fullDir.TrimEnd(Path.DirectorySeparatorChar), Path.GetFullPath(AppContext.BaseDirectory).TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase))
            {
                validatedBaseDirectory = Path.GetFullPath(AppContext.BaseDirectory);
            }
        }

        public static void ValidatePeX64(string path)
        {
            try
            {
                using (var stream = File.OpenRead(path))
                    ValidatePeX64Stream(stream, path);
            }
            catch (CadException) { throw; }
            catch (Exception error) { throw new CadException("NativeDependencyUnreadable", "Cannot inspect native dependency: " + path, error); }
        }

        private static void ValidatePeX64Stream(Stream stream, string path)
        {
            Span<byte> header = stackalloc byte[64];
            if (stream.Length < 64 || stream.ReadAtLeast(header, 64, false) < 64)
                throw new CadException("InvalidNativeBinary", "Missing DOS header: " + path);
            ushort dosMagic = (ushort)(header[0] | (header[1] << 8));
            if (dosMagic != 0x5a4d)
                throw new CadException("InvalidNativeBinary", "Missing DOS header: " + path);
            int offset = header[60] | (header[61] << 8) | (header[62] << 16) | (header[63] << 24);
            if (offset < 64 || offset > stream.Length - 6)
                throw new CadException("InvalidNativeBinary", "Invalid PE offset: " + path);
            stream.Position = offset;
            Span<byte> pe = stackalloc byte[6];
            if (stream.ReadAtLeast(pe, 6, false) < 6)
                throw new CadException("InvalidNativeBinary", "Missing PE signature: " + path);
            uint peSig = (uint)(pe[0] | (pe[1] << 8) | (pe[2] << 16) | (pe[3] << 24));
            if (peSig != 0x4550)
                throw new CadException("InvalidNativeBinary", "Missing PE signature: " + path);
            ushort machine = (ushort)(pe[4] | (pe[5] << 8));
            if (machine != 0x8664)
                throw new CadException("WrongArchitecture", "Expected PE AMD64 dependency: " + path);
        }

        private static void VerifyLoadedPaths()
        {
            using (var process = Process.GetCurrentProcess())
            {
                var modules = process.Modules;
                int count = modules.Count;
                if (count == lastVerifiedModuleCount)
                    return;
                var baseDirectory = Path.GetFullPath(AppContext.BaseDirectory).TrimEnd(Path.DirectorySeparatorChar);
                foreach (ProcessModule module in modules)
                {
                    var name = module.ModuleName;
                    if ((name.StartsWith("TK", StringComparison.OrdinalIgnoreCase) && name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)) ||
                        name == "Macad.Occt.dll" || name == "Macad.Managed.dll")
                    {
                        if (!string.Equals(Path.GetDirectoryName(module.FileName), baseDirectory, StringComparison.OrdinalIgnoreCase))
                            throw new CadException("NativeDependencyMismatch", "CAD module loaded outside the worker directory: " + module.FileName);
                    }
                }
                lastVerifiedModuleCount = count;
            }
        }

        private sealed class Dependency { public string file { get; set; } public string sha256 { get; set; } }
    }
}
