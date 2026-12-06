#if MEATMOTION_PAGE_STATS
using System;
using NUnit.Framework;

namespace MeatMotion.Tests
{
    // PageAgreementTests proves that pages and the one-at-a-time path give the same values, so it
    // cannot see a page that falls back for good. These scenarios count which path Tick took.
    public sealed class PagePathTests
    {
        const int Count = 3000;
        const double Frame = 1d / 60;

        sealed class Cell { public float Value; }
        static readonly Action<float, Cell> Set = (v, c) => c.Value = v;

        MotionWorld world;
        bool tracked;

        [SetUp]
        public void SetUp()
        {
            tracked = MotionDebugger.Enabled;
            MotionDebugger.Enabled = false;
            world = new MotionWorld(Count);
        }

        [TearDown]
        public void TearDown()
        {
            world.Dispose();
            MotionDebugger.Enabled = tracked;
        }

        MotionHandle Create(float duration) => MMotion.Create(0f, 1f, duration).WithScheduler(world).Bind(new Cell(), Set);

        void AssertMostlyPaged(int frames)
        {
            PageStats.Reset();
            for (int i = 0; i < frames; i++) world.Tick(Frame);
            Assert.That(PageStats.Float, Is.GreaterThan(0));
            Assert.That(PageStats.Individual * 20, Is.LessThanOrEqualTo(PageStats.Float),
                $"{PageStats.Individual} of {PageStats.Float} bindings took the one-at-a-time path");
        }

        [Test]
        public void SameStartWithDifferentDurations()
        {
            var random = new Random(1);
            for (int i = 0; i < Count; i++) Create(.5f + (float)random.NextDouble());
            world.Tick(Frame);
            AssertMostlyPaged(80);
        }

        [Test]
        public void StaggeredStartsThatEnd()
        {
            var random = new Random(2);
            for (int frame = 0; frame < 75; frame++)
            {
                for (int i = 0; i < 40; i++) Create(1f + (float)random.NextDouble());
                world.Tick(Frame);
            }
            AssertMostlyPaged(60);
        }

        [Test]
        public void SharedLoopsWithOneCancelled()
        {
            var handles = new MotionHandle[Count];
            for (int i = 0; i < Count; i++)
                handles[i] = MMotion.Create(0f, 1f, .5f).WithScheduler(world).WithLoops(-1, LoopType.Yoyo).Bind(new Cell(), Set);
            world.Tick(Frame);
            for (int i = 100; i < Count; i += 256) handles[i].Cancel();
            AssertMostlyPaged(60);
        }

        [Test]
        public void OnePlaybackSpeedPerPage()
        {
            for (int i = 0; i < Count; i++)
            {
                var handle = Create(100f);
                if (i % 256 == 100) handle.PlaybackSpeed = 2f;
            }
            world.Tick(Frame);
            AssertMostlyPaged(30);
        }
    }
}
#endif
