using LibLR1;
using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;

namespace LR1TrackEditor.Scene.Tests.Desktop
{
    internal static class LoadingThreadChecks
    {
        public static void Run()
        {
            int owner = Environment.CurrentManagedThreadId;
            using var dispatcher = new GameThreadDispatcher();
            var order = new List<int>();
            Task first = null, second = null;
            Task.Run(() =>
            {
                first = dispatcher.InvokeAsync(() =>
                {
                    Check(Environment.CurrentManagedThreadId == owner, "scene mutation executes on render owner");
                    order.Add(1);
                });
                second = dispatcher.InvokeAsync(() => order.Add(2));
            }).GetAwaiter().GetResult();
            Check(order.Count == 0 && !first.IsCompleted && !second.IsCompleted,
                "background load cannot mutate the scene while the current frame is being read");
            dispatcher.RunPending();
            first.GetAwaiter().GetResult();
            second.GetAwaiter().GetResult();
            Check(order.Count == 2 && order[0] == 1 && order[1] == 2, "queued scene work completes in request order");
            dispatcher.InvokeAsync(() => order.Add(3)).GetAwaiter().GetResult();
            Check(order.Count == 3, "nested render-thread refresh executes without waiting for another frame");

            Task failed = null, following = null;
            Task.Run(() =>
            {
                failed = dispatcher.InvokeAsync(() => throw new InvalidOperationException("load-failure-marker"));
                following = dispatcher.InvokeAsync(() => order.Add(4));
            }).GetAwaiter().GetResult();
            dispatcher.RunPending();
            try
            {
                failed.GetAwaiter().GetResult();
                throw new Exception("A failed load was reported as successful");
            }
            catch (InvalidOperationException ex)
            {
                Check(ex.Message == "load-failure-marker", "load errors return to the awaiting UI caller");
            }
            following.GetAwaiter().GetResult();
            Check(order.Count == 4, "a failed load does not stop later render-thread work");
            try
            {
                Task.Run(dispatcher.RunPending).GetAwaiter().GetResult();
                throw new Exception("A background thread drained rendering work");
            }
            catch (InvalidOperationException) { }

            var stopping = new GameThreadDispatcher();
            bool ranAfterShutdown = false;
            Task pending = null;
            Task.Run(() => { pending = stopping.InvokeAsync(() => ranAfterShutdown = true); }).GetAwaiter().GetResult();
            stopping.Dispose();
            CheckDisposed(pending);
            CheckDisposed(stopping.InvokeAsync(() => ranAfterShutdown = true));
            stopping.RunPending();
            Check(!ranAfterShutdown, "shutdown rejects queued GPU work and unblocks awaiting callers");

            TestSceneSnapshots();
            Console.WriteLine("ok - render-thread loading, failure recovery, shutdown and stable scene snapshots");
        }

        private static void TestSceneSnapshots()
        {
            var game = (GameView)RuntimeHelpers.GetUninitializedObject(typeof(GameView));
            game.extraWdbScenes = new List<WDB>();
            var previousObjects = new List<SceneObjectEntry> { new(), new() };
            game.sceneObjects = previousObjects;
            using var objects = previousObjects.GetEnumerator();
            objects.MoveNext();
            game.RebuildSceneObjects();
            Check(objects.MoveNext() && previousObjects.Count == 2 && game.sceneObjects.Count == 0,
                "scene rebuild publishes a new list without invalidating an existing reader");

            var previousAnimations = new List<AnimatedObjectEntry> { new(), new() };
            game.animatedObjects = previousAnimations;
            game.animatedObjectPlaybacks = new Dictionary<string, AnimatedObjectPlayback>();
            using var animations = previousAnimations.GetEnumerator();
            animations.MoveNext();
            game.RebuildAnimatedObjects();
            Check(animations.MoveNext() && previousAnimations.Count == 2 && game.animatedObjects.Count == 0,
                "animation rebuild leaves existing UI snapshots stable");
        }

        private static void CheckDisposed(Task task)
        {
            try
            {
                task.GetAwaiter().GetResult();
                throw new Exception("Shutdown did not reject a load");
            }
            catch (ObjectDisposedException) { }
        }

        private static void Check(bool condition, string message)
        {
            if (!condition) throw new Exception(message);
        }
    }
}
