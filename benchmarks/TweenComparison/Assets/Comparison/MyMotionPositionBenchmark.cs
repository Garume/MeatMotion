using System.Collections;
using UnityEngine;
using MyMotion;

using MyMotion.Extensions;

namespace TweenPerformance
{
    public class MyMotionPositionBenchmark : IBenchmark
    {
        public MyMotionPositionBenchmark(Transform[] transforms)
        {
            this.transforms = transforms;
        }

        readonly Transform[] transforms;

        public IEnumerator Setup()
        {
            MotionDispatcher.EnsureStorageCapacity(transforms.Length);
            yield break;
        }

        public void TearDown()
        {
            MotionDispatcher.Clear();
        }

        public void Run()
        {
            foreach (var transform in transforms)
            {
                MMotion.Create(Vector3.zero, Vector3.one, 100f).BindToPosition(transform);
            }
        }
    }
}