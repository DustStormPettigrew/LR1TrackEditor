using System;
using System.Collections.Generic;
using System.Linq;
using LibLR1;

namespace LR1TrackEditor
{
    /// <summary>
    /// Track Editor view over LibLR1's canonical SKB document. This class contains
    /// no token grammar and delegates all native serialization to LibLR1.SKB.
    /// </summary>
    public sealed class SkyboxView
    {
        public LibLR1.SKB Source { get; }

        public SkyboxView(string path)
        {
            Source = new LibLR1.SKB(path);
        }

        public IReadOnlyList<string> StateNames =>
            (Source.States ?? Array.Empty<Dictionary<string, SKB_Gradient>>())
                .Where(set => set != null)
                .SelectMany(set => set.Keys)
                .ToArray();

        public string InitialState
        {
            get => Source.InitialState;
            set => Source.InitialState = value;
        }

        public float? HeightOffset
        {
            get => Source.HeightOffset;
            set => Source.HeightOffset = value;
        }

        public SKB_Gradient GetState(string name)
        {
            foreach (Dictionary<string, SKB_Gradient> set in Source.States ?? Array.Empty<Dictionary<string, SKB_Gradient>>())
            {
                if (set != null && name != null && set.TryGetValue(name, out SKB_Gradient value))
                    return value;
            }
            throw new KeyNotFoundException("SKB state was not found: " + name);
        }

        public void SetState(string name, SKB_Gradient value)
        {
            foreach (Dictionary<string, SKB_Gradient> set in Source.States ?? Array.Empty<Dictionary<string, SKB_Gradient>>())
            {
                if (set != null && name != null && set.ContainsKey(name))
                {
                    set[name] = value;
                    return;
                }
            }
            throw new KeyNotFoundException("SKB state was not found: " + name);
        }

        public void Save(string path) => Source.Save(path);
    }
}
