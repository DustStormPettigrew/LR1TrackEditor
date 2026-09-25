using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using LibLR1;

namespace LR1TrackEditor.Scene.Tests
{
    internal static class CollisionDisplayChecks
    {
        public static void Run(string rabPath, string corpusRoot, Action<bool, string> assert)
        {
            RAB_Track track = new RAB_Track
            {
                CollisionWorldName = "solid", TriggerWorldName = "events", ExtraTriggerWorldName = "checkpoints"
            };
            Dictionary<string, TMB_Material> surfaces = new Dictionary<string, TMB_Material>(StringComparer.OrdinalIgnoreCase)
            {
                ["event"] = new TMB_Material { IsNonSolid = true, TouchEventId = 1 },
                ["door"] = new TMB_Material { TouchEventId = 2 },
                ["pass"] = new TMB_Material { IsNonSolid = true },
                ["finish"] = new TMB_Material { IsNonSolid = true, IsFinishSurface = true }
            };
            assert(TrackCollisionDisplay.Classify(track, "EVENTS", null) == TrackCollisionRole.Trigger, "trigger role comes from WDB entity name, case-insensitive");
            assert(TrackCollisionDisplay.Classify(track, "checkpoints", null) == TrackCollisionRole.Checkpoint, "checkpoint world role survives missing material metadata");
            assert(TrackCollisionDisplay.Classify(track, "solid", new[] { "event" }, surfaces) == TrackCollisionRole.Collision, "explicit collision world retains its role");
            assert(TrackCollisionDisplay.Classify(track, "other", new[] { "event", "finish" }, surfaces) == TrackCollisionRole.Trigger, "event-only non-solid mesh falls back to trigger display");
            foreach (string[] materials in new[] { new[] { "door" }, new[] { "pass" }, new[] { "event", "door" }, new[] { "unknown" }, Array.Empty<string>() })
                assert(TrackCollisionDisplay.Classify(track, "other", materials, surfaces) == TrackCollisionRole.Collision, "solid, mixed, unknown and unbound geometry remain collision display");
            assert(TrackCollisionDisplay.Classify(track, "other", new[] { "event" }) == TrackCollisionRole.Collision, "missing surface metadata does not invent a trigger role");

            foreach (TrackCollisionRole role in Enum.GetValues<TrackCollisionRole>())
            {
                assert(!TrackCollisionDisplay.IsVisible(role, false, false, false), role + " hidden with all boxes off");
                assert(TrackCollisionDisplay.IsVisible(role, true, true, true), role + " visible with all boxes on");
                assert(TrackCollisionDisplay.IsVisible(role, true, false, false) == (role == TrackCollisionRole.Collision), role + " collision checkbox isolation");
                assert(TrackCollisionDisplay.IsVisible(role, false, true, false) == (role == TrackCollisionRole.Checkpoint), role + " checkpoint checkbox isolation");
                assert(TrackCollisionDisplay.IsVisible(role, false, false, true) == (role == TrackCollisionRole.Trigger), role + " trigger checkbox isolation");
            }
            string[] labels = { "17", "in", "4", "out", "good", "bad", "startfin" };
            var bindings = TrackCollisionDisplay.CheckpointBindings(TrackCollisionRole.Checkpoint, labels);
            assert(bindings.Count == 2 && bindings["17"] == 0 && bindings["4"] == 1, "CPB bindings follow material table order and exclude event names");
            assert(TrackCollisionDisplay.CheckpointBindings(TrackCollisionRole.Trigger, labels).Count == 0, "ordinary trigger labels cannot select CPB vectors");

            string[] paths = corpusRoot == null ? new[] { rabPath } : Directory.GetDirectories(corpusRoot, "RACEC*")
                .Select(dir => Path.Combine(dir, Path.GetFileName(dir) + ".RAB")).Where(File.Exists).OrderBy(path => path).ToArray();
            assert(paths.Length > 0, "collision display corpus has RAB files");
            foreach (string path in paths) CheckTrack(path, assert);
        }

        private static void CheckTrack(string path, Action<bool, string> assert)
        {
            string directory = Path.GetDirectoryName(path);
            RAB_Track track = new RAB(path).Track;
            WDB wdb = new WDB(Path.Combine(directory, Path.ChangeExtension(track.TriggerModelName, ".WDB")));
            TMB tmb = new TMB(Path.Combine(directory, Path.ChangeExtension(track.SurfaceFileName, ".TMB")));
            var surfaces = new Dictionary<string, TMB_Material>(tmb.Materials, StringComparer.OrdinalIgnoreCase);
            var roles = new List<TrackCollisionRole>();
            string name = Path.GetFileNameWithoutExtension(path);
            foreach (var entity in wdb.BVBModels)
            {
                BVB boundingVolume = new BVB(Path.Combine(directory, Path.ChangeExtension(wdb.BVBs[entity.Value.ModelRef], ".BVB")));
                TrackCollisionRole role = TrackCollisionDisplay.Classify(track, entity.Key, boundingVolume.Materials, surfaces);
                roles.Add(role);
                var bindings = TrackCollisionDisplay.CheckpointBindings(role, boundingVolume.Materials);
                if (role == TrackCollisionRole.Checkpoint)
                {
                    CPB cpb = new CPB(Path.Combine(directory, Path.ChangeExtension(track.CheckpointFileName, ".CPB")));
                    assert(bindings.Count == cpb.Checkpoints.Length, name + " numeric materials match CPB vectors");
                    assert(new[] { "in", "out", "good", "bad" }.All(label => !bindings.ContainsKey(label)), name + " auxiliary triggers have no CPB binding");
                }
            }
            assert(roles.Count(role => role == TrackCollisionRole.Checkpoint) == 1, name + " has one classified checkpoint world");
            assert(roles.Count(role => role == TrackCollisionRole.Trigger) == 1, name + " start/event Bounding Volume belongs to trigger display");
            assert(roles.Count(role => role == TrackCollisionRole.Collision) == roles.Count - 2, name + " physical and extra door/shortcut BVBs remain collision display");
        }
    }
}
