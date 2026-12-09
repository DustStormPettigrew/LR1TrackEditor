using Avalonia.Input;
using System;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace LR1TrackEditor.Scene.Tests.Desktop
{
    internal static class ScreenshotShortcutChecks
    {
        public static void Run()
        {
            var game = (GameView)RuntimeHelpers.GetUninitializedObject(typeof(GameView));
            var window = (EditorWindow)RuntimeHelpers.GetUninitializedObject(typeof(EditorWindow));
            typeof(EditorWindow).GetField("m_game", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(window, game);

            var save = new KeyEventArgs { Key = Key.F12 };
            Invoke(window, "EditorWindow_KeyDown", window, save);
            Check(save.Handled && TakeRequests(game) == 1, "F12 requests a file save");
            Invoke(window, "EditorWindow_KeyDown", window, new KeyEventArgs { Key = Key.F12 });
            window.UpdateScreenshotShortcut(true, false);
            Check(TakeRequests(game) == 0, "key repeat and native polling do not duplicate the same save");
            Invoke(window, "EditorWindow_KeyUp", window, new KeyEventArgs { Key = Key.F12 });

            var copy = new KeyEventArgs { Key = Key.F12, KeyModifiers = KeyModifiers.Control };
            Invoke(window, "EditorWindow_KeyDown", window, copy);
            Check(copy.Handled && TakeRequests(game) == 2, "Ctrl+F12 requests only a clipboard copy");
            window.UpdateScreenshotShortcut(true, true);
            Check(TakeRequests(game) == 0, "native polling does not duplicate the UI clipboard request");
            window.UpdateScreenshotShortcut(false, false);
            window.UpdateScreenshotShortcut(true, true);
            Check(TakeRequests(game) == 2, "native-viewer Ctrl+F12 requests a clipboard copy after release");
            window.UpdateScreenshotShortcut(false, false);
            window.UpdateScreenshotShortcut(true, false);
            Check(TakeRequests(game) == 1, "native-viewer F12 requests a file save");

            Invoke(window, "MenuSaveScreenshot_Click", window, null);
            Invoke(window, "MenuCopyScreenshot_Click", window, null);
            Check(TakeRequests(game) == 3, "independent menu save/copy requests are both retained for the completed frame");
            Console.WriteLine("ok - screenshot shortcuts distinguish save/copy and suppress repeated or duplicate captures");
        }

        private static int TakeRequests(GameView game)
        {
            FieldInfo field = typeof(GameView).GetField("m_screenshotPending", BindingFlags.Instance | BindingFlags.NonPublic);
            int requests = (int)field.GetValue(game);
            field.SetValue(game, 0);
            return requests;
        }

        private static void Invoke(EditorWindow window, string name, params object[] args)
            => typeof(EditorWindow).GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(window, args);

        private static void Check(bool condition, string message)
        {
            if (!condition) throw new Exception(message);
        }
    }
}
