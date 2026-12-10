using System;
using System.Runtime.CompilerServices;
using MeatMotion.Adapters;
using Unity.Collections.LowLevel.Unsafe;
using UnityEngine;

namespace MeatMotion
{
#if UNITY_6000_7_OR_NEWER
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup] // A pool of cleared buffers.
#endif
    public struct MotionBuilder<TValue, TOptions, TAdapter> : IDisposable
        where TValue : unmanaged
        where TOptions : unmanaged, IMotionOptions
        where TAdapter : unmanaged, IMotionAdapter<TValue, TOptions>
    {
        struct Settings
        {
            internal FloatMotionBuilder Clock;
            internal TValue From, To;
            internal TOptions Options;
            internal IMotionScheduler Scheduler;
        }

        sealed class Buffer
        {
            internal Settings Settings;
            internal Buffer Next;
            internal Func<MotionWorld, MotionTimeKind, MotionHandle> Pending;
            internal ulong Generation;
        }

        [ThreadStatic] static Buffer pool;
        Buffer buffer;
        readonly ulong generation;
        // Mono inlines neither a method that throws nor, by default, one over 20 bytes of IL, so the
        // configuration methods each made three calls (Clock, Active and the clock's setter) before the
        // throw moved out and they were marked for inlining.
        Buffer Active
        {
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            get
            {
                var active = buffer;
                if (active == null || active.Generation != generation) ThrowInvalid();
                return active;
            }
        }
        [MethodImpl(MethodImplOptions.NoInlining)]
        static void ThrowInvalid() => throw new InvalidOperationException("Motion builder is uninitialized, disposed or already bound.");
        ref FloatMotionBuilder Clock { [MethodImpl(MethodImplOptions.AggressiveInlining)] get => ref Active.Settings.Clock; }
        internal TOptions Options => Active.Settings.Options;
        internal void ImportEase(Ease ease, AnimationCurve curve) => Clock.ImportEase(ease, curve);
        public MotionSettings<TValue, TOptions> ToMotionSettings()
        {
            ref var settings = ref Active.Settings;
            return settings.Clock.Export(settings.From, settings.To, settings.Options, settings.Scheduler);
        }
        static readonly bool NativeFloat = typeof(TAdapter) == typeof(FloatMotionAdapter);
        // Bindings with a class target share this track type; reserved storage makes one per slot.
        internal static Func<ValueTrack> ReservedTrack => NativeFloat ? null :
            ValueTrack<TValue, TOptions, TAdapter, SinkObj<TValue>>.Appends ? reserveStore : ValueTrack<TValue, TOptions, TAdapter, SinkObj<TValue>>.Create;
        static readonly Func<ValueTrack> reserveStore = () => ValueStore<TValue, TOptions, TAdapter, SinkObj<TValue>>.Prototype;
#if !UNITY_EDITOR
        // A scheduler keeps the world of this motion type until that world is disposed.
        static WorldScheduler resolvedScheduler;
        static MotionWorld resolvedWorld;
#endif

        // A pooled buffer has a zeroed clock and no scheduler.
        internal MotionBuilder(in TValue start, in TValue end, float duration)
        {
            MotionWorld.CheckTime(duration, nameof(duration));
            var taken = pool ?? new Buffer();
            pool = taken.Next;
            taken.Next = null;
            buffer = taken;
            generation = taken.Generation;
            ref var settings = ref taken.Settings;
            settings.From = start;
            settings.To = end;
            settings.Options = default;
            settings.Clock.Start(duration);
        }

        internal MotionBuilder(in TValue start, in TValue end, in FloatMotionBuilder clock, IMotionScheduler scheduler)
        {
            var taken = pool ?? new Buffer();
            pool = taken.Next;
            taken.Next = null;
            buffer = taken;
            generation = taken.Generation;
            ref var settings = ref taken.Settings;
            settings.From = start;
            settings.To = end;
            settings.Options = default;
            settings.Clock = clock;
            settings.Scheduler = scheduler;
        }

        // All struct copies share one configuration and are invalidated together.
        public void Dispose()
        {
            if (buffer != null && buffer.Generation == generation)
            {
                buffer.Generation++;
                Recycle(buffer);
            }
            buffer = null;
        }

        static void Recycle(Buffer buffer)
        {
            buffer.Settings.Clock = default;
            buffer.Settings.Scheduler = null;
            buffer.Pending = null;
            buffer.Next = pool;
            pool = buffer;
        }

        // Readies the float clock for binding where it lies in the pooled buffer, which it then
        // leaves: copying the clock out (about a hundred bytes, several times over) took a large part
        // of creating a float motion on Mono. The caller binds it and then calls Recycle(taken).
        ref FloatMotionBuilder TakeFloatClockInPlace(MotionWorld world, MotionTimeKind kind, out Buffer taken)
        {
            taken = Active;
            // Invalid from here on, as after Take: callbacks that run while binding cannot use it.
            taken.Generation++;
            ref var settings = ref taken.Settings;
            ref var clock = ref settings.Clock;
            clock.TimeKind = kind;
            clock.Prepare(UnsafeUtility.As<TValue, float>(ref settings.From), UnsafeUtility.As<TValue, float>(ref settings.To),
                world, settings.Scheduler);
            return ref clock;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public MotionBuilder<TValue, TOptions, TAdapter> WithScheduler(MotionWorld world)
        {
            Active.Settings.Scheduler = world;
            return this;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public MotionBuilder<TValue, TOptions, TAdapter> WithScheduler(IMotionScheduler scheduler)
        {
            Active.Settings.Scheduler = scheduler;
            return this;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public MotionBuilder<TValue, TOptions, TAdapter> WithEase(Easing easing)
        {
            Clock.SetEase(easing);
            return this;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public MotionBuilder<TValue, TOptions, TAdapter> WithEase(Ease ease)
        {
            Clock.SetEase(ease);
            return this;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public MotionBuilder<TValue, TOptions, TAdapter> WithEase(AnimationCurve animationCurve)
        {
            Clock.SetEase(animationCurve);
            return this;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public MotionBuilder<TValue, TOptions, TAdapter> WithLoops(int loops, LoopType loopType = LoopType.Restart)
        {
            Clock.SetLoops(loops, loopType);
            return this;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public MotionBuilder<TValue, TOptions, TAdapter> WithDelay(float delay, DelayType delayType = DelayType.FirstLoop, bool skipValuesDuringDelay = true)
        {
            Clock.SetDelay(delay, delayType, skipValuesDuringDelay);
            return this;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public MotionBuilder<TValue, TOptions, TAdapter> WithImmediateBind(bool immediateBind = true)
        {
            Clock.SetImmediateBind(immediateBind);
            return this;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public MotionBuilder<TValue, TOptions, TAdapter> WithOnCancel(Action callback)
        {
            Clock.AddOnCancel(callback);
            return this;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public MotionBuilder<TValue, TOptions, TAdapter> WithDebugName(string debugName)
        {
            Clock.SetDebugName(debugName);
            return this;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public MotionBuilder<TValue, TOptions, TAdapter> WithOnComplete(Action callback)
        {
            Clock.AddOnComplete(callback);
            return this;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public MotionBuilder<TValue, TOptions, TAdapter> WithOnLoopComplete(Action<int> callback)
        {
            Clock.AddOnLoopComplete(callback);
            return this;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public MotionBuilder<TValue, TOptions, TAdapter> WithOptions(TOptions options)
        {
            Active.Settings.Options = options;
            return this;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public MotionBuilder<TValue, TOptions, TAdapter> WithCancelOnError(bool cancelOnError = true)
        {
            Clock.SetCancelOnError(cancelOnError);
            return this;
        }

        public MotionHandle Bind(Action<TValue> action)
        {
            if (action == null) throw new ArgumentNullException(nameof(action));
            if (NativeFloat && TryResolve(out var world, out var kind))
            {
                ref var clock = ref TakeFloatClockInPlace(world, kind, out var taken);
                try { return clock.Bind((Action<float>)(object)action); }
                finally { Recycle(taken); }
            }
            return Schedule(new Sink0<TValue> { Setter = action }, true);
        }

        public MotionHandle Bind<T1>(T1 state, Action<TValue, T1> action)
            where T1 : class
        {
            if (action == null) throw new ArgumentNullException(nameof(action));
            if (NativeFloat && TryResolve(out var world, out var kind))
            {
                ref var clock = ref TakeFloatClockInPlace(world, kind, out var taken);
                try { return clock.Bind(state, (Action<float, T1>)(object)action); }
                finally { Recycle(taken); }
            }
            return Schedule(new SinkObj<TValue> { State = state, Setter = UnsafeUtility.As<Action<TValue, T1>, Action<TValue, object>>(ref action) }, true);
        }

        internal MotionHandle BindValueState<TState>(TState state, Action<TValue, TState> action) where TState : struct
        {
            if (action == null) throw new ArgumentNullException(nameof(action));
            return Schedule(new Sink1<TValue, TState> { State1 = state, Setter = action }, true);
        }

        public MotionHandle Bind<T1, T2>(T1 state0, T2 state1, Action<TValue, T1, T2> action)
            where T1 : class
            where T2 : class
        {
            if (action == null) throw new ArgumentNullException(nameof(action));
            return Schedule(new Sink2<TValue, T1, T2> { State1 = state0, State2 = state1, Setter = action }, true);
        }

        public MotionHandle Bind<T1, T2, T3>(T1 state0, T2 state1, T3 state2, Action<TValue, T1, T2, T3> action)
            where T1 : class
            where T2 : class
            where T3 : class
        {
            if (action == null) throw new ArgumentNullException(nameof(action));
            return Schedule(new Sink3<TValue, T1, T2, T3> { State1 = state0, State2 = state1, State3 = state2, Setter = action }, true);
        }

        public MotionHandle RunWithoutBinding()
        {
            if (NativeFloat && TryResolve(out var world, out var kind))
            {
                ref var clock = ref TakeFloatClockInPlace(world, kind, out var taken);
                try { return clock.RunWithoutBinding(); }
                finally { Recycle(taken); }
            }
            return Schedule(new EmptySink<TValue>(), false);
        }

        bool TryResolve(out MotionWorld world, out MotionTimeKind kind)
        {
            var scheduler = Active.Settings.Scheduler;
#if UNITY_EDITOR
            if (scheduler == null && !Application.isPlaying) scheduler = MotionScheduler.Update;
#endif
            scheduler ??= MotionScheduler.DefaultScheduler;
            kind = MotionTimeKind.Time;
            if (scheduler is WorldScheduler clock)
            {
                kind = clock.Kind;
#if UNITY_EDITOR
                // Edit Mode and Play Mode resolve to different worlds.
                world = clock.Resolve(typeof(MotionBuilder<TValue, TOptions, TAdapter>));
#else
                world = resolvedWorld;
                if (!ReferenceEquals(clock, resolvedScheduler) || world.IsDisposed)
                {
                    world = clock.Resolve(typeof(MotionBuilder<TValue, TOptions, TAdapter>));
                    resolvedScheduler = world == null ? null : clock;
                    resolvedWorld = world;
                }
#endif
            }
            else world = scheduler as MotionWorld;
            return world != null;
        }

        internal MotionHandle SchedulePending(MotionWorld world, MotionTimeKind kind)
        {
            var active = Active;
            return active.Pending != null ? active.Pending(world, kind) :
                ScheduleIn(ref active.Settings, world, kind, new EmptySink<TValue>(), false);
        }

        MotionHandle Schedule<TSink>(TSink sink, bool bound) where TSink : struct, IValueSink<TValue>
        {
            if (TryResolve(out var world, out var kind)) return ScheduleIn(world, kind, sink, bound);
            return ScheduleCustom(sink, bound);
        }

        MotionHandle ScheduleCustom<TSink>(TSink sink, bool bound) where TSink : struct, IValueSink<TValue>
        {
            var scheduler = Active.Settings.Scheduler ?? MotionScheduler.DefaultScheduler ??
                throw new InvalidOperationException("No default motion scheduler.");
            var copy = this;
            Active.Pending = (world, kind) => copy.ScheduleIn(world, kind, sink, bound);
            try { return scheduler.Schedule(ref this); }
            finally { copy.Dispose(); }
        }

        MotionHandle ScheduleIn<TSink>(MotionWorld world, MotionTimeKind kind, TSink sink, bool bound) where TSink : struct, IValueSink<TValue>
        {
            // The settings leave the builder before any callback runs and are read in place.
            var taken = Active;
            taken.Generation++;
            buffer = null;
            var handle = ScheduleIn(ref taken.Settings, world, kind, sink, bound);
            Recycle(taken);
            return handle;
        }

        static MotionHandle ScheduleIn<TSink>(ref Settings settings, MotionWorld world, MotionTimeKind kind, TSink sink, bool bound)
            where TSink : struct, IValueSink<TValue>
        {
            ref var clock = ref settings.Clock;
            clock.TimeKind = kind;
            if (world.IsDisposed) throw new ObjectDisposedException(nameof(MotionWorld));
            var snapshot = clock.SnapshotCurve();
            if (clock.Immediate && bound)
            {
                // Adapters may change the endpoints they are given.
                TValue start = settings.From, end = settings.To;
                TOptions parameters = settings.Options;
                var context = new MotionEvaluationContext { Progress = snapshot == null ? 0f : snapshot.ImmediateProgress };
                sink.Write(default(TAdapter).Evaluate(ref start, ref end, ref parameters, in context));
                settings.From = start;
                settings.To = end;
                settings.Options = parameters;
            }
            // Reaches the slot's data and track through the world's arrays: the node of a reused slot
            // and its track are rarely in the cache, and this only writes them.
            int slot = clock.CreateSlot(world, snapshot);
            // A float page must not end it on its own (FloatPages.EndPlain): its track holds the target.
            world.HookTrack(slot);
            if (ValueTrack<TValue, TOptions, TAdapter, TSink>.Appends)
            {
                // The world's store of this type keeps the binding; a timeline page takes it now.
                var store = ValueStore<TValue, TOptions, TAdapter, TSink>.For(world);
                store.Set(slot, settings.From, settings.To, settings.Options, sink);
                ref var stored = ref world.Data[slot];
                stored.State = store;
                stored.Setter = ValueStore<TValue, TOptions, TAdapter, TSink>.Marker;
                stored.Stored = true;
                if (!stored.Timed || ValueTrack<TValue, TOptions, TAdapter, TSink>.Pure) stored.Advance = MotionAdvance.Page;
                ValuePages.Append<ValueStore<TValue, TOptions, TAdapter, TSink>>(world, slot);
                return MotionDebugger.Scheduled(world, slot, settings.Scheduler);
            }
            // A type check on the slot's track (one comparison with the sealed type): comparing a
            // number per track type cost about 70 ns per motion on CoreCLR, more than the check itself.
            var tracks = world.TrackArray();
            ValueTrack<TValue, TOptions, TAdapter, TSink> track;
            if (tracks[slot] is ValueTrack<TValue, TOptions, TAdapter, TSink> same)
                track = same;
            else
                tracks[slot] = track = new ValueTrack<TValue, TOptions, TAdapter, TSink>();
            track.World = world;
            track.Slot = slot;
            track.From = settings.From;
            track.To = settings.To;
            track.Options = settings.Options;
            track.Sink = sink;
            ref var data = ref world.Data[slot];
            data.State = track;
            data.Setter = ValueTrack<TValue, TOptions, TAdapter, TSink>.Write;
            // Stateful custom adapters must also evaluate during skipped delay intervals.
            if (!data.Timed || ValueTrack<TValue, TOptions, TAdapter, TSink>.Pure)
                data.Advance = ValueTrack<TValue, TOptions, TAdapter, TSink>.Paged ? MotionAdvance.Page : MotionAdvance.Float;
            return MotionDebugger.Scheduled(world, slot, settings.Scheduler);
        }
    }
}
