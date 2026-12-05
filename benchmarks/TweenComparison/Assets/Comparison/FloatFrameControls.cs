using System;
using System.Collections;
using NUnit.Framework;
using Unity.PerformanceTesting;
using UnityEngine;
using UnityEngine.LowLevel;
using UnityEngine.TestTools;

namespace TweenPerformance
{
    public sealed class FloatFrameControls
    {
        [SetUp]
        public void UncapFrames()
        {
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
        }

        [UnityTest, Performance]
        public IEnumerator EmptyPlayer()
        {
            yield return Measure.Frames().WarmupCount(3).MeasurementCount(600).Run();
        }

        [UnityTest, Performance]
        public IEnumerator EmptyWithoutMeatMotionRunners()
        {
            var original = PlayerLoop.GetCurrentPlayerLoop();
            var modified = original;
            modified.subSystemList = (PlayerLoopSystem[])original.subSystemList.Clone();
            int removed = 0;
            for (int i = 0; i < modified.subSystemList.Length; i++)
            {
                var children = modified.subSystemList[i].subSystemList;
                if (children == null) continue;
                var kept = Array.FindAll(children,
                    child => child.type?.DeclaringType != typeof(MeatMotion.MotionLoopRunners));
                modified.subSystemList[i].subSystemList = kept;
                removed += children.Length - kept.Length;
            }
            Assert.AreEqual(8, removed);
            try
            {
                PlayerLoop.SetPlayerLoop(modified);
                yield return Measure.Frames().WarmupCount(3).MeasurementCount(600).Run();
            }
            finally { PlayerLoop.SetPlayerLoop(original); }
        }

        [UnityTest, Performance]
        public IEnumerator DirectSetter64000()
        {
            var targets = TestClass.CreateArray(64000);
            var obj = new GameObject("Float frame control");
            var control = obj.AddComponent<FloatSetterControl>();
            control.Targets = targets;
            try
            {
                yield return Measure.Frames().WarmupCount(3).MeasurementCount(600).Run();
                Assert.Greater(control.Frames, 0);
                foreach (var target in targets) Assert.AreEqual((float)control.Frames, target.Value);
            }
            finally { UnityEngine.Object.Destroy(obj); }
        }
    }
}
