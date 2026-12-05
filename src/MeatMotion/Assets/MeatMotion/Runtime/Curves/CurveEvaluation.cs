using Unity.Burst;
using Unity.Mathematics;
using UnityEngine;

namespace MeatMotion.Collections
{
    // The coefficients depend only on the two keys. Bake them when the curve is copied.
    internal struct CurveSegment
    {
        internal float Time, Value, InverseDuration;
        float3 x, y;
        bool weighted;

        internal static unsafe void Bake(AnimationCurve curve, CurveSegment* output, int count)
        {
            if (count == 0) return;
            var left = curve[0]; // Unity exposes its keys in increasing time order.
            for (int i = 0; i < count - 1; i++)
            {
                var right = curve[i + 1];
                var segment = new CurveSegment { Time = left.time, Value = left.value };
                float duration = right.time - left.time;
                if (duration > 0 && math.isfinite(left.outTangent) && math.isfinite(right.inTangent))
                {
                    // LitMotion uses the stored incoming weight on right-hand Out and Both keys too.
                    float outgoing = (left.weightedMode & WeightedMode.Out) != 0 ? left.outWeight : 1f / 3f;
                    float incoming = right.weightedMode != WeightedMode.None ? right.inWeight : 1f / 3f;
                    float delta = right.value - left.value;
                    float slope0 = 3f * outgoing * left.outTangent * duration;
                    float slope1 = 3f * incoming * right.inTangent * duration;
                    segment.y = new float3(slope0, 3f * delta - 2f * slope0 - slope1, slope0 + slope1 - 2f * delta);
                    segment.InverseDuration = 1f / duration;
                    segment.weighted = outgoing != 1f / 3f || incoming != 1f / 3f;
                    segment.x = new float3(3f * outgoing, 3f * (1f - incoming - 2f * outgoing), 3f * (incoming + outgoing) - 2f);
                }
                output[i] = segment;
                left = right;
            }
            output[count - 1] = new CurveSegment { Time = left.time, Value = left.value };
        }

        internal readonly float At(float time)
        {
            if (InverseDuration == 0) return Value;
            float progress = math.saturate((time - Time) * InverseDuration);
            float u = weighted && progress > 0 && progress < 1 ? Solve(progress) : progress;
            return Value + u * (y.x + u * (y.y + u * y.z));
        }

        readonly float Solve(float progress)
        {
            float lo = 0, hi = 1, u = progress;
            for (int i = 0; i < 24; i++)
            {
                float error = u * (x.x + u * (x.y + u * x.z)) - progress;
                if (math.abs(error) < 1e-7f) break;
                if (error < 0) lo = u;
                else hi = u;
                float slope = x.x + u * (2f * x.y + u * 3f * x.z);
                float next = u - error / slope;
                u = next > lo && next < hi ? next : (lo + hi) * .5f;
            }
            return u;
        }
    }

    [BurstCompile]
    internal static unsafe class CurveLookup
    {
        [BurstCompile(CompileSynchronously = true)]
        internal static float Evaluate(CurveSegment* segments, int count, WrapMode before, WrapMode after, float time)
        {
            if (count == 0) return 0;
            if (count == 1) return segments[0].Value;
            float first = segments[0].Time, last = segments[count - 1].Time;
            bool pre = time < 0;
            if (pre || time > last)
            {
                var mode = pre ? before : after;
                if (mode == WrapMode.PingPong && last > first)
                {
                    float range = last - first;
                    time = range - math.abs(math.fmod(math.fmod(time, range * 2f) + range * 2f, range * 2f) - range);
                }
                else if (mode == WrapMode.Loop && last != 0) time = time % last - first;
                else time = pre || mode == WrapMode.Once ? 0 : last;
            }
            // Equally spaced keys can be located in one step. Verify the interval so
            // irregular keys, exact boundaries and stepped tangents keep the same sample.
            if (count > 2)
            {
                int index = (int)((time - first) * segments[0].InverseDuration);
                if ((uint)index < (uint)(count - 1) && segments[index].Time < time && time <= segments[index + 1].Time)
                    return segments[index].At(time);
            }
            int lo = 0, hi = count - 1;
            while (hi - lo > 1)
            {
                int mid = lo + ((hi - lo) >> 1);
                if (segments[mid].Time < time) lo = mid;
                else hi = mid;
            }
            return segments[lo].At(time);
        }
    }

    // Motions bound to the same unedited Unity curve can share the baked segments.
    // Capture again on edits; already-bound motions keep their original snapshot.
#if UNITY_6000_7_OR_NEWER
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup] // A weak cache, compared with its curve on every use.
#endif
    internal sealed unsafe class CurveSnapshot
    {
        sealed class Entry { internal CurveSnapshot Current; }
        static readonly System.Runtime.CompilerServices.ConditionalWeakTable<AnimationCurve, Entry> cache = new();
        readonly Keyframe[] keys;
        readonly CurveSegment[] segments;
        readonly WrapMode before, after;
        internal readonly float ImmediateProgress;

        CurveSnapshot(AnimationCurve source)
        {
            before = source.preWrapMode;
            after = source.postWrapMode;
            keys = source.keys;
            segments = new CurveSegment[keys.Length];
            fixed (CurveSegment* dst = segments) CurveSegment.Bake(source, dst, keys.Length);
            ImmediateProgress = source.Evaluate(0); // LitMotion's immediate bind uses Unity's evaluator.
        }

        internal static CurveSnapshot Capture(AnimationCurve source)
        {
            var entry = cache.GetValue(source, static _ => new Entry());
            if (entry.Current == null || !entry.Current.Matches(source)) entry.Current = new CurveSnapshot(source);
            return entry.Current;
        }

        bool Matches(AnimationCurve source)
        {
            if (source.length != keys.Length || source.preWrapMode != before || source.postWrapMode != after) return false;
            for (int i = 0; i < keys.Length; i++)
            {
                var a = keys[i];
                var b = source[i];
                if (a.time != b.time || a.value != b.value || a.inTangent != b.inTangent || a.outTangent != b.outTangent ||
                    a.weightedMode != b.weightedMode || a.inWeight != b.inWeight || a.outWeight != b.outWeight) return false;
            }
            return true;
        }

        internal float Evaluate(float time)
        {
            fixed (CurveSegment* ptr = segments) return CurveLookup.Evaluate(ptr, segments.Length, before, after, time);
        }
    }
}
