using System;
using System.Collections;
using System.Linq;
using LitMotion;
using LitMotion.Adapters;
using UnityEngine;

namespace TweenPerformance
{
    public sealed class LitMotionFloatPropertyBenchmark : IBenchmark
    {
        public LitMotionFloatPropertyBenchmark(int count, bool validate = false)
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
            MotionDispatcher.EnsureStorageCapacity<float, NoOptions, FloatMotionAdapter>(count);
            yield break;
        }

        public void Run()
        {
            foreach (var target in targets)
            {
                LMotion.Create(0f, 10f, 100f).Bind(target, (x, target) => target.Value = x);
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