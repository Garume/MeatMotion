using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using MeatMotion.Adapters;

namespace MeatMotion
{
#if UNITY_6000_7_OR_NEWER
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup] // The flags are settings. Tracked motions leave when their world is reset.
#endif
    public static class MotionDebugger
    {
        public static bool Enabled;
        public static bool EnableStackTrace;
        static readonly TrackingList tracked = new TrackingList();
        public static IReadOnlyList<TrackingState> Items => tracked;

        // A handle to a motion just created in slot, made without reading its node.
        internal static MotionHandle Scheduled(MotionWorld world, int slot, IMotionScheduler scheduler)
        {
            var handle = new MotionHandle(world, slot);
            if (Enabled) AddTracking(handle, scheduler);
            return handle;
        }

        internal static MotionHandle Scheduled(MotionNode node, IMotionScheduler scheduler)
        {
            var handle = new MotionHandle(node);
            if (Enabled) AddTracking(handle, scheduler);
            return handle;
        }

        public static void AddTracking(MotionHandle motionHandle, IMotionScheduler scheduler, int skipFrames = 3)
        {
            var node = motionHandle.RequireValid();
            if (!node.Active) throw new InvalidOperationException("Cannot track an inactive motion.");
            if (node.TrackingIndex >= 0) return;
            tracked.Add(node, scheduler, EnableStackTrace ? new StackTrace(skipFrames, true) : null);
        }

        public static void Clear() => tracked.Clear();

        internal static void Detach(MotionNode node) => tracked.Remove(node);

        // A record only needs managed callbacks and type metadata once a caller inspects it.
        // Capture the stack and the Editor flag at creation, even when inspection happens later.
        sealed class TrackingList : IReadOnlyList<TrackingState>
        {
            struct Entry
            {
                internal MotionNode Node;
                internal IMotionScheduler Scheduler;
                internal StackTrace Trace;
                internal bool CreatedOnEditor;
            }

            readonly List<Entry> slots = new List<Entry>();
            public int Count { get; private set; }

            public TrackingState this[int index]
            {
                get
                {
                    Compact();
                    var entry = slots[index];
                    var node = entry.Node;
                    if (node.Tracking != null) return node.Tracking;
                    var state = TrackingState.Create();
                    if (node.Data.State is ValueTrack track) track.Describe(state);
                    else if (node.Children != null) state.SetTypes<double, NoOptions, DoubleMotionAdapter>();
                    else state.SetTypes<float, NoOptions, FloatMotionAdapter>();
                    state.Handle = new MotionHandle(node);
                    state.Scheduler = entry.Scheduler;
                    state.StackTrace = entry.Trace;
                    state.CreatedOnEditor = entry.CreatedOnEditor;
                    state.OriginalOnCompleteCallback = node.OnComplete;
                    state.OriginalOnCancelCallback = node.OnCancel;
                    state.Owner = node;
                    return node.Tracking = state;
                }
            }

            internal void Add(MotionNode node, IMotionScheduler scheduler, StackTrace trace)
            {
                if (slots.Count > 32 && slots.Count - Count > Count) Compact();
                var entry = new Entry { Node = node, Scheduler = scheduler, Trace = trace };
#if UNITY_EDITOR
                entry.CreatedOnEditor = UnityEditor.EditorApplication.isPlaying;
#else
                entry.CreatedOnEditor = false;
#endif
                node.TrackingIndex = slots.Count;
                node.World.Hook(node);
                slots.Add(entry);
                Count++;
            }

            internal void Remove(MotionNode node)
            {
                var state = node.Tracking;
                if (state != null)
                {
                    node.OnComplete = state.OriginalOnCompleteCallback;
                    node.OnCancel = state.OriginalOnCancelCallback;
                    node.Tracking = null;
                    state.Owner = null;
                }
                slots[node.TrackingIndex] = default;
                node.TrackingIndex = -1;
                Count--;
                if (Count == 0) slots.Clear();
            }

            internal void Clear()
            {
                for (int i = slots.Count - 1; i >= 0 && Count > 0; i--)
                {
                    var node = slots[i].Node;
                    if (node != null) Remove(node);
                }
            }

            void Compact()
            {
                if (Count == slots.Count) return;
                int write = 0;
                for (int i = 0; i < slots.Count; i++)
                {
                    var entry = slots[i];
                    if (entry.Node == null) continue;
                    entry.Node.TrackingIndex = write;
                    slots[write++] = entry;
                }
                slots.RemoveRange(write, slots.Count - write);
            }

            public IEnumerator<TrackingState> GetEnumerator()
            {
                for (int i = 0; i < Count; i++) yield return this[i];
            }

            IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
        }

        public sealed class TrackingState
        {
            internal MotionNode Owner;
            public Type ValueType, OptionsType, AdapterType;
            public IMotionScheduler Scheduler;
            public MotionHandle Handle;
            public StackTrace StackTrace;
            public bool CreatedOnEditor;
            public Action OriginalOnCompleteCallback, OriginalOnCancelCallback;
            public readonly Action OnCompleteDelegate, OnCancelDelegate;

            TrackingState()
            {
                OnCompleteDelegate = () =>
                {
                    var owner = Owner;
                    ManagedMotionData.Invoke(OriginalOnCompleteCallback);
                    if (owner != null && Owner == owner && !owner.Preserved) Detach(owner);
                };
                OnCancelDelegate = () =>
                {
                    var callback = OriginalOnCancelCallback;
                    if (Owner != null) Detach(Owner);
                    ManagedMotionData.Invoke(callback);
                };
            }

            public static TrackingState Create() => new TrackingState();

            internal void SetTypes<TValue, TOptions, TAdapter>()
            {
                ValueType = typeof(TValue);
                OptionsType = typeof(TOptions);
                AdapterType = typeof(TAdapter);
            }

        }
    }
}
