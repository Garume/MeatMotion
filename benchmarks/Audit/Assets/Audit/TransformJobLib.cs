using System;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Jobs;

namespace Audit
{
    // Plan 4: what writing Transform positions from a job (IJobParallelForTransform) could buy. Not a
    // tween library: each Vector tween is a start time and a duration, linear from 0 to 1, and nothing else
    // (no callbacks, no cancel, no seek). "tjob" computes and writes in a Burst job over a
    // TransformAccessArray; "tmain" computes the same values and writes them on the main thread
    // (transform.position = v). Only the transform workloads use it; the other calls do nothing.
    public sealed class TransformJobLib : Lib
    {
        readonly bool job;
        TransformAccessArray access;
        NativeArray<float> starts, durations;
        Transform[] transforms = new Transform[0];
        int count;
        double clock;

        public TransformJobLib(bool job) { this.job = job; }
        public override string Name => job ? "tjob" : "tmain";

        public override void Init(int capacity)
        {
            if (starts.IsCreated && starts.Length >= capacity) return;
            if (starts.IsCreated) { starts.Dispose(); durations.Dispose(); }
            starts = new NativeArray<float>(capacity, Allocator.Persistent);
            durations = new NativeArray<float>(capacity, Allocator.Persistent);
            Array.Resize(ref transforms, capacity);
            if (!access.isCreated) access = new TransformAccessArray(capacity);
        }

        public override void Update(double dt)
        {
            clock += dt;
            float now = (float)clock;
            if (count == 0) return;
            if (job)
            {
                new Move { Now = now, Starts = starts, Durations = durations }.Schedule(access).Complete();
                return;
            }
            for (int i = 0; i < count; i++)
            {
                float p = math.saturate((now - starts[i]) / durations[i]);
                transforms[i].position = new Vector3(p, p, p);
            }
        }

        public override void Reset()
        {
            clock = 0;
            count = 0;
            if (access.isCreated) access.Dispose();
            access = new TransformAccessArray(Math.Max(16, transforms.Length));
            Array.Clear(transforms, 0, transforms.Length);
        }

        public override void Vector(int slot, Transform target, float duration)
        {
            if (count == transforms.Length) Init(Math.Max(16, count * 2));
            access.Add(target);
            transforms[count] = target;
            starts[count] = (float)clock;
            durations[count] = duration;
            count++;
        }

        public override void Float(int slot, Target target, float duration, int ease, float delay, bool yoyo) { }
        public override void Sequence(int slot, Target[] targets, int offset, int children, float childDuration) { }
        public override void Seek(int slot, double time) { }
        public override void Speed(int slot, float speed) { }
        public override void Cancel(int slot) { }

        [BurstCompile]
        struct Move : IJobParallelForTransform
        {
            public float Now;
            [ReadOnly] public NativeArray<float> Starts, Durations;
            public void Execute(int index, TransformAccess transform)
            {
                float p = math.saturate((Now - Starts[index]) / Durations[index]);
                transform.position = new Vector3(p, p, p);
            }
        }
    }
}
