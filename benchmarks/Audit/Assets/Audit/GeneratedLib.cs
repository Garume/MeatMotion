using System;
using MeatMotion.Bulk;
using UnityEngine;
using UnityEngine.UI;

namespace Audit
{
    [GenerateTween(typeof(Target), nameof(Target.Value))]
    internal partial struct ValueTween { }

    [GenerateTween(typeof(VTarget), nameof(VTarget.V))]
    internal partial struct PointTween { }

    [GenerateTween(typeof(VTarget), nameof(VTarget.C))]
    internal partial struct SwatchTween { }

    [GenerateTween(typeof(MixTarget), nameof(MixTarget.F))]
    internal readonly partial struct FloatTween { }

    [GenerateTween(typeof(MixTarget), nameof(MixTarget.Second))]
    internal readonly partial struct SecondTween { }

    [GenerateTween(typeof(MixTarget), nameof(MixTarget.V2))]
    internal readonly partial struct Vector2Tween { }

    [GenerateTween(typeof(MixTarget), nameof(MixTarget.V3))]
    internal readonly partial struct Vector3Tween { }

    [GenerateTween(typeof(MixTarget), nameof(MixTarget.V4))]
    internal readonly partial struct Vector4Tween { }

    [GenerateTween(typeof(MixTarget), nameof(MixTarget.C))]
    internal readonly partial struct ColorTween { }

    [GenerateTween(typeof(MixTarget), nameof(MixTarget.Q))]
    internal readonly partial struct QuaternionTween { }

    [GenerateTween(typeof(Transform), nameof(Transform.position))]
    internal partial struct WorldTween { }

    [GenerateTween(typeof(Transform), nameof(Transform.localScale))]
    internal partial struct ScaleTween { }

    [GenerateTween(typeof(RectTransform), nameof(RectTransform.anchoredPosition))]
    internal partial struct LayoutTween { }

    [GenerateTween(typeof(CanvasGroup), nameof(CanvasGroup.alpha))]
    internal partial struct FadeTween { }

    [GenerateTween(typeof(Image), nameof(Image.color))]
    internal partial struct TintTween { }

    // Opt-in comparison. Inherit the same clocks, handle operations and storage
    // as ForkLib. The only difference is how a property is selected and registered.
    internal sealed class GeneratedLib : ForkLib
    {
        public override void Mix(int slot, MixTarget t, in MixSpec s)
        {
            var timing = new TweenTiming(s.Duration, MixEases[s.Ease], s.Delay > 0 ? s.Delay : 0f, s.Loops,
                s.Loops == 1 ? LoopType.Restart : (LoopType)s.LoopType, skipValuesDuringDelay: s.Delay > 0);
            var scheduler = Loop ? null : Sched;
            handles[slot] = s.Type switch
            {
                0 => FloatTween.Play(t, s.From.x, s.To.x, in timing, scheduler),
                1 => Vector2Tween.Play(t, (Vector2)s.From, (Vector2)s.To, in timing, scheduler),
                2 => Vector3Tween.Play(t, (Vector3)s.From, (Vector3)s.To, in timing, scheduler),
                3 => Vector4Tween.Play(t, s.From, s.To, in timing, scheduler),
                4 => ColorTween.Play(t, (Color)s.From, (Color)s.To, in timing, scheduler),
                5 => QuaternionTween.Play(t, new Quaternion(s.From.x, s.From.y, s.From.z, s.From.w),
                    new Quaternion(s.To.x, s.To.y, s.To.z, s.To.w), in timing, scheduler),
                _ => throw new ArgumentOutOfRangeException(nameof(s))
            };
        }

        public override void MixComplete(int slot, MixTarget target, in MixSpec s, Action completed)
        {
            var timing = new TweenTiming(s.Duration, MixEases[s.Ease], s.Delay, skipValuesDuringDelay: s.Delay > 0);
            handles[slot] = FloatTween.Play(target, s.From.x, s.To.x, in timing, Loop ? null : Sched, completed);
        }

        public override void MixSecond(int slot, MixTarget target, in MixSpec s, bool bind)
        {
            if (bind)
            {
                base.MixSecond(slot, target, in s, true);
                return;
            }
            var timing = new TweenTiming(s.Duration, MixEases[s.Ease], s.Delay > 0 ? s.Delay : 0f, s.Loops,
                s.Loops == 1 ? LoopType.Restart : (LoopType)s.LoopType, skipValuesDuringDelay: s.Delay > 0);
            handles[slot] = SecondTween.Play(target, s.From.x, s.To.x, in timing, Loop ? null : Sched);
        }

        static TweenTiming StandardTiming(float duration, int ease, float delay, bool yoyo)
            => new TweenTiming(duration, Eases[ease], delay > 0 ? delay : 0f,
                yoyo ? -1 : 1, yoyo ? LoopType.Yoyo : LoopType.Restart, skipValuesDuringDelay: delay > 0);

        public override void Float(int slot, Target target, float duration, int ease, float delay, bool yoyo)
        {
            var timing = StandardTiming(duration, ease, delay, yoyo);
            handles[slot] = ValueTween.Play(target, 0f, 1f, in timing, Loop ? null : Sched);
        }

        public override void Vec3(int slot, VTarget target, float duration, int ease, float delay, bool yoyo)
        {
            var timing = StandardTiming(duration, ease, delay, yoyo);
            handles[slot] = PointTween.Play(target, From3, To3, in timing, Loop ? null : Sched);
        }

        public override void Col(int slot, VTarget target, float duration, int ease, float delay, bool yoyo)
        {
            var timing = StandardTiming(duration, ease, delay, yoyo);
            handles[slot] = SwatchTween.Play(target, FromC, ToC, in timing, Loop ? null : Sched);
        }

        public override void Vector(int slot, Transform target, float duration)
        {
            handles[slot] = WorldTween.Play(target, From3, To3, new TweenTiming(duration), Loop ? null : Sched);
        }

        public override void Pos(int slot, Transform target, float duration, int ease, float delay, bool yoyo)
        {
            var timing = StandardTiming(duration, ease, delay, yoyo);
            handles[slot] = WorldTween.Play(target, From3, To3, in timing, Loop ? null : Sched);
        }

        public override void UiFade(int slot, CanvasGroup group, float from, float to, float duration, int ease, Action onComplete)
        {
            var timing = new TweenTiming(duration, MixEases[ease]);
            handles[slot] = FadeTween.Play(group, from, to, in timing, Loop ? null : Sched, onComplete);
        }

        public override void UiMove(int slot, RectTransform rect, Vector2 from, Vector2 to, float duration, int ease, float delay, Action onDone)
        {
            var timing = new TweenTiming(duration, MixEases[ease], delay > 0 ? delay : 0f, skipValuesDuringDelay: delay > 0);
            var h = LayoutTween.Play(rect, from, to, in timing, Loop ? null : Sched);
            handles[slot] = h;
            AwaitThen(h, onDone);
        }

        public override void UiPulse(int slot, Component target, int kind, float duration, int ease, float delay)
        {
            var timing = new TweenTiming(duration, MixEases[ease], delay > 0 ? delay : 0f,
                -1, LoopType.Yoyo, skipValuesDuringDelay: delay > 0);
            var scheduler = Loop ? null : Sched;
            handles[slot] = kind == 0
                ? TintTween.Play((Image)target, PulseFrom, PulseTo, in timing, scheduler)
                : ScaleTween.Play((Transform)target, ScaleFrom, ScaleTo, in timing, scheduler);
        }

        public override void UiScreen(int slot, Component target, int kind, bool show, float duration, int ease)
        {
            var timing = new TweenTiming(duration, MixEases[ease]);
            var scheduler = Loop ? null : Sched;
            handles[slot] = kind switch
            {
                0 => FadeTween.Play((CanvasGroup)target, show ? 0f : 1f, show ? 1f : 0f, in timing, scheduler),
                1 => LayoutTween.Play((RectTransform)target, show ? ScreenHidden : ScreenShown,
                    show ? ScreenShown : ScreenHidden, in timing, scheduler),
                _ => ScaleTween.Play((Transform)target, show ? ScreenSmall : ScaleFrom,
                    show ? ScaleFrom : ScreenSmall, in timing, scheduler)
            };
        }
    }
}
