using System.Collections.Generic;
using Unity.Burst;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Mathematics;
using UnityEngine;

namespace MeatMotion.Bulk.Collections
{
    internal readonly struct KeyframeComparer : IComparer<Keyframe>
    {
        public readonly int Compare(Keyframe keyframe1, Keyframe keyframe2) => keyframe1.time.CompareTo(keyframe2.time);
    }

    [BurstCompile]
    internal unsafe static class NativeAnimationCurveHelper
    {
        static readonly float4x4 curveMatrix = new
        (
            1, 0, 0, 0,
            -3, 3, 0, 0,
            3, -6, 3, 0,
            -1, 3, -3, 1
        );

        static readonly float3x3 curveMatrixPrime = new
        (
            1, 0, 0,
            -2, 2, 0,
            1, -2, 1
        );

        // Unity usually supplies increasing key times. Keep the sort for ties,
        // unordered input and NaNs, where it can affect which interval is chosen.
        internal static bool IsIncreasing(Keyframe* keys, int length)
        {
            for (int i = 1; i < length; i++)
                if (!(keys[i - 1].time < keys[i].time)) return false;
            return true;
        }

        [BurstCompile]
        public static float Evaluate(Keyframe* ptr, int length, WrapMode preWrapMode, WrapMode postWrapMode, float time)
        {
            return EvaluateCached(ptr, length, preWrapMode, postWrapMode, time, null);
        }

        [BurstCompile]
        internal static float EvaluateCached(Keyframe* ptr, int length, WrapMode preWrapMode, WrapMode postWrapMode, float time, Segment* cache)
        {
            if (length == 0) return 0f;
            if (length == 1) return ptr[0].value;
            time = WrapTime(ptr, length, preWrapMode, postWrapMode, time);
            // Seek, reverse playback and wrapping can jump anywhere in the curve. At a
            // key, use the same search as a fresh evaluation, even for duplicate times.
            if (cache != null && cache->Start < time && time < cache->End)
                return cache->Sample(time);

            Keyframe keyframe = default;
            keyframe.time = time;
            int index = math.clamp(GetInsertionIndexForSortedArray(ptr, length, ref keyframe), 1, length - 1);
            return Evaluate(time, ref ptr[index - 1], ref ptr[index], cache);
        }

        static int GetInsertionIndexForSortedArray(Keyframe* ptr, int length, ref Keyframe keyframe)
        {
            var list = new UnsafeList<Keyframe>(ptr, length);
            var index = list.BinarySearch(keyframe, default(KeyframeComparer));
            if (index < 0) index = ~index;
            return index;
        }

        static float WrapTime(Keyframe* ptr, int length, WrapMode preWrapMode, WrapMode postWrapMode, float time)
        {
            float first = ptr[0].time;
            float last = ptr[length - 1].time;
            if (time >= first && time < last) return time;

            float duration = last - first;
            if (!(duration > 0f)) return first;
            switch (time < first ? preWrapMode : postWrapMode)
            {
                case WrapMode.Default:
                case WrapMode.Loop:
                    // A negative remainder must wrap to the end of the interval.
                    float offset = (time - first) % duration;
                    return first + (offset < 0f ? offset + duration : offset);
                case WrapMode.PingPong:
                    return first + Mathf.PingPong(time - first, duration);
                default:
                    return time < first ? first : last;
            }
        }

        const float DefaultWeight = 1f / 3f;

        // Keys are immutable for the lifetime of a bound motion. Within an open
        // interval the value polynomial is the same even after reversing playback.
        internal struct Segment
        {
            internal float Start, End, OutWeight, InWeight;
            internal float4 Y;

            internal readonly float Sample(float time)
            {
                float duration = End - Start;
                float t = (time - Start) / duration;
                // With both weights at one third, Bezier time is linear in t.
                if (!(OutWeight == DefaultWeight && InWeight == DefaultWeight &&
                    t >= 0f && t <= 1f && duration > 0f && math.isfinite(duration)))
                {
                    float bottom = 0f, top = 1f, diff = float.MaxValue;
                    float4 x = new(Start, Start + OutWeight * duration, End - InWeight * duration, End);
                    float4 coefficients = math.mul(curveMatrix, x);
                    GetTWithNewtonMethod(time, in x, in coefficients, ref t, ref bottom, ref top, ref diff);
                    GetTWithBisectionMethod(time, in coefficients, ref t, ref bottom, ref top, ref diff);
                }
                return CubicBezier(in Y, t);
            }
        }

        static float Evaluate(float time, ref Keyframe keyframe, ref Keyframe nextKeyframe, Segment* cache)
        {
            if (!math.isfinite(keyframe.outTangent) || !math.isfinite(nextKeyframe.inTangent))
            {
                return time >= nextKeyframe.time ? nextKeyframe.value : keyframe.value;
            }
            float duration = nextKeyframe.time - keyframe.time;
            float outWeight = (keyframe.weightedMode & WeightedMode.Out) != 0 ? keyframe.outWeight : DefaultWeight;
            float inWeight = (nextKeyframe.weightedMode & WeightedMode.In) != 0 ? nextKeyframe.inWeight : DefaultWeight;
            float4 y = new(keyframe.value, keyframe.value + outWeight * keyframe.outTangent * duration,
                nextKeyframe.value - inWeight * nextKeyframe.inTangent * duration, nextKeyframe.value);
            var segment = new Segment
            {
                Start = keyframe.time,
                End = nextKeyframe.time,
                OutWeight = outWeight,
                InWeight = inWeight,
                Y = math.mul(curveMatrix, y)
            };
            if (cache != null && duration > 0f && math.isfinite(duration)) *cache = segment;
            return segment.Sample(time);
        }

        static float CubicBezier(in float4 curveMatrix, float t)
        {
            float tt = t * t;
            float4 powerSeries = new(1, t, tt, tt * t);
            return math.dot(powerSeries, curveMatrix);
        }

        static float CubicBezier(in float3 curveMatrix, float t)
        {
            float3 powerSeries = new(1, t, t * t);
            return math.dot(powerSeries, curveMatrix);
        }

        static void GetTWithBisectionMethod(float time, in float4 curveXCoords, ref float t, ref float tBottom, ref float tTop, ref float diff)
        {
            const float accuracy = 0.0000001f;
            const int maxIterationCount = 20;
            int iterationCount = 0;
            while (diff > accuracy && iterationCount < maxIterationCount)
            {
                iterationCount++;
                t = (tTop + tBottom) * 0.5f;
                float x = CubicBezier(in curveXCoords, t);
                diff = math.abs(x - time);
                UpdateTLimits(x, time, t, ref tBottom, ref tTop);
            }
        }

        static void GetTWithNewtonMethod(float time, in float4 xCoords, in float4 curveXCoords, ref float t, ref float tBottom, ref float tTop, ref float diff)
        {
            const float accuracy = 0.0000001f;
            const int maxIterationCount = 20;
            int iterationCount = 0;

            // A cubic has a quadratic first derivative and a linear second derivative.
            float3 primeCoords = (xCoords.yzw - xCoords.xyz) * 3f;
            float2 primePrimeCoords = (primeCoords.yz - primeCoords.xy) * 2f;
            float3 curvePrimeCoords = math.mul(curveMatrixPrime, primeCoords);
            while (diff > accuracy && iterationCount < maxIterationCount)
            {
                iterationCount++;
                float x;
                float newT = UseNewtonMethod(curveXCoords, time, t, curvePrimeCoords, primePrimeCoords, out x);
                float newDiff = math.abs(x - time);
                // Non-finite steps also fall back to the bounded search.
                if (!(newT >= 0f && newT <= 1f) || newDiff > diff)
                {
                    break;
                }
                diff = newDiff;
                UpdateTLimits(x, time, t, ref tBottom, ref tTop);
                t = newT;
            }
        }

        static float UseNewtonMethod(float4 curveCoords, float coord, float t, float3 curvePrimeCoords, float2 primePrimeCoords, out float coordAtT)
        {
            coordAtT = CubicBezier(in curveCoords, t);
            // At an exact root with a stationary time derivative, Newton's
            // correction would be 0/0 (endpoint weight 0, or both weights 1).
            if (coordAtT == coord) return t;
            float coordPrimeAtT = CubicBezier(in curvePrimeCoords, t);
            float coordPrimePrimeAtT = (1f - t) * primePrimeCoords.x + t * primePrimeCoords.y;
            float coordAtTMinusCoord = coordAtT - coord;
            float fAtT = coordAtTMinusCoord * coordPrimeAtT;
            float fPrimeAtT = coordAtTMinusCoord * coordPrimePrimeAtT + coordPrimeAtT * coordPrimeAtT;
            return t - (fAtT / fPrimeAtT);
        }

        static void UpdateTLimits(float x, float time, float t, ref float tBottom, ref float tTop)
        {
            if (x > time)
            {
                tTop = math.clamp(t, tBottom, tTop);
            }
            else
            {
                tBottom = math.clamp(t, tBottom, tTop);
            }
        }
    }
}
