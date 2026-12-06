using System;
using MeatMotion.Adapters;
using Unity.Collections.LowLevel.Unsafe;

namespace MeatMotion
{
    public static class MotionTextSettings
    {
        /// <summary>
        /// When true, <c>BindToText</c> bindings created from then on write the text only when the
        /// shown text changes, instead of every frame. A text is then rebuilt only when it changes,
        /// but a binding no longer overwrites a text changed elsewhere until its own value changes.
        /// Off by default, as in LitMotion.
        /// </summary>
        public static bool SkipUnchangedText { get; set; }
    }
}

namespace MeatMotion.Extensions
{
    // BindToText for TextMeshPro, uGUI and UI Toolkit. Each takes the setter it uses every frame
    // and, with SkipUnchangedText, wraps it in a binding that remembers what it last wrote.
    internal static class TextBinding
    {
        internal static MotionHandle Bind<TValue, TOptions, TAdapter, TTarget>(MotionBuilder<TValue, TOptions, TAdapter> builder, TTarget target, Action<TValue, TTarget> write)
            where TValue : unmanaged, IEquatable<TValue>
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<TValue, TOptions>
            where TTarget : class
            => MotionTextSettings.SkipUnchangedText
                ? builder.Bind(new ChangedText<TValue, TTarget>(target, write), ChangedText<TValue, TTarget>.Write)
                : builder.Bind(target, write);

        internal static MotionHandle Bind<TTarget>(FloatMotionBuilder builder, TTarget target, Action<float, TTarget> write)
            where TTarget : class
            => MotionTextSettings.SkipUnchangedText
                ? builder.Bind(new ChangedText<float, TTarget>(target, write), ChangedText<float, TTarget>.Write)
                : builder.Bind(target, write);

        internal static MotionHandle Bind<TValue, TOptions, TAdapter, TTarget>(MotionBuilder<TValue, TOptions, TAdapter> builder, TTarget target, string format, Action<TValue, TTarget, string> write, Action<string, TTarget> set)
            where TValue : unmanaged, IEquatable<TValue>
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<TValue, TOptions>
            where TTarget : class
            => MotionTextSettings.SkipUnchangedText
                ? builder.Bind(new ChangedFormattedText<TValue, TTarget>(target, format, set), ChangedFormattedText<TValue, TTarget>.Write)
                : builder.Bind(target, format, write);

        internal static MotionHandle Bind<TTarget>(FloatMotionBuilder builder, TTarget target, string format, Action<float, TTarget, string> write, Action<string, TTarget> set)
            where TTarget : class
            => MotionTextSettings.SkipUnchangedText
                ? builder.Bind(new ChangedFormattedText<float, TTarget>(target, format, set), ChangedFormattedText<float, TTarget>.Write)
                : builder.Bind(target, format, write);

        // Floats compare by bits: 0 and -0 print differently, and NaN equals itself.
        internal static bool Same<TValue>(TValue a, TValue b) where TValue : unmanaged, IEquatable<TValue>
        {
            if (typeof(TValue) == typeof(float))
                return UnsafeUtility.As<TValue, int>(ref a) == UnsafeUtility.As<TValue, int>(ref b);
            return a.Equals(b);
        }
    }

    internal sealed class ChangedText<TValue, TTarget>
        where TValue : unmanaged, IEquatable<TValue>
        where TTarget : class
    {
        internal static readonly Action<TValue, ChangedText<TValue, TTarget>> Write = static (value, state) => state.Set(value);

        readonly TTarget target;
        readonly Action<TValue, TTarget> write;
        TValue last;
        bool written;

        internal ChangedText(TTarget target, Action<TValue, TTarget> write)
        {
            this.target = target;
            this.write = write;
        }

        void Set(TValue value)
        {
            if (written && TextBinding.Same(value, last)) return;
            write(value, target);
            last = value;
            written = true;
        }
    }

    // The value is checked first; a formatted text is compared too, so a number that changes
    // below the format's precision ("{0:0}") does not rebuild the text.
    internal sealed class ChangedFormattedText<TValue, TTarget>
        where TValue : unmanaged, IEquatable<TValue>
        where TTarget : class
    {
        internal static readonly Action<TValue, ChangedFormattedText<TValue, TTarget>> Write = static (value, state) => state.Set(value);

        readonly TTarget target;
        readonly string format;
        readonly Action<string, TTarget> set;
        TValue last;
        bool sampled;
        string text;

        internal ChangedFormattedText(TTarget target, string format, Action<string, TTarget> set)
        {
            this.target = target;
            this.format = format;
            this.set = set;
        }

        void Set(TValue value)
        {
            if (sampled && TextBinding.Same(value, last)) return;
            var next = MotionTextFormat.Format(format, value);
            if (text == null || !string.Equals(next, text, StringComparison.Ordinal))
            {
                set(next, target);
                text = next;
            }
            last = value;
            sampled = true;
        }
    }
}
