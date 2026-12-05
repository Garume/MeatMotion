// Unity 6.7 reports DEVELOPMENT_BUILD even in a branch it does not compile. Earlier versions
// have no other symbol for a development build, so only this guard is exempt.
#pragma warning disable UAC0009
#if UNITY_7000_0_OR_NEWER
#if UNITY_ENABLE_CHECKS || UNITY_EDITOR
#define MEATMOTION_DEBUG_NAMES
#endif
#elif DEVELOPMENT_BUILD || UNITY_EDITOR
#define MEATMOTION_DEBUG_NAMES
#endif
#pragma warning restore UAC0009
using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace MeatMotion
{
    public enum LinkBehavior { CancelOnDestroy, CancelOnDisable, CompleteOnDisable }
    public enum DisposeBehavior { Cancel, Complete }
    public enum CancelBehavior : byte { None, Cancel, Complete }

    public sealed class CompositeMotionHandle : ICollection<MotionHandle>
    {
        readonly List<MotionHandle> handles;
        public CompositeMotionHandle() : this(0) { }
        public CompositeMotionHandle(int capacity) => handles = new List<MotionHandle>(capacity);
        public int Count => handles.Count;
        public bool IsReadOnly => false;
        public void Add(MotionHandle handle) => handles.Add(handle);
        public void Clear() => handles.Clear();
        public bool Contains(MotionHandle item) => handles.Contains(item);
        public void CopyTo(MotionHandle[] array, int arrayIndex) => handles.CopyTo(array, arrayIndex);
        public bool Remove(MotionHandle item) => handles.Remove(item);
        public List<MotionHandle>.Enumerator GetEnumerator() => handles.GetEnumerator();
        IEnumerator<MotionHandle> IEnumerable<MotionHandle>.GetEnumerator() => GetEnumerator();
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
        public void Complete() => Drain(true);
        public void Cancel() => Drain(false);

        void Drain(bool complete)
        {
            if (handles.Count == 0) return;
            // Keep callback edits to the collection independent of the current batch.
            var pending = handles.ToArray();
            handles.Clear();
            int index = 0;
            try
            {
                for (; index < pending.Length; index++)
                {
                    var handle = pending[index];
                    if (!handle.IsActive()) continue;
                    if (complete) handle.Complete();
                    else handle.Cancel();
                }
            }
            catch
            {
                // Keep the failed and unprocessed entries available for a later Cancel.
                handles.InsertRange(0, new ArraySegment<MotionHandle>(pending, index, pending.Length - index));
                throw;
            }
        }
    }

    public static class MotionHandleExtensions
    {
        public static bool IsValid(this MotionHandle handle) => handle.Node != null;
        public static bool IsActive(this MotionHandle handle) => handle.IsActive();
        public static bool IsPlaying(this MotionHandle handle) => handle.IsPlaying();
        public static MotionHandle Preserve(this MotionHandle handle) => handle.Preserve();
        public static void Complete(this MotionHandle handle) => handle.Complete();
        public static bool TryComplete(this MotionHandle handle) => handle.TryComplete();
        public static void Cancel(this MotionHandle handle) => handle.Cancel();
        public static bool TryCancel(this MotionHandle handle) => handle.TryCancel();
        public static string GetDebugName(this MotionHandle handle)
        {
#if MEATMOTION_DEBUG_NAMES
            return handle.RequireValid().DebugName ?? handle.ToString();
#else
            return handle.ToString();
#endif
        }

        public static MotionHandle AddTo(this MotionHandle handle, CompositeMotionHandle compositeMotionHandle)
        {
            compositeMotionHandle.Add(handle);
            return handle;
        }

        public static MotionHandle AddTo(this MotionHandle handle, GameObject target) => handle.AddTo(target, LinkBehavior.CancelOnDestroy);
        public static MotionHandle AddTo(this MotionHandle handle, Component target) => handle.AddTo(target.gameObject);
        public static MotionHandle AddTo(this MotionHandle handle, Component target, LinkBehavior linkBehaviour) => handle.AddTo(target.gameObject, linkBehaviour);
        public static MotionHandle AddTo(this MotionHandle handle, GameObject target, LinkBehavior linkBehaviour)
        {
            if (!target.TryGetComponent<MotionHandleLinker>(out var linker)) linker = target.AddComponent<MotionHandleLinker>();
            linker.Register(handle, linkBehaviour);
            return handle;
        }
        public static MotionHandle AddTo(this MotionHandle handle, MonoBehaviour target)
        {
            if (handle.Node is { Active: true } node)
                new ComponentLink(handle).Register(node, target.destroyCancellationToken);
            return handle;
        }

        sealed class ComponentLink : MotionObserver
        {
            readonly MotionHandle handle;
            CancellationTokenRegistration registration;
            internal ComponentLink(MotionHandle handle) => this.handle = handle;
            internal void Register(MotionNode node, CancellationToken token)
            {
                Attach(node);
                registration = token.Register(static x => ((ComponentLink)x).handle.TryCancel(), this);
                if (!handle.IsActive()) registration.Dispose();
            }
            protected override void Signal(bool completed)
            {
                if (handle.Node is { Active: true } node) Attach(node);
                else registration.Dispose();
            }
            protected override void OnReset() => registration.Dispose();
        }

        sealed class MotionDisposable : IDisposable
        {
            internal MotionHandle Handle;
            internal DisposeBehavior Behavior;
            public void Dispose()
            {
                if (Behavior == DisposeBehavior.Complete) Handle.TryComplete();
                else if (Behavior == DisposeBehavior.Cancel) Handle.TryCancel();
            }
        }
        public static IDisposable ToDisposable(this MotionHandle handle, DisposeBehavior disposeBehavior = DisposeBehavior.Cancel)
            => new MotionDisposable { Handle = handle, Behavior = disposeBehavior };
        public static IEnumerator ToYieldInstruction(this MotionHandle handle)
        {
            while (handle.IsActive()) yield return null;
        }
        public static MotionAwaiter GetAwaiter(this MotionHandle handle) => new MotionAwaiter(handle);

        public static ValueTask ToValueTask(this MotionHandle handle, CancellationToken cancellationToken = default)
            => handle.ToValueTask(CancelBehavior.Cancel, true, cancellationToken);
        public static ValueTask ToValueTask(this MotionHandle handle, CancelBehavior cancelBehavior, CancellationToken cancellationToken = default)
            => handle.ToValueTask(cancelBehavior, true, cancellationToken);
        public static ValueTask ToValueTask(this MotionHandle handle, CancelBehavior cancelBehavior, bool cancelAwaitOnMotionCanceled, CancellationToken cancellationToken = default)
        {
            var node = handle.Node;
            if (node?.Active != true) return default;
            if (!cancellationToken.CanBeCanceled) return TokenlessValueWait.Create(node, cancelAwaitOnMotionCanceled);
            var wait = new MotionWait();
            var result = wait.ValueTask;
            wait.Start(handle, cancelBehavior, cancelAwaitOnMotionCanceled, cancellationToken);
            return result;
        }

        public static Awaitable ToAwaitable(this MotionHandle handle, CancellationToken cancellationToken = default)
            => handle.ToAwaitable(CancelBehavior.Cancel, true, cancellationToken);
        public static Awaitable ToAwaitable(this MotionHandle handle, CancelBehavior cancelBehavior, CancellationToken cancellationToken = default)
            => handle.ToAwaitable(cancelBehavior, true, cancellationToken);
        public static Awaitable ToAwaitable(this MotionHandle handle, CancelBehavior cancelBehavior, bool cancelAwaitOnMotionCanceled, CancellationToken cancellationToken = default)
        {
            var source = new AwaitableCompletionSource();
            var result = source.Awaitable;
            if (handle.IsActive()) new MotionWait(source).Start(handle, cancelBehavior, cancelAwaitOnMotionCanceled, cancellationToken);
            else source.SetResult();
            return result;
        }
    }
}
