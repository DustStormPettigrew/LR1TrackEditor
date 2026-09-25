namespace LR1TrackEditor
{
	using LR1Tools.Scene.Contracts;
	using System.Globalization;
	using System.Linq;

	public class ProjectileInteractionEntry
	{
		private static readonly CultureInfo Ci = CultureInfo.InvariantCulture;
		public TrackProjectileInteraction Interaction { get; set; }
		public string Surface => Interaction?.SurfaceName ?? string.Empty;
		public string EventText => (Interaction?.ProjectileEventId ?? 0).ToString(Ci);
		public string TargetText => Interaction?.TargetObjectIds.Count > 0 ? string.Join(", ", Interaction.TargetObjectIds) : "Collision surface";
		public string AnimationText => Interaction?.Animations.Count > 0
			? string.Join("; ", Interaction.Animations.Select(item => item.Kind + ": " + (string.IsNullOrWhiteSpace(item.EntityName) ? "<unbound>" : item.EntityName)))
			: "No direct EVB animation resource";
		public string LinkText => Interaction?.LinkedEventIds.Count > 0 ? string.Join(", ", Interaction.LinkedEventIds) : "";
	}
}
