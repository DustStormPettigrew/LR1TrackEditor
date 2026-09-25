using System;
using System.Collections.Generic;
using System.Linq;
using LibLR1;

namespace LR1TrackEditor.Scene
{
    public enum TrackCollisionRole
    {
        Collision,
        Trigger,
        Checkpoint
    }

    /// <summary>Editor display roles, not a change to the underlying Bounding Volume (.BVB) format.</summary>
    public static class TrackCollisionDisplay
    {
        public static TrackCollisionRole Classify(RAB_Track track, string entityName,
            IEnumerable<string> materialNames, IReadOnlyDictionary<string, TMB_Material> surfaces = null)
        {
            // Matched 1999 RaceSession::LoadDatabases (0x00432e20): these RAB values
            // name bounded entities in the trigger WDB, not three independent files.
            if (Matches(entityName, track?.ExtraTriggerWorldName)) return TrackCollisionRole.Checkpoint;
            if (Matches(entityName, track?.TriggerWorldName)) return TrackCollisionRole.Trigger;
            if (Matches(entityName, track?.CollisionWorldName)) return TrackCollisionRole.Collision;

            // Presentation fallback for unbound event-only meshes (retail C0R0 names
            // strtlne in the RAB but startfin in the WDB). Do not classify a solid
            // door, mixed Bounding Volume, or plain pass-through material as a trigger.
            string[] names = materialNames?.Distinct(StringComparer.OrdinalIgnoreCase).ToArray() ?? Array.Empty<string>();
            if (names.Length > 0 && names.All(name => IsTriggerSurface(name, surfaces)))
                return TrackCollisionRole.Trigger;
            return TrackCollisionRole.Collision;
        }

        public static bool IsVisible(TrackCollisionRole role, bool collisionVisible, bool checkpointVisible, bool triggerVisible)
        {
            return role switch
            {
                TrackCollisionRole.Collision => collisionVisible,
                TrackCollisionRole.Checkpoint => checkpointVisible,
                TrackCollisionRole.Trigger => triggerVisible,
                _ => false
            };
        }

        public static IReadOnlyDictionary<string, int> CheckpointBindings(TrackCollisionRole role, IEnumerable<string> materialNames)
        {
            Dictionary<string, int> bindings = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            if (role != TrackCollisionRole.Checkpoint) return bindings;
            // Matched RaceSession::BindCheckpointMaterials (0x00435e70) binds numeric
            // names in material-table order, not by parsing the label as an index.
            int index = 0;
            foreach (string name in materialNames ?? Array.Empty<string>())
                if (!string.IsNullOrEmpty(name) && name[0] >= '0' && name[0] <= '9')
                    bindings[name] = index++;
            return bindings;
        }

        private static bool Matches(string entityName, string reference)
        {
            return !string.IsNullOrWhiteSpace(reference) && string.Equals(entityName, reference, StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsTriggerSurface(string name, IReadOnlyDictionary<string, TMB_Material> surfaces)
        {
            if (name == null || surfaces == null || !surfaces.TryGetValue(name, out TMB_Material surface) || surface == null)
                return false;
            return surface.IsNonSolid && (surface.IsFinishSurface || surface.TouchEventId.HasValue ||
                surface.EnterEventId.HasValue || surface.LeaveEventId.HasValue);
        }
    }
}
