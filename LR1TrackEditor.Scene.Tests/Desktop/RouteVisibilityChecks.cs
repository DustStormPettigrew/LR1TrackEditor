using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.IO;
using System.Xml.Linq;
using Avalonia.Controls;
using Avalonia.Interactivity;
using LR1TrackEditor.Scene;

namespace LR1TrackEditor.Scene.Tests.Desktop
{
    internal static class RouteVisibilityChecks
    {
        private static int s_assertions;

        public static void Run()
        {
            // Display events save immediately. Keep the harness's own configuration
            // isolated from subsequent test runs; never touch the editor's settings.
            string file = Path.Combine(AppContext.BaseDirectory, "LR1TrackEditor.settings.xml");
            byte[] previous = File.Exists(file) ? File.ReadAllBytes(file) : null;
            try { RunChecks(); }
            finally
            {
                if (previous == null) File.Delete(file);
                else File.WriteAllBytes(file, previous);
            }
        }

        private static void RunChecks()
        {
            s_assertions = 0;
            // Exercise desktop visibility without creating a graphics device or window.
            var game = (GameView)RuntimeHelpers.GetUninitializedObject(typeof(GameView));
            var route = (RRBFile)RuntimeHelpers.GetUninitializedObject(typeof(RRBFile));
            route.filepath = @"C:\tracks\R1_F_0.RRB";
            route.display = true;
            game.rrbs = new List<RRBFile> { route };
            game.editingRRBindex = -1;
            game.selectedRRBPointIndex = -1;
            var path = new RaceInspectionPath
            {
                Id = "npc", SourcePath = route.filepath.ToLowerInvariant(), Kind = RaceInspectionPathKind.RrbRoute
            };
            var ghost = new RaceInspectionPath { Id = "ghost", Kind = RaceInspectionPathKind.GhbTimeTrialGhost };
            game.raceInspection = new RaceInspectionResult { Paths = new[] { path, ghost } };
            var routeIssue = new RaceInspectionIssue { PathId = path.Id };
            var ghostIssue = new RaceInspectionIssue { PathId = ghost.Id };
            var startIssue = new RaceInspectionIssue { StartIndex = 0 };
            var checkpointIssue = new RaceInspectionIssue { CheckpointIndex = 0 };

            for (int mask = 0; mask < 16; mask++)
            {
                game.doDrawRRB = (mask & 1) != 0;
                game.doDrawSPB = (mask & 2) != 0;
                game.doDrawCPB = (mask & 4) != 0;
                game.doDrawGHB = (mask & 8) != 0;
                Check(Visible(game, "IsRaceInspectionPathVisible", path) == game.doDrawRRB, "NPC overlay follows route visibility");
                Check(Visible(game, "IsRaceInspectionIssueVisible", routeIssue) == game.doDrawRRB, "NPC issue follows route visibility");
                Check(Visible(game, "IsRaceInspectionIssueVisible", startIssue) == game.doDrawSPB, "start issue follows start visibility");
                Check(Visible(game, "IsRaceInspectionIssueVisible", checkpointIssue) == game.doDrawCPB, "checkpoint issue follows checkpoint visibility");
                Check(Visible(game, "IsRaceInspectionPathVisible", ghost) == game.doDrawGHB, "ghost overlay follows ghost visibility");
                Check(Visible(game, "IsRaceInspectionIssueVisible", ghostIssue) == game.doDrawGHB, "ghost issue follows ghost visibility");
                game.selectedViewerObject = ViewerSelectionType.StartPosition;
                Check(Visible(game, "IsSelectedViewerVisible") == game.doDrawSPB, "start selection marker follows start visibility");
                game.selectedViewerObject = ViewerSelectionType.Checkpoint;
                Check(Visible(game, "IsSelectedViewerVisible") == game.doDrawCPB, "checkpoint selection marker follows checkpoint visibility");
                game.editingRRBindex = 0;
                game.selectedRRBPointIndex = 0;
                Check(Visible(game, "IsSelectedViewerVisible") == game.doDrawRRB, "route selection marker follows route visibility");
                game.editingRRBindex = -1;
                game.selectedRRBPointIndex = -1;
            }

            game.doDrawRRB = true;
            route.display = false;
            Check(!Visible(game, "IsRaceInspectionPathVisible", path), "individually hidden NPC route stays hidden in inspection");
            Check(!Visible(game, "IsRaceInspectionIssueVisible", routeIssue), "individually hidden route has no issue marker");
            game.editingRRBindex = 0;
            game.selectedRRBPointIndex = RRBFile.SecondaryPosePointIndex;
            Check(!Visible(game, "IsSelectedViewerVisible"), "individually hidden route has no secondary pose selection marker");
            route.display = true;
            Check(Visible(game, "IsSelectedViewerVisible"), "showing the route restores its selection marker");
            game.rrbs.Clear();
            Check(!Visible(game, "IsRaceInspectionPathVisible", path), "unloaded route does not remain visible through inspection");
            Check(!Visible(game, "IsRaceInspectionPathVisible", new object[] { null }), "empty inspection selection is hidden");
            TestDisplayGroup(game, route);
            Console.WriteLine("ok - " + s_assertions + " route display, checkpoint volume, ghost and selection visibility assertions");
        }

        private static void TestDisplayGroup(GameView game, RRBFile route)
        {
            // Supply just the named controls used by the display handlers, without starting a window.
            var window = (EditorWindow)RuntimeHelpers.GetUninitializedObject(typeof(EditorWindow));
            SetField(window, "m_game", game);
            foreach (string name in new[] { "MenuSkybox", "MenuTextures", "MenuTextureTransparency", "MenuVertexColors", "MenuPowerups",
                "MenuAIPaths", "MenuStaticObjects", "MenuAnimatedObjects", "MenuCollision", "MenuStartPositions",
                "MenuCheckpoints", "MenuHazards", "MenuEmitters" })
                SetField(window, name, new MenuItem());
            foreach (string name in new[] { "SkyboxCollisionCheckbox", "GeneralTexturesCheckBox", "GeneralTextureTransparencyCheckBox", "GeneralVertexColorsCheckBox",
                "GeneralSkyboxesCheckBox", "GeneralAIPathsCheckBox", "GeneralRacerRouteObjectsCheckBox", "GeneralEmittersCheckBox",
                "CollisionVolumesCheckBox", "CheckpointVolumesCheckBox", "TriggerVolumesCheckBox", "GeneralBoundingVolumesCheckBox",
                "GeneralTriggerVolumesCheckBox", "TriggerEnvironmentCheckBox", "TriggerMainCheckBox",
                "GeneralPowerupBricksCheckBox", "GeneralShowConsoleCheckBox" })
                SetField(window, name, new CheckBox { IsThreeState = true });
            SetField(window, "GeneralFoVTextBox", new TextBox());
            SetField(window, "GeneralRenderDistanceTextBox", new TextBox());

            CheckBox group = GetField<CheckBox>(window, "GeneralAIPathsCheckBox");
            CheckBox volumes = GetField<CheckBox>(window, "CheckpointVolumesCheckBox");
            CheckBox objects = GetField<CheckBox>(window, "GeneralRacerRouteObjectsCheckBox");
            group.IsCheckedChanged += (sender, e) => Invoke(window, "GeneralDisplayGroup_Changed", sender, e);
            objects.IsCheckedChanged += (sender, e) => Invoke(window, "GeneralDisplayGroup_Changed", sender, e);
            volumes.IsCheckedChanged += (sender, e) => Invoke(window, "VolumeDisplay_Changed", sender, e);

            for (int mask = 0; mask < 32; mask++)
            {
                game.doDrawRRB = (mask & 1) != 0;
                game.doDrawSPB = (mask & 2) != 0;
                game.doDrawCPB = (mask & 4) != 0;
                game.doDrawGHB = (mask & 8) != 0;
                game.doDrawCheckpointCollision = (mask & 16) != 0;
                Invoke(window, "UpdateViewMenuChecks");
                bool? expected = mask == 0 ? false : mask == 31 ? true : null;
                Check(group.IsChecked == expected, "route group aggregates all five visibility flags: " + mask);
                Check(volumes.IsChecked == game.doDrawCheckpointCollision, "checkpoint volume control stays synchronized");
            }

            route.display = false;
            foreach (bool visible in new[] { false, true })
            {
                for (int mask = 0; mask < 4; mask++)
                {
                    game.doDrawRRB = game.doDrawSPB = game.doDrawCPB = game.doDrawGHB =
                        game.doDrawCheckpointCollision = !visible;
                    game.doDrawCollision = (mask & 1) != 0;
                    game.doDrawTriggerCollision = (mask & 2) != 0;
                    game.doDrawHZB = !visible;
                    Invoke(window, "UpdateViewMenuChecks");
                    SetField(window, "m_hiddenBoundingVolumeSelection", (true, true, true));
                    group.IsChecked = visible;
                    Check(game.doDrawRRB == visible && game.doDrawSPB == visible && game.doDrawCPB == visible &&
                        game.doDrawGHB == visible && game.doDrawCheckpointCollision == visible,
                        "route group changes all five layers together");
                    Check(game.doDrawCollision == ((mask & 1) != 0) && game.doDrawTriggerCollision == ((mask & 2) != 0) &&
                        game.doDrawHZB == !visible, "route group preserves collision, trigger and hazard visibility");
                    Check(group.IsChecked == visible && volumes.IsChecked == visible &&
                        GetField<MenuItem>(window, "MenuCheckpoints").IsChecked == visible,
                        "route group synchronizes its checkbox, checkpoint menu and volume control");
                    Check(!route.display, "route group preserves individually hidden NPC routes");
                    Check(GetField<object>(window, "m_hiddenBoundingVolumeSelection") == null,
                        "explicit route visibility clears stale bounding volume restoration");
                }
            }

            volumes.IsChecked = false;
            Check(group.IsChecked == null && !game.doDrawCheckpointCollision && game.doDrawCPB,
                "hiding checkpoint volumes makes the route group mixed while keeping checkpoint nodes visible");
            volumes.IsChecked = true;
            Check(group.IsChecked == true, "showing checkpoint volumes restores the full route group");
            Invoke(window, "MenuViewToggle_Click", GetField<MenuItem>(window, "MenuCheckpoints"), new RoutedEventArgs());
            Check(group.IsChecked == null && !game.doDrawCPB && game.doDrawCheckpointCollision,
                "checkpoint menu updates the route group independently of checkpoint volumes");
            objects.IsChecked = false;
            Check(group.IsChecked == null && !game.doDrawSPB && !game.doDrawCPB && game.doDrawGHB,
                "route objects group updates shared layers without hiding ghost paths");

            CheckBox transparency = GetField<CheckBox>(window, "GeneralTextureTransparencyCheckBox");
            transparency.IsCheckedChanged += (sender, e) => Invoke(window, "GeneralDisplayGroup_Changed", sender, e);
            game.doTextureTransparency = true;
            game.doVertexColors = false;
            Invoke(window, "UpdateViewMenuChecks");
            Check(transparency.IsChecked == true && GetField<MenuItem>(window, "MenuTextureTransparency").IsChecked == true,
                "transparency display is synchronized independently of vertex tinting");
            transparency.IsChecked = false;
            Check(!game.doTextureTransparency && !game.doVertexColors
                && GetField<MenuItem>(window, "MenuTextureTransparency").IsChecked == false,
                "general transparency toggle updates rendering and menu without enabling vertex tinting");
            Invoke(window, "MenuViewToggle_Click", GetField<MenuItem>(window, "MenuTextureTransparency"), new RoutedEventArgs());
            Check(game.doTextureTransparency && transparency.IsChecked == true && !game.doVertexColors,
                "view menu restores transparency and synchronizes the general checkbox");

            string settingsFile = Path.Combine(AppContext.BaseDirectory, "LR1TrackEditor.settings.xml");
            XElement saved = XDocument.Load(settingsFile).Root;
            Check((bool)saved.Element("doDrawCPB") == game.doDrawCPB && (bool)saved.Element("doDrawGHB") == game.doDrawGHB,
                "overlapping route controls save their individual mixed layer states immediately");
            game.cameraPaths = new[] { new CameraPathEntry("camera", Array.Empty<System.Numerics.Vector3>()) };
            Invoke(window, "TrackCameraPathVisibility", game.cameraPaths[0]);
            game.cameraPaths[0].Visible = false;
            saved = XDocument.Load(settingsFile).Root;
            Check(!(bool)saved.Element("doDrawCameraPath"), "camera binding changes save immediately");
            Invoke(window, "TrackCameraPathVisibility", new object[] { null });
            game.cameraPaths[0].Visible = true;
            saved = XDocument.Load(settingsFile).Root;
            Check(!(bool)saved.Element("doDrawCameraPath"), "unloaded camera bindings no longer overwrite preferences");
        }

        private static void SetField(EditorWindow window, string name, object value) =>
            typeof(EditorWindow).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(window, value);

        private static T GetField<T>(EditorWindow window, string name) =>
            (T)typeof(EditorWindow).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(window);

        private static void Invoke(EditorWindow window, string method, params object[] args) =>
            typeof(EditorWindow).GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(window, args);

        private static bool Visible(GameView game, string method, params object[] args) =>
            (bool)typeof(GameView).GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(game, args);

        private static void Check(bool condition, string message)
        {
            s_assertions++;
            if (!condition) throw new Exception(message);
        }
    }
}
