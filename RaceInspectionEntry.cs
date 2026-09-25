using System;
using System.Linq;
using LR1TrackEditor.Scene;

namespace LR1TrackEditor
{
    public sealed class RacePathEntry
    {
        public RaceInspectionPath Path { get; init; }
        public string Title => (Path.Kind == RaceInspectionPathKind.RrbRoute ? "RRB route — " : "GHB ghost — ") + Path.Name;
        public string Detail => Path.Points.Count + " points · " + (Path.DurationMs / 1000f).ToString("0.000") +
            " s · " + Path.CheckpointCrossings.Count + " checkpoint crossing(s) · " + Path.TimingBasis;
        public override string ToString() => Title;
    }

    public sealed class RaceCheckpointEntry
    {
        public RaceInspectionCheckpoint Checkpoint { get; init; }
        public int? SequenceOrder { get; init; }
        public string Title => "Checkpoint " + Checkpoint.Index +
            (SequenceOrder.HasValue ? " · primary order " + SequenceOrder.Value : " · alternate branch");
        public string Links => "Links: " + string.Join(", ", Checkpoint.Links.Select((target, index) =>
            new[] { "primary", "alternate 1", "alternate 2", "unused" }[index] + "=" + (target == 255 ? "none" : target.ToString())));
    }

    public sealed class RaceStartEntry
    {
        public RaceInspectionStart Start { get; init; }
        public string Title => "Grid position " + Start.Index;
        public string Position => "(" + Start.Position.X.ToString("0.##") + ", " + Start.Position.Y.ToString("0.##") +
            ", " + Start.Position.Z.ToString("0.##") + ")";
    }

    public sealed class RaceIssueEntry
    {
        public RaceInspectionIssue Issue { get; init; }
        public string Title => Issue.Severity + " · " + Issue.Code;
        public string Evidence => Issue.IsHeuristic ? "Editor heuristic" : "Native relationship check";
        public string Message => Issue.Message;
    }
}
