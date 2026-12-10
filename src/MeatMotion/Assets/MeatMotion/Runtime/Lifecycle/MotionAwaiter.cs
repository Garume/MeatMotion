using System;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using System.Threading.Tasks.Sources;
using UnityEngine;

namespace MeatMotion
{
    public readonly struct MotionAwaiter : ICriticalNotifyCompletion
    {
        readonly MotionHandle handle;
        public MotionAwaiter(MotionHandle handle) => this.handle = handle;
        public MotionAwaiter GetAwaiter() => this;
        public bool IsCompleted => !handle.IsActive();
        public void GetResult() { }
        public void OnCompleted(Action continuation) => UnsafeOnCompleted(continuation);
        public void UnsafeOnCompleted(Action continuation)
        {
            if (continuation == null) return;
            var world = MotionWorld.ActiveWorld(handle);
            if (world == null)
            {
                continuation();
                return;
            }
            // The first await goes to the world (MotionWorld.Awaits) without making a node.
            int slot = handle.Index;
            var node = world.NodeOrNull(slot);
            if ((node == null || node.Observers == null) && MotionWorld.CallbackOf(world.Awaits, slot) == null)
            {
                world.HookCallbacks(slot);
                world.SetCallback(ref world.Awaits, slot, continuation);
            }
            else Continuation.Attach(world.NodeAt(slot), continuation);
        }

        // One per await, taken from a pool: a game that awaits many short tweens would otherwise
        // allocate an object for each.
#if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup] // A pool of finished continuations.
#endif
        sealed class Continuation : MotionObserver
        {
            [ThreadStatic] static Continuation pool;
            Continuation nextFree;
            Action action;

            internal static void Attach(MotionNode node, Action action)
            {
                var continuation = pool ?? new Continuation();
                pool = continuation.nextFree;
                continuation.nextFree = null;
                continuation.action = action;
                continuation.Attach(node);
            }

            // The observer is detached when this runs, so it goes back to the pool before the
            // continuation runs and may await again.
            protected override void Signal(bool completed)
            {
                var run = action;
                Release();
                run();
            }

            protected override void OnReset() => Release();

            void Release()
            {
                action = null;
                nextFree = pool;
                pool = this;
            }
        }
    }

    // Observers are one-shot. Detaching a whole generation before user code allows
    // a preserved motion to rewind and acquire fresh waiters inside its callback.
    internal abstract class MotionObserver
    {
        MotionNode owner;
        MotionObserver previous, next;

        internal void Attach(MotionNode node)
        {
            owner = node;
            node.World.HookCallbacks(node.Slot);
            previous = node.LastObserver;
            if (previous == null) node.Observers = this;
            else previous.next = this;
            node.LastObserver = this;
        }

        protected void Unlink()
        {
            if (owner == null) return;
            if (previous == null) owner.Observers = next;
            else previous.next = next;
            if (next == null) owner.LastObserver = previous;
            else next.previous = previous;
            owner = null;
            previous = next = null;
        }

        internal static MotionObserver Detach(MotionNode node)
        {
            var first = node.Observers;
            node.Observers = node.LastObserver = null;
            for (var o = first; o != null; o = o.next) { o.owner = null; o.previous = null; }
            return first;
        }

        internal static void Finish(MotionObserver first, bool completed)
        {
            while (first != null)
            {
                var current = first;
                first = current.next;
                current.next = null;
                try { current.Signal(completed); }
                catch (Exception ex) { MotionDispatcher.Report(ex); }
            }
        }

        internal static void Forget(MotionNode node)
        {
            var current = Detach(node);
            while (current != null)
            {
                var next = current.next;
                current.next = null;
                current.OnReset();
                current = next;
            }
        }
        protected virtual void OnReset() { }
        protected abstract void Signal(bool completed);
    }

    // Most animation waits have no external token. A consumed source can be used
    // again without allocating a Task, registration, or callback delegate.
#if UNITY_6000_7_OR_NEWER
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup] // A pool of finished waits.
#endif
    internal sealed class TokenlessValueWait : MotionObserver, IValueTaskSource
    {
        [ThreadStatic] static TokenlessValueWait pool;
        TokenlessValueWait nextFree;
        ManualResetValueTaskSourceCore<bool> source;
        bool linkCancellation;

        internal static ValueTask Create(MotionNode node, bool linked)
        {
            var wait = pool ?? new TokenlessValueWait();
            pool = wait.nextFree;
            wait.nextFree = null;
            wait.linkCancellation = linked;
            wait.Attach(node);
            return new ValueTask(wait, wait.source.Version);
        }

        protected override void Signal(bool completed)
        {
            if (completed || !linkCancellation) source.SetResult(true);
            else source.SetException(new OperationCanceledException());
        }

        public ValueTaskSourceStatus GetStatus(short token) => source.GetStatus(token);
        public void OnCompleted(Action<object> continuation, object state, short token, ValueTaskSourceOnCompletedFlags flags)
            => source.OnCompleted(continuation, state, token, flags);
        public void GetResult(short token)
        {
            if (source.GetStatus(token) == ValueTaskSourceStatus.Pending) throw new InvalidOperationException("Motion is still active.");
            try { source.GetResult(token); }
            finally
            {
                source.Reset();
                nextFree = pool;
                pool = this;
            }
        }
    }

    internal sealed class MotionWait : MotionObserver
    {
        readonly TaskCompletionSource<bool> task;
        readonly AwaitableCompletionSource unity;
        readonly Action<bool, CancellationToken> complete;
        CancellationTokenRegistration registration;
        SynchronizationContext context;
        int thread;
        MotionHandle handle;
        CancellationToken token;
        CancelBehavior behavior;
        bool linkCancellation, finished;
        internal MotionWait() => task = new TaskCompletionSource<bool>();
        internal MotionWait(Action<bool, CancellationToken> complete) => this.complete = complete;
        internal MotionWait(AwaitableCompletionSource source) => unity = source;
        internal ValueTask ValueTask => new ValueTask(task.Task);

        internal void Start(MotionHandle motion, CancelBehavior cancelBehavior, bool linked, CancellationToken cancellationToken)
        {
            handle = motion;
            behavior = cancelBehavior;
            linkCancellation = linked;
            token = cancellationToken;
            Attach(handle.RequireValid());
            if (!token.CanBeCanceled) return;
            context = SynchronizationContext.Current;
            thread = Environment.CurrentManagedThreadId;
            registration = token.Register(static state => ((MotionWait)state).TokenCanceled(), this);
            if (finished) registration.Dispose(); // Register can invoke synchronously.
        }

        void TokenCanceled()
        {
            if (thread != Environment.CurrentManagedThreadId && context != null)
                context.Post(static state => ((MotionWait)state).CancelFromToken(), this);
            else CancelFromToken();
        }

        void CancelFromToken()
        {
            if (finished) return;
            Unlink();
            try
            {
                if (behavior == CancelBehavior.Cancel) handle.TryCancel();
                else if (behavior == CancelBehavior.Complete) handle.TryComplete();
            }
            finally { Resolve(true); }
        }

        protected override void OnReset()
        {
            // Dispatcher.Reset discards callbacks, including await continuations.
            finished = true;
            registration.Dispose();
        }

        protected override void Signal(bool completed) => Resolve(token.IsCancellationRequested || (!completed && linkCancellation));
        void Resolve(bool canceled)
        {
            if (finished) return;
            finished = true;
            registration.Dispose();
            if (complete != null) complete(canceled, token);
            else if (unity != null)
            {
                if (canceled) unity.SetCanceled();
                else unity.SetResult();
            }
            else if (canceled) task.TrySetCanceled(token);
            else task.TrySetResult(true);
        }
    }
}
