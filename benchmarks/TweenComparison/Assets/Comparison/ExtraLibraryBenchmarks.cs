using System.Collections;
using System.Collections.Generic;
using DG.Tweening;
using Tweens;
using UnityEngine;

namespace TweenPerformance
{
    // DOTween, LeanTween and Unity Tweens, written as their documentation shows: a getter and setter
    // pair for DOTween, an update callback for LeanTween, and a tween object added to a GameObject
    // for Unity Tweens. Every library is told to ease linearly, like the others in this project.
    public static class ExtraLibraries
    {
        static bool dotween;

        public static void InitDOTween(int tweeners, int sequences = 0)
        {
            DOTween.Init().SetCapacity(tweeners + 1, sequences);
            DOTween.defaultEaseType = Ease.Linear;
            dotween = true;
        }

        public static void ClearDOTween()
        {
            if (!dotween) return;
            DOTween.Clear(true);
            dotween = false;
        }

        public static void InitLeanTween(int tweens)
        {
            // LeanTween keeps the capacity of its first initialization until reset.
            LeanTween.reset();
            LeanTween.init(tweens);
        }

        public static void ClearLeanTween()
        {
            LeanTween.cancelAll();
            LeanTween.reset();
        }

        // Unity Tweens removes a cancelled tween with List.Remove, which takes minutes for 64,000.
        // Ending a test drops the engine's list instead; no tween callback is registered here.
        public static void ClearUnityTweens()
        {
            var engine = typeof(FloatTween).Assembly.GetType("Tweens.Core.TweenEngine");
            var field = engine.GetField("instances", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            ((IList)field.GetValue(null)).Clear();
        }
    }

    public sealed class DOTweenFloatPropertyBenchmark : IBenchmark
    {
        public DOTweenFloatPropertyBenchmark(int count, bool validate = false)
        {
            this.validate = validate;
            targets = TestClass.CreateArray(count);
        }

        readonly bool validate;
        readonly TestClass[] targets;

        public IEnumerator Setup()
        {
            ExtraLibraries.InitDOTween(targets.Length);
            yield break;
        }

        public void Run()
        {
            foreach (var target in targets)
                DOTween.To(() => target.Value, x => target.Value = x, 10f, 100f);
        }

        public void TearDown()
        {
            if (validate)
                foreach (var target in targets) NUnit.Framework.Assert.Greater(target.Value, 0f);
            ExtraLibraries.ClearDOTween();
        }
    }

    public sealed class LeanTweenFloatPropertyBenchmark : IBenchmark
    {
        public LeanTweenFloatPropertyBenchmark(int count, bool validate = false)
        {
            this.validate = validate;
            targets = TestClass.CreateArray(count);
        }

        readonly bool validate;
        readonly TestClass[] targets;

        public IEnumerator Setup()
        {
            ExtraLibraries.InitLeanTween(targets.Length);
            yield break;
        }

        public void Run()
        {
            foreach (var target in targets)
                LeanTween.value(0f, 10f, 100f).setOnUpdate(x => target.Value = x);
        }

        public void TearDown()
        {
            if (validate)
                foreach (var target in targets) NUnit.Framework.Assert.Greater(target.Value, 0f);
            ExtraLibraries.ClearLeanTween();
        }
    }

    public sealed class UnityTweensFloatPropertyBenchmark : IBenchmark
    {
        public UnityTweensFloatPropertyBenchmark(int count, bool validate = false)
        {
            this.validate = validate;
            targets = TestClass.CreateArray(count);
        }

        readonly bool validate;
        readonly TestClass[] targets;
        GameObject owner;

        public IEnumerator Setup()
        {
            owner = new GameObject("UnityTweens targets");
            yield break;
        }

        public void Run()
        {
            foreach (var target in targets)
                owner.AddTween(new FloatTween { from = 0f, to = 10f, duration = 100f, onUpdate = (_, x) => target.Value = x });
        }

        public void TearDown()
        {
            if (validate)
                foreach (var target in targets) NUnit.Framework.Assert.Greater(target.Value, 0f);
            ExtraLibraries.ClearUnityTweens();
            Object.Destroy(owner);
        }
    }

    public sealed class DOTweenPositionBenchmark : IBenchmark
    {
        public DOTweenPositionBenchmark(Transform[] transforms) => this.transforms = transforms;
        readonly Transform[] transforms;

        public IEnumerator Setup()
        {
            ExtraLibraries.InitDOTween(transforms.Length);
            yield break;
        }

        public void Run()
        {
            foreach (var transform in transforms) transform.DOMove(Vector3.one, 100f);
        }

        public void TearDown() => ExtraLibraries.ClearDOTween();
    }

    public sealed class LeanTweenPositionBenchmark : IBenchmark
    {
        public LeanTweenPositionBenchmark(Transform[] transforms) => this.transforms = transforms;
        readonly Transform[] transforms;

        public IEnumerator Setup()
        {
            ExtraLibraries.InitLeanTween(transforms.Length);
            yield break;
        }

        public void Run()
        {
            foreach (var transform in transforms) LeanTween.move(transform.gameObject, Vector3.one, 100f);
        }

        public void TearDown() => ExtraLibraries.ClearLeanTween();
    }

    public sealed class UnityTweensPositionBenchmark : IBenchmark
    {
        public UnityTweensPositionBenchmark(Transform[] transforms) => this.transforms = transforms;
        readonly Transform[] transforms;

        public IEnumerator Setup() { yield break; }

        public void Run()
        {
            foreach (var transform in transforms)
                transform.gameObject.AddTween(new PositionTween { to = Vector3.one, duration = 100f });
        }

        public void TearDown() => ExtraLibraries.ClearUnityTweens();
    }
}
