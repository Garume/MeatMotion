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
