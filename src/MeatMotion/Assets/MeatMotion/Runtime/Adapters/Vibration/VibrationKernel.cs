using Unity.Burst;
using Unity.Mathematics;
using UnityEngine;

namespace MeatMotion.Adapters
{
    internal enum NoiseSource : byte { None, Random, Perlin }

    internal struct VibrationParameters
    {
        internal int Frequency;
        internal float Damping;
        internal NoiseSource Noise;
        internal Hash128 SeedHash;
        internal float3 Offsets;

        internal VibrationParameters(PunchOptions options) : this()
        {
            Frequency = options.Frequency;
            Damping = options.DampingRatio;
        }

        internal VibrationParameters(ShakeOptions options) : this()
        {
            Frequency = options.Frequency;
            Damping = options.DampingRatio;
            Noise = options.ShakeMode == ShakeMode.Random ? NoiseSource.Random : NoiseSource.Perlin;
            if (Noise == NoiseSource.Random) SeedHash = Vibration.SeedHash(options.RandomSeed);
            else Offsets = new float3(Vibration.Offset(options.RandomSeed, 0), Vibration.Offset(options.RandomSeed, 1),
                Vibration.Offset(options.RandomSeed, 2));
        }

        internal bool SameEnvelope(in VibrationParameters other) => Frequency == other.Frequency && Damping == other.Damping;
    }

    [BurstCompile]
    internal static unsafe class VibrationKernel
    {
        [BurstCompile(CompileSynchronously = true, FloatMode = FloatMode.Strict)]
        internal static void Sample([NoAlias] float* starts, [NoAlias] float* strengths, [NoAlias] float* output,
            [NoAlias] VibrationParameters* parameters, [NoAlias] PerlinCell* cells, [NoAlias] FloatCurve* curves, int count, int axes,
            double time, float progress, int sharedEnvelope)
        {
            bool shared = sharedEnvelope != 0 && curves == null;
            float amplitude = shared ? Vibration.Amplitude(progress, parameters[0].Frequency, parameters[0].Damping) : 0;
            for (int i = 0; i < count; i++)
            {
                ref var p = ref parameters[i];
                float t = curves == null ? progress : curves[i].Progress(time);
                float envelope = shared ? amplitude : Vibration.Amplitude(t, p.Frequency, p.Damping);
                float3 scales = envelope;
                if (envelope != 0f)
                {
                    if (p.Noise == NoiseSource.Random) scales *= Vibration.RandomNoise(p.SeedHash, time);
                    else if (p.Noise == NoiseSource.Perlin) scales *= cells[i].Sample(t * p.Frequency, p.Offsets, axes);
                }
                for (int axis = 0; axis < axes; axis++)
                {
                    int lane = i * axes + axis;
                    output[lane] = starts[lane] + strengths[lane] * scales[axis];
                }
            }
        }
    }
}
