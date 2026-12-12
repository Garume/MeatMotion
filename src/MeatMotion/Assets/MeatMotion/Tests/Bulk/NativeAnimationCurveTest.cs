using System;
using MeatMotion.Bulk.Collections;
using NUnit.Framework;
using Unity.Collections;
using UnityEngine;
using UnityEngine.TestTools.Utils;

namespace MeatMotion.Bulk.Tests.Runtime
{
    public class NativeAnimationCurveTest
    {
        [TestCase(WrapMode.Default)]
        [TestCase(WrapMode.Once)]
        [TestCase(WrapMode.ClampForever)]
        [TestCase(WrapMode.Loop)]
        [TestCase(WrapMode.PingPong)]
        public void WrappingUsesTheActualIntervalBetweenTheFirstAndLastKey(WrapMode mode)
        {
            foreach (float start in new[] { 0.25f, -0.75f, 0f })
            {
                var curve = AnimationCurve.Linear(start, 0f, start + 0.5f, 1f);
                curve.preWrapMode = mode;
                curve.postWrapMode = mode;
                using var native = new NativeAnimationCurve(curve, Allocator.Temp);
                using var raw = new UnsafeAnimationCurve(curve, Allocator.Temp);
                for (int i = -16; i <= 24; i++)
                {
                    float time = start + i / 16f;
                    float expected = curve.Evaluate(time);
                    string context = $"{mode}, first key at {start}, sample at {time}";
                    Assert.That(raw.Evaluate(time), Is.EqualTo(expected).Within(0.00001f), context);
                    Assert.That(native.Evaluate(time), Is.EqualTo(expected).Within(0.00001f), context);
                }
            }
        }

        [Test]
        public void ConstantSegmentsReachTheNewValueAtTheNextKey()
        {
            var curve = new AnimationCurve(
                new Keyframe(0f, 2f, 0f, float.PositiveInfinity),
                new Keyframe(0.5f, 3f, 0f, float.PositiveInfinity),
                new Keyframe(1f, 5f, 0f, 0f));
            using var raw = new UnsafeAnimationCurve(curve, Allocator.Temp);
            foreach (float time in new[] { 0f, 0.499f, 0.5f, 0.501f, 0.999f, 1f, 1.1f })
                Assert.That(raw.Evaluate(time), Is.EqualTo(curve.Evaluate(time)), $"At {time}");
        }

        [Test]
        public unsafe void OnlyStrictlyIncreasingKeyTimesCanSkipSorting()
        {
            Keyframe* keys = stackalloc Keyframe[3];
            keys[0] = new Keyframe(-1f, 0f);
            keys[1] = new Keyframe(0f, 0.5f);
            keys[2] = new Keyframe(0.1f, 1f);
            Assert.That(NativeAnimationCurveHelper.IsIncreasing(keys, 3), Is.True);

            foreach (float time in new[] { 0f, -0f, -0.1f, float.NaN })
            {
                keys[2].time = time;
                Assert.That(NativeAnimationCurveHelper.IsIncreasing(keys, 3), Is.False);
            }
        }

        [TestCase(WrapMode.ClampForever)]
        [TestCase(WrapMode.Loop)]
        [TestCase(WrapMode.PingPong)]
        public void CachedSegmentsMatchFreshSearchAcrossSeeksAndReuse(WrapMode wrap)
        {
            MotionCurve free = default;
            var rng = new System.Random(191);
            foreach (var count in new[] { 0, 1, 2, 25, 2, 1, 0, 11, 50, 51, 74 })
            {
                var keys = new Keyframe[count];
                for (int i = 0; i < count; ++i)
                {
                    keys[i] = new Keyframe(i * 0.125f, (float)rng.NextDouble(),
                        (float)rng.NextDouble(), i % 7 == 5 ? float.PositiveInfinity : (float)rng.NextDouble())
                    {
                        weightedMode = (WeightedMode)(i % 4),
                        inWeight = 0.44f, outWeight = 0.21f
                    };
                }
                var curve = new AnimationCurve(keys) { preWrapMode = wrap, postWrapMode = wrap };
                using var direct = new UnsafeAnimationCurve(curve, Allocator.Temp);
                var cached = (count & 1) == 0
                    ? MotionCurve.Create(ref free, Allocator.Temp, curve)
                    : MotionCurve.Create(ref free, Allocator.Temp, in direct);
                void Check(float time)
                {
                    float x = direct.Evaluate(time);
                    float y = cached.Evaluate(time);
                    if (BitConverter.SingleToInt32Bits(x) != BitConverter.SingleToInt32Bits(y))
                        Assert.Fail($"{count} keys with {wrap} at {time:R}: {x:R} vs {y:R}");
                }
                for (int i = -24; i <= 224; ++i) Check(i / 64f);
                for (int i = 224; i >= -24; --i) Check(i / 64f);
                for (int i = 0; i < 512; ++i) Check((float)(rng.NextDouble() * 8 - 4));
                cached.Return(ref free);
            }
        }

        [Test]
        public void ZeroAndOneKeyHaveNoSegmentToInterpolate()
        {
            foreach (var curve in new[] { new AnimationCurve(), new AnimationCurve(new Keyframe(0.25f, 0.7f)) })
            {
                using var native = new NativeAnimationCurve(curve, Allocator.Temp);
                using var raw = new UnsafeAnimationCurve(curve, Allocator.Temp);
                foreach (float t in new[] { -1f, 0f, 0.25f, 1f, 4f })
                {
                    Assert.That(native.Evaluate(t), Is.EqualTo(curve.Evaluate(t)));
                    Assert.That(raw.Evaluate(t), Is.EqualTo(curve.Evaluate(t)));
                }
            }
        }

        [TestCase(0f, 1f / 3f)]
        [TestCase(1f / 3f, 0f)]
        [TestCase(0f, 0f)]
        [TestCase(1f, 1f)]
        public void StationaryBezierTimeStillHasAFiniteValue(float outgoing, float incoming)
        {
            // Tangents with zero weight may put both x and dx exactly at the
            // target at an endpoint. Two unit weights do the same at t = 0.5.
            var curve = new AnimationCurve(
                new Keyframe(0f, -1f, 0f, 1.5f) { weightedMode = WeightedMode.Out, outWeight = outgoing },
                new Keyframe(1f, 2f, -0.5f, 0f) { weightedMode = WeightedMode.In, inWeight = incoming })
            {
                preWrapMode = WrapMode.ClampForever,
                postWrapMode = WrapMode.ClampForever
            };
            using var raw = new UnsafeAnimationCurve(curve, Allocator.Temp);
            using var native = new NativeAnimationCurve(curve, Allocator.Temp);
            var dispatcher = new ManualMotionDispatcher();
            try
            {
                float bound = float.NaN;
                var handle = LMotion.Create(0f, 1f, 1f).WithScheduler(dispatcher.Scheduler)
                    .WithEase(curve).WithLoops(-1, LoopType.Incremental).Bind(v => bound = v);
                foreach (float t in new[] { 0f, 0.25f, 0.5f, 0.75f, 1f, 0.5f, 0f })
                {
                    float expected = curve.Evaluate(t);
                    Assert.That(raw.Evaluate(t), Is.EqualTo(expected).Within(0.00001f), $"Unsafe at {t}");
                    Assert.That(native.Evaluate(t), Is.EqualTo(expected).Within(0.00001f), $"Native at {t}");
                    handle.Time = t;
                    // At a boundary an incremental loop adds the new first value.
                    if (t == 1f) expected += curve.Evaluate(0f);
                    Assert.That(bound, Is.EqualTo(expected).Within(0.00001f), $"Bound at {t}");
                }
            }
            finally { dispatcher.Reset(); }
        }

        [Test]
        public void ReusedCurvesHaveIndependentSegmentsAndIncrementalEndpoints()
        {
            var dispatcher = new ManualMotionDispatcher();
            try
            {
                // Keep the storage alive while every other snapshot is freed,
                // resized or replaced by a curve with the same key times.
                LMotion.Create(0f, 1f, 1000f).WithScheduler(dispatcher.Scheduler).RunWithoutBinding();
                var handles = new MotionHandle[23];
                var values = new float[handles.Length];
                var curves = new AnimationCurve[handles.Length];

                for (int pass = 0; pass < 9; ++pass)
                {
                    for (int i = 0; i < handles.Length; ++i)
                    {
                        int count = pass % 3 == 0 ? 3 : 2 + (i * 7 + pass * 3) % 41;
                        var keys = new Keyframe[count];
                        for (int k = 0; k < count; ++k)
                        {
                            float t = (float)k / (count - 1);
                            float y = (i - pass) * 0.125f + t * (1 + pass);
                            keys[k] = new Keyframe(t, y, 0.5f, -0.25f);
                        }
                        if ((i + pass) % 4 == 0) keys[count - 1].value = 0f;
                        var curve = curves[i] = new AnimationCurve(keys) { postWrapMode = WrapMode.ClampForever };
                        int index = i;
                        handles[i] = LMotion.Create(0f, 1f, 1f).WithScheduler(dispatcher.Scheduler)
                            .WithEase(curve).WithImmediateBind((i & 1) == 0)
                            .WithLoops(-1, LoopType.Incremental).Bind(x => values[index] = x);
                    }

                    dispatcher.Update(0.375);
                    dispatcher.Update(1.0);
                    dispatcher.Update(1.0);
                    for (int i = 0; i < handles.Length; ++i)
                    {
                        float expected = 2 * curves[i].Evaluate(1f) + curves[i].Evaluate(0.375f);
                        Assert.That(values[i], Is.EqualTo(expected).Within(0.0001f), $"Pass {pass}, motion {i}");
                        handles[i].Cancel();
                    }
                    dispatcher.Update(0.125);
                }
            }
            finally { dispatcher.Reset(); }
        }

        [Test]
        public void ChangingCurvesSurviveCompactionAndStorageReuse()
        {
            var dispatcher = new ManualMotionDispatcher();
            try
            {
                float persistent = -1;
                var first = LMotion.Create(0f, 1f, 100f).WithScheduler(dispatcher.Scheduler)
                    .WithEase(AnimationCurve.Constant(0f, 1f, 0.3f)).RunWithoutBinding();
                LMotion.Create(0f, 1f, 100f).WithScheduler(dispatcher.Scheduler)
                    .WithEase(AnimationCurve.Linear(0f, 0f, 1f, 1f)).Bind(v => persistent = v);
                first.Cancel();
                dispatcher.Update(0.125);
                for (int pass = 0; pass < 24; pass++)
                {
                    int count = 2 + (pass * 19) % 41;
                    var keys = new Keyframe[count];
                    for (int j = 0; j < count; j++)
                        keys[j] = new Keyframe((float)j / (count - 1), (pass + j) * 0.125f);
                    var curve = new AnimationCurve(keys);
                    float expected = curve.Evaluate(0.375f);
                    float value = -1;
                    var handle = LMotion.Create(0f, 1f, 1f).WithScheduler(dispatcher.Scheduler)
                        .WithEase(curve).WithImmediateBind(pass % 2 == 0).Bind(v => value = v);
                    curve.keys = Array.Empty<Keyframe>();
                    dispatcher.Update(0.375);
                    Assert.That(value, Is.EqualTo(expected).Within(0.00001f));
                    handle.Cancel();
                    dispatcher.Update(0.125);
                    Assert.That(persistent, Is.EqualTo((float)dispatcher.Time / 100f).Within(0.00001f));
                }
            }
            finally { dispatcher.Reset(); }
        }

        [Test]
        public void Test_NativeAnimationCurve_Evaluate()
        {
            var curve = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);
            using var native = new NativeAnimationCurve(curve, Allocator.Temp);
            for (int i = 0; i < 100; i++)
            {
                var t = Mathf.InverseLerp(0, 99, i);
                Assert.That(curve.Evaluate(t), Is.EqualTo(native.Evaluate(t)).Using(FloatEqualityComparer.Instance));
            }
        }

        [Test]
        public void Test_UnsafeAnimationCurve_Evaluate()
        {
            var curve = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);
            using var native = new UnsafeAnimationCurve(curve, Allocator.Temp);
            for (int i = 0; i < 100; i++)
            {
                var t = Mathf.InverseLerp(0, 99, i);
                Assert.That(curve.Evaluate(t), Is.EqualTo(native.Evaluate(t)).Using(FloatEqualityComparer.Instance));
            }
        }

        [TestCase(WeightedMode.None)]
        [TestCase(WeightedMode.In)]
        [TestCase(WeightedMode.Out)]
        [TestCase(WeightedMode.Both)]
        public void Test_CurveEvaluationMatchesUnityAcrossSegments(WeightedMode weightedMode)
        {
            var keys = new[]
            {
                new Keyframe(0f, 0f, 0f, 2f),
                new Keyframe(0.19f, 0.47f, 1f, -0.25f),
                new Keyframe(0.54f, 0.35f, 0f, 1.2f),
                new Keyframe(1f, 1f, 1f, 0f)
            };
            for (int i = 0; i < keys.Length; i++)
            {
                keys[i].weightedMode = weightedMode;
                keys[i].inWeight = 0.21f;
                keys[i].outWeight = 0.48f;
            }

            var curve = new AnimationCurve(keys);
            using var native = new NativeAnimationCurve(curve, Allocator.Temp);
            using var unsafeCurve = new UnsafeAnimationCurve(curve, Allocator.Temp);

            foreach (var key in keys) AssertSample(key.time);
            for (int i = 0; i <= 256; i++) AssertSample(i / 256f);

            void AssertSample(float time)
            {
                var expected = curve.Evaluate(time);
                Assert.That(native.Evaluate(time), Is.EqualTo(expected).Within(0.00001f));
                Assert.That(unsafeCurve.Evaluate(time), Is.EqualTo(expected).Within(0.00001f));
            }
        }

#if ENABLE_UNITY_COLLECTIONS_CHECKS
        [Test]
        public void Test_NativeAnimationCurve_Dispose()
        {
            var curve = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);
            var native = new NativeAnimationCurve(curve, Allocator.Temp);

            native.Dispose();

            try
            {
                native.Evaluate(0f);
            }
            catch (ObjectDisposedException)
            {
                return;
            }

            Assert.Fail();
        }

        [Test]
        public void Test_NativeAnimationCurve_Dispose_RewindableAllocator()
        {
            var curve = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);
            var allocator = RewindableAllocatorFactory.CreateAllocator();
            var native = new NativeAnimationCurve(curve, allocator.Allocator.Handle);

            allocator.Allocator.Rewind();

            try
            {
                native.Evaluate(0f);
            }
            catch (ObjectDisposedException)
            {
                return;
            }

            Assert.Fail();
        }
#endif
    }
}
