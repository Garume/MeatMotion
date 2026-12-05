using Unity.Burst;
using Unity.Mathematics;

namespace MeatMotion
{
    internal struct FloatCurve
    {
        internal double Duration;
        internal float From, To;
        internal Easing Ease;
        internal readonly float Progress(double time) => EaseUtility.Evaluate((float)(time / Duration), Ease);
    }

    // One float binding with its own delay and loops. Timed is 0 for a plain duration,
    // 2 for a single pass after a first-loop delay, and 1 for every other timeline.
    internal struct TimelineCurve : IMotionEase
    {
        internal double Duration;
        internal float From, To, Length, Delay;
        internal int Loops;
        internal Easing Ease;
        internal byte Timed, SkipDelay;
        internal DelayType DelayType;
        internal LoopType LoopType;
        public readonly float EaseAt(float t) => EaseUtility.Evaluate(t, Ease);
    }

    [BurstCompile]
    internal static unsafe class FloatCurveKernel
    {
        // Advances each binding along its own timeline. loops receives the completed loop count,
        // with the sign bit set while a delay withholds the value. Returns 0 without a usable
        // result when a binding ends; the scheduler then handles the page in order.
        [BurstCompile(CompileSynchronously = true, FloatMode = FloatMode.Strict)]
        internal static int EvaluateTimelines([NoAlias] TimelineCurve* curves, [NoAlias] int* order, [NoAlias] double* stamps,
            [NoAlias] double* clock, [NoAlias] float* output, [NoAlias] int* loops, int count, double dt)
        {
            for (int i = 0; i < count; i++)
            {
                int slot = order[i];
                if (slot < 0)
                {
                    clock[i] = 0;
                    output[i] = 0;
                    loops[i] = 0;
                    continue;
                }
                double time = stamps[slot] + dt;
                ref var curve = ref curves[i];
                if (!(time >= 0 && time < curve.Duration)) return 0;
                clock[i] = time;
                float t;
                int completed = 0;
                bool withheld = false;
                if (curve.Timed == 0) t = EaseUtility.Evaluate((float)(time / curve.Duration), curve.Ease);
                else if (curve.Timed == 2)
                {
                    // TimelineMath.Sample for one Restart pass: no completed loop, so its cycle is 0.
                    double elapsed = time - curve.Delay;
                    float length = curve.Length;
                    if (length > 0 ? elapsed >= length : elapsed > 0) return 0;
                    t = EaseUtility.Evaluate(length > 0 ? (float)System.Math.Max(0, System.Math.Min(1, elapsed / length)) : 0, curve.Ease);
                    withheld = elapsed < 0 && curve.SkipDelay != 0;
                }
                else
                {
                    t = TimelineMath.Sample(time, false, curve.Length, curve.Delay, curve.Loops, curve.DelayType, curve.LoopType,
                        ref curve, out completed, out bool delayed, out bool ended);
                    if (ended) return 0;
                    withheld = delayed && curve.SkipDelay != 0;
                }
                loops[i] = withheld ? completed | int.MinValue : completed;
                output[i] = t == 1f ? curve.To : curve.From + (curve.To - curve.From) * t;
            }
            return 1;
        }

        // Called only for in-progress curves. Endpoints and sequence events use the scheduler.
        [BurstCompile(CompileSynchronously = true, FloatMode = FloatMode.Strict)]
        internal static void Evaluate([NoAlias] FloatCurve* curves, [NoAlias] float* output, int count,
            double time, float sharedProgress)
        {
            if (!float.IsNaN(sharedProgress))
            {
                for (int i = 0; i < count; i++)
                    output[i] = Lerp(curves[i], sharedProgress);
            }
            else
            {
                for (int i = 0; i < count; i++)
                {
                    var curve = curves[i];
                    output[i] = Lerp(curve, curve.Progress(time));
                }
            }
        }

        // Shares one progress and reports the common time for every binding.
        [BurstCompile(CompileSynchronously = true, FloatMode = FloatMode.Strict)]
        internal static void EvaluateShared([NoAlias] FloatCurve* curves, [NoAlias] double* clock, [NoAlias] float* output,
            int count, double time, float progress)
        {
            for (int i = 0; i < count; i++)
            {
                clock[i] = time;
                output[i] = Lerp(curves[i], progress);
            }
        }

        // Advances each binding from its own time. Returns 0 without a usable result when a
        // binding leaves its in-progress range; the scheduler then handles the page in order.
        [BurstCompile(CompileSynchronously = true, FloatMode = FloatMode.Strict)]
        internal static int EvaluateStaggered([NoAlias] FloatCurve* curves, [NoAlias] int* order, [NoAlias] double* stamps,
            [NoAlias] double* clock, [NoAlias] float* output, int count, double dt)
        {
            int inProgress = 1;
            for (int i = 0; i < count; i++)
            {
                int slot = order[i];
                if (slot < 0)
                {
                    clock[i] = 0;
                    output[i] = 0;
                    continue;
                }
                double time = stamps[slot] + dt;
                var curve = curves[i];
                if (!(time >= 0 && time < curve.Duration)) inProgress = 0;
                clock[i] = time;
                output[i] = Lerp(curve, curve.Progress(time));
            }
            return inProgress;
        }

        // Each property advances from its own time by dt. Returns 0 without a usable result when one ends.
        [BurstCompile(CompileSynchronously = true, FloatMode = FloatMode.Strict)]
        internal static int InterpolateComponentsStaggered([NoAlias] float* from, [NoAlias] float* to, [NoAlias] float* values,
            [NoAlias] FloatCurve* curves, [NoAlias] int* order, [NoAlias] double* stamps, [NoAlias] double* clock,
            double dt, int count, int components)
        {
            int inProgress = 1;
            for (int i = 0; i < count; i++)
            {
                int slot = order[i];
                if (slot < 0)
                {
                    clock[i] = 0;
                    continue;
                }
                double time = stamps[slot] + dt;
                var curve = curves[i];
                if (!(time >= 0 && time < curve.Duration)) inProgress = 0;
                clock[i] = time;
                float t = curve.Progress(time);
                switch (components)
                {
                    case 4: ((float4*)values)[i] = math.lerp(((float4*)from)[i], ((float4*)to)[i], t); break;
                    case 3: ((float3*)values)[i] = math.lerp(((float3*)from)[i], ((float3*)to)[i], t); break;
                    case 2: ((float2*)values)[i] = math.lerp(((float2*)from)[i], ((float2*)to)[i], t); break;
                    default: values[i] = math.lerp(from[i], to[i], t); break;
                }
            }
            return inProgress;
        }

        static float Lerp(FloatCurve curve, float t) => t == 1f ? curve.To : curve.From + (curve.To - curve.From) * t;

        [BurstCompile(CompileSynchronously = true, FloatMode = FloatMode.Strict)]
        internal static void InterpolateComponents([NoAlias] float* from, [NoAlias] float* to,
            [NoAlias] float* values, int length, float progress)
        {
            for (int i = 0; i < length; i++) values[i] = from[i] + (to[i] - from[i]) * progress;
        }

        [BurstCompile(CompileSynchronously = true, FloatMode = FloatMode.Strict)]
        internal static void InterpolateComponentsVaried([NoAlias] float* from, [NoAlias] float* to,
            [NoAlias] float* values, [NoAlias] FloatCurve* curves, double time, int count, int components)
        {
            // Keep each property's components together. Each lane uses the same clock.
            switch (components)
            {
                case 4:
                    for (int i = 0; i < count; i++)
                        ((float4*)values)[i] = math.lerp(((float4*)from)[i], ((float4*)to)[i], curves[i].Progress(time));
                    break;
                case 3:
                    for (int i = 0; i < count; i++)
                        ((float3*)values)[i] = math.lerp(((float3*)from)[i], ((float3*)to)[i], curves[i].Progress(time));
                    break;
                case 2:
                    for (int i = 0; i < count; i++)
                        ((float2*)values)[i] = math.lerp(((float2*)from)[i], ((float2*)to)[i], curves[i].Progress(time));
                    break;
                default:
                    for (int i = 0; i < count; i++) values[i] = math.lerp(from[i], to[i], curves[i].Progress(time));
                    break;
            }
        }
    }
}
