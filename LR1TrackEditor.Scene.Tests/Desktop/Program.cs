using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using LibLR1;
using LR1Tools.Scene.Contracts;
using LR1Tools.Scene.Assembly;
using Microsoft.Xna.Framework;

namespace LR1TrackEditor.Scene.Tests.Desktop
{
    internal static class Program
    {
        private static int Main(string[] args)
        {
            try
            {
                if (args.Length > 0 && args[0] == "--display-settings-only")
                {
                    DisplaySettingsChecks.Run();
                    RouteVisibilityChecks.Run();
                    return 0;
                }
                if (args.Length > 0 && args[0] == "--material-projection-only")
                {
                    MaterialProjectionChecks.Run(args.Length > 1 ? args[1] : @"D:\Games\LEGO Racers\GAMEDATA");
                    return 0;
                }
                if (args.Length > 0 && args[0] == "--transparency-rendering-only")
                {
                    TransparencyRenderingChecks.Run(args.Length > 1 ? args[1] : null);
                    return 0;
                }
                if (args.Length > 0 && args[0] == "--selection-bounds-only")
                {
                    SelectionBoundsChecks.Run(args.Length > 1 ? args[1] : @"D:\Games\LEGO Racers\GAMEDATA\RACEC1R0");
                    Console.WriteLine("PASS selection bounds checks (no GUI startup; no source writes)");
                    return 0;
                }
                if (args.Length > 0 && args[0] == "--route-visibility-only")
                {
                    RouteVisibilityChecks.Run();
                    Console.WriteLine("PASS route visibility checks (no GUI startup; no source writes)");
                    return 0;
                }
                if (args.Length > 0 && args[0] == "--gameplay-only")
                {
                    TestGameplaySoundRelationships();
                    Console.WriteLine("PASS desktop gameplay relationship checks (no GUI startup; no source writes)");
                    return 0;
                }
                if (args.Length > 1 && args[0] == "--gameplay-track")
                {
                    TestGameplayTrack(args[1]);
                    Console.WriteLine("PASS retail gameplay relationship check (no GUI startup; no source writes)");
                    return 0;
                }
                if (args.Length > 0 && args[0] == "--hammer-only")
                {
                    AnimationChecks.RunHammer(args.Length > 1 ? args[1] : @"D:\Games\LEGO Racers\GAMEDATA\RACEC0R0");
                    Console.WriteLine("PASS RaceC0R0 hammer transform regression");
                    return 0;
                }
                TestCameraPathVisibility();
                DisplaySettingsChecks.Run();
                ScreenshotShortcutChecks.Run();
                LoadingThreadChecks.Run();
                MaterialProjectionChecks.Run(@"D:\Games\LEGO Racers\GAMEDATA");
                RouteVisibilityChecks.Run();
                TestGameplaySoundRelationships();
                SelectionBoundsChecks.Run(@"D:\Games\LEGO Racers\GAMEDATA\RACEC1R0");
                AnimationChecks.Run(
                    args.Length > 1 ? args[1] : @"D:\Games\LEGO Racers\GAMEDATA\RACEC2R2",
                    args.Length > 2 ? args[2] : @"D:\Games\LEGO Racers\GAMEDATA\RACEC0R0");
                foreach (var pair in new[] { (PWB.COLOR_BLUE, "Blue"), (PWB.COLOR_YELLOW, "Yellow"),
                    (PWB.COLOR_RED, "Red"), (PWB.COLOR_GREEN, "Green") })
                {
                    var native = new PWB_ColorBrick { Color = pair.Item1 };
                    Check(native.ColorString() == pair.Item2, "PWB label matches native color " + pair.Item2);
                    Check(new Brick { Color = native.ColorString() }.ColorByte() == pair.Item1, "PWB label round-trips without changing color");
                }
                string path = args.Length > 0 ? args[0] : @"D:\Games\LEGO Racers\GAMEDATA\RACEC0R0\R1_F_0.RRB";
                Check(new PWB_ColorBrick { Color = 0xff }.ColorString() == "Unknown", "unknown brick colors remain inspectable");
                RRB route = new RRB(path);
                var file = new RRBFile(route, path);
                Check(file.DisplayPointCount == route.PathPoints.Length + 1, "desktop route includes all node endpoints plus origin");
                Vector3 delta = new Vector3(1, -1, 0.5f);
                foreach (int index in new[] { 0, 1, route.LoopPointIndex + 1, route.PathPoints.Length - 1, route.PathPoints.Length })
                {
                    Vector3[] before = file.points.Select(point => point.Position).ToArray();
                    Vector3 loopBefore = file.LoopPosition;
                    file.MoveDisplayPoint(index, delta);
                    for (int point = 0; point < before.Length; point++)
                    {
                        Vector3 expected = before[point] + (point == index ? delta : Vector3.Zero);
                        if (Vector3.Distance(file.points[point].Position, expected) > 0.002f)
                            throw new Exception("Moving display point " + index + " unexpectedly moved point " + point);
                    }
                    Vector3 expectedLoop = loopBefore + (index == route.LoopPointIndex + 1 ? delta : Vector3.Zero);
                    Check(Vector3.Distance(file.LoopPosition, expectedLoop) < 0.002f, "edit " + index + " preserves loop anchor consistency");
                    file.MoveDisplayPoint(index, -delta);
                }
                int loopIndex = route.LoopPointIndex + 1;
                Vector3 loopOffset = file.LoopPosition - file.points[loopIndex].Position;
                file.MoveDisplayPoint(loopIndex, new Vector3(0.013f, -0.017f, 0.03f));
                Check(Vector3.Distance(file.LoopPosition - file.points[loopIndex].Position, loopOffset) < 0.0001f,
                    "fractional edits keep loop pose aligned with fixed-point node movement");
                RRBFile.PositionState routeSnapshot = file.CapturePositionState();
                file.MoveEditablePoint(0, new Vector3(1f, 0f, 0f));
                Check(!routeSnapshot.SameAs(file.CapturePositionState()), "route snapshot detects an applied drag");
                file.RestorePositionState(routeSnapshot);
                Check(routeSnapshot.SameAs(file.CapturePositionState()), "route snapshot restores exact native position fields");

                string skyboxPath = Path.Combine(Path.GetDirectoryName(path), "BACKGRND.SKB");
                var skybox = new SkyboxView(skyboxPath);
                string stateName = skybox.StateNames.First();
                SKB_Gradient originalGradient = skybox.GetState(stateName);
                var replacementGradient = new SKB_Gradient
                {
                    TopColor = originalGradient.TopColor,
                    MiddleColor = originalGradient.MiddleColor,
                    BottomColor = originalGradient.BottomColor,
                    DurationMs = originalGradient.DurationMs.HasValue ? originalGradient.DurationMs.Value + 1 : 1
                };
                skybox.SetState(stateName, replacementGradient);
                SKB_State canonicalState = skybox.Source.StateEntries.First(state => state.Name == stateName);
                Check(ReferenceEquals(canonicalState.Keyframes[0], replacementGradient),
                    "skybox editing updates the canonical SKB state entry");
                skybox.SetState(stateName, originalGradient);
                Console.WriteLine("PASS desktop animation, camera, color and route regressions (no GUI startup; no source writes)");
                return 0;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine(ex);
                return 1;
            }
        }

        private static void TestCameraPathVisibility()
        {
            var path = new TrackPath { Name = "camera" };
            path.Nodes.Add(new TrackPathNode { Position = System.Numerics.Vector3.Zero });
            path.Nodes.Add(new TrackPathNode { Position = System.Numerics.Vector3.One });
            var entry = new CameraPathEntry(path.Name, path.Nodes.Select(node => node.Position));
            Check(entry.Vertices.All(vertex => vertex.Color == Color.LimeGreen), "camera path vertices are green");
            var general = new CheckBox { DataContext = entry };
            var cameraTab = new CheckBox { DataContext = entry };
            using var generalBinding = general.Bind(ToggleButton.IsCheckedProperty,
                new Binding(nameof(CameraPathEntry.Visible)) { Mode = BindingMode.TwoWay, FallbackValue = false, TargetNullValue = false });
            using var cameraBinding = cameraTab.Bind(ToggleButton.IsCheckedProperty,
                new Binding(nameof(CameraPathEntry.Visible)) { Mode = BindingMode.TwoWay });
            Check(general.IsChecked == true && cameraTab.IsChecked == true, "both camera visibility controls initialize checked");
            general.SetCurrentValue(ToggleButton.IsCheckedProperty, false);
            Check(!entry.Visible && cameraTab.IsChecked == false, "General checkbox hides camera path and updates Camera Path checkbox");
            cameraTab.SetCurrentValue(ToggleButton.IsCheckedProperty, true);
            Check(entry.Visible && general.IsChecked == true, "Camera Path checkbox shows path and updates General checkbox");
            general.DataContext = null;
            Check(general.IsChecked == false, "General camera checkbox clears when the imported path is unloaded");
            var replacement = new CameraPathEntry(path.Name, path.Nodes.Select(node => node.Position));
            general.DataContext = replacement;
            cameraTab.DataContext = replacement;
            general.SetCurrentValue(ToggleButton.IsCheckedProperty, false);
            Check(!replacement.Visible && cameraTab.IsChecked == false && entry.Visible,
                "reloading binds both checkboxes to the new camera without changing the old path");
        }

        private static void TestGameplaySoundRelationships()
        {
            var scene = new TrackScene();
            var hazard = new TrackObject { Id = "Hazard[0]", Name = "Hazard[0]" };
            hazard.Metadata["HazardNativeRole"] = "UfoBeam";
            hazard.Metadata["FlyingCheckpoint"] = "1";
            hazard.Metadata["FlyingModel"] = "ufofly1";
            hazard.Metadata["FlyingParam1"] = "800";
            hazard.Metadata["FlyingParam2"] = "85";
            hazard.Metadata["FlyingParam3"] = "200";
            scene.Hazards.Add(hazard);
            scene.Objects.Add(new TrackObject { Id = "ufofly1", Name = "ufofly1" });
            var evb = new EVB
            {
                Sounds = new List<EVB_SoundResource>
                {
                    new EVB_SoundResource { EventId = 1, SoundId = 0, EntityName = "ufofly1" }
                }
            };
            var common = new SBK();
            common.Sounds.Add("gravufo.pcm");
            GameplaySoundRelationships.Populate(scene, evb, common, null, "events.EVB");
            TrackShortcutInteraction interaction = scene.ShortcutInteractions.Single();
            Check(scene.SoundEmitters.Single().AudioFile == "gravufo.pcm"
                && interaction.SoundEmitterIds.Single() == "EVB.Sound[0]"
                && interaction.AudioFiles.Single() == "gravufo.pcm",
                "desktop gameplay composition resolves entity-bound EVB audio through the referenced SBK");
        }

        private static void TestGameplayTrack(string rabPath)
        {
            TrackSceneDocument document = TrackSceneDocument.Open(Path.GetFullPath(rabPath));
            string trackDirectory = Path.GetDirectoryName(document.SourcePath);
            string commonDirectory = Path.Combine(Directory.GetParent(trackDirectory).FullName, "COMMON");
            string evbPath = ResolveReference(trackDirectory, commonDirectory, document.Header.Track.EventScriptFile, ".EVB");
            string commonPath = ResolveReference(trackDirectory, commonDirectory, document.Header.Track.CommonSoundsFile, ".SBK");
            string ambientPath = ResolveReference(trackDirectory, commonDirectory, document.Header.Track.SoundListFile, ".SBK");
            GameplaySoundRelationships.Populate(
                document.Scene,
                new EVB(evbPath),
                commonPath == null ? null : new SBK(commonPath),
                ambientPath == null ? null : new SBK(ambientPath),
                evbPath);
            Check(document.Scene.ShortcutInteractions.Count > 0, "retail track exposes gameplay interactions");
            TrackShortcutInteraction ufo = document.Scene.ShortcutInteractions.FirstOrDefault(item => item.Kind == "UfoMagnetBeam");
            if (ufo != null)
                Check(ufo.AudioFiles.Any(file => string.Equals(file, "gravufo.pcm", StringComparison.OrdinalIgnoreCase))
                    && ufo.SoundEmitterIds.Count > 0,
                    "retail UFO interaction resolves its entity-bound gravufo.pcm EVB sound");
            TrackShortcutInteraction shield = document.Scene.ShortcutInteractions.FirstOrDefault(item => item.Kind == "ShieldSecretPassage");
            if (shield != null)
                Check(shield.CollisionObjectIds.Count > 0 && shield.InactivePresentationObjectIds.Count > 0
                    && shield.ActivePresentationObjectIds.Count > 0
                    && shield.AudioFiles.Any(file => string.Equals(file, "sdoor2.pcm", StringComparison.OrdinalIgnoreCase)),
                    "retail shield passage resolves collision, presentation, and EVB audio relationships");
            TrackShortcutInteraction curse = document.Scene.ShortcutInteractions.FirstOrDefault(item => item.Kind == "CurseDrop");
            if (curse != null)
                Check(curse.EffectPositions.Count == 3 && curse.AudioFiles.Count >= 2,
                    "retail curse hazard exposes its executable-owned positions and global audio");
            TrackShortcutInteraction lightning = document.Scene.ShortcutInteractions.FirstOrDefault(item => item.Kind == "LightningTower");
            if (lightning != null)
                Check(lightning.AudioFiles.Count >= 4 && lightning.EffectLevel == 2,
                    "retail lightning hazard exposes its red level-two effect and global audio");
        }

        private static string ResolveReference(string trackDirectory, string commonDirectory, string reference, string extension)
        {
            if (string.IsNullOrWhiteSpace(reference)) return null;
            foreach (string directory in new[] { trackDirectory, commonDirectory })
            {
                string direct = Path.GetFullPath(Path.Combine(directory, reference));
                if (File.Exists(direct)) return direct;
                string candidate = Path.Combine(directory, Path.GetFileNameWithoutExtension(reference) + extension);
                if (File.Exists(candidate)) return candidate;
            }
            return null;
        }

        private static void Check(bool condition, string description)
        {
            if (!condition) throw new Exception(description);
            Console.WriteLine("ok - " + description);
        }
    }
}
