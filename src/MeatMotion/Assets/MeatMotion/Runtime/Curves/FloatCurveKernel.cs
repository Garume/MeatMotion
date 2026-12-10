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

        // Samples every binding of a page run from its own time, with its own delay and loops. A binding
        // that leaves its range is marked in stop and has no sample: the page ends it (Seek) in order.
        // Called on the main thread and by PagePrecompute's workers.
        [BurstCompile(CompileSynchronously = true, FloatMode = FloatMode.Strict)]
        // speeds, when not null, holds each binding's playback speed.
        internal static void EvaluateTimelinesAll([NoAlias] TimelineCurve* curves, [NoAlias] int* order, [NoAlias] double* stamps,
            [NoAlias] float* speeds, [NoAlias] float* output, [NoAlias] int* loops, [NoAlias] byte* stop, int count, double dt)
        {
            for (int i = 0; i < count; i++)
            {
                int slot = order[i];
                stop[i] = 0;
                if (slot < 0)
                {
                    output[i] = 0;
                    loops[i] = 0;
                    continue;
                }
                double time = stamps[slot] + (speeds == null ? dt : dt * speeds[i]);
                ref var curve = ref curves[i];
                if (!(time >= 0 && time < curve.Duration)) { stop[i] = 1; continue; }
                float t;
                int completed = 0;
                bool withheld = false;
                if (curve.Timed == 0) t = EaseUtility.Evaluate((float)(time / curve.Duration), curve.Ease);
                else if (curve.Timed == 2)
                {
                    double elapsed = time - curve.Delay;
                    float length = curve.Length;
                    if (length > 0 ? elapsed >= length : elapsed > 0) { stop[i] = 1; continue; }
                    t = EaseUtility.Evaluate(length > 0 ? (float)System.Math.Max(0, System.Math.Min(1, elapsed / length)) : 0, curve.Ease);
                    withheld = elapsed < 0 && curve.SkipDelay != 0;
                }
                else
                {
                    t = TimelineMath.Sample(time, false, curve.Length, curve.Delay, curve.Loops, curve.DelayType, curve.LoopType,
                        ref curve, out completed, out bool delayed, out bool ended);
                    if (ended) { stop[i] = 1; continue; }
                    withheld = delayed && curve.SkipDelay != 0;
                }
                loops[i] = withheld ? completed | int.MinValue : completed;
                output[i] = t == 1f ? curve.To : curve.From + (curve.To - curve.From) * t;
            }
        }

        // EvaluateTimelinesAll for value tracks of float components (Vector2/3/4, Color): the same timing,
        // then each binding's components interpolate from its start to its end at its eased progress,
        // as the track's adapter does (LerpUnclamped). from, to and values hold count * components floats.
        // stop also tells the write loop how much it must read (ValuePages.WriteTimeline): 0 when the
        // binding only takes its value, 1 or 2 when it ends, 3 when the loop has to look at its loop
        // count (it has completed loops, or a delay withholds its value). A page runs only forward
        // (dt >= 0) and is built again after a seek, so a binding with no completed loop also has
        // none in the page's counts: comparing with them here cost more than the write loop saves.
        [BurstCompile(CompileSynchronously = true, FloatMode = FloatMode.Strict)]
        internal static void EvaluateTimelineComponents([NoAlias] TimelineCurve* curves, [NoAlias] int* order, [NoAlias] double* stamps,
            [NoAlias] float* from, [NoAlias] float* to, [NoAlias] float* values, [NoAlias] int* loops, [NoAlias] byte* stop,
            int count, int components, double dt, int gather)
        {
            // gather: from and to hold every slot's values (ValueStore) and are read by slot, not by i.
            for (int i = 0; i < count; i++)
            {
                int slot = order[i];
                int src = gather != 0 ? slot : i;
                stop[i] = 0;
                if (slot < 0)
                {
                    loops[i] = 0;
                    continue;
                }
                double time = stamps[slot] + dt;
                ref var curve = ref curves[i];
                if (!(time >= 0 && time < curve.Duration))
                {
                    // An untimed binding that reaches its end: its last value is the one Seek writes
                    // there (the end of its easing), and the page may end it itself (stop 2).
                    if (curve.Timed == 0 && time >= curve.Duration)
                    {
                        stop[i] = 2;
                        Lerp(from, to, values, i, src, components, EaseUtility.Evaluate(1f, curve.Ease));
                    }
                    else stop[i] = 1;
                    continue;
                }
                float t;
                int completed = 0;
                bool withheld = false;
                if (curve.Timed == 0) t = EaseUtility.Evaluate((float)(time / curve.Duration), curve.Ease);
                else if (curve.Timed == 2)
                {
                    double elapsed = time - curve.Delay;
                    float length = curve.Length;
                    if (length > 0 ? elapsed >= length : elapsed > 0) { stop[i] = 1; continue; }
                    t = EaseUtility.Evaluate(length > 0 ? (float)System.Math.Max(0, System.Math.Min(1, elapsed / length)) : 0, curve.Ease);
                    withheld = elapsed < 0 && curve.SkipDelay != 0;
                }
                else
                {
                    t = TimelineMath.Sample(time, false, curve.Length, curve.Delay, curve.Loops, curve.DelayType, curve.LoopType,
                        ref curve, out completed, out bool delayed, out bool ended);
                    if (ended) { stop[i] = 1; continue; }
                    withheld = delayed && curve.SkipDelay != 0;
                }
                loops[i] = withheld ? completed | int.MinValue : completed;
                if (withheld || completed != 0) stop[i] = 3;
                Lerp(from, to, values, i, src, components, t);
            }
        }

        // The adapters' LerpUnclamped, component by component.
        // Writes value i from the start and end values at src.
        static void Lerp(float* from, float* to, float* values, int i, int src, int components, float t)
        {
            switch (components)
            {
                case 4: ((float4*)values)[i] = math.lerp(((float4*)from)[src], ((float4*)to)[src], t); break;
                case 3: ((float3*)values)[i] = math.lerp(((float3*)from)[src], ((float3*)to)[src], t); break;
                case 2: ((float2*)values)[i] = math.lerp(((float2*)from)[src], ((float2*)to)[src], t); break;
                default: values[i] = math.lerp(from[src], to[src], t); break;
            }
        }

        // Samples every binding of a page run from its own time, marking the ones that leave their range.
        [BurstCompile(CompileSynchronously = true, FloatMode = FloatMode.Strict)]
        // Also lists the ones that leave their range in ends, by their position in this run, and
        // returns how many there are.
        internal static int EvaluateStaggeredAll([NoAlias] FloatCurve* curves, [NoAlias] int* order, [NoAlias] double* stamps,
            [NoAlias] float* speeds, [NoAlias] float* output, [NoAlias] byte* stop, [NoAlias] int* ends, int count, double dt)
        {
            int ending = 0;
            for (int i = 0; i < count; i++)
            {
                int slot = order[i];
                stop[i] = 0;
                if (slot < 0)
                {
                    output[i] = 0;
                    continue;
                }
                double time = stamps[slot] + (speeds == null ? dt : dt * speeds[i]);
                var curve = curves[i];
                if (!(time >= 0 && time < curve.Duration))
                {
                    stop[i] = 1;
                    ends[ending++] = i;
                    continue;
                }
                output[i] = Lerp(curve, curve.Progress(time));
            }
            return ending;
        }

        // Each property advances from its own time by dt. Returns how many precede the first one that ends.
        [BurstCompile(CompileSynchronously = true, FloatMode = FloatMode.Strict)]
        internal static int InterpolateComponentsStaggered([NoAlias] float* from, [NoAlias] float* to, [NoAlias] float* values,
            [NoAlias] FloatCurve* curves, [NoAlias] int* order, [NoAlias] double* stamps, [NoAlias] double* clock,
            double dt, int count, int components, int gather)
        {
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
                if (!(time >= 0 && time < curve.Duration)) return i;
                clock[i] = time;
                Lerp(from, to, values, i, gather != 0 ? slot : i, components, curve.Progress(time));
            }
            return count;
        }

        static float Lerp(FloatCurve curve, float t) => t == 1f ? curve.To : curve.From + (curve.To - curve.From) * t;

        [BurstCompile(CompileSynchronously = true, FloatMode = FloatMode.Strict)]
        internal static void InterpolateComponents([NoAlias] float* from, [NoAlias] float* to,
            [NoAlias] float* values, int length, float progress)
        {
            for (int i = 0; i < length; i++) values[i] = from[i] + (to[i] - from[i]) * progress;
        }

        // InterpolateComponents for start and end values read by slot (ValueStore); removed roots are skipped.
        [BurstCompile(CompileSynchronously = true, FloatMode = FloatMode.Strict)]
        internal static void InterpolateComponentsGathered([NoAlias] float* from, [NoAlias] float* to,
            [NoAlias] float* values, [NoAlias] int* order, int count, int components, float progress)
        {
            for (int i = 0; i < count; i++)
            {
                int slot = order[i];
                if (slot < 0) continue;
                float* a = from + slot * components, b = to + slot * components, v = values + i * components;
                for (int c = 0; c < components; c++) v[c] = a[c] + (b[c] - a[c]) * progress;
            }
        }

        [BurstCompile(CompileSynchronously = true, FloatMode = FloatMode.Strict)]
        internal static void InterpolateComponentsVaried([NoAlias] float* from, [NoAlias] float* to,
            [NoAlias] float* values, [NoAlias] FloatCurve* curves, double time, int count, int components, [NoAlias] int* order)
        {
            // order: start and end values read by slot (ValueStore); removed roots are skipped.
            if (order != null)
            {
                for (int i = 0; i < count; i++)
                    if (order[i] >= 0) Lerp(from, to, values, i, order[i], components, curves[i].Progress(time));
                return;
            }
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
