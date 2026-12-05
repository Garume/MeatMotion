using System;
using DG.Tweening;
using NUnit.Framework;
using Unity.Collections;
using Unity.PerformanceTesting;
using UnityEngine;
using UnityEngine.Rendering;
using LitCurve = LitMotion.Collections.NativeAnimationCurve;

namespace TweenPerformance
{
    // Libraries measured by the manually ticked workloads besides MeatMotion, LitMotion and MyMotion.
    // Only DOTween has a public manual clock: PrimeTween's needs the PRIME_TWEEN_EXPERIMENTAL define,
    // LeanTween advances at most once per rendered frame and Unity Tweens reads Time.deltaTime.
    public enum OtherLibrary { DOTween }

    // The DOTween side of each manually ticked workload, written the way DOTween's documentation
    // shows: virtual tweens with a setter, tweens set to UpdateType.Manual and DOTween.ManualUpdate.
    // Counts, steps, sample groups and checks match the cases of the other libraries.
    internal static class DOTweenCases
    {
        static void Init(int tweeners, int sequences = 0)
        {
            ExtraLibraries.InitDOTween(tweeners, sequences);
            DOTween.defaultUpdateType = UpdateType.Manual;
        }

        static void Clear()
        {
            DOTween.defaultUpdateType = UpdateType.Normal;
            ExtraLibraries.ClearDOTween();
        }

        static void Tick(double step) => DOTween.ManualUpdate((float)step, (float)step);

        // Same timing as ManualTiming.Measure.
        static double Measure(double step, string name)
        {
            double time = 0;
            Unity.PerformanceTesting.Measure.Method(() => { Tick(step); time += step; })
                .SampleGroup(new SampleGroup(name, SampleUnit.Millisecond))
                .WarmupCount(16).MeasurementCount(25).IterationsPerMeasurement(8).Run();
            return time;
        }

        sealed class Churned
        {
            internal float Value;
            internal int Created;
        }

        internal static void ReplaceOnePercent(int stride)
        {
            const int count = 64000, replacements = 640;
            var targets = new Churned[count];
            var tweens = new Tween[count];
            int cursor = 0, ticks = 0;
            void Schedule(int i, bool replace)
            {
                var target = targets[i];
                target.Created = ticks;
                if (replace) tweens[i].Kill();
                tweens[i] = DOTween.To(v => target.Value = v, 0f, 1f, 128);
            }
            void Frame()
            {
                for (int n = 0; n < replacements; n++)
                {
                    Schedule(cursor, true);
                    cursor = (cursor + stride) % count;
                }
                Tick(1d / 128);
                ticks++;
            }
            try
            {
                Init(count + replacements);
                for (int i = 0; i < count; i++) { targets[i] = new Churned(); Schedule(i, false); }
                Tick(1d / 128); ticks++;
                Tick(1d / 128); ticks++;
                Unity.PerformanceTesting.Measure.Method(Frame).SampleGroup(new SampleGroup("640 replace and 64000 update", SampleUnit.Millisecond))
                    .WarmupCount(5).MeasurementCount(25).IterationsPerMeasurement(1).Run();
                for (int i = 0; i < count; i++)
                    Assert.AreEqual((ticks - targets[i].Created) / 16384f, targets[i].Value, $"slot {i}");
            }
            finally { Clear(); }
        }

        internal static void BoundWeighted64000(AnimationCurve source)
        {
            var targets = TestClass.CreateArray(64000);
            try
            {
                Init(targets.Length);
                foreach (var target in targets)
                    DOTween.To(v => target.Value = v, 0f, 1f, 8).SetEase(source);
                double time = Measure(1d / 128, "Bound weighted curve");
                using var reference = new LitCurve(source, Allocator.Temp);
                float expected = reference.Evaluate((float)(time / 8));
                float error = 0;
                foreach (var target in targets) error = Mathf.Max(error, Mathf.Abs(expected - target.Value));
                Assert.Less(error, .00008f);
            }
            finally { Clear(); }
        }

        internal static void SpriteAlpha1024()
        {
            var root = new GameObject("sprite-bindings");
            var targets = new SpriteRenderer[1024];
            try
            {
                Init(targets.Length);
                for (int i = 0; i < targets.Length; i++)
                {
                    var child = new GameObject();
                    child.transform.SetParent(root.transform, false);
                    var renderer = targets[i] = child.AddComponent<SpriteRenderer>();
                    renderer.color = new Color(.25f, .5f, .75f, 0);
                    // What DOTween's DOFade module method does, without the module assembly.
                    DOTween.ToAlpha(() => renderer.color, c => renderer.color = c, 1f, 8);
                }
                double time = Measure(1d / 128, "SpriteRenderer alpha");
                foreach (var renderer in targets)
                    Assert.AreEqual(new Color(.25f, .5f, .75f, (float)(time / 8)), renderer.color);
            }
            finally
            {
                Clear();
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        internal static void VolumeWeights1024()
        {
            var root = new GameObject("volume weights");
            root.SetActive(false);
            var volumes = new Volume[1024];
            try
            {
                Init(volumes.Length);
                for (int i = 0; i < volumes.Length; i++)
                {
                    var child = new GameObject();
                    child.transform.SetParent(root.transform, false);
                    var volume = volumes[i] = child.AddComponent<Volume>();
                    DOTween.To(w => volume.weight = w, 0f, 1f, 8);
                }
                double time = Measure(1d / 128, "Volume weight");
                foreach (var volume in volumes) Assert.AreEqual((float)(time / 8), volume.weight);
            }
            finally
            {
                Clear();
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        // DOTween delays only the first loop of a tween, so the delay before every loop is an interval
        // at the start of a looping sequence. In a yoyo the interval then plays at the turning point.
        internal static void DelayedYoyo64000()
        {
            const int count = 64000;
            const double step = 1d / 64;
            var targets = TestClass.CreateArray(count);
            try
            {
                Init(count, count);
                foreach (var target in targets)
                    DOTween.Sequence().AppendInterval(0.125f)
                        .Append(DOTween.To(v => target.Value = v, 0f, 1f, 1).SetEase(Ease.OutQuad))
                        .SetLoops(-1, LoopType.Yoyo);
                int ticks = 0;
                Unity.PerformanceTesting.Measure.Method(() => { Tick(step); ticks++; })
                    .SampleGroup(new SampleGroup("Update", SampleUnit.Millisecond))
                    .WarmupCount(16).MeasurementCount(25).IterationsPerMeasurement(8).Run();
                double time = ticks * step;
                double position = (Math.Floor(time / 2.25) + 1) * 2.25 + 0.625;
                Tick(position - time);
                foreach (var target in targets) Assert.That(target.Value, Is.EqualTo(0.75f).Within(1e-5));
            }
            finally { Clear(); }
        }
    }
}
