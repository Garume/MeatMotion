using System.Collections;
using DG.Tweening; // Extension methods such as Append and SetEase.
using NUnit.Framework;
using Unity.PerformanceTesting;
using UnityEngine;
using UnityEngine.TestTools;

namespace TweenPerformance
{
    public class VectorPropertyCases
    {
        sealed class Target { public Vector3 Value; }
        enum Library { MeatMotion, LitMotion, MyMotion, PrimeTween, DOTween, LeanTween, UnityTweens }

        [UnityTest, Performance] public IEnumerator MeatMotion_Update() => Run(Library.MeatMotion);
        [UnityTest, Performance] public IEnumerator LitMotion_Update() => Run(Library.LitMotion);
        [UnityTest, Performance] public IEnumerator MyMotion_Update() => Run(Library.MyMotion);
        [UnityTest, Performance] public IEnumerator PrimeTween_Update() => Run(Library.PrimeTween);
        [UnityTest, Performance] public IEnumerator MeatMotion_Varied() => Run(Library.MeatMotion, true);
        [UnityTest, Performance] public IEnumerator LitMotion_Varied() => Run(Library.LitMotion, true);
        [UnityTest, Performance] public IEnumerator MyMotion_Varied() => Run(Library.MyMotion, true);
        [UnityTest, Performance] public IEnumerator PrimeTween_Varied() => Run(Library.PrimeTween, true);
        [UnityTest, Performance] public IEnumerator DOTween_Update() => Run(Library.DOTween);
        [UnityTest, Performance] public IEnumerator LeanTween_Update() => Run(Library.LeanTween);
        [UnityTest, Performance] public IEnumerator UnityTweens_Update() => Run(Library.UnityTweens);
        [UnityTest, Performance] public IEnumerator DOTween_Varied() => Run(Library.DOTween, true);
        [UnityTest, Performance] public IEnumerator LeanTween_Varied() => Run(Library.LeanTween, true);
        [UnityTest, Performance] public IEnumerator UnityTweens_Varied() => Run(Library.UnityTweens, true);

        static Vector3 Start(int i) => new Vector3(0, i % 37 - 18, i % 23);
        static Vector3 End(int i) => new Vector3(1, 29 - i % 19, i % 11 - 20);

        static IEnumerator Run(Library library, bool varied = false)
        {
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
            var targets = new Target[64000];
            switch (library)
            {
                case Library.MeatMotion:
                    MeatMotion.MotionDispatcher.EnsureStorageCapacity<Vector3, MeatMotion.NoOptions, MeatMotion.Adapters.Vector3MotionAdapter>(targets.Length);
                    break;
                case Library.MyMotion: MyMotion.MotionDispatcher.EnsureStorageCapacity(targets.Length); break;
                case Library.PrimeTween: PrimeTween.PrimeTweenConfig.SetTweensCapacity(targets.Length); break;
                case Library.DOTween: ExtraLibraries.InitDOTween(targets.Length); break;
                case Library.LeanTween: ExtraLibraries.InitLeanTween(targets.Length); break;
                case Library.LitMotion:
                    LitMotion.MotionDispatcher.EnsureStorageCapacity<Vector3, LitMotion.NoOptions, LitMotion.Adapters.Vector3MotionAdapter>(targets.Length);
                    break;
            }
            // LeanTween and Unity Tweens attach value tweens to a GameObject.
            var owner = new GameObject("Vector3 tweens");
            try
            {
                for (int i = 0; i < targets.Length; i++)
                {
                    var target = targets[i] = new Target();
                    var from = Start(i);
                    var to = End(i);
                    float seconds = varied ? 100 + i % 13 : 100;
                    bool quad = varied && i % 2 != 0;
                    switch (library)
                    {
                        case Library.MeatMotion:
                            MeatMotion.MMotion.Create(from, to, seconds).WithEase(quad ? MeatMotion.Easing.OutQuad : MeatMotion.Easing.Linear)
                                .Bind(target, (v, t) => t.Value = v);
                            break;
                        case Library.LitMotion:
                            LitMotion.LMotion.Create(from, to, seconds).WithEase(quad ? LitMotion.Ease.OutQuad : LitMotion.Ease.Linear)
                                .Bind(target, (v, t) => t.Value = v);
                            break;
                        case Library.MyMotion:
                            MyMotion.MMotion.Create(from, to, seconds).WithEase(quad ? MyMotion.Ease.OutQuad : MyMotion.Ease.Linear)
                                .Bind(target, (v, t) => t.Value = v);
                            break;
                        case Library.PrimeTween:
                            PrimeTween.Tween.Custom(target, from, to, seconds, (t, v) => t.Value = v, quad ? PrimeTween.Ease.OutQuad : PrimeTween.Ease.Linear);
                            break;
                        case Library.DOTween:
                            target.Value = from;
                            DG.Tweening.DOTween.To(() => target.Value, v => target.Value = v, to, seconds)
                                .SetEase(quad ? DG.Tweening.Ease.OutQuad : DG.Tweening.Ease.Linear);
                            break;
                        case Library.LeanTween:
                            LeanTween.value(owner, v => target.Value = v, from, to, seconds)
                                .setEase(quad ? LeanTweenType.easeOutQuad : LeanTweenType.linear);
                            break;
                        case Library.UnityTweens:
                            Tweens.TweenExtension.AddTween(owner, new Tweens.Vector3Tween { from = from, to = to, duration = seconds,
                                easeType = quad ? Tweens.EaseType.QuadOut : Tweens.EaseType.Linear, onUpdate = (_, v) => target.Value = v });
                            break;
                    }
                }
                yield return Measure.Frames().WarmupCount(3).MeasurementCount(600).Run();
                float progress = targets[0].Value.x;
                Assert.That(progress, Is.GreaterThan(0).And.LessThan(1));
                for (int i = 0; i < targets.Length; i++)
                {
                    float t = varied ? progress * 100 / (100 + i % 13) : progress;
                    if (varied && i % 2 != 0) t *= 2 - t;
                    var expected = Vector3.LerpUnclamped(Start(i), End(i), t);
                    if ((targets[i].Value - expected).sqrMagnitude > 1e-9f || !float.IsFinite(targets[i].Value.sqrMagnitude))
                        Assert.Fail($"Vector3 target {i}: {targets[i].Value} vs {expected}");
                }
            }
            finally
            {
                switch (library)
                {
                    case Library.MeatMotion: MeatMotion.MotionWorld.Default.CancelAll(); break;
                    case Library.LitMotion: LitMotion.MotionDispatcher.Clear(); break;
                    case Library.MyMotion: MyMotion.MotionDispatcher.Clear(); break;
                    case Library.PrimeTween: PrimeTween.Tween.StopAll(); break;
                    case Library.DOTween: ExtraLibraries.ClearDOTween(); break;
                    case Library.LeanTween: ExtraLibraries.ClearLeanTween(); break;
                    case Library.UnityTweens: ExtraLibraries.ClearUnityTweens(); break;
                }
                Object.Destroy(owner);
            }
        }
    }
}
