using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using LibLR1;
using LibLR1.IO;
using LibLR1.Utils;
using Microsoft.Xna.Framework;

namespace LR1TrackEditor.Scene.Tests.Desktop
{
    internal static class AnimationChecks
    {
        public static void Run(string directory, string hammerDirectory)
        {
            TestSyntheticPoses();
            TestCorpus(directory);
            TestRaceC0R0Hammer(hammerDirectory);
        }

        public static void RunHammer(string directory)
        {
            TestSyntheticPoses();
            TestRaceC0R0Hammer(directory);
        }

        private static void TestSyntheticPoses()
        {
            Matrix normalizedOrientation = Utils.CreateWorldMatrix(
                new LRVector3(10, 20, 30), new LRVector3(3, 0, 0), new LRVector3(0, 0, 4));
            Check(Math.Abs(normalizedOrientation.Right.Length() - 1) < 0.00001f &&
                Math.Abs(normalizedOrientation.Up.Length() - 1) < 0.00001f &&
                Math.Abs(normalizedOrientation.Backward.Length() - 1) < 0.00001f,
                "WDB direction/up magnitudes do not become object scale");

            using var reader = new LRBinaryReader(new MemoryStream());
            var skeleton = new SDB(reader);
            skeleton.Nodes.Add("root", new SDB_Bone(new LRVector3(7, 0, 0), new LRQuaternion(), false, ""));
            skeleton.Nodes.Add("child", new SDB_Bone(new LRVector3(0, 3, 0), new LRQuaternion(0, 0, -1, 1), true, "root"));
            skeleton.Nodes.Add("leaf", new SDB_Bone(new LRVector3(0, 0, 4), new LRQuaternion(), true, "child"));
            var adb = new ADB(reader)
            {
                TrackData = new ADB_Data
                {
                    Keys = new[] { 0, 4 },
                    Vertices = new[] { new LRVector3(1, 0, 0), new LRVector3(5, 0, 0) },
                    Frames = new[] { new LRQuaternion(), new LRQuaternion(0, 0, MathF.Sqrt(3) / 2, 0.5f) }
                },
                Tracks = new[]
                {
                    new ADB_Pointer { PositionKeyCount = 2 },
                    new ADB_Pointer { RotationKeyCount = 2 },
                    new ADB_Pointer()
                }
            };
            var entry = new AnimatedObjectEntry
            {
                Id = "synthetic", WorldMatrix = Matrix.CreateTranslation(10, 20, 30),
                SdbDefinition = new LoadedSdbDefinition { Source = skeleton }
            };
            var meta = new ADB_Meta { TrackIndex = 0, FrameCount = 5, LoopFrameCount = 6, FrameDuration = 1 };
            var playback = Playback(entry, adb, meta);
            var rest = AnimatedObjectPose.Evaluate(entry, null, 2);
            Matrix root = Matrix.CreateTranslation(7, 0, 0) * Matrix.CreateScale(2) * entry.WorldMatrix;
            Matrix child = ReferenceMatrix(skeleton.Nodes["child"].Rotation, new Vector3(0, 3, 0)) * root;
            Equal(rest[0], root, "rest root participates and model scale applies to node translations");
            Equal(rest[1], child, "rest quaternion uses GolTransform convention");
            Equal(rest[2], Matrix.CreateTranslation(0, 0, 4) * child, "three-level parent hierarchy");

            playback.ElapsedSeconds = 1;
            var pose = AnimatedObjectPose.Evaluate(entry, playback, 2);
            root = Matrix.CreateTranslation(2, 0, 0) * Matrix.CreateScale(2) * entry.WorldMatrix;
            var blended = new LRQuaternion(0, 0, MathF.Sqrt(3) / 8, 0.875f);
            child = ReferenceMatrix(blended, new Vector3(0, 3, 0)) * root;
            Equal(pose[0], root, "root position keys replace bind position");
            Equal(pose[1], child, "signed linear quaternion interpolation replaces bind rotation");
            Equal(pose[2], Matrix.CreateTranslation(0, 0, 4) * child, "unkeyed channels preserve rest pose");
            adb.TrackData.Frames[1] = new LRQuaternion(0, 0, 1, 0);
            Equal(AnimatedObjectPose.Evaluate(entry, playback, 2)[1],
                ReferenceMatrix(new LRQuaternion(0, 0, -0.25f, 0.75f), new Vector3(0, 3, 0)) * root, "zero-dot quaternion sign branch");

            playback.ElapsedSeconds = 5;
            Check(playback.GetCurrentFrameTime() == 5, "loop uses six frames, not five");
            Equal(AnimatedObjectPose.Evaluate(entry, playback)[0],
                Matrix.CreateTranslation(3, 0, 0) * entry.WorldMatrix, "interpolates last-to-first loop interval");
            playback.ElapsedSeconds = 6;
            Check(playback.GetCurrentFrameTime() == 0, "loop wraps at LoopFrameCount");
            playback.Loop = false;
            playback.ElapsedSeconds = 100;
            Check(playback.IsFinished() && playback.GetCurrentFrameTime() == 4, "one-shot clamps to last authored frame");
            Equal(AnimatedObjectPose.Evaluate(entry, playback)[0],
                Matrix.CreateTranslation(5, 0, 0) * entry.WorldMatrix, "completed animation holds final pose");
            meta.FrameDuration = 0;
            Check(playback.GetCurrentFrameTime() == 0, "zero-rate transform stays frozen");
            meta.FrameDuration = 30;
            playback.ElapsedSeconds = 0.1f;
            Check(Math.Abs(playback.GetCurrentFrameTime() - 3) < 0.00001f, "30 fps timing remains unchanged");

            meta.Velocity = new LRVector3(0.01f, -0.02f, 0.03f);
            entry.WorldMatrix = Matrix.CreateRotationZ(1) * Matrix.CreateTranslation(10, 20, 30);
            var expectedEntity = entry.WorldMatrix;
            expectedEntity.Translation += new Vector3(1, -2, 3);
            Equal(AnimatedObjectPose.GetEntityWorldMatrix(entry, playback), expectedEntity, "velocity uses world-space elapsed milliseconds");

            // Exercise the actual renderer's update and pose entry points, without constructing a graphics device.
            var game = (GameView)RuntimeHelpers.GetUninitializedObject(typeof(GameView));
            game.animatedObjectPlaybacks = new Dictionary<string, AnimatedObjectPlayback> { [entry.Id] = playback };
            var material = new AnimatedObjectPlayback
            {
                AnimationOption = new AnimatedObjectAnimationOption
                {
                    Kind = AnimatedObjectAnimationKind.Material,
                    MaterialAnimation = new MabAnimationDefinition { LogicalFrameCount = 2, Speed = 1 }
                }
            };
            game.animatedObjectPlaybacks.Add("material", material);
            Invoke(game, "UpdateAnimatedObjects", 2f);
            Check(game.animatedObjectPlaybacks.ContainsKey(entry.Id) && !game.animatedObjectPlaybacks.ContainsKey("material"),
                "renderer retains completed transform but expires completed material playback");
            Equal(((Dictionary<ushort, Matrix>)Invoke(game, "GetAnimatedBoneTransforms", entry, 2f))[1],
                AnimatedObjectPose.Evaluate(entry, playback, 2)[1], "renderer delegates to tested evaluator");
            game.animatedObjectPlaybacks.Clear();
            Equal(((Dictionary<ushort, Matrix>)Invoke(game, "GetAnimatedBoneTransforms", entry, 2f))[1],
                AnimatedObjectPose.Evaluate(entry, null, 2)[1], "stopped renderer uses rest skeleton");

            var model = new Model
            {
                scale = 2, indices = new ushort[] { 0, 1, 2 },
                verticesC = new[] { new VertexPTC(Vector3.Zero, Color.White), new VertexPTC(Vector3.UnitX, Color.White), new VertexPTC(Vector3.UnitY, Color.White) }
            };
            var part = new ModelPart { boneid = 1, numvertices = 3, numindices = 1 };
            model.parts.Add(part);
            Equal(model.GetPartWorldMatrix(part, entry.WorldMatrix, pose), pose[1], "draw does not apply model scale twice");
            BoundingBox bounds = model.GetWorldBoundingBox(entry.WorldMatrix, pose);
            var expectedBounds = BoundingBox.CreateFromPoints(model.verticesC.Select(vertex => Vector3.Transform(vertex.Position, pose[1])));
            Check(Vector3.Distance(bounds.Min, expectedBounds.Min) < 0.001f && Vector3.Distance(bounds.Max, expectedBounds.Max) < 0.001f,
                "selection and picking bounds follow posed geometry");
            Console.WriteLine("ok - synthetic animation, hierarchy, timing, renderer and picking regressions");
        }

        private static void TestCorpus(string directory)
        {
            var paths = Directory.EnumerateFiles(directory).Where(path => new[] { ".ADB", ".SDB", ".WDB", ".GDB" }
                .Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase)).ToArray();
            var hashes = paths.ToDictionary(path => path, Hash);
            var scene = new WDB(Path.Combine(directory, "TEST.WDB"));
            int objects = 0, poses = 0;
            foreach (var pair in scene.AnimatedModels)
            {
                var native = pair.Value;
                if (!native.ModelRef.IndexGDB.HasValue)
                    continue;
                var skeleton = new SDB(AssetPath(directory, scene.SDBs[native.ModelRef.IndexSDB], ".SDB"));
                var adb = new ADB(AssetPath(directory, scene.ADBs[native.ModelRef.IndexADB], ".ADB"));
                var gdb = new GDB(AssetPath(directory, scene.GDBs[native.ModelRef.IndexGDB.Value], ".GDB"));
                var entry = new AnimatedObjectEntry
                {
                    Id = pair.Key, SdbDefinition = new LoadedSdbDefinition { Source = skeleton },
                    WorldMatrix = Utils.CreateWorldMatrix(native.Position, native.RotationFwd, native.RotationUp)
                };
                var rest = AnimatedObjectPose.Evaluate(entry, null, gdb.Scale);
                CompareReference(entry, null, gdb.Scale, pair.Key + " rest");
                foreach (var part in adb.Parts)
                {
                    var playback = Playback(entry, adb, part.Value);
                    foreach (bool loop in new[] { false, true })
                    {
                        playback.Loop = loop;
                        // Every integer frame and three subframes exercises non-key intervals and the wrap boundary.
                        for (float frame = 0; frame <= playback.FrameCount + 1; frame += 0.25f)
                        {
                            playback.ElapsedSeconds = frame / Math.Max(part.Value.FrameDuration, 1);
                            CompareReference(entry, playback, gdb.Scale, pair.Key + "/" + part.Key + " frame " + frame);
                            poses++;
                        }
                    }
                    // Frame zero was checked above against the native keyed-channel equations.
                    // It need not equal the unanimated SDB rest pose for every authored clip.
                }
                foreach (var bone in gdb.Meta.OfType<GDB_Meta_Bone>())
                    Check(rest.ContainsKey(bone.BoneId), pair.Key + " GDB node resolves in skeleton");
                objects++;
                Console.WriteLine("ok - " + pair.Key + " rest pose and all clips sampled against source equations");
            }
            Check(objects == 6, "RACEC2R2 contains all six expected mesh-bearing animated objects");
            foreach (string path in paths)
                Check(hashes[path] == Hash(path), "source remained unchanged: " + path);
            Console.WriteLine("ok - RACEC2R2: " + objects + " animated objects, " + poses + " sampled poses; " + paths.Length + " source hashes unchanged");
        }

        private static void TestRaceC0R0Hammer(string directory)
        {
            var scene = new WDB(Path.Combine(directory, "rrtrk.WDB"));
            var pair = scene.AnimatedModels.First(item => string.Equals(item.Key, "rkhamm02", StringComparison.OrdinalIgnoreCase));
            var native = pair.Value;
            int gdbIndex = native.ModelRef.IndexGDB.Value;
            var gdb = new GDB(AssetPath(directory, scene.GDBs[gdbIndex], ".GDB"));
            var adb = new ADB(AssetPath(directory, scene.ADBs[native.ModelRef.IndexADB], ".ADB"));
            var skeleton = new SDB(AssetPath(directory, scene.SDBs[native.ModelRef.IndexSDB], ".SDB"));
            Matrix world = Utils.CreateWorldMatrix(native.Position, native.RotationFwd, native.RotationUp);
            Check(Math.Abs(world.Right.Length() - 1) < 0.00001f && Math.Abs(world.Up.Length() - 1) < 0.00001f &&
                Math.Abs(world.Backward.Length() - 1) < 0.00001f, "RACEC0R0 hammer orientation is normalized like GolTransform::SetDirectionUp");
            var entry = new AnimatedObjectEntry
            {
                Id = pair.Key, WorldMatrix = world, SdbDefinition = new LoadedSdbDefinition { Source = skeleton }
            };
            var part = adb.Parts.First();
            var playback = Playback(entry, adb, part.Value);
            playback.ElapsedSeconds = 50f / part.Value.FrameDuration;
            CompareReference(entry, playback, gdb.Scale, "RACEC0R0 hammer midpoint");
            Console.WriteLine("ok - RACEC0R0 hammer scale and midpoint animation match native transform equations");
        }

        private static AnimatedObjectPlayback Playback(AnimatedObjectEntry entry, ADB adb, ADB_Meta meta)
        {
            return new AnimatedObjectPlayback
            {
                Entry = entry, Loop = true,
                AnimationOption = new AnimatedObjectAnimationOption
                {
                    Kind = AnimatedObjectAnimationKind.Transform,
                    TransformAnimation = new AdbAnimationDefinition { Meta = meta, SourceDefinition = new LoadedAdbDefinition { Source = adb } }
                }
            };
        }

        private static void CompareReference(AnimatedObjectEntry entry, AnimatedObjectPlayback playback, float scale, string label)
        {
            var actual = AnimatedObjectPose.Evaluate(entry, playback, scale);
            var reference = new Dictionary<string, Matrix>();
            var adb = playback?.TransformAnimation?.SourceDefinition.Source;
            var meta = playback?.TransformAnimation?.Meta;
            // Independent clock and raw GolTransform coefficients, not production quaternion conversion.
            int count = meta == null ? 1 : Math.Max(playback.Loop ? meta.LoopFrameCount : meta.FrameCount, 1);
            float raw = playback == null ? 0 : playback.ElapsedSeconds * meta.FrameDuration;
            float time = playback == null ? 0 : playback.Loop ? raw % count : Math.Min(raw, count - 1);
            var entity = entry.WorldMatrix;
            if (meta?.Velocity != null)
                entity.Translation += new Vector3(meta.Velocity.X, meta.Velocity.Y, meta.Velocity.Z) * (playback.ElapsedSeconds * 1000);
            int index = 0;
            foreach (var pair in entry.SdbDefinition.Source.Nodes)
            {
                var node = pair.Value;
                var p = new Vector3(node.Position.X, node.Position.Y, node.Position.Z);
                var q = node.Rotation;
                if (adb != null)
                {
                    var track = adb.Tracks[meta.TrackIndex + index];
                    if (track.PositionKeyCount > 0)
                    {
                        var range = ReferenceRange(adb.TrackData.Keys, track.PositionKeyIndex, track.PositionKeyCount, time, count);
                        var a = adb.TrackData.Vertices[track.PositionFrameIndex + range.From];
                        var b = adb.TrackData.Vertices[track.PositionFrameIndex + range.To];
                        p = new Vector3(a.X + (b.X - a.X) * range.Amount, a.Y + (b.Y - a.Y) * range.Amount, a.Z + (b.Z - a.Z) * range.Amount);
                    }
                    if (track.RotationKeyCount > 0)
                    {
                        var range = ReferenceRange(adb.TrackData.Keys, track.RotationKeyIndex, track.RotationKeyCount, time, count);
                        var a = adb.TrackData.Frames[track.RotationFrameIndex + range.From];
                        var b = adb.TrackData.Frames[track.RotationFrameIndex + range.To];
                        float sign = a.X * b.X + a.Y * b.Y + a.Z * b.Z + a.W * b.W > 0 ? 1 : -1;
                        float t = range.Amount;
                        q = new LRQuaternion(a.X * (1-t) + sign*b.X*t, a.Y * (1-t) + sign*b.Y*t,
                            a.Z * (1-t) + sign*b.Z*t, a.W * (1-t) + sign*b.W*t);
                    }
                }
                Matrix parent = node.HasParentNode ? reference[node.ParentNodeName] : Matrix.CreateScale(scale) * entity;
                Matrix world = ReferenceMatrix(q, p) * parent;
                reference.Add(pair.Key, world);
                Equal(actual[(ushort)index++], world, label + " node " + pair.Key);
            }
        }

        private static (int From, int To, float Amount) ReferenceRange(int[] keys, int start, int count, float time, int frames)
        {
            if (count == 1) return (0, 0, 0);
            var times = keys.Skip(start).Take(count).Select(value => (float)value).ToArray();
            for (int i = 1; i < count; i++)
                if (time >= times[i - 1] && time < times[i])
                    return (i - 1, i, (time - times[i - 1]) / (times[i] - times[i - 1]));
            float span = frames + times[0] - times[^1];
            float elapsed = time - times[^1] + (time < times[0] ? frames : 0);
            return (count - 1, 0, span == 0 ? 0 : elapsed / span);
        }

        private static Matrix ReferenceMatrix(LRQuaternion q, Vector3 p)
        {
            float s = 2 / (q.X*q.X + q.Y*q.Y + q.Z*q.Z + q.W*q.W);
            float xx=q.X*q.X*s, yy=q.Y*q.Y*s, zz=q.Z*q.Z*s;
            float xy=q.X*q.Y*s, xz=q.X*q.Z*s, yz=q.Y*q.Z*s;
            float wx=q.W*q.X*s, wy=q.W*q.Y*s, wz=q.W*q.Z*s;
            return new Matrix(1-yy-zz, xy-wz, xz+wy, 0,
                xy+wz, 1-xx-zz, yz-wx, 0, xz-wy, yz+wx, 1-xx-yy, 0, p.X, p.Y, p.Z, 1);
        }

        private static object Invoke(GameView game, string name, params object[] args)
        {
            return typeof(GameView).GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(game, args);
        }

        private static void Equal(Matrix actual, Matrix expected, string label)
        {
            Check(Vector3.Distance(actual.Translation, expected.Translation) < 0.002f &&
                Vector3.Distance(actual.Right, expected.Right) < 0.00002f &&
                Vector3.Distance(actual.Up, expected.Up) < 0.00002f &&
                Vector3.Distance(actual.Backward, expected.Backward) < 0.00002f, label + " matrix mismatch");
        }

        private static string Hash(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));
        private static string AssetPath(string directory, string name, string extension)
        {
            string path = Path.Combine(directory, name);
            if (File.Exists(path)) return path;
            path = Path.Combine(directory, name + extension);
            if (File.Exists(path)) return path;
            throw new FileNotFoundException("Referenced animation asset was not found.", path);
        }

        private static void Check(bool condition, string message)
        {
            if (!condition) throw new Exception(message);
        }
    }
}
