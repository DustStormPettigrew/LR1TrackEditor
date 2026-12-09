using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using LibLR1;
using LibLR1.Utils;
using LR1Tools.Scene.Adapters;
using Microsoft.Xna.Framework;

namespace LR1TrackEditor.Scene.Tests.Desktop
{
    internal static class SelectionBoundsChecks
    {
        public static void Run(string directory)
        {
            TestVertexGapsAndPartRanges(false);
            TestVertexGapsAndPartRanges(true);
            int models = 0;
            foreach (string path in Directory.EnumerateFiles(directory, "*.GDB", SearchOption.AllDirectories))
            {
                byte[] before = SHA256.HashData(File.ReadAllBytes(path));
                var source = new GDB(path);
                Model model;
                try { model = Loader.CreateModel(source); }
                catch (Exception ex) { throw new Exception("Model projection failed for " + path, ex); }
                int vertexCount = model.normals ? model.verticesN.Length : model.verticesC.Length;
                int invalid = model.indices.Count(index => index >= vertexCount);
                if (invalid > 0)
                {
                    Console.Error.WriteLine(Path.GetFileName(path) + ": source vertices=" + (source.VertexColors.Length + source.VertexNormals.Length)
                        + "; projected vertices=" + vertexCount + "; largest index=" + model.indices.Max());
                    foreach (Loader.Block block in Loader.getBlocks(source.Meta))
                        Console.Error.WriteLine("  vertex range " + block.vertexstart + "+" + block.vertexlength + "; cache offset "
                            + block.vertexoffset + "; triangle range " + block.indexstart + "+" + block.indexlength);
                }
                Check(invalid == 0, Path.GetFileName(path) + ": " + invalid + " indices exceed " + vertexCount + " vertices");
                foreach (ModelPart part in model.parts)
                    Check(part.indexstart >= 0 && (long)(part.indexstart + part.numindices) * 3 <= model.indices.Length,
                        Path.GetFileName(path) + ": part exceeds the index buffer");
                Check(model.parts.Sum(part => part.numindices) * 3 == model.indices.Length, "parts cover every triangle");

                Vector3[] positions = model.normals ? model.verticesN.Select(vertex => vertex.Position).ToArray()
                    : model.verticesC.Select(vertex => vertex.Position).ToArray();
                var reference = GDBAdapter.ToMeshes(source).Single();
                Check(reference.Indices.Count == model.indices.Length, Path.GetFileName(path) + ": triangle count matches shared projection");
                for (int index = 0; index < model.indices.Length; index++)
                {
                    var expected = reference.Vertices[reference.Indices[index]].Position;
                    Check(Vector3.Distance(positions[model.indices[index]], new Vector3(expected.X, expected.Y, expected.Z)) < 0.0001f,
                        Path.GetFileName(path) + ": geometry matches the shared GDB projection");
                }

                var bones = model.parts.Where(part => part.boneid != ushort.MaxValue)
                    .Select(part => part.boneid).Distinct().ToDictionary(bone => bone,
                        bone => Matrix.CreateScale(model.scale) * Matrix.CreateTranslation(bone + 1, 2, 3));
                BoundingBox bounds = model.GetWorldBoundingBox(Matrix.CreateTranslation(4, 5, 6), bones);
                Check(float.IsFinite(bounds.Min.X) && float.IsFinite(bounds.Max.X), Path.GetFileName(path) + ": selection bounds are finite");
                Check(before.SequenceEqual(SHA256.HashData(File.ReadAllBytes(path))), "source data remains unchanged");
                models++;
            }
            Check(models > 0, "track contains GDB models");
            Console.WriteLine("ok - " + models + " retail models have valid geometry and posed selection bounds");
        }

        private static void TestVertexGapsAndPartRanges(bool normals)
        {
            var source = new GDB
            {
                Scale = 2,
                Materials = new[] { "first", "second" },
                Polygons = new[] { new GDB_Polygon(2, 3, 4), new GDB_Polygon(), new GDB_Polygon(0, 1, 2) },
                Meta = new GDB_Meta[]
                {
                    new GDB_Meta_Material { MaterialId = 0 }, new GDB_Meta_Bone { BoneId = 1 },
                    new GDB_Meta_Vertices { Offset = 0, Length = 3 }, new GDB_Meta_Indices { Offset = 2, Length = 1 },
                    new GDB_Meta_Material { MaterialId = 1 }, new GDB_Meta_Bone { BoneId = 2 },
                    new GDB_Meta_Vertices { Offset = 7, Length = 3, VertexIndexOffset = 2 },
                    new GDB_Meta_Indices { Offset = 0, Length = 1 }
                }
            };
            if (normals)
                source.VertexNormals = Enumerable.Range(0, 10).Select(index => new GDB_Vertex_Normal { Position = new LRVector3(index, index % 2, 0) }).ToArray();
            else
                source.VertexColors = Enumerable.Range(0, 10).Select(index => new GDB_Vertex_Color { Position = new LRVector3(index, index % 2, 0) }).ToArray();
            Model model = Loader.CreateModel(source);
            Check(model.numvertices == 10 && model.indices.SequenceEqual(new ushort[] { 0, 1, 2, 7, 8, 9 }), "vertex-address gaps preserve the intended geometry");
            Check(model.parts.Count == 2 && model.parts[0].indexstart == 0 && model.parts[1].indexstart == 1,
                "material/bone parts address consecutive emitted triangles regardless of source offsets");
            var bones = new Dictionary<ushort, Matrix>
            {
                [1] = Matrix.CreateScale(2) * Matrix.CreateTranslation(100, 0, 0),
                [2] = Matrix.CreateScale(2) * Matrix.CreateTranslation(-100, 0, 0)
            };
            BoundingBox bounds = model.GetWorldBoundingBox(Matrix.Identity, bones);
            Check(bounds.Min.X == -86 && bounds.Max.X == 104, "posed bounds include the correct geometry from both parts");
            model.parts[1].visible = false;
            bounds = model.GetWorldBoundingBox(Matrix.Identity, bones);
            Check(bounds.Min.X == 100 && bounds.Max.X == 104, "hidden parts are excluded from selection bounds");
        }

        private static void Check(bool condition, string description)
        {
            if (!condition) throw new Exception(description);
        }
    }
}
