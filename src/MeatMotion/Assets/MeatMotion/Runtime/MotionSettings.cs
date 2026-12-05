using System;
using UnityEngine;
using MeatMotion.Adapters;

namespace System.Runtime.CompilerServices
{
    internal sealed class IsExternalInit { }
}

namespace MeatMotion
{
    [Serializable]
    public record MotionSettings<TValue, TOptions>
        where TValue : unmanaged where TOptions : unmanaged, IMotionOptions
    {
        [SerializeField] TValue startValue;
        [SerializeField] TValue endValue;
        [SerializeField] float duration;
        [SerializeField] TOptions options;
        [SerializeField] Ease ease;
        [SerializeField] AnimationCurve customEaseCurve = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);
        [SerializeField] float delay;
        [SerializeField] DelayType delayType;
        [SerializeField] int loops = 1;
        [SerializeField] LoopType loopType;
        [SerializeField] bool cancelOnError;
        [SerializeField] bool skipValuesDuringDelay;
        [SerializeField] bool immediateBind;
        internal IMotionScheduler scheduler;

        public TValue StartValue { get => startValue; init => startValue = value; }
        public TValue EndValue { get => endValue; init => endValue = value; }
        public float Duration { get => duration; init => duration = value; }
        public TOptions Options { get => options; init => options = value; }
        public Ease Ease { get => ease; init => ease = value; }
        public AnimationCurve CustomEaseCurve { get => customEaseCurve; init => customEaseCurve = value; }
        public float Delay { get => delay; init => delay = value; }
        public DelayType DelayType { get => delayType; init => delayType = value; }
        public int Loops { get => loops; init => loops = value; }
        public LoopType LoopType { get => loopType; init => loopType = value; }
        public bool CancelOnError { get => cancelOnError; init => cancelOnError = value; }
        public bool SkipValuesDuringDelay { get => skipValuesDuringDelay; init => skipValuesDuringDelay = value; }
        public bool ImmediateBind { get => immediateBind; init => immediateBind = value; }
        public IMotionScheduler Scheduler { get => scheduler; init => scheduler = value; }
    }

    // Index is stored in Unity assets. Keep these entries in serialized order.
    internal enum SerializedScheduler : byte
    {
        Default,
        Initialization,
        InitializationIgnoreTimeScale,
        InitializationRealtime,
        EarlyUpdate,
        EarlyUpdateIgnoreTimeScale,
        EarlyUpdateRealtime,
        FixedUpdate,
        PreUpdate,
        PreUpdateIgnoreTimeScale,
        PreUpdateRealtime,
        Update,
        UpdateIgnoreTimeScale,
        UpdateRealtime,
        PreLateUpdate,
        PreLateUpdateIgnoreTimeScale,
        PreLateUpdateRealtime,
        PostLateUpdate,
        PostLateUpdateIgnoreTimeScale,
        PostLateUpdateRealtime,
        TimeUpdate,
        TimeUpdateIgnoreTimeScale,
        TimeUpdateRealtime,
        Manual,
    }

#if UNITY_6000_7_OR_NEWER
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup] // Immutable.
#endif
    internal static class SerializedSchedulers
    {
        internal static readonly IMotionScheduler[] Values =
        {
            null,
            MotionScheduler.Initialization,
            MotionScheduler.InitializationIgnoreTimeScale,
            MotionScheduler.InitializationRealtime,
            MotionScheduler.EarlyUpdate,
            MotionScheduler.EarlyUpdateIgnoreTimeScale,
            MotionScheduler.EarlyUpdateRealtime,
            MotionScheduler.FixedUpdate,
            MotionScheduler.PreUpdate,
            MotionScheduler.PreUpdateIgnoreTimeScale,
            MotionScheduler.PreUpdateRealtime,
            MotionScheduler.Update,
            MotionScheduler.UpdateIgnoreTimeScale,
            MotionScheduler.UpdateRealtime,
            MotionScheduler.PreLateUpdate,
            MotionScheduler.PreLateUpdateIgnoreTimeScale,
            MotionScheduler.PreLateUpdateRealtime,
            MotionScheduler.PostLateUpdate,
            MotionScheduler.PostLateUpdateIgnoreTimeScale,
            MotionScheduler.PostLateUpdateRealtime,
            MotionScheduler.TimeUpdate,
            MotionScheduler.TimeUpdateIgnoreTimeScale,
            MotionScheduler.TimeUpdateRealtime,
            MotionScheduler.Manual,
        };
    }

    [Serializable]
    public sealed record SerializableMotionSettings<TValue, TOptions> : MotionSettings<TValue, TOptions>, ISerializationCallbackReceiver
        where TValue : unmanaged where TOptions : unmanaged, IMotionOptions
    {
        [SerializeField] SerializedScheduler schedulerType;
#if UNITY_EDITOR
#pragma warning disable 0169
        [SerializeField] bool additionalSettings;
#pragma warning restore 0169
#endif
        public void OnBeforeSerialize()
        {
            int index = Array.IndexOf(SerializedSchedulers.Values, Scheduler);
            if (index >= 0) schedulerType = (SerializedScheduler)index;
        }

        public void OnAfterDeserialize()
        {
            var values = SerializedSchedulers.Values;
            int index = (int)schedulerType;
            scheduler = index < values.Length ? values[index] : null;
        }
    }

    public static partial class MMotion
    {
        public static MotionBuilder<float, NoOptions, FloatMotionAdapter> Create(MotionSettings<float, NoOptions> settings)
            => Create<float, NoOptions, FloatMotionAdapter>(settings);

        public static MotionBuilder<double, NoOptions, DoubleMotionAdapter> Create(MotionSettings<double, NoOptions> settings)
            => Create<double, NoOptions, DoubleMotionAdapter>(settings);

        public static MotionBuilder<int, IntegerOptions, IntMotionAdapter> Create(MotionSettings<int, IntegerOptions> settings)
            => Create<int, IntegerOptions, IntMotionAdapter>(settings);

        public static MotionBuilder<long, IntegerOptions, LongMotionAdapter> Create(MotionSettings<long, IntegerOptions> settings)
            => Create<long, IntegerOptions, LongMotionAdapter>(settings);

        public static MotionBuilder<Vector2, NoOptions, Vector2MotionAdapter> Create(MotionSettings<Vector2, NoOptions> settings)
            => Create<Vector2, NoOptions, Vector2MotionAdapter>(settings);

        public static MotionBuilder<Vector3, NoOptions, Vector3MotionAdapter> Create(MotionSettings<Vector3, NoOptions> settings)
            => Create<Vector3, NoOptions, Vector3MotionAdapter>(settings);

        public static MotionBuilder<Vector4, NoOptions, Vector4MotionAdapter> Create(MotionSettings<Vector4, NoOptions> settings)
            => Create<Vector4, NoOptions, Vector4MotionAdapter>(settings);

        public static MotionBuilder<Quaternion, NoOptions, QuaternionMotionAdapter> Create(MotionSettings<Quaternion, NoOptions> settings)
            => Create<Quaternion, NoOptions, QuaternionMotionAdapter>(settings);

        public static MotionBuilder<Color, NoOptions, ColorMotionAdapter> Create(MotionSettings<Color, NoOptions> settings)
            => Create<Color, NoOptions, ColorMotionAdapter>(settings);

        public static MotionBuilder<Rect, NoOptions, RectMotionAdapter> Create(MotionSettings<Rect, NoOptions> settings)
            => Create<Rect, NoOptions, RectMotionAdapter>(settings);

        public static MotionBuilder<TValue, TOptions, TAdapter> Create<TValue, TOptions, TAdapter>(MotionSettings<TValue, TOptions> settings)
            where TValue : unmanaged where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<TValue, TOptions>
        {
            if (settings == null) throw new ArgumentNullException(nameof(settings));
            var builder = Create<TValue, TOptions, TAdapter>(settings.StartValue, settings.EndValue, settings.Duration);
            try
            {
                builder.ImportEase(settings.Ease, settings.CustomEaseCurve);
                return builder.WithOptions(settings.Options).WithLoops(settings.Loops, settings.LoopType)
                    .WithDelay(settings.Delay, settings.DelayType, settings.SkipValuesDuringDelay)
                    .WithImmediateBind(settings.ImmediateBind).WithCancelOnError(settings.CancelOnError)
                    .WithScheduler(settings.Scheduler);
            }
            catch { builder.Dispose(); throw; }
        }
    }
}
