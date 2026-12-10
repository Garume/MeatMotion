using System;
using System.Runtime.CompilerServices;
using MeatMotion.Collections;
using MeatMotion.Adapters;
using UnityEngine;

namespace MeatMotion
{
#if UNITY_6000_7_OR_NEWER
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup] // Immutable.
#endif
    public struct FloatMotionBuilder
    {
        float from, to;
        float duration => timing.Length;
        Easing ease;
        AnimationCurve curve;
        MotionTiming timing;
        Action<int> onLoop;
        bool immediate, cancelOnError;
        Action complete, cancel;
        MotionWorld scheduler;
        IMotionScheduler requestedScheduler;
        string debugName;
        internal MotionTimeKind TimeKind;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal FloatMotionBuilder(float from, float to, float duration) : this()
        {
            MotionWorld.CheckTime(duration, nameof(duration));
            this.from = from;
            this.to = to;
            timing.Length = duration;
            timing.Loops = 1;
            immediate = true;
        }

        // Initializes a builder whose fields are all zero.
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal void Start(float duration)
        {
            to = 1f;
            timing.Length = duration;
            timing.Loops = 1;
            immediate = true;
        }

        public FloatMotionBuilder WithScheduler(MotionWorld world)
        {
            return ResolveScheduler(world ?? throw new ArgumentNullException(nameof(world)), world);
        }

        public FloatMotionBuilder WithScheduler(IMotionScheduler scheduler)
            => ResolveScheduler(scheduler as MotionWorld, scheduler);

        public MotionSettings<float, NoOptions> ToMotionSettings()
            => Export(from, to, default(NoOptions), requestedScheduler);

        public MotionBuilder<float, NoOptions, FloatMotionAdapter> AsMotionBuilder()
            => new MotionBuilder<float, NoOptions, FloatMotionAdapter>(from, to, WithRange(0f, 1f), requestedScheduler);

        internal FloatMotionBuilder ResolveScheduler(MotionWorld world, IMotionScheduler requested)
        {
            scheduler = world;
            requestedScheduler = requested;
            return this;
        }

        public FloatMotionBuilder WithEase(Easing easing) { SetEase(easing); return this; }
        public FloatMotionBuilder WithEase(Ease ease) { SetEase(ease); return this; }
        public FloatMotionBuilder WithEase(AnimationCurve animationCurve) { SetEase(animationCurve); return this; }
        public FloatMotionBuilder WithImmediateBind(bool enabled = true) { immediate = enabled; return this; }
        public FloatMotionBuilder WithCancelOnError(bool enabled = true) { cancelOnError = enabled; return this; }
        public FloatMotionBuilder WithDelay(float delay, DelayType delayType = DelayType.FirstLoop, bool skipValuesDuringDelay = true)
        {
            SetDelay(delay, delayType, skipValuesDuringDelay);
            return this;
        }
        public FloatMotionBuilder WithLoops(int loops, LoopType loopType = LoopType.Restart) { SetLoops(loops, loopType); return this; }
        public FloatMotionBuilder WithOnLoopComplete(Action<int> callback) { onLoop += callback; return this; }
        public FloatMotionBuilder WithOnComplete(Action action) { complete += action; return this; }
        public FloatMotionBuilder WithDebugName(string debugName) { this.debugName = debugName; return this; }
        public FloatMotionBuilder WithOnCancel(Action action) { cancel += action; return this; }

        // What the With methods set, for MotionBuilder, which keeps this builder in its pooled buffer and
        // changes it there: calling the With methods instead returned a copy of it (about a hundred
        // bytes with references) that was thrown away, once per call, and twice for WithEase(Ease).
        // On Mono those copies made configuring a Vector3 motion (Create, WithEase, WithScheduler,
        // WithDelay, WithLoops) take 156 ns, against 70 ns in LitMotion.
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal void SetEase(Easing easing)
        {
            EaseUtility.CheckBuiltin(easing);
            ease = easing;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal void SetEase(Ease value)
        {
            if (value == Ease.CustomAnimationCurve) ThrowCustomEase();
            SetEase(EaseUtility.Builtin(value));
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        static void ThrowCustomEase() => throw new ArgumentException("Specify the AnimationCurve instance.", "ease");

        internal void SetEase(AnimationCurve animationCurve)
        {
            curve = animationCurve ?? throw new ArgumentNullException(nameof(animationCurve));
            ease = Easing.CustomAnimationCurve;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal void SetDelay(float delay, DelayType delayType, bool skipValuesDuringDelay)
        {
            MotionWorld.CheckTime(delay, nameof(delay));
            timing.Delay = delay;
            timing.DelayType = delayType;
            timing.SkipDelay = skipValuesDuringDelay;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal void SetLoops(int loops, LoopType loopType)
        {
            timing.Loops = loops;
            timing.LoopType = loopType;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)] internal void SetImmediateBind(bool enabled) => immediate = enabled;
        [MethodImpl(MethodImplOptions.AggressiveInlining)] internal void SetCancelOnError(bool enabled) => cancelOnError = enabled;
        [MethodImpl(MethodImplOptions.AggressiveInlining)] internal void AddOnLoopComplete(Action<int> callback) => onLoop += callback;
        [MethodImpl(MethodImplOptions.AggressiveInlining)] internal void AddOnComplete(Action action) => complete += action;
        [MethodImpl(MethodImplOptions.AggressiveInlining)] internal void AddOnCancel(Action action) => cancel += action;
        [MethodImpl(MethodImplOptions.AggressiveInlining)] internal void SetDebugName(string name) => debugName = name;

        public MotionHandle RunWithoutBinding()
        {
            if (!TryResolveWorld(out var world, out var kind)) return AsMotionBuilder().RunWithoutBinding();
            var node = CreateNode(world, null, kind);
            ref var data = ref node.Data;
            data.ClockOnly = true;
            if (!data.Timed) data.Advance = MotionAdvance.Clock;
            return MotionDebugger.Scheduled(node, requestedScheduler);
        }

        public MotionHandle Bind(Action<float> setter)
        {
            if (setter == null) throw new ArgumentNullException(nameof(setter));
            if (!TryResolveWorld(out var world, out var kind)) return AsMotionBuilder().Bind(setter);
            var snapshot = SnapshotCurve();
            if (immediate) setter(snapshot == null ? from : Mathf.LerpUnclamped(from, to, snapshot.ImmediateProgress));
            return Register(world, kind, snapshot, setter, CallClosure);
        }

        public MotionHandle Bind<T>(T state, Action<float, T> setter) where T : class
        {
            if (setter == null) throw new ArgumentNullException(nameof(setter));
            if (!TryResolveWorld(out var world, out var kind)) return AsMotionBuilder().Bind(state, setter);
            var snapshot = SnapshotCurve();
            if (immediate) setter(snapshot == null ? from : Mathf.LerpUnclamped(from, to, snapshot.ImmediateProgress), state);
            return Register(world, kind, snapshot, state, setter);
        }

        public MotionHandle Bind<T1, T2>(T1 state0, T2 state1, Action<float, T1, T2> setter)
            where T1 : class where T2 : class
            => AsMotionBuilder().Bind(state0, state1, setter);

        public MotionHandle Bind<T1, T2, T3>(T1 state0, T2 state1, T3 state2, Action<float, T1, T2, T3> setter)
            where T1 : class where T2 : class where T3 : class
            => AsMotionBuilder().Bind(state0, state1, state2, setter);

        internal static readonly Type FloatStorage = typeof(MotionBuilder<float, NoOptions, FloatMotionAdapter>);

        bool TryResolveWorld(out MotionWorld world, out MotionTimeKind kind)
        {
            kind = TimeKind;
            world = scheduler;
            if (world == null)
            {
                var requested = requestedScheduler;
#if UNITY_EDITOR
                if (requested == null && !Application.isPlaying) requested = MotionScheduler.Update;
#endif
                requested ??= MotionScheduler.DefaultScheduler;
                if (requested is WorldScheduler clock)
                {
                    world = clock.ResolveFloat();
                    kind = clock.Kind;
                }
                else if (requested is MotionWorld direct) world = direct;
                else return false;
            }
            if (world.IsDisposed) throw new ObjectDisposedException(nameof(MotionWorld));
            return true;
        }

        // A stateless setter becomes the target of one shared trampoline, so it follows
        // the same paged path as bindings with a target.
        static readonly Action<float, Action<float>> CallClosure = (value, closure) => closure(value);

        internal CurveSnapshot SnapshotCurve()
        {
            if (ease != Easing.CustomAnimationCurve || curve == null) return null;
            return CurveSnapshot.Capture(curve);
        }

        internal bool Immediate => immediate;
        internal void ImportEase(Ease value, AnimationCurve source)
        {
            ease = value == Ease.CustomAnimationCurve ? Easing.CustomAnimationCurve : EaseUtility.Builtin(value);
            curve = source;
        }

        internal MotionSettings<TValue, TOptions> Export<TValue, TOptions>(TValue start, TValue end, TOptions options, IMotionScheduler clock)
            where TValue : unmanaged where TOptions : unmanaged, IMotionOptions
        {
            var configured = Ease.Linear;
            while (configured < Ease.CustomAnimationCurve && EaseUtility.Builtin(configured) != ease) configured++;
            return new MotionSettings<TValue, TOptions>
            {
                StartValue = start, EndValue = end, Duration = duration, Options = options,
                Ease = configured, CustomEaseCurve = curve, Delay = timing.Delay, DelayType = timing.DelayType,
                Loops = timing.Loops, LoopType = timing.LoopType, CancelOnError = cancelOnError,
                SkipValuesDuringDelay = timing.SkipDelay, ImmediateBind = immediate, Scheduler = clock
            };
        }
        internal void Prepare(float start, float end, MotionWorld world, IMotionScheduler requested)
        {
            from = start;
            to = end;
            scheduler = world;
            requestedScheduler = requested;
        }

        internal FloatMotionBuilder WithRange(float start, float end)
        {
            var copy = this;
            copy.from = start;
            copy.to = end;
            return copy;
        }
        internal MotionNode CreateNode(MotionWorld world, CurveSnapshot snapshot)
            => CreateNode(world, snapshot, TimeKind);

        internal int CreateSlot(MotionWorld world, CurveSnapshot snapshot) => CreateSlot(world, snapshot, TimeKind);

        MotionNode CreateNode(MotionWorld world, CurveSnapshot snapshot, MotionTimeKind kind) =>
            world.NodeAt(CreateSlot(world, snapshot, kind));

        // Reaches the new motion through its slot (MotionWorld.Rent): it has a node only if the slot
        // had one, or once it has callbacks or a debug name.
        int CreateSlot(MotionWorld world, CurveSnapshot snapshot, MotionTimeKind kind)
        {
            bool timed = timing.NeedsTimeline || onLoop != null || duration == 0;
            world.Rent(timed ? timing.Total : duration, out int slot);
            if (timed)
            {
                // The loop callback goes to the world (MotionWorld.LoopCallbacks), not a node.
                world.Timings[slot] = timing;
                if (onLoop != null)
                {
                    world.SetLoopCallback(slot, onLoop);
                    world.States[slot].Flags |= SlotFlags.LoopCallback;
                }
            }
            ref var data = ref world.Data[slot];
            data.TimeKind = kind;
            if (kind != MotionTimeKind.Time) world.SetTime(slot, 0);
            data.Timed = timed;
            data.CancelOnError = cancelOnError;
            data.From = from;
            data.To = to;
            data.Ease = ease;
            if (snapshot != null) data.Curve = snapshot;
            // New and reclaimed slots have no callbacks or debugger name.
            if (debugName != null) world.NodeAt(slot).DebugName = debugName;
            if (complete != null || cancel != null)
            {
                // In the world's arrays, not a node (MotionWorld.Completions, Cancellations).
                if (complete != null) world.SetCallback(ref world.Completions, slot, complete);
                if (cancel != null) world.SetCallback(ref world.Cancellations, slot, cancel);
                world.HookCallbacks(slot);
            }
            return slot;
        }

        MotionHandle Register(MotionWorld world, MotionTimeKind kind, CurveSnapshot snapshot, object state, Delegate setter)
        {
            int slot = CreateSlot(world, snapshot, kind);
            ref var data = ref world.Data[slot];
            data.State = state;
            data.Setter = setter;
            data.Advance = MotionAdvance.Float;
            return MotionDebugger.Scheduled(world, slot, requestedScheduler);
        }
    }
}
