using System;
using MeatMotion.Bulk.Adapters;
using Unity.Burst;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Jobs;
using Unity.Jobs.LowLevel.Unsafe;
using Unity.Mathematics;
using UnityEngine;
using FloatJob = MeatMotion.Bulk.MotionUpdateJob<float, MeatMotion.Bulk.NoOptions, MeatMotion.Bulk.Adapters.FloatMotionAdapter>;

namespace MeatMotion.Bulk
{
    // A direct Burst call avoids scheduling a job solely to execute it on this thread.
    // Share the job body with the parallel path, including completion and dispatch flags.
    [BurstCompile]
    internal static unsafe class InlineEvaluation
    {
        internal enum Kind : byte
        {
            Other, Float, Double, Int, Long, Vector2, Vector3, Vector4, Quaternion, Color, Rect
        }

        internal static Kind Identify(Type job)
        {
            if (job == typeof(MotionUpdateJob<float, NoOptions, FloatMotionAdapter>)) return Kind.Float;
            if (job == typeof(MotionUpdateJob<double, NoOptions, DoubleMotionAdapter>)) return Kind.Double;
            if (job == typeof(MotionUpdateJob<int, IntegerOptions, IntMotionAdapter>)) return Kind.Int;
            if (job == typeof(MotionUpdateJob<long, IntegerOptions, LongMotionAdapter>)) return Kind.Long;
            if (job == typeof(MotionUpdateJob<Vector2, NoOptions, Vector2MotionAdapter>)) return Kind.Vector2;
            if (job == typeof(MotionUpdateJob<Vector3, NoOptions, Vector3MotionAdapter>)) return Kind.Vector3;
            if (job == typeof(MotionUpdateJob<Vector4, NoOptions, Vector4MotionAdapter>)) return Kind.Vector4;
            if (job == typeof(MotionUpdateJob<Quaternion, NoOptions, QuaternionMotionAdapter>)) return Kind.Quaternion;
            if (job == typeof(MotionUpdateJob<Color, NoOptions, ColorMotionAdapter>)) return Kind.Color;
            if (job == typeof(MotionUpdateJob<Rect, NoOptions, RectMotionAdapter>)) return Kind.Rect;
            return Kind.Other;
        }

        // The caller supplies the exact closed job type checked by Identify. The job lives
        // on the stack and the arrays remain pinned for the entire synchronous call.
        [BurstCompile]
        internal static void Run(void* job, int count, Kind kind)
        {
            RunRange(job, 0, count, kind);
        }

        internal static void RunRange(void* job, int start, int end, Kind kind)
        {
            switch (kind)
            {
                case Kind.Float: Evaluate((MotionUpdateJob<float, NoOptions, FloatMotionAdapter>*)job, start, end); break;
                case Kind.Double: Evaluate((MotionUpdateJob<double, NoOptions, DoubleMotionAdapter>*)job, start, end); break;
                case Kind.Int: Evaluate((MotionUpdateJob<int, IntegerOptions, IntMotionAdapter>*)job, start, end); break;
                case Kind.Long: Evaluate((MotionUpdateJob<long, IntegerOptions, LongMotionAdapter>*)job, start, end); break;
                case Kind.Vector2: Evaluate((MotionUpdateJob<Vector2, NoOptions, Vector2MotionAdapter>*)job, start, end); break;
                case Kind.Vector3: Evaluate((MotionUpdateJob<Vector3, NoOptions, Vector3MotionAdapter>*)job, start, end); break;
                case Kind.Vector4: Evaluate((MotionUpdateJob<Vector4, NoOptions, Vector4MotionAdapter>*)job, start, end); break;
                case Kind.Quaternion: Evaluate((MotionUpdateJob<Quaternion, NoOptions, QuaternionMotionAdapter>*)job, start, end); break;
                case Kind.Color: Evaluate((MotionUpdateJob<Color, NoOptions, ColorMotionAdapter>*)job, start, end); break;
                case Kind.Rect: Evaluate((MotionUpdateJob<Rect, NoOptions, RectMotionAdapter>*)job, start, end); break;
            }
        }

        static void Evaluate<TValue, TOptions, TAdapter>(MotionUpdateJob<TValue, TOptions, TAdapter>* job, int start, int end)
            where TValue : unmanaged
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<TValue, TOptions>
        {
            // Adjacent rows keep the clocks and the typed values streaming together.
            for (int i = start; i < end; ++i) job->Execute(i);
        }
    }

    // Each group still owns its output and its completion list. Adjacent slices of
    // the flattened iteration space can run in the same worker batch.
    internal unsafe struct NumericGroups
    {
        public struct Entry
        {
            public int Length;
            public InlineEvaluation.Kind Kind;
            public void* Job;
        }

        public const int Capacity = (int)InlineEvaluation.Kind.Rect;
        // The job stores pointers and native containers, never inline values of TValue.
        // Reserve one aligned slot per numeric adapter. Unknown layouts use separate jobs.
        public static int Stride => (sizeof(FloatJob) + sizeof(ulong) - 1) / sizeof(ulong);

        public Entry* Entries;
        public ulong* Payloads;
        public int Length;
        int total;

        public bool TryAdd<TJob>(ref TJob job, InlineEvaluation.Kind kind, int length)
            where TJob : unmanaged
        {
            if (kind == InlineEvaluation.Kind.Other || Length == Capacity ||
                sizeof(TJob) > Stride * sizeof(ulong) || UnsafeUtility.AlignOf<TJob>() > sizeof(ulong) ||
                length > int.MaxValue - total)
                return false;

            var slot = Payloads + Stride * Length;
            *(TJob*)slot = job;
            Entries[Length++] = new Entry { Job = slot, Kind = kind, Length = length };
            total += length;
            return true;
        }

        public JobHandle Schedule()
        {
            int workers = math.max(1, JobsUtility.JobWorkerCount);
            // Avoid tiny ranges on large pools while leaving at least one range
            // per worker when there is enough work. Large jobs can still rebalance.
            int cap = workers <= 8 ? 64 : 256;
            int perWorker = total / workers;
            int minimum = math.clamp(perWorker, 32, cap / 2);
            int chunkSize = math.clamp(perWorker / 4, minimum, cap);
            var job = new EvaluateChunks { Entries = Entries, Length = Length, ChunkSize = chunkSize };
            return job.Schedule(1 + (total - 1) / chunkSize, 1);
        }

        [BurstCompile]
        internal struct EvaluateChunks : IJobParallelFor
        {
            [NativeDisableUnsafePtrRestriction] internal Entry* Entries;
            internal int Length;
            internal int ChunkSize;

            public void Execute(int chunk)
            {
                int start = chunk * ChunkSize;
                int left = ChunkSize;
                for (int i = 0; i < Length; ++i)
                {
                    ref var item = ref Entries[i];
                    if (start >= item.Length)
                    {
                        start -= item.Length;
                        continue;
                    }

                    int amount = math.min(left, item.Length - start);
                    InlineEvaluation.RunRange(item.Job, start, start + amount, item.Kind);
                    left -= amount;
                    if (left == 0) return;
                    start = 0;
                }
            }
        }
    }
}
