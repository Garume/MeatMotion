using System.Collections;
using System.Collections.Generic;
using MeatMotion;
using NUnit.Framework;

namespace TweenPerformance
{
    public sealed class MeatMotionFloatPropertyBenchmark : IBenchmark
    {
        readonly TestClass[] targets;
        readonly bool validate;
        public IReadOnlyList<TestClass> Targets => targets;

        public MeatMotionFloatPropertyBenchmark(int count, bool validate = false)
        {
            targets = TestClass.CreateArray(count);
            this.validate = validate;
        }

        public IEnumerator Setup()
        {
            MotionDispatcher.EnsureStorageCapacity<float, NoOptions, MeatMotion.Adapters.FloatMotionAdapter>(targets.Length);
            yield break;
        }

        public void Run()
        {
            foreach (var target in targets)
                MMotion.Create(0f, 10f, 100f).Bind(target, (value, obj) => obj.Value = value);
        }

        public void TearDown()
        {
            MotionDispatcher.Clear();
            if (validate)
                foreach (var target in targets) Assert.Greater(target.Value, 0f);
        }
    }
}
