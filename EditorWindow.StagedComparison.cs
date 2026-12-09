using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using LR1TrackEditor.Scene;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace LR1TrackEditor
{
    public partial class EditorWindow
    {
        private StagedBuildComparisonResult m_stagedComparison;

        private async void MenuOpenStagedBuild_Click(object sender, RoutedEventArgs e) =>
            await OpenStagedBuildAsync(false);

        private async void MenuOpenStagedBuildDirectory_Click(object sender, RoutedEventArgs e) =>
            await OpenStagedBuildAsync(true);

        private async Task OpenStagedBuildAsync(bool selectDirectory)
        {
            string[] dirty = GetDirtyFileLabels();
            if (dirty.Length > 0)
            {
                bool discard = await ShowConfirmAsync("Unsaved changes",
                    "Opening a staged comparison loads its selected source track. Discard changes in: " +
                    string.Join(", ", dirty) + "?");
                if (!discard) return;
            }

            TopLevel topLevel = TopLevel.GetTopLevel(this);
            if (topLevel == null) return;
            IReadOnlyList<IStorageFile> manifests = await topLevel.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "Open LR1Tools staged-build manifest",
                AllowMultiple = false,
                FileTypeFilter = new[]
                {
                    new FilePickerFileType("LR1Tools staged build") { Patterns = new[] { "lr1tools-build-manifest.json", "*.json" } }
                }
            });
            string manifestPath = manifests.Count == 0 ? null : manifests[0].TryGetLocalPath();
            if (manifestPath == null) return;

            string sourcePath;
            if (selectDirectory)
            {
                IReadOnlyList<IStorageFolder> sources = await topLevel.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
                {
                    Title = "Select the source track directory for comparison",
                    AllowMultiple = false
                });
                sourcePath = sources.Count == 0 ? null : sources[0].TryGetLocalPath();
            }
            else
            {
                IReadOnlyList<IStorageFile> sources = await topLevel.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
                {
                    Title = "Select the source track RAB for comparison",
                    AllowMultiple = false,
                    FileTypeFilter = new[] { new FilePickerFileType("Source track") { Patterns = new[] { "*.RAB" } } }
                });
                sourcePath = sources.Count == 0 ? null : sources[0].TryGetLocalPath();
            }
            if (sourcePath == null) return;

            try
            {
                StagedBuildComparisonResult comparison = await Task.Run(() => StagedBuildComparison.Open(manifestPath, sourcePath));
                await LoadSelectedFileAsync(comparison.SourceRabPath, 1);
                SetStagedComparison(comparison);
                MainTabControl.SelectedItem = BuildComparisonTabItem;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("Staged build open failed: " + ex);
                await ShowMessageAsync("Staged build rejected", ex.Message);
            }
        }

        private void SetStagedComparison(StagedBuildComparisonResult comparison)
        {
            m_stagedComparison = comparison;
            if (m_game != null)
            {
                m_game.stagedComparison = comparison;
                m_game.stagedComparisonOverlayMode = StagedComparisonOverlayMode.Both;
                m_game.selectedStagedComparison = null;
            }
            ComparisonOverlayComboBox.ItemsSource = Enum.GetValues<StagedComparisonOverlayMode>();
            ComparisonOverlayComboBox.SelectedItem = StagedComparisonOverlayMode.Both;
            StagedFileListBox.ItemsSource = comparison.Files
                .OrderBy(item => FileStatusOrder(item.Kind))
                .ThenBy(item => item.RelativePath, StringComparer.OrdinalIgnoreCase)
                .Select(item => new StagedFileComparisonEntry { Comparison = item }).ToArray();
            StagedSemanticListBox.ItemsSource = comparison.SemanticChanges
                .OrderBy(item => item.Category, StringComparer.OrdinalIgnoreCase)
                .ThenBy(item => item.Identity, StringComparer.OrdinalIgnoreCase)
                .Select(item => new StagedSemanticComparisonEntry { Comparison = item }).ToArray();

            int changed = comparison.Files.Count(item => item.Kind != StagedFileChangeKind.Unchanged);
            int uncertain = comparison.SemanticChanges.Count(item => !item.IdentityReliable);
            StagedComparisonSummaryLabel.Text = comparison.PackageName + ": " + changed + " changed native file(s), " +
                comparison.SemanticChanges.Count + " semantic difference(s), " + uncertain + " uncertain identity result(s).";
            StagedComparisonPathsLabel.Text = "Source: " + comparison.SourceRabPath + Environment.NewLine +
                "Staged: " + comparison.StagedRabPath + Environment.NewLine +
                "Manifest changes: " + comparison.ManifestChangeRecordCount +
                " historical record(s), not used as the comparison baseline; Track Doctor: " +
                comparison.TrackDoctorIssueCount + " finding(s).";
            StagedComparisonEmptyLabel.IsVisible = false;
            StagedComparisonPanel.IsVisible = true;
        }

        public void ClearStagedComparison()
        {
            Dispatcher.UIThread.Post(() =>
            {
                m_stagedComparison = null;
                if (m_game != null)
                {
                    m_game.stagedComparison = null;
                    m_game.selectedStagedComparison = null;
                }
                if (StagedFileListBox != null) StagedFileListBox.ItemsSource = null;
                if (StagedSemanticListBox != null) StagedSemanticListBox.ItemsSource = null;
                if (StagedComparisonPanel != null) StagedComparisonPanel.IsVisible = false;
                if (StagedComparisonEmptyLabel != null) StagedComparisonEmptyLabel.IsVisible = true;
            });
        }

        private void ComparisonOverlay_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (m_game != null && ComparisonOverlayComboBox.SelectedItem is StagedComparisonOverlayMode mode)
                m_game.stagedComparisonOverlayMode = mode;
        }

        private void StagedSemantic_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            StagedSemanticComparison change = (StagedSemanticListBox.SelectedItem as StagedSemanticComparisonEntry)?.Comparison;
            if (m_game != null) m_game.selectedStagedComparison = change;
        }

        private void ClearStagedComparison_Click(object sender, RoutedEventArgs e) => ClearStagedComparison();

        private static int FileStatusOrder(StagedFileChangeKind kind) => kind switch
        {
            StagedFileChangeKind.Changed => 0,
            StagedFileChangeKind.Added => 1,
            StagedFileChangeKind.Removed => 2,
            StagedFileChangeKind.Unchanged => 3,
            _ => 4
        };
    }
}
