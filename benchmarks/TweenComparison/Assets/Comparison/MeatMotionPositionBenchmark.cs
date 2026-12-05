using System.Collections;
using MeatMotion;
using UnityEngine;

namespace TweenPerformance
{
    public sealed class MeatMotionPositionBenchmark : IBenchmark
    {
        readonly Transform[] targets;
        PositionBatchDriver driver;

        public MeatMotionPositionBenchmark(Transform[] targets) => this.targets = targets;

        public IEnumerator Setup()
        {
            driver = new GameObject("MeatMotion").AddComponent<PositionBatchDriver>();
            driver.Tweens = new LocalPositionTweens(targets.Length);
            yield break;
        }

        public void Run()
        {
            foreach (var target in targets)
                driver.Tweens.AddWorldPosition(target, Vector3.one, 100f, Easing.Linear);
        }

        public void TearDown() => Object.Destroy(driver.gameObject);
    }
}
