using System;
using System.Collections.Generic;
using System.Numerics;

namespace LR1TrackEditor.Scene
{
    public readonly struct TrackBillboardQuad
    {
        public Vector3 TopLeft { get; init; }
        public Vector3 BottomLeft { get; init; }
        public Vector3 TopRight { get; init; }
        public Vector3 BottomRight { get; init; }
    }

    public sealed class TrackRenderMaterialKey
    {
        public int Frame { get; init; }
        public string MaterialName { get; init; } = string.Empty;
    }

    public sealed class TrackRenderBillboard
    {
        public string Name { get; init; } = string.Empty;
        public string SourcePath { get; init; } = string.Empty;
        public string MaterialName { get; init; } = string.Empty;
        public Vector3 Position { get; init; }
        public Vector3? PivotAxis { get; init; }
        public float Width { get; init; }
        public float Height { get; init; }
        public float CullRadius { get; init; } = float.MaxValue;
        public int DurationFrames { get; init; }
        public float FrameRate { get; init; }
        public IReadOnlyList<TrackRenderMaterialKey> MaterialKeys { get; init; } = Array.Empty<TrackRenderMaterialKey>();

        public string SampleMaterial(double elapsedSeconds)
        {
            if (MaterialKeys.Count == 0 || DurationFrames <= 0 || !float.IsFinite(FrameRate)
                || FrameRate < 0 || !double.IsFinite(elapsedSeconds)) return MaterialName;
            // Matched LEGORACERS MabMaterialTrack::SampleMaterial (0x00410560).
            // Keys contain timeline positions, not texture-frame indices.
            int frame = (int)((Math.Max(0, elapsedSeconds) * FrameRate) % DurationFrames);
            for (int i = MaterialKeys.Count - 1; i >= 0; i--)
                if (MaterialKeys[i].Frame <= frame) return MaterialKeys[i].MaterialName;
            return MaterialKeys[MaterialKeys.Count - 1].MaterialName;
        }

        public bool TryCreateQuad(Vector3 cameraPosition, Vector3 cameraRight, Vector3 cameraUp, out TrackBillboardQuad quad)
        {
            quad = default;
            double distanceSquared = Vector3.DistanceSquared(cameraPosition, Position);
            if (Width == 0 || !float.IsFinite(Width) || Height == 0 || !float.IsFinite(Height)
                || !(distanceSquared > 0) || !double.IsFinite(distanceSquared)
                || CullRadius == 0 || !float.IsFinite(CullRadius) || distanceSquared > (double)CullRadius * CullRadius) return false;

            // Matched GolBillboard::BuildModelMatrix (GOLDP 0x10014e50)
            // and DrawBillboard (0x10009a70). Free sprites use negative camera
            // up; locked sprites retain their native axis, including its scale.
            // Corner names identify texture corners, rather than screen corners.
            Vector3 up = PivotAxis ?? -cameraUp;
            Vector3 normal = Vector3.Cross(cameraRight, cameraUp);
            if (PivotAxis.HasValue) normal -= Vector3.Dot(normal, up) * up;
            if (!TryNormalize(ref normal) || !float.IsFinite(up.LengthSquared()) || up.LengthSquared() < 0.000001f) return false;
            Vector3 right = Vector3.Cross(up, normal);
            Vector3 horizontal = right * (Width * 0.5f);
            Vector3 vertical = up * (Height * 0.5f);
            quad = new TrackBillboardQuad
            {
                TopLeft = Position - horizontal + vertical,
                BottomLeft = Position - horizontal - vertical,
                TopRight = Position + horizontal + vertical,
                BottomRight = Position + horizontal - vertical
            };
            return true;
        }

        private static bool TryNormalize(ref Vector3 vector)
        {
            float length = vector.LengthSquared();
            if (!float.IsFinite(length) || length < 0.000001f) return false;
            vector /= MathF.Sqrt(length);
            return true;
        }
    }
}
