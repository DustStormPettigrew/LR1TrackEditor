using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using LR1Tools.Scene.Contracts;

namespace LR1TrackEditor.Scene
{
    public interface ITrackEditCommand
    {
        string Description { get; }
        void Execute();
        void Undo();
    }

    public interface ITrackAssetEditCommand : ITrackEditCommand
    {
        IReadOnlyList<string> AssetKeys { get; }
    }

    public sealed class TrackEditHistory
    {
        private readonly List<(long Id, ITrackEditCommand Command)> m_commands = new List<(long, ITrackEditCommand)>();
        private readonly Dictionary<string, long> m_savedAssetRevisions = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        private int m_position;
        private long m_nextId = 1;
        private long m_savedUnscopedRevision;

        public bool IsDirty => GetDirtyAssetKeys().Count > 0 || CurrentUnscopedRevision != m_savedUnscopedRevision;
        public bool CanUndo => m_position > 0;
        public bool CanRedo => m_position < m_commands.Count;
        private long CurrentUnscopedRevision
        {
            get
            {
                for (int index = m_position - 1; index >= 0; index--)
                {
                    if (m_commands[index].Command is not ITrackAssetEditCommand assetCommand || assetCommand.AssetKeys.Count == 0)
                        return m_commands[index].Id;
                }
                return 0;
            }
        }

        public void Execute(ITrackEditCommand command)
        {
            if (command == null) throw new ArgumentNullException(nameof(command));
            command.Execute();
            RecordApplied(command);
        }

        public void RecordApplied(ITrackEditCommand command)
        {
            if (command == null) throw new ArgumentNullException(nameof(command));
            if (m_position < m_commands.Count)
                m_commands.RemoveRange(m_position, m_commands.Count - m_position);
            if (command is ITrackAssetEditCommand assetCommand)
            {
                foreach (string key in assetCommand.AssetKeys)
                    m_savedAssetRevisions.TryAdd(key, 0);
            }
            m_commands.Add((m_nextId++, command));
            m_position++;
        }

        public bool Undo()
        {
            if (!CanUndo) return false;
            ITrackEditCommand command = m_commands[m_position - 1].Command;
            command.Undo();
            m_position--;
            return true;
        }

        public bool Redo()
        {
            if (!CanRedo) return false;
            ITrackEditCommand command = m_commands[m_position].Command;
            command.Execute();
            m_position++;
            return true;
        }

        public IReadOnlyList<string> GetDirtyAssetKeys()
        {
            List<string> dirty = new List<string>();
            foreach (KeyValuePair<string, long> saved in m_savedAssetRevisions)
            {
                if (AssetRevision(saved.Key) != saved.Value)
                    dirty.Add(saved.Key);
            }
            return dirty;
        }

        public void MarkAssetSaved(string assetKey)
        {
            if (string.IsNullOrWhiteSpace(assetKey)) throw new ArgumentException("An asset key is required.", nameof(assetKey));
            m_savedAssetRevisions[assetKey] = AssetRevision(assetKey);
        }

        public void ForgetAssetKeys(IEnumerable<string> assetKeys)
        {
            HashSet<string> keys = new HashSet<string>(assetKeys, StringComparer.OrdinalIgnoreCase);
            for (int index = m_commands.Count - 1; index >= 0; index--)
            {
                if (m_commands[index].Command is not ITrackAssetEditCommand assetCommand ||
                    !assetCommand.AssetKeys.Any(keys.Contains)) continue;
                m_commands.RemoveAt(index);
                if (index < m_position) m_position--;
            }
            foreach (string key in keys) m_savedAssetRevisions.Remove(key);
        }

        private long AssetRevision(string assetKey)
        {
            for (int index = m_position - 1; index >= 0; index--)
            {
                if (m_commands[index].Command is ITrackAssetEditCommand assetCommand &&
                    assetCommand.AssetKeys.Contains(assetKey, StringComparer.OrdinalIgnoreCase))
                    return m_commands[index].Id;
            }
            return 0;
        }

        public void MarkSaved()
        {
            m_savedUnscopedRevision = CurrentUnscopedRevision;
            foreach (string key in new List<string>(m_savedAssetRevisions.Keys))
                MarkAssetSaved(key);
        }

        public void Reset()
        {
            m_commands.Clear();
            m_position = 0;
            m_savedUnscopedRevision = 0;
            m_savedAssetRevisions.Clear();
        }
    }

    public sealed class MoveTrackObjectCommand : ITrackEditCommand
    {
        private readonly TrackObject m_object;
        private readonly Vector3 m_before;
        private readonly Vector3 m_after;

        public string Description { get; }

        public MoveTrackObjectCommand(TrackObject trackObject, Vector3 destination, string description = null)
        {
            m_object = trackObject ?? throw new ArgumentNullException(nameof(trackObject));
            m_before = trackObject.Transform.Position;
            m_after = destination;
            Description = description ?? "Move " + trackObject.Name;
        }

        public void Execute() => m_object.Transform.Position = m_after;
        public void Undo() => m_object.Transform.Position = m_before;
    }

    public sealed class DelegateTrackEditCommand : ITrackAssetEditCommand
    {
        private readonly Action m_execute;
        private readonly Action m_undo;
        public string Description { get; }
        public IReadOnlyList<string> AssetKeys { get; }

        public DelegateTrackEditCommand(string description, Action execute, Action undo, IEnumerable<string> assetKeys = null)
        {
            Description = string.IsNullOrWhiteSpace(description) ? "Track edit" : description;
            m_execute = execute ?? throw new ArgumentNullException(nameof(execute));
            m_undo = undo ?? throw new ArgumentNullException(nameof(undo));
            AssetKeys = assetKeys == null ? Array.Empty<string>() : new List<string>(assetKeys);
        }

        public void Execute() => m_execute();
        public void Undo() => m_undo();
    }
}
