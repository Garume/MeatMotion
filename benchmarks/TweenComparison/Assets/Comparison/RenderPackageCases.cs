using MeatMotion;
using MeatMotion.Extensions;
using NUnit.Framework;
using Unity.PerformanceTesting;
using UnityEngine;
using UnityEngine.Rendering;

namespace TweenPerformance
{
    public sealed class RenderPackageCases
    {
        [TestCase(OtherLibrary.DOTween), Performance]
        public void VolumeWeights1024(OtherLibrary library) => DOTweenCases.VolumeWeights1024();

        [TestCase(ManualLibrary.MeatMotion), TestCase(ManualLibrary.LitMotion), TestCase(ManualLibrary.MyMotion), Performance]
        public void VolumeWeights1024(ManualLibrary library)
        {
            var ours = new ManualMotionDispatcher();
            var lit = new LitMotion.ManualMotionDispatcher();
            using var my = new MyMotion.ManualMotionDispatcher();
            var root = new GameObject("volume weights");
            root.SetActive(false);
            var volumes = new Volume[1024];
            try
            {
                for (int i = 0; i < volumes.Length; i++)
                {
                    var child = new GameObject();
                    child.transform.SetParent(root.transform, false);
                    var volume = volumes[i] = child.AddComponent<Volume>();
                    switch (library)
                    {
                        case ManualLibrary.MeatMotion:
                            MMotion.Create(0f, 1f, 8).WithScheduler(ours.Scheduler).BindToWeight(volume);
                            break;
                        case ManualLibrary.LitMotion:
                            LitMotion.Extensions.LitMotionVolumeExtensions.BindToWeight(LitMotion.LMotion.Create(0f, 1f, 8).WithScheduler(lit.Scheduler), volume);
                            break;
                        default:
                            MyMotion.Extensions.MotionVolumeExtensions.BindToWeight(MyMotion.MMotion.Create(0f, 1f, 8).WithScheduler(my.Scheduler), volume);
                            break;
                    }
                }
                double time = ManualTiming.Measure(library, ours, lit, my, 1d / 128, "Volume weight");
                foreach (var volume in volumes) Assert.AreEqual((float)(time / 8), volume.weight);
            }
            finally
            {
                ours.Reset(); lit.Reset();
                Object.DestroyImmediate(root);
            }
        }
    }
}
