using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;

namespace LR1TrackEditor
{
    // Desktop diagnostics only; native format and scene libraries keep using Console/Trace.
    internal sealed class SessionLog : IDisposable
    {
        private readonly object m_gate = new object();
        private readonly TextWriter m_originalOut = Console.Out;
        private readonly TextWriter m_originalError = Console.Error;
        private readonly TraceListener m_traceListener;
        private TextWriter m_consoleOut;
        private TextWriter m_consoleError;
        private StreamWriter m_file;
        private bool m_lineStart = true;
        private string m_lastSource;
        private int m_lastThread;

        public string FilePath { get; private set; }

        public static SessionLog Start(params string[] directories)
        {
            if (directories.Length == 0)
            {
                directories = new[]
                {
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LR1TrackEditor", "Logs"),
                    Path.Combine(Path.GetTempPath(), "LR1TrackEditor", "Logs")
                };
            }
            return new SessionLog(directories);
        }

        private SessionLog(string[] directories)
        {
            m_consoleOut = m_originalOut;
            m_consoleError = m_originalError;
            var failures = new List<string>();
            foreach (string directory in directories)
            {
                try
                {
                    Directory.CreateDirectory(directory);
                    string name = "track-editor-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fffffff", CultureInfo.InvariantCulture)
                        + "-" + Environment.ProcessId + ".log";
                    string path = Path.Combine(directory, name);
                    m_file = new StreamWriter(new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read), new UTF8Encoding(false));
                    FilePath = path;
                    PruneLogs(directory);
                    break;
                }
                catch (Exception ex) when (IsFileError(ex))
                {
                    failures.Add("Cannot create session log in " + directory + ": " + ex.Message);
                }
            }

            Console.SetOut(new LogWriter(this, "OUT"));
            Console.SetError(new LogWriter(this, "ERROR"));
            m_traceListener = new TextWriterTraceListener(new LogWriter(this, "TRACE"), "Track Editor session log");
            Trace.Listeners.Add(m_traceListener);
            AppDomain.CurrentDomain.UnhandledException += OnUnhandledException;
            TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;
            AppDomain.CurrentDomain.ProcessExit += OnProcessExit;

            Console.WriteLine("Session log: " + (FilePath ?? "unavailable"));
            foreach (string failure in failures)
                Console.Error.WriteLine(failure);
            Console.WriteLine("Started " + DateTimeOffset.Now.ToString("O", CultureInfo.InvariantCulture)
                + "; PID " + Environment.ProcessId + "; " + RuntimeInformation.FrameworkDescription
                + "; " + RuntimeInformation.OSDescription + "; " + RuntimeInformation.ProcessArchitecture);
            Console.WriteLine("Application directory: " + AppContext.BaseDirectory);
            Console.WriteLine("Working directory: " + Environment.CurrentDirectory);
        }

        // WinExe standard streams must be reopened after AllocConsole, without replacing the log writers.
        public void AttachConsole()
        {
            lock (m_gate)
            {
                m_consoleOut = new StreamWriter(Console.OpenStandardOutput(), Console.OutputEncoding) { AutoFlush = true };
                m_consoleError = new StreamWriter(Console.OpenStandardError(), Console.OutputEncoding) { AutoFlush = true };
            }
            Console.WriteLine("Session log: " + (FilePath ?? "unavailable"));
        }

        private void Write(string source, string text)
        {
            if (string.IsNullOrEmpty(text))
                return;
            lock (m_gate)
            {
                TextWriter console = source == "OUT" ? m_consoleOut : source == "TRACE" ? null : m_consoleError;
                try { console?.Write(text); }
                catch (Exception ex) when (IsFileError(ex) || ex is ObjectDisposedException) { }

                if (m_file == null)
                    return;
                try
                {
                    int thread = Environment.CurrentManagedThreadId;
                    if (!m_lineStart && (source != m_lastSource || thread != m_lastThread))
                    {
                        m_file.WriteLine();
                        m_lineStart = true;
                    }
                    m_lastSource = source;
                    m_lastThread = thread;
                    int start = 0;
                    while (start < text.Length)
                    {
                        if (m_lineStart)
                        {
                            m_file.Write("[" + DateTimeOffset.Now.ToString("O", CultureInfo.InvariantCulture)
                                + "] [" + source + "] [T" + thread + "] ");
                        }
                        int newline = text.IndexOf('\n', start);
                        int end = newline < 0 ? text.Length : newline + 1;
                        m_file.Write(text.AsSpan(start, end - start));
                        m_lineStart = newline >= 0;
                        start = end;
                    }
                    // Persist partial writes as well, so the final message survives a crash.
                    m_file.Flush();
                }
                catch (Exception ex) when (IsFileError(ex) || ex is ObjectDisposedException)
                {
                    try { m_file.Dispose(); } catch (Exception closeError) when (IsFileError(closeError)) { }
                    m_file = null;
                    try { m_consoleError.WriteLine("Session log stopped: " + ex.Message); }
                    catch (Exception consoleError) when (IsFileError(consoleError) || consoleError is ObjectDisposedException) { }
                }
            }
        }

        private void OnUnhandledException(object sender, UnhandledExceptionEventArgs args)
        {
            Write("FATAL", "Unhandled exception; terminating=" + args.IsTerminating + Environment.NewLine
                + args.ExceptionObject + Environment.NewLine);
        }

        private void OnUnobservedTaskException(object sender, UnobservedTaskExceptionEventArgs args)
        {
            Write("ERROR", "Unobserved task exception:" + Environment.NewLine + args.Exception + Environment.NewLine);
        }

        private void OnProcessExit(object sender, EventArgs args)
        {
            Write("EXIT", "Process exiting; code " + Environment.ExitCode + Environment.NewLine);
        }

        private static bool IsFileError(Exception ex)
            => ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException
                || ex is NotSupportedException || ex is System.Security.SecurityException;

        private static void PruneLogs(string directory)
        {
            try
            {
                foreach (string path in Directory.EnumerateFiles(directory, "track-editor-*.log")
                    .OrderByDescending(path => path, StringComparer.Ordinal).Skip(10))
                {
                    try { File.Delete(path); }
                    catch (Exception ex) when (IsFileError(ex)) { }
                }
            }
            catch (Exception ex) when (IsFileError(ex)) { }
        }

        public void Dispose()
        {
            AppDomain.CurrentDomain.UnhandledException -= OnUnhandledException;
            TaskScheduler.UnobservedTaskException -= OnUnobservedTaskException;
            AppDomain.CurrentDomain.ProcessExit -= OnProcessExit;
            Trace.Listeners.Remove(m_traceListener);
            m_traceListener.Dispose();
            Console.SetOut(m_originalOut);
            Console.SetError(m_originalError);
            lock (m_gate)
            {
                try { m_file?.Dispose(); }
                catch (Exception ex) when (IsFileError(ex)) { }
                m_file = null;
            }
        }

        private sealed class LogWriter : TextWriter
        {
            private readonly SessionLog m_owner;
            private readonly string m_source;

            public LogWriter(SessionLog owner, string source)
            {
                m_owner = owner;
                m_source = source;
            }

            public override Encoding Encoding => Encoding.UTF8;
            public override void Write(char value) => m_owner.Write(m_source, value.ToString());
            public override void Write(string value) => m_owner.Write(m_source, value);
            public override void Write(char[] buffer, int index, int count) => m_owner.Write(m_source, new string(buffer, index, count));
            public override void WriteLine(string value) => m_owner.Write(m_source, value + NewLine);
        }
    }
}
