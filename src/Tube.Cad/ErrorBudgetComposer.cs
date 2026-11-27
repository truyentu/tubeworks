using System;
using System.Collections.Generic;
using System.Linq;
using Tube.Domain;

namespace Tube.Cad
{
    public sealed class ErrorBudgetStage
    {
        public string Id { get; }
        public string SourceReference { get; }
        public string TargetReference { get; }
        public double? UpperBoundMm { get; }
        public double? LipschitzUpper { get; }
        public string Evidence { get; }
        public ErrorBudgetStage(string id, string sourceReference, string targetReference, double? upperBoundMm, double? lipschitzUpper, string evidence)
        {
            if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(sourceReference) || string.IsNullOrWhiteSpace(targetReference) || string.IsNullOrWhiteSpace(evidence)) throw new ArgumentException("Explicit stage, reference and evidence identities required.");
            if (upperBoundMm.HasValue && (!double.IsFinite(upperBoundMm.Value) || upperBoundMm < 0)
                || lipschitzUpper.HasValue && (!double.IsFinite(lipschitzUpper.Value) || lipschitzUpper < 0)) throw new ArgumentOutOfRangeException(nameof(upperBoundMm));
            Id = id; SourceReference = sourceReference; TargetReference = targetReference; UpperBoundMm = upperBoundMm; LipschitzUpper = lipschitzUpper; Evidence = evidence;
        }
    }
    public sealed class ErrorBudgetPath
    {
        public string Region { get; }
        public string SourceReference { get; }
        public string TargetReference { get; }
        public IReadOnlyList<ErrorBudgetStage> Stages { get; }
        public ErrorBudgetPath(string region, string sourceReference, string targetReference, IEnumerable<ErrorBudgetStage> stages)
        {
            if (string.IsNullOrWhiteSpace(region) || string.IsNullOrWhiteSpace(sourceReference) || string.IsNullOrWhiteSpace(targetReference) || stages == null) throw new ArgumentException("Path region/references/stages required.");
            Region = region; SourceReference = sourceReference; TargetReference = targetReference;
            var rows = stages.ToArray(); if (rows.Any(s => s == null)) throw new ArgumentException("Null budget stage."); Stages = Array.AsReadOnly(rows);
        }
    }
    public static class ErrorBudgetComposer
    {
        public static ValidationMetric Compose(ErrorBudgetPath path)
        {
            if (path == null) throw new ArgumentNullException(nameof(path));
            const string method = "Conditional sequential path: eNext <= LipschitzUpper*ePrevious + stageUpper; outward arithmetic. Supplied evidence/domain obligations remain the caller's responsibility";
            ValidationMetric Missing(string reason) => new ValidationMetric("ErrorBudget", path.Region, 0, null, method, reason);
            if (path.Stages.Count == 0 || path.Stages.Count > 4096 || path.Stages.Select(s => s.Id).Distinct(StringComparer.Ordinal).Count() != path.Stages.Count)
                return Missing("Empty, oversized or duplicate stage identity.");
            string reference = path.SourceReference; var bound = BoundInterval.Exact(0);
            foreach (var stage in path.Stages)
            {
                if (!string.Equals(stage.SourceReference, reference, StringComparison.Ordinal)) return Missing("Incompatible source/target reference at stage " + stage.Id + ".");
                if (!stage.UpperBoundMm.HasValue || !stage.LipschitzUpper.HasValue) return Missing("Missing displacement or Lipschitz evidence at stage " + stage.Id + ": " + stage.Evidence);
                try { bound = BoundInterval.Exact(stage.LipschitzUpper.Value) * bound + BoundInterval.Exact(stage.UpperBoundMm.Value); }
                catch (BoundUnavailable e) { return Missing("Nonfinite composed enclosure: " + e.Message); }
                reference = stage.TargetReference;
            }
            if (!string.Equals(reference, path.TargetReference, StringComparison.Ordinal)) return Missing("Path does not reach its declared target reference.");
            return new ValidationMetric("ErrorBudget", path.Region, 0, bound.Hi, method);
        }
        public static ValidationMetric CoveredPaths(IEnumerable<ErrorBudgetPath> paths, IEnumerable<string> requiredRegions)
        {
            if (paths == null || requiredRegions == null) throw new ArgumentNullException();
            const string method = "Conditional complete alternative-region coverage: max of independently composed sequential path uppers; coverage identities supplied by caller";
            ValidationMetric Missing(string reason) => new ValidationMetric("ErrorBudget", "job/covered-paths", 0, null, method, reason);
            var actual = paths.ToArray(); var required = requiredRegions.ToArray();
            if (actual.Any(p => p == null) || required.Length == 0 || required.Any(string.IsNullOrWhiteSpace)
                || required.Distinct(StringComparer.Ordinal).Count() != required.Length || actual.Select(p => p.Region).Distinct(StringComparer.Ordinal).Count() != actual.Length
                || !actual.Select(p => p.Region).OrderBy(x => x, StringComparer.Ordinal).SequenceEqual(required.OrderBy(x => x, StringComparer.Ordinal)))
                return Missing("Missing, duplicate or unexplained required region.");
            if (actual.Select(p => p.SourceReference).Distinct(StringComparer.Ordinal).Count() != 1 || actual.Select(p => p.TargetReference).Distinct(StringComparer.Ordinal).Count() != 1)
                return Missing("Alternative paths do not share declared source/target references.");
            var results = actual.Select(Compose).ToArray();
            if (results.Any(m => !m.UpperBoundMm.HasValue)) return Missing("At least one required region has an unresolved sequential path.");
            return new ValidationMetric("ErrorBudget", "job/covered-paths", 0, results.Max(m => m.UpperBoundMm.Value), method);
        }
    }
}
