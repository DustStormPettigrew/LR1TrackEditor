using System;
using LibLR1;
using LR1Tools.Scene.Adapters;
using LR1Tools.Scene.Contracts;

namespace LR1TrackEditor
{
    public static class GameplaySoundRelationships
    {
        public static void Populate(TrackScene scene, EVB eventScript, SBK commonSounds, SBK ambientSounds, string sourcePath)
        {
            if (scene == null || eventScript == null) return;
            string ResolveSound(int soundId)
            {
                SBK bank = soundId < 1000 ? commonSounds : soundId >= 3000 ? ambientSounds : null;
                int index = soundId < 1000 ? soundId : soundId - 3000;
                return bank != null && index >= 0 && index < bank.Sounds.Count ? bank.Sounds[index] : null;
            }

            scene.SoundEmitters.Clear();
            foreach (TrackSoundEmitter sound in EVBAdapter.ToSoundEmitters(eventScript, ResolveSound))
            {
                sound.SourcePath = sourcePath ?? string.Empty;
                scene.SoundEmitters.Add(sound);
            }
            scene.ShortcutInteractions.Clear();
            scene.ShortcutInteractions.AddRange(ShortcutInteractionAdapter.ToInteractions(scene));
        }
    }
}
