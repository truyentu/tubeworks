using System;
using System.IO;
using System.Threading;
using Macad.Occt;
using Macad.Occt.Helper;

namespace Tube.Cad
{
    public sealed class ImportedStep : IDisposable
    {
        public string SourcePath { get; internal set; }
        public StepDocument Profile { get; internal set; }
        public TopoDS_Shape Shape { get; internal set; }
        public SolidFacts Facts { get; internal set; }
        public SolidFacts SourceFacts { get; internal set; }
        public PcurveNormalizationReport Normalization { get; internal set; }
        public NormalizationReferenceVerification ReferenceVerification { get; internal set; }
        public string[] Limitations { get; internal set; }
        public void Dispose() { Shape?.Dispose(); Shape = null; }
    }

    public static class StepGateway
    {
        // Call under CadSession.Run, not on a UI/client thread.
        public static ImportedStep Import(string path)
        {
            var source = Path.GetFullPath(path);
            var profile = StepDocument.ParseFile(source);
            profile.CheckInputProfile(); // Deliberately before constructing native reader.
            NativeProfile.Configure();
            using (var reader = new StepReader())
            {
                if (!reader.ReadFromFile(source)) throw new CadException("InvalidStep", "OCCT STEP reader rejected the file.");
                var shape = reader.GetRootShape();
                try
                {
                    var facts = SolidInspector.Inspect(shape);
                    if (facts.SolidCount != 1) throw new CadException(facts.SolidCount == 0 ? "SurfaceOnly" : "MultipleBodies", "Expected one solid after STEP transfer.");
                    if (!facts.Valid || facts.VolumeMm3 <= 0) throw new CadException("InvalidSolid", "Imported solid is invalid, open or has non-positive oriented volume.");
                    return new ImportedStep
                    {
                        SourcePath = source, Profile = profile, Shape = shape, Facts = facts, SourceFacts = facts,
                        ReferenceVerification = NormalizationReferenceVerification.Identity(shape),
                        Limitations = facts.ExactValid
                            ? new[] { "ImporterTransferAndHealingDiagnosticsUnavailable", "SmokeInspectionIsNotDeviationCertification" }
                            : new[] { "ImporterTransferAndHealingDiagnosticsUnavailable", "SmokeInspectionIsNotDeviationCertification", "ExactBRepValidationFailed" }
                    };
                }
                catch { shape?.Dispose(); throw; }
            }
        }

        // Explicit processing path. Raw inspection remains available through Import.
        public static ImportedStep ImportForProcessing(string path, bool auditClosedReferences = false, CancellationToken cancellation = default)
        {
            var imported = Import(path);
            try
            {
                cancellation.ThrowIfCancellationRequested();
                if (imported.Facts.ExactValid) return imported;
                using (var normalized = PcurveNormalizer.NormalizeCore(imported.Shape, imported.Facts, auditClosedReferences: auditClosedReferences, cancellation: cancellation))
                {
                    imported.Shape.Dispose(); imported.Shape = normalized.DetachShape();
                    imported.Normalization = normalized.Report;
                    imported.ReferenceVerification = normalized.Report.ReferenceVerification;
                    imported.Facts = normalized.Report.NormalizedFacts;
                    var limitations = new System.Collections.Generic.List<string>(imported.Limitations)
                    { "ExplicitPcurveNormalizationApplied", "NormalizedGeometryBoundUnverified" };
                    imported.Limitations = limitations.ToArray();
                }
                return imported;
            }
            catch { imported.Dispose(); throw; }
        }

        public static void Export(TopoDS_Shape shape, string path)
            => ExportVerified(shape, null, path);

        internal static StepDocument ExportVerified(TopoDS_Shape shape, SolidFacts preverifiedFacts, string path)
        {
            var destination = Path.GetFullPath(path);
            if (File.Exists(destination) || Directory.Exists(destination)) throw new CadException("OutputExists", "Refusing to overwrite an existing output/source path.");
            var facts = preverifiedFacts ?? SolidInspector.Inspect(shape);
            if (!facts.Valid || !facts.ExactValid || facts.SolidCount != 1 || facts.VolumeMm3 <= 0) throw new CadException("InvalidSolid", "Export requires one solid passing both standard and exact B-rep validation; no automatic tolerance repair is performed.");
            NativeProfile.Configure();
            Directory.CreateDirectory(Path.GetDirectoryName(destination));
            var stage = destination + ".staging-" + Guid.NewGuid().ToString("N") + ".step";
            using (var writer = new StepWriter())
                if (!writer.AddSolid(shape) || !writer.WriteToFile(stage)) throw new CadException("StepWriteFailure", "STEP transfer/write failed; staging artifacts retained for diagnostics.");
            var actual = StepDocument.ParseFile(stage);
            actual.CheckInputProfile();
            if (actual.Schema != "CONFIG_CONTROL_DESIGN" || Math.Abs(actual.LengthUnitToMm - 1) > 1e-12) throw new CadException("StepProfileFailure", "Writer did not produce classic AP203 millimetres.");
            File.Move(stage, destination, false); // Same-directory atomic publication; never overwrite.
            return actual;
        }

        internal static ImportedStep ReimportVerifiedExport(string path, StepDocument verifiedProfile, CancellationToken cancellation)
        {
            cancellation.ThrowIfCancellationRequested();
            var source = Path.GetFullPath(path);
            var profile = verifiedProfile ?? StepDocument.ParseFile(source);
            if (verifiedProfile == null)
                profile.CheckInputProfile();
            NativeProfile.Configure();
            using (var reader = new StepReader())
            {
                if (!reader.ReadFromFile(source)) throw new CadException("InvalidStep", "OCCT STEP reader rejected the file.");
                var shape = reader.GetRootShape();
                try
                {
                    cancellation.ThrowIfCancellationRequested();
                    var facts = SolidInspector.Inspect(shape);
                    if (facts.SolidCount != 1) throw new CadException(facts.SolidCount == 0 ? "SurfaceOnly" : "MultipleBodies", "Expected one solid after STEP transfer.");
                    if (!facts.Valid || facts.VolumeMm3 <= 0) throw new CadException("InvalidSolid", "Imported solid is invalid, open or has non-positive oriented volume.");
                    var procFacts = facts;
                    if (!facts.ExactValid)
                    {
                        using (var normalized = PcurveNormalizer.NormalizeCore(shape, facts, auditClosedReferences: false, cancellation: cancellation, verifyReference: false))
                        {
                            shape.Dispose();
                            shape = normalized.DetachShape();
                            procFacts = normalized.Report.NormalizedFacts;
                        }
                    }
                    return new ImportedStep
                    {
                        SourcePath = source,
                        Profile = profile,
                        Shape = shape,
                        Facts = procFacts,
                        SourceFacts = facts,
                        Limitations = Array.Empty<string>()
                    };
                }
                catch { shape?.Dispose(); throw; }
            }
        }
    }
}
