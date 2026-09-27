using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace LR1TrackEditor
{
    public partial class EditorWindow
    {
        private readonly Dictionary<string, NativeSourceSnapshot> m_saveSourceSnapshots =
            new Dictionary<string, NativeSourceSnapshot>(StringComparer.OrdinalIgnoreCase);

        private void RememberSaveSource(string assetKey, string path)
        {
            if (!m_saveSourceSnapshots.TryGetValue(assetKey, out NativeSourceSnapshot snapshot) ||
                (string.IsNullOrWhiteSpace(snapshot.Path) && !string.IsNullOrWhiteSpace(path)))
                m_saveSourceSnapshots[assetKey] = NativeSourceSnapshot.Capture(path);
        }

        private void RememberSavedSource(string assetKey, string path) =>
            m_saveSourceSnapshots[assetKey] = NativeSourceSnapshot.Capture(path);

        private void ClearSaveSources() => m_saveSourceSnapshots.Clear();

        private void ForgetSaveSources(IEnumerable<string> assetKeys)
        {
            foreach (string key in assetKeys) m_saveSourceSnapshots.Remove(key);
        }

        private IReadOnlyList<TrackSavePlanItem> BuildDirtySavePlan()
        {
            lock (m_editLock)
            {
                var result = new List<TrackSavePlanItem>();
                foreach (string key in m_editHistory.GetDirtyAssetKeys())
                {
                    if (!m_editAssets.TryGetValue(key, out (string Format, string Path) state)) continue;
                    object asset = m_assetKeys.FirstOrDefault(item => string.Equals(item.Value, key, StringComparison.OrdinalIgnoreCase)).Key;
                    bool registeredWriter = NativeSaveService.CanWrite(state.Format, asset, out string reason);
                    bool hasDestination = !string.IsNullOrWhiteSpace(state.Path);
                    bool canWrite = registeredWriter && hasDestination;
                    string capability = registeredWriter
                        ? hasDestination ? "Writable through the registered LibLR1 writer" : "Writer available; choose a destination with Save As first"
                        : "Read-only: " + reason;
                    result.Add(new TrackSavePlanItem
                    {
                        AssetKey = key,
                        Format = state.Format,
                        Asset = asset,
                        SourcePath = state.Path,
                        DestinationPath = state.Path,
                        ExpectedSource = m_saveSourceSnapshots.TryGetValue(key, out NativeSourceSnapshot snapshot)
                            ? snapshot
                            : NativeSourceSnapshot.Capture(state.Path),
                        CanWrite = canWrite,
                        WriteCapability = capability,
                        Operation = canWrite ? "Validate candidate, retain .bak, then replace destination" : "Inspect only",
                        IsSelected = canWrite
                    });
                }
                return result.OrderBy(item => item.Format, StringComparer.OrdinalIgnoreCase)
                    .ThenBy(item => item.DestinationPath, StringComparer.OrdinalIgnoreCase).ToArray();
            }
        }

        private async Task ShowDirtySaveDialogAsync()
        {
            IReadOnlyList<TrackSavePlanItem> plan = BuildDirtySavePlan();
            if (plan.Count == 0)
            {
                await ShowMessageAsync("Save", "There are no changed native files to save.");
                return;
            }

            var saveWindow = new SaveWindow(plan);
            await saveWindow.ShowDialog(this);
            if (!saveWindow.SaveRequested) return;

            // Native documents remain mutable editor state, so keep serialization on the UI thread.
            IReadOnlyList<NativeSaveResult> results = NativeSaveService.SaveBatch(saveWindow.SelectedItems);
            foreach (NativeSaveResult result in results.Where(result => result.Saved))
                MarkAssetSaved(result.Item.Asset, result.Item.DestinationPath);

            string summary = string.Join(Environment.NewLine + Environment.NewLine, results.Select(result =>
                (result.Saved ? "Saved " : "Not saved ") + result.Item.Format + " " +
                (string.IsNullOrWhiteSpace(result.Item.DestinationPath) ? "(no destination)" : Path.GetFileName(result.Item.DestinationPath)) +
                Environment.NewLine + result.Message));
            await ShowMessageAsync(results.All(result => result.Saved) ? "Save complete" : "Save results", summary);
        }

        private async Task<bool> SaveNativeBatchAsync(IEnumerable<(string Format, object Asset, string Path)> assets)
        {
            TrackSavePlanItem[] requests = assets
                .Where(item => item.Asset != null && !string.IsNullOrWhiteSpace(item.Path))
                .Select(item =>
                {
                    bool canWrite = NativeSaveService.CanWrite(item.Format, item.Asset, out string reason);
                    return new TrackSavePlanItem
                    {
                        Format = item.Format,
                        Asset = item.Asset,
                        SourcePath = item.Path,
                        DestinationPath = item.Path,
                        ExpectedSource = NativeSourceSnapshot.Capture(item.Path),
                        CanWrite = canWrite,
                        WriteCapability = canWrite ? "Writable through the registered LibLR1 writer" : "Read-only: " + reason,
                        IsSelected = true
                    };
                }).ToArray();
            if (requests.Length == 0) return false;

            IReadOnlyList<NativeSaveResult> results = NativeSaveService.SaveBatch(requests);
            foreach (NativeSaveResult result in results.Where(result => result.Saved))
                MarkAssetSaved(result.Item.Asset, result.Item.DestinationPath);
            if (results.All(result => result.Saved)) return true;

            string summary = string.Join(Environment.NewLine + Environment.NewLine, results.Select(result =>
                (result.Saved ? "Saved " : "Not saved ") + result.Item.Format + " " + Path.GetFileName(result.Item.DestinationPath) +
                Environment.NewLine + result.Message));
            await ShowMessageAsync("Save results", summary);
            return false;
        }

        private IReadOnlyList<(string Format, object Asset, string Path)> IncludeDirtyGameplayAssets(
            IEnumerable<(string Format, object Asset, string Path)> requested)
        {
            var result = requested.Where(item => item.Asset != null && !string.IsNullOrWhiteSpace(item.Path)).ToList();
            AddIfDirty("HZB", m_game?.hzb, m_game?.currentHZBfile);
            AddIfDirty("TRB", m_game?.environmentTriggerFile, m_game?.currentEnvironmentTriggerPath);
            AddIfDirty("TRB", m_game?.mainTriggerFile, m_game?.currentMainTriggerPath);
            return result;

            void AddIfDirty(string format, object asset, string path)
            {
                if (asset == null || string.IsNullOrWhiteSpace(path) || result.Any(item => ReferenceEquals(item.Asset, asset))) return;
                lock (m_editLock)
                {
                    if (!m_assetKeys.TryGetValue(asset, out string key) || !m_editHistory.GetDirtyAssetKeys().Contains(key)) return;
                }
                result.Add((format, asset, path));
            }
        }
    }
}
