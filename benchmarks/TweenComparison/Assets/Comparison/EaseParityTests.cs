using System;
using MeatMotion;
using NUnit.Framework;
using UnityEngine;

namespace TweenPerformance
{
    public sealed class EaseParityTests
    {
        [Test]
        public void BuiltinsMatchLitMotionInSharedAndMixedBlocks()
        {
            using var world = new MotionWorld();
            var curves = (LitMotion.Ease[])Enum.GetValues(typeof(LitMotion.Ease));
            int builtins = Array.IndexOf(curves, LitMotion.Ease.CustomAnimationCurve);
            var targets = TestClass.CreateArray(256 * (builtins + 1));
            var reference = new LitMotion.Ease[targets.Length];
            for (int i = 0; i < targets.Length; i++)
            {
                reference[i] = curves[i / 256 == builtins ? i % builtins : i / 256];
                var ease = (Easing)Enum.Parse(typeof(Easing), reference[i].ToString());
                Assert.AreEqual((int)reference[i], (int)Enum.Parse(typeof(Ease), reference[i].ToString()));
                MMotion.Create(0f, 1, 1).WithEase(ease).WithScheduler(world)
                    .Bind(targets[i], (value, target) => target.Value = value);
            }
            for (int step = 0; step <= 64; step++)
            {
                world.Tick(step == 0 ? 0 : 1d / 64);
                for (int i = 0; i < targets.Length; i++)
                {
                    float expected = LitMotion.EaseUtility.Evaluate(step / 64f, reference[i]);
                    if (i % 256 == 0)
                        Assert.That(EaseUtility.Evaluate(step / 64f, (Ease)reference[i]), Is.EqualTo(expected).Within(3e-6f));
                    if (Mathf.Abs(targets[i].Value - expected) > 3e-6f || float.IsNaN(targets[i].Value))
                        Assert.Fail($"{reference[i]}, track {i}, step {step}: {targets[i].Value} vs {expected}");
                }
            }
        }

        [Test]
        public void AnimationCurveIsCapturedAtBindAndHonorsNonstandardEndpoints()
        {
            using var world = new MotionWorld();
            var curve = AnimationCurve.EaseInOut(0, -0.25f, 1, 1.5f);
            float value = 0, expected = 0;
            var actual = MMotion.Create(1f, 5, 2).WithScheduler(world).WithEase(curve).Bind(v => value = v);
            var reference = LitMotion.LMotion.Create(1f, 5f, 2).WithEase(curve).Bind(v => expected = v);
            try
            {
                Assert.AreEqual(expected, value);
                curve.keys = AnimationCurve.Linear(0, 0, 1, 1).keys;
                foreach (double time in new[] { 0.125, 0.75, 1.75, 0.25 })
                {
                    actual.Time = reference.Time = time;
                    Assert.That(value, Is.EqualTo(expected).Within(1e-4));
                }
                actual.Complete();
                LitMotion.MotionHandleExtensions.Complete(reference);
                Assert.That(value, Is.EqualTo(expected).Within(1e-4));
            }
            finally { LitMotion.MotionDispatcher.Clear(); }
        }
    }
}
