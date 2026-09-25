namespace LR1TrackEditor
{
    using LibLR1;
    using LibLR1.Utils;
    using Microsoft.Xna.Framework;
    using System;
    using System.Collections.Generic;

    /// <summary>Desktop pose evaluation over LibLR1's parsed nodes and channels; no file parsing.</summary>
    public static class AnimatedObjectPose
    {
        public static Matrix GetEntityWorldMatrix(AnimatedObjectEntry entry, AnimatedObjectPlayback playback)
        {
            Matrix world = entry?.WorldMatrix ?? Matrix.Identity;
            LRVector3 velocity = playback?.TransformAnimation?.Meta?.Velocity;
            if (velocity != null)
            {
                // GolModelEntity::Update applies velocity in world units per millisecond.
                world.Translation += velocity.toXNAVector() * (playback.ElapsedSeconds * 1000f);
            }
            return world;
        }

        public static Dictionary<ushort, Matrix> Evaluate(AnimatedObjectEntry entry, AnimatedObjectPlayback playback, float modelScale = 1f)
        {
            var nodes = entry?.SdbDefinition?.Source?.Nodes;
            if (nodes == null || nodes.Count == 0)
            {
                return null;
            }

            ADB adb = playback?.TransformAnimation?.SourceDefinition?.Source;
            ADB_Meta meta = playback?.TransformAnimation?.Meta;
            float time = playback?.GetCurrentFrameTime() ?? 0f;
            int frameCount = playback?.FrameCount ?? 1;
            Matrix entityWorld = Matrix.CreateScale(modelScale) * GetEntityWorldMatrix(entry, playback);
            var byName = new Dictionary<string, Matrix>(StringComparer.Ordinal);
            var result = new Dictionary<ushort, Matrix>();
            int nodeIndex = 0;
            foreach (var pair in nodes)
            {
                SDB_Bone node = pair.Value;
                Vector3 position = node?.Position?.toXNAVector() ?? Vector3.Zero;
                Quaternion rotation = ReadQuaternion(node?.Rotation);
                int trackIndex = (meta?.TrackIndex ?? -1) + nodeIndex;
                if (meta != null && meta.TrackIndex >= 0 && adb?.Tracks != null && trackIndex < adb.Tracks.Length)
                {
                    ADB_Pointer track = adb.Tracks[trackIndex];
                    if (track != null)
                    {
                        // ApplyPartAnimation assigns keyed local channels; they are not bind-pose deltas.
                        if (TrySamplePosition(adb.TrackData, track, time, frameCount, out Vector3 sampledPosition))
                            position = sampledPosition;
                        if (TrySampleRotation(adb.TrackData, track, time, frameCount, out Quaternion sampledRotation))
                            rotation = sampledRotation;
                    }
                }

                // GolTransform::SetRotation normalizes here, after GolMath::LerpQuat.
                rotation = rotation.LengthSquared() > 0f
                    ? Quaternion.Conjugate(Quaternion.Normalize(rotation)) : Quaternion.Identity;
                Matrix local = Matrix.CreateFromQuaternion(rotation) * Matrix.CreateTranslation(position);
                Matrix parent = entityWorld;
                if (!string.IsNullOrEmpty(node?.ParentNodeName) && byName.TryGetValue(node.ParentNodeName, out Matrix parentWorld))
                    parent = parentWorld;

                // GDB vertices are node-local. Include node zero and the entire parent chain, without inverse bind.
                Matrix world = local * parent;
                byName[pair.Key] = world;
                if (nodeIndex < ushort.MaxValue)
                    result[(ushort)nodeIndex] = world;
                nodeIndex++;
            }
            return result;
        }

        private static Quaternion ReadQuaternion(LRQuaternion value)
        {
            return value == null ? Quaternion.Identity : new Quaternion(value.X, value.Y, value.Z, value.W);
        }

        private static bool TrySamplePosition(ADB_Data data, ADB_Pointer track, float time, int frameCount, out Vector3 value)
        {
            value = Vector3.Zero;
            if (!ValidRange(data?.Vertices, track.PositionFrameIndex, track.PositionKeyCount) ||
                !TrySampleRange(data.Keys, track.PositionKeyIndex, track.PositionKeyCount, time, frameCount, out int from, out int to, out float amount))
                return false;
            var a = data.Vertices[track.PositionFrameIndex + from];
            var b = data.Vertices[track.PositionFrameIndex + to];
            if (a == null || b == null)
                return false;
            value = Vector3.Lerp(a.toXNAVector(), b.toXNAVector(), amount);
            return true;
        }

        private static bool TrySampleRotation(ADB_Data data, ADB_Pointer track, float time, int frameCount, out Quaternion value)
        {
            value = Quaternion.Identity;
            if (!ValidRange(data?.Frames, track.RotationFrameIndex, track.RotationKeyCount) ||
                !TrySampleRange(data.Keys, track.RotationKeyIndex, track.RotationKeyCount, time, frameCount, out int from, out int to, out float amount))
                return false;
            var a = data.Frames[track.RotationFrameIndex + from];
            var b = data.Frames[track.RotationFrameIndex + to];
            if (a == null || b == null)
                return false;
            Quaternion lower = ReadQuaternion(a);
            Quaternion upper = ReadQuaternion(b);
            // GolMath::LerpQuat uses a signed linear blend (including its dot == 0 branch), not Slerp.
            value = Quaternion.Dot(lower, upper) > 0f
                ? lower + (upper - lower) * amount
                : lower - (lower + upper) * amount;
            return true;
        }

        private static bool ValidRange<T>(T[] values, int start, int count)
        {
            return values != null && count > 0 && start >= 0 && start <= values.Length - count;
        }

        private static bool TrySampleRange(int[] keys, int start, int count, float time, int frameCount,
            out int from, out int to, out float amount)
        {
            from = to = 0;
            amount = 0f;
            if (count == 1)
                return true;
            if (!ValidRange(keys, start, count))
                return false;

            // CmbModelPartTrackData searches for the first key strictly greater than time.
            int next = 0;
            while (next < count && keys[start + next] <= time)
                next++;
            float elapsed;
            int duration;
            if (next == 0 || next == count)
            {
                from = count - 1;
                to = 0;
                duration = frameCount + keys[start] - keys[start + from];
                elapsed = next == 0 ? duration - keys[start] + time : time - keys[start + from];
            }
            else
            {
                from = next - 1;
                to = next;
                duration = keys[start + to] - keys[start + from];
                elapsed = time - keys[start + from];
            }
            amount = duration == 0 ? 0f : elapsed / duration;
            return true;
        }
    }
}
