using System;
using System.Collections;
using System.Linq;
using MyMotion;

using UnityEngine;

namespace TweenPerformance
{
    public sealed class MyMotionFloatPropertyBenchmark : IBenchmark
    {
        public MyMotionFloatPropertyBenchmark(int count, bool validate = false)
        {
            this.count = count;
            this.validate = validate;
            targets = TestClass.CreateArray(count);
        }

        readonly int count;
        readonly bool validate;
        readonly TestClass[] targets;

        public IEnumerator Setup()
        {
            MotionDispatcher.EnsureStorageCapacity(count);
            yield break;
        }

        public void Run()
        {
            foreach (var target in targets)
            {
                MMotion.Create(0f, 10f, 100f).Bind(target, (x, target) => target.Value = x);
            }
        }

        public void TearDown()
        {
            if (validate)
                foreach (var target in targets) NUnit.Framework.Assert.Greater(target.Value, 0f);
            MotionDispatcher.Clear();
        }
    }
}