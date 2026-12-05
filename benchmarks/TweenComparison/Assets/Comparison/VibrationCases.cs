using MeatMotion;
using NUnit.Framework;
using Unity.PerformanceTesting;
using UnityEngine;

namespace TweenPerformance
{
    public class VibrationCases
    {
        sealed class Target { public Vector3 Value; }

        [TestCase(1), TestCase(2), TestCase(3)]
        public void ShakeTracksMatchAcrossNoiseCellsAndNegativeProgress(int axes)
        {
            using var world = new MotionWorld();
            var lit = new LitMotion.ManualMotionDispatcher();
            var actual = new Vector3[521];
            var expected = new Vector3[521];
            try
            {
                for (int i = 0; i < actual.Length; i++)
                {
                    int k = i;
                    var options = new ShakeOptions { Frequency = i % 17 - 4, DampingRatio = 0.0625f,
                        RandomSeed = (uint)(i * 7919), ShakeMode = i % 7 == 0 ? ShakeMode.Random : ShakeMode.PerlinNoise };
                    var o = new LitMotion.ShakeOptions { Frequency = options.Frequency, DampingRatio = options.DampingRatio,
                        RandomSeed = options.RandomSeed, ShakeMode = (LitMotion.ShakeMode)options.ShakeMode };
                    float duration = 1f + (i % 5) * 0.125f;
                    if (axes == 1)
                    {
                        MMotion.Shake.Create(1f, 3f, duration).WithScheduler(world).WithEase(Easing.InBack)
                            .WithOptions(options).Bind(v => actual[k].x = v);
                        LitMotion.LMotion.Shake.Create(1f, 3f, duration).WithScheduler(lit.Scheduler).WithEase(LitMotion.Ease.InBack)
                            .WithOptions(o).Bind(v => expected[k].x = v);
                    }
                    else if (axes == 2)
                    {
                        MMotion.Shake.Create(Vector2.one, new Vector2(3, -2), duration).WithScheduler(world)
                            .WithEase(Easing.InBack).WithOptions(options).Bind(v => actual[k] = v);
                        LitMotion.LMotion.Shake.Create(Vector2.one, new Vector2(3, -2), duration).WithScheduler(lit.Scheduler)
                            .WithEase(LitMotion.Ease.InBack).WithOptions(o).Bind(v => expected[k] = v);
                    }
                    else
                    {
                        MMotion.Shake.Create(Vector3.one, new Vector3(3, -2, 4), duration).WithScheduler(world)
                            .WithEase(Easing.InBack).WithOptions(options).Bind(v => actual[k] = v);
                        LitMotion.LMotion.Shake.Create(Vector3.one, new Vector3(3, -2, 4), duration).WithScheduler(lit.Scheduler)
                            .WithEase(LitMotion.Ease.InBack).WithOptions(o).Bind(v => expected[k] = v);
                    }
                }
                for (int frame = 1; frame <= 96; frame++)
                {
                    world.Tick(1d / 64);
                    lit.Update(1d / 64);
                    for (int i = 0; i < actual.Length; i++)
                        if (!((actual[i] - expected[i]).sqrMagnitude <= 1e-8f))
                            Assert.Fail($"frame={frame}, seed index={i}, {actual[i]} vs {expected[i]}");
                }
            }
            finally { lit.Reset(); }
        }

        [TestCase(0), TestCase(1), TestCase(2)]
        public void PunchAndBothShakeModesMatchOnSeek(int mode)
        {
            using var world = new MotionWorld();
            var lit = new LitMotion.ManualMotionDispatcher();
            try
            {
                var actual = new Target();
                var expected = new Target();
                var h = Create(world, mode, 19, actual);
                var reference = Create(lit, mode, 19, expected);
                foreach (double t in new[] { 0, 1.0625, 3.125, 5.5, 0.8125, 27.7, 1.0625 })
                {
                    h.Time = reference.Time = t;
                    Assert.That((actual.Value - expected.Value).magnitude, Is.LessThan(3e-5f), $"mode {mode} time {t}");
                }
                h.Complete();
                LitMotion.MotionHandleExtensions.Complete(reference);
                Assert.AreEqual(expected.Value, actual.Value);
            }
            finally { lit.Reset(); }
        }

        static MotionHandle Create(MotionWorld world, int mode, int index, Target target)
        {
            var start = new Vector3(index % 3, -2, 1);
            var strength = new Vector3(1, -3, 2);
            if (mode == 0) return MMotion.Punch.Create(start, strength, 32)
                .WithFrequency(7).WithDampingRatio(0.375f).WithScheduler(world).Bind(target, (v, obj) => obj.Value = v);
            return MMotion.Shake.Create(start, strength, 32).WithRandomSeed((uint)index)
                .WithFrequency(7).WithDampingRatio(0.375f).WithShakeMode(mode == 1 ? ShakeMode.Random : ShakeMode.PerlinNoise)
                .WithScheduler(world).Bind(target, (v, obj) => obj.Value = v);
        }

        static LitMotion.MotionHandle Create(LitMotion.ManualMotionDispatcher dispatcher, int mode, int index, Target target)
        {
            var start = new Vector3(index % 3, -2, 1);
            var strength = new Vector3(1, -3, 2);
            if (mode == 0) return LitMotion.LMotion.Punch.Create(start, strength, 32)
                .WithOptions(new LitMotion.PunchOptions { Frequency = 7, DampingRatio = 0.375f })
                .WithScheduler(dispatcher.Scheduler).Bind(target, (v, obj) => obj.Value = v);
            return LitMotion.LMotion.Shake.Create(start, strength, 32)
                .WithOptions(new LitMotion.ShakeOptions { Frequency = 7, DampingRatio = 0.375f, RandomSeed = (uint)index,
                    ShakeMode = mode == 1 ? LitMotion.ShakeMode.Random : LitMotion.ShakeMode.PerlinNoise })
                .WithScheduler(dispatcher.Scheduler).Bind(target, (v, obj) => obj.Value = v);
        }

        [TestCase(0, false), TestCase(0, true), TestCase(1, false), TestCase(1, true), TestCase(2, false), TestCase(2, true), Performance]
        public void Update4096(int mode, bool useLitMotion)
        {
            const double step = 1d / 64;
            using var world = new MotionWorld(4096);
            var lit = new LitMotion.ManualMotionDispatcher();
            var targets = new Target[4096];
            int ticks = 0;
            try
            {
                for (int i = 0; i < targets.Length; i++)
                {
                    targets[i] = new Target();
                    if (useLitMotion) Create(lit, mode, i, targets[i]);
                    else Create(world, mode, i, targets[i]);
                }
                Measure.Method(() =>
                {
                    if (useLitMotion) lit.Update(step);
                    else world.Tick(step);
                    ticks++;
                }).SampleGroup(new SampleGroup("Vibration update", SampleUnit.Millisecond))
                    .WarmupCount(16).MeasurementCount(25).IterationsPerMeasurement(8).Run();
                // Compare every result to the reference at the measured clock, outside timing.
                var expected = new Target();
                for (int i = 0; i < targets.Length; i++)
                {
                    var reference = Create(lit, mode, i, expected);
                    reference.Time = ticks * step;
                    Assert.That((targets[i].Value - expected.Value).magnitude, Is.LessThan(3e-5f));
                    LitMotion.MotionHandleExtensions.Cancel(reference);
                }
            }
            finally { lit.Reset(); }
        }
    }
}
