using System;
using System.Globalization;
using System.Linq;
using LR1TrackEditor.Scene;

namespace LR1TrackEditor
{
    public sealed class GameplayInteractionEntry
    {
        private static readonly CultureInfo Ci = CultureInfo.InvariantCulture;

        public GameplayInteractionBinding Binding { get; init; }
        public string Kind => Binding?.Interaction?.Kind ?? "Gameplay interaction";
        public string EffectText
        {
            get
            {
                string effect = Binding?.Interaction?.GameplayEffect ?? string.Empty;
                string required = string.IsNullOrWhiteSpace(Binding?.Interaction?.RequiredPowerup)
                    ? string.Empty : "requires " + Binding.Interaction.RequiredPowerup;
                string powerup = Binding?.Interaction?.EffectPowerup ?? string.Empty;
                string level = Binding?.Interaction?.EffectLevel?.ToString(Ci) ?? string.Empty;
                return string.Join(" ", new[] { required, effect, powerup, level }.Where(value => !string.IsNullOrWhiteSpace(value)));
            }
        }
        public string EventText => "Event " + (Binding?.ActivationEventId ?? 0).ToString(Ci);
        public string EditabilityText => Binding?.CanEditHazard == true ? "Editable HZB parameters" : "Engine-defined relationship";
        public string SourceText => Binding?.HazardIndex >= 0
            ? "HZB entry " + Binding.HazardIndex.ToString(Ci)
            : "No native HZB entry resolved";
        public string LinkedObjectsText => JoinOrNone(Binding?.Interaction?.LinkedObjectIds
            .Concat(Binding.Interaction.CollisionObjectIds)
            .Concat(Binding.Interaction.InactivePresentationObjectIds)
            .Concat(Binding.Interaction.ActivePresentationObjectIds));
        public string RelationshipText
        {
            get
            {
                var interaction = Binding?.Interaction;
                if (interaction == null) return string.Empty;
                string collision = string.Join(", ", new[] { interaction.CollisionSurfaceName }
                    .Concat(interaction.CollisionMeshNames)
                    .Concat(interaction.CollisionObjectIds)
                    .Where(value => !string.IsNullOrWhiteSpace(value)));
                string inactive = JoinOrNone(interaction.InactivePresentationObjectIds);
                string active = JoinOrNone(interaction.ActivePresentationObjectIds);
                string linked = JoinOrNone(interaction.LinkedObjectIds);
                string emitters = JoinOrNone(interaction.SoundEmitterIds);
                string positions = interaction.EffectPositions.Count == 0 ? "None" : string.Join("; ", interaction.EffectPositions.Select(value =>
                    value.X.ToString("0.###", Ci) + ", " + value.Y.ToString("0.###", Ci) + ", " + value.Z.ToString("0.###", Ci)));
                return "Linked objects: " + linked
                    + "\nCollision: " + (string.IsNullOrWhiteSpace(collision) ? "None" : collision)
                    + "\nPresentation inactive / active: " + inactive + " / " + active
                    + "\nEffect positions: " + positions
                    + "\nSound emitters: " + emitters;
            }
        }
        public string AudioText => JoinOrNone(Binding?.Interaction?.AudioFiles);
        public string TriggerText => Binding?.Trigger != null
            ? Binding.TriggerSource + " trigger " + Binding.TriggerIndex.ToString(Ci)
            : "No track trigger record (engine activation)";
        public string FirstLinkedObjectId => Binding?.Interaction?.LinkedObjectIds
            .Concat(Binding.Interaction.InactivePresentationObjectIds)
            .Concat(Binding.Interaction.ActivePresentationObjectIds)
            .Concat(Binding.Interaction.CollisionObjectIds)
            .FirstOrDefault() ?? string.Empty;

        public override string ToString() => Kind + " — " + EffectText;

        private static string JoinOrNone(System.Collections.Generic.IEnumerable<string> values)
        {
            string[] items = values?.Where(value => !string.IsNullOrWhiteSpace(value)).Distinct(StringComparer.OrdinalIgnoreCase).ToArray()
                ?? Array.Empty<string>();
            return items.Length == 0 ? "None" : string.Join(", ", items);
        }
    }
}
