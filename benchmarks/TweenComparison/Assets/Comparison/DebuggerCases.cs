using System;
using MeatMotion;
using MeatMotion.Adapters;
using NUnit.Framework;
using Unity.PerformanceTesting;
using UnityEngine;

namespace TweenPerformance
{
    public sealed class DebuggerCases
    {
        [Test]
        public void TracksTypesOrderAndCurrentCallbacksAcrossReuse()
        {
            using var world = new MotionWorld();
            var clock = new ManualMotionDispatcher();
            bool enabled = MotionDebugger.Enabled, stacks = MotionDebugger.EnableStackTrace;
            try
            {
                MotionDebugger.Clear();
                MotionDebugger.Enabled = false;
                int calls = 0;
                var manual = MMotion.Create(0f, 1, 1).WithScheduler(world).WithOnCancel(() => calls++).RunWithoutBinding();
                MotionDebugger.EnableStackTrace = true;
                MotionDebugger.AddTracking(manual, world, 0);
                MotionDebugger.AddTracking(manual, world);
                var first = MotionDebugger.Items[0];
                Assert.NotNull(first.StackTrace);
                Assert.AreEqual(typeof(FloatMotionAdapter), first.AdapterType);
                first.OriginalOnCancelCallback = () => calls += 10;
                MotionDebugger.EnableStackTrace = false;
                MotionDebugger.Enabled = true;
                var vector = MMotion.Create(Vector3.zero, Vector3.one, 1).WithScheduler(clock.Scheduler).RunWithoutBinding();
                var state = MotionDebugger.Items[1];
                Assert.AreEqual(typeof(Vector3), state.ValueType);
                Assert.AreEqual(typeof(NoOptions), state.OptionsType);
                Assert.AreSame(clock.Scheduler, state.Scheduler);
                Assert.IsNull(state.StackTrace);
                manual.Cancel();
                Assert.AreEqual(10, calls);
                Assert.AreSame(state, MotionDebugger.Items[0]);
                clock.Reset();
                Assert.Zero(MotionDebugger.Items.Count);
                var h = MMotion.Create(0f, 1f, 1).WithScheduler(clock.Scheduler)
                    .WithOnComplete(() => { clock.Reset(); MMotion.Create(0f, 2f, 1).WithScheduler(clock.Scheduler).RunWithoutBinding(); })
                    .RunWithoutBinding();
                Assert.AreSame(clock.Scheduler, MotionDebugger.Items[0].Scheduler);
                h.Complete();
                Assert.AreEqual(1, MotionDebugger.Items.Count);
                Assert.AreNotEqual(h, MotionDebugger.Items[0].Handle);
                Assert.True(MotionDebugger.Items[0].Handle.IsActive());
                var implicitClock = MMotion.Create(1f, 2f, 1).RunWithoutBinding();
                Assert.IsNull(MotionDebugger.Items[1].Scheduler);
                implicitClock.Cancel();
                MotionDebugger.Clear();
                Assert.Zero(MotionDebugger.Items.Count);
                Assert.False(vector.IsActive());
            }
            finally { clock.Reset(); MotionDebugger.Clear(); MotionDebugger.Enabled = enabled; MotionDebugger.EnableStackTrace = stacks; }
        }

        [Test]
        public void PreservedSequenceTracksUntilReleasedAndClearRestoresCallbacks()
        {
            using var world = new MotionWorld();
            bool old = MotionDebugger.Enabled;
            try
            {
                MotionDebugger.Enabled = true;
                int completed = 0;
                var child = MMotion.Create(0f, 1, 1).WithScheduler(world).WithOnComplete(() => completed++).RunWithoutBinding();
                var parent = MSequence.Create(world).Append(child).Run().Preserve();
                parent.Time = 1;
                Assert.AreEqual(1, completed);
                Assert.AreEqual(2, MotionDebugger.Items.Count);
                Assert.AreEqual(typeof(double), MotionDebugger.Items[1].ValueType);
                parent.Time = 0;
                parent.Time = 1;
                Assert.AreEqual(2, completed);
                parent.Cancel();
                Assert.Zero(MotionDebugger.Items.Count);
                var h = MMotion.Create(0f, 1f, 1).WithScheduler(world).RunWithoutBinding();
                MotionDebugger.Items[0].OriginalOnCompleteCallback = () => completed += 5;
                MotionDebugger.Clear();
                h.Complete();
                Assert.AreEqual(7, completed);
                var end = MSequence.Create(world).Append(MMotion.Create(0f, 1, 1).WithScheduler(world)
                    .WithOnComplete(() => completed++).RunWithoutBinding()).Run();
                end.Complete();
                Assert.AreEqual(8, completed);
                Assert.Zero(MotionDebugger.Items.Count);
            }
            finally { MotionDebugger.Clear(); MotionDebugger.Enabled = old; }
        }

        [Test]
        public void ManagedDispatchHonorsArityAndReportsTerminalErrors()
        {
            var previous = MotionDispatcher.GetUnhandledExceptionHandler();
            int result = 0, errors = 0;
            var data = new ManagedMotionData { State0 = "a", State1 = "bb", State2 = "ccc" };
            try
            {
                MotionDispatcher.RegisterUnhandledExceptionHandler(_ => errors++);
                data.UpdateAction = (Action<int>)(x => result = x);
                data.UpdateUnsafe(1); Assert.AreEqual(1, result);
                data.StateCount = 1;
                data.UpdateAction = (Action<int, string>)((x, a) => result = x + a.Length);
                data.UpdateUnsafe(2); Assert.AreEqual(3, result);
                data.StateCount = 2;
                data.UpdateAction = (Action<int, string, string>)((x, a, b) => result = x + a.Length + b.Length);
                data.UpdateUnsafe(3); Assert.AreEqual(6, result);
                data.StateCount = 3;
                data.UpdateAction = (Action<int, string, string, string>)((x, a, b, c) => result = x + a.Length + b.Length + c.Length);
                data.UpdateUnsafe(4); Assert.AreEqual(10, result);
                data.OnCompleteAction = data.OnCancelAction = () => throw new ArgumentException();
                data.OnLoopCompleteAction = n => { result = n; throw new ArgumentException(); };
                data.InvokeOnCancel(); data.InvokeOnComplete(); data.InvokeOnLoopComplete(11);
                Assert.AreEqual(11, result); Assert.AreEqual(3, errors);
            }
            finally { MotionDispatcher.RegisterUnhandledExceptionHandler(previous); }
        }

        [TestCase(ManualLibrary.MeatMotion, false), TestCase(ManualLibrary.LitMotion, false), TestCase(ManualLibrary.MyMotion, false)]
        [TestCase(ManualLibrary.MeatMotion, true), TestCase(ManualLibrary.LitMotion, true), TestCase(ManualLibrary.MyMotion, true), Performance]
        public void TrackedLifecycle1024(ManualLibrary library, bool inspect)
        {
            var ours = new ManualMotionDispatcher();
            var lit = new LitMotion.ManualMotionDispatcher();
            using var my = new MyMotion.ManualMotionDispatcher();
            bool a = MotionDebugger.Enabled, b = LitMotion.MotionDebugger.Enabled, c = MyMotion.MotionDebugger.Enabled;
            bool sa = MotionDebugger.EnableStackTrace, sb = LitMotion.MotionDebugger.EnableStackTrace, sc = MyMotion.MotionDebugger.EnableStackTrace;
            try
            {
                MotionDebugger.EnableStackTrace = LitMotion.MotionDebugger.EnableStackTrace = MyMotion.MotionDebugger.EnableStackTrace = false;
                MotionDebugger.Enabled = LitMotion.MotionDebugger.Enabled = MyMotion.MotionDebugger.Enabled = true;
                int observed = 0;
                void Batch()
                {
                    switch (library)
                    {
                        case ManualLibrary.MeatMotion:
                            for (int i = 0; i < 1024; i++) MMotion.Create(0f, 1f, 1).WithScheduler(ours.Scheduler).RunWithoutBinding();
                            if (inspect)
                                for (int i = 0; i < MotionDebugger.Items.Count; i++)
                                    if (MotionDebugger.Items[i].ValueType == typeof(float)) observed++;
                            ours.Update(1); ours.Update(0); MotionDebugger.Clear(); break;
                        case ManualLibrary.LitMotion:
                            for (int i = 0; i < 1024; i++) LitMotion.LMotion.Create(0f, 1f, 1).WithScheduler(lit.Scheduler).RunWithoutBinding();
                            if (inspect)
                                for (int i = 0; i < LitMotion.MotionDebugger.Items.Count; i++)
                                    if (LitMotion.MotionDebugger.Items[i].ValueType == typeof(float)) observed++;
                            lit.Update(1); lit.Update(0); LitMotion.MotionDebugger.Clear(); break;
                        default:
                            for (int i = 0; i < 1024; i++) MyMotion.MMotion.Create(0f, 1f, 1).WithScheduler(my.Scheduler).RunWithoutBinding();
                            if (inspect)
                                for (int i = 0; i < MyMotion.MotionDebugger.Items.Count; i++)
                                    if (MyMotion.MotionDebugger.Items[i].ValueType == typeof(float)) observed++;
                            my.Update(1); my.Update(0); MyMotion.MotionDebugger.Clear(); break;
                    }
                }
                Measure.Method(Batch).SampleGroup(new SampleGroup("1024 tracked lifecycles", SampleUnit.Millisecond))
                    .WarmupCount(5).MeasurementCount(25).IterationsPerMeasurement(1).Run();
                if (inspect) Assert.That(observed, Is.GreaterThanOrEqualTo(25 * 1024));
            }
            finally
            {
                ours.Reset(); lit.Reset();
                MotionDebugger.Clear(); LitMotion.MotionDebugger.Clear(); MyMotion.MotionDebugger.Clear();
                MotionDebugger.Enabled = a; LitMotion.MotionDebugger.Enabled = b; MyMotion.MotionDebugger.Enabled = c;
                MotionDebugger.EnableStackTrace = sa; LitMotion.MotionDebugger.EnableStackTrace = sb; MyMotion.MotionDebugger.EnableStackTrace = sc;
            }
        }
    }
}
