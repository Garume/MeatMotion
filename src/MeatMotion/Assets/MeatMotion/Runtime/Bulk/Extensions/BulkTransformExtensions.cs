using System;
using UnityEngine;

namespace MeatMotion.Bulk.Extensions
{
    // Adapted from LitMotion (MIT). See Runtime/Bulk/LICENSE-LitMotion.md.
    public static class BulkTransformExtensions
    {
        public static MotionHandle BindToPosition<TOptions, TAdapter>(this MotionBuilder<Vector3, TOptions, TAdapter> builder, Transform transform)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<Vector3, TOptions>
        {
            if (transform is null) throw new ArgumentNullException(nameof(transform));
            return builder.Bind(transform, static (x, t) => { t.position = x; });
        }

        public static MotionHandle BindToLocalScale<TOptions, TAdapter>(this MotionBuilder<Vector3, TOptions, TAdapter> builder, Transform transform)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<Vector3, TOptions>
        {
            if (transform is null) throw new ArgumentNullException(nameof(transform));
            return builder.Bind(transform, static (x, t) => { t.localScale = x; });
        }

        public static MotionHandle BindToAnchoredPosition<TOptions, TAdapter>(this MotionBuilder<Vector2, TOptions, TAdapter> builder, RectTransform rectTransform)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<Vector2, TOptions>
        {
            if (rectTransform is null) throw new ArgumentNullException(nameof(rectTransform));
            return builder.Bind(rectTransform, static (x, target) => { target.anchoredPosition = x; });
        }
    }
}
