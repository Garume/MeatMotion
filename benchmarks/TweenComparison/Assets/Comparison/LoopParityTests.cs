using System;
using System.Collections.Generic;
using MeatMotion;
using NUnit.Framework;
using Unity.PerformanceTesting;

namespace TweenPerformance
{
    public sealed class LoopParityTests
    {
        [Test]
        public void DelaysReversalsAndCallbacksMatchDuringSeeksAndManualUpdates()
        {
            foreach (DelayType delay in Enum.GetValues(typeof(DelayType)))
            foreach (LoopType loop in Enum.GetValues(typeof(LoopType)))
            foreach (bool skip in new[] { false, true })
            {
                using var world = new MotionWorld();
                var dispatcher = new LitMotion.ManualMotionDispatcher();
                var events = new List<int>();
                var expectedEvents = new List<int>();
                float value = -1, expected = -1;
                var h = MMotion.Create(2f, 10, 1).WithScheduler(world).WithEase(Easing.OutQuad)
                    .WithDelay(0.25f, delay, skip).WithLoops(3, loop)
                    .WithOnLoopComplete(events.Add).WithOnComplete(() => events.Add(9))
                    .Bind(v => { value = v; events.Add(-1); });
                var lit = LitMotion.LMotion.Create(2f, 10f, 1).WithScheduler(dispatcher.Scheduler).WithEase(LitMotion.Ease.OutQuad)
                    .WithDelay(0.25f, (LitMotion.DelayType)delay, skip).WithLoops(3, (LitMotion.LoopType)loop)
                    .WithOnLoopComplete(expectedEvents.Add).WithOnComplete(() => expectedEvents.Add(9))
                    .Bind(v => { expected = v; expectedEvents.Add(-1); });
                try
                {
                    Assert.AreEqual(lit.TotalDuration, h.TotalDuration);
                    foreach (double t in new[] { 0, 0.125, 0.25, 1.25, 1.5, 2.25, 2.625, 0.5 })
                    {
                        h.Time = lit.Time = t;
                        Assert.AreEqual(lit.CompletedLoops, h.CompletedLoops);
                        Check(t);
                    }
                    for (int i = 1; i <= 32; i++)
                    {
                        world.Tick(0.125);
                        dispatcher.Update(0.125);
                        Check(i * 0.125 + 0.5);
                    }
                }
                finally { dispatcher.Reset(); }

                void Check(double t)
                {
                    string context = $"{delay} {loop} skip={skip} t={t}";
                    Assert.That(value, Is.EqualTo(expected).Within(1e-5), context);
                    CollectionAssert.AreEqual(expectedEvents, events, context);
                    expectedEvents.Clear();
                    events.Clear();
                }
            }
        }

        [TestCase(false, .5), TestCase(true, .5), TestCase(true, 1.25), TestCase(true, 3)]
        public void SelfSeekToEndFromPreservedBindingMatchesReference(bool looped, double step)
        {
            using var world = new MotionWorld();
            var clock = new LitMotion.ManualMotionDispatcher();
            try
            {
                var actual = new List<int>();
                var expected = new List<int>();
                var ours = MMotion.Create(0f, 1f, 1).WithScheduler(world).WithImmediateBind(false);
                var lit = LitMotion.LMotion.Create(0f, 1f, 1).WithScheduler(clock.Scheduler).WithImmediateBind(false);
                if (looped)
                {
                    ours = ours.WithLoops(3).WithOnLoopComplete(actual.Add);
                    lit.WithLoops(3).WithOnLoopComplete(expected.Add);
                }
                MotionHandle a = default;
                LitMotion.MotionHandle b = default;
                bool seekA = true, seekB = true;
                a = ours.WithOnComplete(() => actual.Add(9)).Bind(v =>
                {
                    if (!seekA) return;
                    seekA = false;
                    a.Time = a.TotalDuration;
                }).Preserve();
                b = LitMotion.MotionHandleExtensions.Preserve(lit.WithOnComplete(() => expected.Add(9)).Bind(v =>
                {
                    if (!seekB) return;
                    seekB = false;
                    b.Time = b.TotalDuration;
                }));
                world.Tick(step);
                clock.Update(step);
                Assert.AreEqual(b.Time, a.Time);
                CollectionAssert.AreEqual(expected, actual);
                if (!looped) CollectionAssert.AreEqual(new[] { 9 }, actual);
                actual.Clear(); expected.Clear();
                a.Time = b.Time = 0;
                a.Time = a.TotalDuration;
                b.Time = b.TotalDuration;
                CollectionAssert.AreEqual(expected, actual);
                Assert.AreEqual(9, actual[actual.Count - 1]);
            }
            finally { clock.Reset(); }
        }

        [TestCase(false), TestCase(true)]
        public void RewindingOwnBindingOnFinalTickMatchesReference(bool preserved)
        {
            using var world = new MotionWorld();
            var dispatcher = new LitMotion.ManualMotionDispatcher();
            try
            {
                int actual = 0, expected = 0;
                MotionHandle a = default;
                LitMotion.MotionHandle b = default;
                bool rewindA = true, rewindB = true;
                a = MMotion.Create(0f, 1f, 1).WithScheduler(world).WithImmediateBind(false)
                    .WithOnComplete(() => actual++).Bind(v =>
                    {
                        if (rewindA) { rewindA = false; a.Time = 0; }
                    });
                b = LitMotion.LMotion.Create(0f, 1f, 1).WithScheduler(dispatcher.Scheduler).WithImmediateBind(false)
                    .WithOnComplete(() => expected++).Bind(v =>
                    {
                        if (rewindB) { rewindB = false; b.Time = 0; }
                    });
                if (preserved) { a.Preserve(); LitMotion.MotionHandleExtensions.Preserve(b); }
                world.Tick(1); dispatcher.Update(1);
                Assert.AreEqual(1, expected);
                Assert.AreEqual(expected, actual);
                Assert.AreEqual(b.Time, a.Time);
                Assert.AreEqual(LitMotion.MotionHandleExtensions.IsPlaying(b), a.IsPlaying());
                world.Tick(1); dispatcher.Update(1);
                Assert.AreEqual(expected, actual);
            }
            finally { dispatcher.Reset(); }
        }

        [TestCase(false), TestCase(true)]
        public void ZeroDurationAtExactDelayBoundaryMatchesReference(bool delayed)
        {
            using var world = new MotionWorld();
            var clock = new LitMotion.ManualMotionDispatcher();
            var a = MMotion.Create(2f, 9f, 0).WithScheduler(world);
            var b = LitMotion.LMotion.Create(2f, 9f, 0).WithScheduler(clock.Scheduler);
            if (delayed) { a.WithDelay(.5f); b.WithDelay(.5f); }
            float actual = -1, reference = -1;
            try
            {
                var ours = a.Bind(v => actual = v);
                var lit = b.Bind(v => reference = v);
                world.Tick(delayed ? .5 : 0); clock.Update(delayed ? .5 : 0);
                Assert.AreEqual(LitMotion.MotionHandleExtensions.IsActive(lit), ours.IsActive());
                Assert.AreEqual(reference, actual);
                world.Tick(.001); clock.Update(.001);
                Assert.False(ours.IsActive());
                Assert.AreEqual(reference, actual);
            }
            finally { clock.Reset(); }
        }

        [Test]
        public void InfiniteChildRejectedAndFiniteChildExtendsSequence()
        {
            using var world = new MotionWorld();
            using var sequence = MSequence.Create(world);
            var forever = MMotion.Create(0f, 1, 1).WithLoops(-1).WithScheduler(world).RunWithoutBinding();
            Assert.IsTrue(double.IsPositiveInfinity(forever.TotalDuration));
            Assert.Throws<InvalidOperationException>(() => forever.Complete());
            Assert.Throws<ArgumentException>(() => sequence.Append(forever));
            world.Tick(12.25);
            Assert.AreEqual(12, forever.CompletedLoops);
            forever.Cancel();
            float v = 0;
            var child = MMotion.Create(0f, 1, 1).WithScheduler(world).WithDelay(0.5f, DelayType.EveryLoop)
                .WithLoops(2, LoopType.Yoyo).Bind(x => v = x);
            var handle = sequence.Append(child).AppendInterval(1).Run();
            Assert.AreEqual(4, handle.TotalDuration);
            handle.Time = 2.5;
            Assert.AreEqual(0.5f, v);
            handle.Complete();
            Assert.AreEqual(0, v);
        }

        [Test]
        public void PreservedMotionCanReversePauseSeekAndCompleteAgain()
        {
            using var world = new MotionWorld();
            var dispatcher = new LitMotion.ManualMotionDispatcher();
            var events = new List<int>();
            var expectedEvents = new List<int>();
            float value = 0, expected = 0;
            var h = MMotion.Create(0f, 10, 1).WithScheduler(world)
                .WithOnComplete(() => events.Add(1)).WithOnCancel(() => events.Add(-1))
                .Bind(v => value = v).Preserve();
            var lit = LitMotion.MotionHandleExtensions.Preserve(LitMotion.LMotion.Create(0f, 10f, 1)
                .WithScheduler(dispatcher.Scheduler).WithOnComplete(() => expectedEvents.Add(1))
                .WithOnCancel(() => expectedEvents.Add(-1)).Bind(v => expected = v));
            try
            {
                foreach (float speed in new[] { 2f, 2f, 0f, -1f, -2f, -2f, 0f, 1f, 1f })
                {
                    h.PlaybackSpeed = lit.PlaybackSpeed = speed;
                    world.Tick(0.375);
                    dispatcher.Update(0.375);
                    Assert.AreEqual(lit.Time, h.Time);
                    Assert.AreEqual(expected, value);
                    Assert.AreEqual(LitMotion.MotionHandleExtensions.IsPlaying(lit), h.IsPlaying());
                    Assert.AreEqual(lit.CompletedLoops, h.CompletedLoops);
                }
                h.Time = lit.Time = -0.125;
                Assert.AreEqual(lit.Time, h.Time);
                Assert.AreEqual(LitMotion.MotionHandleExtensions.TryComplete(lit), h.TryComplete());
                Assert.AreEqual(LitMotion.MotionHandleExtensions.TryComplete(lit), h.TryComplete());
                Assert.AreEqual(LitMotion.MotionHandleExtensions.IsActive(lit), h.IsActive());
                Assert.AreEqual(LitMotion.MotionHandleExtensions.TryCancel(lit), h.TryCancel());
                Assert.IsFalse(h.TryCancel());
                CollectionAssert.AreEqual(expectedEvents, events);
            }
            finally { dispatcher.Reset(); }
        }

        [TestCase(OtherLibrary.DOTween), Performance]
        public void DelayedYoyo64000(OtherLibrary library) => DOTweenCases.DelayedYoyo64000();

        [TestCase(false), TestCase(true), Performance]
        public void DelayedYoyo64000(bool useLitMotion)
        {
            const int count = 64000;
            const double step = 1d / 64;
            using var world = new MotionWorld(useLitMotion ? 0 : count);
            var lit = new LitMotion.ManualMotionDispatcher();
            var targets = TestClass.CreateArray(count);
            try
            {
                foreach (var target in targets)
                {
                    if (useLitMotion)
                        LitMotion.LMotion.Create(0f, 1f, 1).WithScheduler(lit.Scheduler)
                            .WithEase(LitMotion.Ease.OutQuad).WithDelay(0.125f, LitMotion.DelayType.EveryLoop)
                            .WithLoops(-1, LitMotion.LoopType.Yoyo).Bind(target, (v, t) => t.Value = v);
                    else
                        MMotion.Create(0f, 1, 1).WithScheduler(world).WithEase(Easing.OutQuad)
                            .WithDelay(0.125f, DelayType.EveryLoop).WithLoops(-1, LoopType.Yoyo)
                            .Bind(target, (v, t) => t.Value = v);
                }
                int ticks = 0;
                Measure.Method(() =>
                {
                    if (useLitMotion) lit.Update(step);
                    else world.Tick(step);
                    ticks++;
                }).SampleGroup(new SampleGroup("Update", SampleUnit.Millisecond))
                    .WarmupCount(16).MeasurementCount(25).IterationsPerMeasurement(8).Run();
                // Leave any skipped-delay interval and verify every target at a known phase.
                double time = ticks * step;
                double position = (Math.Floor(time / 2.25) + 1) * 2.25 + 0.625;
                if (useLitMotion) lit.Update(position - time);
                else world.Tick(position - time);
                foreach (var target in targets) Assert.That(target.Value, Is.EqualTo(0.75f).Within(1e-5));
            }
            finally { lit.Reset(); }
        }

        [Test]
        public void SharedLoopClockPublishesBindingsAndNotificationsInOrder()
        {
            using var world = new MotionWorld();
            var targets = TestClass.CreateArray(521);
            var handles = new MotionHandle[targets.Length];
            var events = new List<int>();
            for (int i = 0; i < targets.Length; i++)
            {
                int index = i;
                handles[i] = MMotion.Create(0f, 1, 1).WithScheduler(world)
                    .WithDelay(0.25f, DelayType.EveryLoop).WithLoops(3, LoopType.Yoyo)
                    .WithOnLoopComplete(n => events.Add(index)).Bind(targets[i], (v, target) => target.Value = v);
            }
            for (int i = 1; i <= 30; i++)
            {
                world.Tick(0.125);
                int loop = Math.Min(3, i / 10);
                if (i % 10 == 0)
                {
                    Assert.AreEqual(targets.Length, events.Count);
                    for (int j = 0; j < events.Count; j++) Assert.AreEqual(j, events[j]);
                    events.Clear();
                }
                double phase = (i % 10) * 0.125 - 0.25;
                if (loop < 3)
                    foreach (var h in handles) Assert.AreEqual(loop, h.CompletedLoops);
                if (phase < 0 && i < 30) continue;
                float value = i == 30 ? 1f : (float)(loop % 2 == 0 ? phase : 1 - phase);
                foreach (var target in targets) Assert.AreEqual(value, target.Value);
            }
        }
    }
}
