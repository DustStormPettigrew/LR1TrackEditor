using System;
using System.Collections.Generic;

namespace LR1TrackEditor.Scene
{
    public enum TrackAssetStatus
    {
        Resolved,
        Missing,
        Skipped,
        Failed
    }

    public sealed class TrackAssetRecord
    {
        public string Role { get; init; } = string.Empty;
        public string SourcePath { get; init; } = string.Empty;
        public string Reference { get; init; } = string.Empty;
        public string Format { get; init; } = string.Empty;
        public string ResolvedPath { get; init; } = string.Empty;
        public TrackAssetStatus Status { get; init; }
        public bool Optional { get; init; }
        public bool Projected { get; init; }
        public string Detail { get; init; } = string.Empty;
        public IReadOnlyList<string> SearchDirectories { get; init; } = Array.Empty<string>();
    }
}
