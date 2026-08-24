namespace LR1TrackEditor
{
    using Avalonia;
    using System;
    using System.IO;
    using System.Runtime.InteropServices;
    using System.Threading;

    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args)
        {
            if (OperatingSystem.IsLinux())
                Environment.SetEnvironmentVariable("SDL_VIDEODRIVER", "x11");

            if (Settings.Default.NeedsUpdate)
            {
                Settings.Default.Upgrade();
                Settings.Default.NeedsUpdate = false;
                Settings.Default.Save();
            }

            if (Settings.Default.ShowConsole && OperatingSystem.IsWindows())
            {
                AllocConsole();
                Console.Title = "Console window";
            }

            // Start Avalonia UI on a background thread.
            Thread avaloniaThread = new Thread(() =>
            {
                try
                {
                    BuildAvaloniaApp().StartWithClassicDesktopLifetime(Array.Empty<string>());
                }
                catch (Exception ex)
                {
                    LogStartupException(ex);
                    throw;
                }
            });
            avaloniaThread.Name = "Avalonia UI";
            if (OperatingSystem.IsWindows())
                avaloniaThread.SetApartmentState(ApartmentState.STA);
            avaloniaThread.IsBackground = true;
            avaloniaThread.Start();

            // Wait for EditorWindow to be fully initialized before starting the game.
            EditorWindow window = EditorWindow.WaitForInstance();
            window.WaitUntilReady();
            if (OperatingSystem.IsWindows() || OperatingSystem.IsLinux())
                window.WaitUntilGameSurfaceReady();

            bool fullscreen = args.Length > 0 && args[0] == "-fullscreen";

            MouseHelper.Install();

            using GameView game = new GameView();
            try
            {
                window.SetGame(game);

                if (fullscreen)
                {
                    game.IsMouseVisible = false;
                    game.mouselock = true;
                    game.fullscreen = true;
                }

                game.Run();
            }
            finally
            {
                // Signal Avalonia to shut down when the game exits.
                window.RequestShutdown();
            }
        }

        private static AppBuilder BuildAvaloniaApp()
            => AppBuilder.Configure<App>()
                .UsePlatformDetect()
                .LogToTrace();

        private static void LogStartupException(Exception ex)
        {
            string text = ex.ToString();
            Console.Error.WriteLine(text);
            File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "track-editor-startup-error.log"), text);
        }

        [DllImport("kernel32.dll")]
        private static extern bool AllocConsole();
    }
}
