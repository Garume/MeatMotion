using System;
using System.Collections;
using NUnit.Framework;
using Unity.PerformanceTesting;
using UnityEngine;
using UnityEngine.TestTools;

namespace TweenPerformance
{
    public class PositionCases
    {
        Transform[] targets;

        [SetUp]
        public void SetUp()
        {
            targets = new Transform[50000];
            for (int i = 0; i < targets.Length; i++)
                targets[i] = new GameObject().transform;
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var target in targets) UnityEngine.Object.Destroy(target.gameObject);
        }

        [UnityTest, Performance]
        public IEnumerator MeatMotion_Startup()
        {
            yield return MeasureHelper.RunStartup(new MeatMotionPositionBenchmark(targets));
        }

        [UnityTest, Performance]
        public IEnumerator MeatMotion_Update()
        {
            yield return MeasureHelper.RunUpdate(new MeatMotionPositionBenchmark(targets));
            foreach (var target in targets)
                Assert.Greater(target.position.x, 0f);
        }

        [UnityTest, Performance]
        public IEnumerator MeatMotion_GC()
        {
            yield return MeasureHelper.RunGCAlloc(new MeatMotionPositionBenchmark(targets), targets.Length);
        }

        [UnityTest, Performance]
        public IEnumerator LitMotion_Startup()
        {
            yield return MeasureHelper.RunStartup(new LitMotionPositionBenchmark(targets));
        }

        [UnityTest, Performance]
        public IEnumerator LitMotion_Update()
        {
            yield return MeasureHelper.RunUpdate(new LitMotionPositionBenchmark(targets));
            foreach (var target in targets)
                Assert.Greater(target.position.x, 0f);
        }

        [UnityTest, Performance]
        public IEnumerator LitMotion_GC()
        {
            yield return MeasureHelper.RunGCAlloc(new LitMotionPositionBenchmark(targets), targets.Length);
        }

        [UnityTest, Performance]
        public IEnumerator MyMotion_Startup()
        {
            yield return MeasureHelper.RunStartup(new MyMotionPositionBenchmark(targets));
        }

        [UnityTest, Performance]
        public IEnumerator MyMotion_Update()
        {
            yield return MeasureHelper.RunUpdate(new MyMotionPositionBenchmark(targets));
            foreach (var target in targets)
                Assert.Greater(target.position.x, 0f);
        }

        [UnityTest, Performance]
        public IEnumerator MyMotion_GC()
        {
            yield return MeasureHelper.RunGCAlloc(new MyMotionPositionBenchmark(targets), targets.Length);
        }

        [UnityTest, Performance]
        public IEnumerator PrimeTween_Startup()
        {
            yield return MeasureHelper.RunStartup(new PrimeTweenPositionBenchmark(targets));
        }

        [UnityTest, Performance]
        public IEnumerator PrimeTween_Update()
        {
            yield return MeasureHelper.RunUpdate(new PrimeTweenPositionBenchmark(targets));
            foreach (var target in targets)
                Assert.Greater(target.position.x, 0f);
        }

        [UnityTest, Performance]
        public IEnumerator PrimeTween_GC()
        {
            yield return MeasureHelper.RunGCAlloc(new PrimeTweenPositionBenchmark(targets), targets.Length);
        }

        [UnityTest, Performance]
        public IEnumerator DOTween_Startup() => MeasureHelper.RunStartup(new DOTweenPositionBenchmark(targets));

        [UnityTest, Performance]
        public IEnumerator DOTween_Update()
        {
            yield return MeasureHelper.RunUpdate(new DOTweenPositionBenchmark(targets));
            foreach (var target in targets)
                Assert.Greater(target.position.x, 0f);
        }

        [UnityTest, Performance]
        public IEnumerator DOTween_GC() => MeasureHelper.RunGCAlloc(new DOTweenPositionBenchmark(targets), targets.Length);

        [UnityTest, Performance]
        public IEnumerator LeanTween_Startup() => MeasureHelper.RunStartup(new LeanTweenPositionBenchmark(targets));

        [UnityTest, Performance]
        public IEnumerator LeanTween_Update()
        {
            yield return MeasureHelper.RunUpdate(new LeanTweenPositionBenchmark(targets));
            foreach (var target in targets)
                Assert.Greater(target.position.x, 0f);
        }

        [UnityTest, Performance]
        public IEnumerator LeanTween_GC() => MeasureHelper.RunGCAlloc(new LeanTweenPositionBenchmark(targets), targets.Length);

        [UnityTest, Performance]
        public IEnumerator UnityTweens_Startup() => MeasureHelper.RunStartup(new UnityTweensPositionBenchmark(targets));

        [UnityTest, Performance]
        public IEnumerator UnityTweens_Update()
        {
            yield return MeasureHelper.RunUpdate(new UnityTweensPositionBenchmark(targets));
            foreach (var target in targets)
                Assert.Greater(target.position.x, 0f);
        }

        [UnityTest, Performance]
        public IEnumerator UnityTweens_GC() => MeasureHelper.RunGCAlloc(new UnityTweensPositionBenchmark(targets), targets.Length);
    }

    public class FloatCases
    {
        [UnityTest, Performance]
        public IEnumerator MeatMotion_Startup() => MeasureHelper.RunStartup(new MeatMotionFloatPropertyBenchmark(64000));

        [UnityTest, Performance]
        public IEnumerator MeatMotion_Update() => MeasureHelper.RunUpdate(new MeatMotionFloatPropertyBenchmark(64000, validate: true));

        [SetUp]
        public void SetUp()
        {
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
        }

        [UnityTest, Performance]
        public IEnumerator MyMotion_Startup() => MeasureHelper.RunStartup(new MyMotionFloatPropertyBenchmark(64000));

        [UnityTest, Performance]
        public IEnumerator MyMotion_Update() => MeasureHelper.RunUpdate(new MyMotionFloatPropertyBenchmark(64000, validate: true));

        [UnityTest, Performance]
        public IEnumerator LitMotion_Startup() => MeasureHelper.RunStartup(new LitMotionFloatPropertyBenchmark(64000));

        [UnityTest, Performance]
        public IEnumerator LitMotion_Update() => MeasureHelper.RunUpdate(new LitMotionFloatPropertyBenchmark(64000, validate: true));

        [UnityTest, Performance]
        public IEnumerator PrimeTween_Startup() => MeasureHelper.RunStartup(new PrimeTweenFloatPropertyBenchmark(64000));

        [UnityTest, Performance]
        public IEnumerator PrimeTween_Update() => MeasureHelper.RunUpdate(new PrimeTweenFloatPropertyBenchmark(64000, validate: true));

        [UnityTest, Performance]
        public IEnumerator DOTween_Startup() => MeasureHelper.RunStartup(new DOTweenFloatPropertyBenchmark(64000));

        [UnityTest, Performance]
        public IEnumerator DOTween_Update() => MeasureHelper.RunUpdate(new DOTweenFloatPropertyBenchmark(64000, validate: true));

        [UnityTest, Performance]
        public IEnumerator LeanTween_Startup() => MeasureHelper.RunStartup(new LeanTweenFloatPropertyBenchmark(64000));

        [UnityTest, Performance]
        public IEnumerator LeanTween_Update() => MeasureHelper.RunUpdate(new LeanTweenFloatPropertyBenchmark(64000, validate: true));

        [UnityTest, Performance]
        public IEnumerator UnityTweens_Startup() => MeasureHelper.RunStartup(new UnityTweensFloatPropertyBenchmark(64000));

        [UnityTest, Performance]
        public IEnumerator UnityTweens_Update() => MeasureHelper.RunUpdate(new UnityTweensFloatPropertyBenchmark(64000, validate: true));
    }
}
