using System;
using MeatMotion;
using NUnit.Framework;
using Unity.PerformanceTesting;

namespace TweenPerformance
{
    public sealed class ChurnCases
    {
        sealed class Target
        {
            internal float Value;
            internal int Created;
        }

        [Test, Performance]
        public void ReplaceOnePercent([Values] OtherLibrary library, [Values(1, 997)] int stride) => DOTweenCases.ReplaceOnePercent(stride);

        [Test, Performance]
        public void ReplaceOnePercent([Values] ManualLibrary library, [Values(1, 997)] int stride)
        {
            const int count = 64000, replacements = 640;
            var ours = new ManualMotionDispatcher();
            var lit = new LitMotion.ManualMotionDispatcher();
            using var my = new MyMotion.ManualMotionDispatcher();
            var targets = new Target[count];
            var a = new MotionHandle[count];
            var b = new LitMotion.MotionHandle[count];
            var c = new MyMotion.MotionHandle[count];
            int cursor = 0, ticks = 0;

            void Schedule(int i, bool replace)
            {
                var target = targets[i];
                target.Created = ticks;
                switch (library)
                {
                    case ManualLibrary.MeatMotion:
                        if (replace) a[i].Cancel();
                        a[i] = MMotion.Create(0f, 1f, 128).WithScheduler(ours.Scheduler).Bind(target, static (v, t) => t.Value = v);
                        break;
                    case ManualLibrary.LitMotion:
                        if (replace) LitMotion.MotionHandleExtensions.Cancel(b[i]);
                        b[i] = LitMotion.LMotion.Create(0f, 1f, 128).WithScheduler(lit.Scheduler).Bind(target, static (v, t) => t.Value = v);
                        break;
                    default:
                        if (replace) c[i].Cancel();
                        c[i] = MyMotion.MMotion.Create(0f, 1f, 128).WithScheduler(my.Scheduler).Bind(target, static (v, t) => t.Value = v);
                        break;
                }
            }
            void Tick()
            {
                ticks++;
                switch (library)
                {
                    case ManualLibrary.MeatMotion: ours.Update(1d / 128); break;
                    case ManualLibrary.LitMotion: lit.Update(1d / 128); break;
                    default: my.Update(1d / 128); break;
                }
            }
            void Frame()
            {
                for (int n = 0; n < replacements; n++)
                {
                    Schedule(cursor, true);
                    cursor = (cursor + stride) % count;
                }
                Tick();
            }
            try
            {
                for (int i = 0; i < count; i++) { targets[i] = new Target(); Schedule(i, false); }
                Tick(); Tick();
                Measure.Method(Frame).SampleGroup(new SampleGroup("640 replace and 64000 update", SampleUnit.Millisecond))
                    .WarmupCount(5).MeasurementCount(25).IterationsPerMeasurement(1).Run();
                for (int i = 0; i < count; i++)
                    Assert.AreEqual((ticks - targets[i].Created) / 16384f, targets[i].Value, $"slot {i}");
            }
            finally { ours.Reset(); lit.Reset(); }
        }
    }
}
