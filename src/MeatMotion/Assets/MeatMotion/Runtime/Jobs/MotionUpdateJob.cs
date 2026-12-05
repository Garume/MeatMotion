using MeatMotion.Collections;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;

namespace MeatMotion
{
    /// <summary>Samples an array of independent motions. The caller owns all buffers and curves.</summary>
    [BurstCompile]
    public struct MotionUpdateJob<TValue, TOptions, TAdapter> : IJobParallelFor
        where TValue : unmanaged
        where TOptions : unmanaged, IMotionOptions
        where TAdapter : unmanaged, IMotionAdapter<TValue, TOptions>
    {
        public enum Status { Scheduled, Delayed, Playing, Completed, Canceled, Disposed }

        public struct Motion : IMotionEase
        {
            public TValue Start, End;
            public TOptions Options;
            public float Duration, Delay, PlaybackSpeed;
            public int Loops, CompletedLoops;
            public DelayType DelayType;
            public LoopType LoopType;
            public MotionTimeKind TimeKind;
            public Ease Ease;
            /// <summary>A borrowed curve used with Ease.CustomAnimationCurve. Keep it alive until the job completes.</summary>
            public UnsafeAnimationCurve Curve;
            public double Time;
            public Status State;
            int flags;
            public bool Preserved
            {
                readonly get => (flags & 1) != 0;
                set => flags = value ? flags | 1 : flags & ~1;
            }
            public bool InSequence
            {
                readonly get => (flags & 2) != 0;
                set => flags = value ? flags | 2 : flags & ~2;
            }

            public Motion(TValue from, TValue to, float duration) : this()
            {
                Start = from;
                End = to;
                Duration = duration;
                PlaybackSpeed = 1;
                Loops = 1;
            }

            readonly float IMotionEase.EaseAt(float t) => Ease == Ease.CustomAnimationCurve ? Curve.Evaluate(t) : EaseUtility.Evaluate(t, Ease);
        }

        public NativeArray<Motion> Motions;
        [ReadOnly] public double DeltaTime, UnscaledDeltaTime, RealDeltaTime;
        [WriteOnly] public NativeArray<TValue> Output;
        /// <summary>Reserve capacity for each potentially retired motion before scheduling.</summary>
        [WriteOnly] public NativeList<int>.ParallelWriter CompletedIndexList;

        public void Execute(int index)
        {
            ref var motion = ref Motions.AsSpan()[index];
            if (motion.State == Status.Disposed) return;
            if (motion.State == Status.Canceled || (motion.State == Status.Completed && !motion.Preserved))
            {
                CompletedIndexList.AddNoResize(index);
                motion.State = Status.Disposed;
                return;
            }
            if (motion.InSequence) return;

            double delta = motion.TimeKind switch
            {
                MotionTimeKind.Time => DeltaTime,
                MotionTimeKind.UnscaledTime => UnscaledDeltaTime,
                MotionTimeKind.Realtime => RealDeltaTime,
                _ => 0
            };
            motion.Time += delta * motion.PlaybackSpeed;
            float progress = TimelineMath.Sample(motion.Time, false, motion.Duration, motion.Delay, motion.Loops,
                motion.DelayType, motion.LoopType, ref motion, out int loops, out bool delayed, out bool ended);
            motion.CompletedLoops = loops;
            motion.State = ended ? Status.Completed : delayed ? Status.Delayed : Status.Playing;
            var context = new MotionEvaluationContext { Progress = progress, Time = motion.Time };
            Output[index] = default(TAdapter).Evaluate(ref motion.Start, ref motion.End, ref motion.Options, in context);
        }
    }
}
