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

        [TestCase(16)]
        [TestCase(17)]
        [TestCase(511)]
        [TestCase(512)]
        [TestCase(513)]
        [TestCase(1024)]
        [TestCase(1025)]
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
