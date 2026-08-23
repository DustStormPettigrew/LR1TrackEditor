using System;
using System.IO;
using LibLR1;

namespace LR1TrackEditor.Scene
{
    public sealed class TrackSaveResult
    {
        public string SourcePath { get; init; } = string.Empty;
        public string DestinationPath { get; init; } = string.Empty;
        public string SourceSha256Before { get; init; } = string.Empty;
        public string SourceSha256After { get; init; } = string.Empty;
        public bool SourceUnchanged { get; init; }
        public bool ReloadValidated { get; init; }
        public string BackupPath { get; init; } = string.Empty;
    }

    internal static class TrackSaveService
    {
        public static TrackSaveResult SaveCandidate(TrackSceneDocument document, string sourceAssetPath, string candidatePath)
        {
            if (document == null) throw new ArgumentNullException(nameof(document));
            string source = Path.GetFullPath(sourceAssetPath ?? throw new ArgumentNullException(nameof(sourceAssetPath)));
            string candidate = Path.GetFullPath(candidatePath ?? throw new ArgumentNullException(nameof(candidatePath)));
            if (string.Equals(source, candidate, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Candidate saves must not target the source file.");

            string parent = Path.GetDirectoryName(candidate);
            if (string.IsNullOrWhiteSpace(parent) || !Directory.Exists(parent))
                throw new DirectoryNotFoundException("Candidate output directory does not exist: " + parent);

            object asset = document.GetNativeAsset(source);
            string before = TrackSceneDocument.HashFile(source);
            SaveTyped(asset, candidate);
            ReloadTyped(asset, candidate);
            string after = TrackSceneDocument.HashFile(source);
            if (!string.Equals(before, after, StringComparison.Ordinal))
                throw new IOException("The source file changed during candidate validation: " + source);

            return new TrackSaveResult
            {
                SourcePath = source,
                DestinationPath = candidate,
                SourceSha256Before = before,
                SourceSha256After = after,
                SourceUnchanged = true,
                ReloadValidated = true
            };
        }

        public static TrackSaveResult SaveAtomic(TrackSceneDocument document, string sourceAssetPath, bool createOneTimeBackup)
        {
            string source = Path.GetFullPath(sourceAssetPath ?? throw new ArgumentNullException(nameof(sourceAssetPath)));
            if (!document.IsEditable(source))
                throw new InvalidOperationException("This format is exposed as a read-only scene view: " + Path.GetExtension(source));

            string candidate = source + ".lr1trackeditor-" + Guid.NewGuid().ToString("N") + ".tmp";
            TrackSaveResult validated = SaveCandidate(document, source, candidate);
            string backup = source + ".bak";
            try
            {
                if (createOneTimeBackup && !File.Exists(backup))
                    File.Copy(source, backup, false);
                File.Move(candidate, source, true);
            }
            finally
            {
                if (File.Exists(candidate)) File.Delete(candidate);
            }

            document.Edits.MarkSaved();
            return new TrackSaveResult
            {
                SourcePath = source,
                DestinationPath = source,
                SourceSha256Before = validated.SourceSha256Before,
                SourceSha256After = TrackSceneDocument.HashFile(source),
                SourceUnchanged = false,
                ReloadValidated = true,
                BackupPath = createOneTimeBackup ? backup : string.Empty
            };
        }

        private static void SaveTyped(object asset, string path)
        {
            switch (asset)
            {
                case RAB value: value.Save(path); break;
                case SKB value: value.Save(path); break;
                case PWB value: value.Save(path); break;
                case SPB value: value.Save(path); break;
                case CPB value: value.Save(path); break;
                case RRB value: value.Save(path); break;
                case WDB value: value.Save(path); break;
                case GDB value: value.Save(path); break;
                case BVB value: value.Save(path); break;
                case HZB value: value.Save(path); break;
                case EMB value: value.Save(path); break;
                case MDB value: value.Save(path); break;
                case MAB value: value.Save(path); break;
                case ADB value: value.Save(path); break;
                default: throw new NotSupportedException("No typed LibLR1 save path is registered for " + asset.GetType().FullName + ".");
            }
        }

        private static void ReloadTyped(object asset, string path)
        {
            switch (asset)
            {
                case RAB _: _ = new RAB(path); break;
                case SKB _: _ = new SKB(path); break;
                case PWB _: _ = new PWB(path); break;
                case SPB _: _ = new SPB(path); break;
                case CPB _: _ = new CPB(path); break;
                case RRB _: _ = new RRB(path); break;
                case WDB _: _ = new WDB(path); break;
                case GDB _: _ = new GDB(path); break;
                case BVB _: _ = new BVB(path); break;
                case HZB _: _ = new HZB(path); break;
                case EMB _: _ = new EMB(path); break;
                case MDB _: _ = new MDB(path); break;
                case MAB _: _ = new MAB(path); break;
                case ADB _: _ = new ADB(path); break;
                default: throw new NotSupportedException("No typed LibLR1 reload path is registered for " + asset.GetType().FullName + ".");
            }
        }
    }
}
