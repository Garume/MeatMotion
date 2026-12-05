using System;
using System.Collections;
using System.Collections.Generic;
using MeatMotion;
using NUnit.Framework;
using Unity.PerformanceTesting;
using UnityEngine;
using UnityEngine.LowLevel;
using UnityEngine.TestTools;

namespace TweenPerformance
{
    public class SchedulerCases
    {
        [Test]
        public void ManualCreationAtNonzeroTimeRewindAndResetMatchLitMotion()
        {
            var ours = new ManualMotionDispatcher();
            var lit = new LitMotion.ManualMotionDispatcher();
            var values = new List<double>();
            var oracle = new List<double>();
            ours.EnsureStorageCapacity<float, NoOptions, MeatMotion.Adapters.FloatMotionAdapter>(2);
            lit.EnsureStorageCapacity<float, LitMotion.NoOptions, LitMotion.Adapters.FloatMotionAdapter>(2);
            ours.Time = lit.Time = 3;
            var a = MMotion.Create(0f, 10f, 10).WithScheduler(ours.Scheduler).WithOnCancel(() => values.Add(-100)).Bind(v => values.Add(v));
            var b = LitMotion.LMotion.Create(0f, 10f, 10).WithScheduler(lit.Scheduler).WithOnCancel(() => oracle.Add(-100)).Bind(v => oracle.Add(v));
            MMotion.Create(0d, 10d, 10).WithScheduler(ours.Scheduler).Bind(v => values.Add(v));
            LitMotion.LMotion.Create(0d, 10d, 10).WithScheduler(lit.Scheduler).Bind(v => oracle.Add(v));
            foreach (double stamp in new[] { 4d, 4.5d, 4.25d, 5d })
            {
                ours.Time = lit.Time = stamp;
                Assert.AreEqual(b.Time, a.Time);
                CollectionAssert.AreEqual(oracle, values);
            }
            ours.Reset();
            lit.Reset();
            CollectionAssert.AreEqual(oracle, values);
            Assert.False(a.IsActive());
            Assert.AreEqual(lit.Time, ours.Time);
        }

        [Test]
        public void FirstLaneUsesElapsedManualClockLikeReference()
        {
            var a = new ManualMotionDispatcher();
            var b = new LitMotion.ManualMotionDispatcher();
            a.Update(5); b.Update(5);
            float actual = 0, reference = 0;
            try
            {
                var ours = MMotion.Create(0f, 1f, 10).WithScheduler(a.Scheduler).Bind(v => actual = v);
                var lit = LitMotion.LMotion.Create(0f, 1f, 10).WithScheduler(b.Scheduler).Bind(v => reference = v);
                a.Update(.1); b.Update(.1);
                Assert.That(lit.Time, Is.EqualTo(5.1).Within(1e-8));
                Assert.AreEqual(lit.Time, ours.Time); Assert.AreEqual(reference, actual);
            }
            finally { a.Reset(); b.Reset(); }
        }

        sealed class Redirect : IMotionScheduler
        {
            internal readonly ManualMotionDispatcher Clock = new ManualMotionDispatcher();
            internal int Calls;
            public MotionHandle Schedule<T, O, A>(ref MotionBuilder<T, O, A> builder)
                where T : unmanaged where O : unmanaged, IMotionOptions where A : unmanaged, IMotionAdapter<T, O>
            {
                Calls++;
                builder.WithEase(Ease.InQuad);
                return Clock.Scheduler.Schedule(ref builder);
            }
        }

        [Test]
        public void CustomDefaultSchedulerCanEditAndForwardPendingBinding()
        {
            var old = MotionScheduler.DefaultScheduler;
            var redirect = new Redirect();
            try
            {
                MotionScheduler.DefaultScheduler = redirect;
                float actual = -1;
                var builder = MMotion.Create(0f, 16f, 4);
                builder.Bind(x => actual = x);
                redirect.Clock.Update(2);
                Assert.AreEqual(4f, actual);
                Assert.AreEqual(1, redirect.Calls);
                Assert.IsTrue(builder.RunWithoutBinding().IsActive());
                Assert.AreEqual(2, redirect.Calls);
            }
            finally { MotionScheduler.DefaultScheduler = old; redirect.Clock.Reset(); }
        }

        [Test]
        public void SettingsCanBeCopiedSerializedAndRebound()
        {
            var curve = AnimationCurve.Linear(0f, 0f, 1f, 1f);
            var original = MMotion.Create(2f, 10f, 2).WithEase(curve).WithEase(Ease.InQuad)
                .WithDelay(.5f).WithLoops(3, LoopType.Yoyo).WithCancelOnError().WithScheduler(MotionScheduler.Manual);
            var snapshot = original.ToMotionSettings();
            Assert.AreSame(curve, snapshot.CustomEaseCurve);
            Assert.True(snapshot.ImmediateBind && snapshot.CancelOnError && snapshot.SkipValuesDuringDelay);
            Assert.AreEqual(LoopType.Yoyo, snapshot.LoopType);
            var clock = new ManualMotionDispatcher();
            var copy = snapshot with { ImmediateBind = false, Scheduler = clock.Scheduler };
            var rebuilt = MMotion.Create(copy);
            Assert.AreEqual(copy, rebuilt.ToMotionSettings());
            float value = -1;
            rebuilt.Bind(x => value = x);
            Assert.AreEqual(-1f, value);
            clock.Update(1.5);
            Assert.AreEqual(4f, value);
            clock.Reset();
            for (int id = 0; id <= 23; id++)
            {
                var json = "{\"duration\":2.5,\"startValue\":1,\"endValue\":6,\"loops\":4,\"schedulerType\":" + id + "}";
                var settings = JsonUtility.FromJson<SerializableMotionSettings<float, NoOptions>>(json);
                var reference = JsonUtility.FromJson<LitMotion.SerializableMotionSettings<float, LitMotion.NoOptions>>(json);
                Assert.AreEqual(reference.Duration, settings.Duration);
                Assert.AreEqual(reference.EndValue, settings.EndValue);
                Assert.AreEqual(reference.Loops, settings.Loops);
                Assert.AreEqual(id == 0, settings.Scheduler == null);
                if (id != 0)
                {
                    var expected = reference.Scheduler;
                    if (id == 23) Assert.AreSame(MotionScheduler.Manual, settings.Scheduler);
                    else foreach (var member in typeof(LitMotion.MotionScheduler).GetFields())
                        if (ReferenceEquals(member.GetValue(null), expected))
                            Assert.AreSame(typeof(MotionScheduler).GetField(member.Name).GetValue(null), settings.Scheduler);
                }
                StringAssert.Contains("\"schedulerType\":" + id + "}", JsonUtility.ToJson(settings).Replace(",\"additionalSettings\":false", ""));
            }
        }

        [UnityTest]
        public IEnumerator PlayerGroupsBindingsOfEachTypeInRegistrationOrder()
        {
            var ours = new List<int>();
            var reference = new List<int>();
            var a = MotionScheduler.PreUpdate;
            var b = LitMotion.MotionScheduler.PreUpdate;
            try
            {
                MMotion.Create(0f, 1f, 10).WithScheduler(a).Bind(v => ours.Add(0));
                MMotion.Create(0d, 1d, 10).WithScheduler(a).Bind(v => ours.Add(1));
                MMotion.Create(0f, 1f, 10).WithScheduler(a).Bind(v => ours.Add(2));
                LitMotion.LMotion.Create(0f, 1f, 10).WithScheduler(b).Bind(v => reference.Add(0));
                LitMotion.LMotion.Create(0d, 1d, 10).WithScheduler(b).Bind(v => reference.Add(1));
                LitMotion.LMotion.Create(0f, 1f, 10).WithScheduler(b).Bind(v => reference.Add(2));
                ours.Clear();
                reference.Clear();
                yield return null;
                Assert.AreEqual(3, ours.Count);
                CollectionAssert.AreEqual(reference, ours);
            }
            finally { MotionDispatcher.Clear(); LitMotion.MotionDispatcher.Clear(); }
        }

        [Test]
        public void ResettingSequenceClockReleasesChildrenInOtherWorlds()
        {
            var clock = new ManualMotionDispatcher();
            var childClock = new ManualMotionDispatcher();
            var child = MMotion.Create(0f, 4f, 1).WithScheduler(childClock.Scheduler).RunWithoutBinding();
            var old = MotionScheduler.DefaultScheduler;
            try
            {
                MotionScheduler.DefaultScheduler = clock.Scheduler;
                var parent = LSequence.Create().Append(child).Run();
                clock.Update(.5);
                Assert.AreEqual(.5, child.Time);
                clock.Reset();
                Assert.False(parent.IsActive());
                Assert.False(child.IsActive());
            }
            finally { MotionScheduler.DefaultScheduler = old; childClock.Reset(); }
        }

        [UnityTest]
        public IEnumerator PlayerLoopAdvancesEachPhaseAndSeparatesTimeScales()
        {
            var schedulers = new[] { MotionScheduler.Initialization, MotionScheduler.EarlyUpdate, MotionScheduler.PreUpdate,
                MotionScheduler.Update, MotionScheduler.PreLateUpdate, MotionScheduler.PostLateUpdate };
            var order = new List<int>();
            float oldScale = Time.timeScale;
            try
            {
                for (int i = 0; i < schedulers.Length; i++)
                {
                    int phase = i;
                    MMotion.Create(0f, 1f, 100).WithImmediateBind(false).WithScheduler(schedulers[i])
                        .Bind(x => order.Add(phase));
                }
                Time.timeScale = 0;
                var targets = TestClass.CreateArray(513);
                for (int i = 0; i < targets.Length; i++)
                {
                    var scheduler = i % 3 == 0 ? MotionScheduler.Update : i % 3 == 1 ? MotionScheduler.UpdateIgnoreTimeScale : MotionScheduler.UpdateRealtime;
                    MMotion.Create(0f, 100f, 100).WithScheduler(scheduler).Bind(targets[i], (v, t) => t.Value = v);
                }
                yield return null;
                float frozen = targets[0].Value;
                float unscaled = targets[1].Value;
                float real = targets[2].Value;
                order.Clear();
                yield return null;
                yield return null;
                Assert.AreEqual(12, order.Count);
                for (int i = 1; i < order.Count; i++) Assert.AreEqual((order[i - 1] + 1) % 6, order[i]);
                for (int i = 0; i < targets.Length; i++)
                {
                    if (i % 3 == 0) Assert.AreEqual(frozen, targets[i].Value);
                    else Assert.Greater(targets[i].Value, i % 3 == 1 ? unscaled : real);
                }
                int markers = 0;
                foreach (var phase in PlayerLoop.GetCurrentPlayerLoop().subSystemList)
                    foreach (var item in phase.subSystemList ?? Array.Empty<PlayerLoopSystem>())
                        if (item.type?.DeclaringType == typeof(MotionLoopRunners)) markers++;
                Assert.AreEqual(8, markers);
            }
            finally { Time.timeScale = oldScale; MotionDispatcher.Clear(); }
        }

        [TestCase(false), TestCase(true), Performance]
        public void ManualFloat64000(bool reference)
        {
            var targets = TestClass.CreateArray(64000);
            var ours = new ManualMotionDispatcher();
            var lit = new LitMotion.ManualMotionDispatcher();
            try
            {
                foreach (var target in targets)
                {
                    if (reference) LitMotion.LMotion.Create(0f, 100f, 100).WithScheduler(lit.Scheduler).Bind(target, (v, t) => t.Value = v);
                    else MMotion.Create(0f, 100f, 100).WithScheduler(ours.Scheduler).Bind(target, (v, t) => t.Value = v);
                }
                Action<double> tick = reference ? lit.Update : ours.Update;
                Measure.Method(() => tick(1d / 60)).SampleGroup(new SampleGroup("Manual.Update", SampleUnit.Millisecond))
                    .WarmupCount(16).MeasurementCount(25).IterationsPerMeasurement(8).Run();
                double elapsed = reference ? lit.Time : ours.Time;
                foreach (var target in targets) Assert.That(target.Value, Is.EqualTo(elapsed).Within(.00001));
            }
            finally { ours.Reset(); lit.Reset(); }
        }
    }
}
