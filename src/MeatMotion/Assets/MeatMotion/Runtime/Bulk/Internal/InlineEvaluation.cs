using System;
using MeatMotion.Bulk.Adapters;
using Unity.Burst;
using UnityEngine;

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
            switch (kind)
            {
                case Kind.Float: Evaluate((MotionUpdateJob<float, NoOptions, FloatMotionAdapter>*)job, count); break;
                case Kind.Double: Evaluate((MotionUpdateJob<double, NoOptions, DoubleMotionAdapter>*)job, count); break;
                case Kind.Int: Evaluate((MotionUpdateJob<int, IntegerOptions, IntMotionAdapter>*)job, count); break;
                case Kind.Long: Evaluate((MotionUpdateJob<long, IntegerOptions, LongMotionAdapter>*)job, count); break;
                case Kind.Vector2: Evaluate((MotionUpdateJob<Vector2, NoOptions, Vector2MotionAdapter>*)job, count); break;
                case Kind.Vector3: Evaluate((MotionUpdateJob<Vector3, NoOptions, Vector3MotionAdapter>*)job, count); break;
                case Kind.Vector4: Evaluate((MotionUpdateJob<Vector4, NoOptions, Vector4MotionAdapter>*)job, count); break;
                case Kind.Quaternion: Evaluate((MotionUpdateJob<Quaternion, NoOptions, QuaternionMotionAdapter>*)job, count); break;
                case Kind.Color: Evaluate((MotionUpdateJob<Color, NoOptions, ColorMotionAdapter>*)job, count); break;
                case Kind.Rect: Evaluate((MotionUpdateJob<Rect, NoOptions, RectMotionAdapter>*)job, count); break;
            }
        }

        static void Evaluate<TValue, TOptions, TAdapter>(MotionUpdateJob<TValue, TOptions, TAdapter>* job, int count)
            where TValue : unmanaged
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<TValue, TOptions>
        {
            for (int i = 0; i < count; ++i) job->Execute(i);
        }
    }
}
