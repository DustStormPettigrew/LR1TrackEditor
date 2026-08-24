using System;
using System.IO;
using LibLR1.Inspection;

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

            TrackNativeAsset asset = document.GetNativeAsset(source);
            string before = TrackSceneDocument.HashFile(source);
            FormatInspection.WriteRegistered(asset.Inspection, candidate);
            FormatInspectionResult<object> validation = FormatInspection.ReadRegistered(asset.Format, candidate);
            if (!validation.ParseSucceeded)
                throw new InvalidDataException("The LibLR1 candidate failed registered reload validation: " + candidate, validation.ParseException);
            if (!validation.CanWrite)
                throw new InvalidDataException("The LibLR1 candidate reloaded with a write-safety issue: " + (validation.Issue?.Message ?? candidate));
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

    }
}
