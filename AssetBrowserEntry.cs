using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using LR1TrackEditor.Scene;
using LR1Tools.Scene.Assembly;

namespace LR1TrackEditor
{
    public sealed class AssetBrowserEntry
    {
        public TrackAssetRecord Asset { get; init; }
        public IReadOnlyList<AssetIssueEntry> Issues { get; init; } = Array.Empty<AssetIssueEntry>();
        public bool ShowGroupHeader { get; set; }
        public string GroupHeader { get; set; } = string.Empty;
        public string Title => Asset.Role + " — " + (!string.IsNullOrWhiteSpace(Asset.Reference)
            ? Asset.Reference : !string.IsNullOrWhiteSpace(Asset.ResolvedPath) ? Path.GetFileName(Asset.ResolvedPath) : "(no reference)");
        public string FormatText => string.IsNullOrWhiteSpace(Asset.Format) ? "Unknown format" : Asset.Format;
        public string StatusText => Asset.Status.ToString();
        public string IssueCountText => Issues.Count == 0 ? "" : Issues.Count + " issue(s)";
        public string ProjectionText => Asset.Projected ? "Projected into the viewport" : "Not projected";
        public string OptionalityText => Asset.Optional ? "Optional reference" : "Required reference";
        public string SourcePathText => Empty(Asset.SourcePath);
        public string ResolvedPathText => Empty(Asset.ResolvedPath);
        public string SearchDirectoriesText => Asset.SearchDirectories == null || Asset.SearchDirectories.Count == 0
            ? "(none)" : string.Join(Environment.NewLine, Asset.SearchDirectories);
        public string DetailText => Empty(Asset.Detail);
        public string SearchText => string.Join(" ", new[]
        {
            Asset.Role, Asset.Reference, Asset.Format, Asset.Status.ToString(), Asset.SourcePath,
            Asset.ResolvedPath, Asset.Detail, ProjectionText, OptionalityText,
            string.Join(" ", Issues.Select(issue => issue.SearchText))
        }.Where(value => !string.IsNullOrWhiteSpace(value)));

        private static string Empty(string value) => string.IsNullOrWhiteSpace(value) ? "(none)" : value;
    }

    public sealed class AssetIssueEntry
    {
        public TrackAssetIssue Issue { get; init; }
        public string Code => Issue.Code;
        public string SeverityText => Issue.Severity.ToString();
        public string SourceText => Issue.Source == TrackIssueSource.NativeOutput ? "Native output check" : "Blender Track Doctor";
        public string Message => Issue.Message;
        public bool HasTarget => Issue.HasViewportTarget;
        public string SearchText => Code + " " + SeverityText + " " + SourceText + " " + Message;
    }
}
