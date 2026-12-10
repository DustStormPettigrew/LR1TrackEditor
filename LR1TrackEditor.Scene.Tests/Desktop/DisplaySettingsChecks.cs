using System;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace LR1TrackEditor.Scene.Tests.Desktop
{
    internal static class DisplaySettingsChecks
    {
        private static readonly Type SettingsType = typeof(GameView).Assembly.GetType("LR1TrackEditor.Settings");
        private static readonly string[] Fields =
        {
            "doTextures", "doTextureTransparency", "doVertexColors", "doDrawSKB", "doDrawPWB", "doDrawRRB",
            "doDrawGHB", "doDrawSPB", "doDrawCPB", "doDrawHZB", "doDrawEMB", "doDrawCollision",
            "doDrawCheckpointCollision", "doDrawTriggerCollision", "doDrawEnvironmentTRB", "doDrawMainTRB"
        };

        internal static void Run()
        {
            string folder = Path.Combine(Path.GetTempPath(), "lr1-display-settings-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            try
            {
                string file = Path.Combine(folder, "settings.xml");
                for (int pattern = 0; pattern < 3; pattern++)
                {
                    object settings = Load(file);
                    GameView original = Game();
                    for (int i = 0; i < Fields.Length; i++)
                        typeof(GameView).GetField(Fields[i]).SetValue(original, pattern == 1 || (pattern == 2 && i % 2 == 0));
                    original.cameraPaths[0].Visible = pattern != 0;
                    Invoke(original, "CaptureDisplaySettings", settings);
                    SettingsType.GetMethod("Save", BindingFlags.Instance | BindingFlags.NonPublic, null, new[] { typeof(string) }, null)
                        .Invoke(settings, new object[] { file });

                    // A fresh settings instance and game represent the next process.
                    object reloaded = Load(file);
                    GameView restarted = Game();
                    restarted.cameraPaths[0].Visible = !original.cameraPaths[0].Visible;
                    Invoke(restarted, "ApplyDisplaySettings", reloaded);
                    foreach (string field in Fields)
                        Check(Equals(typeof(GameView).GetField(field).GetValue(original), typeof(GameView).GetField(field).GetValue(restarted)),
                            field + " changed across restart pattern " + pattern);
                    Check(restarted.cameraPaths[0].Visible == original.cameraPaths[0].Visible, "camera visibility changed across restart");
                }
                File.WriteAllText(file, "<settings><doTextures>False</doTextures><doSkybox>False</doSkybox><ShowConsole>False</ShowConsole></settings>");
                object legacy = Load(file);
                Check(!Get(legacy, "doTextures") && !Get(legacy, "doSkybox") && !Get(legacy, "ShowConsole"),
                    "existing preferences must survive migration from an older settings file");
                Check(Get(legacy, "doDrawRRB") && Get(legacy, "doDrawEMB"), "missing preferences retain compatible defaults");

                File.WriteAllText(file, "<settings><doDrawEMB>invalid</doDrawEMB><doDrawCPB>False</doDrawCPB><doDrawCameraPath>False</doDrawCameraPath></settings>");
                object partial = Load(file);
                Check(Get(partial, "doDrawEMB") && !Get(partial, "doDrawCPB"), "one invalid checkbox value must not discard other saved choices");
                GameView noCamera = Game();
                noCamera.cameraPaths = Array.Empty<CameraPathEntry>();
                Invoke(noCamera, "CaptureDisplaySettings", partial);
                Check(!Get(partial, "doDrawCameraPath"), "courses without a camera must preserve the saved camera preference");
                Console.WriteLine("PASS General display preferences: disk restart, mixed states, camera, migration and invalid values");
            }
            finally
            {
                File.Delete(Path.Combine(folder, "settings.xml"));
                File.Delete(Path.Combine(folder, "settings.xml.tmp"));
                Directory.Delete(folder);
            }
        }

        private static GameView Game()
        {
            var game = (GameView)RuntimeHelpers.GetUninitializedObject(typeof(GameView));
            game.cameraPaths = new[] { new CameraPathEntry("camera", Array.Empty<System.Numerics.Vector3>()) };
            return game;
        }

        private static object Load(string file) => SettingsType.GetMethod("Load", BindingFlags.Static | BindingFlags.NonPublic,
            null, new[] { typeof(string) }, null).Invoke(null, new object[] { file });
        private static bool Get(object settings, string name) => (bool)SettingsType.GetProperty(name).GetValue(settings);
        private static void Invoke(GameView game, string method, object settings) => typeof(GameView)
            .GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(game, new[] { settings });
        private static void Check(bool value, string message)
        {
            if (!value) throw new InvalidOperationException(message);
        }
    }
}
