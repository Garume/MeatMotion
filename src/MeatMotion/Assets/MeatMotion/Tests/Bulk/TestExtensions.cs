using System;
using UnityEngine;

namespace MeatMotion.Bulk.Tests.Runtime
{
    // The two LitMotion.Extensions binders LitMotion's runtime tests use (LitMotionLoggerExtensions and
    // LitMotionProgressExtensions at LitMotion 61a1992, MIT; see Runtime/Bulk/LICENSE-LitMotion.md). The bulk
    // fork has no extensions assembly.
    internal static class TestExtensions
    {
        public static MotionHandle BindToUnityLogger<TValue, TOptions, TAdapter>(this MotionBuilder<TValue, TOptions, TAdapter> builder)
            where TValue : unmanaged
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<TValue, TOptions>
        {
            return builder.Bind(static x => Debug.unityLogger.Log(x));
        }

        public static MotionHandle BindToProgress<TValue, TOptions, TAdapter>(this MotionBuilder<TValue, TOptions, TAdapter> builder, IProgress<TValue> progress)
            where TValue : unmanaged
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<TValue, TOptions>
        {
            if (progress == null) throw new ArgumentNullException(nameof(progress));
            return builder.Bind(progress, static (x, progress) => progress.Report(x));
        }
    }
}
