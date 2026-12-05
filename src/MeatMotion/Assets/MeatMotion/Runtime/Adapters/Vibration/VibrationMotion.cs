using System;
using MeatMotion.Adapters;
using Unity.Mathematics;
using UnityEngine;

namespace MeatMotion
{
    public enum ShakeMode : byte { Random, PerlinNoise }

    [Serializable]
    public struct PunchOptions : IMotionOptions, IEquatable<PunchOptions>
    {
        public int Frequency;
        public float DampingRatio;
        public static PunchOptions Default => new PunchOptions { Frequency = 10, DampingRatio = 1 };
        public readonly bool Equals(PunchOptions other) => Frequency == other.Frequency && DampingRatio == other.DampingRatio;
        public override readonly bool Equals(object obj) => obj is PunchOptions other && Equals(other);
        public override readonly int GetHashCode() => HashCode.Combine(Frequency, DampingRatio);
    }

    [Serializable]
    public struct ShakeOptions : IMotionOptions, IEquatable<ShakeOptions>
    {
        public int Frequency;
        public float DampingRatio;
        public uint RandomSeed;
        public ShakeMode ShakeMode;
        public static ShakeOptions Default => new ShakeOptions { Frequency = 10, DampingRatio = 1, ShakeMode = ShakeMode.PerlinNoise };
        public readonly bool Equals(ShakeOptions other) =>
            ShakeMode == other.ShakeMode && Frequency == other.Frequency &&
            DampingRatio == other.DampingRatio && RandomSeed == other.RandomSeed;
        public override readonly bool Equals(object obj) => obj is ShakeOptions other && Equals(other);
        public override readonly int GetHashCode() => HashCode.Combine(ShakeMode, Frequency, DampingRatio, RandomSeed);
    }

    public static partial class MMotion
    {
        public static class Punch
        {
            public static MotionBuilder<float, PunchOptions, FloatPunchMotionAdapter> Create(float startValue, float strength, float duration)
                => MMotion.Create<float, PunchOptions, FloatPunchMotionAdapter>(startValue, strength, duration).WithOptions(PunchOptions.Default);

            public static MotionBuilder<Vector2, PunchOptions, Vector2PunchMotionAdapter> Create(Vector2 startValue, Vector2 strength, float duration)
                => MMotion.Create<Vector2, PunchOptions, Vector2PunchMotionAdapter>(startValue, strength, duration).WithOptions(PunchOptions.Default);

            public static MotionBuilder<Vector3, PunchOptions, Vector3PunchMotionAdapter> Create(Vector3 startValue, Vector3 strength, float duration)
                => MMotion.Create<Vector3, PunchOptions, Vector3PunchMotionAdapter>(startValue, strength, duration).WithOptions(PunchOptions.Default);
        }

        public static class Shake
        {
            public static MotionBuilder<float, ShakeOptions, FloatShakeMotionAdapter> Create(float startValue, float strength, float duration)
                => MMotion.Create<float, ShakeOptions, FloatShakeMotionAdapter>(startValue, strength, duration).WithOptions(ShakeOptions.Default);

            public static MotionBuilder<Vector2, ShakeOptions, Vector2ShakeMotionAdapter> Create(Vector2 startValue, Vector2 strength, float duration)
                => MMotion.Create<Vector2, ShakeOptions, Vector2ShakeMotionAdapter>(startValue, strength, duration).WithOptions(ShakeOptions.Default);

            public static MotionBuilder<Vector3, ShakeOptions, Vector3ShakeMotionAdapter> Create(Vector3 startValue, Vector3 strength, float duration)
                => MMotion.Create<Vector3, ShakeOptions, Vector3ShakeMotionAdapter>(startValue, strength, duration).WithOptions(ShakeOptions.Default);
        }
    }

    public static partial class MotionBuilderExtensions
    {
        public static MotionBuilder<TValue, PunchOptions, TAdapter> WithFrequency<TValue, TAdapter>(
            this MotionBuilder<TValue, PunchOptions, TAdapter> builder, int frequency)
            where TValue : unmanaged
            where TAdapter : unmanaged, IMotionAdapter<TValue, PunchOptions>
        {
            var options = builder.Options;
            options.Frequency = frequency;
            return builder.WithOptions(options);
        }

        public static MotionBuilder<TValue, PunchOptions, TAdapter> WithDampingRatio<TValue, TAdapter>(
            this MotionBuilder<TValue, PunchOptions, TAdapter> builder, float dampingRatio)
            where TValue : unmanaged
            where TAdapter : unmanaged, IMotionAdapter<TValue, PunchOptions>
        {
            var options = builder.Options;
            options.DampingRatio = dampingRatio;
            return builder.WithOptions(options);
        }

        public static MotionBuilder<TValue, ShakeOptions, TAdapter> WithFrequency<TValue, TAdapter>(
            this MotionBuilder<TValue, ShakeOptions, TAdapter> builder, int frequency)
            where TValue : unmanaged
            where TAdapter : unmanaged, IMotionAdapter<TValue, ShakeOptions>
        {
            var options = builder.Options;
            options.Frequency = frequency;
            return builder.WithOptions(options);
        }

        public static MotionBuilder<TValue, ShakeOptions, TAdapter> WithDampingRatio<TValue, TAdapter>(
            this MotionBuilder<TValue, ShakeOptions, TAdapter> builder, float dampingRatio)
            where TValue : unmanaged
            where TAdapter : unmanaged, IMotionAdapter<TValue, ShakeOptions>
        {
            var options = builder.Options;
            options.DampingRatio = dampingRatio;
            return builder.WithOptions(options);
        }

        public static MotionBuilder<TValue, ShakeOptions, TAdapter> WithRandomSeed<TValue, TAdapter>(
            this MotionBuilder<TValue, ShakeOptions, TAdapter> builder, uint seed)
            where TValue : unmanaged
            where TAdapter : unmanaged, IMotionAdapter<TValue, ShakeOptions>
        {
            var options = builder.Options;
            options.RandomSeed = seed;
            return builder.WithOptions(options);
        }

        public static MotionBuilder<TValue, ShakeOptions, TAdapter> WithShakeMode<TValue, TAdapter>(
            this MotionBuilder<TValue, ShakeOptions, TAdapter> builder, ShakeMode shakeMode)
            where TValue : unmanaged
            where TAdapter : unmanaged, IMotionAdapter<TValue, ShakeOptions>
        {
            var options = builder.Options;
            options.ShakeMode = shakeMode;
            return builder.WithOptions(options);
        }
    }
}

namespace MeatMotion.Adapters
{
    internal interface IVibrationAdapter { }

    internal static class Vibration
    {
        internal static float Amplitude(float progress, int frequency, float damping)
        {
            if (progress == 0f || progress == 1f) return 0f;
            float phase = math.PI * (frequency * progress - 0.5f);
            return math.cos(phase) * math.exp(-(frequency * damping / (2f * math.PI)) * progress);
        }

        internal static float3 Noise(in ShakeOptions options, in MotionEvaluationContext context, int axes)
        {
            if (options.ShakeMode == ShakeMode.Random)
            {
                return RandomNoise(SeedHash(options.RandomSeed), context.Time);
            }
            float phase = context.Progress * options.Frequency;
            var sample = new float3();
            for (int axis = 0; axis < axes; axis++)
            {
                sample[axis] = noise.cnoise(new float2(phase, Offset(options.RandomSeed, axis)));
            }
            return sample;
        }

        internal static float Offset(uint seed, int axis) => (math.hash(new uint2(seed, (uint)axis)) & 0xffffu) * (1f / 256f);

        internal static Hash128 SeedHash(uint seed)
        {
            var hash = new Hash128();
            hash.Append(ref seed);
            return hash;
        }

        internal static float3 RandomNoise(Hash128 hash, double time)
        {
            hash.Append(ref time);
            return new Unity.Mathematics.Random((uint)hash.GetHashCode()).NextFloat3(-1f, 1f);
        }
    }

    public readonly struct FloatPunchMotionAdapter : IMotionAdapter<float, PunchOptions>, IProgressOnlyAdapter, IVibrationAdapter
    {
        public float Evaluate(ref float startValue, ref float endValue, ref PunchOptions options, in MotionEvaluationContext context)
        {
            float amplitude = Vibration.Amplitude(context.Progress, options.Frequency, options.DampingRatio);
            return startValue + endValue * amplitude;
        }
    }

    public readonly struct Vector2PunchMotionAdapter : IMotionAdapter<Vector2, PunchOptions>, IProgressOnlyAdapter, IVibrationAdapter
    {
        public Vector2 Evaluate(ref Vector2 startValue, ref Vector2 endValue, ref PunchOptions options, in MotionEvaluationContext context)
        {
            float amplitude = Vibration.Amplitude(context.Progress, options.Frequency, options.DampingRatio);
            return startValue + endValue * amplitude;
        }
    }

    public readonly struct Vector3PunchMotionAdapter : IMotionAdapter<Vector3, PunchOptions>, IProgressOnlyAdapter, IVibrationAdapter
    {
        public Vector3 Evaluate(ref Vector3 startValue, ref Vector3 endValue, ref PunchOptions options, in MotionEvaluationContext context)
        {
            float amplitude = Vibration.Amplitude(context.Progress, options.Frequency, options.DampingRatio);
            return startValue + endValue * amplitude;
        }
    }

    public readonly struct FloatShakeMotionAdapter : IMotionAdapter<float, ShakeOptions>, IVibrationAdapter
    {
        public float Evaluate(ref float startValue, ref float endValue, ref ShakeOptions options, in MotionEvaluationContext context)
        {
            float amplitude = Vibration.Amplitude(context.Progress, options.Frequency, options.DampingRatio);
            if (amplitude == 0) return startValue;
            var noise = Vibration.Noise(in options, in context, 1);
            return startValue + endValue * noise.x * amplitude;
        }
    }

    public readonly struct Vector2ShakeMotionAdapter : IMotionAdapter<Vector2, ShakeOptions>, IVibrationAdapter
    {
        public Vector2 Evaluate(ref Vector2 startValue, ref Vector2 endValue, ref ShakeOptions options, in MotionEvaluationContext context)
        {
            float amplitude = Vibration.Amplitude(context.Progress, options.Frequency, options.DampingRatio);
            if (amplitude == 0) return startValue;
            var noise = Vibration.Noise(in options, in context, 2);
            return startValue + Vector2.Scale(endValue, new Vector2(noise.x, noise.y)) * amplitude;
        }
    }

    public readonly struct Vector3ShakeMotionAdapter : IMotionAdapter<Vector3, ShakeOptions>, IVibrationAdapter
    {
        public Vector3 Evaluate(ref Vector3 startValue, ref Vector3 endValue, ref ShakeOptions options, in MotionEvaluationContext context)
        {
            float amplitude = Vibration.Amplitude(context.Progress, options.Frequency, options.DampingRatio);
            if (amplitude == 0) return startValue;
            var noise = Vibration.Noise(in options, in context, 3);
            return startValue + Vector3.Scale(endValue, new Vector3(noise.x, noise.y, noise.z)) * amplitude;
        }
    }
}
