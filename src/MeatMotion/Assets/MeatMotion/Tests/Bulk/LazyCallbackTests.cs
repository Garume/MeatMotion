using NUnit.Framework;

namespace MeatMotion.Bulk.Tests.Runtime
{
    // The bulk fork allocates a storage's callback column for the first motion that has callback data. Motions
    // created before it, and rows swapped by compaction afterwards, must keep their callbacks.
    public class LazyCallbackTests
    {
        // Its own adapter type gives this test a storage of its own, which has no callback column until the setter
        // registers the continuation (other tests' columns survive Reset).
        readonly struct SeekProbeAdapter : IMotionAdapter<float, NoOptions>
        {
            public float Evaluate(ref float startValue, ref float endValue, ref NoOptions options, in MotionEvaluationContext context)
                => startValue + (endValue - startValue) * context.Progress;
        }

        [Test]
        public void ContinuationRegisteredBySetterDuringSeek_FiresOnCompletion()
        {
            var dispatcher = new ManualMotionDispatcher();
            var handle = default(MotionHandle);
            int fired = 0;
            bool registered = false;
            handle = LMotion.Create<float, NoOptions, SeekProbeAdapter>(0f, 1f, 1f).WithScheduler(dispatcher.Scheduler)
                .Bind(v =>
                {
                    if (v < 1f || registered) return;
                    registered = true;
                    new MotionAwaiter(handle).OnCompleted(() => fired++);
                });

            handle.Time = 1.0;

            Assert.That(registered, Is.True);
            Assert.That(fired, Is.EqualTo(1));
            dispatcher.Reset();
        }

        [Test]
        public void CallbacksAddedAfterMotionsWithoutAny_FireOnTheRightMotions()
        {
            var dispatcher = new ManualMotionDispatcher();
            var plain = new MotionHandle[300];
            for (int i = 0; i < plain.Length; i++)
                plain[i] = LMotion.Create(0f, 1f, 0.1f + (i % 3) * 0.1f).WithScheduler(dispatcher.Scheduler).Bind(static _ => { });

            var completed = new int[200];
            var canceled = new int[200];
            var loops = new int[200];
            var handles = new MotionHandle[200];
            for (int i = 0; i < handles.Length; i++)
            {
                int k = i;
                handles[k] = LMotion.Create(0f, 1f, 0.2f + (k % 4) * 0.1f).WithScheduler(dispatcher.Scheduler)
                    .WithLoops(2)
                    .WithOnLoopComplete(_ => loops[k]++)
                    .WithOnComplete(() => completed[k]++)
                    .WithOnCancel(() => canceled[k]++)
                    .Bind(static _ => { });
            }

            // Cancel some plain motions and some with callbacks: they are removed (swapped) in the next update.
            for (int i = 0; i < plain.Length; i += 7) plain[i].Cancel();
            for (int i = 0; i < handles.Length; i += 9) handles[i].Cancel();

            for (int f = 0; f < 120; f++) dispatcher.Update(1 / 60.0);

            for (int i = 0; i < handles.Length; i++)
            {
                bool wasCanceled = i % 9 == 0;
                Assert.That(canceled[i], Is.EqualTo(wasCanceled ? 1 : 0), "motion {0} OnCancel", i);
                Assert.That(completed[i], Is.EqualTo(wasCanceled ? 0 : 1), "motion {0} OnComplete", i);
                Assert.That(loops[i], Is.EqualTo(wasCanceled ? 0 : 2), "motion {0} OnLoopComplete", i);
            }
            dispatcher.Reset();
        }

        [Test]
        public void AwaitingAMotionCreatedWithoutCallbacks_Completes()
        {
            var dispatcher = new ManualMotionDispatcher();
            var handle = LMotion.Create(0f, 1f, 0.5f).WithScheduler(dispatcher.Scheduler).Bind(static _ => { });
            var awaiter = handle.GetAwaiter();
            Assert.That(awaiter.IsCompleted, Is.False);
            bool done = false;
            awaiter.OnCompleted(() => done = true);
            for (int f = 0; f < 40 && !done; f++) dispatcher.Update(1 / 60.0);
            Assert.That(done, Is.True);
            dispatcher.Reset();
        }

        [Test]
        public void CompletingAndCancelingWithoutCallbacks_Works()
        {
            var dispatcher = new ManualMotionDispatcher();
            float a = -1, b = -1;
            var ha = LMotion.Create(0f, 1f, 1f).WithScheduler(dispatcher.Scheduler).Bind(x => a = x);
            var hb = LMotion.Create(0f, 1f, 1f).WithScheduler(dispatcher.Scheduler).Bind(x => b = x);
            dispatcher.Update(0.25);
            ha.Complete();
            hb.Cancel();
            Assert.That(a, Is.EqualTo(1f));
            Assert.That(b, Is.EqualTo(0.25f).Within(1e-6));
            Assert.That(ha.IsActive(), Is.False);
            Assert.That(hb.IsActive(), Is.False);
            dispatcher.Update(0.25);
            Assert.That(b, Is.EqualTo(0.25f).Within(1e-6));
            dispatcher.Reset();
        }
    }
}
