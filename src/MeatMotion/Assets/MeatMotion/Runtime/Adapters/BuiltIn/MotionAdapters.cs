using System;
using UnityEngine;

namespace MeatMotion.Adapters
{
    internal interface IProgressOnlyAdapter { }
    // Value consists exclusively of independent float components with linear interpolation.
    internal interface IFloatComponents : IProgressOnlyAdapter { }

    internal static class IntegerInterpolation
    {
        internal static double Round(double value, RoundingMode mode)
        {
            switch (mode)
            {
                case RoundingMode.ToZero: return Math.Truncate(value);
                case RoundingMode.AwayFromZero: return value < 0 ? Math.Floor(value) : Math.Ceiling(value);
                case RoundingMode.ToNegativeInfinity: return Math.Floor(value);
                case RoundingMode.ToPositiveInfinity: return Math.Ceiling(value);
                default: return Math.Round(value); // Rounds midpoints to even.
            }
        }
    }

    public readonly struct FloatMotionAdapter : IMotionAdapter<float, NoOptions>, IFloatComponents
    {
        public float Evaluate(ref float startValue, ref float endValue, ref NoOptions options, in MotionEvaluationContext context)
            => startValue + (endValue - startValue) * context.Progress;
    }

    public readonly struct DoubleMotionAdapter : IMotionAdapter<double, NoOptions>, IProgressOnlyAdapter
    {
        public double Evaluate(ref double startValue, ref double endValue, ref NoOptions options, in MotionEvaluationContext context)
            => startValue + (endValue - startValue) * context.Progress;
    }

    public readonly struct IntMotionAdapter : IMotionAdapter<int, IntegerOptions>, IProgressOnlyAdapter
    {
        public int Evaluate(ref int startValue, ref int endValue, ref IntegerOptions options, in MotionEvaluationContext context)
        {
            float a = startValue, b = endValue;
            return (int)IntegerInterpolation.Round(a + (b - a) * context.Progress, options.RoundingMode);
        }
    }

    public readonly struct LongMotionAdapter : IMotionAdapter<long, IntegerOptions>, IProgressOnlyAdapter
    {
        public long Evaluate(ref long startValue, ref long endValue, ref IntegerOptions options, in MotionEvaluationContext context)
        {
            double a = startValue, b = endValue;
            return (long)IntegerInterpolation.Round(a + (b - a) * context.Progress, options.RoundingMode);
        }
    }

    public readonly struct Vector2MotionAdapter : IMotionAdapter<Vector2, NoOptions>, IFloatComponents
    {
        public Vector2 Evaluate(ref Vector2 startValue, ref Vector2 endValue, ref NoOptions options, in MotionEvaluationContext context)
            => Vector2.LerpUnclamped(startValue, endValue, context.Progress);
    }

    public readonly struct Vector3MotionAdapter : IMotionAdapter<Vector3, NoOptions>, IFloatComponents
    {
        public Vector3 Evaluate(ref Vector3 startValue, ref Vector3 endValue, ref NoOptions options, in MotionEvaluationContext context)
            => Vector3.LerpUnclamped(startValue, endValue, context.Progress);
    }

    public readonly struct Vector4MotionAdapter : IMotionAdapter<Vector4, NoOptions>, IFloatComponents
    {
        public Vector4 Evaluate(ref Vector4 startValue, ref Vector4 endValue, ref NoOptions options, in MotionEvaluationContext context)
            => Vector4.LerpUnclamped(startValue, endValue, context.Progress);
    }

    public readonly struct QuaternionMotionAdapter : IMotionAdapter<Quaternion, NoOptions>, IProgressOnlyAdapter
    {
        public Quaternion Evaluate(ref Quaternion startValue, ref Quaternion endValue, ref NoOptions options, in MotionEvaluationContext context)
            => Quaternion.LerpUnclamped(startValue, endValue, context.Progress);
    }

    public readonly struct ColorMotionAdapter : IMotionAdapter<Color, NoOptions>, IFloatComponents
    {
        public Color Evaluate(ref Color startValue, ref Color endValue, ref NoOptions options, in MotionEvaluationContext context)
            => Color.LerpUnclamped(startValue, endValue, context.Progress);
    }

    public readonly struct RectMotionAdapter : IMotionAdapter<Rect, NoOptions>, IFloatComponents
    {
        public Rect Evaluate(ref Rect startValue, ref Rect endValue, ref NoOptions options, in MotionEvaluationContext context)
        {
            Vector2 position = Vector2.LerpUnclamped(startValue.position, endValue.position, context.Progress);
            Vector2 size = Vector2.LerpUnclamped(startValue.size, endValue.size, context.Progress);
            return new Rect(position, size);
        }
    }
}
