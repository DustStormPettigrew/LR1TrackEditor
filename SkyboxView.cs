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
            (Source.StateEntries ?? Array.Empty<SKB_State>())
                .Where(state => state != null)
                .Select(state => state.Name)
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
            SKB_State state = FindState(name);
            if (state.Keyframes == null || state.Keyframes.Length == 0)
                throw new InvalidOperationException("SKB state has no keyframes: " + name);
            return state.Keyframes[0];
        }

        public void SetState(string name, SKB_Gradient value)
        {
            SKB_State state = FindState(name);
            if (state.Keyframes == null || state.Keyframes.Length == 0)
                throw new InvalidOperationException("SKB state has no keyframes: " + name);
            state.Keyframes[0] = value ?? throw new ArgumentNullException(nameof(value));
        }

        private SKB_State FindState(string name) =>
            (Source.StateEntries ?? Array.Empty<SKB_State>())
                .FirstOrDefault(state => state != null && string.Equals(state.Name, name, StringComparison.Ordinal))
            ?? throw new System.Collections.Generic.KeyNotFoundException("SKB state was not found: " + name);

        public void Save(string path) => Source.Save(path);
    }
}
