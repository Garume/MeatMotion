using System;
using System.Collections;
using NUnit.Framework;
using TweenPerformance;
using Unity.PerformanceTesting;
using UnityEngine;
using UnityEngine.LowLevel;
using UnityEngine.TestTools;

// Recorder scopes cover only these diagnostic cases.
namespace MeatMotionDiagnostics
{
    public sealed class FrameCostProbe
    {
        const int Frames = 600;

        [UnityTest, Performance]
        public IEnumerator Empty() => Record(false);

        [UnityTest, Performance]
        public IEnumerator Bound64000() => Record(true);

        [UnityTest, Performance]
        public IEnumerator UpdateFirst() => CompareWithHeldBindings(true);

        [UnityTest, Performance]
        public IEnumerator HoldFirst() => CompareWithHeldBindings(false);

        static IEnumerator CompareWithHeldBindings(bool updateFirst)
        {
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
            var benchmark = new MeatMotionFloatPropertyBenchmark(64000, validate: true);
            yield return benchmark.Setup();
            var original = PlayerLoop.GetCurrentPlayerLoop();
            var loop = original;
            loop.subSystemList = (PlayerLoopSystem[])original.subSystemList.Clone();
            bool running = true;
            int installed = 0;
            for (int i = 0; i < loop.subSystemList.Length; i++)
            {
                var children = loop.subSystemList[i].subSystemList;
                if (children == null) continue;
                int at = Array.FindIndex(children, x => x.type == typeof(MeatMotion.MotionLoopRunners.Update));
                if (at < 0) continue;
                var copy = (PlayerLoopSystem[])children.Clone();
                var update = copy[at].updateDelegate;
                Assert.NotNull(update);
                copy[at].updateDelegate = () => { if (running) update(); };
                loop.subSystemList[i].subSystemList = copy;
                installed++;
            }
            Assert.AreEqual(1, installed);
            try
            {
                PlayerLoop.SetPlayerLoop(loop);
                benchmark.Run();
                // Populate the binding cache before either condition is measured.
                for (int i = 0; i < 8; i++) yield return null;
                for (int i = 0; i < 4; i++)
                {
                    running = (i == 0 || i == 3) == updateFirst;
                    float before = benchmark.Targets[0].Value;
                    string condition = running ? "Update" : "Hold";
                    yield return Measure.Frames().SampleGroup($"Window{i + 1}.{condition}")
                        .WarmupCount(3).MeasurementCount(Frames).Run();
                    float after = benchmark.Targets[0].Value;
                    if (running) Assert.Greater(after, before);
                    else Assert.AreEqual(before, after);
                    foreach (var target in benchmark.Targets)
                        if (target.Value != after) Assert.Fail($"Expected {after}, got {target.Value} in {condition}.");
                }
            }
            finally
            {
                PlayerLoop.SetPlayerLoop(original);
                benchmark.TearDown();
            }
        }

        static IEnumerator Record(bool withBindings)
        {
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
            var benchmark = withBindings ? new MeatMotionFloatPropertyBenchmark(64000, validate: true) : null;
            if (benchmark != null)
            {
                yield return benchmark.Setup();
                benchmark.Run();
            }
            try
            {
                using (Measure.Frames().Scope(new SampleGroup("Unity.FrameInterval", SampleUnit.Millisecond)))
                    yield return Measure.Frames().ProfilerMarkers("PlayerLoop", "Main Thread", "MeatMotion.Update",
                        "TimeUpdate.WaitForLastPresentationAndUpdateTime", "WaitForTargetFPS",
                        "Gfx.PresentFrame", "Camera.Render").WarmupCount(3).MeasurementCount(Frames).Run();
            }
            finally { benchmark?.TearDown(); }
        }
    }
}
