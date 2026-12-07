using System;
using System.Collections.Generic;

namespace MeatMotion
{
#if UNITY_6000_7_OR_NEWER
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup] // MotionUpdateDriver.EndSession resets Default.
#endif
    public sealed class ManualMotionDispatcher
    {
        sealed class Lane
        {
            internal double Time;
            internal readonly MotionWorld World = new MotionWorld();
        }

        sealed class ManualScheduler : WorldScheduler
        {
            readonly ManualMotionDispatcher owner;
            internal ManualScheduler(ManualMotionDispatcher owner) => this.owner = owner;
            internal override MotionWorld Resolve(Type motionType) => owner.GetLane(motionType).World;
        }

        public static readonly ManualMotionDispatcher Default = new ManualMotionDispatcher();
        public IMotionScheduler Scheduler { get; }
        readonly Dictionary<Type, Lane> byType = new Dictionary<Type, Lane>();
        readonly List<Lane> lanes = new List<Lane>();
        Lane floatLane;
        double time;
        bool updating;

        public ManualMotionDispatcher() => Scheduler = new ManualScheduler(this);
        public double Time { get => time; set => Update(value - time); }

        Lane GetLane(Type type)
        {
            if (type == FloatMotionBuilder.FloatStorage && floatLane != null) return floatLane;
            if (!byType.TryGetValue(type, out var lane))
            {
                lane = new Lane();
                byType.Add(type, lane);
                lanes.Add(lane);
                if (type == FloatMotionBuilder.FloatStorage) floatLane = lane;
            }
            return lane;
        }

        public void Update(double deltaTime)
        {
            if (updating) throw new InvalidOperationException("Recursive manual update.");
            double next = time + deltaTime;
            if (double.IsNaN(next) || double.IsInfinity(next)) throw new ArgumentOutOfRangeException(nameof(deltaTime));
            updating = true;
            time = next;
            try
            {
                int count = lanes.Count;
                for (int i = 0; i < count; i++)
                {
                    var lane = lanes[i];
                    double delta = time - lane.Time;
                    lane.Time = time;
                    lane.World.TickClocks(delta, delta, delta);
                }
            }
            finally { updating = false; }
            MotionUpdateDriver.NotifyAfterTick();
        }

        public void Reset()
        {
            time = 0;
            foreach (var lane in lanes)
            {
                lane.World.ResetWithoutCallbacks();
                lane.Time = 0;
            }
        }

        public void EnsureStorageCapacity<TValue, TOptions, TAdapter>(int capacity)
            where TValue : unmanaged where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<TValue, TOptions>
        {
            var world = GetLane(typeof(MotionBuilder<TValue, TOptions, TAdapter>)).World;
            world.EnsureCapacity(capacity);
            world.PrepareTracks(MotionBuilder<TValue, TOptions, TAdapter>.ReservedTrack);
        }
    }
}
