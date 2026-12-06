#if MEATMOTION_TMP
using System.Buffers;
using System.Globalization;
using TMPro;
#if MEATMOTION_ZSTRING
using Cysharp.Text;
#endif
using Unity.Collections;
using UnityEngine;

namespace MeatMotion.Extensions
{
    public static partial class TextMeshProMotionExtensions
    {
        public static MotionHandle BindToFontSize(this FloatMotionBuilder builder, TMP_Text text)
            => builder.Bind(UIBinding.Require(text, nameof(text)), static (v, t) => t.fontSize = v);

        public static MotionHandle BindToFontSize<TOptions, TAdapter>(this MotionBuilder<float, TOptions, TAdapter> builder, TMP_Text text)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<float, TOptions>
            => builder.Bind(UIBinding.Require(text, nameof(text)), static (v, t) => t.fontSize = v);

        public static MotionHandle BindToMaxVisibleCharacters<TOptions, TAdapter>(this MotionBuilder<int, TOptions, TAdapter> builder, TMP_Text text)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<int, TOptions>
            => builder.Bind(UIBinding.Require(text, nameof(text)), static (v, t) => t.maxVisibleCharacters = v);

        public static MotionHandle BindToMaxVisibleLines<TOptions, TAdapter>(this MotionBuilder<int, TOptions, TAdapter> builder, TMP_Text text)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<int, TOptions>
            => builder.Bind(UIBinding.Require(text, nameof(text)), static (v, t) => t.maxVisibleLines = v);

        public static MotionHandle BindToMaxVisibleWords<TOptions, TAdapter>(this MotionBuilder<int, TOptions, TAdapter> builder, TMP_Text text)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<int, TOptions>
            => builder.Bind(UIBinding.Require(text, nameof(text)), static (v, t) => t.maxVisibleWords = v);

        public static MotionHandle BindToCharacterSpacing(this FloatMotionBuilder builder, TMP_Text text)
            => builder.Bind(UIBinding.Require(text, nameof(text)), static (v, t) => t.characterSpacing = v);

        public static MotionHandle BindToCharacterSpacing<TOptions, TAdapter>(this MotionBuilder<float, TOptions, TAdapter> builder, TMP_Text text)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<float, TOptions>
            => builder.Bind(UIBinding.Require(text, nameof(text)), static (v, t) => t.characterSpacing = v);

        public static MotionHandle BindToWordSpacing(this FloatMotionBuilder builder, TMP_Text text)
            => builder.Bind(UIBinding.Require(text, nameof(text)), static (v, t) => t.wordSpacing = v);

        public static MotionHandle BindToWordSpacing<TOptions, TAdapter>(this MotionBuilder<float, TOptions, TAdapter> builder, TMP_Text text)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<float, TOptions>
            => builder.Bind(UIBinding.Require(text, nameof(text)), static (v, t) => t.wordSpacing = v);

        public static MotionHandle BindToParagraphSpacing(this FloatMotionBuilder builder, TMP_Text text)
            => builder.Bind(UIBinding.Require(text, nameof(text)), static (v, t) => t.paragraphSpacing = v);

        public static MotionHandle BindToParagraphSpacing<TOptions, TAdapter>(this MotionBuilder<float, TOptions, TAdapter> builder, TMP_Text text)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<float, TOptions>
            => builder.Bind(UIBinding.Require(text, nameof(text)), static (v, t) => t.paragraphSpacing = v);

        public static MotionHandle BindToLineSpacing(this FloatMotionBuilder builder, TMP_Text text)
            => builder.Bind(UIBinding.Require(text, nameof(text)), static (v, t) => t.lineSpacing = v);

        public static MotionHandle BindToLineSpacing<TOptions, TAdapter>(this MotionBuilder<float, TOptions, TAdapter> builder, TMP_Text text)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<float, TOptions>
            => builder.Bind(UIBinding.Require(text, nameof(text)), static (v, t) => t.lineSpacing = v);

        public static MotionHandle BindToColor<TOptions, TAdapter>(this MotionBuilder<Color, TOptions, TAdapter> builder, TMP_Text text)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<Color, TOptions>
            => builder.Bind(UIBinding.Require(text, nameof(text)), static (v, t) => t.color = v);

        public static MotionHandle BindToColorR(this FloatMotionBuilder builder, TMP_Text text)
            => builder.AsMotionBuilder().BindToColorR(text);

        public static MotionHandle BindToColorR<TOptions, TAdapter>(this MotionBuilder<float, TOptions, TAdapter> builder, TMP_Text text)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<float, TOptions>
            => builder.Bind(UIBinding.Require(text, nameof(text)), static (v, t) =>
            {
                var current = t.color;
                current.r = v;
                t.color = current;
            });

        public static MotionHandle BindToColorG(this FloatMotionBuilder builder, TMP_Text text)
            => builder.AsMotionBuilder().BindToColorG(text);

        public static MotionHandle BindToColorG<TOptions, TAdapter>(this MotionBuilder<float, TOptions, TAdapter> builder, TMP_Text text)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<float, TOptions>
            => builder.Bind(UIBinding.Require(text, nameof(text)), static (v, t) =>
            {
                var current = t.color;
                current.g = v;
                t.color = current;
            });

        public static MotionHandle BindToColorB(this FloatMotionBuilder builder, TMP_Text text)
            => builder.AsMotionBuilder().BindToColorB(text);

        public static MotionHandle BindToColorB<TOptions, TAdapter>(this MotionBuilder<float, TOptions, TAdapter> builder, TMP_Text text)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<float, TOptions>
            => builder.Bind(UIBinding.Require(text, nameof(text)), static (v, t) =>
            {
                var current = t.color;
                current.b = v;
                t.color = current;
            });

        public static MotionHandle BindToColorA(this FloatMotionBuilder builder, TMP_Text text)
            => builder.AsMotionBuilder().BindToColorA(text);

        public static MotionHandle BindToColorA<TOptions, TAdapter>(this MotionBuilder<float, TOptions, TAdapter> builder, TMP_Text text)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<float, TOptions>
            => builder.Bind(UIBinding.Require(text, nameof(text)), static (v, t) =>
            {
                var current = t.color;
                current.a = v;
                t.color = current;
            });

        public static MotionHandle BindToText<TOptions, TAdapter>(this MotionBuilder<FixedString32Bytes, TOptions, TAdapter> builder, TMP_Text text)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<FixedString32Bytes, TOptions>
            => TextBinding.Bind(builder, UIBinding.Require(text, nameof(text)), static (v, t) => SetUtf8(ref v, t));

        public static MotionHandle BindToText<TOptions, TAdapter>(this MotionBuilder<FixedString64Bytes, TOptions, TAdapter> builder, TMP_Text text)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<FixedString64Bytes, TOptions>
            => TextBinding.Bind(builder, UIBinding.Require(text, nameof(text)), static (v, t) => SetUtf8(ref v, t));

        public static MotionHandle BindToText<TOptions, TAdapter>(this MotionBuilder<FixedString128Bytes, TOptions, TAdapter> builder, TMP_Text text)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<FixedString128Bytes, TOptions>
            => TextBinding.Bind(builder, UIBinding.Require(text, nameof(text)), static (v, t) => SetUtf8(ref v, t));

        public static MotionHandle BindToText<TOptions, TAdapter>(this MotionBuilder<FixedString512Bytes, TOptions, TAdapter> builder, TMP_Text text)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<FixedString512Bytes, TOptions>
            => TextBinding.Bind(builder, UIBinding.Require(text, nameof(text)), static (v, t) => SetUtf8(ref v, t));

        public static MotionHandle BindToText<TOptions, TAdapter>(this MotionBuilder<FixedString4096Bytes, TOptions, TAdapter> builder, TMP_Text text)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<FixedString4096Bytes, TOptions>
            => TextBinding.Bind(builder, UIBinding.Require(text, nameof(text)), static (v, t) => SetUtf8(ref v, t));

        public static MotionHandle BindToText<TOptions, TAdapter>(this MotionBuilder<int, TOptions, TAdapter> builder, TMP_Text text)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<int, TOptions>
            => TextBinding.Bind(builder, UIBinding.Require(text, nameof(text)), static (v, t) => SetInteger(v, t));

        public static MotionHandle BindToText<TOptions, TAdapter>(this MotionBuilder<int, TOptions, TAdapter> builder, TMP_Text text, string format)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<int, TOptions>
            => TextBinding.Bind(builder, UIBinding.Require(text, nameof(text)), format, static (v, t, pattern) => SetFormatted(t, pattern, v), static (s, t) => t.SetText(s));

        public static MotionHandle BindToText<TOptions, TAdapter>(this MotionBuilder<long, TOptions, TAdapter> builder, TMP_Text text)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<long, TOptions>
            => TextBinding.Bind(builder, UIBinding.Require(text, nameof(text)), static (v, t) => SetInteger(v, t));

        public static MotionHandle BindToText<TOptions, TAdapter>(this MotionBuilder<long, TOptions, TAdapter> builder, TMP_Text text, string format)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<long, TOptions>
            => TextBinding.Bind(builder, UIBinding.Require(text, nameof(text)), format, static (v, t, pattern) => SetFormatted(t, pattern, v), static (s, t) => t.SetText(s));

        public static MotionHandle BindToText(this FloatMotionBuilder builder, TMP_Text text)
            => TextBinding.Bind(builder, UIBinding.Require(text, nameof(text)), static (v, t) => SetFloat(t, v));

        public static MotionHandle BindToText<TOptions, TAdapter>(this MotionBuilder<float, TOptions, TAdapter> builder, TMP_Text text)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<float, TOptions>
            => TextBinding.Bind(builder, UIBinding.Require(text, nameof(text)), static (v, t) => SetFloat(t, v));

        public static MotionHandle BindToText(this FloatMotionBuilder builder, TMP_Text text, string format)
            => TextBinding.Bind(builder, UIBinding.Require(text, nameof(text)), format, static (v, t, pattern) => SetFormatted(t, pattern, v), static (s, t) => t.SetText(s));

        public static MotionHandle BindToText<TOptions, TAdapter>(this MotionBuilder<float, TOptions, TAdapter> builder, TMP_Text text, string format)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<float, TOptions>
            => TextBinding.Bind(builder, UIBinding.Require(text, nameof(text)), format, static (v, t, pattern) => SetFormatted(t, pattern, v), static (s, t) => t.SetText(s));

        static void SetFormatted<T>(TMP_Text target, string pattern, T value)
        {
#if MEATMOTION_ZSTRING
            target.SetTextFormat(pattern, value);
#else
            target.text = string.Format(pattern, value);
#endif
        }

        static void SetFloat(TMP_Text target, float value)
        {
#if MEATMOTION_ZSTRING
            target.SetTextFormat("{0}", value);
#else
            target.SetText("{0}", value);
#endif
        }

        static unsafe void SetUtf8<T>(ref T value, TMP_Text target)
            where T : unmanaged, INativeList<byte>, IUTF8Bytes
        {
            var chars = ArrayPool<char>.Shared.Rent(System.Math.Max(1, value.Length));
            try
            {
                int length;
                fixed (T* source = &value)
                fixed (char* dest = chars)
                    Unicode.Utf8ToUtf16(source->GetUnsafePtr(), source->Length, dest, out length, chars.Length);
                target.SetText(chars, 0, length);
            }
            finally { ArrayPool<char>.Shared.Return(chars); }
        }

        static void SetInteger(long value, TMP_Text target)
        {
            var chars = ArrayPool<char>.Shared.Rent(20);
            try
            {
                value.TryFormat(chars, out int length, provider: CultureInfo.InvariantCulture);
                target.SetText(chars, 0, length);
            }
            finally { ArrayPool<char>.Shared.Return(chars); }
        }
    }
}
#endif
