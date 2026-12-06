using Unity.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace MeatMotion.Extensions
{
    public static partial class UGUIMotionExtensions
    {
        public static MotionHandle BindToColor<TOptions, TAdapter>(this MotionBuilder<Color, TOptions, TAdapter> builder, Graphic graphic)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<Color, TOptions>
            => builder.Bind(UIBinding.Require(graphic, nameof(graphic)), static (v, t) => t.color = v);

        public static MotionHandle BindToColorR(this FloatMotionBuilder builder, Graphic graphic)
            => builder.AsMotionBuilder().BindToColorR(graphic);

        public static MotionHandle BindToColorR<TOptions, TAdapter>(this MotionBuilder<float, TOptions, TAdapter> builder, Graphic graphic)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<float, TOptions>
            => builder.Bind(UIBinding.Require(graphic, nameof(graphic)), static (v, t) =>
            {
                var current = t.color;
                current.r = v;
                t.color = current;
            });

        public static MotionHandle BindToColorG(this FloatMotionBuilder builder, Graphic graphic)
            => builder.AsMotionBuilder().BindToColorG(graphic);

        public static MotionHandle BindToColorG<TOptions, TAdapter>(this MotionBuilder<float, TOptions, TAdapter> builder, Graphic graphic)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<float, TOptions>
            => builder.Bind(UIBinding.Require(graphic, nameof(graphic)), static (v, t) =>
            {
                var current = t.color;
                current.g = v;
                t.color = current;
            });

        public static MotionHandle BindToColorB(this FloatMotionBuilder builder, Graphic graphic)
            => builder.AsMotionBuilder().BindToColorB(graphic);

        public static MotionHandle BindToColorB<TOptions, TAdapter>(this MotionBuilder<float, TOptions, TAdapter> builder, Graphic graphic)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<float, TOptions>
            => builder.Bind(UIBinding.Require(graphic, nameof(graphic)), static (v, t) =>
            {
                var current = t.color;
                current.b = v;
                t.color = current;
            });

        public static MotionHandle BindToColorA(this FloatMotionBuilder builder, Graphic graphic)
            => builder.AsMotionBuilder().BindToColorA(graphic);

        public static MotionHandle BindToColorA<TOptions, TAdapter>(this MotionBuilder<float, TOptions, TAdapter> builder, Graphic graphic)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<float, TOptions>
            => builder.Bind(UIBinding.Require(graphic, nameof(graphic)), static (v, t) =>
            {
                var current = t.color;
                current.a = v;
                t.color = current;
            });

        public static MotionHandle BindToFillAmount(this FloatMotionBuilder builder, Image image)
            => builder.Bind(UIBinding.Require(image, nameof(image)), static (v, t) => t.fillAmount = v);

        public static MotionHandle BindToFillAmount<TOptions, TAdapter>(this MotionBuilder<float, TOptions, TAdapter> builder, Image image)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<float, TOptions>
            => builder.Bind(UIBinding.Require(image, nameof(image)), static (v, t) => t.fillAmount = v);

        public static MotionHandle BindToAlpha(this FloatMotionBuilder builder, CanvasGroup canvasGroup)
            => builder.Bind(UIBinding.Require(canvasGroup, nameof(canvasGroup)), static (v, t) => t.alpha = v);

        public static MotionHandle BindToAlpha<TOptions, TAdapter>(this MotionBuilder<float, TOptions, TAdapter> builder, CanvasGroup canvasGroup)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<float, TOptions>
            => builder.Bind(UIBinding.Require(canvasGroup, nameof(canvasGroup)), static (v, t) => t.alpha = v);

        public static MotionHandle BindToFontSize<TOptions, TAdapter>(this MotionBuilder<int, TOptions, TAdapter> builder, Text text)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<int, TOptions>
            => builder.Bind(UIBinding.Require(text, nameof(text)), static (v, t) => t.fontSize = v);

        public static MotionHandle BindToText<TOptions, TAdapter>(this MotionBuilder<FixedString32Bytes, TOptions, TAdapter> builder, Text text)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<FixedString32Bytes, TOptions>
            => TextBinding.Bind(builder, UIBinding.Require(text, nameof(text)), static (v, t) => t.text = v.ToString());

        public static MotionHandle BindToText<TOptions, TAdapter>(this MotionBuilder<FixedString64Bytes, TOptions, TAdapter> builder, Text text)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<FixedString64Bytes, TOptions>
            => TextBinding.Bind(builder, UIBinding.Require(text, nameof(text)), static (v, t) => t.text = v.ToString());

        public static MotionHandle BindToText<TOptions, TAdapter>(this MotionBuilder<FixedString128Bytes, TOptions, TAdapter> builder, Text text)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<FixedString128Bytes, TOptions>
            => TextBinding.Bind(builder, UIBinding.Require(text, nameof(text)), static (v, t) => t.text = v.ToString());

        public static MotionHandle BindToText<TOptions, TAdapter>(this MotionBuilder<FixedString512Bytes, TOptions, TAdapter> builder, Text text)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<FixedString512Bytes, TOptions>
            => TextBinding.Bind(builder, UIBinding.Require(text, nameof(text)), static (v, t) => t.text = v.ToString());

        public static MotionHandle BindToText<TOptions, TAdapter>(this MotionBuilder<FixedString4096Bytes, TOptions, TAdapter> builder, Text text)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<FixedString4096Bytes, TOptions>
            => TextBinding.Bind(builder, UIBinding.Require(text, nameof(text)), static (v, t) => t.text = v.ToString());

        public static MotionHandle BindToText<TOptions, TAdapter>(this MotionBuilder<int, TOptions, TAdapter> builder, Text text)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<int, TOptions>
            => TextBinding.Bind(builder, UIBinding.Require(text, nameof(text)), static (v, t) => t.text = v.ToString());

        public static MotionHandle BindToText<TOptions, TAdapter>(this MotionBuilder<int, TOptions, TAdapter> builder, Text text, string format)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<int, TOptions>
            => TextBinding.Bind(builder, UIBinding.Require(text, nameof(text)), format, static (v, t, pattern) => t.text = MotionTextFormat.Format(pattern, v), static (s, t) => t.text = s);

        public static MotionHandle BindToText<TOptions, TAdapter>(this MotionBuilder<long, TOptions, TAdapter> builder, Text text)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<long, TOptions>
            => TextBinding.Bind(builder, UIBinding.Require(text, nameof(text)), static (v, t) => t.text = v.ToString());

        public static MotionHandle BindToText<TOptions, TAdapter>(this MotionBuilder<long, TOptions, TAdapter> builder, Text text, string format)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<long, TOptions>
            => TextBinding.Bind(builder, UIBinding.Require(text, nameof(text)), format, static (v, t, pattern) => t.text = MotionTextFormat.Format(pattern, v), static (s, t) => t.text = s);

        public static MotionHandle BindToText(this FloatMotionBuilder builder, Text text)
            => TextBinding.Bind(builder, UIBinding.Require(text, nameof(text)), static (v, t) => t.text = v.ToString());

        public static MotionHandle BindToText<TOptions, TAdapter>(this MotionBuilder<float, TOptions, TAdapter> builder, Text text)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<float, TOptions>
            => TextBinding.Bind(builder, UIBinding.Require(text, nameof(text)), static (v, t) => t.text = v.ToString());

        public static MotionHandle BindToText(this FloatMotionBuilder builder, Text text, string format)
            => TextBinding.Bind(builder, UIBinding.Require(text, nameof(text)), format, static (v, t, pattern) => t.text = MotionTextFormat.Format(pattern, v), static (s, t) => t.text = s);

        public static MotionHandle BindToText<TOptions, TAdapter>(this MotionBuilder<float, TOptions, TAdapter> builder, Text text, string format)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<float, TOptions>
            => TextBinding.Bind(builder, UIBinding.Require(text, nameof(text)), format, static (v, t, pattern) => t.text = MotionTextFormat.Format(pattern, v), static (s, t) => t.text = s);
    }
}
