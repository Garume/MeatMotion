using System;

namespace MeatMotion
{
    public interface IMotionOptions { }

    [Serializable]
    public readonly struct NoOptions : IMotionOptions, IEquatable<NoOptions>
    {
        public bool Equals(NoOptions other) => true;
        public override bool Equals(object obj) => obj is NoOptions;
        public override int GetHashCode() => 0;
    }

    public struct MotionEvaluationContext
    {
        public float Progress;
        public double Time;
    }

    public interface IMotionAdapter<TValue, TOptions>
        where TValue : unmanaged
        where TOptions : unmanaged, IMotionOptions
    {
        TValue Evaluate(ref TValue startValue, ref TValue endValue, ref TOptions options, in MotionEvaluationContext context);
    }
}
