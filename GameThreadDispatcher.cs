using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace LR1TrackEditor
{
    // Scene replacement and GPU resource work run between frames on the owning thread.
    public sealed class GameThreadDispatcher : IDisposable
    {
        private readonly int m_ownerThread = Environment.CurrentManagedThreadId;
        private readonly object m_gate = new object();
        private readonly Queue<(Action Action, TaskCompletionSource Completion)> m_pending = new();
        private bool m_disposed;

        public Task InvokeAsync(Action action)
        {
            ArgumentNullException.ThrowIfNull(action);
            var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            lock (m_gate)
            {
                if (m_disposed)
                    return Task.FromException(new ObjectDisposedException(nameof(GameThreadDispatcher)));
                if (Environment.CurrentManagedThreadId != m_ownerThread)
                {
                    m_pending.Enqueue((action, completion));
                    return completion.Task;
                }
            }
            Execute(action, completion);
            return completion.Task;
        }

        public void RunPending()
        {
            if (Environment.CurrentManagedThreadId != m_ownerThread)
                throw new InvalidOperationException("Game work must execute on the rendering thread.");
            while (true)
            {
                (Action Action, TaskCompletionSource Completion) work;
                lock (m_gate)
                {
                    if (m_disposed || m_pending.Count == 0)
                        return;
                    work = m_pending.Dequeue();
                }
                Execute(work.Action, work.Completion);
            }
        }

        private static void Execute(Action action, TaskCompletionSource completion)
        {
            try
            {
                action();
                completion.SetResult();
            }
            catch (Exception ex)
            {
                completion.SetException(ex);
            }
        }

        public void Dispose()
        {
            lock (m_gate)
            {
                m_disposed = true;
                while (m_pending.Count > 0)
                    m_pending.Dequeue().Completion.SetException(new ObjectDisposedException(nameof(GameThreadDispatcher)));
            }
        }
    }
}
