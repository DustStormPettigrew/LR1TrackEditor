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
    }
}
