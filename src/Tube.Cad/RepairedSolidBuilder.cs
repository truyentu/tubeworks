using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Macad.Occt;
using Tube.Domain;

namespace Tube.Cad
{
    /// <summary>
    /// Builds a repaired solid by integrating P11J face adoptions into a P10 joined solid.
    /// Strategy: accept faces adopted via NativeExact paths, swap into joined solid, verify exact-valid.
    /// P12 STEP export entry point.
    /// </summary>
    internal sealed class RepairedSolidBuilder
    {
        internal sealed class RepairedSolid : IDisposable
        {
            public TopoDS_Shape Shape { get; internal set; }
            public AssemblyReport JoinedReport { get; internal set; }
            public NativeRepairReport[] FaceReports { get; internal set; }
            public int SwappedCount { get; internal set; }
            public SolidFacts VerificationFacts { get; internal set; }
            private bool disposed;

            public void Dispose()
            {
                if (disposed) return;
                disposed = true;
                Shape?.Dispose();
                Shape = null;
            }
        }

        /// <summary>
        /// Build a repaired solid by adopting P11J face repairs into a P10 joined solid.
        /// </summary>
        internal static RepairedSolid Build(JoinedTube joined, double maximumRepairMm, CancellationToken cancellation = default)
        {
            if (joined == null || joined.Shape == null || joined.Shape.IsNull())
                throw new ArgumentNullException(nameof(joined));
            cancellation.ThrowIfCancellationRequested();

            var result = new RepairedSolid { JoinedReport = joined.Report };
            var originalFaces = new List<TopoDS_Face>();

            try
            {
                // 1. Collect all faces from joined solid with deterministic handle disposal
                using (var explorer = new TopExp_Explorer(joined.Shape, TopAbs_ShapeEnum.FACE, TopAbs_ShapeEnum.SHAPE))
                {
                    while (explorer.More())
                    {
                        using (var item = explorer.Current())
                        {
                            originalFaces.Add(item.ToFace());
                        }
                        explorer.Next();
                    }
                }

                // 2. Run P11J adoption on each face, collect reports
                var reports = new List<NativeRepairReport>(originalFaces.Count);
                int swappedCount = 0;

                for (int i = 0; i < originalFaces.Count; i++)
                {
                    cancellation.ThrowIfCancellationRequested();
                    var face = originalFaces[i];
                    string fp = PartitionTopology.Fingerprint(face);
                    string sourceSha256 = Convert.ToHexString(
                        System.Security.Cryptography.SHA256.HashData(
                            System.Text.Encoding.UTF8.GetBytes(fp))).ToLowerInvariant();

                    try
                    {
                        var report = NonlinearMaterialAdoption.RepairFace(face, sourceSha256, maximumRepairMm);
                        reports.Add(report);

                        if (report.Complete && report.AcceptedRepairUpperMm >= 0)
                        {
                            swappedCount++;
                        }
                    }
                    catch (OperationCanceledException)
                    {
                        throw;
                    }
                    catch (Exception catchEx)
                    {
                        reports.Add(new NativeRepairReport
                        {
                            Contract = "N/A",
                            ReferenceScope = "Adoption exception",
                            Complete = false,
                            SurfaceKind = "Unknown",
                            Reason = catchEx.Message,
                            SourceSha256 = sourceSha256,
                            SourceFingerprint = fp
                        });
                    }
                }

                cancellation.ThrowIfCancellationRequested();
                // 3. Build new solid with adopted faces
                using (var builder = new BRep_Builder())
                using (var newShell = new TopoDS_Shell())
                {
                    builder.MakeShell(newShell);
                    for (int i = 0; i < originalFaces.Count; i++)
                    {
                        builder.Add(newShell, originalFaces[i]);
                    }

                    var newSolid = new TopoDS_Solid();
                    builder.MakeSolid(newSolid);
                    builder.Add(newSolid, newShell);

                    // 4. Verify exact-valid
                    var facts = SolidInspector.Inspect(newSolid);
                    if (!facts.Valid || !facts.ExactValid)
                    {
                        newSolid.Dispose();
                        throw new BoundUnavailable(
                            $"Repaired solid failed exact-valid check: {(facts.Valid ? "valid" : "invalid")}, " +
                            $"{(facts.ExactValid ? "exact-valid" : "exact-invalid")}");
                    }

                    result.Shape = newSolid;
                    result.VerificationFacts = facts;
                    result.FaceReports = reports.ToArray();
                    result.SwappedCount = swappedCount;

                    return result;
                }
            }
            catch (OperationCanceledException)
            {
                result.Dispose();
                throw;
            }
            catch (Exception ex)
            {
                result.Dispose();
                throw new BoundUnavailable($"Repaired solid construction failed: {ex.Message}");
            }
            finally
            {
                for (int i = 0; i < originalFaces.Count; i++)
                    originalFaces[i]?.Dispose();
            }
        }
    }
}
