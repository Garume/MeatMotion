using System;

namespace MeatMotion
{
    public static partial class MotionBuilderExtensions
    {
        public static MotionHandle Bind<TState>(this FloatMotionBuilder builder, TState state, Action<float, TState> action)
            where TState : struct
            => builder.AsMotionBuilder().BindValueState(state, action);

        public static MotionHandle Bind<TValue, TOptions, TAdapter, TState>(
            this MotionBuilder<TValue, TOptions, TAdapter> builder, TState state, Action<TValue, TState> action)
            where TValue : unmanaged
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<TValue, TOptions>
            where TState : struct
            => builder.BindValueState(state, action);

        public static MotionBuilder<TValue, IntegerOptions, TAdapter> WithRoundingMode<TValue, TAdapter>(
            this MotionBuilder<TValue, IntegerOptions, TAdapter> builder, RoundingMode roundingMode)
            where TValue : unmanaged
            where TAdapter : unmanaged, IMotionAdapter<TValue, IntegerOptions>
            => builder.WithOptions(new IntegerOptions { RoundingMode = roundingMode });
    }
}
