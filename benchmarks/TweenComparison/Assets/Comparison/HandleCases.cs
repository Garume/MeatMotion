using System;
using System.Collections;
using System.Threading;
using System.Threading.Tasks;
using MeatMotion;
using NUnit.Framework;
using Unity.PerformanceTesting;
using UnityEngine;
using UnityEngine.TestTools;
using LH = LitMotion.MotionHandleExtensions;

namespace TweenPerformance
{
    public sealed class HandleCases
    {
        [TestCase(true), TestCase(false)]
        public void IdentityAndTerminalLifetimeMatchReference(bool natural)
        {
            using var world = new MotionWorld(1);
            var clock = new LitMotion.ManualMotionDispatcher();
            try
            {
                var h = MMotion.Create(0f, 1f, 1).WithDebugName("sample").WithScheduler(world).RunWithoutBinding();
                var lit = LitMotion.LMotion.Create(0f, 1f, 1).WithDebugName("sample").WithScheduler(clock.Scheduler).RunWithoutBinding();
                var copy = new MotionHandle { StorageId = h.StorageId, Index = h.Index, Version = h.Version };
                Assert.AreEqual(12, Unity.Collections.LowLevel.Unsafe.UnsafeUtility.SizeOf<MotionHandle>());
                Assert.That(copy == h && copy.GetHashCode() == h.GetHashCode());
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                // Release players drop debug names, and both libraries then print their own storage ids.
                Assert.AreEqual(LH.GetDebugName(lit), copy.GetDebugName());
#endif
                if (natural) { world.Tick(1); clock.Update(1); }
                else { h.Cancel(); LH.Cancel(lit); }
                Assert.AreEqual(LH.IsValid(lit), copy.IsValid());
                Assert.AreEqual(LH.IsActive(lit), copy.IsActive());
                Assert.AreEqual(lit.Duration, copy.Duration);
                Assert.AreEqual(lit.Time, copy.Time);
                world.Tick(0); clock.Update(0);
                Assert.IsFalse(copy.IsValid());
                Assert.AreEqual(LH.IsValid(lit), copy.IsValid());
                var fresh = MMotion.Create(0f, 1f, 1).WithScheduler(world).RunWithoutBinding();
                Assert.AreEqual(h.Index, fresh.Index);
                Assert.IsTrue(copy != fresh);
                Assert.IsFalse(copy.TryCancel());
            }
            finally { clock.Reset(); }
        }

        [TestCase(CancelBehavior.None, true), TestCase(CancelBehavior.Cancel, true), TestCase(CancelBehavior.Complete, true)]
        [TestCase(CancelBehavior.None, false), TestCase(CancelBehavior.Cancel, false), TestCase(CancelBehavior.Complete, false)]
        public void TokenCancellationMatchesReference(CancelBehavior behavior, bool alreadyCanceled)
        {
            using var world = new MotionWorld();
            using var token = new CancellationTokenSource();
            var clock = new LitMotion.ManualMotionDispatcher();
            try
            {
                if (alreadyCanceled) token.Cancel();
                var h = MMotion.Create(0f, 1f, 1).WithScheduler(world).RunWithoutBinding();
                var lit = LitMotion.LMotion.Create(0f, 1f, 1).WithScheduler(clock.Scheduler).RunWithoutBinding();
                var ours = h.ToValueTask(behavior, token.Token);
                var reference = LH.ToValueTask(lit, (LitMotion.CancelBehavior)behavior, token.Token);
                token.Cancel();
                Assert.IsTrue(ours.IsCanceled);
                Assert.AreEqual(reference.IsCanceled, ours.IsCanceled);
                Assert.AreEqual(LH.IsActive(lit), h.IsActive());
                Assert.AreEqual(lit.Time, h.Time);
                // The pinned reference shares one source for every pre-canceled token.
                // Consuming it repeatedly inserts the same object into its static pool.
                if (!alreadyCanceled) Assert.Catch<OperationCanceledException>(() => reference.GetAwaiter().GetResult());
                Assert.Catch<OperationCanceledException>(() => ours.GetAwaiter().GetResult());
            }
            finally { clock.Reset(); }
        }

        [Test]
        public void MultipleWaitsDoNotConsumeEachOtherOrReentrantWaits()
        {
            using var world = new MotionWorld();
            ValueTask next = default;
            MotionHandle h = default;
            h = MMotion.Create(0f, 1f, 1).WithScheduler(world).WithOnComplete(() => next = h.ToValueTask()).RunWithoutBinding().Preserve();
            var first = h.ToValueTask();
            var second = h.ToAwaitable();
            int runs = 0;
            h.GetAwaiter().OnCompleted(() => runs++);
            var coroutine = h.ToYieldInstruction();
            Assert.IsTrue(coroutine.MoveNext());
            h.Complete();
            Assert.True(first.IsCompletedSuccessfully);
            second.GetAwaiter().GetResult();
            Assert.False(next.IsCompleted);
            var allowCancel = h.ToValueTask(CancelBehavior.None, false);
            var canceled = h.ToAwaitable();
            h.Cancel();
            Assert.True(next.IsCanceled && allowCancel.IsCompletedSuccessfully);
            Assert.Catch<OperationCanceledException>(() => canceled.GetAwaiter().GetResult());
            Assert.False(coroutine.MoveNext());
            Assert.AreEqual(1, runs);
        }

        [UnityTest]
        public IEnumerator WorkerCancellationResumesOnUnityThread()
        {
            using var world = new MotionWorld();
            using var token = new CancellationTokenSource();
            int thread = Environment.CurrentManagedThreadId, canceledOn = 0;
            var h = MMotion.Create(0f, 1, 1).WithScheduler(world).WithOnCancel(() => canceledOn = Environment.CurrentManagedThreadId).RunWithoutBinding();
            var wait = h.ToValueTask(token.Token);
            var cancel = Task.Run(token.Cancel);
            for (var frame = 0; frame < 500 && !wait.IsCompleted; frame++) yield return null;
            Assert.IsTrue(cancel.IsCompleted && wait.IsCanceled);
            Assert.AreEqual(thread, canceledOn);
        }

        [UnityTest]
        public IEnumerator GameObjectAndComponentHaveDistinctLifetimes()
        {
            using var world = new MotionWorld();
            var target = new GameObject("handle-link-test");
            try
            {
                var component = target.AddComponent<HandleLinkProbe>();
                MotionHandle New() => MMotion.Create(0f, 1, 1).WithScheduler(world).RunWithoutBinding();
                var a = New().AddTo(component);
                var b = New().AddTo((Component)component);
                var c = New().AddTo(target, LinkBehavior.CancelOnDisable);
                var d = New().AddTo(target, LinkBehavior.CompleteOnDisable);
                var complete = d.ToValueTask();
                var cancel = c.ToValueTask();
                target.SetActive(false);
                Assert.True(complete.IsCompletedSuccessfully && cancel.IsCanceled);
                Assert.True(a.IsActive() && b.IsActive());
                target.SetActive(true);
                UnityEngine.Object.Destroy(component);
                yield return null;
                Assert.True(!a.IsActive() && b.IsActive());
                UnityEngine.Object.Destroy(target);
                yield return null;
                Assert.False(b.IsActive());
            }
            finally { if (target) UnityEngine.Object.Destroy(target); }
        }

        [Test]
        public void SequenceBuilderCopiesShareTheTimelineAndLifetime()
        {
            using var world = new MotionWorld();
            var builder = LSequence.Create();
            var copy = builder;
            var child = MMotion.Create(0f, 1f, 2).WithScheduler(world).RunWithoutBinding();
            copy.Insert(position: -.25f, handle: child).AppendInterval(interval: .5f);
            var group = builder.Run(b => b.WithScheduler(world));
            Assert.AreEqual(1.75, group.TotalDuration);
            Assert.Throws<InvalidOperationException>(() => copy.Run());
            Assert.Throws<InvalidOperationException>(() => copy.Dispose());
            Assert.Throws<InvalidOperationException>(() => default(MotionSequenceBuilder).AppendInterval(1));
        }

        [Test]
        public void ReusingATimedSlotForASequenceClearsTheOldClock()
        {
            using var world = new MotionWorld();
            float value = 0;
            var child = MMotion.Create(0f, 2, 1).WithScheduler(world).Bind(v => value = v);
            using var builder = MSequence.Create(world).Append(child);
            var old = MMotion.Create(0f, 1, 1).WithScheduler(world).WithLoops(2).RunWithoutBinding();
            old.Cancel();
            world.Tick(0);
            var group = builder.Run();
            Assert.AreEqual(old.Index, group.Index);
            world.Tick(.5);
            Assert.AreEqual(1f, value);
        }

        [Test]
        public void ResetInsideTerminalCallbackInvalidatesHandleImmediately()
        {
            var clock = new ManualMotionDispatcher();
            MotionHandle h = default;
            bool validAfterReset = true;
            h = MMotion.Create(0f, 1f, 1).WithScheduler(clock.Scheduler).WithOnComplete(() =>
            {
                clock.Reset();
                validAfterReset = h.IsValid();
            }).RunWithoutBinding();
            h.Complete();
            Assert.False(validAfterReset || h.IsValid());
            var replacement = MMotion.Create(0f, 1f, 1).WithScheduler(clock.Scheduler).RunWithoutBinding();
            Assert.AreEqual(h.Index, replacement.Index);
            Assert.False(h.TryCancel());
            clock.Reset();
        }

        [Test]
        public void CompositeAndDisposalUseOriginalGenerations()
        {
            using var world = new MotionWorld();
            var group = new CompositeMotionHandle(2);
            var h = MMotion.Create(0f, 1, 1).WithScheduler(world).RunWithoutBinding().AddTo(group);
            var disposable = h.ToDisposable(DisposeBehavior.Complete);
            var task = h.ToValueTask();
            disposable.Dispose();
            Assert.True(task.IsCompletedSuccessfully);
            world.Tick(0);
            var replacement = MMotion.Create(0f, 1, 1).WithScheduler(world).RunWithoutBinding();
            disposable.Dispose();
            group.Cancel();
            Assert.True(replacement.IsActive());
            Assert.AreEqual(0, group.Count);
            var infinite = MMotion.Create(0f, 1, 1).WithLoops(-1).WithScheduler(world).RunWithoutBinding().AddTo(group);
            replacement.AddTo(group);
            Assert.Throws<InvalidOperationException>(() => group.Complete());
            group.Cancel();
            Assert.False(infinite.IsActive() || replacement.IsActive());
        }

        [TestCase(ManualLibrary.MeatMotion), TestCase(ManualLibrary.LitMotion), TestCase(ManualLibrary.MyMotion), Performance]
        public void ValueTaskLifecycle1024(ManualLibrary library)
        {
            var ours = new ManualMotionDispatcher();
            var lit = new LitMotion.ManualMotionDispatcher();
            using var my = new MyMotion.ManualMotionDispatcher();
            var waits = new ValueTask[1024];
            void Batch()
            {
                switch (library)
                {
                    case ManualLibrary.MeatMotion:
                        for (int i = 0; i < waits.Length; i++)
                            waits[i] = MMotion.Create(0f, 1f, 1).WithScheduler(ours.Scheduler).RunWithoutBinding().ToValueTask();
                        ours.Update(1); ours.Update(0);
                        break;
                    case ManualLibrary.LitMotion:
                        for (int i = 0; i < waits.Length; i++)
                            waits[i] = LH.ToValueTask(LitMotion.LMotion.Create(0f, 1f, 1).WithScheduler(lit.Scheduler).RunWithoutBinding());
                        lit.Update(1); lit.Update(0);
                        break;
                    default:
                        for (int i = 0; i < waits.Length; i++)
                            waits[i] = MyMotion.MotionHandleExtensions.ToValueTask(MyMotion.MMotion.Create(0f, 1f, 1).WithScheduler(my.Scheduler).RunWithoutBinding());
                        my.Update(1); my.Update(0);
                        break;
                }
                foreach (var wait in waits) wait.GetAwaiter().GetResult();
            }
            try
            {
                Measure.Method(Batch).SampleGroup(new SampleGroup("1024 create, wait, complete, consume", SampleUnit.Millisecond))
                    .WarmupCount(5).MeasurementCount(25).IterationsPerMeasurement(1).Run();
            }
            finally { ours.Reset(); lit.Reset(); }
        }
    }
}
