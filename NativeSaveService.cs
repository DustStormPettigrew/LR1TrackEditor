using System;
using System.IO;
using LibLR1.Inspection;

namespace LR1TrackEditor
{
    /// <summary>
    /// Validates a LibLR1 write by reloading a same-directory candidate before
    /// replacing the destination. Existing files receive a one-time .bak copy.
    /// </summary>
    internal static class NativeSaveService
    {
        public static void SaveAtomic(string format, object asset, string destination)
        {
            if (string.IsNullOrWhiteSpace(format)) throw new ArgumentException("A registered LibLR1 format is required.", nameof(format));
            if (asset == null) throw new ArgumentNullException(nameof(asset));
            if (string.IsNullOrWhiteSpace(destination)) throw new ArgumentException("A destination is required.", nameof(destination));

            string target = Path.GetFullPath(destination);
            string directory = Path.GetDirectoryName(target);
            if (string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory))
                throw new DirectoryNotFoundException("Save directory does not exist: " + directory);

            string candidate = target + ".lr1trackeditor-" + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                FormatInspection.WriteRegistered(format, asset, candidate);
                FormatInspectionResult<object> validation = FormatInspection.ReadRegistered(format, candidate);
                if (!validation.ParseSucceeded)
                    throw new InvalidDataException("The LibLR1 candidate failed registered reload validation.", validation.ParseException);
                if (!validation.CanWrite)
                    throw new InvalidDataException("The LibLR1 candidate reloaded with a write-safety issue: " + (validation.Issue?.Message ?? candidate));

                if (File.Exists(target))
                {
                    string backup = target + ".bak";
                    if (!File.Exists(backup)) File.Copy(target, backup, false);
                }

                File.Move(candidate, target, true);
            }
            finally
            {
                if (File.Exists(candidate)) File.Delete(candidate);
            }
        }
    }
}
