using System;
using System.Collections.Generic;
using NUnit.Framework;
using MeatMotion;

namespace TweenPerformance
{
    public sealed class FloatSequenceTests
    {
        [Test]
        public void TimelineMatchesLitMotionIncludingBackwardsSeek()
        {
            using var world = new MotionWorld();
            float[] actual = new float[3], expected = new float[3];
            MotionHandle Clip(int i, float from, float to, float seconds) =>
                MMotion.Create(from, to, seconds).WithScheduler(world).Bind(x => actual[i] = x);
            LitMotion.MotionHandle Reference(int i, float from, float to, float seconds) =>
                LitMotion.LMotion.Create(from, to, seconds).Bind(x => expected[i] = x);

            var intro = MSequence.Create().Append(Clip(0, 0, 10, 1)).Join(Clip(1, 4, 0, 2)).Run();
            var litIntro = LitMotion.LSequence.Create().Append(Reference(0, 0, 10, 1)).Join(Reference(1, 4, 0, 2)).Run();
            var sequence = MSequence.Create().Append(intro).Insert(3, Clip(2, 0, 2, 2))
                .AppendInterval(0.25f).Append(Clip(0, 10, 0, 1)).Run();
            var reference = LitMotion.LSequence.Create().Append(litIntro).Insert(3, Reference(2, 0, 2, 2))
                .AppendInterval(0.25f).Append(Reference(0, 10, 0, 1)).Run();
            try
            {
                Assert.AreEqual(reference.TotalDuration, sequence.TotalDuration);
                foreach (double t in new[] { 0, 0.5, 1, 2, 2.25, 2.75, 3, 4.5, 2.6, 0.125 })
                {
                    reference.Time = t;
                    sequence.Time = t;
                    for (int i = 0; i < 3; i++) Assert.That(actual[i], Is.EqualTo(expected[i]).Within(1e-5), $"t={t}, track={i}");
                }
                LitMotion.MotionHandleExtensions.Complete(reference);
                sequence.Complete();
                CollectionAssert.AreEqual(expected, actual);
            }
            finally { LitMotion.MotionDispatcher.Clear(); }
        }

        [Test]
        public void FloatEndpointsAndSlotReuse()
        {
            using var world = new MotionWorld(1);
            var seen = new List<float>();
            var h = MMotion.Create(2f, 6, 1).WithEase(Easing.OutQuad).WithScheduler(world).Bind(seen.Add);
            world.Tick(0.5);
            world.Tick(2);
            CollectionAssert.AreEqual(new[] { 2f, 5f, 6f }, seen);
            Assert.IsFalse(h.IsActive());
            var next = MMotion.Create(3f, 9, 0).WithImmediateBind(false).WithScheduler(world).Bind(seen.Add);
            Assert.Throws<InvalidOperationException>(() => h.Cancel());
            world.Tick(0);
            Assert.IsTrue(next.IsActive());
            world.Tick(0.001);
            Assert.AreEqual(9, seen[seen.Count - 1]);
            Assert.IsFalse(next.IsActive());
        }

        [Test]
        public void ReusedFloatSlotDropsDelayLoopsAndCallbacks()
        {
            using var world = new MotionWorld(1);
            int canceled = 0, completed = 0;
            var first = MMotion.Create(1f, 2f, 3f).WithScheduler(world)
                .WithDelay(.25f).WithLoops(4).WithOnCancel(() => canceled++)
                .WithOnComplete(() => completed++).RunWithoutBinding();
            first.Cancel();
            Assert.AreEqual(.25f, first.Delay);
            Assert.AreEqual(4, first.Loops);
            world.Tick(0);

            var plain = MMotion.Create(2f, 5f, 1f).WithScheduler(world).RunWithoutBinding();
            Assert.AreEqual(first.Index, plain.Index);
            Assert.AreNotEqual(first.Version, plain.Version);
            Assert.AreEqual(0f, plain.Delay);
            Assert.AreEqual(1, plain.Loops);
            plain.Complete();
            Assert.AreEqual(0f, plain.Delay);
            Assert.AreEqual(1, plain.Loops);
            Assert.AreEqual(1, canceled);
            Assert.Zero(completed);
        }

        [Test]
        public void SequenceOwnsChildrenAndDispatchesEventsOnce()
        {
            using var world = new MotionWorld();
            int completed = 0, canceled = 0;
            MotionHandle Child(float duration) => MMotion.Create(0f, 1, duration).WithScheduler(world)
                .WithOnComplete(() => completed++).WithOnCancel(() => canceled++).Bind(_ => {});
            var child = Child(1);
            var group = MSequence.Create().Append(child).Append(Child(2)).Run();
            Assert.Throws<InvalidOperationException>(() => child.Cancel());
            world.Tick(1.5);
            world.Tick(0.1);
            Assert.AreEqual(1, completed);
            group.Complete();
            Assert.AreEqual(2, completed);
            Assert.IsFalse(child.IsActive());
            var next = MSequence.Create().Append(Child(2)).Run();
            next.Cancel();
            Assert.AreEqual(1, canceled);
            var running = Child(3);
            world.Tick(0.1);
            using var builder = MSequence.Create();
            Assert.Throws<ArgumentException>(() => builder.Append(running));
            int notifications = 0;
            MMotion.Create(0f, 1, 1).WithScheduler(world).WithOnComplete(() => notifications++)
                .WithOnComplete(() => notifications++).RunWithoutBinding().Complete();
            Assert.AreEqual(2, notifications);
        }

        [Test]
        public void GrowthDuringBindingKeepsOrderAndSkipsReusedSlot()
        {
            using var world = new MotionWorld(2);
            var calls = new List<int>();
            MotionHandle second = default;
            MMotion.Create(0f, 1, 1).WithScheduler(world).WithImmediateBind(false).Bind(_ =>
            {
                calls.Add(0);
                if (!second.IsActive()) return;
                second.Cancel();
                for (int i = 1; i <= 32; i++)
                {
                    int id = i;
                    MMotion.Create(0f, 1, 2).WithScheduler(world).WithImmediateBind(false).Bind(v => calls.Add(id));
                }
            });
            second = MMotion.Create(0f, 1, 1).WithScheduler(world).WithImmediateBind(false).Bind(v => Assert.Fail());
            world.Tick(0.5);
            CollectionAssert.AreEqual(new[] {0}, calls);
            calls.Clear();
            world.Tick(0.5);
            Assert.AreEqual(33, calls.Count);
            for (int i = 0; i < calls.Count; i++) Assert.AreEqual(i, calls[i]);
        }

        [Test]
        public void CancellationInsideBindingCanScheduleNextMotion()
        {
            using var world = new MotionWorld(1);
            MotionHandle first = default;
            int seen = 0;
            first = MMotion.Create(0f, 1, 1).WithImmediateBind(false).WithScheduler(world).Bind(_ =>
            {
                first.Cancel();
                MMotion.Create(0f, 1, 1).WithImmediateBind(false).WithScheduler(world).Bind(x => seen++);
            });
            world.Tick(0.5);
            Assert.AreEqual(0, seen);
            world.Tick(0.5);
            Assert.AreEqual(1, seen);
        }
    }
}

