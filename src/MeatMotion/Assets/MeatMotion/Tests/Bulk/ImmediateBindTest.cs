using System;
using NUnit.Framework;
using UnityEngine;

namespace MeatMotion.Bulk.Tests.Runtime
{
    public class ImmediateBindTest
    {
        struct CountingOptions : IMotionOptions
        {
            public int Count;
        }

        struct CountingAdapter : IMotionAdapter<float, CountingOptions>
        {
            public float Evaluate(ref float startValue, ref float endValue, ref CountingOptions options, in MotionEvaluationContext context)
            {
                return options.Count++;
            }
        }

        [TestCase(2)]
        [TestCase(16)]
        [TestCase(17)]
        [TestCase(223)]
        public void ImmediateSetterCannotChangeTheStoredCurveOrItsWrapModes(int count)
        {
            var dispatcher = new ManualMotionDispatcher();
            var keys = new Keyframe[count];
            for (int i = 0; i < count; i++)
            {
                float t = i / (float)(count - 1);
                keys[i] = new Keyframe(0.25f + t * 0.5f, t, 2f, 2f);
            }
            var curve = new AnimationCurve(keys) { preWrapMode = WrapMode.Loop, postWrapMode = WrapMode.PingPong };
            var original = new AnimationCurve(keys) { preWrapMode = curve.preWrapMode, postWrapMode = curve.postWrapMode };
            try
            {
                var result = float.NaN;
                var calls = 0;
                var handle = LMotion.Create(0f, 1f, 1f).WithScheduler(dispatcher.Scheduler).WithEase(curve).Bind(value =>
                {
                    result = value;
                    if (++calls != 1) return;
                    dispatcher.Reset();
                    curve.keys = AnimationCurve.Constant(0f, 1f, 4f).keys;
                    curve.preWrapMode = curve.postWrapMode = WrapMode.ClampForever;
                });
                Assert.That(calls, Is.EqualTo(1));
                Assert.That(result, Is.EqualTo(original.Evaluate(0f)).Within(0.00001f));
                foreach (float time in new[] { 0.125f, 0.625f, 0.875f, 0.375f })
                {
                    handle.Time = time;
                    Assert.That(result, Is.EqualTo(original.Evaluate(time)).Within(0.00001f), $"At {time}");
                }
            }
            finally { dispatcher.Reset(); }
        }

        [Test]
        public void Test_DefaultImmediateBindPersistsAdapterOptions()
        {
            var previousScheduler = MotionScheduler.DefaultScheduler;
            MotionScheduler.DefaultScheduler = MotionScheduler.Update;
            var value = -1f;
            var motion = default(MotionHandle);

            try
            {
                motion = LMotion.Create<float, CountingOptions, CountingAdapter>(0f, 1f, 1f)
                    .Bind(x => value = x);
                Assert.That(value, Is.EqualTo(0f));
                motion.Time = 0.25;
                Assert.That(value, Is.EqualTo(1f));
            }
            finally
            {
                motion.TryCancel();
                MotionScheduler.DefaultScheduler = previousScheduler;
            }
        }

        sealed class AdjustingScheduler : IMotionScheduler
        {
            readonly IMotionScheduler inner;
            public Action BeforeForward;

            public AdjustingScheduler(IMotionScheduler inner) => this.inner = inner;

            public MotionHandle Schedule<TValue, TOptions, TAdapter>(
                ref MotionScheduleRequest<TValue, TOptions, TAdapter> request)
                where TValue : unmanaged
                where TOptions : unmanaged, IMotionOptions
                where TAdapter : unmanaged, IMotionAdapter<TValue, TOptions>
            {
                var nested = BeforeForward;
                BeforeForward = null;
                request.Builder = request.Builder.WithEase(Ease.InQuad).WithImmediateBind(false);
                nested?.Invoke();
                return inner.Schedule(ref request);
            }
        }

        [Test]
        public void NestedSchedulerForwardsIndependentTargetsAndSettings()
        {
            var clock = new ManualMotionDispatcher();
            try
            {
                var scheduler = new AdjustingScheduler(clock.Scheduler);
                var outer = new[] { -1f };
                var inner = new[] { -1f };
                var builder = LMotion.Create(0f, 4f, 1f).WithScheduler(scheduler);
                MotionHandle first = default;
                scheduler.BeforeForward = () =>
                {
                    first = LMotion.Create(0f, 8f, 1f).WithScheduler(scheduler)
                        .Bind(inner, static (value, state) => state[0] = value);
                };
                int completed = 0;
                var second = builder.WithOnComplete(() => completed++)
                    .Bind(outer, static (value, state) => state[0] = value);

                Assert.That(first.IsActive() && second.IsActive(), Is.True);
                Assert.That(outer[0], Is.EqualTo(-1f));
                Assert.That(inner[0], Is.EqualTo(-1f));
                Assert.That(builder.ToMotionSettings().ImmediateBind, Is.True);
                clock.Update(0.5);
                Assert.That(inner[0], Is.EqualTo(2f));
                Assert.That(outer[0], Is.EqualTo(1f));
                first.Cancel();
                clock.Update(0.5);
                Assert.That(inner[0], Is.EqualTo(2f));
                Assert.That(outer[0], Is.EqualTo(4f));
                Assert.That(completed, Is.EqualTo(1));
            }
            finally
            {
                clock.Reset();
            }
        }

        sealed class ForwardingScheduler : IMotionScheduler
        {
            readonly IMotionScheduler scheduler;

            public ForwardingScheduler(IMotionScheduler scheduler)
            {
                this.scheduler = scheduler;
            }

            public MotionHandle Schedule<TValue, TOptions, TAdapter>(ref MotionScheduleRequest<TValue, TOptions, TAdapter> request)
                where TValue : unmanaged
                where TOptions : unmanaged, IMotionOptions
                where TAdapter : unmanaged, IMotionAdapter<TValue, TOptions>
            {
                return scheduler.Schedule(ref request);
            }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ForwardedThreeStateBindingKeepsArguments(bool useDefault)
        {
            var dispatcher = new ManualMotionDispatcher();
            var scheduler = new ForwardingScheduler(dispatcher.Scheduler);
            var previous = MotionScheduler.DefaultScheduler;
            try
            {
                var target = new float[1];
                var factor = new[] { 2f };
                var offset = new[] { 3f };
                var builder = LMotion.Create(1f, 5f, 1f).WithEase(Ease.InQuad);
                if (useDefault) MotionScheduler.DefaultScheduler = scheduler;
                else builder = builder.WithScheduler(scheduler);
                var handle = builder.Bind(target, factor, offset,
                    static (v, t, f, o) => t[0] = v * f[0] + o[0]);
                Assert.That(target[0], Is.EqualTo(5f));
                dispatcher.Update(0.5);
                Assert.That(target[0], Is.EqualTo(7f));
                handle.Complete();
                Assert.That(target[0], Is.EqualTo(13f));
            }
            finally
            {
                MotionScheduler.DefaultScheduler = previous;
                dispatcher.Reset();
            }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void Test_RetryWithNullBindingClearsFailedAction(bool forward)
        {
            var dispatcher = new ManualMotionDispatcher();
            var scheduler = forward ? new ForwardingScheduler(dispatcher.Scheduler) : dispatcher.Scheduler;
            var builder = LMotion.Create(0f, 1f, 1f).WithScheduler(scheduler);

            try
            {
                Assert.Throws<InvalidOperationException>(() => builder.Bind(_ => throw new InvalidOperationException()));
                var motion = builder.Bind((Action<float>)null);
                Assert.That(motion.IsActive(), Is.True);
            }
            finally
            {
                builder.Dispose();
                dispatcher.Reset();
            }
        }

        [Test]
        public void Test_ImmediateBindKeepsInitialEase()
        {
            var dispatcher = new ManualMotionDispatcher();
            var curve = AnimationCurve.EaseInOut(0f, 1f, 1f, 0f);
            var builder = LMotion.Create(0f, 1f, 1f).WithScheduler(dispatcher.Scheduler);
            var value = -1f;
            var motion = builder.Bind(x =>
            {
                value = x;
                if (x == 0f) builder.WithEase(curve);
            });

            try
            {
                Assert.That(MotionManager.GetDataRef(motion).Parameters.Ease, Is.EqualTo(Ease.Linear));
                dispatcher.Update(0.25);
                Assert.That(value, Is.EqualTo(0.25f));
            }
            finally
            {
                dispatcher.Reset();
            }
        }

        struct MutatingThrowingAdapter : IMotionAdapter<float, NoOptions>
        {
            public float Evaluate(ref float startValue, ref float endValue, ref NoOptions options, in MotionEvaluationContext context)
            {
                startValue += 5f;
                throw new InvalidOperationException();
            }
        }

        [Test]
        public void Test_FailedImmediateEvaluationKeepsBuilderValues()
        {
            var dispatcher = new ManualMotionDispatcher();
            var builder = LMotion.Create<float, NoOptions, MutatingThrowingAdapter>(1f, 2f, 1f)
                .WithScheduler(dispatcher.Scheduler);

            try
            {
                Assert.Throws<InvalidOperationException>(() => builder.Bind(_ => { }));
                Assert.That(builder.ToMotionSettings().StartValue, Is.EqualTo(1f));
            }
            finally
            {
                builder.Dispose();
                dispatcher.Reset();
            }
        }

        [Test]
        public void Test_RetryingBindWithFewerStatesDoesNotKeepOldReferences()
        {
            var dispatcher = new ManualMotionDispatcher();
            var builder = LMotion.Create(0f, 1f, 1f).WithScheduler(new ForwardingScheduler(dispatcher.Scheduler));
            var state = new object();

            try
            {
                Assert.Throws<InvalidOperationException>(() => builder.Bind(state, state, state,
                    (_, _, _, _) => throw new InvalidOperationException()));
                var handle = builder.Bind(_ => { });
                ref var data = ref MotionManager.GetBindingRef(handle);

                Assert.That(data.State0, Is.Null);
                // MeatMotion.Bulk keeps State1 and State2 in a separate column (LitMotion: in MotionBinding).
                var extra = MotionManager.GetBindingExtra(handle);
                Assert.That(extra.State1, Is.Null);
                Assert.That(extra.State2, Is.Null);
            }
            finally
            {
                builder.Dispose();
                dispatcher.Reset();
            }
        }

        [Test]
        public void Test_ImmediateBindKeepsCurveKeysEvenWhenCallbackRewindsStorage()
        {
            var dispatcher = new ManualMotionDispatcher();
            var curve = AnimationCurve.Linear(0f, 0f, 1f, 1f);
            var first = true;
            var value = -1f;
            var handle = LMotion.Create(0f, 1f, 1f).WithScheduler(dispatcher.Scheduler).WithEase(curve).Bind(x =>
            {
                value = x;
                if (!first) return;
                first = false;
                dispatcher.Reset();
                curve.keys = AnimationCurve.Constant(0f, 1f, 1f).keys;
            });

            Assert.That(value, Is.Zero);
            handle.Time = 0.5;
            Assert.That(value, Is.EqualTo(0.5f).Within(0.00001f));
            dispatcher.Reset();
        }

        [Test]
        public void Test_ImmediateBindCanCreateAnotherMotionInTheSameStorage()
        {
            var dispatcher = new ManualMotionDispatcher();
            float outer = -1f, nested = -1f;
            var handle = LMotion.Create(0f, 1f, 1f).WithScheduler(dispatcher.Scheduler).Bind(x =>
            {
                outer = x;
                if (x == 0f)
                    LMotion.Create(10f, 20f, 1f).WithScheduler(dispatcher.Scheduler).Bind(y => nested = y);
            });

            dispatcher.Update(0.5);
            Assert.That(handle.IsActive(), Is.True);
            Assert.That(outer, Is.EqualTo(0.5f));
            Assert.That(nested, Is.EqualTo(15f));
            dispatcher.Reset();
        }

        [Test]
        public void Test_ImmediateBind()
        {
            var value = 0f;

            var motion = LMotion.Create(1f, 0f, 1f)
                .WithImmediateBind(false)
                .Bind(x => value = x);

            motion.Cancel();

            Assert.That(value, Is.EqualTo(0f));

            value = 0f;

            motion = LMotion.Create(1f, 0f, 1f)
                .WithImmediateBind()
                .Bind(x => value = x);

            motion.Cancel();

            Assert.That(value, Is.EqualTo(1f));
        }

        [Test]
        public void Test_ImmediateBind_AnimationCurve()
        {
            var curve = AnimationCurve.EaseInOut(0f, 1f, 1f, 0f);

            var value = 0f;
            var motion = LMotion.Create(0f, 1f, 1f)
                .WithEase(curve)
                .WithImmediateBind()
                .Bind(x => value = x);

            motion.Cancel();

            Assert.That(value, Is.EqualTo(1f));
        }
    }
}
