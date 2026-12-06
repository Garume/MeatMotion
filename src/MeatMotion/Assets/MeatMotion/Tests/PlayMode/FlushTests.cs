using System;
using NUnit.Framework;

namespace MeatMotion.Tests
{
    // Bindings that batch their writes (TMP character meshes) flush on AfterTick. It must follow
    // every way of advancing motions, not only the Update phase of the player loop.
    public sealed class FlushTests
    {
        int flushes;
        void Count() => flushes++;

        [SetUp]
        public void SetUp()
        {
            flushes = 0;
            MotionUpdateDriver.AfterTick += Count;
        }

        [TearDown]
        public void TearDown() => MotionUpdateDriver.AfterTick -= Count;

        [Test]
        public void ManualDispatcherUpdateFlushes()
        {
            var dispatcher = new ManualMotionDispatcher();
            dispatcher.Update(.1);
            Assert.That(flushes, Is.EqualTo(1));
            dispatcher.Reset();
        }

        [Test]
        public void WorldTickFlushesOnce()
        {
            using var world = new MotionWorld();
            // A float motion makes the world tick its typed worlds too; they share one flush.
            float value = 0;
            MMotion.Create(0f, 1f, 1f).WithScheduler(world).Bind(v => value = v);
            world.Tick(.5);
            Assert.That(flushes, Is.EqualTo(1));
            Assert.That(value, Is.EqualTo(.5f).Within(1e-6f));
        }
    }
}
