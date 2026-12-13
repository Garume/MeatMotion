#if ENABLE_CORECLR
using MotionUnsafe = System.Runtime.CompilerServices.Unsafe;
#else
using MotionUnsafe = Unity.Collections.LowLevel.Unsafe.UnsafeUtility;
#endif
using System;
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace MeatMotion.Bulk
{
#if ENABLE_CORECLR
    // MethodImplOptions.AggressiveOptimization is unnamed in .NET Standard.
    // Compile these hot methods at full optimization on their first use.
    internal static class CoreJit
    {
        internal const MethodImplOptions OptimizeOnFirstCall = (MethodImplOptions)512;
    }
#endif

    /// <summary>Implemented by generated stateless writers. The runtime uses the default instance.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public interface ITweenWriter<TTarget, TValue>
        where TTarget : class
        where TValue : unmanaged
    {
        void Write(TTarget target, TValue value);
    }

    /// <summary>Shared implementation for generated Play methods.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static class GeneratedTween
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static MotionHandle Play<TTarget, TValue, TOptions, TAdapter, TWriter>(
            TTarget target, TValue from, TValue to, in TweenTiming timing, IMotionScheduler scheduler = null,
            Action onComplete = null)
            where TTarget : class
            where TValue : unmanaged
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<TValue, TOptions>
            where TWriter : struct, ITweenWriter<TTarget, TValue>
        {
            if (target == null) throw new ArgumentNullException(nameof(target));
            MotionStorage<TValue, TOptions, TAdapter> storage;
            MotionTimeKind timeKind = MotionTimeKind.Time;
#if UNITY_EDITOR
            if (scheduler == null && !UnityEditor.EditorApplication.isPlaying)
                storage = EditorMotionDispatcher.GetStorage<TValue, TOptions, TAdapter>();
            else
#endif
            if (scheduler == null && MotionScheduler.DefaultScheduler == MotionScheduler.Update)
                storage = MotionDispatcher.GetUpdateStorage<TValue, TOptions, TAdapter>();
            else
            {
                var resolved = scheduler ?? MotionScheduler.DefaultScheduler;
                if (resolved is PlayerLoopMotionScheduler playerLoop)
                {
                    storage = playerLoop.GetStorage<TValue, TOptions, TAdapter>();
                    timeKind = playerLoop.timeKind;
                }
                else if (resolved is ManualMotionDispatcherScheduler manual)
                    storage = manual.GetStorage<TValue, TOptions, TAdapter>();
                else
                    return ScheduleCustom<TTarget, TValue, TOptions, TAdapter, TWriter>(
                        target, from, to, in timing, scheduler, onComplete);
            }

            var handle = storage.CreateProperty<TTarget, TWriter>(target, from, to, in timing, timeKind, onComplete);
            if (MotionDebugger.Enabled) MotionDebugger.AddTracking(handle, scheduler);
            return handle;
        }

        // Keep construction of the full builder out of the common path.
        [MethodImpl(MethodImplOptions.NoInlining)]
        static MotionHandle ScheduleCustom<TTarget, TValue, TOptions, TAdapter, TWriter>(
            TTarget target, TValue from, TValue to, in TweenTiming timing, IMotionScheduler scheduler, Action onComplete)
            where TTarget : class
            where TValue : unmanaged
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<TValue, TOptions>
            where TWriter : struct, ITweenWriter<TTarget, TValue>
        {
            // A custom scheduler owns registration and can inspect the builder.
            return new MotionBuilder<TValue, TOptions, TAdapter>(in from, in to, timing.Duration)
                .WithEase(timing.Ease)
                .WithDelay(timing.Delay, timing.DelayType, timing.SkipValuesDuringDelay)
                .WithLoops(timing.Loops, timing.LoopType)
                .WithImmediateBind(timing.ImmediateBind)
                .WithScheduler(scheduler)
                .WithOnComplete(onComplete)
                .Bind(target, PropertyWriter<TTarget, TValue, TWriter>.Setter);
        }
    }

    // Resolve the writer once for consecutive assignments. Keep the ordinary setter
    // for seeking, events, mixed properties, completion and reentrant operations.
    internal abstract class PropertyWriter<TValue> where TValue : unmanaged
    {
        internal abstract unsafe void Write(MotionBinding[] bindings, byte[] flags, TValue* values,
            ref int index, int count, in int dispatchVersion);

#if ENABLE_CORECLR
        // One call updates a whole group. A single call can do substantial
        // work before call-count based tiering would optimize this loop.
        [MethodImpl(CoreJit.OptimizeOnFirstCall)]
#else
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
#endif
        protected static unsafe void WriteBlock<TTarget, TWriter>(TWriter writer, MotionBinding[] bindings,
            byte[] flags, TValue* values, ref int index, int count, in int dispatchVersion)
            where TTarget : class
            where TWriter : struct, ITweenWriter<TTarget, TValue>
        {
            int expected = dispatchVersion;
            while (index < count)
            {
                byte flag = flags[index];
                if (flag == 0)
                {
                    index++;
                    continue;
                }
                if (flag != (MotionDispatchFlags.InvokeSetter | 1)) return;

                // Register keeps this writer only for identical closed TTarget and
                // TWriter types. The state is a managed reference, moved with its row.
#if UNITY_EDITOR || ENABLE_UNITY_COLLECTIONS_CHECKS
                var target = (TTarget)bindings[index].State0;
#else
                var target = MotionUnsafe.As<object, TTarget>(ref bindings[index].State0);
#endif
                writer.Write(target, values[index]);
                index++;
                // A property can grow or reset storage, or perform another update.
                if (dispatchVersion != expected) return;
            }
        }
    }

    // A cached Bind callback is often identical across all targets. Fetch the
    // delegate once per run and still invoke it separately for each live row.
    internal sealed class CommonSetter<TValue> : PropertyWriter<TValue> where TValue : unmanaged
    {
        internal static readonly CommonSetter<TValue> Instance = new();

        readonly struct Setter : ITweenWriter<object, TValue>
        {
            readonly Action<TValue, object> action;
            public Setter(Action<TValue, object> action) => this.action = action;

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public void Write(object target, TValue value) => action(value, target);
        }

        internal override unsafe void Write(MotionBinding[] bindings, byte[] flags, TValue* values,
            ref int index, int count, in int dispatchVersion)
        {
            // Bind<TState> constrains the state to a reference type. As in
            // MotionBinding.UpdateUnsafe, always pass the action its own state.
            var action = MotionUnsafe.As<object, Action<TValue, object>>(
                ref bindings[0].UpdateAction);
            WriteBlock<object, Setter>(new Setter(action), bindings, flags, values,
                ref index, count, in dispatchVersion);
        }
    }

    internal sealed class PropertyWriter<TTarget, TValue, TWriter> : PropertyWriter<TValue>
        where TTarget : class
        where TValue : unmanaged
        where TWriter : struct, ITweenWriter<TTarget, TValue>
    {
        internal static readonly PropertyWriter<TTarget, TValue, TWriter> Instance = new();
        internal static readonly Action<TValue, TTarget> Setter = static (value, target) => default(TWriter).Write(target, value);

        internal override unsafe void Write(MotionBinding[] bindings, byte[] flags, TValue* values,
            ref int index, int count, in int dispatchVersion)
        {
            WriteBlock<TTarget, TWriter>(default, bindings, flags, values, ref index, count, in dispatchVersion);
        }
    }
}
