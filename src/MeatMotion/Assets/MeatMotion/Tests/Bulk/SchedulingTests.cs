using NUnit.Framework;
using UnityEngine;

namespace MeatMotion.Bulk.Tests.Runtime
{
    public class SchedulingTests
    {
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
