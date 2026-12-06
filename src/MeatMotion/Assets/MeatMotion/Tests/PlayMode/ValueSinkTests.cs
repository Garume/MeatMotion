using System;
using MeatMotion.Adapters;
using NUnit.Framework;
using UnityEngine;

namespace MeatMotion.Tests
{
    // Typed bindings with a class target share one track type whatever the target is, so storage
    // reserved for a value type serves every target, and one page may hold several target types.
    public sealed class ValueSinkTests
    {
        sealed class First { public Vector3 Value; }
        sealed class Second { public Vector3 Value; }

        static readonly Action<Vector3, First> SetFirst = (v, t) => t.Value = v;
        static readonly Action<Vector3, Second> SetSecond = (v, t) => t.Value = v * 2;

        static void Check(MotionWorld world, int count, Func<int, float> delay)
        {
            var first = new First[count];
            var second = new Second[count];
            for (int i = 0; i < count; i++)
            {
                first[i] = new First();
                second[i] = new Second();
                var builder = MMotion.Create(Vector3.zero, new Vector3(i, 1, 0), 1f).WithScheduler(world);
                if (delay != null) builder = builder.WithDelay(delay(i));
                if (i % 2 == 0) builder.Bind(first[i], SetFirst);
                else builder.Bind(second[i], SetSecond);
            }
            world.Tick(.25);
            world.Tick(.25);
            for (int i = 0; i < count; i++)
            {
                float t = Mathf.Clamp01(.5f - (delay?.Invoke(i) ?? 0f));
                var expected = Vector3.LerpUnclamped(Vector3.zero, new Vector3(i, 1, 0), t);
                var actual = i % 2 == 0 ? first[i].Value : second[i].Value / 2;
                Assert.That(Vector3.Distance(actual, expected), Is.LessThan(1e-4f), $"tween {i}");
            }
        }

        [Test]
        public void TargetTypesMixInOnePage()
        {
            using var world = new MotionWorld(600);
            Check(world, 600, null);
        }

        [Test]
        public void TargetTypesMixWithDifferentStarts()
        {
            using var world = new MotionWorld(600);
            Check(world, 600, i => i % 3 * .1f);
        }

        [Test]
        public void ReservedTracksServeEveryTarget()
        {
            using var world = new MotionWorld(600);
            world.PrepareTracks(MotionBuilder<Vector3, NoOptions, Vector3MotionAdapter>.ReservedTrack);
            Check(world, 600, null);
            world.CancelAll();
            world.Tick(0);
            Check(world, 600, i => i % 3 * .1f);
        }

        [Test]
        public void ManualDispatcherReservesTracks()
        {
            var dispatcher = new ManualMotionDispatcher();
            dispatcher.EnsureStorageCapacity<Vector3, NoOptions, Vector3MotionAdapter>(64);
            var target = new First();
            MMotion.Create(Vector3.zero, Vector3.one, 1f).WithScheduler(dispatcher.Scheduler).Bind(target, SetFirst);
            dispatcher.Update(.5);
            Assert.That(Vector3.Distance(target.Value, Vector3.one * .5f), Is.LessThan(1e-4f));
            dispatcher.Reset();
        }
    }
}
