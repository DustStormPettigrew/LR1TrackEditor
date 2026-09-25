using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using LibLR1;
using LibLR1.Inspection;
using LR1Tools.Scene.Assembly;
using LR1Tools.Scene.Contracts;

namespace LR1TrackEditor.Scene
{
    public enum TrackIssueSeverity
    {
        Information,
        Warning,
        Error
    }

    public enum TrackIssueSource
    {
        NativeOutput,
        BlenderTrackDoctor
    }

    public sealed class TrackAssetIssue
    {
        public string Code { get; init; } = string.Empty;
        public TrackIssueSeverity Severity { get; init; }
        public TrackIssueSource Source { get; init; } = TrackIssueSource.NativeOutput;
        public string Message { get; init; } = string.Empty;
        public TrackAssetRecord Asset { get; init; }
        public string TargetObjectId { get; init; } = string.Empty;
        public int? TargetCheckpointIndex { get; init; }
        public bool HasViewportTarget => !string.IsNullOrWhiteSpace(TargetObjectId) || TargetCheckpointIndex.HasValue;
    }

    public sealed class TrackAssetAuditResult
    {
        public IReadOnlyList<TrackAssetRecord> Assets { get; init; } = Array.Empty<TrackAssetRecord>();
        public IReadOnlyList<TrackAssetIssue> Issues { get; init; } = Array.Empty<TrackAssetIssue>();
        public bool HasBlockingIssues => Issues.Any(issue => issue.Severity == TrackIssueSeverity.Error);
    }

    public static class TrackAssetAudit
    {
        public static TrackAssetAuditResult Analyze(IEnumerable<TrackAssetRecord> assets, TrackScene scene)
        {
            TrackAssetRecord[] records = assets?.Where(asset => asset != null).ToArray() ?? Array.Empty<TrackAssetRecord>();
            var issues = new List<TrackAssetIssue>();
            var inspections = new Dictionary<string, FormatInspectionResult<object>>(StringComparer.OrdinalIgnoreCase);

            foreach (TrackAssetRecord asset in records)
            {
                string targetObjectId = FindTargetObjectId(scene, asset.ResolvedPath);
                switch (asset.Status)
                {
                    case TrackAssetStatus.Missing:
                        issues.Add(Issue(asset.Optional ? "NATIVE.ASSET.MISSING_OPTIONAL" : "NATIVE.ASSET.MISSING_REQUIRED",
                            asset.Optional ? TrackIssueSeverity.Information : TrackIssueSeverity.Error,
                            asset.Detail, asset, targetObjectId));
                        break;
                    case TrackAssetStatus.Failed:
                        issues.Add(Issue("NATIVE.ASSET.LOAD_FAILED", TrackIssueSeverity.Error, asset.Detail, asset, targetObjectId));
                        break;
                    case TrackAssetStatus.Skipped:
                        issues.Add(Issue("NATIVE.ASSET.SKIPPED", TrackIssueSeverity.Information, asset.Detail, asset, targetObjectId));
                        break;
                    case TrackAssetStatus.Resolved:
                        InspectResolvedAsset(asset, targetObjectId, inspections, issues);
                        break;
                }
            }

            return new TrackAssetAuditResult { Assets = records, Issues = issues };
        }

        private static void InspectResolvedAsset(TrackAssetRecord asset, string targetObjectId,
            IDictionary<string, FormatInspectionResult<object>> inspections, IList<TrackAssetIssue> issues)
        {
            if (string.IsNullOrWhiteSpace(asset.ResolvedPath) || !File.Exists(asset.ResolvedPath))
            {
                issues.Add(Issue("NATIVE.ASSET.RESOLVED_PATH_MISSING", TrackIssueSeverity.Error,
                    "The asset resolved during assembly but is no longer present on disk.", asset, targetObjectId));
                return;
            }
            if (string.IsNullOrWhiteSpace(asset.Format) || asset.Format.Contains('|')) return;

            string inspectionKey = asset.Format + "|" + Path.GetFullPath(asset.ResolvedPath);
            if (!inspections.TryGetValue(inspectionKey, out FormatInspectionResult<object> inspection))
            {
                try
                {
                    inspection = FormatInspection.ReadRegistered(asset.Format, asset.ResolvedPath);
                }
                catch (Exception ex)
                {
                    issues.Add(Issue("NATIVE.OUTPUT.INSPECTION_FAILED", TrackIssueSeverity.Error,
                        ex.Message, asset, targetObjectId));
                    return;
                }
                inspections.Add(inspectionKey, inspection);
            }
            if (!inspection.ParseSucceeded)
            {
                issues.Add(Issue("NATIVE.OUTPUT.PARSE_FAILED", TrackIssueSeverity.Error,
                    inspection.ParseException?.Message ?? "Registered LibLR1 inspection failed.", asset, targetObjectId));
                return;
            }
            if (!inspection.CanWrite)
                issues.Add(Issue("NATIVE.OUTPUT.WRITE_UNSAFE", TrackIssueSeverity.Warning,
                    inspection.Issue?.Message ?? "LibLR1 reports that this document is unsafe to write.", asset, targetObjectId));
            else if (inspection.Document.GetType().GetMethod("Save", new[] { typeof(string) }) == null &&
                inspection.Document.GetType().GetMethod("Write", new[] { typeof(string) }) == null)
                issues.Add(Issue("NATIVE.OUTPUT.WRITE_UNAVAILABLE", TrackIssueSeverity.Information,
                    "LibLR1 can inspect this document but exposes no native writer.", asset, targetObjectId));

            if (inspection.Document is CPB cpb) InspectCheckpointLinks(asset, cpb, issues);
        }

        private static void InspectCheckpointLinks(TrackAssetRecord asset, CPB cpb, IList<TrackAssetIssue> issues)
        {
            CPB_Checkpoint[] checkpoints = cpb.Checkpoints ?? Array.Empty<CPB_Checkpoint>();
            for (int index = 0; index < checkpoints.Length; index++)
            {
                CPB_Checkpoint_NextLinks links = checkpoints[index]?.NextLinks;
                if (links == null)
                {
                    issues.Add(new TrackAssetIssue
                    {
                        Code = "NATIVE.CPB.LINKS_MISSING",
                        Severity = TrackIssueSeverity.Error,
                        Message = "Checkpoint " + index + " has no next-link record.",
                        Asset = asset,
                        TargetCheckpointIndex = index
                    });
                    continue;
                }
                CheckLink(asset, issues, index, "primary", links.NextPrimary, checkpoints.Length);
                CheckLink(asset, issues, index, "alternate 1", links.NextAlternate1, checkpoints.Length);
                CheckLink(asset, issues, index, "alternate 2", links.NextAlternate2, checkpoints.Length);
            }
        }

        private static void CheckLink(TrackAssetRecord asset, IList<TrackAssetIssue> issues,
            int checkpointIndex, string slot, int target, int checkpointCount)
        {
            if (target == 255 || (target >= 0 && target < checkpointCount)) return;
            issues.Add(new TrackAssetIssue
            {
                Code = "NATIVE.CPB.LINK_OUT_OF_RANGE",
                Severity = TrackIssueSeverity.Error,
                Message = "Checkpoint " + checkpointIndex + " " + slot + " link targets " + target +
                    ", outside the 0.." + Math.Max(0, checkpointCount - 1) + " checkpoint range.",
                Asset = asset,
                TargetCheckpointIndex = checkpointIndex
            });
        }

        private static TrackAssetIssue Issue(string code, TrackIssueSeverity severity, string message,
            TrackAssetRecord asset, string targetObjectId) => new TrackAssetIssue
        {
            Code = code,
            Severity = severity,
            Source = TrackIssueSource.NativeOutput,
            Message = string.IsNullOrWhiteSpace(message) ? code : message,
            Asset = asset,
            TargetObjectId = targetObjectId ?? string.Empty
        };

        private static string FindTargetObjectId(TrackScene scene, string sourcePath)
        {
            if (scene == null || string.IsNullOrWhiteSpace(sourcePath)) return string.Empty;
            return scene.Objects.FirstOrDefault(item => item != null && PathsEqual(item.SourcePath, sourcePath))?.Id ?? string.Empty;
        }

        private static bool PathsEqual(string left, string right)
        {
            if (string.IsNullOrWhiteSpace(left) || string.IsNullOrWhiteSpace(right)) return false;
            try { return string.Equals(Path.GetFullPath(left), Path.GetFullPath(right), StringComparison.OrdinalIgnoreCase); }
            catch { return string.Equals(left, right, StringComparison.OrdinalIgnoreCase); }
        }
    }
}
