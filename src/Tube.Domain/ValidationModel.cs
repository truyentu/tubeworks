using System;
using System.Collections.Generic;
using System.Linq;

namespace Tube.Domain
{
    public sealed class ValidationMetric
    {
        public string Kind { get; }
        public string Region { get; }
        public double LowerBoundMm { get; }
        public double? UpperBoundMm { get; }
        public string Method { get; }
        public string Reason { get; }
        public string Status { get; }
        public ValidationMetric(string kind, string region, double lower, double? upper, string method, string reason = null, bool mandatoryFailure = false)
        {
            if (string.IsNullOrWhiteSpace(kind) || string.IsNullOrWhiteSpace(region) || string.IsNullOrWhiteSpace(method)) throw new ArgumentException("Metric identity and method required.");
            NumericalPolicy.RequireFinite(lower); if (upper.HasValue) NumericalPolicy.RequireFinite(upper.Value);
            if (lower < 0 || (upper.HasValue && upper.Value < lower)) throw new ArgumentOutOfRangeException(nameof(upper), "Require 0 <= L <= U.");
            Kind = kind; Region = region; LowerBoundMm = lower; UpperBoundMm = upper; Method = method; Reason = reason;
            Status = mandatoryFailure || lower > 0.05 ? "Failed" : upper.HasValue && upper.Value <= 0.05 ? "Verified" : "Unverified";
        }
    }
    public sealed class GeometryVerification
    {
        public string MethodVersion => "p11-representation-10";
        public string ReferenceScope => "Processing import versus pre-export joined B-rep with optional native normalization evidence; raw STEP/end-to-end acceptance pending";
        public string SourceSha256 { get; }
        public string SourceFingerprint { get; }
        public string OutputFingerprint { get; }
        public static IReadOnlyList<string> RequiredKinds { get; } = Array.AsReadOnly(new[] { "Topology", "Correspondence", "CutWalls", "Boundary", "Replacements", "Stations", "Section", "EndEnvelope", "Clocking", "DatumPose", "CarrierReference", "InputReference", "ErrorBudget" });
        public IReadOnlyList<ValidationMetric> Metrics { get; }
        public string Status { get; }
        public bool GeometryCertified => false; // End-to-end STEP acceptance belongs to P12.
        public double? MaximumErrorUpperBoundMm { get; }
        public IReadOnlyList<string> MissingKinds { get; }
        public GeometryVerification(IEnumerable<ValidationMetric> metrics, string sourceSha256 = null, string sourceFingerprint = null, string outputFingerprint = null)
        {
            SourceSha256 = sourceSha256; SourceFingerprint = sourceFingerprint; OutputFingerprint = outputFingerprint;
            if (metrics == null) throw new ArgumentNullException(nameof(metrics));
            var rows = metrics.ToArray(); if (rows.Any(m => m == null)) throw new ArgumentException("Null metric.");
            Metrics = Array.AsReadOnly(rows); MissingKinds = Array.AsReadOnly(RequiredKinds.Where(k => !Metrics.Any(m => m.Kind == k)).ToArray());
            Status = Metrics.Any(m => m.Status == "Failed") ? "Failed" : MissingKinds.Count == 0 && Metrics.All(m => m.Status == "Verified") ? "Verified" : "Unverified";
            // A maximum of separate stage errors is not a bound on their sequential
            // composition. Only complete-path budget metrics can supply a job upper.
            MaximumErrorUpperBoundMm = MissingKinds.Count == 0 && rows.All(m => m.UpperBoundMm.HasValue)
                ? rows.Where(m => m.Kind == "ErrorBudget").Max(m => m.UpperBoundMm.Value) : (double?)null;
        }
    }
    public sealed class BoundedFaceComparison
    {
        public IReadOnlyList<ValidationMetric> Metrics { get; }
        public string Status => Metrics.Any(m => m.Status == "Failed") ? "Failed" : Metrics.All(m => m.Status == "Verified") ? "Verified" : "Unverified";
        public double LowerBoundMm => Metrics.Max(m => m.LowerBoundMm);
        public double? UpperBoundMm => Metrics.All(m => m.UpperBoundMm.HasValue) ? Metrics.Max(m => m.UpperBoundMm.Value) : (double?)null;
        public BoundedFaceComparison(IEnumerable<ValidationMetric> metrics)
        { Metrics = Array.AsReadOnly(metrics.ToArray()); if (Metrics.Count == 0 || Metrics.Any(m => m == null)) throw new ArgumentException("Face metrics required."); }
    }
}
