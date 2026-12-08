using System;
using System.Collections.Generic;
using MeatMotion.Adapters;

namespace MeatMotion
{
    public struct MotionSequenceBuilder : IDisposable
    {
        sealed class State
        {
            internal MotionWorld World;
            internal readonly bool LitLifecycle;
            internal List<SequenceItem> Items = new();
            internal double Tail, LastStart, Duration;
            internal bool Scheduling;
            internal State(MotionWorld world, bool litLifecycle) { World = world; LitLifecycle = litLifecycle; }
        }

        readonly State state;
        internal MotionSequenceBuilder(MotionWorld scheduler, bool litLifecycle = false)
            => state = new State(scheduler, litLifecycle);

        public readonly MotionSequenceBuilder Append(MotionHandle handle)
        {
            CheckOpen();
            var node = Add(state.Tail, handle);
            state.LastStart = state.Tail;
            state.Tail += node.Duration;
            return this;
        }

        public readonly MotionSequenceBuilder AppendInterval(float interval)
        {
            CheckOpen();
            if (!state.LitLifecycle) MotionWorld.CheckTime(interval, nameof(interval));
            state.LastStart = state.Tail;
            state.Tail += interval;
            state.Duration = Math.Max(state.Duration, state.Tail);
            return this;
        }

        public readonly MotionSequenceBuilder Join(MotionHandle handle)
        {
            CheckOpen();
            Add(state.LastStart, handle);
            return this;
        }

        public readonly MotionSequenceBuilder Insert(float position, MotionHandle handle) => Insert((double)position, handle);
        public readonly MotionSequenceBuilder Insert(double position, MotionHandle handle)
        {
            CheckOpen();
            if (!state.LitLifecycle) MotionWorld.CheckTime(position, nameof(position));
            Add(position, handle);
            return this;
        }

        readonly MotionNode Add(double position, MotionHandle handle)
        {
            var node = handle.RequireRoot();
            if (double.IsInfinity(node.Duration)) throw new ArgumentException("An infinite motion cannot be added to a sequence.", nameof(handle));
            if (node.Started) throw new ArgumentException("Motion has already started.", nameof(handle));
            if (!state.LitLifecycle)
            {
                var world = state.World;
                if (world != null && node.World != world &&
                    (world.AutomaticPhase == null || world.AutomaticPhase != node.World.AutomaticPhase))
                    throw new ArgumentException("Motions must share a scheduler.");
                state.World ??= node.World;
            }
            state.Items.Add(new SequenceItem(position, handle, node, state.Items.Count));
            node.World.DetachRoot(node);
            node.Owned = true;
            state.Duration = Math.Max(state.Duration, position + node.Duration);
            return node;
        }

        public MotionHandle Run() => Run(null);

        public MotionHandle Run(Action<MotionBuilder<double, NoOptions, DoubleMotionAdapter>> configuration)
        {
            CheckOpen();
            state.Scheduling = true;
            try
            {
                var ordered = state.Items.ToArray();
                Array.Sort(ordered, (a, b) => a.Start == b.Start ? a.Order.CompareTo(b.Order) : a.Start.CompareTo(b.Start));
                MotionNode node;
                if (configuration == null && !state.LitLifecycle)
                    node = (state.World ?? MotionWorld.Default).Rent(state.Duration);
                else
                {
                    using var clock = MMotion.Create(0d, state.Duration, (float)state.Duration);
                    if (state.World != null) clock.WithScheduler(state.World);
                    configuration?.Invoke(clock);
                    var timeline = new Timeline();
                    node = clock.Bind(timeline, static (t, owner) => owner.Parent?.SeekChildren(t)).Node;
                    timeline.Parent = node;
                }
                node.Children = ordered;
                node.World.Hook(node);
                node.CancelChildrenOnComplete = state.LitLifecycle;
                state.Items = null;
                return configuration == null && !state.LitLifecycle
                    ? MotionDebugger.Scheduled(node, state.World) : new MotionHandle(node);
            }
            finally { state.Scheduling = false; }
        }

        sealed class Timeline { internal MotionNode Parent; }

        readonly void CheckOpen()
        {
            if (state?.Items == null || state.Scheduling) throw new InvalidOperationException("Sequence builder is uninitialized or consumed.");
        }

        public void Dispose()
        {
            if (state != null && !state.LitLifecycle && state.Items == null) return;
            CheckOpen();
            var pending = state.Items;
            state.Items = null;
            if (state.LitLifecycle) return;
            foreach (var item in pending)
                if (item.Handle.IsActive()) item.Handle.Node.Release(false);
        }
    }
}
