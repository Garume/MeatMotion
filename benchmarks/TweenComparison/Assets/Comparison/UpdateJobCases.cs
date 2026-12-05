using MeatMotion;
using MeatMotion.Adapters;
using MeatMotion.Collections;
using NUnit.Framework;
using Unity.Collections;
using Unity.Jobs;
using Unity.PerformanceTesting;
using UnityEngine;
using FloatJob = MeatMotion.MotionUpdateJob<float, MeatMotion.NoOptions, MeatMotion.Adapters.FloatMotionAdapter>;

[assembly: RegisterGenericJobType(typeof(FloatJob))]

namespace TweenPerformance
{
    public sealed class UpdateJobCases
    {
        [Test]
        public void ScheduledJobMatchesReferenceAcrossDelaysLoopTypesAndReverse()
        {
            const int count = 24;
            using var storage = new NativeArray<FloatJob.Motion>(count, Allocator.TempJob);
            var data = storage;
            using var output = new NativeArray<float>(count, Allocator.TempJob);
            using var indices = new NativeList<int>(count, Allocator.TempJob);
            var source = AnimationCurve.EaseInOut(0, -.3f, 1, 1.2f);
            using var curve = new UnsafeAnimationCurve(source, Allocator.TempJob);
            var values = new float[count];
            var clocks = new LitMotion.ManualMotionDispatcher[count];
            try
            {
                for (int i = 0; i < count; i++)
                {
                    int slot = i;
                    var motion = new FloatJob.Motion(2, 17, i < 16 ? .5f : 0)
                    {
                        Delay = .125f, Loops = 3, Preserved = true, Curve = curve,
                        Ease = Ease.CustomAnimationCurve, DelayType = (DelayType)((i / 4) % 2),
                        LoopType = (LoopType)(i % 4), TimeKind = (MotionTimeKind)(i % 3)
                    };
                    data[i] = motion;
                    clocks[i] = new LitMotion.ManualMotionDispatcher();
                    LitMotion.MotionHandleExtensions.Preserve(LitMotion.LMotion.Create(2f, 17f, motion.Duration).WithScheduler(clocks[i].Scheduler)
                        .WithEase(source).WithLoops(3, (LitMotion.LoopType)motion.LoopType)
                        .WithDelay(.125f, (LitMotion.DelayType)motion.DelayType, false)
                        .Bind(x => values[slot] = x));
                }
                foreach (double dt in new[] { .0625, .1875, .375, 2, -2, -.125 })
                {
                    var job = new FloatJob
                    {
                        DeltaTime = dt, UnscaledDeltaTime = dt * .5, RealDeltaTime = dt * 2,
                        Motions = data, Output = output, CompletedIndexList = indices.AsParallelWriter()
                    };
                    job.Schedule(count, 4).Complete();
                    for (int i = 0; i < count; i++)
                    {
                        clocks[i].Update(dt * (i % 3 == 0 ? 1 : i % 3 == 1 ? .5 : 2));
                        Assert.That(output[i], Is.EqualTo(values[i]).Within(.0001), $"motion {i}, time {data[i].Time}");
                    }
                    Assert.Zero(indices.Length, $"delta {dt}, retired {string.Join(",", indices.AsArray().ToArray())}");
                }
            }
            finally { foreach (var clock in clocks) clock?.Reset(); }
        }

        [Test]
        public void RetiresTerminalSlotsOnceAndSkipsSequenceChildren()
        {
            using var storage = new NativeArray<FloatJob.Motion>(4, Allocator.TempJob);
            var data = storage;
            using var output = new NativeArray<float>(4, Allocator.TempJob);
            using var retired = new NativeList<int>(4, Allocator.TempJob);
            data[0] = new FloatJob.Motion(0, 7, 1) { PlaybackSpeed = 2 };
            data[1] = new FloatJob.Motion(0, 7, 1) { InSequence = true };
            data[2] = new FloatJob.Motion(0, 7, 1) { Preserved = true, State = FloatJob.Status.Canceled };
            data[3] = new FloatJob.Motion(0, 7, 1) { Preserved = true };
            var job = new FloatJob { DeltaTime = .5, Motions = data, Output = output, CompletedIndexList = retired.AsParallelWriter() };
            string History() => string.Join(", ", System.Array.ConvertAll(data.ToArray(), m => $"{m.State}/P{m.Preserved}/S{m.InSequence}"));
            string history = History();
            job.Schedule(4, 1).Complete();
            history += " -> " + History();
            Assert.AreEqual(7, output[0]); Assert.AreEqual(FloatJob.Status.Completed, data[0].State);
            Assert.AreEqual(FloatJob.Status.Scheduled, data[1].State); Assert.Zero(data[1].Time);
            Assert.AreEqual(FloatJob.Status.Disposed, data[2].State);
            Assert.AreEqual(1, retired.Length); Assert.AreEqual(2, retired[0]);
            job.Schedule(4, 1).Complete();
            history += " -> " + History();
            Assert.AreEqual(2, retired.Length, history); Assert.AreEqual(0, retired[1]);
            job.Schedule(4, 1).Complete();
            Assert.AreEqual(2, retired.Length, history + " -> " + History() + " retired " + string.Join(",", retired.AsArray().ToArray())); Assert.AreEqual(FloatJob.Status.Completed, data[3].State);
        }

        [Test, Performance]
        public void Sample64000MixedClocks()
        {
            const int count = 64000;
            using var storage = new NativeArray<FloatJob.Motion>(count, Allocator.TempJob);
            var data = storage;
            using var output = new NativeArray<float>(count, Allocator.TempJob);
            using var retired = new NativeList<int>(count, Allocator.TempJob);
            for (int i = 0; i < count; i++) data[i] = new FloatJob.Motion(i, i + 64, 1 + (i % 4))
            {
                TimeKind = (MotionTimeKind)(i % 3), LoopType = (LoopType)(i % 4),
                DelayType = (DelayType)(i % 2), Delay = .125f, Loops = -1, Ease = Ease.InQuad
            };
            var job = new FloatJob { DeltaTime = .1, UnscaledDeltaTime = .125, RealDeltaTime = .15, Motions = data,
                Output = output, CompletedIndexList = retired.AsParallelWriter() };
            Measure.Method(() => job.Schedule(count, 128).Complete())
                .SampleGroup(new SampleGroup("Parallel sample and join", SampleUnit.Millisecond))
                .WarmupCount(5).MeasurementCount(25).IterationsPerMeasurement(1).Run();
            Assert.Greater(data[count - 1].Time, 2);
            for (int i=0; i<count; i++) Assert.False(float.IsNaN(output[i]));
            Assert.Zero(retired.Length);
        }
    }
}
