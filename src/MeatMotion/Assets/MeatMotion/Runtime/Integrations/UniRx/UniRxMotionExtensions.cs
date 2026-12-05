using System;
using UniRx;

namespace MeatMotion
{
    public static class UniRxMotionExtensions
    {
        public static IObservable<float> ToObservable(this FloatMotionBuilder builder)
            => builder.AsMotionBuilder().ToObservable();

        public static IObservable<TValue> ToObservable<TValue, TOptions, TAdapter>(this MotionBuilder<TValue, TOptions, TAdapter> builder)
            where TValue : unmanaged where TOptions : unmanaged, IMotionOptions where TAdapter : unmanaged, IMotionAdapter<TValue, TOptions>
        {
            var subject = new Subject<TValue>();
            builder.WithOnCancel(subject.OnCompleted).WithOnComplete(subject.OnCompleted)
                .Bind(subject, static (value, stream) => stream.OnNext(value));
            return subject;
        }

        public static MotionHandle BindToReactiveProperty(this FloatMotionBuilder builder, ReactiveProperty<float> reactiveProperty)
            => builder.AsMotionBuilder().BindToReactiveProperty(reactiveProperty);

        public static MotionHandle BindToReactiveProperty<TValue, TOptions, TAdapter>(this MotionBuilder<TValue, TOptions, TAdapter> builder, ReactiveProperty<TValue> reactiveProperty)
            where TValue : unmanaged where TOptions : unmanaged, IMotionOptions where TAdapter : unmanaged, IMotionAdapter<TValue, TOptions>
            => builder.Bind(reactiveProperty ?? throw new ArgumentNullException(nameof(reactiveProperty)), static (v, property) => property.Value = v);
    }
}
