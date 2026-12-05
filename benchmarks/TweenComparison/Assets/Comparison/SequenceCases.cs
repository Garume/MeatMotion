using System.Collections;
using DG.Tweening; // Extension methods such as Append and SetEase.
using NUnit.Framework;
using Unity.PerformanceTesting;
using UnityEngine;
using UnityEngine.TestTools;

namespace TweenPerformance
{
    // Additional workload, separate from the upstream float and position tests.
    public sealed class SequenceCases
    {
        const int Groups = 1024;
        TestClass[] targets;
        [SetUp] public void Setup()
        {
            targets = TestClass.CreateArray(Groups * 4);
            Application.targetFrameRate = -1;
            QualitySettings.vSyncCount = 0;
        }

        IEnumerator MeasureTimeline()
        {
            yield return Measure.Frames().WarmupCount(3).MeasurementCount(600).Run();
            foreach (var t in targets) Assert.Greater(t.Value, 0f);
        }

        [TearDown]
        public void Cleanup()
        {
            MeatMotion.MotionWorld.Default.CancelAll();
            LitMotion.MotionDispatcher.Clear();
            MyMotion.MotionDispatcher.Clear();
            PrimeTween.Tween.StopAll();
            ExtraLibraries.ClearDOTween();
        }

        [UnityTest, Performance]
        public IEnumerator MeatMotion_Update()
        {
            for (int i = 0; i < targets.Length; i += 4)
            {
                MeatMotion.MSequence.Create()
                    .Append(MeatMotion.MMotion.Create(0f, 1f, 0.05f).Bind(targets[i], (x, t) => t.Value = x))
                    .Join(MeatMotion.MMotion.Create(0f, 1f, 0.05f).Bind(targets[i + 1], (x, t) => t.Value = x))
                    .AppendInterval(0.025f)
                    .Append(MeatMotion.MMotion.Create(0f, 1f, 100f).Bind(targets[i + 2], (x, t) => t.Value = x))
                    .Insert(0.025f, MeatMotion.MMotion.Create(0f, 1f, 100f).Bind(targets[i + 3], (x, t) => t.Value = x))
                    .Run();
            }
            yield return MeasureTimeline();
        }

        [UnityTest, Performance]
        public IEnumerator LitMotion_Update()
        {
            for (int i = 0; i < targets.Length; i += 4)
            {
                LitMotion.LSequence.Create()
                    .Append(LitMotion.LMotion.Create(0f, 1f, 0.05f).Bind(targets[i], (x, t) => t.Value = x))
                    .Join(LitMotion.LMotion.Create(0f, 1f, 0.05f).Bind(targets[i + 1], (x, t) => t.Value = x))
                    .AppendInterval(0.025f)
                    .Append(LitMotion.LMotion.Create(0f, 1f, 100f).Bind(targets[i + 2], (x, t) => t.Value = x))
                    .Insert(0.025f, LitMotion.LMotion.Create(0f, 1f, 100f).Bind(targets[i + 3], (x, t) => t.Value = x))
                    .Run();
            }
            yield return MeasureTimeline();
        }

        [UnityTest, Performance]
        public IEnumerator MyMotion_Update()
        {
            for (int i = 0; i < targets.Length; i += 4)
            {
                MyMotion.MSequence.Create()
                    .Append(MyMotion.MMotion.Create(0f, 1f, 0.05f).Bind(targets[i], (x, t) => t.Value = x))
                    .Join(MyMotion.MMotion.Create(0f, 1f, 0.05f).Bind(targets[i + 1], (x, t) => t.Value = x))
                    .AppendInterval(0.025f)
                    .Append(MyMotion.MMotion.Create(0f, 1f, 100f).Bind(targets[i + 2], (x, t) => t.Value = x))
                    .Insert(0.025f, MyMotion.MMotion.Create(0f, 1f, 100f).Bind(targets[i + 3], (x, t) => t.Value = x))
                    .Run();
            }
            yield return MeasureTimeline();
        }

        [UnityTest, Performance]
        public IEnumerator PrimeTween_Update()
        {
            PrimeTween.PrimeTweenConfig.SetTweensCapacity(Groups * 6);
            for (int i = 0; i < targets.Length; i += 4)
                PrimeTween.Sequence.Create()
                    .Chain(Clip(targets[i], 0.05f))
                    .Group(Clip(targets[i + 1], 0.05f))
                    .ChainDelay(0.025f)
                    .Chain(Clip(targets[i + 2], 100f))
                    .Insert(0.025f, Clip(targets[i + 3], 100f));
            yield return MeasureTimeline();
        }

        // LeanTween and Unity Tweens have no sequence that can insert a child at a given time.
        [UnityTest, Performance]
        public IEnumerator DOTween_Update()
        {
            ExtraLibraries.InitDOTween(targets.Length, Groups);
            for (int i = 0; i < targets.Length; i += 4)
                DG.Tweening.DOTween.Sequence()
                    .Append(DOClip(targets[i], 0.05f))
                    .Join(DOClip(targets[i + 1], 0.05f))
                    .AppendInterval(0.025f)
                    .Append(DOClip(targets[i + 2], 100f))
                    .Insert(0.025f, DOClip(targets[i + 3], 100f));
            yield return MeasureTimeline();
        }

        static DG.Tweening.Tween DOClip(TestClass target, float seconds) =>
            DG.Tweening.DOTween.To(() => target.Value, x => target.Value = x, 1f, seconds);

        static PrimeTween.Tween Clip(TestClass target, float seconds) =>
            PrimeTween.Tween.Custom(target, 0f, 1f, seconds, (t, x) => t.Value = x, PrimeTween.Ease.Linear);
    }
}
