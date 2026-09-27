using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using LibLR1;
using LR1Tools.Scene.Assembly;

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
            string sourceDirectory = Path.GetDirectoryName(Path.GetFullPath(sourcePath));
            TestWritePolicy();
            TestEditedFormatMatrix(sourceDirectory, root);
            TestConflict(sourcePath, root);
            TestBatchPreflight(sourcePath, root);
            Check(!Directory.EnumerateFiles(root, "*.tmp", SearchOption.AllDirectories).Any(),
                "candidate and fixed-point files are cleaned after success and failure");
        }

        private static void TestWritePolicy()
        {
            string[] expected = { "RAB", "WDB", "SKB", "PWB", "SPB", "CPB", "RRB", "HZB", "TRB" };
            Check(expected.All(TrackNativeWritePolicy.IsEditableFormat), "shared policy enables every verified Track Editor format");
            Check(!TrackNativeWritePolicy.IsEditableFormat("GHB") && !TrackNativeWritePolicy.IsEditableFormat("ADB"),
                "shared policy keeps ghost and non-track dependencies read-only");
        }

        private static void TestEditedFormatMatrix(string sourceDirectory, string root)
        {
            string rabTitle = "Save compatibility";
            TestEditedFormat("RAB", Path.Combine(sourceDirectory, "RACEC0R0.RAB"), root,
                (RAB value) => value.TrackTitle = rabTitle,
                (RAB value) => value.TrackTitle == rabTitle);

            string wdbKind = null;
            string wdbKey = null;
            float wdbX = 0;
            TestEditedFormat("WDB", Path.Combine(sourceDirectory, "RRTRK.WDB"), root,
                (WDB value) =>
                {
                    if (value.StaticModels.Count > 0)
                    {
                        KeyValuePair<string, WDB_StaticModel> item = value.StaticModels.First();
                        wdbKind = "static"; wdbKey = item.Key; item.Value.Position.X += 1f; wdbX = item.Value.Position.X;
                    }
                    else if (value.AnimatedModels.Count > 0)
                    {
                        KeyValuePair<string, WDB_AnimatedModel> item = value.AnimatedModels.First();
                        wdbKind = "animated"; wdbKey = item.Key; item.Value.Position.X += 1f; wdbX = item.Value.Position.X;
                    }
                    else throw new InvalidDataException("Representative WDB has no editable object transform.");
                },
                (WDB value) => wdbKind == "static"
                    ? value.StaticModels[wdbKey].Position.X == wdbX
                    : value.AnimatedModels[wdbKey].Position.X == wdbX);

            float skyHeight = 0;
            TestEditedFormat("SKB", Path.Combine(sourceDirectory, "BACKGRND.SKB"), root,
                (SKB value) => { value.HeightOffset = (value.HeightOffset ?? 0f) + 1f; skyHeight = value.HeightOffset.Value; },
                (SKB value) => value.HeightOffset == skyHeight);

            float powerupX = 0;
            TestEditedFormat("PWB", Path.Combine(sourceDirectory, "POWERUP.PWB"), root,
                (PWB value) => { value.ColorBricks[0].Position.X += 1f; powerupX = value.ColorBricks[0].Position.X; },
                (PWB value) => value.ColorBricks[0].Position.X == powerupX);

            int startIndex = 0;
            float startX = 0;
            TestEditedFormat("SPB", Path.Combine(sourceDirectory, "STARTPOS.SPB"), root,
                (SPB value) =>
                {
                    KeyValuePair<int, SPB_StartPosition> item = value.StartPositions.First();
                    startIndex = item.Key; item.Value.Position.X += 1f; startX = item.Value.Position.X;
                },
                (SPB value) => value.StartPositions[startIndex].Position.X == startX);

            float checkpointX = 0;
            TestEditedFormat("CPB", Path.Combine(sourceDirectory, "RACE.CPB"), root,
                (CPB value) => { value.Checkpoints[0].Location.X += 1f; checkpointX = value.Checkpoints[0].Location.X; },
                (CPB value) => value.Checkpoints[0].Location.X == checkpointX);

            float routeX = 0;
            TestEditedFormat("RRB", Path.Combine(sourceDirectory, "R1_F_0.RRB"), root,
                (RRB value) => { value.StartPosition.X += 1f; routeX = value.StartPosition.X; },
                (RRB value) => value.StartPosition.X == routeX);

            int hazardIndex = -1;
            string hazardField = null;
            float hazardFloat = 0;
            int hazardInt = 0;
            TestEditedFormat("HZB", Path.Combine(sourceDirectory, "HAZARDS.HZB"), root,
                (HZB value) => MutateHazard(value, out hazardIndex, out hazardField, out hazardFloat, out hazardInt),
                (HZB value) => HazardMatches(value, hazardIndex, hazardField, hazardFloat, hazardInt));

            float triggerRadius = 0;
            TestEditedFormat("TRB", Path.Combine(sourceDirectory, "ENVIRON.TRB"), root,
                (TRB value) => { value.Triggers[0].Radius += 1f; triggerRadius = value.Triggers[0].Radius; },
                (TRB value) => value.Triggers[0].Radius == triggerRadius);

            TestLinkedGameplayBatch(sourceDirectory, root);
        }

        private static void TestEditedFormat<T>(string format, string sourcePath, string root, Action<T> mutate, Func<T, bool> verify)
            where T : class
        {
            if (!File.Exists(sourcePath)) throw new FileNotFoundException("Required save fixture not found.", sourcePath);
            string target = Path.Combine(root, format + Path.GetExtension(sourcePath));
            File.Copy(sourcePath, target);
            byte[] original = File.ReadAllBytes(target);
            T asset = (T)Activator.CreateInstance(typeof(T), new object[] { target });
            mutate(asset);

            NativeSaveResult result = NativeSaveService.SaveBatch(new[] { Request(format, asset, target, true, "Writable") }).Single();
            Check(result.Saved, format + " edited candidate is committed");
            Check(File.Exists(target + ".bak") && File.ReadAllBytes(target + ".bak").SequenceEqual(original),
                format + " save retains an exact backup");
            T reopened = (T)Activator.CreateInstance(typeof(T), new object[] { target });
            Check(verify(reopened), format + " edited value survives save and reopen");
        }

        private static void TestLinkedGameplayBatch(string sourceDirectory, string root)
        {
            string hzbPath = Path.Combine(root, "linked.HZB");
            string trbPath = Path.Combine(root, "linked.TRB");
            File.Copy(Path.Combine(sourceDirectory, "HAZARDS.HZB"), hzbPath);
            File.Copy(Path.Combine(sourceDirectory, "MAINTRIG.TRB"), trbPath);
            var hzb = new HZB(hzbPath);
            var trb = new TRB(trbPath);
            MutateHazard(hzb, out int hazardIndex, out string hazardField, out float hazardFloat, out int hazardInt);
            trb.Triggers[0].Radius += 1f;
            float triggerRadius = trb.Triggers[0].Radius;

            IReadOnlyList<NativeSaveResult> results = NativeSaveService.SaveBatch(new[]
            {
                Request("HZB", hzb, hzbPath, true, "Writable"),
                Request("TRB", trb, trbPath, true, "Writable")
            });
            Check(results.All(result => result.Saved), "linked HZB and TRB candidates validate before either commit");
            Check(HazardMatches(new HZB(hzbPath), hazardIndex, hazardField, hazardFloat, hazardInt)
                && new TRB(trbPath).Triggers[0].Radius == triggerRadius,
                "linked HZB and TRB edits survive batch save and reopen");
        }

        private static void TestConflict(string sourcePath, string root)
        {
            string conflictPath = Path.Combine(root, "conflict.RRB");
            File.Copy(sourcePath, conflictPath);
            var conflict = Request("RRB", new RRB(conflictPath), conflictPath, true, "Writable");
            byte[] external = File.ReadAllBytes(conflictPath).Concat(new byte[] { 0x5a }).ToArray();
            File.WriteAllBytes(conflictPath, external);
            NativeSaveResult result = NativeSaveService.SaveBatch(new[] { conflict }).Single();
            Check(!result.Saved && File.ReadAllBytes(conflictPath).SequenceEqual(external),
                "source-change detection leaves the externally changed destination untouched");
            Check(!File.Exists(conflictPath + ".bak"), "failed source preflight creates no backup");
        }

        private static void TestBatchPreflight(string sourcePath, string root)
        {
            string validPath = Path.Combine(root, "all-or-none.RRB");
            File.Copy(sourcePath, validPath);
            byte[] original = File.ReadAllBytes(validPath);
            TrackSavePlanItem valid = Request("RRB", new RRB(validPath), validPath, true, "Writable");
            TrackSavePlanItem invalid = Request("RRB", new RRB(sourcePath), Path.Combine(root, "invalid.RRB"), false,
                "Deliberately blocked test entry");
            IReadOnlyList<NativeSaveResult> results = NativeSaveService.SaveBatch(new[] { valid, invalid });
            Check(results.All(result => !result.Saved) && File.ReadAllBytes(validPath).SequenceEqual(original),
                "one failed candidate prevents every selected destination replacement");
        }

        private static void MutateHazard(HZB value, out int index, out string field, out float floatValue, out int intValue)
        {
            floatValue = 0;
            intValue = 0;
            for (index = 0; index < value.Entries.Count; index++)
            {
                HZB_Entry entry = value.Entries[index];
                if (entry.SpinningData != null)
                {
                    field = "spinning"; entry.SpinningData.Duration += 1; intValue = entry.SpinningData.Duration; return;
                }
                if (entry.PathData != null)
                {
                    field = "path"; entry.PathData.Radius += 1f; floatValue = entry.PathData.Radius; return;
                }
                if (entry.AnimatedModel != null)
                {
                    field = "animated"; entry.AnimatedDuration += 1; intValue = entry.AnimatedDuration; return;
                }
                if (entry.FlyingModel != null)
                {
                    field = "flying"; entry.FlyingParam1 += 1f; floatValue = entry.FlyingParam1; return;
                }
                if (entry.RotatingModel != null)
                {
                    field = "rotating"; entry.RotatingParam1 += 1f; floatValue = entry.RotatingParam1; return;
                }
                if (entry.SurfaceModel != null)
                {
                    field = "surface"; entry.SurfaceParam1 += 1f; floatValue = entry.SurfaceParam1; return;
                }
            }
            throw new InvalidDataException("Representative HZB has no editable gameplay record.");
        }

        private static bool HazardMatches(HZB value, int index, string field, float floatValue, int intValue)
        {
            HZB_Entry entry = value.Entries[index];
            return field switch
            {
                "spinning" => entry.SpinningData?.Duration == intValue,
                "path" => entry.PathData?.Radius == floatValue,
                "animated" => entry.AnimatedDuration == intValue,
                "flying" => entry.FlyingParam1 == floatValue,
                "rotating" => entry.RotatingParam1 == floatValue,
                "surface" => entry.SurfaceParam1 == floatValue,
                _ => false
            };
        }

        private static TrackSavePlanItem Request(string format, object asset, string path, bool canWrite, string capability) =>
            new TrackSavePlanItem
            {
                Format = format,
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
