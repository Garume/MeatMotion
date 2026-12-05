using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using MeatMotion;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace TweenPerformance
{
    public class ValueAdapterTests
    {
        public struct Counter : IMotionOptions, LitMotion.IMotionOptions { public int Calls; }
        public struct ClockAdapter : IMotionAdapter<double, Counter>, LitMotion.IMotionAdapter<double, Counter>
        {
            public double Evaluate(ref double a, ref double b, ref Counter options, in MotionEvaluationContext context)
                => ++options.Calls + (b - a) * context.Progress + context.Time;
            public double Evaluate(ref double a, ref double b, ref Counter options, in LitMotion.MotionEvaluationContext context)
                => ++options.Calls + (b - a) * context.Progress + context.Time;
        }

        [Test]
        public void CustomAdapterSeesSignedTimeAndKeepsMutableOptionsThroughDelays()
        {
            using var world = new MotionWorld();
            double actual = -1, expected = -1;
            var h = MMotion.Create<double, Counter, ClockAdapter>(1, 3, 2).WithScheduler(world)
                .WithDelay(0.5f).WithOptions(new Counter { Calls = 7 }).Bind(x => actual = x);
            var lit = LitMotion.LMotion.Create<double, Counter, ClockAdapter>(1, 3, 2)
                .WithDelay(0.5f).WithOptions(new Counter { Calls = 7 }).Bind(x => expected = x);
            try
            {
                Assert.AreEqual(expected, actual);
                foreach (double time in new[] { -0.5, 0.125, 0.75, 2.25, 0.375, 1 })
                {
                    h.Time = lit.Time = time;
                    Assert.AreEqual(expected, actual);
                }
                h.Complete();
                LitMotion.MotionHandleExtensions.Complete(lit);
                Assert.AreEqual(expected, actual);
            }
            finally { LitMotion.MotionDispatcher.Clear(); }
        }

        [Test]
        public void AllIntegerModesAndDoublePrecisionMatchReference()
        {
            using var world = new MotionWorld();
            try
            {
                foreach (RoundingMode mode in Enum.GetValues(typeof(RoundingMode)))
                {
                    int a = 0, b = 0;
                    long c = 0, d = 0;
                    var h = MMotion.Create(-7, 8, 1).WithRoundingMode(mode).WithScheduler(world).Bind(v => a = v);
                    var lit = LitMotion.MotionBuilderExtensions.WithRoundingMode(LitMotion.LMotion.Create(-7, 8, 1),
                        (LitMotion.RoundingMode)mode).Bind(v => b = v);
                    const long start = 9000000003L;
                    var big = MMotion.Create(start, start + 15, 1).WithScheduler(world).WithRoundingMode(mode).Bind(v => c = v);
                    var reference = LitMotion.MotionBuilderExtensions.WithRoundingMode(LitMotion.LMotion.Create(start, start + 15, 1),
                        (LitMotion.RoundingMode)mode).Bind(v => d = v);
                    foreach (double t in new[] { 0.125, 0.25, 0.5, 0.875 })
                    {
                        h.Time = lit.Time = big.Time = reference.Time = t;
                        Assert.AreEqual(b, a);
                        Assert.AreEqual(d, c);
                    }
                }
                double value = 0;
                var precise = MMotion.Create(1e12, 1e12 + 2, 1).WithScheduler(world).Bind(x => value = x);
                precise.Time = 0.25;
                Assert.AreEqual(1e12 + 0.5, value);
            }
            finally { LitMotion.MotionDispatcher.Clear(); }
        }

        [Test]
        public void BuilderCopiesShareConfigurationAndCannotReuseARentedSlot()
        {
            using var world = new MotionWorld();
            var builder = MMotion.Create(0, 5, 1);
            var alias = builder;
            alias.WithScheduler(world);
            builder.WithRoundingMode(RoundingMode.ToPositiveInfinity);
            int value = 0;
            var handle = alias.Bind(v => value = v);
            handle.Time = 0.25;
            Assert.AreEqual(2, value);
            var next = MMotion.Create(1, 4, 1).WithScheduler(world);
            Assert.Throws<InvalidOperationException>(() => builder.RunWithoutBinding());
            builder.Dispose();
            Assert.IsTrue(next.RunWithoutBinding().IsActive());
            var abandoned = MMotion.Create(0f, 1f, 1).AsMotionBuilder();
            var copy = abandoned;
            abandoned.Dispose();
            Assert.Throws<InvalidOperationException>(() => copy.WithLoops(2));
        }

        [Test]
        public void ConfiguredSequenceMatchesLitMotionChildAndParentEvents()
        {
            using var world = new MotionWorld();
            var dispatcher = new LitMotion.ManualMotionDispatcher();
            var events = new List<string>();
            var referenceEvents = new List<string>();
            Vector3 actual = default, expected = default;
            try
            {
                var h = LSequence.Create().Append(MMotion.Create(Vector3.zero, Vector3.up * 8, 1)
                    .WithScheduler(world).WithOnComplete(() => events.Add("end child")).WithOnCancel(() => events.Add("release child"))
                    .Bind(v => actual = v)).AppendInterval(0.5f).Run(b =>
                    {
                        b.WithScheduler(world);
                        b.WithEase(Easing.OutQuad).WithLoops(2, LoopType.Yoyo);
                        b.WithOnLoopComplete(loop => events.Add("loop " + loop)).WithOnComplete(() => events.Add("end parent"));
                    });
                var lit = LitMotion.LSequence.Create().Append(LitMotion.LMotion.Create(Vector3.zero, Vector3.up * 8, 1)
                    .WithScheduler(dispatcher.Scheduler).WithOnComplete(() => referenceEvents.Add("end child"))
                    .WithOnCancel(() => referenceEvents.Add("release child")).Bind(v => expected = v))
                    .AppendInterval(0.5f).Run(b =>
                    {
                        b.WithScheduler(dispatcher.Scheduler);
                        b.WithEase(LitMotion.Ease.OutQuad).WithLoops(2, LitMotion.LoopType.Yoyo);
                        b.WithOnLoopComplete(loop => referenceEvents.Add("loop " + loop)).WithOnComplete(() => referenceEvents.Add("end parent"));
                    });
                Assert.AreEqual(lit.TotalDuration, h.TotalDuration);
                for (int i = 0; i < 24; i++)
                {
                    dispatcher.Update(0.125);
                    world.Tick(0.125);
                    Assert.That((expected - actual).sqrMagnitude, Is.LessThan(1e-9f));
                    CollectionAssert.AreEqual(referenceEvents, events);
                }
            }
            finally { dispatcher.Reset(); }
        }

        sealed class State { public Vector4 Value; }

        [Test]
        public void PackedValuesRespectInCallbackCancellationAndSeek()
        {
            using var world = new MotionWorld();
            var handles = new MotionHandle[530];
            var values = new Vector3[handles.Length];
            var calls = new int[handles.Length];
            var targets = Enumerable.Range(0, handles.Length).Select(i => new Box(i)).ToArray();
            Action<Vector3, Box> write = (v, b) =>
            {
                values[b.Index] = v;
                if (++calls[b.Index] == 4 && b.Index == 3)
                {
                    handles[16].Time = 2;
                    handles[17].Cancel();
                    world.EnsureCapacity(1200);
                }
            };
            for (int i = 0; i < handles.Length; i++)
                handles[i] = MMotion.Create(Vector3.zero, Vector3.one * (4 + i % 7), 4 + i % 7)
                    .WithScheduler(world).Bind(targets[i], write);
            for (int i = 0; i < 3; i++) world.Tick(0.25);
            for (int i = 0; i < handles.Length; i++)
            {
                float expected = i == 16 ? 2.25f : i == 17 ? 0.5f : 0.75f;
                Assert.That((values[i] - Vector3.one * expected).sqrMagnitude, Is.LessThan(1e-10f));
                Assert.AreEqual(i == 16 ? 5 : i == 17 ? 3 : 4, calls[i]);
            }
        }

        sealed class Box
        {
            internal readonly int Index;
            internal Box(int index) => Index = index;
        }

        [TestCase(false), TestCase(true)]
        public void FailedPackedSetterFollowsCancellationOptionAndContinuesFrame(bool cancel)
        {
            using var world = new MotionWorld();
            var handles = new MotionHandle[300];
            var calls = new int[handles.Length];
            for (int i = 0; i < handles.Length; i++)
            {
                handles[i] = MMotion.Create(Vector3.zero, Vector3.one, 1).WithScheduler(world)
                    .WithCancelOnError(cancel).Bind(new Box(i), (v, target) =>
                    {
                        if (++calls[target.Index] == 4 && target.Index == 7)
                            throw new InvalidOperationException("packed setter failed");
                    });
            }
            world.Tick(0.125);
            world.Tick(0.125);
            LogAssert.Expect(LogType.Exception, new Regex("packed setter failed"));
            world.Tick(0.125);
            Assert.AreEqual(!cancel, handles[7].IsActive());
            world.Tick(0.125);
            for (int i = 0; i < calls.Length; i++) Assert.AreEqual(i == 7 && cancel ? 4 : 5, calls[i]);
        }

        [Test]
        public void FailedSequenceChildCannotSeekItsReplacement()
        {
            using var world = new MotionWorld();
            var child = MMotion.Create(Vector2.zero, Vector2.one, 2).WithScheduler(world)
                .WithImmediateBind(false).WithCancelOnError().Bind(v => throw new InvalidOperationException("child setter failed"));
            var parent = MSequence.Create().Append(child).Run();
            LogAssert.Expect(LogType.Exception, new Regex("child setter failed"));
            parent.Time = 0.25;
            Assert.IsFalse(child.IsActive());
            var replacement = MMotion.Create(0f, 1f, 1).WithScheduler(world).RunWithoutBinding();
            parent.Complete();
            Assert.IsTrue(replacement.IsActive());
            Assert.AreEqual(0, replacement.Time);
        }

        [Test]
        public void AllTransformBindingsMatchLitMotionUnderRotatedParent()
        {
            using var world = new MotionWorld();
            var parent = new GameObject();
            var actual = new GameObject().transform;
            var expected = new GameObject().transform;
            actual.SetParent(parent.transform, false);
            expected.SetParent(parent.transform, false);
            parent.transform.SetPositionAndRotation(new Vector3(3, -1, 2), Quaternion.Euler(30, 20, 10));
            parent.transform.localScale = new Vector3(2, 1, 0.5f);
            try
            {
                var methods = typeof(LitMotion.Extensions.LitMotionTransformExtensions).GetMethods(BindingFlags.Static | BindingFlags.Public);
                Assert.AreEqual(38, methods.Length);
                foreach (var method in methods)
                {
                    actual.localPosition = expected.localPosition = new Vector3(-2, 3, 4);
                    actual.localRotation = expected.localRotation = Quaternion.Euler(12, 34, 23);
                    actual.localScale = expected.localScale = new Vector3(1, 2, 3);
                    var valueType = method.GetParameters()[0].ParameterType.GetGenericArguments()[0];
                    object ours, theirs;
                    if (valueType == typeof(float))
                    {
                        ours = MMotion.Create(5f, 17f, 1).WithScheduler(world);
                        theirs = LitMotion.LMotion.Create(5f, 17f, 1);
                    }
                    else if (valueType == typeof(Vector2))
                    {
                        ours = MMotion.Create(Vector2.zero, new Vector2(2, -3), 1).WithScheduler(world);
                        theirs = LitMotion.LMotion.Create(Vector2.zero, new Vector2(2, -3), 1);
                    }
                    else if (valueType == typeof(Vector3))
                    {
                        ours = MMotion.Create(Vector3.zero, new Vector3(2, -3, 5), 1).WithScheduler(world);
                        theirs = LitMotion.LMotion.Create(Vector3.zero, new Vector3(2, -3, 5), 1);
                    }
                    else
                    {
                        var end = Quaternion.Euler(50, 30, 20);
                        ours = MMotion.Create(Quaternion.identity, end, 1).WithScheduler(world);
                        theirs = LitMotion.LMotion.Create(Quaternion.identity, end, 1);
                    }
                    var equivalent = typeof(MeatMotion.Extensions.TransformMotionExtensions).GetMethods()
                        .Single(m => m.Name == method.Name && m.IsGenericMethodDefinition == ours.GetType().IsGenericType);
                    if (equivalent.IsGenericMethodDefinition)
                        equivalent = equivalent.MakeGenericMethod(ours.GetType().GetGenericArguments().Skip(1).ToArray());
                    var h = (MotionHandle)equivalent.Invoke(null, new[] { ours, actual });
                    var lit = (LitMotion.MotionHandle)method.MakeGenericMethod(theirs.GetType().GetGenericArguments().Skip(1).ToArray())
                        .Invoke(null, new[] { theirs, expected });
                    h.Time = lit.Time = 0.375;
                    Assert.That((actual.localPosition - expected.localPosition).sqrMagnitude, Is.LessThan(1e-8f), method.Name);
                    Assert.That((actual.localScale - expected.localScale).sqrMagnitude, Is.LessThan(1e-8f), method.Name);
                    Assert.That(Mathf.Abs(Quaternion.Dot(actual.localRotation, expected.localRotation)), Is.EqualTo(1f).Within(1e-5), method.Name);
                    h.Cancel();
                    LitMotion.MotionHandleExtensions.Cancel(lit);
                }
            }
            finally
            {
                LitMotion.MotionDispatcher.Clear();
                UnityEngine.Object.DestroyImmediate(parent);
            }
        }

        [Test]
        public void UnityValuesSupportSequencesAndAllBindingArities()
        {
            using var world = new MotionWorld();
            var a = new State(); var b = new State(); var c = new State();
            Vector2 v2 = default;
            var pair = MMotion.Create(Vector2.zero, new Vector2(2, 4), 1).WithScheduler(world).Bind(v => v2 = v);
            var v3 = MMotion.Create(Vector3.zero, new Vector3(4, -2, 6), 1).WithScheduler(world).Bind(a, (v, t) => t.Value = v);
            var v4 = MMotion.Create(Vector4.zero, Vector4.one * 8, 1).WithScheduler(world)
                .Bind(a, b, (v, first, second) => second.Value = v + first.Value);
            Color color = default;
            var rgba = MMotion.Create(Color.clear, Color.white, 1).WithScheduler(world)
                .Bind(a, b, c, (v, x, y, z) => { color = v; z.Value = x.Value + y.Value; });
            Rect rect = default;
            var bounds = MMotion.Create(new Rect(0, 2, 3, 4), new Rect(2, 4, 7, 8), 1).WithScheduler(world).Bind(v => rect = v);
            Quaternion angle = default;
            var end = Quaternion.Euler(0, 70, 0);
            var rotation = MMotion.Create(Quaternion.identity, end, 1).WithScheduler(world).Bind(v => angle = v);
            var sequence = MSequence.Create().Append(pair).Join(v3).Join(v4).Join(rgba).Join(bounds).Join(rotation).Run();
            sequence.Time = 0.5;
            Assert.AreEqual(new Vector2(1, 2), v2);
            Assert.AreEqual(new Vector4(2, -1, 3, 0), a.Value);
            Assert.AreEqual(Vector4.one * 4 + a.Value, b.Value);
            Assert.AreEqual(a.Value + b.Value, c.Value);
            Assert.AreEqual(Color.white * 0.5f, color);
            var valueState = MMotion.Create(2f, 7f, 1).WithScheduler(world)
                .Bind((target: c, multiplier: 3), (v, s) => s.target.Value.x = v * s.multiplier);
            valueState.Time = 0.5;
            Assert.AreEqual(13.5f, c.Value.x);
            Assert.AreEqual(new Rect(1, 3, 5, 6), rect);
            Assert.That(Quaternion.Dot(angle, Quaternion.LerpUnclamped(Quaternion.identity, end, 0.5f)), Is.EqualTo(1).Within(1e-5));
        }
    }
}
