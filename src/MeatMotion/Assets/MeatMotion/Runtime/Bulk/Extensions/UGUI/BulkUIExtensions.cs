using System;
using UnityEngine;
using UnityEngine.UI;

namespace MeatMotion.Bulk.Extensions
{
    // Adapted from LitMotion (MIT). See Runtime/Bulk/LICENSE-LitMotion.md.
    public static class BulkUIExtensions
    {
        public static MotionHandle BindToColor<TOptions, TAdapter>(this MotionBuilder<Color, TOptions, TAdapter> builder, Graphic graphic)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<Color, TOptions>
        {
            if (graphic is null) throw new ArgumentNullException(nameof(graphic));
            return builder.Bind(graphic, static (x, target) => { target.color = x; });
        }

        public static MotionHandle BindToAlpha<TOptions, TAdapter>(this MotionBuilder<float, TOptions, TAdapter> builder, CanvasGroup canvasGroup)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<float, TOptions>
        {
            if (canvasGroup is null) throw new ArgumentNullException(nameof(canvasGroup));
            return builder.Bind(canvasGroup, static (x, target) => { target.alpha = x; });
        }
    }
}
