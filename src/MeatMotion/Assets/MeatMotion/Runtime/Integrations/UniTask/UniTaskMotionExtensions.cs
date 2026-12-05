using System;
using System.Threading;
using Cysharp.Threading.Tasks;

namespace MeatMotion
{
    public static class UniTaskMotionExtensions
    {
        public static UniTask ToUniTask(this MotionHandle handle, CancellationToken cancellationToken = default)
            => ToUniTask(handle, CancelBehavior.Cancel, true, cancellationToken);

        public static UniTask ToUniTask(this MotionHandle handle, CancelBehavior cancelBehavior, CancellationToken cancellationToken = default)
            => ToUniTask(handle, cancelBehavior, true, cancellationToken);

        public static UniTask ToUniTask(this MotionHandle handle, CancelBehavior cancelBehavior, bool cancelAwaitOnMotionCanceled, CancellationToken cancellationToken = default)
        {
            var node = handle.Node;
            if (node?.Active != true) return UniTask.CompletedTask;
            return Wait.Create(node, handle, cancelBehavior, cancelAwaitOnMotionCanceled, cancellationToken);
        }

#if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup] // A pool of finished waits.
#endif
        sealed class Wait : MotionObserver, IUniTaskSource
        {
            [ThreadStatic] static Wait pool;
            Wait next;
            UniTaskCompletionSourceCore<AsyncUnit> core;
            bool linked;
            readonly Action<bool, CancellationToken> finish;

            Wait() => finish = FinishWait;

            internal static UniTask Create(MotionNode node, MotionHandle handle, CancelBehavior behavior, bool linked, CancellationToken token)
            {
                var source = pool ?? new Wait();
                pool = source.next;
                source.next = null;
                source.linked = linked;
                var task = new UniTask(source, source.core.Version);
                if (token.CanBeCanceled) new MotionWait(source.finish).Start(handle, behavior, linked, token);
                else source.Attach(node);
                return task;
            }

            protected override void Signal(bool completed) => FinishWait(!completed && linked, default);

            void FinishWait(bool canceled, CancellationToken token)
            {
                if (canceled) core.TrySetCanceled(token);
                else core.TrySetResult(AsyncUnit.Default);
            }

            public UniTaskStatus GetStatus(short token) => core.GetStatus(token);
            public UniTaskStatus UnsafeGetStatus() => core.UnsafeGetStatus();
            public void OnCompleted(Action<object> continuation, object state, short token) => core.OnCompleted(continuation, state, token);

            public void GetResult(short token)
            {
                if (core.GetStatus(token) == UniTaskStatus.Pending) throw new InvalidOperationException("Motion is still active.");
                try { core.GetResult(token); }
                finally
                {
                    core.Reset();
                    next = pool;
                    pool = this;
                }
            }
        }

        public static MotionHandle BindToAsyncReactiveProperty(this FloatMotionBuilder builder, AsyncReactiveProperty<float> reactiveProperty)
            => builder.AsMotionBuilder().BindToAsyncReactiveProperty(reactiveProperty);

        public static MotionHandle BindToAsyncReactiveProperty<TValue, TOptions, TAdapter>(this MotionBuilder<TValue, TOptions, TAdapter> builder, AsyncReactiveProperty<TValue> reactiveProperty)
            where TValue : unmanaged where TOptions : unmanaged, IMotionOptions where TAdapter : unmanaged, IMotionAdapter<TValue, TOptions>
            => builder.Bind(reactiveProperty ?? throw new ArgumentNullException(nameof(reactiveProperty)), static (v, property) => property.Value = v);
    }
}
