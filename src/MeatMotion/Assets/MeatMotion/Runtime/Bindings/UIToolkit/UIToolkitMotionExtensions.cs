#if MEATMOTION_UI_TOOLKIT
using System;
using Unity.Collections;
using UnityEngine;
using UnityEngine.UIElements;

namespace MeatMotion.Extensions
{
    public static class UIToolkitMotionExtensions
    {
        static T Require<T>(T target, string name) where T : VisualElement => target ?? throw new ArgumentNullException(name);

        public static MotionHandle BindToStyleLeft(this FloatMotionBuilder builder, VisualElement visualElement)
            => builder.Bind(Require(visualElement, nameof(visualElement)), static (v, t) => t.style.left = v);

        public static MotionHandle BindToStyleLeft<TOptions, TAdapter>(this MotionBuilder<float, TOptions, TAdapter> builder, VisualElement visualElement)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<float, TOptions>
            => builder.Bind(Require(visualElement, nameof(visualElement)), static (v, t) => t.style.left = v);

        public static MotionHandle BindToStyleRight(this FloatMotionBuilder builder, VisualElement visualElement)
            => builder.Bind(Require(visualElement, nameof(visualElement)), static (v, t) => t.style.right = v);

        public static MotionHandle BindToStyleRight<TOptions, TAdapter>(this MotionBuilder<float, TOptions, TAdapter> builder, VisualElement visualElement)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<float, TOptions>
            => builder.Bind(Require(visualElement, nameof(visualElement)), static (v, t) => t.style.right = v);

        public static MotionHandle BindToStyleTop(this FloatMotionBuilder builder, VisualElement visualElement)
            => builder.Bind(Require(visualElement, nameof(visualElement)), static (v, t) => t.style.top = v);

        public static MotionHandle BindToStyleTop<TOptions, TAdapter>(this MotionBuilder<float, TOptions, TAdapter> builder, VisualElement visualElement)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<float, TOptions>
            => builder.Bind(Require(visualElement, nameof(visualElement)), static (v, t) => t.style.top = v);

        public static MotionHandle BindToStyleBottom(this FloatMotionBuilder builder, VisualElement visualElement)
            => builder.Bind(Require(visualElement, nameof(visualElement)), static (v, t) => t.style.bottom = v);

        public static MotionHandle BindToStyleBottom<TOptions, TAdapter>(this MotionBuilder<float, TOptions, TAdapter> builder, VisualElement visualElement)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<float, TOptions>
            => builder.Bind(Require(visualElement, nameof(visualElement)), static (v, t) => t.style.bottom = v);

        public static MotionHandle BindToStyleWidth(this FloatMotionBuilder builder, VisualElement visualElement)
            => builder.Bind(Require(visualElement, nameof(visualElement)), static (v, t) => t.style.width = v);

        public static MotionHandle BindToStyleWidth<TOptions, TAdapter>(this MotionBuilder<float, TOptions, TAdapter> builder, VisualElement visualElement)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<float, TOptions>
            => builder.Bind(Require(visualElement, nameof(visualElement)), static (v, t) => t.style.width = v);

        public static MotionHandle BindToStyleHeight(this FloatMotionBuilder builder, VisualElement visualElement)
            => builder.Bind(Require(visualElement, nameof(visualElement)), static (v, t) => t.style.height = v);

        public static MotionHandle BindToStyleHeight<TOptions, TAdapter>(this MotionBuilder<float, TOptions, TAdapter> builder, VisualElement visualElement)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<float, TOptions>
            => builder.Bind(Require(visualElement, nameof(visualElement)), static (v, t) => t.style.height = v);

        public static MotionHandle BindToStyleOpacity(this FloatMotionBuilder builder, VisualElement visualElement)
            => builder.Bind(Require(visualElement, nameof(visualElement)), static (v, t) => t.style.opacity = v);

        public static MotionHandle BindToStyleOpacity<TOptions, TAdapter>(this MotionBuilder<float, TOptions, TAdapter> builder, VisualElement visualElement)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<float, TOptions>
            => builder.Bind(Require(visualElement, nameof(visualElement)), static (v, t) => t.style.opacity = v);

        public static MotionHandle BindToStyleFontSize(this FloatMotionBuilder builder, VisualElement visualElement)
            => builder.Bind(Require(visualElement, nameof(visualElement)), static (v, t) => t.style.fontSize = v);

        public static MotionHandle BindToStyleFontSize<TOptions, TAdapter>(this MotionBuilder<float, TOptions, TAdapter> builder, VisualElement visualElement)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<float, TOptions>
            => builder.Bind(Require(visualElement, nameof(visualElement)), static (v, t) => t.style.fontSize = v);

        public static MotionHandle BindToStyleWordSpacing(this FloatMotionBuilder builder, VisualElement visualElement)
            => builder.Bind(Require(visualElement, nameof(visualElement)), static (v, t) => t.style.wordSpacing = v);

        public static MotionHandle BindToStyleWordSpacing<TOptions, TAdapter>(this MotionBuilder<float, TOptions, TAdapter> builder, VisualElement visualElement)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<float, TOptions>
            => builder.Bind(Require(visualElement, nameof(visualElement)), static (v, t) => t.style.wordSpacing = v);

        public static MotionHandle BindToStyleColor<TOptions, TAdapter>(this MotionBuilder<Color, TOptions, TAdapter> builder, VisualElement visualElement)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<Color, TOptions>
            => builder.Bind(Require(visualElement, nameof(visualElement)), static (v, t) => t.style.color = v);

        public static MotionHandle BindToStyleColorR(this FloatMotionBuilder builder, VisualElement visualElement)
            => builder.AsMotionBuilder().BindToStyleColorR(visualElement);

        public static MotionHandle BindToStyleColorR<TOptions, TAdapter>(this MotionBuilder<float, TOptions, TAdapter> builder, VisualElement visualElement)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<float, TOptions>
            => builder.Bind(Require(visualElement, nameof(visualElement)), static (v, t) =>
            {
                var color = t.style.color.value;
                color.r = v;
                t.style.color = color;
            });

        public static MotionHandle BindToStyleColorG(this FloatMotionBuilder builder, VisualElement visualElement)
            => builder.AsMotionBuilder().BindToStyleColorG(visualElement);

        public static MotionHandle BindToStyleColorG<TOptions, TAdapter>(this MotionBuilder<float, TOptions, TAdapter> builder, VisualElement visualElement)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<float, TOptions>
            => builder.Bind(Require(visualElement, nameof(visualElement)), static (v, t) =>
            {
                var color = t.style.color.value;
                color.g = v;
                t.style.color = color;
            });

        public static MotionHandle BindToStyleColorB(this FloatMotionBuilder builder, VisualElement visualElement)
            => builder.AsMotionBuilder().BindToStyleColorB(visualElement);

        public static MotionHandle BindToStyleColorB<TOptions, TAdapter>(this MotionBuilder<float, TOptions, TAdapter> builder, VisualElement visualElement)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<float, TOptions>
            => builder.Bind(Require(visualElement, nameof(visualElement)), static (v, t) =>
            {
                var color = t.style.color.value;
                color.b = v;
                t.style.color = color;
            });

        public static MotionHandle BindToStyleColorA(this FloatMotionBuilder builder, VisualElement visualElement)
            => builder.AsMotionBuilder().BindToStyleColorA(visualElement);

        public static MotionHandle BindToStyleColorA<TOptions, TAdapter>(this MotionBuilder<float, TOptions, TAdapter> builder, VisualElement visualElement)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<float, TOptions>
            => builder.Bind(Require(visualElement, nameof(visualElement)), static (v, t) =>
            {
                var color = t.style.color.value;
                color.a = v;
                t.style.color = color;
            });

        public static MotionHandle BindToStyleBackgroundColor<TOptions, TAdapter>(this MotionBuilder<Color, TOptions, TAdapter> builder, VisualElement visualElement)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<Color, TOptions>
            => builder.Bind(Require(visualElement, nameof(visualElement)), static (v, t) => t.style.backgroundColor = v);

        public static MotionHandle BindToStyleBackgroundColorR(this FloatMotionBuilder builder, VisualElement visualElement)
            => builder.AsMotionBuilder().BindToStyleBackgroundColorR(visualElement);

        public static MotionHandle BindToStyleBackgroundColorR<TOptions, TAdapter>(this MotionBuilder<float, TOptions, TAdapter> builder, VisualElement visualElement)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<float, TOptions>
            => builder.Bind(Require(visualElement, nameof(visualElement)), static (v, t) =>
            {
                var color = t.style.backgroundColor.value;
                color.r = v;
                t.style.backgroundColor = color;
            });

        public static MotionHandle BindToStyleBackgroundColorG(this FloatMotionBuilder builder, VisualElement visualElement)
            => builder.AsMotionBuilder().BindToStyleBackgroundColorG(visualElement);

        public static MotionHandle BindToStyleBackgroundColorG<TOptions, TAdapter>(this MotionBuilder<float, TOptions, TAdapter> builder, VisualElement visualElement)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<float, TOptions>
            => builder.Bind(Require(visualElement, nameof(visualElement)), static (v, t) =>
            {
                var color = t.style.backgroundColor.value;
                color.g = v;
                t.style.backgroundColor = color;
            });

        public static MotionHandle BindToStyleBackgroundColorB(this FloatMotionBuilder builder, VisualElement visualElement)
            => builder.AsMotionBuilder().BindToStyleBackgroundColorB(visualElement);

        public static MotionHandle BindToStyleBackgroundColorB<TOptions, TAdapter>(this MotionBuilder<float, TOptions, TAdapter> builder, VisualElement visualElement)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<float, TOptions>
            => builder.Bind(Require(visualElement, nameof(visualElement)), static (v, t) =>
            {
                var color = t.style.backgroundColor.value;
                color.b = v;
                t.style.backgroundColor = color;
            });

        public static MotionHandle BindToStyleBackgroundColorA(this FloatMotionBuilder builder, VisualElement visualElement)
            => builder.AsMotionBuilder().BindToStyleBackgroundColorA(visualElement);

        public static MotionHandle BindToStyleBackgroundColorA<TOptions, TAdapter>(this MotionBuilder<float, TOptions, TAdapter> builder, VisualElement visualElement)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<float, TOptions>
            => builder.Bind(Require(visualElement, nameof(visualElement)), static (v, t) =>
            {
                var color = t.style.backgroundColor.value;
                color.a = v;
                t.style.backgroundColor = color;
            });

        public static MotionHandle BindToStyleTranslate<TOptions, TAdapter>(this MotionBuilder<Vector2, TOptions, TAdapter> builder, VisualElement visualElement)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<Vector2, TOptions>
            => builder.Bind(Require(visualElement, nameof(visualElement)), static (v, t) => t.style.translate = new Translate(v.x, v.y));

        public static MotionHandle BindToStyleTranslate<TOptions, TAdapter>(this MotionBuilder<Vector3, TOptions, TAdapter> builder, VisualElement visualElement)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<Vector3, TOptions>
            => builder.Bind(Require(visualElement, nameof(visualElement)), static (v, t) => t.style.translate = new Translate(v.x, v.y, v.z));

        public static MotionHandle BindToStyleTransformOrigin<TOptions, TAdapter>(this MotionBuilder<Vector2, TOptions, TAdapter> builder, VisualElement visualElement)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<Vector2, TOptions>
            => builder.Bind(Require(visualElement, nameof(visualElement)), static (v, t) => t.style.transformOrigin = new TransformOrigin(v.x, v.y));

        public static MotionHandle BindToStyleTransformOrigin<TOptions, TAdapter>(this MotionBuilder<Vector3, TOptions, TAdapter> builder, VisualElement visualElement)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<Vector3, TOptions>
            => builder.Bind(Require(visualElement, nameof(visualElement)), static (v, t) => t.style.transformOrigin = new TransformOrigin(v.x, v.y, v.z));

        public static MotionHandle BindToStyleScale<TOptions, TAdapter>(this MotionBuilder<Vector3, TOptions, TAdapter> builder, VisualElement visualElement)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<Vector3, TOptions>
            => builder.Bind(Require(visualElement, nameof(visualElement)), static (v, t) => t.style.scale = new Scale(v));

        public static MotionHandle BindToStyleRotate(this FloatMotionBuilder builder, VisualElement visualElement, AngleUnit angleUnit = AngleUnit.Degree)
            => builder.Bind((target: Require(visualElement, nameof(visualElement)), angleUnit), static (v, state) => state.target.style.rotate = new Rotate(new Angle(v, state.angleUnit)));

        public static MotionHandle BindToStyleRotate<TOptions, TAdapter>(this MotionBuilder<float, TOptions, TAdapter> builder, VisualElement visualElement, AngleUnit angleUnit = AngleUnit.Degree)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<float, TOptions>
            => builder.Bind((target: Require(visualElement, nameof(visualElement)), angleUnit), static (v, state) => state.target.style.rotate = new Rotate(new Angle(v, state.angleUnit)));

        public static MotionHandle BindToProgressBar(this FloatMotionBuilder builder, AbstractProgressBar progressBar)
            => builder.Bind(Require(progressBar, nameof(progressBar)), static (v, t) => t.value = v);

        public static MotionHandle BindToProgressBar<TOptions, TAdapter>(this MotionBuilder<float, TOptions, TAdapter> builder, AbstractProgressBar progressBar)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<float, TOptions>
            => builder.Bind(Require(progressBar, nameof(progressBar)), static (v, t) => t.value = v);

        public static MotionHandle BindToText<TOptions, TAdapter>(this MotionBuilder<FixedString32Bytes, TOptions, TAdapter> builder, TextElement textElement)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<FixedString32Bytes, TOptions>
            => TextBinding.Bind(builder, Require(textElement, nameof(textElement)), static (v, t) => t.text = v.ToString());

        public static MotionHandle BindToText<TOptions, TAdapter>(this MotionBuilder<FixedString64Bytes, TOptions, TAdapter> builder, TextElement textElement)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<FixedString64Bytes, TOptions>
            => TextBinding.Bind(builder, Require(textElement, nameof(textElement)), static (v, t) => t.text = v.ToString());

        public static MotionHandle BindToText<TOptions, TAdapter>(this MotionBuilder<FixedString128Bytes, TOptions, TAdapter> builder, TextElement textElement)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<FixedString128Bytes, TOptions>
            => TextBinding.Bind(builder, Require(textElement, nameof(textElement)), static (v, t) => t.text = v.ToString());

        public static MotionHandle BindToText<TOptions, TAdapter>(this MotionBuilder<FixedString512Bytes, TOptions, TAdapter> builder, TextElement textElement)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<FixedString512Bytes, TOptions>
            => TextBinding.Bind(builder, Require(textElement, nameof(textElement)), static (v, t) => t.text = v.ToString());

        public static MotionHandle BindToText<TOptions, TAdapter>(this MotionBuilder<FixedString4096Bytes, TOptions, TAdapter> builder, TextElement textElement)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<FixedString4096Bytes, TOptions>
            => TextBinding.Bind(builder, Require(textElement, nameof(textElement)), static (v, t) => t.text = v.ToString());

        public static MotionHandle BindToText<TOptions, TAdapter>(this MotionBuilder<int, TOptions, TAdapter> builder, TextElement textElement)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<int, TOptions>
            => TextBinding.Bind(builder, Require(textElement, nameof(textElement)), static (v, t) => t.text = v.ToString());

        public static MotionHandle BindToText<TOptions, TAdapter>(this MotionBuilder<int, TOptions, TAdapter> builder, TextElement textElement, string format)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<int, TOptions>
            => TextBinding.Bind(builder, Require(textElement, nameof(textElement)), format, static (v, t, pattern) => t.text = MotionTextFormat.Format(pattern, v), static (s, t) => t.text = s);

        public static MotionHandle BindToText<TOptions, TAdapter>(this MotionBuilder<long, TOptions, TAdapter> builder, TextElement textElement)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<long, TOptions>
            => TextBinding.Bind(builder, Require(textElement, nameof(textElement)), static (v, t) => t.text = v.ToString());

        public static MotionHandle BindToText<TOptions, TAdapter>(this MotionBuilder<long, TOptions, TAdapter> builder, TextElement textElement, string format)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<long, TOptions>
            => TextBinding.Bind(builder, Require(textElement, nameof(textElement)), format, static (v, t, pattern) => t.text = MotionTextFormat.Format(pattern, v), static (s, t) => t.text = s);

        public static MotionHandle BindToText(this FloatMotionBuilder builder, TextElement textElement)
            => TextBinding.Bind(builder, Require(textElement, nameof(textElement)), static (v, t) => t.text = v.ToString());

        public static MotionHandle BindToText<TOptions, TAdapter>(this MotionBuilder<float, TOptions, TAdapter> builder, TextElement textElement)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<float, TOptions>
            => TextBinding.Bind(builder, Require(textElement, nameof(textElement)), static (v, t) => t.text = v.ToString());

        public static MotionHandle BindToText(this FloatMotionBuilder builder, TextElement textElement, string format)
            => TextBinding.Bind(builder, Require(textElement, nameof(textElement)), format, static (v, t, pattern) => t.text = MotionTextFormat.Format(pattern, v), static (s, t) => t.text = s);

        public static MotionHandle BindToText<TOptions, TAdapter>(this MotionBuilder<float, TOptions, TAdapter> builder, TextElement textElement, string format)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<float, TOptions>
            => TextBinding.Bind(builder, Require(textElement, nameof(textElement)), format, static (v, t, pattern) => t.text = MotionTextFormat.Format(pattern, v), static (s, t) => t.text = s);
    }
}
#endif
