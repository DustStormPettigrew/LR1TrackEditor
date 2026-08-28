using System.Linq;
using LR1Tools.Contracts;
using Microsoft.Xna.Framework;

namespace LR1TrackEditor
{
    public sealed class CameraPathEntry
    {
        public string Name { get; }
        public string Detail { get; }
        public bool Visible { get; set; } = true;
        public VertexPTC[] Vertices { get; }

        public CameraPathEntry(TrackPath path)
        {
            Name = path.Name;
            Detail = "Fly-in camera · read-only · " + path.Nodes.Count + " preview samples";
            Vertices = path.Nodes.Select(node => new VertexPTC(
                new Vector3(node.Position.X, node.Position.Y, node.Position.Z), Color.Cyan)).ToArray();
        }
    }
}
