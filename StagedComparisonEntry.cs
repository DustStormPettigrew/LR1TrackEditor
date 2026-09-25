using LR1TrackEditor.Scene;

namespace LR1TrackEditor
{
    public sealed class StagedFileComparisonEntry
    {
        public StagedFileComparison Comparison { get; init; }
        public string Title => Comparison.Kind + " — " + Comparison.RelativePath;
        public string Detail => Comparison.Kind == StagedFileChangeKind.Unchanged
            ? "SHA-256 matches the selected source."
            : "Source: " + ShortHash(Comparison.SourceSha256) + "  Staged: " + ShortHash(Comparison.StagedSha256);

        private static string ShortHash(string value) => string.IsNullOrWhiteSpace(value) ? "(absent)" : value[..12];
    }

    public sealed class StagedSemanticComparisonEntry
    {
        public StagedSemanticComparison Comparison { get; init; }
        public string Title => Comparison.Kind + " " + Comparison.Category + " — " + Comparison.Identity;
        public string Summary => Comparison.Summary;
        public string Confidence => Comparison.IdentityReliable ? "Stable identity" : "Identity mismatch; summary only";
    }
}
