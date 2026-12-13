using System;
using MeatMotion.Bulk.Adapters;
using NUnit.Framework;
using UnityEngine;

namespace MeatMotion.Bulk.Tests.Runtime
{
    internal sealed class GeneratedTarget
    {
        internal Action<float> OnWrite;
        internal int Writes;
        float value;
        public float Value
        {
            get => value;
            set
            {
                this.value = value;
                Writes++;
                OnWrite?.Invoke(value);
            }
        }

        public float Other;
        public double Double;
        public int Int;
        public long Long;
        public Vector2 V2;
        public Vector3 V3;
        public Vector4 V4;
        public Color Color;
        public Quaternion Rotation;
        public Rect Rect;
    }

    [GenerateTween(typeof(GeneratedTarget), nameof(GeneratedTarget.Value))]
    internal readonly partial struct WriteValue { }

    [GenerateTween(typeof(GeneratedTarget), nameof(GeneratedTarget.Other))]
    internal partial struct WriteOther { }

    [GenerateTween(typeof(GeneratedTarget), nameof(GeneratedTarget.Double))]
    internal partial struct WriteDouble { }

    [GenerateTween(typeof(GeneratedTarget), nameof(GeneratedTarget.Int))]
    internal partial struct WriteInt { }

    [GenerateTween(typeof(GeneratedTarget), nameof(GeneratedTarget.Long))]
    internal partial struct WriteLong { }

    [GenerateTween(typeof(GeneratedTarget), nameof(GeneratedTarget.V2))]
    internal partial struct WriteVector2 { }

    [GenerateTween(typeof(GeneratedTarget), nameof(GeneratedTarget.V3))]
    internal partial struct WriteVector3 { }

    [GenerateTween(typeof(GeneratedTarget), nameof(GeneratedTarget.V4))]
    internal partial struct WriteVector4 { }

    [GenerateTween(typeof(GeneratedTarget), nameof(GeneratedTarget.Color))]
    internal partial struct WriteColor { }

    [GenerateTween(typeof(GeneratedTarget), nameof(GeneratedTarget.Rotation))]
    internal partial struct WriteRotation { }

    [GenerateTween(typeof(GeneratedTarget), nameof(GeneratedTarget.Rect))]
    internal partial struct WriteRect { }

    [GenerateTween(typeof(Transform), nameof(Transform.localScale))]
    internal partial struct WriteScale { }

    public class GeneratedTweenTests
    {
        ManualMotionDispatcher clock;
        IMotionScheduler Scheduler => clock.Scheduler;
        MotionStorage<float, NoOptions, FloatMotionAdapter> Floats =>
            clock.GetOrCreateRunner<float, NoOptions, FloatMotionAdapter>().Storage;

        [SetUp]
        public void CreateClock() => clock = new ManualMotionDispatcher();

        [TearDown]
        public void ResetClock() => clock.Reset();

        [Test]
        public void GeneratedSetterCanMoveStorageAndEditPendingRowsWithMixedEases()
        {
            const int count = 709, seek = 347, complete = 528, cancel = count - 2;
            var targets = new GeneratedTarget[count];
            var handles = new MotionHandle[count];
            for (int i = 0; i < count; i++)
            {
                var timing = new TweenTiming(1 << (i % 3), i % 2 == 0 ? Ease.Linear : Ease.InQuad,
                    immediateBind: false);
                targets[i] = new GeneratedTarget();
                handles[i] = WriteValue.Play(targets[i], 0f, i + 1, in timing, Scheduler);
            }

            var original = Floats.CoreArray;
            var appended = new GeneratedTarget();
            targets[0].OnWrite = _ =>
            {
                targets[0].OnWrite = null;
                Scheduler.EnsureStorageCapacity<float, NoOptions, FloatMotionAdapter>(original.Length + 1);
                handles[seek].Time = 0.5;
                handles[complete].Complete();
                handles[cancel].Cancel();
                LMotion.Create(0f, 8f, 1f).WithScheduler(Scheduler).WithImmediateBind(false)
                    .Bind(appended, static (value, target) => target.Value = value);
            };

            // The first pass must use the pending generated writes. The next
            // uses mixed bindings after removing the two retired motions.
            for (int frame = 0; frame < 2; frame++)
            {
                clock.Update(frame == 0 ? 0.25 : 0.125);
                Assert.AreNotSame(original, Floats.CoreArray);
                Assert.That(appended.Writes, Is.EqualTo(frame));
                Assert.That(appended.Value, Is.EqualTo((float)frame));
                Assert.That(targets[cancel].Writes, Is.Zero);
                Assert.That(targets[complete].Writes, Is.EqualTo(1));
                Assert.That(targets[complete].Value, Is.EqualTo(complete + 1f));
                for (int i = 0; i < count; i++)
                {
                    if (i == cancel || i == complete) continue;
                    float time = (i == seek ? 0.5f : 0.25f) + frame * 0.125f;
                    float t = time / (1 << (i % 3));
                    float expected = (i % 2 == 0 ? t : t * t) * (i + 1);
                    if (targets[i].Writes != frame + 1 || targets[i].Value != expected || handles[i].Time != time)
                        Assert.Fail($"Frame {frame}, row {i}: writes {targets[i].Writes}, " +
                            $"value {targets[i].Value:R}/{expected:R}, time {handles[i].Time:R}/{time:R}");
                }
            }
            Assert.IsFalse(handles[complete].IsValid());
            Assert.IsFalse(handles[cancel].IsValid());
        }

        [Test]
        public void ReserveManagedRowsForOneManualClock()
        {
            var second = new ManualMotionDispatcher();
            try
            {
                var other = second.GetOrCreateRunner<float, NoOptions, FloatMotionAdapter>().Storage;
                var untouched = other.CoreArray;
                const int count = 1003;
                Scheduler.EnsureStorageCapacity<float, NoOptions, FloatMotionAdapter>(count);
                var core = Floats.CoreArray;
                var bindings = Floats.BindingArray;
                var values = Floats.ValuesArray;
                Assert.That(Floats.Count, Is.Zero);
                Assert.That(core.Length, Is.GreaterThanOrEqualTo(count));
                Assert.That(bindings.Length, Is.GreaterThanOrEqualTo(count));
                Assert.That(values.Length, Is.GreaterThanOrEqualTo(count));
                Assert.AreSame(untouched, other.CoreArray);

                var target = new GeneratedTarget();
                var timing = new TweenTiming(1f);
                for (int i = 0; i < count; i++)
                    WriteValue.Play(target, 0f, i, in timing, Scheduler);
                var before = target.Writes;
                clock.Update(0.5);
                Assert.That(target.Writes - before, Is.EqualTo(count));
                Assert.That(target.Value, Is.EqualTo((count - 1) * 0.5f));
                Scheduler.EnsureStorageCapacity<float, NoOptions, FloatMotionAdapter>(0);
                Scheduler.EnsureStorageCapacity<float, NoOptions, FloatMotionAdapter>(1);
                Assert.AreSame(core, Floats.CoreArray);
                Assert.AreSame(bindings, Floats.BindingArray);
                Assert.AreSame(values, Floats.ValuesArray);
            }
            finally { second.Reset(); }
        }

        [Test]
        public void ReserveIncludesRowsWaitingForRemoval()
        {
            const int active = 993, replace = 64;
            Scheduler.EnsureStorageCapacity<float, NoOptions, FloatMotionAdapter>(active + replace);
            var rows = Floats.CoreArray;
            var targets = new GeneratedTarget[active];
            var handles = new MotionHandle[active];
            var timing = new TweenTiming(8f);
            for (int i = 0; i < active; i++)
            {
                targets[i] = new GeneratedTarget();
                handles[i] = WriteValue.Play(targets[i], 0f, 8f, in timing, Scheduler);
            }
            for (int batch = 0; batch < 20; batch++)
            {
                clock.Update(0.125);
                Assert.AreEqual(active, Floats.Count);
                for (int j = 0; j < replace; j++)
                {
                    var index = (batch * replace + j) % active;
                    var old = handles[index];
                    old.Cancel();
                    handles[index] = LMotion.Create(1f, 9f, 8f)
                        .WithScheduler(Scheduler).Bind(targets[index], static (v, t) => t.Value = v);
                    Assert.IsFalse(old.IsActive());
                }
                Assert.That(Floats.Count, Is.LessThanOrEqualTo(active + replace));
                Assert.AreSame(rows, Floats.CoreArray);
            }
            clock.Update(0.125);
            Assert.AreEqual(active, Floats.Count);
            Assert.AreSame(rows, Floats.CoreArray);
            foreach (var h in handles) Assert.IsTrue(h.IsActive());
        }

        [Test]
        public void ReserveWhileWritingKeepsRemainingTargetsAndHandles()
        {
            var first = new GeneratedTarget();
            var second = new GeneratedTarget();
            var timing = new TweenTiming(1f);
            var a = WriteValue.Play(first, 0f, 2f, in timing, Scheduler);
            var b = WriteValue.Play(second, 0f, 4f, in timing, Scheduler);
            var before = Floats.CoreArray;
            first.OnWrite = _ => Scheduler.EnsureStorageCapacity<float, NoOptions, FloatMotionAdapter>(before.Length + 1);
            clock.Update(0.25);
            Assert.AreNotSame(before, Floats.CoreArray);
            Assert.That(first.Value, Is.EqualTo(0.5f));
            Assert.That(second.Value, Is.EqualTo(1f));
            Assert.IsTrue(a.IsActive());
            Assert.IsTrue(b.IsActive());
            b.Cancel();
            clock.Update(0.25);
            Assert.That(first.Value, Is.EqualTo(1f));
            Assert.That(second.Value, Is.EqualTo(1f));
            Assert.IsFalse(b.IsActive());
        }

        [Test]
        public void ReserveForOnePlayerLoopTimingIncludesAllTimeKinds()
        {
            var update = ((PlayerLoopMotionScheduler)MotionScheduler.Update).GetStorage<float, NoOptions, FloatMotionAdapter>();
            var other = ((PlayerLoopMotionScheduler)MotionScheduler.FixedUpdate).GetStorage<float, NoOptions, FloatMotionAdapter>();
            var original = other.CoreArray;
            var minimum = update.CoreArray.Length + 1;
            MotionScheduler.UpdateRealtime.EnsureStorageCapacity<float, NoOptions, FloatMotionAdapter>(minimum);
            Assert.That(update.CoreArray.Length, Is.GreaterThanOrEqualTo(minimum));
            Assert.AreSame(update, ((PlayerLoopMotionScheduler)MotionScheduler.UpdateIgnoreTimeScale)
                .GetStorage<float, NoOptions, FloatMotionAdapter>());
            if (Application.isPlaying)
            {
                Assert.AreNotSame(update, other);
                Assert.AreSame(original, other.CoreArray);
            }
        }

        [Test]
        public void ReserveRejectsUnknownClocksAndNegativeCounts()
        {
            static void Reserve(IMotionScheduler scheduler, int size) =>
                scheduler.EnsureStorageCapacity<float, NoOptions, FloatMotionAdapter>(size);
            Assert.Throws<ArgumentNullException>(() => Reserve(null, 1));
            Assert.Throws<ArgumentOutOfRangeException>(() => Reserve(Scheduler, -1));
            Assert.Throws<NotSupportedException>(() => Reserve(new Forwarder(Scheduler), 32));
        }

        [TestCase(1)]
        [TestCase(419)]
        public void AllNumericWritersUseTheSameClock(int count)
        {
            var items = new GeneratedTarget[count];
            var timing = new TweenTiming(1f);
            for (int i = 0; i < count; i++)
            {
                var t = items[i] = new GeneratedTarget();
                WriteValue.Play(t, 0f, 2f * i, in timing, Scheduler);
                WriteInt.Play(t, 0, 2 * i, in timing, Scheduler);
                WriteLong.Play(t, 0, 6000000000L, in timing, Scheduler);
                WriteDouble.Play(t, 0d, 2d * i, in timing, Scheduler);
                WriteVector2.Play(t, Vector2.zero, Vector2.one * 2f, in timing, Scheduler);
                WriteVector3.Play(t, Vector3.zero, Vector3.one * 2f, in timing, Scheduler);
                WriteVector4.Play(t, Vector4.zero, Vector4.one * 2f, in timing, Scheduler);
                WriteColor.Play(t, Color.black, Color.white, in timing, Scheduler);
                WriteRotation.Play(t, Quaternion.identity, Quaternion.identity, in timing, Scheduler);
                WriteRect.Play(t, default, new Rect(0, 0, 2, 4), in timing, Scheduler);
            }

            clock.Update(0.5);
            for (int i = 0; i < count; i++)
            {
                var t = items[i];
                Assert.That(t.Writes, Is.EqualTo(2));
                Assert.That(t.Value, Is.EqualTo((float)i));
                Assert.That(t.Int, Is.EqualTo(i));
                Assert.That(t.Long, Is.EqualTo(3000000000L));
                Assert.That(t.Double, Is.EqualTo((double)i));
                Assert.That(t.V2, Is.EqualTo(Vector2.one));
                Assert.That(t.V3, Is.EqualTo(Vector3.one));
                Assert.That(t.V4, Is.EqualTo(Vector4.one));
                Assert.That(t.Rotation, Is.EqualTo(Quaternion.identity));
                Assert.That(t.Color, Is.EqualTo(Color.gray));
                Assert.That(t.Rect, Is.EqualTo(new Rect(0, 0, 1, 2)));
            }
            clock.Update(0.5);
            clock.Update(0);
            Assert.That(Floats.Count, Is.Zero);
            foreach (var t in items) Assert.That(t.Writes, Is.EqualTo(3));
        }

        [TestCase(17)]
        [TestCase(977)]
        [TestCase(3359)]
        public void MixingFieldsAndOrdinaryBindingsKeepsExistingHandles(int count)
        {
            var timing = new TweenTiming(1f);
            var targets = new GeneratedTarget[count];
            var handles = new MotionHandle[count];
            for (int i = 0; i < count; i++)
                handles[i] = WriteValue.Play(targets[i] = new GeneratedTarget(), 0f, (i + 1) * 8f, in timing, Scheduler);
            Assert.That(Floats.UniformWriter, Is.Not.Null);
            for (int i = 0; i < count; i += 5) handles[i].Cancel();
            clock.Update(0.125);
            Assert.That(Floats.UniformWriter, Is.Not.Null);

            var extra = new GeneratedTarget();
            var second = WriteOther.Play(extra, 0f, 8f, in timing, Scheduler);
            Assert.That(Floats.UniformWriter, Is.Null);
            float ordinary = 0f;
            LMotion.Create(0f, 16f, 1f).WithScheduler(Scheduler).Bind(v => ordinary = v);
            clock.Update(0.125);
            Assert.That(extra.Other, Is.EqualTo(1f));
            Assert.That(ordinary, Is.EqualTo(2f));
            for (int i = 0; i < count; i++)
            {
                if (i % 5 == 0)
                {
                    Assert.That(targets[i].Writes, Is.EqualTo(1));
                    Assert.IsFalse(handles[i].TryCancel());
                    continue;
                }
                Assert.That(targets[i].Value, Is.EqualTo((i + 1) * 2f));
                handles[i].Time = 0.5;
                Assert.That(targets[i].Value, Is.EqualTo((i + 1) * 4f));
            }

            second.Complete();
            Assert.That(extra.Other, Is.EqualTo(8f));
            clock.Reset();
            WriteOther.Play(extra, 0f, 8f, in timing, Scheduler);
            Assert.That(Floats.UniformWriter, Is.Not.Null);
            LMotion.Create(0f, 1f, 0.5f).WithScheduler(Scheduler).RunWithoutBinding();
            Assert.That(Floats.UniformWriter, Is.Null);
        }

        [TestCase(LoopType.Restart, DelayType.FirstLoop, true)]
        [TestCase(LoopType.Yoyo, DelayType.EveryLoop, false)]
        [TestCase(LoopType.Flip, DelayType.EveryLoop, true)]
        [TestCase(LoopType.Incremental, DelayType.FirstLoop, false)]
        public void DelayLoopAndSeekMatchTheBuilder(LoopType loop, DelayType delay, bool skip)
        {
            var other = new ManualMotionDispatcher();
            try
            {
                var x = new GeneratedTarget();
                var y = new GeneratedTarget();
                var timing = new TweenTiming(0.5f, Ease.OutBack, 0.25f, 4, loop, delay, skip, false);
                var a = WriteValue.Play(x, 1f, 3f, in timing, Scheduler);
                var b = LMotion.Create(1f, 3f, 0.5f).WithEase(Ease.OutBack).WithDelay(0.25f, delay, skip)
                    .WithLoops(4, loop).WithImmediateBind(false).WithScheduler(other.Scheduler)
                    .Bind(y, static (v, target) => target.Value = v);
                Assert.That(x.Writes, Is.Zero);
                for (int i = 0; i < 90; ++i)
                {
                    if (i == 3) a.Time = b.Time = 0.625;
                    if (i == 7) a.PlaybackSpeed = b.PlaybackSpeed = 0f;
                    if (i == 9) a.PlaybackSpeed = b.PlaybackSpeed = 1.25f;
                    if (i == 13) a.Time = b.Time = 0.125;
                    clock.Update(0.0625);
                    other.Update(0.0625);
                    Assert.That(x.Writes, Is.EqualTo(y.Writes));
                    Assert.That(BitConverter.SingleToInt32Bits(x.Value), Is.EqualTo(BitConverter.SingleToInt32Bits(y.Value)));
                    Assert.That(a.IsActive(), Is.EqualTo(b.IsActive()));
                }
                Assert.IsFalse(a.IsActive());
            }
            finally { other.Reset(); }
        }

        [Test]
        public void ImmediatePropertyCanReplaceStorageAndEditTheOriginalTiming()
        {
            var timing = new TweenTiming(2f, Ease.InQuad);
            var t = new GeneratedTarget();
            var nested = new GeneratedTarget();
            t.OnWrite = _ =>
            {
                t.OnWrite = null;
                clock.Reset();
                timing = new TweenTiming(4f);
                WriteOther.Play(nested, 0f, 8f, in timing, Scheduler);
            };
            var h = WriteValue.Play(t, 1f, 9f, in timing, Scheduler);
            clock.Update(1);
            Assert.That(h.Duration, Is.EqualTo(2f));
            Assert.That(t.Value, Is.EqualTo(3f));
            Assert.That(nested.Other, Is.EqualTo(2f));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ReentrantGrowthRefreshesTheArraysAndNestedUpdatesSupersedeOuterValues(bool update)
        {
            var timing = new TweenTiming(1f, immediateBind: false);
            var first = new GeneratedTarget();
            var last = new GeneratedTarget();
            var added = new GeneratedTarget();
            first.OnWrite = _ =>
            {
                first.OnWrite = null;
                for (int i = 0; i < 4111; i++)
                    WriteOther.Play(added, 0f, 8f, in timing, Scheduler);
                if (update) clock.Update(0.125);
            };
            WriteValue.Play(first, 0f, 8f, in timing, Scheduler);
            WriteValue.Play(last, 0f, 8f, in timing, Scheduler);
            clock.Update(0.25);
            Assert.That(last.Writes, Is.EqualTo(1));
            Assert.That(last.Value, Is.EqualTo(update ? 3f : 2f));
            Assert.That(added.Other, Is.EqualTo(update ? 1f : 0f));
            Assert.That(Floats.Count, Is.EqualTo(4113));
        }

        [Test]
        public void AThrowingWriterDoesNotSkipOrRepeatItsNeighbor()
        {
            var original = MotionDispatcher.GetUnhandledExceptionHandler();
            try
            {
                int errors = 0;
                MotionDispatcher.RegisterUnhandledExceptionHandler(ex => errors++);
                var timing = new TweenTiming(1f, immediateBind: false);
                var first = new GeneratedTarget { OnWrite = _ => throw new InvalidOperationException() };
                var last = new GeneratedTarget();
                WriteValue.Play(first, 0f, 1f, in timing, Scheduler);
                WriteValue.Play(last, 0f, 1f, in timing, Scheduler);
                clock.Update(0.25);
                Assert.That(errors, Is.EqualTo(1));
                Assert.That(last.Writes, Is.EqualTo(1));
                Assert.That(last.Value, Is.EqualTo(0.25f));
            }
            finally { MotionDispatcher.RegisterUnhandledExceptionHandler(original); }
        }

        [Test]
        public void ResetFromAPropertyDiscardsEveryRemainingOutput()
        {
            var timing = new TweenTiming(1f, immediateBind: false);
            var first = new GeneratedTarget { OnWrite = _ => clock.Reset() };
            var last = new GeneratedTarget();
            WriteValue.Play(first, 0f, 1f, in timing, Scheduler);
            WriteValue.Play(last, 0f, 1f, in timing, Scheduler);
            clock.Update(0.5);
            Assert.That(Floats.Count, Is.Zero);
            Assert.That(last.Writes, Is.Zero);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void FinalWritePrecedesCompletionAndAwait(bool mix)
        {
            var timing = new TweenTiming(1f, immediateBind: false);
            var t = new GeneratedTarget();
            int completed = 0, awaited = 0;
            float onCompleteValue = -1f, onAwaitValue = -1f;
            var handle = WriteValue.Play(t, 0f, 7f, in timing, Scheduler, () =>
            {
                onCompleteValue = t.Value;
                completed++;
            });
            handle.GetAwaiter().OnCompleted(() =>
            {
                onAwaitValue = t.Value;
                awaited++;
            });
            if (mix) WriteOther.Play(t, 0f, 3f, in timing, Scheduler);

            clock.Update(0.5);
            Assert.That(completed, Is.Zero);
            Assert.That(awaited, Is.Zero);
            Assert.That(t.Value, Is.EqualTo(3.5f));
            clock.Update(0.5);
            clock.Update(0.5);
            Assert.That(completed, Is.EqualTo(1));
            Assert.That(awaited, Is.EqualTo(1));
            Assert.That(onCompleteValue, Is.EqualTo(7f));
            Assert.That(onAwaitValue, Is.EqualTo(7f));
            Assert.That(t.Other, Is.EqualTo(mix ? 3f : 0f));

            // Reuse both dense slots, including the one with the old callbacks.
            WriteValue.Play(t, 0f, 1f, in timing, Scheduler);
            WriteValue.Play(t, 0f, 2f, in timing, Scheduler);
            Assert.That(Floats.UniformWriter, Is.Not.Null);
            clock.Update(1);
            Assert.That(completed, Is.EqualTo(1));
            Assert.That(awaited, Is.EqualTo(1));
        }

        [Test]
        public void CompletionMayReplaceTheGroupWithAnotherProperty()
        {
            var t = new GeneratedTarget();
            var next = new GeneratedTarget();
            int completed = 0;
            var timing = new TweenTiming(1f, immediateBind: false);
            WriteValue.Play(t, 0f, 8f, in timing, Scheduler, () =>
            {
                completed++;
                clock.Reset();
                WriteOther.Play(next, 0f, 4f, in timing, Scheduler);
            });
            var old = WriteValue.Play(next, 0f, 6f, in timing, Scheduler, () => completed++);
            clock.Update(1);
            Assert.That(completed, Is.EqualTo(1));
            Assert.That(t.Value, Is.EqualTo(8f));
            Assert.That(next.Writes, Is.Zero);
            Assert.That(next.Other, Is.Zero);
            Assert.That(old.IsActive(), Is.False);
            Assert.That(Floats.Count, Is.EqualTo(1));
            clock.Update(0.25);
            Assert.That(next.Other, Is.EqualTo(1f));
        }

        [Test]
        public void CancelSuppressesCompletionAndExplicitCompleteDoesNotRepeatIt()
        {
            var t = new GeneratedTarget();
            int completed = 0;
            var timing = new TweenTiming(1f, immediateBind: false);
            var first = WriteValue.Play(t, 0f, 1f, in timing, Scheduler, () => completed++);
            var second = WriteValue.Play(t, 0f, 2f, in timing, Scheduler, () => completed++);
            first.Cancel();
            Assert.That(completed, Is.Zero);
            second.Complete();
            Assert.That(t.Value, Is.EqualTo(2f));
            Assert.That(completed, Is.EqualTo(1));
            clock.Update(1.5);
            Assert.That(t.Writes, Is.EqualTo(1));
            Assert.That(completed, Is.EqualTo(1));
        }

        [Test]
        public void FailedImmediateWriteDoesNotReserveARowOrKeepCallbacks()
        {
            int completed = 0;
            var t = new GeneratedTarget { OnWrite = _ => throw new InvalidOperationException() };
            var timing = new TweenTiming(1f);
            Assert.Throws<InvalidOperationException>(() =>
                WriteValue.Play(t, 0f, 1f, in timing, Scheduler, () => completed++));
            Assert.That(Floats.Count, Is.Zero);
            WriteOther.Play(t, 0f, 3f, in timing, Scheduler);
            clock.Update(1);
            Assert.That(t.Other, Is.EqualTo(3f));
            Assert.That(completed, Is.Zero);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void BuiltInSchedulersRejectRequestsWithoutAnInitializedBuilder(bool playerLoop)
        {
            var scheduler = playerLoop ? MotionScheduler.Update : Scheduler;
            var request = default(MotionScheduleRequest<float, NoOptions, FloatMotionAdapter>);
            Assert.Throws<InvalidOperationException>(() => scheduler.Schedule(ref request));
            Assert.That(Floats.Count, Is.Zero);
        }

        sealed class Forwarder : IMotionScheduler
        {
            readonly IMotionScheduler inner;
            public Forwarder(IMotionScheduler inner) => this.inner = inner;
            public int Calls;

            public MotionHandle Schedule<TValue, TOptions, TAdapter>(ref MotionScheduleRequest<TValue, TOptions, TAdapter> request)
                where TValue : unmanaged
                where TOptions : unmanaged, IMotionOptions
                where TAdapter : unmanaged, IMotionAdapter<TValue, TOptions>
            {
                Calls++;
                return inner.Schedule(ref request);
            }
        }

        [Test]
        public void CustomSchedulerReceivesTheBindingAndTimeOptions()
        {
            var timing = new TweenTiming(1f, Ease.InQuad, 0.25f, 3, LoopType.Yoyo);
            var t = new GeneratedTarget();
            var scheduler = new Forwarder(Scheduler);
            int completed = 0;
            var h = WriteValue.Play(t, 0f, 8f, in timing, scheduler, () => completed++);
            Assert.That(scheduler.Calls, Is.EqualTo(1));
            Assert.That(t.Writes, Is.EqualTo(1));
            Assert.That(h.Loops, Is.EqualTo(3));
            clock.Update(0.75);
            Assert.That(t.Value, Is.EqualTo(2f));
            Assert.That(completed, Is.Zero);
            clock.Update(3);
            Assert.That(completed, Is.EqualTo(1));
        }

        [Test]
        public void AUnityPropertyAndTheDefaultUpdateClockReturnAnOrdinaryHandle()
        {
            var go = new GameObject("Tween property");
            try
            {
                var handle = WriteScale.Play(go.transform, Vector3.zero, Vector3.one, 2f, Ease.InQuad);
                Assert.That(go.transform.localScale, Is.EqualTo(Vector3.zero));
                handle.Time = 1;
                Assert.That(go.transform.localScale, Is.EqualTo(Vector3.one * 0.25f));
                Assert.IsTrue(handle.TryCancel());
                Assert.IsFalse(handle.TryCancel());
            }
            finally { UnityEngine.Object.Destroy(go); }
        }

        [Test]
        public void RejectMissingTargetOrCurveBeforeScheduling()
        {
            Assert.Throws<ArgumentNullException>(() => WriteValue.Play(null, 0f, 1f, 0.5f));
            Assert.Throws<ArgumentException>(() => new TweenTiming(1f, Ease.CustomAnimationCurve));
            Assert.That(Floats.Count, Is.Zero);
        }
    }
}
