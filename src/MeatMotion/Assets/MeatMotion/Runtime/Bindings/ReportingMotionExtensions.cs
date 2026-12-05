using System;
using UnityEngine;

namespace MeatMotion.Extensions
{
    internal static class MotionTextFormat
    {
        internal static string Format<T>(string pattern, T value)
        {
#if MEATMOTION_ZSTRING
            return Cysharp.Text.ZString.Format(pattern, value);
#else
            return string.Format(pattern, value);
#endif
        }
    }

    public static class ProgressMotionExtensions
    {
        public static MotionHandle BindToProgress(this FloatMotionBuilder builder, IProgress<float> progress)
            => builder.AsMotionBuilder().BindToProgress(progress);

        public static MotionHandle BindToProgress<TValue, TOptions, TAdapter>(this MotionBuilder<TValue, TOptions, TAdapter> builder, IProgress<TValue> progress)
            where TValue : unmanaged
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<TValue, TOptions>
            => builder.Bind(progress ?? throw new ArgumentNullException(nameof(progress)), static (v, target) => target.Report(v));
    }

    public static class LoggerMotionExtensions
    {
        public static MotionHandle BindToUnityLogger(this FloatMotionBuilder builder)
            => builder.AsMotionBuilder().BindToUnityLogger();

        public static MotionHandle BindToUnityLogger<TValue, TOptions, TAdapter>(this MotionBuilder<TValue, TOptions, TAdapter> builder)
            where TValue : unmanaged
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<TValue, TOptions>
            => builder.Bind(static v => Debug.unityLogger.Log(v));

        public static MotionHandle BindToUnityLogger(this FloatMotionBuilder builder, string format)
            => builder.AsMotionBuilder().BindToUnityLogger(format);

        public static MotionHandle BindToUnityLogger<TValue, TOptions, TAdapter>(this MotionBuilder<TValue, TOptions, TAdapter> builder, string format)
            where TValue : unmanaged
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<TValue, TOptions>
            => builder.Bind(format, static (v, pattern) => Debug.unityLogger.Log(MotionTextFormat.Format(pattern, v)));

        public static MotionHandle BindToUnityLogger(this FloatMotionBuilder builder, ILogger logger)
            => builder.AsMotionBuilder().BindToUnityLogger(logger);

        public static MotionHandle BindToUnityLogger<TValue, TOptions, TAdapter>(this MotionBuilder<TValue, TOptions, TAdapter> builder, ILogger logger)
            where TValue : unmanaged
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<TValue, TOptions>
            => builder.Bind(logger ?? throw new ArgumentNullException(nameof(logger)), static (v, target) => target.Log(v));

        public static MotionHandle BindToUnityLogger(this FloatMotionBuilder builder, ILogger logger, string format)
            => builder.AsMotionBuilder().BindToUnityLogger(logger, format);

        public static MotionHandle BindToUnityLogger<TValue, TOptions, TAdapter>(this MotionBuilder<TValue, TOptions, TAdapter> builder, ILogger logger, string format)
            where TValue : unmanaged
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<TValue, TOptions>
            => builder.Bind(logger ?? throw new ArgumentNullException(nameof(logger)), format,
                static (v, target, pattern) => target.Log(MotionTextFormat.Format(pattern, v)));
    }
}
