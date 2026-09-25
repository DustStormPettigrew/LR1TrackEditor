namespace LR1TrackEditor
{
    using Microsoft.Xna.Framework;
    using LR1TrackEditor.Scene;
    using System.Collections.Generic;

    public class CollisionModelInstance
    {
        public LR1TrackEditor.Model Model { get; set; }
        public Matrix Transform { get; set; } = Matrix.Identity;
        public string SourcePath { get; set; } = string.Empty;
        public TrackCollisionRole Role { get; set; }
        public IReadOnlyDictionary<string, int> CheckpointBindings { get; set; } = new Dictionary<string, int>();
    }
}
