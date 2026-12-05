using MeatMotion.Adapters;
using UnityEngine;

namespace MeatMotion
{
    public static partial class MMotion
    {
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        public static FloatMotionBuilder Create(float from, float to, float duration)
            => new FloatMotionBuilder(from, to, duration);

        public static MotionBuilder<double, NoOptions, DoubleMotionAdapter> Create(double from, double to, float duration)
            => new MotionBuilder<double, NoOptions, DoubleMotionAdapter>(from, to, duration);

        public static MotionBuilder<int, IntegerOptions, IntMotionAdapter> Create(int from, int to, float duration)
            => new MotionBuilder<int, IntegerOptions, IntMotionAdapter>(from, to, duration);

        public static MotionBuilder<long, IntegerOptions, LongMotionAdapter> Create(long from, long to, float duration)
            => new MotionBuilder<long, IntegerOptions, LongMotionAdapter>(from, to, duration);

        public static MotionBuilder<Vector2, NoOptions, Vector2MotionAdapter> Create(Vector2 from, Vector2 to, float duration)
            => new MotionBuilder<Vector2, NoOptions, Vector2MotionAdapter>(from, to, duration);

        public static MotionBuilder<Vector3, NoOptions, Vector3MotionAdapter> Create(Vector3 from, Vector3 to, float duration)
            => new MotionBuilder<Vector3, NoOptions, Vector3MotionAdapter>(from, to, duration);

        public static MotionBuilder<Vector4, NoOptions, Vector4MotionAdapter> Create(Vector4 from, Vector4 to, float duration)
            => new MotionBuilder<Vector4, NoOptions, Vector4MotionAdapter>(from, to, duration);

        public static MotionBuilder<Quaternion, NoOptions, QuaternionMotionAdapter> Create(Quaternion from, Quaternion to, float duration)
            => new MotionBuilder<Quaternion, NoOptions, QuaternionMotionAdapter>(from, to, duration);

        public static MotionBuilder<Color, NoOptions, ColorMotionAdapter> Create(Color from, Color to, float duration)
            => new MotionBuilder<Color, NoOptions, ColorMotionAdapter>(from, to, duration);

        public static MotionBuilder<Rect, NoOptions, RectMotionAdapter> Create(Rect from, Rect to, float duration)
            => new MotionBuilder<Rect, NoOptions, RectMotionAdapter>(from, to, duration);

        public static MotionBuilder<TValue, TOptions, TAdapter> Create<TValue, TOptions, TAdapter>(in TValue from, in TValue to, float duration)
            where TValue : unmanaged
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<TValue, TOptions>
            => new MotionBuilder<TValue, TOptions, TAdapter>(from, to, duration);
    }
}
