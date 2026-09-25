using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using LibLR1.Inspection;
using LibLR1.Schema;

namespace LR1TrackEditor
{
    internal sealed class NativeSourceSnapshot
    {
        public string Path { get; }
        public bool Existed { get; }
        public long Length { get; }
        public string Sha256 { get; }

        private NativeSourceSnapshot(string path, bool existed, long length, string sha256)
        {
            Path = path ?? string.Empty;
            Existed = existed;
            Length = length;
            Sha256 = sha256 ?? string.Empty;
        }

        public static NativeSourceSnapshot Capture(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return new NativeSourceSnapshot(string.Empty, false, 0, string.Empty);
            string fullPath = System.IO.Path.GetFullPath(path);
            if (!File.Exists(fullPath)) return new NativeSourceSnapshot(fullPath, false, 0, string.Empty);
            using FileStream stream = File.Open(fullPath, FileMode.Open, FileAccess.Read, FileShare.Read);
            return new NativeSourceSnapshot(fullPath, true, stream.Length, Convert.ToHexString(SHA256.HashData(stream)));
        }

        public bool MatchesCurrent(out string reason)
        {
            reason = string.Empty;
            if (string.IsNullOrWhiteSpace(Path)) return true;
            if (File.Exists(Path) != Existed)
            {
                reason = Existed ? "The source file was removed after it was loaded." : "A file now exists at the destination.";
                return false;
            }
            if (!Existed) return true;

            using FileStream stream = File.Open(Path, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (stream.Length != Length || !string.Equals(Convert.ToHexString(SHA256.HashData(stream)), Sha256, StringComparison.Ordinal))
            {
                reason = "The source file changed on disk after it was loaded or last saved.";
                return false;
            }
            return true;
        }
    }

    internal sealed class TrackSavePlanItem
    {
        public string AssetKey { get; init; }
        public string Format { get; init; }
        public object Asset { get; init; }
        public string SourcePath { get; init; }
        public string DestinationPath { get; init; }
        public NativeSourceSnapshot ExpectedSource { get; init; }
        public bool CanWrite { get; init; }
        public string WriteCapability { get; init; }
        public string Operation { get; init; }
        public bool IsSelected { get; set; }
    }

    internal sealed class NativeSaveResult
    {
        public TrackSavePlanItem Item { get; init; }
        public bool Saved { get; init; }
        public string Message { get; init; }
        public string BackupPath { get; init; }
    }

    internal sealed class PreparedNativeSave : IDisposable
    {
        public TrackSavePlanItem Item { get; }
        public string CandidatePath { get; }

        public PreparedNativeSave(TrackSavePlanItem item, string candidatePath)
        {
            Item = item;
            CandidatePath = candidatePath;
        }

        public void Dispose()
        {
            if (File.Exists(CandidatePath)) File.Delete(CandidatePath);
        }
    }

    /// <summary>
    /// Builds validated same-directory candidates, then commits each destination
    /// independently with a one-time backup. A failed preflight commits nothing.
    /// </summary>
    internal static class NativeSaveService
    {
        public static bool CanWrite(string format, object asset, out string reason)
        {
            reason = string.Empty;
            if (string.IsNullOrWhiteSpace(format) || asset == null)
            {
                reason = "No native document is available.";
                return false;
            }
            try
            {
                Type rootType = SchemaStructureProvider.GetRootType(format);
                if (!rootType.IsInstanceOfType(asset))
                {
                    reason = "The loaded document does not match the registered " + format + " type.";
                    return false;
                }
                if (asset is IFormatWriteSafety safety && !safety.CanWrite)
                {
                    reason = safety.WriteBlockReason ?? "LibLR1 reports that this document is not safe to write.";
                    return false;
                }
                if (asset.GetType().GetMethod("Save", new[] { typeof(string) }) == null &&
                    asset.GetType().GetMethod("Write", new[] { typeof(string) }) == null)
                {
                    reason = "LibLR1 has no registered writer for this document.";
                    return false;
                }
                return true;
            }
            catch (Exception ex) when (ex is ArgumentException || ex is InvalidOperationException || ex is KeyNotFoundException)
            {
                reason = ex.Message;
                return false;
            }
        }

        public static IReadOnlyList<NativeSaveResult> SaveBatch(IEnumerable<TrackSavePlanItem> items)
        {
            List<TrackSavePlanItem> requests = items?.Where(item => item != null).ToList()
                ?? throw new ArgumentNullException(nameof(items));
            if (requests.Count == 0) return Array.Empty<NativeSaveResult>();

            string duplicate = requests
                .Where(item => !string.IsNullOrWhiteSpace(item.DestinationPath))
                .GroupBy(item => Path.GetFullPath(item.DestinationPath), StringComparer.OrdinalIgnoreCase)
                .FirstOrDefault(group => group.Count() > 1)?.Key;
            if (duplicate != null)
                return requests.Select(item => Failure(item, "Preflight failed: multiple selected entries target " + duplicate + ".")).ToArray();

            List<PreparedNativeSave> prepared = new List<PreparedNativeSave>();
            try
            {
                foreach (TrackSavePlanItem item in requests)
                {
                    try
                    {
                        prepared.Add(Prepare(item));
                    }
                    catch (Exception ex)
                    {
                        return requests.Select(request => request == item
                            ? Failure(request, "Candidate validation failed: " + ex.Message)
                            : Failure(request, "Not saved because another selected candidate failed validation.")).ToArray();
                    }
                }

                List<NativeSaveResult> results = new List<NativeSaveResult>();
                foreach (PreparedNativeSave candidate in prepared)
                {
                    try
                    {
                        results.Add(Commit(candidate));
                    }
                    catch (Exception ex)
                    {
                        results.Add(Failure(candidate.Item, "Commit failed: " + ex.Message));
                    }
                }
                return results;
            }
            finally
            {
                foreach (PreparedNativeSave candidate in prepared) candidate.Dispose();
            }
        }

        public static void SaveAtomic(string format, object asset, string destination)
        {
            var item = new TrackSavePlanItem
            {
                Format = format,
                Asset = asset,
                SourcePath = destination,
                DestinationPath = destination,
                ExpectedSource = NativeSourceSnapshot.Capture(destination),
                CanWrite = true
            };
            NativeSaveResult result = SaveBatch(new[] { item }).Single();
            if (!result.Saved) throw new IOException(result.Message);
        }

        private static PreparedNativeSave Prepare(TrackSavePlanItem item)
        {
            if (!item.CanWrite) throw new InvalidOperationException(item.WriteCapability ?? "This entry is read-only.");
            if (!CanWrite(item.Format, item.Asset, out string reason)) throw new InvalidOperationException(reason);
            if (string.IsNullOrWhiteSpace(item.DestinationPath)) throw new InvalidOperationException("No destination path is available. Use Save As first.");
            string target = Path.GetFullPath(item.DestinationPath);
            string directory = Path.GetDirectoryName(target);
            if (string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory))
                throw new DirectoryNotFoundException("Save directory does not exist: " + directory);
            if (item.ExpectedSource != null && !item.ExpectedSource.MatchesCurrent(out string sourceReason))
                throw new IOException(sourceReason);

            string candidate = target + ".lr1trackeditor-" + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                FormatInspection.WriteRegistered(item.Format, item.Asset, candidate);
                FormatInspectionResult<object> validation = FormatInspection.ReadRegistered(item.Format, candidate);
                if (!validation.ParseSucceeded)
                    throw new InvalidDataException("The LibLR1 candidate failed registered reload validation.", validation.ParseException);
                if (!validation.CanWrite)
                    throw new InvalidDataException("The LibLR1 candidate reloaded with a write-safety issue: " + (validation.Issue?.Message ?? candidate));
                return new PreparedNativeSave(item, candidate);
            }
            catch
            {
                if (File.Exists(candidate)) File.Delete(candidate);
                throw;
            }
        }

        private static NativeSaveResult Commit(PreparedNativeSave prepared)
        {
            TrackSavePlanItem item = prepared.Item;
            if (item.ExpectedSource != null && !item.ExpectedSource.MatchesCurrent(out string sourceReason))
                throw new IOException(sourceReason);

            string target = Path.GetFullPath(item.DestinationPath);
            string backup = string.Empty;
            if (File.Exists(target))
            {
                backup = target + ".bak";
                if (!File.Exists(backup)) File.Copy(target, backup, false);
            }
            File.Move(prepared.CandidatePath, target, true);
            return new NativeSaveResult
            {
                Item = item,
                Saved = true,
                BackupPath = backup,
                Message = string.IsNullOrWhiteSpace(backup) ? "Saved new file." : "Saved; backup retained at " + backup + "."
            };
        }

        private static NativeSaveResult Failure(TrackSavePlanItem item, string message) => new NativeSaveResult
        {
            Item = item,
            Saved = false,
            Message = message ?? "Save failed.",
            BackupPath = string.Empty
        };
    }
}
