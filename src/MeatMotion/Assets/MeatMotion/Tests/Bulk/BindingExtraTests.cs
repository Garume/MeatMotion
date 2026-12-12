using MeatMotion.Bulk.Adapters;
using NUnit.Framework;

namespace MeatMotion.Bulk.Tests.Runtime
{
    // Extra states must survive updates, Complete, SetTime and compaction both inline and in jobs.
    public class BindingExtraTests
    {
        sealed class Box { public float V; public int Calls; }

        [Test]
        public void EachAdditionalColumnIsLazyAndReleasesReferencesAfterRemoval()
        {
            var dispatcher = new ManualMotionDispatcher();
            try
            {
                var storage = dispatcher.GetOrCreateRunner<float, NoOptions, FloatMotionAdapter>().Storage;
                var builder = LMotion.Create(0f, 1f, 1f).WithScheduler(dispatcher.Scheduler).WithImmediateBind(false);
                var a = new Box();
                var b = new Box();
                var c = new Box();
                var first = builder.Bind(a, static (v, x) => x.V = v);
                Assert.That(storage.BindingColumns.Second, Is.Null);
                Assert.That(storage.BindingColumns.Third, Is.Null);

                var pair = builder.Bind(a, b, static (v, x, y) => y.V = v);
                Assert.That(storage.BindingColumns.Second[1].Value, Is.SameAs(b));
                Assert.That(storage.BindingColumns.Third, Is.Null);
                for (int i = 0; i < 520; ++i)
                    builder.Bind(a, b, static (v, x, y) => y.V = v);
                Assert.That(storage.BindingColumns.Third, Is.Null);

                var triple = builder.Bind(a, b, c, static (v, x, y, z) => z.V = v);
                var last = storage.Count - 1;
                first.Cancel();
                dispatcher.Update(0.25);
                Assert.That(c.V, Is.EqualTo(0.25f));
                Assert.That(storage.GetBindingExtra(triple).State2, Is.SameAs(c));
                Assert.That(storage.GetBindingExtra(pair).State2, Is.Null);
                Assert.That(storage.BindingColumns.Second[last].Value, Is.Null);
                Assert.That(storage.BindingColumns.Third[last].Value, Is.Null);

                triple.Cancel();
                dispatcher.Update(0.25);
                Assert.That(c.V, Is.EqualTo(0.25f));
                Assert.That(b.V, Is.EqualTo(0.5f));
                Assert.That(storage.BindingColumns.Third[0].Value, Is.Null);
                dispatcher.Reset();
                foreach (var entry in storage.BindingColumns.Second) Assert.That(entry.Value, Is.Null);
                foreach (var entry in storage.BindingColumns.Third) Assert.That(entry.Value, Is.Null);
            }
            finally { dispatcher.Reset(); }
        }

        [Test]
        public void CreatingTheFirstThreeStateBindingInsideASetterRefreshesTheColumns()
        {
            var dispatcher = new ManualMotionDispatcher();
            var first = new Box();
            var second = new Box();
            var third = new Box();
            MotionHandle added = default;
            try
            {
                var builder = LMotion.Create(0f, 1f, 1f).WithScheduler(dispatcher.Scheduler).WithImmediateBind(false);
                builder.Bind(first, second, (value, a, b) =>
                {
                    if (++a.Calls > 1) return;
                    added = builder.Bind(first, second, third, static (v, x, y, z) =>
                    {
                        z.Calls++;
                        z.V = v + x.V + y.V;
                    });
                });
                builder.Bind(first, second, static (v, a, b) => { a.V = v; b.V = v * 2; b.Calls++; });
                dispatcher.Update(0.25);
                Assert.That(third.Calls, Is.Zero);
                Assert.That(second.Calls, Is.EqualTo(1));
                dispatcher.Update(0.25);
                Assert.That(third.Calls, Is.EqualTo(1));
                Assert.That(third.V, Is.EqualTo(1.75f));
                added.Cancel();
                dispatcher.Update(0.125);
                var reused = builder.Bind(first, second, static (v, a, b) => b.V = v);
                var extra = MotionManager.GetBindingExtra(reused);
                Assert.That(extra.State1, Is.SameAs(second));
                Assert.That(extra.State2, Is.Null);
            }
            finally { dispatcher.Reset(); }
        }

        [TestCase(40)]
        [TestCase(1500)]
        [TestCase(4097)]
        public void TwoAndThreeStates_ReachTheSetter(int count)
        {
            var dispatcher = new ManualMotionDispatcher();
            var one = new Box[count];
            var two = new Box[count];
            var three = new Box[count];
            var handles = new MotionHandle[count * 3];
            for (int i = 0; i < count; i++)
            {
                one[i] = new Box(); two[i] = new Box(); three[i] = new Box();
                float d = 0.2f + (i % 5) * 0.1f;
                handles[3 * i] = LMotion.Create(0f, 1f, d).WithScheduler(dispatcher.Scheduler)
                    .Bind(one[i], static (v, a) => { a.V = v; a.Calls++; });
                handles[3 * i + 1] = LMotion.Create(0f, 2f, d).WithScheduler(dispatcher.Scheduler)
                    .Bind(two[i], one[i], static (v, a, b) => { a.V = v; a.Calls++; Assert.That(b, Is.Not.Null); });
                handles[3 * i + 2] = LMotion.Create(0f, 3f, d).WithScheduler(dispatcher.Scheduler)
                    .Bind(three[i], two[i], one[i], static (v, a, b, c) => { a.V = v; a.Calls++; Assert.That(b, Is.Not.Null); Assert.That(c, Is.Not.Null); });
            }

            // Removals make compaction swap rows; seeking and completing call the setter outside the update.
            for (int i = 0; i < count; i += 6) handles[3 * i + 1].Cancel();
            dispatcher.Update(0.1);
            for (int i = 1; i < count; i += 6) handles[3 * i + 2].Time = 0.05;
            for (int i = 2; i < count; i += 6) handles[3 * i + 2].Complete();
            for (int f = 0; f < 60; f++) dispatcher.Update(1 / 60.0);

            for (int i = 0; i < count; i++)
            {
                Assert.That(one[i].V, Is.EqualTo(1f), "one-state motion {0}", i);
                if (i % 6 != 0) Assert.That(two[i].V, Is.EqualTo(2f), "two-state motion {0}", i);
                Assert.That(three[i].V, Is.EqualTo(3f), "three-state motion {0}", i);
                Assert.That(three[i].Calls, Is.GreaterThan(1), "three-state motion {0}", i);
            }
            dispatcher.Reset();
        }
    }
}
