using System.ComponentModel;
using System.Linq;
using LR1Tools.Contracts;
using Microsoft.Xna.Framework;

namespace LR1TrackEditor
{
    public sealed class CameraPathEntry : INotifyPropertyChanged
    {
        public static readonly Color PathColor = Color.LimeGreen;
        private bool m_visible = true;

        public event PropertyChangedEventHandler PropertyChanged;
        public string Name { get; }
        public string Detail { get; }
        public bool Visible
        {
            get => m_visible;
            set
            {
                if (m_visible == value) return;
                m_visible = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Visible)));
            }
        }
        public VertexPTC[] Vertices { get; }

        public CameraPathEntry(TrackPath path)
        {
            Name = path.Name;
            Detail = "Fly-in camera · read-only · " + path.Nodes.Count + " preview samples";
            Vertices = path.Nodes.Select(node => new VertexPTC(
                new Vector3(node.Position.X, node.Position.Y, node.Position.Z), PathColor)).ToArray();
        }
    }
}
