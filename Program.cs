namespace LR1TrackEditor
{
    using Avalonia;
    using System;
    using System.Runtime.InteropServices;
    using System.Threading;

    internal static class Program
    {
        private static int s_ownedThreadFailure;

        [STAThread]
        private static int Main(string[] args)
        {
            using SessionLog log = SessionLog.Start();
            int exitCode = 1;
            try
            {
                Console.WriteLine("Track Editor version: " + typeof(Program).Assembly.GetName().Version);
                exitCode = Run(args, log);
                return exitCode;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("Fatal exception on the main/render thread:" + Environment.NewLine + ex);
                return 1;
            }
            finally
            {
                Console.WriteLine("Track Editor exiting with code " + exitCode);
            }
        }

        private static int Run(string[] args, SessionLog log)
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
                if (AllocConsole())
                {
                    log.AttachConsole();
                    Console.Title = "Track Editor console";
                }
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
                    Console.Error.WriteLine("Fatal exception on the Avalonia UI thread:" + Environment.NewLine + ex);
                    Interlocked.Exchange(ref s_ownedThreadFailure, 1);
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

            return Volatile.Read(ref s_ownedThreadFailure);
        }

        private static AppBuilder BuildAvaloniaApp()
            => AppBuilder.Configure<App>()
                .UsePlatformDetect()
                .LogToTrace();

        [DllImport("kernel32.dll")]
        private static extern bool AllocConsole();
    }
}
