using System;

namespace MeatMotion
{
    public interface IMotionScheduler
    {
        MotionHandle Schedule<TValue, TOptions, TAdapter>(ref MotionBuilder<TValue, TOptions, TAdapter> builder)
            where TValue : unmanaged where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<TValue, TOptions>;
    }

    public enum MotionTimeKind : byte { Time, UnscaledTime, Realtime }
    internal enum LoopPhase { Initialization, EarlyUpdate, FixedUpdate, PreUpdate, Update, PreLateUpdate, PostLateUpdate, TimeUpdate }

    internal abstract class WorldScheduler : IMotionScheduler
    {
        internal readonly MotionTimeKind Kind;
        MotionWorld floatWorld;
        protected WorldScheduler(MotionTimeKind kind = MotionTimeKind.Time) => Kind = kind;
        internal abstract MotionWorld Resolve(Type motionType);

        // A scheduler keeps its float world until that world is disposed.
        internal MotionWorld ResolveFloat()
        {
#if UNITY_EDITOR
            // Edit Mode and Play Mode resolve to different worlds.
            return Resolve(FloatMotionBuilder.FloatStorage);
#else
            var world = floatWorld;
            return world != null && !world.IsDisposed ? world : floatWorld = Resolve(FloatMotionBuilder.FloatStorage);
#endif
        }

        public MotionHandle Schedule<TValue, TOptions, TAdapter>(ref MotionBuilder<TValue, TOptions, TAdapter> builder)
            where TValue : unmanaged where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<TValue, TOptions>
            => builder.SchedulePending(Resolve(typeof(MotionBuilder<TValue, TOptions, TAdapter>)), Kind);
    }

#if UNITY_6000_7_OR_NEWER
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup] // The schedulers hold no state. DefaultScheduler is a setting.
#endif
    public static class MotionScheduler
    {
        sealed class PlayerScheduler : WorldScheduler
        {
            readonly LoopPhase phase;
            internal PlayerScheduler(LoopPhase phase, MotionTimeKind kind) : base(kind) => this.phase = phase;
            internal override MotionWorld Resolve(Type motionType) => MotionUpdateDriver.GetWorld(phase, motionType);
        }

        public static readonly IMotionScheduler Initialization = new PlayerScheduler(LoopPhase.Initialization, MotionTimeKind.Time);
        public static readonly IMotionScheduler InitializationIgnoreTimeScale = new PlayerScheduler(LoopPhase.Initialization, MotionTimeKind.UnscaledTime);
        public static readonly IMotionScheduler InitializationRealtime = new PlayerScheduler(LoopPhase.Initialization, MotionTimeKind.Realtime);
        public static readonly IMotionScheduler EarlyUpdate = new PlayerScheduler(LoopPhase.EarlyUpdate, MotionTimeKind.Time);
        public static readonly IMotionScheduler EarlyUpdateIgnoreTimeScale = new PlayerScheduler(LoopPhase.EarlyUpdate, MotionTimeKind.UnscaledTime);
        public static readonly IMotionScheduler EarlyUpdateRealtime = new PlayerScheduler(LoopPhase.EarlyUpdate, MotionTimeKind.Realtime);
        public static readonly IMotionScheduler FixedUpdate = new PlayerScheduler(LoopPhase.FixedUpdate, MotionTimeKind.Time);
        public static readonly IMotionScheduler PreUpdate = new PlayerScheduler(LoopPhase.PreUpdate, MotionTimeKind.Time);
        public static readonly IMotionScheduler PreUpdateIgnoreTimeScale = new PlayerScheduler(LoopPhase.PreUpdate, MotionTimeKind.UnscaledTime);
        public static readonly IMotionScheduler PreUpdateRealtime = new PlayerScheduler(LoopPhase.PreUpdate, MotionTimeKind.Realtime);
        public static readonly IMotionScheduler Update = new PlayerScheduler(LoopPhase.Update, MotionTimeKind.Time);
        public static readonly IMotionScheduler UpdateIgnoreTimeScale = new PlayerScheduler(LoopPhase.Update, MotionTimeKind.UnscaledTime);
        public static readonly IMotionScheduler UpdateRealtime = new PlayerScheduler(LoopPhase.Update, MotionTimeKind.Realtime);
        public static readonly IMotionScheduler PreLateUpdate = new PlayerScheduler(LoopPhase.PreLateUpdate, MotionTimeKind.Time);
        public static readonly IMotionScheduler PreLateUpdateIgnoreTimeScale = new PlayerScheduler(LoopPhase.PreLateUpdate, MotionTimeKind.UnscaledTime);
        public static readonly IMotionScheduler PreLateUpdateRealtime = new PlayerScheduler(LoopPhase.PreLateUpdate, MotionTimeKind.Realtime);
        public static readonly IMotionScheduler PostLateUpdate = new PlayerScheduler(LoopPhase.PostLateUpdate, MotionTimeKind.Time);
        public static readonly IMotionScheduler PostLateUpdateIgnoreTimeScale = new PlayerScheduler(LoopPhase.PostLateUpdate, MotionTimeKind.UnscaledTime);
        public static readonly IMotionScheduler PostLateUpdateRealtime = new PlayerScheduler(LoopPhase.PostLateUpdate, MotionTimeKind.Realtime);
        public static readonly IMotionScheduler TimeUpdate = new PlayerScheduler(LoopPhase.TimeUpdate, MotionTimeKind.Time);
        public static readonly IMotionScheduler TimeUpdateIgnoreTimeScale = new PlayerScheduler(LoopPhase.TimeUpdate, MotionTimeKind.UnscaledTime);
        public static readonly IMotionScheduler TimeUpdateRealtime = new PlayerScheduler(LoopPhase.TimeUpdate, MotionTimeKind.Realtime);
        public static IMotionScheduler Manual => ManualMotionDispatcher.Default.Scheduler;
        public static IMotionScheduler DefaultScheduler { get; set; } = Update;
    }
}
