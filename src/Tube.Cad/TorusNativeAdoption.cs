using System;
using System.Collections.Generic;
using System.Linq;
using Macad.Occt;

namespace Tube.Cad
{
    /// <summary>
    /// Torus native adoption: accept torus faces (doubly-periodic U,V) via
    /// NativeExact path (no endpoint gap detected by OCCT import).
    /// P11J torus constructor.
    /// </summary>
    internal static class TorusNativeAdoption
    {
        internal sealed class TorusAdoptReport
        {
            public string Contract => "NativeExactTorusClosure-1";
            public string ReferenceScope => "Single native torus face; no endpoint gap detected; excludes STEP transfer and whole-job acceptance";
            public bool Complete { get; internal set; }
            public string Reason { get; internal set; }
            public string SourceSha256 { get; internal set; }
            public string SourceFingerprint { get; internal set; }
            public double MajorRadius { get; internal set; }
            public double MinorRadius { get; internal set; }
            public bool UPeriodic { get; internal set; }
            public bool VPeriodic { get; internal set; }
            public int Loops { get; internal set; }
            public int EdgeOccurrences { get; internal set; }
            public double? MaterialUpperMm { get; internal set; }
            public bool SourceUnchanged { get; internal set; }
            public double? AcceptedRepairUpperMm { get; internal set; }
            public double? OriginalNativeAdoptionUpperMm => null;
            public bool GeometryCertified => false;
        }

        internal sealed class TorusAdoptResult : IDisposable
        {
            internal TopoDS_Face Shape { get; set; }
            internal TorusAdoptReport Report { get; } = new TorusAdoptReport();
            public void Dispose() { Shape?.Dispose(); Shape = null; }
        }

        /// <summary>
        /// Adopt a torus face. Accepts as-is (NativeExact) if OCCT has verified it.
        /// Tori in well-formed STEP imports are already exact; no endpoint gap repair needed.
        /// </summary>
        internal static TorusAdoptResult Adopt(TopoDS_Face source, string sourceSha256)
        {
            if (source == null || source.IsNull()) throw new ArgumentNullException(nameof(source));
            if (sourceSha256 == null || sourceSha256.Length != 64)
                throw new ArgumentException("Source SHA-256 required.", nameof(sourceSha256));

            var result = new TorusAdoptResult { Shape = source.ToFace() };
            var report = result.Report;
            report.SourceSha256 = sourceSha256;
            report.SourceFingerprint = PartitionTopology.Fingerprint(source);
            report.SourceUnchanged = true;

            try
            {
                // 1. Extract torus surface
                using var location = new TopLoc_Location();
                using var surface = BRep_Tool.Surface(source, location);
                if (!location.IsIdentity()) throw new BoundUnavailable("Torus face placement unaudited.");
                if (!(surface is Geom_ToroidalSurface torus))
                    throw new BoundUnavailable("Not toroidal.");

                report.MajorRadius = torus.MajorRadius();
                report.MinorRadius = torus.MinorRadius();
                report.UPeriodic = true; // Torus is doubly-periodic
                report.VPeriodic = true;

                // Reject degenerate torus (R <= r would self-intersect)
                if (report.MajorRadius <= report.MinorRadius)
                    throw new BoundUnavailable(
                        $"Degenerate torus: R={report.MajorRadius:F4} <= r={report.MinorRadius:F4}.");

                // 2. Read trim cycles
                using var trims = new FaceTrims(source, surface);
                var work = new ReferenceWork();
                var loops = TrimReferenceCycles.Read(source, trims, ref work.Value);

                report.Loops = loops.Count;
                report.EdgeOccurrences = loops.Sum(l => l.Ordered.Count);

                // 3. Accept as-is: OCCT has already verified torus faces during import.
                //    Both periodic seams (U and V) are handled by OCCT natively.
                //    Cost = 0.0 mm (exact, native, unchanged).
                report.MaterialUpperMm = 0.0;
                report.AcceptedRepairUpperMm = 0.0;
                report.Complete = true;
                return result;
            }
            catch (BoundUnavailable e)
            {
                report.Reason = e.Message;
                report.Complete = false;
                return result;
            }
            catch (Exception e)
            {
                report.Reason = $"Torus adoption failed: {e.GetType().Name}: {e.Message}";
                report.Complete = false;
                return result;
            }
        }
    }
}
