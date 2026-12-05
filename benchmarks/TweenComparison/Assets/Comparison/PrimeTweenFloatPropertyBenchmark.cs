using System;
using System.Linq;
using UnityEngine;
using PrimeTween;
using System.Collections;

namespace TweenPerformance
{
    public sealed class PrimeTweenFloatPropertyBenchmark : IBenchmark
    {
        public PrimeTweenFloatPropertyBenchmark(int count, bool validate = false)
        {
            this.count = count;
            this.validate = validate;
            targets = TestClass.CreateArray(count);
        }

        readonly int count;
        readonly bool validate;
        readonly TestClass[] targets;

        public void Run()
        {
            foreach (var target in targets)
            {
                Tween.Custom(target, 0f, 10f, 100f, (obj, x) => obj.Value = x);
            }
        }

        public IEnumerator Setup()
        {
            PrimeTweenConfig.SetTweensCapacity(count);
            yield break;
        }

        public void TearDown()
        {
            if (validate)
                foreach (var target in targets) NUnit.Framework.Assert.Greater(target.Value, 0f);
            Tween.StopAll();

        }
    }

}