using System;
using Unity.Collections;
using MeatMotion.Adapters;

namespace MeatMotion
{
    public enum ScrambleMode : byte { None, Uppercase, Lowercase, Numerals, All, Custom }

    [Serializable]
    public struct StringOptions : IMotionOptions, IEquatable<StringOptions>
    {
        public ScrambleMode ScrambleMode;
        public bool RichTextEnabled;
        public FixedString64Bytes CustomScrambleChars;
        public uint RandomSeed;

        public readonly bool Equals(StringOptions other) =>
            ScrambleMode == other.ScrambleMode && RichTextEnabled == other.RichTextEnabled &&
            CustomScrambleChars.Equals(other.CustomScrambleChars) && RandomSeed == other.RandomSeed;
        public override readonly bool Equals(object obj) => obj is StringOptions other && Equals(other);
        public override readonly int GetHashCode() => HashCode.Combine(ScrambleMode, RichTextEnabled, CustomScrambleChars, RandomSeed);
    }

    public static partial class MMotion
    {
        public static class String
        {
            public static MotionBuilder<FixedString32Bytes, StringOptions, FixedString32BytesMotionAdapter> Create32Bytes(
                in FixedString32Bytes from, in FixedString32Bytes to, float duration)
                => Create<FixedString32Bytes, StringOptions, FixedString32BytesMotionAdapter>(from, to, duration);

            public static MotionBuilder<FixedString64Bytes, StringOptions, FixedString64BytesMotionAdapter> Create64Bytes(
                in FixedString64Bytes from, in FixedString64Bytes to, float duration)
                => Create<FixedString64Bytes, StringOptions, FixedString64BytesMotionAdapter>(from, to, duration);

            public static MotionBuilder<FixedString128Bytes, StringOptions, FixedString128BytesMotionAdapter> Create128Bytes(
                in FixedString128Bytes from, in FixedString128Bytes to, float duration)
                => Create<FixedString128Bytes, StringOptions, FixedString128BytesMotionAdapter>(from, to, duration);

            public static MotionBuilder<FixedString512Bytes, StringOptions, FixedString512BytesMotionAdapter> Create512Bytes(
                in FixedString512Bytes from, in FixedString512Bytes to, float duration)
                => Create<FixedString512Bytes, StringOptions, FixedString512BytesMotionAdapter>(from, to, duration);

            public static MotionBuilder<FixedString4096Bytes, StringOptions, FixedString4096BytesMotionAdapter> Create4096Bytes(
                in FixedString4096Bytes from, in FixedString4096Bytes to, float duration)
                => Create<FixedString4096Bytes, StringOptions, FixedString4096BytesMotionAdapter>(from, to, duration);
        }
    }

    public static partial class MotionBuilderExtensions
    {
        public static MotionBuilder<TValue, StringOptions, TAdapter> WithRichText<TValue, TAdapter>(
            this MotionBuilder<TValue, StringOptions, TAdapter> builder, bool richTextEnabled = true)
            where TValue : unmanaged where TAdapter : unmanaged, IMotionAdapter<TValue, StringOptions>
        {
            var options = builder.Options;
            options.RichTextEnabled = richTextEnabled;
            return builder.WithOptions(options);
        }

        public static MotionBuilder<TValue, StringOptions, TAdapter> WithScrambleChars<TValue, TAdapter>(
            this MotionBuilder<TValue, StringOptions, TAdapter> builder, ScrambleMode scrambleMode)
            where TValue : unmanaged where TAdapter : unmanaged, IMotionAdapter<TValue, StringOptions>
        {
            var options = builder.Options;
            if (scrambleMode == ScrambleMode.Custom) throw new ArgumentException("Supply a custom alphabet.", nameof(scrambleMode));
            options.ScrambleMode = scrambleMode;
            return builder.WithOptions(options);
        }

        public static MotionBuilder<TValue, StringOptions, TAdapter> WithScrambleChars<TValue, TAdapter>(
            this MotionBuilder<TValue, StringOptions, TAdapter> builder, FixedString64Bytes customScrambleChars)
            where TValue : unmanaged where TAdapter : unmanaged, IMotionAdapter<TValue, StringOptions>
        {
            var options = builder.Options;
            options.ScrambleMode = ScrambleMode.Custom;
            options.CustomScrambleChars = customScrambleChars;
            return builder.WithOptions(options);
        }

        public static MotionBuilder<TValue, StringOptions, TAdapter> WithRandomSeed<TValue, TAdapter>(
            this MotionBuilder<TValue, StringOptions, TAdapter> builder, uint seed)
            where TValue : unmanaged where TAdapter : unmanaged, IMotionAdapter<TValue, StringOptions>
        {
            var options = builder.Options;
            options.RandomSeed = seed;
            return builder.WithOptions(options);
        }
    }
}

namespace MeatMotion.Adapters
{
    internal interface IFixedStringAdapter { }
    public readonly struct FixedString32BytesMotionAdapter : IMotionAdapter<FixedString32Bytes, StringOptions>, IFixedStringAdapter
    {
        public FixedString32Bytes Evaluate(ref FixedString32Bytes startValue, ref FixedString32Bytes endValue, ref StringOptions options, in MotionEvaluationContext context)
            => StringInterpolation.Evaluate(ref startValue, ref endValue, ref options, in context);
    }

    public readonly struct FixedString64BytesMotionAdapter : IMotionAdapter<FixedString64Bytes, StringOptions>, IFixedStringAdapter
    {
        public FixedString64Bytes Evaluate(ref FixedString64Bytes startValue, ref FixedString64Bytes endValue, ref StringOptions options, in MotionEvaluationContext context)
            => StringInterpolation.Evaluate(ref startValue, ref endValue, ref options, in context);
    }

    public readonly struct FixedString128BytesMotionAdapter : IMotionAdapter<FixedString128Bytes, StringOptions>, IFixedStringAdapter
    {
        public FixedString128Bytes Evaluate(ref FixedString128Bytes startValue, ref FixedString128Bytes endValue, ref StringOptions options, in MotionEvaluationContext context)
            => StringInterpolation.Evaluate(ref startValue, ref endValue, ref options, in context);
    }

    public readonly struct FixedString512BytesMotionAdapter : IMotionAdapter<FixedString512Bytes, StringOptions>, IFixedStringAdapter
    {
        public FixedString512Bytes Evaluate(ref FixedString512Bytes startValue, ref FixedString512Bytes endValue, ref StringOptions options, in MotionEvaluationContext context)
            => StringInterpolation.Evaluate(ref startValue, ref endValue, ref options, in context);
    }

    public readonly struct FixedString4096BytesMotionAdapter : IMotionAdapter<FixedString4096Bytes, StringOptions>, IFixedStringAdapter
    {
        public FixedString4096Bytes Evaluate(ref FixedString4096Bytes startValue, ref FixedString4096Bytes endValue, ref StringOptions options, in MotionEvaluationContext context)
            => StringInterpolation.Evaluate(ref startValue, ref endValue, ref options, in context);
    }
}
