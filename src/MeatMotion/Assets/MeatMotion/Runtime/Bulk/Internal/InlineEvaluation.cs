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

        // Only built-in numeric adapters get here. Group the arithmetic by ease to
        // reduce branch misses, keeping results and all user callbacks in dense order.
        internal struct EaseOrder
        {
            // Small contiguous loops save too little to pay for an index lookup.
            const int MinimumRows = 384;
            const int BinCount = (int)Ease.CustomAnimationCurve + 1;

            ushort[] indices;
            int lastCount;
            int lastLayout;
            bool checkedLayout;
            bool grouped;

            internal void Reset() => lastCount = 0;

            internal ushort[] Get(MotionData* rows, int count, int layout)
            {
                if (count < MinimumRows || count > ushort.MaxValue) return null;
                if (lastCount != count || lastLayout != layout)
                {
                    bool first = lastCount == 0;
                    lastCount = count;
                    lastLayout = layout;
                    checkedLayout = false;
                    // Build on the first evaluation. After removals or growth,
                    // wait for stable rows so continuous churn does not sort every tick.
                    if (!first) return null;
                }
                if (!checkedLayout)
                {
                    grouped = Build(rows, count);
                    checkedLayout = true;
                }
                return grouped ? indices : null;
            }

            static int Key(Ease ease) => (uint)ease < BinCount ? (int)ease : 0;

            bool Build(MotionData* rows, int count)
            {
                Span<int> offsets = stackalloc int[BinCount];
                offsets.Clear();
                for (int i = 0; i < count; i++) offsets[Key(rows[i].Parameters.Ease)]++;
                if (offsets[Key(rows[0].Parameters.Ease)] == count) return false;

                int sum = 0;
                for (int i = 0; i < offsets.Length; i++)
                {
                    int size = offsets[i];
                    offsets[i] = sum;
                    sum += size;
                }
                if (indices == null || indices.Length < count)
                    indices = new ushort[math.ceilpow2(count)];
                for (int i = 0; i < count; i++)
                    indices[offsets[Key(rows[i].Parameters.Ease)]++] = (ushort)i;
                return true;
            }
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
        internal static void Run(void* job, int count, Kind kind, ushort* order)
        {
            RunRange(job, 0, count, kind, order);
        }

        internal static void RunRange(void* job, int start, int end, Kind kind, ushort* order)
        {
            switch (kind)
            {
                case Kind.Float: Evaluate((MotionUpdateJob<float, NoOptions, FloatMotionAdapter>*)job, start, end, order); break;
                case Kind.Double: Evaluate((MotionUpdateJob<double, NoOptions, DoubleMotionAdapter>*)job, start, end, order); break;
                case Kind.Int: Evaluate((MotionUpdateJob<int, IntegerOptions, IntMotionAdapter>*)job, start, end, order); break;
                case Kind.Long: Evaluate((MotionUpdateJob<long, IntegerOptions, LongMotionAdapter>*)job, start, end, order); break;
                case Kind.Vector2: Evaluate((MotionUpdateJob<Vector2, NoOptions, Vector2MotionAdapter>*)job, start, end, order); break;
                case Kind.Vector3: Evaluate((MotionUpdateJob<Vector3, NoOptions, Vector3MotionAdapter>*)job, start, end, order); break;
                case Kind.Vector4: Evaluate((MotionUpdateJob<Vector4, NoOptions, Vector4MotionAdapter>*)job, start, end, order); break;
                case Kind.Quaternion: Evaluate((MotionUpdateJob<Quaternion, NoOptions, QuaternionMotionAdapter>*)job, start, end, order); break;
                case Kind.Color: Evaluate((MotionUpdateJob<Color, NoOptions, ColorMotionAdapter>*)job, start, end, order); break;
                case Kind.Rect: Evaluate((MotionUpdateJob<Rect, NoOptions, RectMotionAdapter>*)job, start, end, order); break;
            }
        }

        static void Evaluate<TValue, TOptions, TAdapter>(MotionUpdateJob<TValue, TOptions, TAdapter>* job, int start, int end, ushort* order)
            where TValue : unmanaged
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<TValue, TOptions>
        {
            if (order == null)
            {
                for (int i = start; i < end; ++i) job->Execute(i);
            }
            else
            {
                for (int i = start; i < end; ++i) job->Execute(order[i]);
            }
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
#if MEATMOTION_BULK_DIAGNOSTICS
            if (BulkExperiments.JobBatchSize > 0) chunkSize = BulkExperiments.JobBatchSize;
#endif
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
                    InlineEvaluation.RunRange(item.Job, start, start + amount, item.Kind, null);
                    left -= amount;
                    if (left == 0) return;
                    start = 0;
                }
            }
        }
    }
}
