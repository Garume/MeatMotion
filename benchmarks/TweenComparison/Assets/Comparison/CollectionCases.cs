using System;
using MeatMotion;
using MeatMotion.Collections;
using NUnit.Framework;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.PerformanceTesting;
using UnityEngine;
using LitCurve = LitMotion.Collections.NativeAnimationCurve;
using MyCurve = MyMotion.Collections.NativeAnimationCurve;

namespace TweenPerformance
{
    public class CollectionCases
    {
        sealed class Node : ILinkedPoolNode<Node>
        {
            Node link;
            public ref Node NextNode => ref link;
        }

        [Test]
        public void ManagedStorageReusesCapacityAndReleasesReferences()
        {
            var list = new FastListCore<object>();
            var lit = new LitMotion.Collections.FastListCore<object>();
            Assert.IsNull(list.AsArray());
            for (int i = 0; i < 20; i++) { list.Add(i); lit.Add(i); }
            var backing = list.AsArray();
            list.RemoveAtSwapback(4); lit.RemoveAtSwapback(4);
            CollectionAssert.AreEqual(lit.AsSpan().ToArray(), list.AsSpan().ToArray());
            list.AsSpan()[0] = "assigned";
            Assert.AreEqual("assigned", list[0]);
            list.Clear();
            Assert.AreSame(backing, list.AsArray());
            Assert.True(Array.TrueForAll(backing, v => v == null));
            list.Clear(true);
            Assert.IsNull(list.AsArray());
            var pool = new LinkedPool<Node>();
            var first = new Node(); var second = new Node();
            Assert.True(pool.TryPush(first) && pool.TryPush(second));
            Assert.AreEqual(2, pool.Size);
            Assert.True(pool.TryPop(out var popped));
            Assert.AreSame(second, popped);
            Assert.IsNull(popped.NextNode);
            Assert.True(pool.TryPop(out popped));
            Assert.AreSame(first, popped);
            Assert.False(pool.TryPop(out popped));
        }

        [TestCase(false), TestCase(true)]
        public void CurveCopiesOwnTheirKeysAndMatchReference(bool weighted)
        {
            var source = MakeCurve(weighted);
            using var copy = new NativeAnimationCurve(Allocator.Temp);
            using var unsafeCopy = new UnsafeAnimationCurve(Allocator.Temp);
            foreach (var mode in new[] { WrapMode.Default, WrapMode.Once, WrapMode.Loop, WrapMode.PingPong, WrapMode.ClampForever })
            {
                source.preWrapMode = source.postWrapMode = mode;
                using var a = new NativeAnimationCurve(source, Allocator.Temp);
                using var b = new UnsafeAnimationCurve(source, Allocator.Temp);
                using var lit = new LitCurve(source, Allocator.Temp);
                copy.CopyFrom(a); unsafeCopy.CopyFrom(b);
                for (int i = -100; i <= 200; i++)
                {
                    float t = i / 73f;
                    var expected = lit.Evaluate(t);
                    Assert.That(copy.Evaluate(t), Is.EqualTo(expected).Within(.00008f), $"{mode} at {t}");
                    Assert.That(unsafeCopy.Evaluate(t), Is.EqualTo(expected).Within(.00008f));
                }
            }
            source.MoveKey(0, new Keyframe(0, 12));
            Assert.AreNotEqual(source.Evaluate(0), copy.Evaluate(0));
        }

        [Test]
        public void EmptySingleStepAndOutgoingOnlyKeys()
        {
            var curve = new AnimationCurve();
            var a = new NativeAnimationCurve(curve, Allocator.Temp);
            var b = new UnsafeAnimationCurve(curve, Allocator.Temp);
            try
            {
                Assert.AreEqual(0, a.Evaluate(4));
                curve.AddKey(1, 3);
                b.CopyFrom(curve);
                Assert.AreEqual(3, b.Evaluate(-100));
                curve = new AnimationCurve(new Keyframe(.25f, 2, 0, float.PositiveInfinity),
                    new Keyframe(.75f, 7, 0, -.5f), new Keyframe(1.25f, 1, 3, 0, .75f, .2f) { weightedMode = WeightedMode.Out });
                curve.preWrapMode = WrapMode.Loop; curve.postWrapMode = WrapMode.PingPong;
                a.CopyFrom(curve);
                using var lit = new LitCurve(curve, Allocator.Temp);
                foreach (var t in new[] { -2f, 0f, .3f, .75f, .751f, .91f, 1.25f, 2f })
                    Assert.That(a.Evaluate(t), Is.EqualTo(lit.Evaluate(t)).Within(.00008f));
            }
            finally { a.Dispose(); b.Dispose(); }
            Assert.False(a.IsCreated || b.IsCreated);
        }

        static AnimationCurve MakeCurve(bool weighted)
        {
            var keys = new Keyframe[17];
            for (int i = 0; i < keys.Length; i++)
            {
                float v = Mathf.Sin(i * .4f);
                keys[i] = new Keyframe(i / 16f, v, i - 5, 2 - i, .18f, .6f)
                    { weightedMode = weighted ? WeightedMode.Both : WeightedMode.None };
            }
            return new AnimationCurve(keys);
        }

        [Test]
        public void PackedBindingsKeepTheirOwnCurveAfterAnEdit()
        {
            using var world = new MotionWorld();
            var source = MakeCurve(true);
            var targets = TestClass.CreateArray(513);
            var expected = new float[targets.Length];
            for (int i = 0; i < targets.Length; i++)
            {
                if (i == 260)
                {
                    var key = source[4];
                    key.value = -8;
                    source.MoveKey(4, key);
                }
                float duration = i < 256 || (i & 1) == 0 ? 1 : 2;
                using var lit = new LitCurve(source, Allocator.Temp);
                expected[i] = lit.Evaluate(.25f / duration);
                MMotion.Create(0f, 1f, duration).WithEase(source).WithScheduler(world)
                    .Bind(targets[i], static (v, t) => t.Value = v);
            }
            source.keys = AnimationCurve.Linear(0, 0, 1, 1).keys;
            world.Tick(.125);
            world.Tick(.125);
            for (int i = 0; i < targets.Length; i++)
                Assert.That(targets[i].Value, Is.EqualTo(expected[i]).Within(.00008f), $"Target {i}");
        }

        [Test, Performance]
        public void BoundWeighted64000([Values] OtherLibrary library) => DOTweenCases.BoundWeighted64000(MakeCurve(true));

        [Test, Performance]
        public void BoundWeighted64000([Values] ManualLibrary library)
        {
            var source = MakeCurve(true);
            var targets = TestClass.CreateArray(64000);
            var ours = new ManualMotionDispatcher();
            var lit = new LitMotion.ManualMotionDispatcher();
            using var my = new MyMotion.ManualMotionDispatcher();
            try
            {
                foreach (var target in targets)
                {
                    if (library == ManualLibrary.MeatMotion)
                        MMotion.Create(0f, 1f, 8).WithEase(source).WithScheduler(ours.Scheduler).Bind(target, static (v, t) => t.Value = v);
                    else if (library == ManualLibrary.LitMotion)
                        LitMotion.LMotion.Create(0f, 1f, 8).WithEase(source).WithScheduler(lit.Scheduler).Bind(target, static (v, t) => t.Value = v);
                    else MyMotion.MMotion.Create(0f, 1f, 8).WithEase(source).WithScheduler(my.Scheduler).Bind(target, static (v, t) => t.Value = v);
                }
                double time = ManualTiming.Measure(library, ours, lit, my, 1d / 128, "Bound weighted curve");
                using var reference = new LitCurve(source, Allocator.Temp);
                float expected = reference.Evaluate((float)(time / 8));
                float error = 0;
                foreach (var target in targets) error = Mathf.Max(error, Mathf.Abs(expected - target.Value));
                Assert.Less(error, .00008f);
            }
            finally { ours.Reset(); lit.Reset(); }
        }

        [BurstCompile(CompileSynchronously = true)]
        struct SampleOurs : IJob
        {
            [ReadOnly] public NativeAnimationCurve Curve;
            [ReadOnly] public NativeArray<float> Times;
            [WriteOnly] public NativeArray<float> Output;
            public void Execute() { for (int i = 0; i < Times.Length; i++) Output[i] = Curve.Evaluate(Times[i]); }
        }
        [BurstCompile(CompileSynchronously = true)]
        struct SampleLit : IJob
        {
            [ReadOnly] public LitCurve Curve;
            [ReadOnly] public NativeArray<float> Times;
            [WriteOnly] public NativeArray<float> Output;
            public void Execute() { for (int i = 0; i < Times.Length; i++) Output[i] = Curve.Evaluate(Times[i]); }
        }
        [BurstCompile(CompileSynchronously = true)]
        struct SampleMy : IJob
        {
            [ReadOnly] public MyCurve Curve;
            [ReadOnly] public NativeArray<float> Times;
            [WriteOnly] public NativeArray<float> Output;
            public void Execute() { for (int i = 0; i < Times.Length; i++) Output[i] = Curve.Evaluate(Times[i]); }
        }

        [Test, Performance]
        public void SampleCurves64000([Values] bool weighted, [Values] ManualLibrary library)
        {
            var curve = MakeCurve(weighted);
            using var ours = new NativeAnimationCurve(curve, Allocator.TempJob);
            using var lit = new LitCurve(curve, Allocator.TempJob);
            using var my = new MyCurve(curve, Allocator.TempJob);
            using var times = new NativeArray<float>(64000, Allocator.TempJob);
            using var output = new NativeArray<float>(times.Length, Allocator.TempJob);
            using var expected = new NativeArray<float>(times.Length, Allocator.TempJob);
            var inputs = times;
            for (int i = 0; i < times.Length; i++) inputs[i] = ((i * 7919) % 64000) / 64000f;
            var litJob = new SampleLit { Curve = lit, Times = times, Output = expected };
            litJob.Run();
            litJob.Output = output;
            var oursJob = new SampleOurs { Curve = ours, Times = times, Output = output };
            var myJob = new SampleMy { Curve = my, Times = times, Output = output };
            Action run = library switch { ManualLibrary.MeatMotion => () => oursJob.Run(),
                ManualLibrary.LitMotion => () => litJob.Run(), _ => () => myJob.Run() };
            Measure.Method(run).SampleGroup(new SampleGroup("64000 curve evaluations", SampleUnit.Millisecond))
                .WarmupCount(4).MeasurementCount(25).IterationsPerMeasurement(1).Run();
            float error = 0;
            for (int i = 0; i < output.Length; i++) error = Mathf.Max(error, Mathf.Abs(output[i] - expected[i]));
            Assert.Less(error, .00008f);
        }
    }
}
