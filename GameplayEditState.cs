using LibLR1.Utils;
using LR1TrackEditor.Scene;

namespace LR1TrackEditor
{
    internal sealed record HazardEditState(
        int EventId, string Model, bool HasPosition, bool PositionExists,
        float X, float Y, float Z, int Duration,
        bool RotationExists, float RotationX, float RotationY, float RotationZ,
        float Pull, float FrameLow, float FrameHigh)
    {
        public static HazardEditState Capture(GameplayInteractionBinding binding)
        {
            if (binding?.CanEditHazard != true) return null;
            if (binding.IsLightning)
            {
                var spinning = binding.Hazard.SpinningData;
                return new HazardEditState(spinning.Checkpoint, spinning.Model, spinning.HasPosition,
                    spinning.Position != null, spinning.Position?.X ?? 0f, spinning.Position?.Y ?? 0f,
                    spinning.Position?.Z ?? 0f, spinning.Duration, spinning.Rotation != null,
                    spinning.Rotation?.X ?? 0f, spinning.Rotation?.Y ?? 0f, spinning.Rotation?.Z ?? 0f,
                    0f, 0f, 0f);
            }
            var hazard = binding.Hazard;
            return new HazardEditState(hazard.FlyingCheckpoint, hazard.FlyingModel, false, false,
                0f, 0f, 0f, 0, false, 0f, 0f, 0f,
                hazard.FlyingParam1, hazard.FlyingParam2, hazard.FlyingParam3);
        }

        public void Apply(GameplayInteractionBinding binding)
        {
            if (binding.IsLightning)
            {
                var spinning = binding.Hazard.SpinningData;
                spinning.Checkpoint = EventId;
                spinning.Model = Model;
                spinning.HasPosition = HasPosition;
                spinning.Position = PositionExists ? new LRVector3(X, Y, Z) : null;
                spinning.Duration = Duration;
                spinning.Rotation = RotationExists ? new LRVector3(RotationX, RotationY, RotationZ) : null;
            }
            else
            {
                var hazard = binding.Hazard;
                hazard.FlyingCheckpoint = EventId;
                hazard.FlyingModel = Model;
                hazard.FlyingParam1 = Pull;
                hazard.FlyingParam2 = FrameLow;
                hazard.FlyingParam3 = FrameHigh;
            }
            if (binding.Interaction != null) binding.Interaction.ActivationEventId = EventId;
        }
    }

    internal sealed record TriggerEditState(int EventId, bool HasPosition, bool PositionExists,
        float X, float Y, float Z, float Radius)
    {
        public static TriggerEditState Capture(GameplayInteractionBinding binding)
        {
            var trigger = binding?.Trigger;
            return trigger == null ? null : new TriggerEditState(trigger.EventId, trigger.HasPosition,
                trigger.Position != null, trigger.Position?.X ?? 0f, trigger.Position?.Y ?? 0f,
                trigger.Position?.Z ?? 0f, trigger.Radius);
        }

        public void Apply(GameplayInteractionBinding binding)
        {
            var trigger = binding.Trigger;
            trigger.EventId = EventId;
            trigger.HasPosition = HasPosition;
            trigger.Position = PositionExists ? new LRVector3(X, Y, Z) : null;
            trigger.Radius = Radius;
        }
    }
}
