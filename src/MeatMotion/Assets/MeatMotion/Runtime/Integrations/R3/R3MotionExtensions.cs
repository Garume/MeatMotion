using System;
using R3;

namespace MeatMotion
{
    public static class R3MotionExtensions
    {
        public static Observable<float> ToObservable(this FloatMotionBuilder builder)
            => builder.AsMotionBuilder().ToObservable();

        public static Observable<TValue> ToObservable<TValue, TOptions, TAdapter>(this MotionBuilder<TValue, TOptions, TAdapter> builder)
            where TValue : unmanaged where TOptions : unmanaged, IMotionOptions where TAdapter : unmanaged, IMotionAdapter<TValue, TOptions>
        {
            var subject = new Subject<TValue>();
            void Finish() => subject.OnCompleted();
            builder.WithOnCancel(Finish).WithOnComplete(Finish)
                .Bind(subject, static (value, stream) => stream.OnNext(value));
            return subject;
        }

        public static MotionHandle BindToReactiveProperty(this FloatMotionBuilder builder, ReactiveProperty<float> reactiveProperty)
            => builder.AsMotionBuilder().BindToReactiveProperty(reactiveProperty);

        public static MotionHandle BindToReactiveProperty<TValue, TOptions, TAdapter>(this MotionBuilder<TValue, TOptions, TAdapter> builder, ReactiveProperty<TValue> reactiveProperty)
            where TValue : unmanaged where TOptions : unmanaged, IMotionOptions where TAdapter : unmanaged, IMotionAdapter<TValue, TOptions>
            => builder.Bind(reactiveProperty ?? throw new ArgumentNullException(nameof(reactiveProperty)), static (v, property) => property.Value = v);

        public static MotionHandle AddTo(this MotionHandle handle, CompositeDisposable disposable, DisposeBehavior disposeBehavior = DisposeBehavior.Cancel)
        {
            disposable.Add(handle.ToDisposable(disposeBehavior));
            return handle;
        }

        public static MotionHandle AddTo(this MotionHandle handle, SerialDisposable disposable, DisposeBehavior disposeBehavior = DisposeBehavior.Cancel)
        {
            disposable.Disposable = handle.ToDisposable(disposeBehavior);
            return handle;
        }

        public static MotionHandle AddTo(this MotionHandle handle, ref DisposableBag disposable, DisposeBehavior disposeBehavior = DisposeBehavior.Cancel)
        {
            disposable.Add(handle.ToDisposable(disposeBehavior));
            return handle;
        }

        public static MotionHandle AddTo(this MotionHandle handle, ref DisposableBuilder disposable, DisposeBehavior disposeBehavior = DisposeBehavior.Cancel)
        {
            disposable.Add(handle.ToDisposable(disposeBehavior));
            return handle;
        }
    }
}
