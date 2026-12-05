using UnityEngine;

namespace MeatMotion.Extensions
{
    public static partial class RectTransformMotionExtensions
    {
        public static MotionHandle BindToAnchoredPosition<TOptions, TAdapter>(this MotionBuilder<Vector2, TOptions, TAdapter> builder, RectTransform rectTransform)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<Vector2, TOptions>
            => builder.Bind(UIBinding.Require(rectTransform, nameof(rectTransform)), static (v, t) => t.anchoredPosition = v);

        public static MotionHandle BindToAnchoredPositionX(this FloatMotionBuilder builder, RectTransform rectTransform)
            => builder.AsMotionBuilder().BindToAnchoredPositionX(rectTransform);

        public static MotionHandle BindToAnchoredPositionX<TOptions, TAdapter>(this MotionBuilder<float, TOptions, TAdapter> builder, RectTransform rectTransform)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<float, TOptions>
            => builder.Bind(UIBinding.Require(rectTransform, nameof(rectTransform)), static (v, t) =>
            {
                var current = t.anchoredPosition;
                current.x = v;
                t.anchoredPosition = current;
            });

        public static MotionHandle BindToAnchoredPositionY(this FloatMotionBuilder builder, RectTransform rectTransform)
            => builder.AsMotionBuilder().BindToAnchoredPositionY(rectTransform);

        public static MotionHandle BindToAnchoredPositionY<TOptions, TAdapter>(this MotionBuilder<float, TOptions, TAdapter> builder, RectTransform rectTransform)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<float, TOptions>
            => builder.Bind(UIBinding.Require(rectTransform, nameof(rectTransform)), static (v, t) =>
            {
                var current = t.anchoredPosition;
                current.y = v;
                t.anchoredPosition = current;
            });

        public static MotionHandle BindToAnchoredPosition3D<TOptions, TAdapter>(this MotionBuilder<Vector3, TOptions, TAdapter> builder, RectTransform rectTransform)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<Vector3, TOptions>
            => builder.Bind(UIBinding.Require(rectTransform, nameof(rectTransform)), static (v, t) => t.anchoredPosition3D = v);

        public static MotionHandle BindToAnchoredPosition3DX(this FloatMotionBuilder builder, RectTransform rectTransform)
            => builder.AsMotionBuilder().BindToAnchoredPosition3DX(rectTransform);

        public static MotionHandle BindToAnchoredPosition3DX<TOptions, TAdapter>(this MotionBuilder<float, TOptions, TAdapter> builder, RectTransform rectTransform)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<float, TOptions>
            => builder.Bind(UIBinding.Require(rectTransform, nameof(rectTransform)), static (v, t) =>
            {
                var current = t.anchoredPosition3D;
                current.x = v;
                t.anchoredPosition3D = current;
            });

        public static MotionHandle BindToAnchoredPosition3DY(this FloatMotionBuilder builder, RectTransform rectTransform)
            => builder.AsMotionBuilder().BindToAnchoredPosition3DY(rectTransform);

        public static MotionHandle BindToAnchoredPosition3DY<TOptions, TAdapter>(this MotionBuilder<float, TOptions, TAdapter> builder, RectTransform rectTransform)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<float, TOptions>
            => builder.Bind(UIBinding.Require(rectTransform, nameof(rectTransform)), static (v, t) =>
            {
                var current = t.anchoredPosition3D;
                current.y = v;
                t.anchoredPosition3D = current;
            });

        public static MotionHandle BindToAnchoredPosition3DZ(this FloatMotionBuilder builder, RectTransform rectTransform)
            => builder.AsMotionBuilder().BindToAnchoredPosition3DZ(rectTransform);

        public static MotionHandle BindToAnchoredPosition3DZ<TOptions, TAdapter>(this MotionBuilder<float, TOptions, TAdapter> builder, RectTransform rectTransform)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<float, TOptions>
            => builder.Bind(UIBinding.Require(rectTransform, nameof(rectTransform)), static (v, t) =>
            {
                var current = t.anchoredPosition3D;
                current.z = v;
                t.anchoredPosition3D = current;
            });

        public static MotionHandle BindToAnchorMin<TOptions, TAdapter>(this MotionBuilder<Vector2, TOptions, TAdapter> builder, RectTransform rectTransform)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<Vector2, TOptions>
            => builder.Bind(UIBinding.Require(rectTransform, nameof(rectTransform)), static (v, t) => t.anchorMin = v);

        public static MotionHandle BindToAnchorMax<TOptions, TAdapter>(this MotionBuilder<Vector2, TOptions, TAdapter> builder, RectTransform rectTransform)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<Vector2, TOptions>
            => builder.Bind(UIBinding.Require(rectTransform, nameof(rectTransform)), static (v, t) => t.anchorMax = v);

        public static MotionHandle BindToSizeDelta<TOptions, TAdapter>(this MotionBuilder<Vector2, TOptions, TAdapter> builder, RectTransform rectTransform)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<Vector2, TOptions>
            => builder.Bind(UIBinding.Require(rectTransform, nameof(rectTransform)), static (v, t) => t.sizeDelta = v);

        public static MotionHandle BindToSizeDeltaX(this FloatMotionBuilder builder, RectTransform rectTransform)
            => builder.AsMotionBuilder().BindToSizeDeltaX(rectTransform);

        public static MotionHandle BindToSizeDeltaX<TOptions, TAdapter>(this MotionBuilder<float, TOptions, TAdapter> builder, RectTransform rectTransform)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<float, TOptions>
            => builder.Bind(UIBinding.Require(rectTransform, nameof(rectTransform)), static (v, t) =>
            {
                var current = t.sizeDelta;
                current.x = v;
                t.sizeDelta = current;
            });

        public static MotionHandle BindToSizeDeltaY(this FloatMotionBuilder builder, RectTransform rectTransform)
            => builder.AsMotionBuilder().BindToSizeDeltaY(rectTransform);

        public static MotionHandle BindToSizeDeltaY<TOptions, TAdapter>(this MotionBuilder<float, TOptions, TAdapter> builder, RectTransform rectTransform)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<float, TOptions>
            => builder.Bind(UIBinding.Require(rectTransform, nameof(rectTransform)), static (v, t) =>
            {
                var current = t.sizeDelta;
                current.y = v;
                t.sizeDelta = current;
            });

        public static MotionHandle BindToPivot<TOptions, TAdapter>(this MotionBuilder<Vector2, TOptions, TAdapter> builder, RectTransform rectTransform)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<Vector2, TOptions>
            => builder.Bind(UIBinding.Require(rectTransform, nameof(rectTransform)), static (v, t) => t.pivot = v);

        public static MotionHandle BindToPivotX(this FloatMotionBuilder builder, RectTransform rectTransform)
            => builder.AsMotionBuilder().BindToPivotX(rectTransform);

        public static MotionHandle BindToPivotX<TOptions, TAdapter>(this MotionBuilder<float, TOptions, TAdapter> builder, RectTransform rectTransform)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<float, TOptions>
            => builder.Bind(UIBinding.Require(rectTransform, nameof(rectTransform)), static (v, t) =>
            {
                var current = t.pivot;
                current.x = v;
                t.pivot = current;
            });

        public static MotionHandle BindToPivotY(this FloatMotionBuilder builder, RectTransform rectTransform)
            => builder.AsMotionBuilder().BindToPivotY(rectTransform);

        public static MotionHandle BindToPivotY<TOptions, TAdapter>(this MotionBuilder<float, TOptions, TAdapter> builder, RectTransform rectTransform)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<float, TOptions>
            => builder.Bind(UIBinding.Require(rectTransform, nameof(rectTransform)), static (v, t) =>
            {
                var current = t.pivot;
                current.y = v;
                t.pivot = current;
            });
    }
}
