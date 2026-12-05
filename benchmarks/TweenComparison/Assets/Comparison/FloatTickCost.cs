using System;
using MeatMotion;
using NUnit.Framework;
using Unity.PerformanceTesting;

namespace TweenPerformance
{
    public class FloatTickCost
    {
        const int Count = 64000;
        const double Step = 1d / 60;

        [Test, Performance]
        public void BoundPropertyCache()
        {
            using var world = new MotionWorld(Count);
            var targets = TestClass.CreateArray(Count);
            foreach (var target in targets)
                MMotion.Create(0f, 10, 100).WithScheduler(world).Bind(target, (v, t) => t.Value = v);
            long before = GC.GetTotalMemory(true);
            world.Tick(Step);
            world.Tick(Step);
            long retained = GC.GetTotalMemory(true) - before;
            Measure.Custom(new SampleGroup("BindingCache.RetainedHeap", SampleUnit.Byte), retained);
            foreach (var target in targets) Assert.Greater(target.Value, 0);
        }

        [Test, Performance]
        public void ReserveWorld()
        {
            var bytes = new SampleGroup("Reserve.RetainedHeap", SampleUnit.Byte);
            var elapsed = new SampleGroup("Reserve.Time", SampleUnit.Millisecond);
            for (int sample = -1; sample < 5; sample++)
            {
                using var world = new MotionWorld();
                long before = GC.GetTotalMemory(true);
                long start = System.Diagnostics.Stopwatch.GetTimestamp();
                world.EnsureCapacity(Count);
                double ms = (System.Diagnostics.Stopwatch.GetTimestamp() - start) * 1000d /
                    System.Diagnostics.Stopwatch.Frequency;
                long retained = GC.GetTotalMemory(true) - before;
                if (sample < 0) continue;
                Assert.Greater(retained, Count * IntPtr.Size);
                Measure.Custom(bytes, retained);
                Measure.Custom(elapsed, ms);
            }
        }

        [Test, Performance]
        public void DirectSetter()
        {
            var targets = TestClass.CreateArray(Count);
            Action<float, TestClass> setter = (v, target) => target.Value = v;
            int frame = 0;
            Measure.Method(() =>
            {
                float value = ++frame;
                foreach (var target in targets) setter(value, target);
            }).SampleGroup(new SampleGroup("Direct.Write", SampleUnit.Millisecond))
                .WarmupCount(16).MeasurementCount(25).IterationsPerMeasurement(8).Run();
            foreach (var target in targets) Assert.AreEqual((float)frame, target.Value);
        }

        [Test, Performance]
        public void BoundProperty()
        {
            using var world = new MotionWorld(Count);
            var targets = TestClass.CreateArray(Count);
            foreach (var target in targets)
                MMotion.Create(0f, 10, 100).WithScheduler(world).Bind(target, (v, t) => t.Value = v);
            Sample(world);
            float expected = targets[0].Value;
            Assert.That(expected, Is.GreaterThan(0).And.LessThan(10));
            foreach (var target in targets) Assert.AreEqual(expected, target.Value);
        }

        [Test, Performance]
        public void WithoutBinding()
        {
            using var world = new MotionWorld(Count);
            for (int i = 0; i < Count; i++)
                MMotion.Create(0f, 10, 100).WithScheduler(world).RunWithoutBinding();
            Sample(world);
        }

        static void Sample(MotionWorld world)
        {
            Measure.Method(() => world.Tick(Step))
                .SampleGroup(new SampleGroup("World.Tick", SampleUnit.Millisecond))
                .WarmupCount(16).MeasurementCount(25).IterationsPerMeasurement(8).Run();
        }
    }
}
