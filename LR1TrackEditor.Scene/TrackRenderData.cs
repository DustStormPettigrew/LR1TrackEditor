using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using LR1Tools.Scene.Contracts;

namespace LR1TrackEditor.Scene
{
    public enum TrackRenderObjectKind
    {
        SceneObject,
        StartPosition,
        Checkpoint,
        Powerup,
        Hazard,
        Emitter,
        Path
    }

    public sealed class TrackRenderVertex
    {
        public Vector3 Position { get; init; }
        public Vector3 Normal { get; init; }
        public Vector2 TexCoord { get; init; }
        public Vector4 Color { get; init; }
    }

    public sealed class TrackRenderMesh
    {
        public string Id { get; init; } = string.Empty;
        public string Name { get; init; } = string.Empty;
        public string MaterialName { get; init; } = string.Empty;
        public bool IsCollision { get; init; }
        public IReadOnlyList<TrackRenderVertex> Vertices { get; init; } = Array.Empty<TrackRenderVertex>();
        public IReadOnlyList<int> Indices { get; init; } = Array.Empty<int>();
    }

    public sealed class TrackRenderObject
    {
        public string Id { get; init; } = string.Empty;
        public string Name { get; init; } = string.Empty;
        public string MeshName { get; init; } = string.Empty;
        public TrackRenderObjectKind Kind { get; init; }
        public Vector3 Position { get; init; }
        public Quaternion Rotation { get; init; }
        public Vector3 Scale { get; init; }
        public string SourcePath { get; init; } = string.Empty;
    }

    public sealed class TrackRenderData
    {
        public IReadOnlyList<TrackRenderMesh> Meshes { get; init; } = Array.Empty<TrackRenderMesh>();
        public IReadOnlyList<TrackRenderObject> Objects { get; init; } = Array.Empty<TrackRenderObject>();

        public static TrackRenderData FromScene(TrackScene scene)
        {
            if (scene == null) throw new ArgumentNullException(nameof(scene));
            List<TrackRenderObject> objects = new List<TrackRenderObject>();
            AddObjects(objects, scene.Objects, TrackRenderObjectKind.SceneObject);
            AddObjects(objects, scene.StartPositions, TrackRenderObjectKind.StartPosition);
            AddObjects(objects, scene.Checkpoints, TrackRenderObjectKind.Checkpoint);
            AddObjects(objects, scene.Powerups, TrackRenderObjectKind.Powerup);
            AddObjects(objects, scene.Hazards, TrackRenderObjectKind.Hazard);
            AddObjects(objects, scene.Emitters, TrackRenderObjectKind.Emitter);

            return new TrackRenderData
            {
                Meshes = scene.Meshes.Select(mesh => new TrackRenderMesh
                {
                    Id = mesh.Id,
                    Name = mesh.Name,
                    MaterialName = mesh.MaterialName,
                    IsCollision = mesh.IsCollisionMesh,
                    Vertices = mesh.Vertices.Select(vertex => new TrackRenderVertex
                    {
                        Position = vertex.Position,
                        Normal = vertex.Normal,
                        TexCoord = vertex.PrimaryTexCoord,
                        Color = new Vector4(vertex.Color.R, vertex.Color.G, vertex.Color.B, vertex.Color.A)
                    }).ToArray(),
                    Indices = mesh.Indices.ToArray()
                }).ToArray(),
                Objects = objects.ToArray()
            };
        }

        private static void AddObjects(List<TrackRenderObject> destination, IEnumerable<TrackObject> source, TrackRenderObjectKind kind)
        {
            foreach (TrackObject item in source ?? Enumerable.Empty<TrackObject>())
            {
                destination.Add(new TrackRenderObject
                {
                    Id = item.Id,
                    Name = item.Name,
                    MeshName = item.MeshName,
                    Kind = kind,
                    Position = item.Transform.Position,
                    Rotation = item.Transform.Rotation,
                    Scale = item.Transform.Scale,
                    SourcePath = item.SourcePath
                });
            }
        }
    }
}
