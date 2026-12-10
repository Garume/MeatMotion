using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace MeatMotion.Tests
{
    // Ends of motions that have no node of their own (MotionWorld.CancelWithoutNode, page ends).
    public sealed class LifecycleTests
    {
        sealed class Target { public Vector3 Value; }
        static void Set(Vector3 value, Target target) => target.Value = value;

        [Test]
        public void TerminalCallbackReadsTheSpeedTheMotionHad()
        {
            using var world = new MotionWorld();
            float onCancel = -1f, onComplete = -1f;
            MotionHandle cancelled = default, completed = default;
            cancelled = MMotion.Create(0f, 1f, 1f).WithScheduler(world)
                .WithOnCancel(() => onCancel = cancelled.PlaybackSpeed).Bind(_ => { });
            completed = MMotion.Create(0f, 1f, 1f).WithScheduler(world)
                .WithOnComplete(() => onComplete = completed.PlaybackSpeed).Bind(_ => { });
            cancelled.PlaybackSpeed = .5f;
            completed.PlaybackSpeed = 4f;
            world.Tick(.1);
            cancelled.Cancel();
            world.Tick(.5);
            Assert.That(onCancel, Is.EqualTo(.5f));
            Assert.That(onComplete, Is.EqualTo(4f));

            // The slots' next motions play at 1.
            world.Tick(.1);
            var next = new List<MotionHandle>();
            for (int i = 0; i < 4; i++) next.Add(MMotion.Create(0f, 1f, 1f).WithScheduler(world).Bind(_ => { }));
            foreach (var handle in next) Assert.That(handle.PlaybackSpeed, Is.EqualTo(1f));
        }

        // Players run it on a background thread at startup (Warmup.Start); the editor does not.
        [Test]
        public void WarmupPreparesTheUpdateCode()
        {
            Assert.That(Warmup.Run(), Is.GreaterThan(300));
            // Tweens still run as before after it.
            using var world = new MotionWorld();
            float value = 0;
            MMotion.Create(0f, 1f, 1f).WithScheduler(world).Bind(v => value = v);
            world.Tick(.25);
            Assert.That(value, Is.EqualTo(.25f).Within(1e-6f));
        }

        [Test]
        public void DisposedWorldLetsGoOfValueBindings()
        {
            var world = new MotionWorld();
            float[] durations = { 10f, 1f, 10f, 10f };
            foreach (float duration in durations)
                MMotion.Create(Vector3.zero, Vector3.one, duration).WithScheduler(world).Bind(new Target(), Set);
            world.Tick(2);
            world.Dispose();
            Assert.That(world.Stores, Is.Empty);
            Assert.That(world.Tracks, Is.Empty);
        }
    }
}
