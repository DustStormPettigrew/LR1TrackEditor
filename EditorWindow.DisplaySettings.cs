using System;
using System.ComponentModel;
using System.IO;

namespace LR1TrackEditor
{
    public partial class EditorWindow
    {
        private CameraPathEntry m_cameraPathVisibilitySource;

        private void SaveDisplaySettings()
        {
            RunOnUiThread(() =>
            {
                if (m_game == null) return;
                m_game.CaptureDisplaySettings(Settings.Default);
                try { Settings.Default.Save(); }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
                {
                    Console.Error.WriteLine("Could not save display preferences: " + ex.Message);
                }
            });
        }

        private void TrackCameraPathVisibility(CameraPathEntry path)
        {
            if (ReferenceEquals(path, m_cameraPathVisibilitySource)) return;
            if (m_cameraPathVisibilitySource != null)
                m_cameraPathVisibilitySource.PropertyChanged -= CameraPathVisibilityChanged;
            m_cameraPathVisibilitySource = path;
            if (path != null) path.PropertyChanged += CameraPathVisibilityChanged;
        }

        private void CameraPathVisibilityChanged(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(CameraPathEntry.Visible)) SaveDisplaySettings();
        }
    }
}
