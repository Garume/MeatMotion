using System;
using MeatMotion.Bulk.Adapters;
using NUnit.Framework;

namespace MeatMotion.Bulk.Tests.Runtime
{
    public class SharedSetterTests
    {
        sealed class Counter
        {
            public float Value;
            public int Writes;
            public Action After;

            public static void Assign(float value, Counter target)
            {
                target.Value = value;
                target.Writes++;
                target.After?.Invoke();
            }
        }

        ManualMotionDispatcher clock;
        MotionStorage<float, NoOptions, FloatMotionAdapter> Storage =>
            clock.GetOrCreateRunner<float, NoOptions, FloatMotionAdapter>().Storage;
        static readonly Action<float, Counter> Setter = Counter.Assign;

        [SetUp]
        public void Setup() => clock = new ManualMotionDispatcher();

        [TearDown]
        public void TearDown() => clock.Reset();

        MotionHandle Add(Counter t, Action<float, Counter> action) =>
            LMotion.Create(0f, 8f, 1f).WithImmediateBind(false).WithScheduler(clock.Scheduler).Bind(t, action);

        [TestCase(5)]
        [TestCase(433)]
        [TestCase(3223)]
        public void SharedDelegateKeepsEachTargetThroughRemovalAndGrowth(int count)
        {
            var counters = new Counter[count];
            var handles = new MotionHandle[count];
            for (int i = 0; i < count; i++) handles[i] = Add(counters[i] = new Counter(), Setter);
            Assert.That(Storage.UniformWriter, Is.SameAs(CommonSetter<float>.Instance));
            for (int i = 0; i < count; i += 3) handles[i].Cancel();
            clock.Update(0.25);
            clock.Update(0.25);
            for (int i = 0; i < count; i++)
            {
                Assert.That(counters[i].Writes, Is.EqualTo(i % 3 == 0 ? 0 : 2));
                Assert.That(counters[i].Value, Is.EqualTo(i % 3 == 0 ? 0f : 4f));
            }
            var other = new Counter();
            Add(other, static (value, t) => Counter.Assign(value * 3f, t));
            Assert.That(Storage.UniformWriter, Is.Null);
            clock.Update(0.25);
            Assert.That(other.Value, Is.EqualTo(6f));
            for (int i = 0; i < count; i++)
                Assert.That(counters[i].Value, Is.EqualTo(i % 3 == 0 ? 0f : 6f));
        }

        [Test]
        public void ChangingDelegateDuringDispatchDoesNotReuseItForTheNextFrame()
        {
            var future = new Counter();
            var first = new Counter();
            var next = new Counter();
            var canceled = new Counter();
            Add(first, Setter);
            var handle = Add(canceled, Setter);
            Add(next, Setter);
            first.After = () =>
            {
                first.After = null;
                handle.Cancel();
                for (int i = 0; i < 3011; ++i)
                    Add(future, static (v, t) => Counter.Assign(2f * v, t));
            };

            clock.Update(0.25);
            Assert.That(canceled.Writes, Is.Zero);
            Assert.That(first.Writes, Is.EqualTo(1));
            Assert.That(next.Writes, Is.EqualTo(1));
            Assert.That(future.Writes, Is.Zero);
            Assert.That(Storage.UniformWriter, Is.Null);

            clock.Update(0.25);
            Assert.That(canceled.Writes, Is.Zero);
            Assert.That(first.Value, Is.EqualTo(4f));
            Assert.That(next.Value, Is.EqualTo(4f));
            Assert.That(future.Writes, Is.EqualTo(3011));
            Assert.That(future.Value, Is.EqualTo(4f));
        }

        [Test]
        public void IdenticalMethodsOnDifferentObjectsStayDistinct()
        {
            var a = new Accumulator();
            var b = new Accumulator();
            Add(new Counter(), a.Tick);
            Add(new Counter(), b.Tick);
            Assert.That(Storage.UniformWriter, Is.Null);
            clock.Update(0.25);
            Assert.That(a.Value, Is.EqualTo(2f));
            Assert.That(b.Value, Is.EqualTo(2f));
        }

        [Test]
        public void OneDelegateCanReceiveDifferentReferenceTypesIncludingNull()
        {
            object middle = new Counter();
            var seen = new System.Collections.Generic.List<object>();
            Action<float, object> capture = (_, target) => seen.Add(target);
            var builder = LMotion.Create(0f, 1f, 1f).WithScheduler(clock.Scheduler).WithImmediateBind(false);
            builder.Bind<string>("front", capture);
            builder.Bind((Counter)middle, capture);
            builder.Bind<Counter>(null, capture);
            Assert.That(Storage.UniformWriter, Is.SameAs(CommonSetter<float>.Instance));

            clock.Update(0.5);
            CollectionAssert.AreEqual(new object[] { "front", middle, null }, seen);
        }

        [Test]
        public void SharedMulticastDelegateRetainsCancelOnErrorAndCompletionOrder()
        {
            var original = MotionDispatcher.GetUnhandledExceptionHandler();
            try
            {
                int errors = 0, canceled = 0, completed = 0, writes = 0;
                MotionDispatcher.RegisterUnhandledExceptionHandler(_ => errors++);
                var first = new Counter();
                var bad = new Counter { After = () => throw new InvalidOperationException() };
                var last = new Counter();
                Action<float, Counter> multicast = Setter;
                multicast += (_, _) => writes++;
                var builder = LMotion.Create(0f, 1f, 1f).WithScheduler(clock.Scheduler)
                    .WithImmediateBind(false).WithCancelOnError()
                    .WithOnCancel(() => canceled++).WithOnComplete(() => completed++);
                builder.Bind(first, multicast);
                var handle = builder.Bind(bad, multicast);
                builder.Bind(last, multicast);
                Assert.That(Storage.UniformWriter, Is.SameAs(CommonSetter<float>.Instance));

                clock.Update(0.5);
                Assert.That(handle.IsActive(), Is.False);
                Assert.That(canceled, Is.EqualTo(1));
                Assert.That(completed, Is.Zero);
                Assert.That(writes, Is.EqualTo(2));
                clock.Update(0.5);
                Assert.That(errors, Is.EqualTo(1));
                Assert.That(canceled, Is.EqualTo(1));
                Assert.That(completed, Is.EqualTo(2));
                Assert.That(writes, Is.EqualTo(4));
                Assert.That(first.Writes, Is.EqualTo(2));
                Assert.That(bad.Writes, Is.EqualTo(1));
                Assert.That(last.Writes, Is.EqualTo(2));
                Assert.That(last.Value, Is.EqualTo(1f));
            }
            finally { MotionDispatcher.RegisterUnhandledExceptionHandler(original); }
        }

        sealed class Accumulator
        {
            public float Value;
            public void Tick(float v, Counter _) => Value += v;
        }

        [Test]
        public void StateArityAndGeneratedWritersCannotMixUpBindings()
        {
            var target = new Counter();
            var generated = new GeneratedTarget();
            Add(target, Setter);
            var timing = new TweenTiming(1, immediateBind: false);
            WriteValue.Play(generated, 0f, 12f, in timing, clock.Scheduler);
            float result = 0;
            LMotion.Create(0f, 6f, 1f).WithScheduler(clock.Scheduler).Bind(v => result = v);
            Assert.That(Storage.UniformWriter, Is.Null);
            clock.Update(0.5);
            Assert.That(target.Value, Is.EqualTo(4f));
            Assert.That(generated.Value, Is.EqualTo(6f));
            Assert.That(result, Is.EqualTo(3f));
        }
    }
}
