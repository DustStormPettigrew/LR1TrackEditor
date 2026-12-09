using System;
using System.Threading.Tasks;

namespace LR1TrackEditor
{
    public partial class EditorWindow
    {
        private int m_loadRequestsPending;

        private async Task LoadSelectedFileAsync(string path, int filterIndex)
        {
            if (m_game == null)
                throw new InvalidOperationException("The 3D viewer is not ready yet.");
            m_loadRequestsPending++;
            MainTabControl.IsEnabled = false;
            try
            {
                await m_game.LoadFileAsync(path, filterIndex);
            }
            finally
            {
                m_loadRequestsPending--;
                MainTabControl.IsEnabled = m_loadRequestsPending == 0;
            }
        }
    }
}
