using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using System;
using System.IO;
using System.Threading;

namespace LR1TrackEditor
{
    public partial class EditorWindow
    {
        private int m_screenshotShortcutDown;
        private Bitmap m_clipboardScreenshot;

        public void UpdateScreenshotShortcut(bool isDown, bool copyToClipboard)
        {
            // Both Avalonia and native-viewer polling can observe the same press.
            if (!isDown)
                Interlocked.Exchange(ref m_screenshotShortcutDown, 0);
            else if (Interlocked.CompareExchange(ref m_screenshotShortcutDown, 1, 0) == 0)
                m_game?.RequestScreenshot(copyToClipboard);
        }

        private void EditorWindow_KeyUp(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.F12)
                return;
            e.Handled = true;
            UpdateScreenshotShortcut(false, false);
        }

        public void SetLoadedCourse(string path)
        {
            Dispatcher.UIThread.Post(() => ApplyLoadedCourse(path));
        }

        private void ApplyLoadedCourse(string path)
        {
            string name = string.IsNullOrWhiteSpace(path) ? null : Path.GetFileName(path);
            Title = name == null ? "LR1 Track Editor" : name + " - LR1 Track Editor";
            LoadedCourseLabel.Text = name == null ? "Course: none" : "Course: " + name;
            ToolTip.SetTip(LoadedCourseLabel, path);
        }

        public void ReportScreenshot(string path, string error = null)
        {
            Dispatcher.UIThread.Post(() =>
            {
                ScreenshotStatusLabel.Text = error == null ? "Screenshot saved: " + Path.GetFileName(path) : "Screenshot failed";
                ToolTip.SetTip(ScreenshotStatusLabel, error ?? path);
            });
        }

        private void MenuSaveScreenshot_Click(object sender, RoutedEventArgs e)
        {
            m_game?.RequestScreenshot();
        }

        private void MenuCopyScreenshot_Click(object sender, RoutedEventArgs e)
        {
            m_game?.RequestScreenshot(copyToClipboard: true);
        }

        public void CopyScreenshotToClipboard(byte[] png)
        {
            Dispatcher.UIThread.Post(async () =>
            {
                try
                {
                    var clipboard = TopLevel.GetTopLevel(this)?.Clipboard
                        ?? throw new InvalidOperationException("The clipboard is not available.");
                    using var stream = new MemoryStream(png, writable: false);
                    var bitmap = new Bitmap(stream);
                    try
                    {
                        await clipboard.SetBitmapAsync(bitmap);
                    }
                    catch
                    {
                        bitmap.Dispose();
                        throw;
                    }
                    // Non-Windows clipboards may request the image lazily, so retain it
                    // until the next successful copy or window close.
                    m_clipboardScreenshot?.Dispose();
                    m_clipboardScreenshot = bitmap;
                    await clipboard.FlushAsync();
                    ScreenshotStatusLabel.Text = "3D view copied to clipboard";
                    ToolTip.SetTip(ScreenshotStatusLabel, "Paste the image with Ctrl+V.");
                    Console.WriteLine("3D view copied to clipboard.");
                }
                catch (Exception ex)
                {
                    Console.Error.WriteLine("Screenshot clipboard copy failed: " + ex);
                    ScreenshotStatusLabel.Text = "Screenshot copy failed";
                    ToolTip.SetTip(ScreenshotStatusLabel, ex.Message);
                }
            });
        }
    }
}
