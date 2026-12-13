using System.Collections.Generic;
using NUnit.Framework;

namespace MeatMotion.Bulk.Tests.Runtime
{
    public class HandleLifetimeTests
    {
        [TestCase(false, false)]
        [TestCase(true, false)]
        [TestCase(false, true)]
        [TestCase(true, true)]
        public void SeekRewindDuringCallbackWinsEvenWhenStorageGrows(bool grow, bool rewindInLoop)
        {
            var dispatcher = new ManualMotionDispatcher();
            MotionHandle handle = default;
            int loops = 0, completions = 0;
            void Rewind()
            {
                if (grow) dispatcher.EnsureStorageCapacity<float, NoOptions, Adapters.FloatMotionAdapter>(128);
                handle.Time = 0;
            }
            try
            {
                handle = LMotion.Create(0f, 1f, 1f)
                    .WithScheduler(dispatcher.Scheduler).WithImmediateBind(false)
                    .WithOnLoopComplete(_ => { loops++; if (rewindInLoop) Rewind(); })
                    .WithOnComplete(() => completions++)
                    .Bind(value => { if (value == 1f && !rewindInLoop) Rewind(); });
                handle.Time = 1;
                Assert.That(handle.Time, Is.Zero);
                Assert.That(loops, Is.EqualTo(rewindInLoop ? 1 : 0));
                Assert.That(completions, Is.Zero);
            }
            finally { dispatcher.Reset(); }
        }

        [Test]
        public void ResetNeverLetsAnOldHandleCancelTheReplacement()
        {
            var dispatcher = new ManualMotionDispatcher();
            try
            {
                var builder = LMotion.Create(0f, 1f, 1f).WithScheduler(dispatcher.Scheduler);
                var original = builder.RunWithoutBinding();
                dispatcher.Reset();
                var replacement = builder.RunWithoutBinding();
                Assert.That(original.IsValid(), Is.False);
                Assert.That(original.IsActive(), Is.False);
                Assert.That(original.TryCancel(), Is.False);
                Assert.That(replacement.IsActive(), Is.True);
            }
            finally { dispatcher.Reset(); }
        }

        [Test]
        public void SwapRemovalGrowthAndResetKeepHandlesUnique()
        {
            var dispatcher = new ManualMotionDispatcher();
            var live = new List<MotionHandle>();
            var seen = new HashSet<MotionHandle>();
            var rng = new System.Random(1831);
            try
            {
                var builder = LMotion.Create(0f, 1f, 100f).WithScheduler(dispatcher.Scheduler);
                for (int step = 0; step < 128; step++)
                {
                    int creates = rng.Next(1, 100);
                    for (int i = 0; i < creates; i++)
                    {
                        var handle = builder.RunWithoutBinding();
                        Assert.That(seen.Add(handle), Is.True, "Duplicate handle at step {0}", step);
                        live.Add(handle);
                    }
                    var removed = new List<MotionHandle>();
                    for (int j = rng.Next(live.Count + 1); j > 0; j--)
                    {
                        int k = rng.Next(live.Count);
                        live[k].Cancel();
                        removed.Add(live[k]);
                        live.RemoveAt(k);
                    }
                    dispatcher.Update(0.01);
                    foreach (var h in live) Assert.That(h.IsActive(), Is.True);
                    foreach (var h in removed) Assert.That(h.IsValid(), Is.False);
                    if (step % 13 == 12)
                    {
                        dispatcher.Reset();
                        live.Clear();
                    }
                }
            }
            finally { dispatcher.Reset(); }
        }
    }
}
