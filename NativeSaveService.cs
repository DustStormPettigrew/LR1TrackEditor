using System;
using System.IO;

namespace LR1TrackEditor
{
    /// <summary>
    /// Validates a LibLR1 write by reloading a same-directory candidate before
    /// replacing the destination. Existing files receive a one-time .bak copy.
    /// </summary>
    internal static class NativeSaveService
    {
        public static void SaveAtomic<T>(T asset, string destination, Action<T, string> save, Func<string, T> reload)
            where T : class
        {
            if (asset == null) throw new ArgumentNullException(nameof(asset));
            if (string.IsNullOrWhiteSpace(destination)) throw new ArgumentException("A destination is required.", nameof(destination));
            if (save == null) throw new ArgumentNullException(nameof(save));
            if (reload == null) throw new ArgumentNullException(nameof(reload));

            string target = Path.GetFullPath(destination);
            string directory = Path.GetDirectoryName(target);
            if (string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory))
                throw new DirectoryNotFoundException("Save directory does not exist: " + directory);

            string candidate = target + ".lr1trackeditor-" + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                save(asset, candidate);
                _ = reload(candidate) ?? throw new InvalidDataException("LibLR1 candidate reload returned no document.");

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
