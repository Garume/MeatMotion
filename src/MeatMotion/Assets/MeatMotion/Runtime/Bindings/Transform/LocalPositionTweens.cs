using System;
using Unity.Burst;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using UnityEngine;

namespace MeatMotion
{
    /// <summary>Main-thread batch. Tick once per frame and dispose when its owner is destroyed.
    /// For overlapping tweens the last added target write wins in each tick.</summary>
    [BurstCompile]
    public sealed class LocalPositionTweens : IDisposable
    {
        // Adjacent targets with the same trajectory share a clock and an interpolated position.
        // Keeping runs in insertion order also preserves parent/child and duplicate-target writes.
        struct Run
        {
            public int Count;
            public Vector3 From, To;
            public double Elapsed, Duration;
            public Easing Ease;
            public bool World;
        }

        NativeList<TransformHandle> targets;
        NativeList<Run> runs;
        public int Count => targets.IsCreated ? targets.Length : 0;

        public LocalPositionTweens(int capacity = 16)
        {
            runs = new NativeList<Run>(capacity, Allocator.Persistent);
            try { targets = new NativeList<TransformHandle>(capacity, Allocator.Persistent); }
            catch { runs.Dispose(); throw; }
        }

        public void Add(Transform target, Vector3 to, float seconds, Easing ease = Easing.OutQuad)
            => Add(target, to, seconds, ease, false);

        public void AddWorldPosition(Transform target, Vector3 to, float seconds, Easing ease = Easing.OutQuad)
            => Add(target, to, seconds, ease, true);

        void Add(Transform target, Vector3 to, float seconds, Easing ease, bool world)
        {
            EnsureOpen();
            if (!target) throw new ArgumentNullException(nameof(target));
            if (!(seconds >= 0f) || float.IsInfinity(seconds)) throw new ArgumentOutOfRangeException(nameof(seconds));
            EaseUtility.CheckBuiltin(ease);
            if (seconds == 0f)
            {
                if (world) target.position = to;
                else target.localPosition = to;
                return;
            }
            var from = world ? target.position : target.localPosition;
            var handle = target.transformHandle;
            if (runs.Length > 0)
            {
                ref var last = ref runs.ElementAt(runs.Length - 1);
                if (last.Elapsed == 0 && last.Duration == seconds && last.World == world &&
                    last.Ease == ease && last.From.Equals(from) && last.To.Equals(to))
                {
                    targets.Add(handle);
                    last.Count++;
                    return;
                }
            }
            runs.Add(new Run { Count = 1, From = from, To = to, Duration = seconds, Ease = ease, World = world });
            try { targets.Add(handle); }
            catch { runs.ResizeUninitialized(runs.Length - 1); throw; }
        }

        public unsafe void Tick(double deltaTime)
        {
            EnsureOpen();
            if (!(deltaTime >= 0) || double.IsInfinity(deltaTime)) throw new ArgumentOutOfRangeException(nameof(deltaTime));
            if (targets.Length == 0) return;
            Advance((Run*)runs.GetUnsafePtr(), runs.Length, (TransformHandle*)targets.GetUnsafePtr(),
                deltaTime, out int remainingRuns, out int remainingTargets);
            if (remainingRuns != runs.Length) runs.ResizeUninitialized(remainingRuns);
            if (remainingTargets != targets.Length) targets.ResizeUninitialized(remainingTargets);
        }

        [BurstCompile(CompileSynchronously = true)]
        static unsafe void Advance(Run* runs, int count, TransformHandle* targets, double dt,
            out int remainingRuns, out int remainingTargets)
        {
            int read = 0, write = 0, runCount = 0;
            for (int i = 0; i < count; i++)
            {
                var run = runs[i];
                run.Elapsed += dt;
                bool finished = run.Elapsed >= run.Duration;
                var position = finished ? run.To : Vector3.LerpUnclamped(run.From, run.To,
                    EaseUtility.Evaluate((float)(run.Elapsed / run.Duration), run.Ease));
                int begin = write, end = read + run.Count;
                for (; read < end; read++)
                {
                    var target = targets[read];
                    if (!target.IsValid()) continue;
                    if (run.World) target.position = position;
                    else target.localPosition = position;
                    if (finished) continue;
                    if (write != read) targets[write] = target;
                    write++;
                }
                if (begin == write) continue;
                run.Count = write - begin;
                runs[runCount++] = run;
            }
            remainingRuns = runCount;
            remainingTargets = write;
        }

        void EnsureOpen()
        {
            if (!targets.IsCreated) throw new ObjectDisposedException(nameof(LocalPositionTweens));
        }

        public void Dispose()
        {
            if (targets.IsCreated) targets.Dispose();
            if (runs.IsCreated) runs.Dispose();
        }
    }
}
