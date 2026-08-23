using System;
using System.Collections.Generic;
using System.Numerics;
using LR1Tools.Contracts;

namespace LR1TrackEditor.Scene
{
    public interface ITrackEditCommand
    {
        string Description { get; }
        void Execute();
        void Undo();
    }

    public sealed class TrackEditHistory
    {
        private readonly List<ITrackEditCommand> m_commands = new List<ITrackEditCommand>();
        private int m_position;
        private int m_savedPosition;

        public bool IsDirty => m_position != m_savedPosition;
        public bool CanUndo => m_position > 0;
        public bool CanRedo => m_position < m_commands.Count;

        public void Execute(ITrackEditCommand command)
        {
            if (command == null) throw new ArgumentNullException(nameof(command));
            if (m_position < m_commands.Count)
                m_commands.RemoveRange(m_position, m_commands.Count - m_position);
            command.Execute();
            m_commands.Add(command);
            m_position++;
        }

        public bool Undo()
        {
            if (!CanUndo) return false;
            m_commands[--m_position].Undo();
            return true;
        }

        public bool Redo()
        {
            if (!CanRedo) return false;
            m_commands[m_position++].Execute();
            return true;
        }

        public void MarkSaved() => m_savedPosition = m_position;

        public void Reset()
        {
            m_commands.Clear();
            m_position = 0;
            m_savedPosition = 0;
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

    public sealed class DelegateTrackEditCommand : ITrackEditCommand
    {
        private readonly Action m_execute;
        private readonly Action m_undo;
        public string Description { get; }

        public DelegateTrackEditCommand(string description, Action execute, Action undo)
        {
            Description = string.IsNullOrWhiteSpace(description) ? "Track edit" : description;
            m_execute = execute ?? throw new ArgumentNullException(nameof(execute));
            m_undo = undo ?? throw new ArgumentNullException(nameof(undo));
        }

        public void Execute() => m_execute();
        public void Undo() => m_undo();
    }
}
