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
