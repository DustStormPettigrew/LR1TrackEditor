using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using LR1TrackEditor.Scene;
using LR1Tools.Scene.Assembly;
using LR1Tools.Scene.Contracts;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace LR1TrackEditor
{
    public partial class EditorWindow
    {
        private TrackAssetAuditResult m_assetAudit = new TrackAssetAuditResult();
        private List<AssetBrowserEntry> m_assetEntries = new List<AssetBrowserEntry>();

        public void refreshAssets()
        {
            TrackSceneDocument document = m_game?.sceneDocument;
            TrackAssetAuditResult audit = document == null
                ? new TrackAssetAuditResult()
                : TrackAssetAudit.Analyze(document.Assets, document.Scene);
            Dispatcher.UIThread.Post(() =>
            {
                m_assetAudit = audit;
                m_assetEntries = audit.Assets.Select(asset => new AssetBrowserEntry
                {
                    Asset = asset,
                    Issues = audit.Issues.Where(issue => ReferenceEquals(issue.Asset, asset))
                        .Select(issue => new AssetIssueEntry { Issue = issue }).ToArray()
                }).ToList();
                ApplyAssetFilter();
            });
        }

        private void AssetSearch_TextChanged(object sender, TextChangedEventArgs e) => ApplyAssetFilter();

        private void ApplyAssetFilter()
        {
            if (AssetBrowserListBox == null) return;
            string filter = AssetSearchTextBox?.Text?.Trim() ?? string.Empty;
            AssetBrowserEntry selected = AssetBrowserListBox.SelectedItem as AssetBrowserEntry;
            AssetBrowserEntry[] visible = m_assetEntries
                .Where(entry => filter.Length == 0 || entry.SearchText.Contains(filter, StringComparison.OrdinalIgnoreCase))
                .OrderBy(entry => StatusOrder(entry.Asset.Status))
                .ThenBy(entry => entry.Asset.Role, StringComparer.OrdinalIgnoreCase)
                .ThenBy(entry => entry.Asset.Reference, StringComparer.OrdinalIgnoreCase)
                .ToArray();
            TrackAssetStatus? previous = null;
            foreach (AssetBrowserEntry entry in visible)
            {
                entry.ShowGroupHeader = previous != entry.Asset.Status;
                entry.GroupHeader = entry.Asset.Status + " (" + visible.Count(item => item.Asset.Status == entry.Asset.Status) + ")";
                previous = entry.Asset.Status;
            }
            AssetBrowserListBox.ItemsSource = visible;
            if (selected != null && visible.Contains(selected)) AssetBrowserListBox.SelectedItem = selected;
            else if (visible.Length > 0) AssetBrowserListBox.SelectedIndex = 0;
            else ShowAssetDetails(null);

            int errors = m_assetAudit.Issues.Count(issue => issue.Severity == TrackIssueSeverity.Error);
            int warnings = m_assetAudit.Issues.Count(issue => issue.Severity == TrackIssueSeverity.Warning);
            AssetBrowserSummaryLabel.Text = visible.Length + " of " + m_assetEntries.Count + " assets; " +
                errors + " native error(s), " + warnings + " warning(s)";
        }

        private void AssetBrowser_SelectionChanged(object sender, SelectionChangedEventArgs e) =>
            ShowAssetDetails(AssetBrowserListBox.SelectedItem as AssetBrowserEntry);

        private void ShowAssetDetails(AssetBrowserEntry entry)
        {
            AssetDetailsPanel.IsVisible = entry != null;
            if (entry == null)
            {
                AssetIssueListBox.ItemsSource = null;
                AssetFocusTargetButton.IsVisible = false;
                return;
            }
            TrackAssetRecord asset = entry.Asset;
            AssetDetailsTitleLabel.Text = entry.Title;
            AssetDetailsStatusLabel.Text = entry.StatusText + " · " + entry.FormatText + " · " + entry.OptionalityText;
            AssetDetailsSourceLabel.Text = entry.SourcePathText;
            AssetDetailsReferenceLabel.Text = string.IsNullOrWhiteSpace(asset.Reference) ? "(none)" : asset.Reference;
            AssetDetailsResolvedLabel.Text = entry.ResolvedPathText;
            AssetDetailsSearchLocationsLabel.Text = entry.SearchDirectoriesText;
            AssetDetailsReasonLabel.Text = entry.ProjectionText + Environment.NewLine + entry.DetailText;
            AssetIssueListBox.ItemsSource = entry.Issues;
            AssetIssueListBox.SelectedIndex = entry.Issues.Count > 0 ? 0 : -1;
            UpdateAssetTargetButton();
        }

        private void AssetIssue_SelectionChanged(object sender, SelectionChangedEventArgs e) => UpdateAssetTargetButton();

        private void UpdateAssetTargetButton()
        {
            AssetIssueEntry issue = AssetIssueListBox?.SelectedItem as AssetIssueEntry;
            AssetBrowserEntry asset = AssetBrowserListBox?.SelectedItem as AssetBrowserEntry;
            AssetFocusTargetButton.IsVisible = issue?.HasTarget == true || FindAssetTarget(asset)?.Length > 0;
        }

        private void AssetFocusTarget_Click(object sender, RoutedEventArgs e)
        {
            if (m_game == null) return;
            AssetIssueEntry selectedIssue = AssetIssueListBox.SelectedItem as AssetIssueEntry;
            if (selectedIssue?.Issue.TargetCheckpointIndex is int checkpointIndex &&
                m_game.cpb?.Checkpoints != null && checkpointIndex >= 0 && checkpointIndex < m_game.cpb.Checkpoints.Length)
            {
                m_game.selectedViewerObject = ViewerSelectionType.Checkpoint;
                m_game.selectedCheckpointIndex = checkpointIndex;
                m_game.editingRRBindex = -1;
                m_game.selectedRRBPointIndex = -1;
                ActivateGameSurfaceInput();
                return;
            }

            string targetId = selectedIssue?.Issue.TargetObjectId;
            if (string.IsNullOrWhiteSpace(targetId)) targetId = FindAssetTarget(AssetBrowserListBox.SelectedItem as AssetBrowserEntry);
            if (!string.IsNullOrWhiteSpace(targetId)) SelectSceneObject(targetId);
        }

        private string FindAssetTarget(AssetBrowserEntry entry)
        {
            string path = entry?.Asset?.ResolvedPath;
            TrackScene scene = m_game?.sceneDocument?.Scene;
            if (scene == null || string.IsNullOrWhiteSpace(path)) return string.Empty;
            return scene.Objects.FirstOrDefault(item => item != null && PathsEqual(item.SourcePath, path))?.Id ?? string.Empty;
        }

        private static int StatusOrder(TrackAssetStatus status) => status switch
        {
            TrackAssetStatus.Failed => 0,
            TrackAssetStatus.Missing => 1,
            TrackAssetStatus.Resolved => 2,
            TrackAssetStatus.Skipped => 3,
            _ => 4
        };

        private static bool PathsEqual(string left, string right)
        {
            if (string.IsNullOrWhiteSpace(left) || string.IsNullOrWhiteSpace(right)) return false;
            try { return string.Equals(Path.GetFullPath(left), Path.GetFullPath(right), StringComparison.OrdinalIgnoreCase); }
            catch { return string.Equals(left, right, StringComparison.OrdinalIgnoreCase); }
        }
    }
}
