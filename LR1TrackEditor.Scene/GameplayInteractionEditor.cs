using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using LibLR1;
using LibLR1.Utils;
using LR1Tools.Scene.Contracts;

namespace LR1TrackEditor.Scene
{
    public sealed class GameplayInteractionBinding
    {
        public TrackShortcutInteraction Interaction { get; init; }
        public HZB_Entry Hazard { get; init; }
        public int HazardIndex { get; init; } = -1;
        public TRB_Unknown27 Trigger { get; init; }
        public string TriggerSource { get; init; } = string.Empty;
        public int TriggerIndex { get; init; } = -1;

        public bool IsLightning => string.Equals(Interaction?.Kind, "LightningTower", StringComparison.OrdinalIgnoreCase);
        public bool IsMagnet => string.Equals(Interaction?.Kind, "UfoMagnetBeam", StringComparison.OrdinalIgnoreCase);
        public bool IsShield => string.Equals(Interaction?.Kind, "ShieldSecretPassage", StringComparison.OrdinalIgnoreCase);
        public bool IsCurse => string.Equals(Interaction?.Kind, "CurseDrop", StringComparison.OrdinalIgnoreCase);
        public bool CanEditHazard => (IsLightning && Hazard?.SpinningData != null) || (IsMagnet && Hazard != null);
        public bool CanEditTrigger => Trigger != null;
        public string ReadOnlyReason => CanEditHazard
            ? string.Empty
            : IsCurse
                ? "The curse event and drop positions are fixed by the matched 1999 executable."
                : IsShield
                    ? "The shield passage event, collider, presentation models, and effect event are fixed by the matched 1999 executable."
                    : "No writable native HZB payload was resolved for this interaction.";

        public int ActivationEventId
        {
            get
            {
                if (IsLightning && Hazard?.SpinningData != null) return Hazard.SpinningData.Checkpoint;
                if (IsMagnet && Hazard != null) return Hazard.FlyingCheckpoint;
                return Interaction?.ActivationEventId ?? 0;
            }
        }

        public void SetActivationEventId(int value)
        {
            if (IsLightning && Hazard?.SpinningData != null) Hazard.SpinningData.Checkpoint = value;
            else if (IsMagnet && Hazard != null) Hazard.FlyingCheckpoint = value;
            else return;
            if (Trigger != null) Trigger.EventId = value;
            if (Interaction != null) Interaction.ActivationEventId = value;
        }

        public static IReadOnlyList<GameplayInteractionBinding> Bind(
            TrackScene scene,
            HZB hazards,
            TRB environmentTriggers,
            TRB mainTriggers)
        {
            List<GameplayInteractionBinding> result = new List<GameplayInteractionBinding>();
            if (scene?.ShortcutInteractions == null) return result;

            foreach (TrackShortcutInteraction interaction in scene.ShortcutInteractions)
            {
                TrackObject projectedHazard = scene.Hazards.FirstOrDefault(item =>
                    string.Equals(item.Id, interaction.HazardObjectId, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(item.Name, interaction.HazardObjectId, StringComparison.OrdinalIgnoreCase));
                int hazardIndex = projectedHazard?.SourceIndex ?? -1;
                HZB_Entry hazard = hazardIndex >= 0 && hazardIndex < (hazards?.Entries?.Count ?? 0)
                    ? hazards.Entries[hazardIndex]
                    : null;

                ResolveTrigger(interaction, environmentTriggers, mainTriggers,
                    out TRB_Unknown27 trigger, out string triggerSource, out int triggerIndex);
                result.Add(new GameplayInteractionBinding
                {
                    Interaction = interaction,
                    Hazard = hazard,
                    HazardIndex = hazardIndex,
                    Trigger = trigger,
                    TriggerSource = triggerSource,
                    TriggerIndex = triggerIndex
                });
            }
            return result;
        }

        private static void ResolveTrigger(
            TrackShortcutInteraction interaction,
            TRB environmentTriggers,
            TRB mainTriggers,
            out TRB_Unknown27 trigger,
            out string source,
            out int index)
        {
            trigger = null;
            source = string.Empty;
            index = -1;
            foreach (string id in interaction.TriggerObjectIds)
            {
                if (!TryParseTrailingIndex(id, out int candidateIndex)) continue;
                bool isMain = id.Contains("main", StringComparison.OrdinalIgnoreCase);
                bool isEnvironment = id.Contains("environ", StringComparison.OrdinalIgnoreCase);
                TRB candidate = isMain ? mainTriggers : isEnvironment ? environmentTriggers : null;
                if (candidateIndex < 0 || candidateIndex >= (candidate?.Triggers?.Length ?? 0)) continue;
                trigger = candidate.Triggers[candidateIndex];
                source = isMain ? "MAIN" : "ENVIRON";
                index = candidateIndex;
                return;
            }

            if (TryFindEvent(mainTriggers, interaction.ActivationEventId, out trigger, out index))
            {
                source = "MAIN";
                return;
            }
            if (TryFindEvent(environmentTriggers, interaction.ActivationEventId, out trigger, out index))
            {
                source = "ENVIRON";
            }
        }

        private static bool TryFindEvent(TRB source, int eventId, out TRB_Unknown27 trigger, out int index)
        {
            trigger = null;
            index = -1;
            for (int i = 0; i < (source?.Triggers?.Length ?? 0); i++)
            {
                if (source.Triggers[i]?.EventId != eventId) continue;
                trigger = source.Triggers[i];
                index = i;
                return true;
            }
            return false;
        }

        private static bool TryParseTrailingIndex(string value, out int index)
        {
            index = -1;
            if (string.IsNullOrWhiteSpace(value)) return false;
            int open = value.LastIndexOf('[', value.Length - 1);
            int close = value.LastIndexOf(']', value.Length - 1);
            return open >= 0 && close > open && int.TryParse(
                value.Substring(open + 1, close - open - 1),
                NumberStyles.Integer,
                CultureInfo.InvariantCulture,
                out index);
        }
    }

    public readonly struct GameplayPreviewLine
    {
        public Vector3 Start { get; }
        public Vector3 End { get; }
        public GameplayPreviewLine(Vector3 start, Vector3 end) { Start = start; End = end; }
    }

    public readonly struct GameplayPreviewRing
    {
        public Vector3 Center { get; }
        public float Radius { get; }
        public GameplayPreviewRing(Vector3 center, float radius) { Center = center; Radius = radius; }
    }

    public sealed class GameplayInteractionPreview
    {
        public List<Vector3> Points { get; } = new List<Vector3>();
        public List<GameplayPreviewLine> Lines { get; } = new List<GameplayPreviewLine>();
        public List<GameplayPreviewRing> Rings { get; } = new List<GameplayPreviewRing>();
    }

    public static class GameplayInteractionPreviewBuilder
    {
        public static GameplayInteractionPreview Build(
            GameplayInteractionBinding binding,
            Func<string, Vector3?> resolveObjectPosition,
            float elapsedSeconds)
        {
            GameplayInteractionPreview preview = new GameplayInteractionPreview();
            if (binding?.Interaction == null) return preview;

            foreach (Vector3 position in binding.Interaction.EffectPositions) AddPoint(preview, position);
            foreach (string id in binding.Interaction.CollisionObjectIds
                .Concat(binding.Interaction.InactivePresentationObjectIds)
                .Concat(binding.Interaction.ActivePresentationObjectIds)
                .Concat(binding.Interaction.LinkedObjectIds))
            {
                Vector3? position = resolveObjectPosition?.Invoke(id);
                if (position.HasValue) AddPoint(preview, position.Value);
            }

            if (binding.Trigger?.HasPosition == true && binding.Trigger.Position != null)
            {
                Vector3 triggerPosition = ToVector3(binding.Trigger.Position);
                AddPoint(preview, triggerPosition);
                if (binding.Trigger.Radius > 0f) preview.Rings.Add(new GameplayPreviewRing(triggerPosition, binding.Trigger.Radius));
            }

            if (binding.IsLightning && binding.Hazard?.SpinningData != null)
                AddLightningPreview(preview, binding.Hazard.SpinningData, resolveObjectPosition, elapsedSeconds);
            else if (binding.IsMagnet && binding.Hazard != null)
                AddMagnetPreview(preview, binding.Hazard, resolveObjectPosition, elapsedSeconds);

            return preview;
        }

        private static void AddLightningPreview(
            GameplayInteractionPreview preview,
            HZB_SpinningHazard hazard,
            Func<string, Vector3?> resolveObjectPosition,
            float elapsedSeconds)
        {
            Vector3? source = hazard.HasPosition && hazard.Position != null
                ? ToVector3(hazard.Position)
                : resolveObjectPosition?.Invoke(hazard.Model ?? string.Empty);
            if (!source.HasValue) return;

            AddPoint(preview, source.Value);
            float sweep = hazard.Rotation?.X ?? 0f;
            float verticalRange = hazard.Rotation?.Y ?? 0f;
            float verticalBase = hazard.Rotation?.Z ?? 0f;
            float period = Math.Max(hazard.Duration, 1) / 1000f;
            float phase = elapsedSeconds % period / period;
            float currentAngle = -sweep * 0.5f + sweep * phase;
            float currentTilt = verticalBase + verticalRange * MathF.Sin(phase * MathF.PI * 2f);
            const float beamLength = 90f;

            preview.Lines.Add(new GameplayPreviewLine(source.Value, source.Value + Direction(-sweep * 0.5f, verticalBase - verticalRange) * beamLength));
            preview.Lines.Add(new GameplayPreviewLine(source.Value, source.Value + Direction(sweep * 0.5f, verticalBase + verticalRange) * beamLength));
            preview.Lines.Add(new GameplayPreviewLine(source.Value, source.Value + Direction(currentAngle, currentTilt) * beamLength));

            const int segments = 24;
            Vector3 previous = source.Value + Direction(-sweep * 0.5f, verticalBase) * beamLength;
            for (int i = 1; i <= segments; i++)
            {
                float angle = -sweep * 0.5f + sweep * i / segments;
                Vector3 next = source.Value + Direction(angle, verticalBase) * beamLength;
                preview.Lines.Add(new GameplayPreviewLine(previous, next));
                previous = next;
            }
        }

        private static void AddMagnetPreview(
            GameplayInteractionPreview preview,
            HZB_Entry hazard,
            Func<string, Vector3?> resolveObjectPosition,
            float elapsedSeconds)
        {
            Vector3? source = resolveObjectPosition?.Invoke(hazard.FlyingModel ?? string.Empty);
            if (!source.HasValue) return;
            AddPoint(preview, source.Value);
            preview.Rings.Add(new GameplayPreviewRing(source.Value, 45f));

            float low = Math.Min(hazard.FlyingParam2, hazard.FlyingParam3);
            float high = Math.Max(hazard.FlyingParam2, hazard.FlyingParam3);
            float frame = elapsedSeconds * 30f % Math.Max(high + 30f, 240f);
            if (frame < low || frame > high) return;
            float length = Math.Clamp(Math.Abs(hazard.FlyingParam1) / 10f, 20f, 120f);
            preview.Lines.Add(new GameplayPreviewLine(source.Value, source.Value - Vector3.UnitZ * length));
        }

        private static Vector3 Direction(float heading, float tilt)
        {
            float horizontal = MathF.Cos(tilt);
            return Vector3.Normalize(new Vector3(MathF.Cos(heading) * horizontal, MathF.Sin(heading) * horizontal, MathF.Sin(tilt)));
        }

        private static Vector3 ToVector3(LRVector3 value) => new Vector3(value.X, value.Y, value.Z);

        private static void AddPoint(GameplayInteractionPreview preview, Vector3 value)
        {
            if (!preview.Points.Any(item => Vector3.DistanceSquared(item, value) < 0.0001f)) preview.Points.Add(value);
        }
    }
}
