using NUnit.Framework;
using UnityEngine;

namespace MeatMotion.Bulk.Tests.Runtime
{
    public class SchedulingTests
    {
        sealed class TimelineTarget
        {
            public MotionHandle Handle;
            float value;
            int writes, loops, completions, cancellations;

            public TimelineTarget(ManualMotionDispatcher clock, int id, AnimationCurve curve)
            {
                // The editor may switch from managed code to Burst between the
                // two updates. Use binary time steps and polynomial curves so an
                // exact comparison tests the scheduler on either backend.
                float duration = (1 << ((id / 5) % 3)) / 2f;
                var builder = LMotion.Create(0f, (id + 1) / 64f, duration)
                    .WithScheduler(clock.Scheduler).WithImmediateBind(false)
                    .WithDelay((id % 5) / 32f, (DelayType)(id % 2), id % 3 == 0)
                    .WithLoops(id % 13 == 0 ? -1 : 1 + id % 4, (LoopType)((id / 3) % 4))
                    .WithOnLoopComplete(n => loops += n)
                    .WithOnComplete(() => completions++)
                    .WithOnCancel(() => cancellations++);
                if (id % 31 == 0) builder = builder.WithEase(curve);
                else builder = builder.WithEase(((id * 3 + id / 7) % 7) switch
                {
                    1 => Ease.InQuad,
                    2 => Ease.OutQuad,
                    3 => Ease.InOutQuad,
                    4 => Ease.InCubic,
                    5 => Ease.OutCubic,
                    6 => Ease.InOutCubic,
                    _ => Ease.Linear
                });
                Handle = builder.Bind(x => { value = x; writes++; });
                if (id % 7 == 0) Handle.Preserve();
            }

            public void Compare(TimelineTarget other, int index, int frame)
            {
                var a = Handle;
                var b = other.Handle;
                if (!value.Equals(other.value) || writes != other.writes || loops != other.loops ||
                    completions != other.completions || cancellations != other.cancellations ||
                    a.IsValid() != b.IsValid() || a.IsActive() != b.IsActive() || a.IsPlaying() != b.IsPlaying())
                    Assert.Fail($"Target {index}, frame {frame}: values {value:R}/{other.value:R}, " +
                        $"writes {writes}/{other.writes}, loops {loops}/{other.loops}, " +
                        $"completed {completions}/{other.completions}, canceled {cancellations}/{other.cancellations}, " +
                        $"valid {a.IsValid()}/{b.IsValid()}, active {a.IsActive()}/{b.IsActive()}, " +
                        $"playing {a.IsPlaying()}/{b.IsPlaying()}");
                if (a.IsValid() && (a.Time != b.Time || a.Delay != b.Delay || a.Duration != b.Duration ||
                    a.CompletedLoops != b.CompletedLoops || a.PlaybackSpeed != b.PlaybackSpeed))
                    Assert.Fail($"Different handle state for target {index} at frame {frame}");
            }
        }

        [Test]
        public void MixedTimelinesMatchSmallGroupsAcrossGrowthRemovalAndJobScheduling()
        {
            var group = new ManualMotionDispatcher();
            var small = new ManualMotionDispatcher[8];
            for (int i = 0; i < small.Length; ++i) small[i] = new ManualMotionDispatcher();
            try
            {
                var curve = AnimationCurve.EaseInOut(0, -0.25f, 1, 0.75f);
                var items = new TimelineTarget[811];
                var references = new TimelineTarget[items.Length];
                int size = 0;

                void Add(int until)
                {
                    for (; size < until; ++size)
                    {
                        items[size] = new TimelineTarget(group, size, curve);
                        references[size] = new TimelineTarget(small[size % small.Length], size, curve);
                    }
                }

                Add(733);
                for (int frame = 0; frame < 48; ++frame)
                {
                    if (frame == 2)
                    {
                        for (int i = 1; i < size; i += 5)
                        {
                            items[i].Handle.PlaybackSpeed = references[i].Handle.PlaybackSpeed = (i % 6 + 1) * 0.5f;
                            items[i].Handle.Time = references[i].Handle.Time = (i % 15) / 32.0;
                        }
                        for (int i = 3; i < size; i += 11)
                        {
                            items[i].Handle.Cancel();
                            references[i].Handle.Cancel();
                        }
                        Add(items.Length);
                    }
                    if (frame == 4)
                    {
                        // Force the same storage past the inline work budget, then let
                        // it shrink below the budget and compare the surviving handles.
                        for (int i = 0; i < 3571; i++)
                            LMotion.Create(1f, 0f, 0.125f).WithScheduler(group.Scheduler).RunWithoutBinding();
                    }
                    if (frame == 12)
                    {
                        for (int i = 0; i < size; i += 7)
                        {
                            if (!references[i].Handle.IsActive()) continue;
                            items[i].Handle.Time = references[i].Handle.Time = 0.25;
                        }
                    }
                    group.Update(0.0625);
                    foreach (var clock in small) clock.Update(0.0625);
                    for (int i = 0; i < size; i++) items[i].Compare(references[i], i, frame);
                }
            }
            finally
            {
                group.Reset();
                foreach (var clock in small) clock.Reset();
            }
        }

        [Test]
        public void EarlierSetterCanCancelAndSeekAcrossAnEaseGroup()
        {
            var clock = new ManualMotionDispatcher();
            const int count = 637, seek = 331, cancel = 612;
            var handles = new MotionHandle[count];
            var written = new int[count];
            var values = new float[count];
            try
            {
                for (int i = 0; i < count; i++)
                {
                    int id = i;
                    var ease = id == seek ? Ease.Linear : (Ease)(id * 13 % (int)Ease.CustomAnimationCurve);
                    handles[id] = LMotion.Create(0f, 4f, 1f).WithEase(ease)
                        .WithScheduler(clock.Scheduler).WithImmediateBind(false).Bind(x =>
                        {
                            values[id] = x;
                            if (++written[id] == 1 && id == 0)
                            {
                                handles[cancel].Cancel();
                                handles[seek].Time = 0.75;
                            }
                        });
                }
                clock.Update(0.25);
                Assert.That(written[seek], Is.EqualTo(1));
                Assert.That(values[seek], Is.EqualTo(3f));
                Assert.That(written[cancel], Is.Zero);
                clock.Update(0.125);
                Assert.That(written[seek], Is.EqualTo(2));
                Assert.That(values[seek], Is.EqualTo(3.5f));
                Assert.That(handles[cancel].IsValid(), Is.False);
            }
            finally { clock.Reset(); }
        }

        [TestCase(121)]
        [TestCase(2351)]
        public void EachCurveFollowsItsTargetAcrossCompactionAndReuse(int count)
        {
            var clock = new ManualMotionDispatcher();
            var curves = new[]
            {
                AnimationCurve.Linear(0, 0.25f, 1, 0.75f),
                AnimationCurve.Linear(0, 1f, 1, -0.5f),
                AnimationCurve.Linear(0, -0.25f, 1, 1.5f)
            };
            var handles = new MotionHandle[count];
            var output = new float[count];

            void Add(int id, int wave)
            {
                var b = LMotion.Create(0f, 1f, 1f).WithScheduler(clock.Scheduler);
                if ((id + wave) % 3 == 0) b = b.WithEase(curves[(id / 3 + wave) % curves.Length]);
                handles[id] = b.Bind(x => output[id] = x);
            }

            void Check(int id, int wave, float time)
            {
                float expected = (id + wave) % 3 == 0 ? curves[(id / 3 + wave) % curves.Length].Evaluate(time) : time;
                if (!(Mathf.Abs(output[id] - expected) < 0.00001f))
                    Assert.Fail($"Target {id} in wave {wave} wrote {output[id]} instead of {expected}");
            }

            try
            {
                for (int i = 0; i < count; ++i) Add(i, 0);
                // Force separate job payloads in the larger case.
                for (int i = 0; i < count / 2; ++i)
                    LMotion.Create(Vector3.zero, Vector3.one, 1f).WithScheduler(clock.Scheduler)
                        .WithEase(curves[i % curves.Length]).Bind(static _ => { });
                clock.Update(0.125);
                for (int i = 0; i < count; i += 4) handles[i].Cancel();
                clock.Update(0.125);
                for (int i = 0; i < count; ++i)
                {
                    if (i % 4 == 0)
                    {
                        Assert.That(handles[i].IsValid(), Is.False);
                        Add(i, 1);
                    }
                    else Check(i, 0, 0.25f);
                }

                clock.Update(0.125);
                for (int i = 0; i < count; ++i)
                {
                    int wave = i % 4 == 0 ? 1 : 0;
                    Check(i, wave, wave == 0 ? 0.375f : 0.125f);
                    handles[i].Time = 0.625;
                    Check(i, wave, 0.625f);
                    handles[i].Complete();
                    Check(i, wave, 1f);
                }

                clock.Update(0.125);
                for (int i = 0; i < count; ++i) Add(i, 2);
                clock.Update(0.25);
                for (int i = 0; i < count; ++i) Check(i, 2, 0.25f);
            }
            finally { clock.Reset(); }
        }

        sealed class Item
        {
            public int Writes;
            public Vector3 Value;
            public int Completions;
            public void Complete() => Completions++;
        }

        [Test]
        public void BuiltInAdaptersProduceTheExpectedValueAndComplete()
        {
            var dispatcher = new ManualMotionDispatcher();
            int completed = 0;
            try
            {
                void Check<TValue, TOptions, TAdapter>(MotionBuilder<TValue, TOptions, TAdapter> builder, TValue expected)
                    where TValue : unmanaged
                    where TOptions : unmanaged, IMotionOptions
                    where TAdapter : unmanaged, IMotionAdapter<TValue, TOptions>
                {
                    int writes = 0;
                    TValue current = default;
                    var handle = builder.WithScheduler(dispatcher.Scheduler).WithImmediateBind(false)
                        .WithOnComplete(() => completed++).Bind(value => { current = value; writes++; });
                    dispatcher.Update(0.5);
                    Assert.That(current, Is.EqualTo(expected));
                    Assert.That(writes, Is.EqualTo(1));
                    dispatcher.Update(0.5);
                    dispatcher.Update(0.125);
                    Assert.That(writes, Is.EqualTo(2));
                    Assert.That(handle.IsValid(), Is.False);
                }

                Check(LMotion.Create(4f, 8f, 1f), 6f);
                Check(LMotion.Create(-5d, 8d, 1f), 1.5d);
                Check(LMotion.Create(0, 6, 1f), 3);
                Check(LMotion.Create(0L, 6000000000L, 1f), 3000000000L);
                Check(LMotion.Create(Vector2.zero, Vector2.one, 1f), Vector2.one * 0.5f);
                Check(LMotion.Create(Vector3.zero, Vector3.one, 1f), Vector3.one * 0.5f);
                Check(LMotion.Create(Vector4.zero, Vector4.one, 1f), Vector4.one * 0.5f);
                Check(LMotion.Create(Quaternion.identity, Quaternion.identity, 1f), Quaternion.identity);
                Check(LMotion.Create(Color.black, Color.white, 1f), Color.gray);
                Check(LMotion.Create(default(Rect), new Rect(2f, 4f, 6f, 8f), 1f), new Rect(1f, 2f, 3f, 4f));
                Assert.That(completed, Is.EqualTo(10));
            }
            finally { dispatcher.Reset(); }
        }

        [Test]
        public void UnevenGroupsShareAFrameWithoutSharingValuesOrCallbacks()
        {
            var dispatcher = new ManualMotionDispatcher();
            var handles = new System.Collections.Generic.List<MotionHandle>();
            var checks = new System.Collections.Generic.List<System.Action>();
            int next = 0, outOfOrder = 0, completed = 0, cancels = 0;
            try
            {
                void Add<TValue, TOptions, TAdapter>(int count,
                    System.Func<int, MotionBuilder<TValue, TOptions, TAdapter>> create,
                    System.Func<int, TValue> expected)
                    where TValue : unmanaged
                    where TOptions : unmanaged, IMotionOptions
                    where TAdapter : unmanaged, IMotionAdapter<TValue, TOptions>
                {
                    int start = handles.Count;
                    var results = new TValue[count];
                    var writes = new int[count];
                    for (int i = 0; i < count; ++i)
                    {
                        int slot = i;
                        handles.Add(create(i).WithScheduler(dispatcher.Scheduler).WithImmediateBind(false)
                            .WithOnComplete(() => completed++).WithOnCancel(() => cancels++)
                            .Bind(value =>
                            {
                                if (++writes[slot] == 1 && next++ != start + slot) ++outOfOrder;
                                results[slot] = value;
                            }));
                    }
                    checks.Add(() =>
                    {
                        for (int i = 0; i < count; ++i)
                        {
                            if (writes[i] != 1 || !results[i].Equals(expected(i)))
                                Assert.Fail($"{typeof(TAdapter).Name}[{i}] wrote {results[i]} {writes[i]} times");
                        }
                    });
                }

                Add(365, i => LMotion.Create(i * 1f, i + 4f, 1f), i => i + 2f);
                Add(341, i => LMotion.Create(i * 1d, i + 6d, 1f), i => i + 3d);
                Add(357, i => LMotion.Create(i, i + 8, 1f), i => i + 4);
                Add(293, i => LMotion.Create(i * 1L, i + 10L, 1f), i => i + 5L);
                Add(403, i => LMotion.Create(Vector2.zero, Vector2.one * (2 * i), 1f), i => Vector2.one * i);
                Add(335, i => LMotion.Create(Vector3.zero, Vector3.up * (2 * i), 1f), i => Vector3.up * i);
                Add(329, i => LMotion.Create(Vector4.zero, Vector4.one * (2 * i), 1f), i => Vector4.one * i);
                Add(322, _ => LMotion.Create(Quaternion.identity, Quaternion.identity, 1f), _ => Quaternion.identity);
                Add(307, _ => LMotion.Create(Color.black, Color.white, 1f), _ => Color.gray);
                Add(364, i => LMotion.Create(default(Rect), new Rect(2, 4, 6, i * 2), 1f), i => new Rect(1, 2, 3, i));
                // A distinct, stateful adapter follows the numeric groups.
                Add(271, i => LMotion.Punch.Create(i * 1f, 0f, 1f), i => i * 1f);

                dispatcher.Update(0.5);
                foreach (var check in checks) check();
                Assert.That(next, Is.EqualTo(handles.Count));
                Assert.That(outOfOrder, Is.Zero);
                for (int i = 0; i < handles.Count; i += 5) handles[i].Cancel();
                dispatcher.Update(0.25);
                dispatcher.Update(0.25);
                dispatcher.Update(0.125);
                Assert.That(cancels, Is.EqualTo((handles.Count + 4) / 5));
                Assert.That(completed, Is.EqualTo(handles.Count - cancels));
                foreach (var handle in handles) Assert.That(handle.IsValid(), Is.False);
            }
            finally { dispatcher.Reset(); }
        }

        [Test]
        public void MixedEasesKeepSetterOrderAfterCompactionGrowthAndReset()
        {
            var dispatcher = new ManualMotionDispatcher();
            var handles = new System.Collections.Generic.List<MotionHandle>();
            var dense = new System.Collections.Generic.List<int>();
            var writes = new System.Collections.Generic.List<int>();
            var removed = new System.Collections.Generic.List<int>();
            try
            {
                void Add(int count)
                {
                    for (int k = 0; k < count; ++k)
                    {
                        int id = handles.Count;
                        dense.Add(id);
                        handles.Add(LMotion.Create(0f, 1f, 10f)
                            .WithScheduler(dispatcher.Scheduler)
                            .WithEase((Ease)((id * 17) % (int)Ease.CustomAnimationCurve))
                            .WithImmediateBind(false).Bind(_ => writes.Add(id)));
                    }
                }

                void Tick()
                {
                    writes.Clear();
                    dispatcher.Update(0.125);
                    Assert.That(writes, Is.EqualTo(dense));
                }

                Add(773);
                Tick();
                for (int turn = 0; turn < 6; ++turn)
                {
                    removed.Clear();
                    for (int i = 3; i < dense.Count; i += 11) removed.Add(dense[i]);
                    // Cancellation order is deliberately different from dense order.
                    for (int i = removed.Count - 1; i >= 0; i--) handles[removed[i]].Cancel();
                    foreach (int id in removed)
                    {
                        int index = dense.IndexOf(id);
                        dense[index] = dense[dense.Count - 1];
                        dense.RemoveAt(dense.Count - 1);
                    }
                    Tick();
                    Add(removed.Count + 1);
                    Tick();
                    Tick();
                }

                dispatcher.Reset();
                int reusedCount = dense.Count;
                dense.Clear();
                Add(reusedCount);
                Tick();
            }
            finally { dispatcher.Reset(); }
        }

        [TestCase(5)]
        [TestCase(3073)]
        public void WholeGroupCanBeRecreatedFromAnEarlierRunner(int count)
        {
            var dispatcher = new ManualMotionDispatcher();
            bool replace = false;
            float value = -1f;
            int completed = 0;
            try
            {
                var scheduler = dispatcher.Scheduler;
                var original = new MotionHandle[count];
                var curve = AnimationCurve.Linear(0f, 0f, 1f, 1f);
                LMotion.Create(Vector3.zero, Vector3.one, 10f).WithScheduler(scheduler)
                    .WithImmediateBind(false).Bind(_ =>
                    {
                        if (!replace) return;
                        replace = false;
                        LMotion.Create(0f, 1f, 1f).WithScheduler(scheduler).WithEase(curve)
                            .WithImmediateBind(false).Bind(v => value = v);
                    });
                for (int i = 0; i < count; i++)
                {
                    var builder = LMotion.Create(0f, 1f, 1f).WithScheduler(scheduler)
                        .WithOnComplete(() => completed++);
                    if (i == 0) builder = builder.WithEase(curve);
                    original[i] = builder.RunWithoutBinding();
                }
                dispatcher.Update(1.0);
                Assert.That(completed, Is.EqualTo(count));
                replace = true;
                dispatcher.Update(0.125);
                foreach (var handle in original) Assert.That(handle.IsValid(), Is.False);
                Assert.That(value, Is.EqualTo(-1f));
                dispatcher.Update(0.5);
                Assert.That(value, Is.EqualTo(0.5f).Within(0.00001f));
                Assert.That(completed, Is.EqualTo(count));
            }
            finally { dispatcher.Reset(); }
        }

        [TestCase(16)]
        [TestCase(17)]
        [TestCase(511)]
        [TestCase(512)]
        [TestCase(513)]
        [TestCase(1024)]
        [TestCase(1025)]
        [TestCase(1536)]
        [TestCase(1537)]
        [TestCase(2048)]
        [TestCase(2049)]
        [TestCase(3001)]
        public void MixedRunnersPreserveValuesAndCallbacksAsCountsChange(int count)
        {
            var dispatcher = new ManualMotionDispatcher();
            try
            {
                var handles = new MotionHandle[count];
                var items = new Item[count];
                int floatWrites = 0;
                System.Action<float> write = _ => floatWrites++;
                for (int i = 0; i < count; i++)
                {
                    var item = items[i] = new Item();
                    handles[i] = LMotion.Create(Vector3.one * i, Vector3.one * (i + 8), 1f)
                        .WithScheduler(dispatcher.Scheduler).WithEase(Ease.InQuad)
                        .WithOnComplete(item.Complete).WithImmediateBind(false)
                        .Bind(item, static (v, target) => { target.Value = v; target.Writes++; });
                    LMotion.Create(0f, 1f, 1f).WithScheduler(dispatcher.Scheduler)
                        .WithImmediateBind(false).Bind(write);
                }

                dispatcher.Update(0.5);
                for (int i = 0; i < count; i++)
                {
                    Assert.That(items[i].Value, Is.EqualTo(Vector3.one * (i + 2)));
                    if (i % 3 == 0) handles[i].Cancel();
                }
                // One custom curve changes the evaluation cost, then disappears on the next compaction.
                var curve = LMotion.Create(Vector3.zero, Vector3.one, 1f)
                    .WithScheduler(dispatcher.Scheduler)
                    .WithEase(AnimationCurve.Linear(0, 0, 1, 1)).RunWithoutBinding();
                dispatcher.Update(0.25);
                curve.Cancel();
                dispatcher.Update(0.25);
                dispatcher.Update(0.1);
                Assert.That(floatWrites, Is.EqualTo(3 * count));
                for (int i = 0; i < count; i++)
                {
                    bool canceled = i % 3 == 0;
                    Assert.That(items[i].Value, Is.EqualTo(Vector3.one * (i + (canceled ? 2 : 8))));
                    Assert.That(items[i].Writes, Is.EqualTo(canceled ? 1 : 3));
                    Assert.That(items[i].Completions, Is.EqualTo(canceled ? 0 : 1));
                    Assert.That(handles[i].IsValid(), Is.False);
                }
            }
            finally { dispatcher.Reset(); }
        }
    }
}
