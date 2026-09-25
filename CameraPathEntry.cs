using System.ComponentModel;
using System.Collections.Generic;
using System.Linq;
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

        public CameraPathEntry(string name, IEnumerable<System.Numerics.Vector3> positions)
        {
            Name = name;
            System.Numerics.Vector3[] nodes = positions?.ToArray() ?? System.Array.Empty<System.Numerics.Vector3>();
            Detail = "Fly-in camera · read-only · " + nodes.Length + " preview samples";
            Vertices = nodes.Select(node => new VertexPTC(
                new Vector3(node.X, node.Y, node.Z), PathColor)).ToArray();
        }
    }
}
