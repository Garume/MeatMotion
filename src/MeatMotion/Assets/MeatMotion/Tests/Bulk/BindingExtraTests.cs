using NUnit.Framework;

namespace MeatMotion.Bulk.Tests.Runtime
{
    // The bulk fork keeps a binding's second and third state in a separate column, made by the first motion bound
    // with two or three states. Every state must reach its setter through updates, Complete, SetTime and the swaps of
    // compaction, in the inline path and in jobs.
    public class BindingExtraTests
    {
        sealed class Box { public float V; public int Calls; }

        [TestCase(40)]
        [TestCase(1500)]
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
