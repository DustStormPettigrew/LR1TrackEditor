using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace LR1TrackEditor
{
    internal static class LoggingChecks
    {
        private static int s_checks;

        private static int Main(string[] args)
        {
            // Intentional child-process failures must never show a Windows crash dialog.
            if (OperatingSystem.IsWindows())
                SetErrorMode(0x0001 | 0x0002);
            try
            {
                if (args.Length == 2)
                {
                    using SessionLog log = SessionLog.Start(args[1]);
                    Console.Write("last output before termination");
                    if (args[0] == "--fatal")
                    {
                        var thread = new Thread(ThrowOnWorkerThread);
                        thread.Start();
                        thread.Join();
                    }
                    else
                    {
                        Environment.Exit(7);
                    }
                    return 1;
                }

                string scratch = Path.Combine(Path.GetTempPath(), "track-editor-log-checks-" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(scratch);
                try
                {
                    TestCapture(Path.Combine(scratch, "capture"));
                    TestRetention(Path.Combine(scratch, "retention"));
                    TestFallback(scratch);
                    TestChild(scratch, "--fatal");
                    TestChild(scratch, "--exit");
                    Console.WriteLine("PASS " + s_checks + " logging checks (no GUI startup)");
                    return 0;
                }
                finally
                {
                    Directory.Delete(scratch, true);
                }
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("FAIL: " + ex);
                return 1;
            }
        }

        private static void TestCapture(string directory)
        {
            TextWriter originalOut = Console.Out;
            TextWriter originalError = Console.Error;
            var output = new StringWriter();
            var errors = new StringWriter();
            Console.SetOut(output);
            Console.SetError(errors);
            string path;
            try
            {
                using (SessionLog log = SessionLog.Start(directory))
                {
                    path = log.FilePath;
                    Console.Write("partial output");
                    Check(ReadLog(path).Contains("partial output"), "partial output is readable before shutdown");
                    Console.WriteLine(" continued");
                    Console.Error.WriteLine("console error");
                    Trace.WriteLine("trace diagnostic");
                    Console.WriteLine("Unicode: LEGO \u00e9 \u2603");
                    Parallel.For(0, 100, i => Console.WriteLine("parallel-message-" + i.ToString("D3")));
                    CreateUnobservedTask();
                    GC.Collect();
                    GC.WaitForPendingFinalizers();

                    string text = ReadLog(path);
                    Check(text.Contains("partial output continued"), "split console writes retain their text");
                    Check(text.Contains("[ERROR]") && text.Contains("console error"), "standard error is captured");
                    Check(text.Contains("[TRACE]") && text.Contains("trace diagnostic"), "Trace diagnostics are captured");
                    Check(text.Contains("Unicode: LEGO \u00e9 \u2603"), "UTF-8 text is preserved");
                    Check(text.Contains("Unobserved task exception") && text.Contains("unobserved-task-marker"), "unobserved task failures are captured");
                    Check(Enumerable.Range(0, 100).All(i => text.Contains("parallel-message-" + i.ToString("D3"))), "concurrent output is complete");
                    Check(text.Split('\n').Where(line => line.Contains("parallel-message-")).All(line => line.StartsWith("[") && line.Contains("[T")), "concurrent messages have timestamp and thread prefixes");
                    Check(output.ToString().Contains("partial output continued") && errors.ToString().Contains("console error"), "console mirroring remains active");
                }
                Console.WriteLine("after disposal");
                Trace.WriteLine("after disposal");
                Check(!ReadLog(path).Contains("after disposal"), "disposal detaches Console and Trace capture");
                Check(output.ToString().Contains("after disposal"), "original console output is restored");
            }
            finally
            {
                Console.SetOut(originalOut);
                Console.SetError(originalError);
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void CreateUnobservedTask()
        {
            _ = Task.FromException(new InvalidOperationException("unobserved-task-marker"));
        }

        private static void TestRetention(string directory)
        {
            Directory.CreateDirectory(directory);
            for (int i = 0; i < 12; i++)
                File.WriteAllText(Path.Combine(directory, "track-editor-20000101-" + i.ToString("D2") + ".log"), "old log");
            string unrelated = Path.Combine(directory, "keep.txt");
            File.WriteAllText(unrelated, "keep");
            using SessionLog log = SessionLog.Start(directory);
            Check(Directory.GetFiles(directory, "track-editor-*.log").Length == 10, "ten sessions are retained");
            Check(File.Exists(log.FilePath) && File.Exists(unrelated), "retention preserves current log and unrelated files");
        }

        private static void TestFallback(string scratch)
        {
            string blocked = Path.Combine(scratch, "not-a-directory");
            File.WriteAllText(blocked, "block directory creation");
            string fallback = Path.Combine(scratch, "fallback");
            using (SessionLog log = SessionLog.Start(blocked, fallback))
            {
                Check(Path.GetDirectoryName(log.FilePath) == fallback, "an unavailable log directory uses the fallback");
                Check(ReadLog(log.FilePath).Contains("Cannot create session log"), "fallback log records the initial failure");
            }
            using (SessionLog log = SessionLog.Start(blocked))
            {
                Console.WriteLine("still running without a writable log");
                Check(log.FilePath == null, "logging failure does not prevent the application from running");
            }
        }

        private static void TestChild(string scratch, string mode)
        {
            string directory = Path.Combine(scratch, mode.Substring(2));
            var start = new ProcessStartInfo(Environment.ProcessPath)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            if (Path.GetFileNameWithoutExtension(Environment.ProcessPath).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
                start.ArgumentList.Add(Assembly.GetExecutingAssembly().Location);
            start.ArgumentList.Add(mode);
            start.ArgumentList.Add(directory);
            using Process child = Process.Start(start);
            Task<string> output = child.StandardOutput.ReadToEndAsync();
            Task<string> error = child.StandardError.ReadToEndAsync();
            if (!child.WaitForExit(15000))
            {
                child.Kill(true);
                child.WaitForExit();
                throw new Exception("Logging child timed out: " + mode);
            }
            Task.WaitAll(output, error);
            string text = ReadLog(Directory.GetFiles(directory, "*.log").Single());
            Check(text.Contains("last output before termination"), mode + " preserves the final partial output");
            if (mode == "--fatal")
            {
                Check(child.ExitCode != 0 && text.Contains("[FATAL]") && text.Contains("crash-marker"), "unhandled worker crash is recorded before termination");
                Check(text.Contains(nameof(ThrowOnWorkerThread)) && text.Contains("inner-crash-marker"), "crash log includes stack trace and inner exception");
            }
            else
            {
                Check(child.ExitCode == 7 && text.Contains("Process exiting; code 7"), "process-exit hook records the exit code");
            }
        }

        private static void ThrowOnWorkerThread()
            => throw new InvalidOperationException("crash-marker", new IOException("inner-crash-marker"));

        private static string ReadLog(string path)
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var reader = new StreamReader(stream);
            return reader.ReadToEnd();
        }

        private static void Check(bool condition, string description)
        {
            if (!condition)
                throw new Exception(description);
            s_checks++;
        }

        [DllImport("kernel32.dll")]
        private static extern uint SetErrorMode(uint mode);
    }
}
