using System;

namespace MeatMotion.Bulk
{
    /// <summary>
    /// Generate a typed Play method on a top-level partial struct for one writable field or property.
    /// </summary>
    [AttributeUsage(AttributeTargets.Struct, AllowMultiple = false, Inherited = false)]
    public sealed class GenerateTweenAttribute : Attribute
    {
        /// <summary>Class whose instances receive values.</summary>
        public Type TargetType { get; }

        /// <summary>Field or property assigned by the generated writer.</summary>
        public string MemberName { get; }

        public GenerateTweenAttribute(Type targetType, string memberName)
        {
            TargetType = targetType;
            MemberName = memberName;
        }
    }

    /// <summary>Timing of a generated property tween. Durations and delays are in seconds.</summary>
    public readonly struct TweenTiming
    {
        public readonly float Duration;
        public readonly Ease Ease;
        public readonly float Delay;
        public readonly int Loops;
        public readonly LoopType LoopType;
        public readonly DelayType DelayType;
        public readonly bool SkipValuesDuringDelay;
        public readonly bool ImmediateBind;

        /// <summary>
        /// Use a negative loop count for continuous playback. By default the first value
        /// is assigned during Play, then updates are skipped while waiting out a delay.
        /// </summary>
        public TweenTiming(float duration, Ease ease = Ease.Linear, float delay = 0f, int loops = 1,
            LoopType loopType = LoopType.Restart, DelayType delayType = DelayType.FirstLoop,
            bool skipValuesDuringDelay = true, bool immediateBind = true)
        {
            if (ease == Ease.CustomAnimationCurve)
                throw new ArgumentException("Use LMotion.Create(...).WithEase(curve) for an AnimationCurve.", nameof(ease));

            Duration = duration;
            Ease = ease;
            Delay = delay;
            Loops = loops;
            LoopType = loopType;
            DelayType = delayType;
            SkipValuesDuringDelay = skipValuesDuringDelay;
            ImmediateBind = immediateBind;
        }
    }
}
