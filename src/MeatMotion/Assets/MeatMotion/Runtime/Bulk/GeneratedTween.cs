using System;
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace MeatMotion.Bulk
{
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

            var handle = storage.CreateProperty<TTarget, TWriter>(target, from, to, in timing, timeKind, onComplete);
            if (MotionDebugger.Enabled) MotionDebugger.AddTracking(handle, scheduler);
            return handle;
        }
    }

    // Resolve the writer once for consecutive assignments. Keep the ordinary setter
    // for seeking, events, mixed properties, completion and reentrant operations.
    internal abstract class PropertyWriter<TValue> where TValue : unmanaged
    {
        internal abstract unsafe void Write(MotionBinding[] bindings, byte[] flags, TValue* values,
            ref int index, int count, in int dispatchVersion);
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

                default(TWriter).Write((TTarget)bindings[index].State0, values[index]);
                index++;
                // A property can grow or reset storage, or perform another update.
                if (dispatchVersion != expected) return;
            }
        }
    }
}
