using System;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace MeatMotion
{
    public enum Easing
    {
        // Keep the numeric values of the original two curves for serialized users.
        Linear, OutQuad, InQuad, InOutQuad, InCubic, OutCubic, InOutCubic,
        InQuart, OutQuart, InOutQuart, InQuint, OutQuint, InOutQuint,
        InSine, OutSine, InOutSine, InExpo, OutExpo, InOutExpo,
        InCirc, OutCirc, InOutCirc, InBack, OutBack, InOutBack,
        InElastic, OutElastic, InOutElastic, InBounce, OutBounce, InOutBounce,
        CustomAnimationCurve
    }

    public static partial class EaseUtility
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal static void CheckBuiltin(Easing ease)
        {
            if ((uint)ease >= (uint)Easing.CustomAnimationCurve) ThrowBuiltin();
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        static void ThrowBuiltin() => throw new ArgumentOutOfRangeException("ease");

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float Evaluate(float t, Easing ease)
        {
            if (ease == Easing.Linear) return t;
            if (ease == Easing.OutQuad) return t * (2f - t);
            return EvaluateOther(t, ease);
        }

        static float EvaluateOther(float t, Easing ease)
        {
            float u = 1f - t;
            bool first = t < 0.5f;
            float x = 2f * (first ? t : u);
            switch (ease)
            {
                case Easing.InQuad: return t * t;
                case Easing.InOutQuad: return Mirror(x * x, first);
                case Easing.InCubic: return Cube(t);
                case Easing.OutCubic: return 1f - Cube(u);
                case Easing.InOutCubic: return Mirror(Cube(x), first);
                case Easing.InQuart: return Fourth(t);
                case Easing.OutQuart: return 1f - Fourth(u);
                case Easing.InOutQuart: return Mirror(Fourth(x), first);
                case Easing.InQuint: return Fourth(t) * t;
                case Easing.OutQuint: return 1f - Fourth(u) * u;
                case Easing.InOutQuint: return Mirror(Fourth(x) * x, first);
                case Easing.InSine: return 1f - Mathf.Cos(t * (Mathf.PI * 0.5f));
                case Easing.OutSine: return Mathf.Sin(t * (Mathf.PI * 0.5f));
                case Easing.InOutSine: return (1f - Mathf.Cos(t * Mathf.PI)) * 0.5f;
                case Easing.InCirc: return 1f - Mathf.Sqrt(1f - t * t);
                case Easing.OutCirc: return Mathf.Sqrt(1f - u * u);
                case Easing.InOutCirc: return Mirror(1f - Mathf.Sqrt(1f - x * x), first);
                case Easing.InExpo: return Expo(t);
                case Easing.OutExpo: return 1f - Expo(u);
                case Easing.InOutExpo: return Mirror(Expo(x), first);
                case Easing.InBack: return Back(t, 1.70158f);
                case Easing.OutBack: return 1f - Back(u, 1.70158f);
                case Easing.InOutBack: return Mirror(Back(x, 1.70158f * 1.525f), first);
                case Easing.InElastic: return Elastic(t, 0.3f);
                case Easing.OutElastic: return 1f - Elastic(u, 0.3f);
                case Easing.InOutElastic: return Mirror(Elastic(x, 0.45f), first);
                case Easing.InBounce: return 1f - Bounce(u);
                case Easing.OutBounce: return Bounce(t);
                case Easing.InOutBounce: return Mirror(1f - Bounce(1f - x), first);
                default: return t;
            }
        }

        static float Mirror(float value, bool first) => first ? value * 0.5f : 1f - value * 0.5f;
        static float Cube(float x) => x * x * x;
        static float Fourth(float x) => (x * x) * (x * x);
        static float Expo(float x) => x == 0f ? 0f : Mathf.Pow(2f, (x - 1f) * 10f);
        static float Back(float x, float overshoot) => x * x * ((overshoot + 1f) * x - overshoot);
        static float Elastic(float x, float period)
        {
            if (x == 0f || x == 1f) return x;
            return Expo(x) * Mathf.Cos((x - 1f) * (2f * Mathf.PI / period));
        }

        static float Bounce(float t)
        {
            float x = 2.75f * t;
            if (x < 1f) return x * x;
            if (x < 2f) { x -= 1.5f; return x * x + 0.75f; }
            if (x < 2.5f) { x -= 2.25f; return x * x + 0.9375f; }
            x -= 2.625f;
            return x * x + 0.984375f;
        }
    }
}
