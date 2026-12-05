using System.Collections;
using MeatMotion;
using NUnit.Framework;
using Unity.PerformanceTesting;
using UnityEngine;
using UnityEngine.TestTools;

namespace TweenPerformance
{
    public sealed class FloatBindingBlockTests
    {
        // Supplementary workload with different endpoints, durations and easing in every block.
        [UnityTest, Performance]
        public IEnumerator Varied64000()
        {
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
            var targets = TestClass.CreateArray(64000);
            MotionWorld.Default.EnsureCapacity(targets.Length);
            MotionHandle last = default;
            try
            {
                for (int i = 0; i < targets.Length; i++)
                    last = MMotion.Create((float)(i % 19), 32 + i % 53, 100 + i % 17)
                        .WithEase(i % 2 == 0 ? Easing.Linear : Easing.OutQuad)
                        .Bind(targets[i], (v, target) => target.Value = v);
                yield return Measure.Frames().WarmupCount(3).MeasurementCount(600).Run();
                double time = last.Time;
                Assert.Greater(time, 0);
                for (int i = 0; i < targets.Length; i++)
                {
                    float t = (float)(time / (100 + i % 17));
                    if (i % 2 == 1) t *= 2 - t;
                    Assert.That(targets[i].Value, Is.EqualTo(Mathf.LerpUnclamped(i % 19, 32 + i % 53, t)).Within(1e-5f));
                }
            }
            finally { MotionWorld.Default.CancelAll(); }
        }
    }
}
