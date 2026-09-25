using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using LibLR1;

namespace LR1TrackEditor.Save.Tests
{
    internal static class Program
    {
        private static int Main(string[] args)
        {
            string sourcePath = args.Length > 0 ? args[0] : @"D:\Games\LEGO Racers\GAMEDATA\RACEC0R0\R1_F_0.RRB";
            string root = Path.Combine(Path.GetTempPath(), "lr1-track-save-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            try
            {
                Run(sourcePath, root);
                Console.WriteLine("PASS reviewed native save checks (scratch writes only; no GUI startup)");
                return 0;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine(ex);
                return 1;
            }
            finally
            {
                Directory.Delete(root, true);
            }
        }

        private static void Run(string sourcePath, string root)
        {
            string successPath = Path.Combine(root, "success.RRB");
            File.Copy(sourcePath, successPath);
            byte[] original = File.ReadAllBytes(successPath);
            var changedRoute = new RRB(successPath);
            changedRoute.StartPosition.X += 1f;
            var success = Request(changedRoute, successPath, true, "Writable");
            NativeSaveResult successResult = NativeSaveService.SaveBatch(new[] { success }).Single();
            Check(successResult.Saved, "validated native candidate is committed");
            Check(File.Exists(successPath + ".bak") && File.ReadAllBytes(successPath + ".bak").SequenceEqual(original),
                "native save retains an exact backup of the prior destination");
            Check(new RRB(successPath).StartPosition.X == changedRoute.StartPosition.X,
                "saved native edit survives registered write and reload");

            string conflictPath = Path.Combine(root, "conflict.RRB");
            File.Copy(sourcePath, conflictPath);
            var conflict = Request(new RRB(conflictPath), conflictPath, true, "Writable");
            byte[] external = File.ReadAllBytes(conflictPath).Concat(new byte[] { 0x5a }).ToArray();
            File.WriteAllBytes(conflictPath, external);
            NativeSaveResult conflictResult = NativeSaveService.SaveBatch(new[] { conflict }).Single();
            Check(!conflictResult.Saved && File.ReadAllBytes(conflictPath).SequenceEqual(external),
                "source-change detection leaves the externally changed destination untouched");
            Check(!File.Exists(conflictPath + ".bak"), "failed source preflight creates no backup");

            string allOrNonePath = Path.Combine(root, "all-or-none.RRB");
            File.Copy(sourcePath, allOrNonePath);
            byte[] allOrNoneOriginal = File.ReadAllBytes(allOrNonePath);
            TrackSavePlanItem valid = Request(new RRB(allOrNonePath), allOrNonePath, true, "Writable");
            string invalidPath = Path.Combine(root, "invalid.RRB");
            TrackSavePlanItem invalid = Request(new RRB(sourcePath), invalidPath, false, "Deliberately blocked test entry");
            IReadOnlyList<NativeSaveResult> preflightResults = NativeSaveService.SaveBatch(new[] { valid, invalid });
            Check(preflightResults.All(result => !result.Saved) && File.ReadAllBytes(allOrNonePath).SequenceEqual(allOrNoneOriginal),
                "one failed candidate prevents every selected destination replacement");
            Check(Directory.GetFiles(root, "*.tmp").Length == 0, "candidate files are cleaned after success and failure");
        }

        private static TrackSavePlanItem Request(RRB asset, string path, bool canWrite, string capability) => new TrackSavePlanItem
        {
            Format = "RRB",
            Asset = asset,
            SourcePath = path,
            DestinationPath = path,
            ExpectedSource = NativeSourceSnapshot.Capture(path),
            CanWrite = canWrite,
            WriteCapability = capability
        };

        private static void Check(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
            Console.WriteLine("ok - " + message);
        }
    }
}
