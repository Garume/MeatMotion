using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using MeatMotion;
using NUnit.Framework;
using R3;
using Unity.PerformanceTesting;
using UniRx;
using RxProperty = UniRx.ReactiveProperty<float>;
using R3Property = R3.ReactiveProperty<float>;

namespace TweenPerformance
{
    public sealed class IntegrationCases
    {
        [Test]
        public void UniTaskCancellationAndReactiveBindings()
        {
            using var world = new MotionWorld();
            using var cts = new CancellationTokenSource();
            using var property = new AsyncReactiveProperty<float>(-1);
            var motion = MMotion.Create(2f, 12f, 1).WithScheduler(world).BindToAsyncReactiveProperty(property);
            Assert.AreEqual(2, property.Value);
            var wait = motion.ToUniTask(CancelBehavior.Complete, true, cts.Token);
            cts.Cancel();
            Assert.AreEqual(12, property.Value);
            Assert.Catch<OperationCanceledException>(() => wait.GetAwaiter().GetResult());
            Assert.AreEqual(UniTaskStatus.Succeeded, motion.ToUniTask(cts.Token).Status);
            using var a = new RxProperty();
            using var b = new R3Property();
            MMotion.Create(0f, 10f, 1).WithScheduler(world).BindToReactiveProperty(a);
            MMotion.Create(0f, 20f, 1).WithScheduler(world).BindToReactiveProperty(b);
            world.Tick(.25);
            Assert.AreEqual(2.5f, a.Value); Assert.AreEqual(5f, b.Value);
        }

        [Test]
        public void HotObservablesNotifySubscribersAndTerminateWithoutReplay()
        {
            using var world = new MotionWorld();
            var rx = UniRxMotionExtensions.ToObservable(MMotion.Create(2f, 10f, 1).WithScheduler(world));
            var r3 = R3MotionExtensions.ToObservable(MMotion.Create(2f, 10f, 1).WithScheduler(world));
            int a = 0, b = 0, ended = 0;
            float x = 0, y = 0;
            using var sub1 = rx.Subscribe(v => { x = v; a++; }, () => ended++);
            using var sub2 = r3.Subscribe(v => { y = v; b++; }, _ => ended++);
            Assert.Zero(a + b);
            world.Tick(.5);
            Assert.AreEqual(6, x); Assert.AreEqual(x, y);
            Assert.AreEqual(1, a); Assert.AreEqual(a, b);
            world.CancelAll();
            Assert.AreEqual(2, ended);
            using var sub3 = rx.Subscribe(_ => Assert.Fail(), () => ended++);
            using var sub4 = r3.Subscribe(_ => Assert.Fail(), _ => ended++);
            Assert.AreEqual(4, ended);
        }

        [Test]
        public void R3DisposablesControlOriginalHandle()
        {
            using var world = new MotionWorld();
            MotionHandle New() => MMotion.Create(0f, 1f, 1).WithScheduler(world).RunWithoutBinding();
            var first = New(); var next = New(); using var serial = new R3.SerialDisposable();
            first.AddTo(serial); next.AddTo(serial);
            Assert.False(first.IsActive()); Assert.True(next.IsActive());
            var bag = new DisposableBag();
            next.AddTo(ref bag);
            var builder = R3.Disposable.CreateBuilder();
            var h = New().AddTo(ref builder);
            using var composite = new R3.CompositeDisposable();
            bool completed = false;
            var ended = MMotion.Create(0f, 1f, 1).WithScheduler(world).WithOnComplete(() => completed = true)
                .RunWithoutBinding().AddTo(composite, DisposeBehavior.Complete);
            builder.Build().Dispose(); bag.Dispose(); composite.Dispose();
            Assert.False(h.IsActive() || next.IsActive() || ended.IsActive());
            Assert.True(completed);
        }

        [TestCase(ManualLibrary.MeatMotion), TestCase(ManualLibrary.LitMotion), TestCase(ManualLibrary.MyMotion), Performance]
        public void UniTaskLifecycle1024(ManualLibrary library)
        {
            var ours = new ManualMotionDispatcher();
            var lit = new LitMotion.ManualMotionDispatcher();
            using var my = new MyMotion.ManualMotionDispatcher();
            var waits = new UniTask[1024];
            void Batch()
            {
                switch (library)
                {
                    case ManualLibrary.MeatMotion:
                        for (int i = 0; i < waits.Length; i++)
                            waits[i] = MMotion.Create(0f, 1f, 1).WithScheduler(ours.Scheduler).RunWithoutBinding().ToUniTask();
                        ours.Update(1); ours.Update(0); break;
                    case ManualLibrary.LitMotion:
                        for (int i = 0; i < waits.Length; i++)
                            waits[i] = LitMotion.LitMotionUniTaskExtensions.ToUniTask(LitMotion.LMotion.Create(0f, 1f, 1).WithScheduler(lit.Scheduler).RunWithoutBinding());
                        lit.Update(1); lit.Update(0); break;
                    default:
                        for (int i = 0; i < waits.Length; i++)
                            waits[i] = MyMotion.Extensions.MotionUniTaskExtensions.ToUniTask(MyMotion.MMotion.Create(0f, 1f, 1).WithScheduler(my.Scheduler).RunWithoutBinding());
                        my.Update(1); my.Update(0); break;
                }
                foreach (var wait in waits) wait.GetAwaiter().GetResult();
            }
            try
            {
                Measure.Method(Batch).SampleGroup(new SampleGroup("1024 UniTask lifecycles", SampleUnit.Millisecond))
                    .WarmupCount(5).MeasurementCount(25).IterationsPerMeasurement(1).Run();
            }
            finally { ours.Reset(); lit.Reset(); }
        }
    }
}
