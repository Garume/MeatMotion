// Unity 7 also diagnoses directives in inactive branches. Suppress only this
// legacy guard so older Unity keeps its original development-build behavior.
#pragma warning disable UAC0009
#if UNITY_7000_0_OR_NEWER
#if UNITY_ENABLE_CHECKS || UNITY_EDITOR
#define LITMOTION_DEBUG
#endif
#elif DEVELOPMENT_BUILD || UNITY_EDITOR
#define LITMOTION_DEBUG
#endif
#pragma warning restore UAC0009

using System;
using System.Runtime.CompilerServices;
using MeatMotion.Bulk.Adapters;
using MeatMotion.Bulk.Collections;
using Unity.Collections;
using Unity.Mathematics;
using Unity.Collections.LowLevel.Unsafe;

namespace MeatMotion.Bulk
{
    internal record MotionDebugInfo
    {
        public object StartValue;
        public object EndValue;
        public object Options;
    }

    internal interface IMotionStorage
    {
        bool IsValid(MotionHandle handle);
        bool IsActive(MotionHandle handle);
        bool IsPlaying(MotionHandle handle);
        bool TryCancel(MotionHandle handle, bool checkIsInSequence = true);
        bool TryComplete(MotionHandle handle, bool checkIsInSequence = true);
        void Cancel(MotionHandle handle, bool checkIsInSequence = true);
        void Complete(MotionHandle handle, bool checkIsInSequence = true);
        void SetTime(MotionHandle handle, double time, bool checkIsInSequence = true);
        ref MotionData GetDataRef(MotionHandle handle, bool checkIsInSequence = true);
        ref MotionBinding GetBindingRef(MotionHandle handle, bool checkIsInSequence = true);
        MotionBindingExtra GetBindingExtra(MotionHandle handle);
        ref MotionCallbackData GetCallbackDataRef(MotionHandle handle, bool checkIsInSequence = true);
        void AddToSequence(MotionHandle handle, out double motionDuration, out float initialDelay);
        MotionDebugInfo GetDebugInfo(MotionHandle handle);
        void Reset();
        void ReleaseUpdateBuffers();
    }

    internal sealed class MotionStorage<TValue, TOptions, TAdapter> : IMotionStorage
        where TValue : unmanaged
        where TOptions : unmanaged, IMotionOptions
        where TAdapter : unmanaged, IMotionAdapter<TValue, TOptions>
    {
        const int InitialCapacity = 32;
        static readonly bool CanSkipEvaluationDuringSequenceDelay =
            typeof(TAdapter) == typeof(FloatMotionAdapter) || typeof(TAdapter) == typeof(DoubleMotionAdapter);

        public int Id { get; }
        public int Count => tail;
        internal int CustomEaseCount => customEaseCount;
        internal bool HasCurveAllocator { get; private set; }

        internal MotionData[] CoreArray => coreArray;
        internal MotionValues<TValue>[] ValuesArray => valuesArray;
        internal TOptions[] OptionsArray => optionsArray;
        internal MotionBinding[] BindingArray => bindingArray;
        internal MotionBindingColumns BindingColumns => bindingColumns;
        internal byte[] DispatchFlagsArray => dispatchFlagsArray;
        internal ref readonly int DispatchVersion => ref dispatchVersion;
        internal PropertyWriter<TValue> UniformWriter { get; private set; }

        readonly SparseSetCore sparseSetCore = new(InitialCapacity);
        // All columns share the same dense index.
        MotionData[] coreArray = new MotionData[InitialCapacity];
        MotionValues<TValue>[] valuesArray = new MotionValues<TValue>[InitialCapacity];
        TOptions[] optionsArray = new TOptions[InitialCapacity];
        MotionBinding[] bindingArray = new MotionBinding[InitialCapacity];
        // State1 and State2 of bindings with two or three states, made by the first such motion.
        MotionBindingColumns bindingColumns;
        // Callback data (OnComplete, OnCancel, OnLoopComplete, CancelOnError) is allocated by
        // the first motion that has any: bulk motions mostly have none, and the column is 32 bytes a motion. Until
        // then a read gets noCallbacks, a cleared value.
        MotionCallbackData[] callbackArray;
        readonly MotionCallbackData noCallbacks;
        byte[] dispatchFlagsArray = new byte[InitialCapacity];
        AllocatorHelper<RewindableAllocator> allocator;
        MotionCurve freeCurves;
        NativeArray<TValue> updateOutput;
        NativeList<int> updateCompletedIndices;
        int tail;
        int customEaseCount;
        int resetVersion;
        int layoutVersion;
        int dispatchVersion;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal void IncrementDispatchVersion() => dispatchVersion++;

        public MotionStorage(int id)
        {
            Id = id;
            RewindableAllocatorFactory.Initialize();
        }

        AllocatorManager.AllocatorHandle GetCurveAllocator()
        {
            if (!HasCurveAllocator)
            {
                allocator = RewindableAllocatorFactory.CreateAllocator();
                HasCurveAllocator = true;
            }

            return allocator.Allocator.Handle;
        }

        internal NativeArray<TValue> GetUpdateOutput(int count)
        {
            var capacity = updateOutput.Length;
            if (count > capacity || count <= capacity / 4)
            {
                ReleaseUpdateBuffers();
                // A separate allocation lets a shrink return memory without invalidating live curves.
                var newCapacity = math.max(count, math.ceilpow2(count));
                updateOutput = new NativeArray<TValue>(newCapacity, Allocator.Persistent, NativeArrayOptions.UninitializedMemory);
            }

            return updateOutput;
        }

        internal NativeList<int> GetUpdateCompletedIndices()
        {
            if (!updateCompletedIndices.IsCreated)
                updateCompletedIndices = new NativeList<int>(updateOutput.Length, Allocator.Persistent);
            else
                updateCompletedIndices.Clear();

            return updateCompletedIndices;
        }

        public void ReleaseUpdateBuffers()
        {
            if (updateOutput.IsCreated) updateOutput.Dispose();
            if (updateCompletedIndices.IsCreated) updateCompletedIndices.Dispose();
            updateOutput = default;
            updateCompletedIndices = default;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public Span<MotionData> GetCoreSpan() => coreArray.AsSpan();
        public Span<MotionValues<TValue>> GetValuesSpan() => valuesArray.AsSpan();
        public Span<TOptions> GetOptionsSpan() => optionsArray.AsSpan();
        public Span<byte> GetDispatchFlagsSpan() => dispatchFlagsArray.AsSpan();

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal ref MotionData.MotionState GetStateAt(int index) => ref coreArray[index].State;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal ref readonly MotionCallbackData GetCallbackDataAt(int index) => ref CallbacksOrNone(index);

        // Read-only, so the empty stand-in for a storage without the column is never written (GetCallbackDataRef
        // makes the column for writes).
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        ref readonly MotionCallbackData CallbacksOrNone(int index)
        {
            if (callbackArray != null) return ref callbackArray[index];
            return ref noCallbacks;
        }

        // A new column moves where callback data lives: the layout version tells code holding a reference to read it
        // again.
        [MethodImpl(MethodImplOptions.NoInlining)]
        void AllocateCallbacks()
        {
            layoutVersion++;
            dispatchVersion++;
            callbackArray = new MotionCallbackData[bindingArray.Length];
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        void AllocateBindingExtras(byte stateCount)
        {
            layoutVersion++;
            dispatchVersion++;
            bindingColumns.Second ??= new MotionBindingColumns.Slot[bindingArray.Length];
            if (stateCount == 3) bindingColumns.Third = new MotionBindingColumns.Slot[bindingArray.Length];
        }

        void SetBindingExtra(int index, byte stateCount, object state1, object state2)
        {
            if (stateCount < 2) return;
            if (bindingColumns.Second == null || (stateCount == 3 && bindingColumns.Third == null))
                AllocateBindingExtras(stateCount);
            bindingColumns.Second[index].Value = state1;
            if (stateCount == 3) bindingColumns.Third[index].Value = state2;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static bool HasCallbackData(in MotionBuilder<TValue, TOptions, TAdapter> builder) =>
            builder.CancelOnError || builder.OnLoopCompleteAction != null || builder.OnCompleteAction != null ||
            builder.OnCancelAction != null
#if LITMOTION_DEBUG
            || builder.DebugName != null
#endif
            ;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal void ClearDispatchFlag(int index) => dispatchFlagsArray[index] = 0;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void EnsureCapacity(int minimumCapacity)
        {
            if (bindingArray.Length < minimumCapacity)
                GrowStorage(minimumCapacity);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        void GrowStorage(int minimumCapacity)
        {
            layoutVersion++;
            dispatchVersion++;
            sparseSetCore.EnsureCapacity(minimumCapacity);
            ArrayHelper.EnsureCapacity(ref coreArray, minimumCapacity);
            ArrayHelper.EnsureCapacity(ref valuesArray, minimumCapacity);
            ArrayHelper.EnsureCapacity(ref optionsArray, minimumCapacity);
            ArrayHelper.EnsureCapacity(ref bindingArray, minimumCapacity);
            if (callbackArray != null) ArrayHelper.EnsureCapacity(ref callbackArray, minimumCapacity);
            if (bindingColumns.Second != null) ArrayHelper.EnsureCapacity(ref bindingColumns.Second, minimumCapacity);
            if (bindingColumns.Third != null) ArrayHelper.EnsureCapacity(ref bindingColumns.Third, minimumCapacity);
            ArrayHelper.EnsureCapacity(ref dispatchFlagsArray, minimumCapacity);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public MotionHandle Create(in MotionBuilder<TValue, TOptions, TAdapter> builder,
            in MotionBindData binding, MotionTimeKind timeKind = MotionTimeKind.Time)
        {
            return Create(in builder, binding.StateCount, binding.UpdateAction, binding.State0,
                binding.State1, binding.State2, timeKind);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public MotionHandle Create(in MotionBuilder<TValue, TOptions, TAdapter> builder,
            byte stateCount, object action, object state0, object state1, object state2,
            MotionTimeKind timeKind = MotionTimeKind.Time)
        {
            if (!builder.HasConfiguration && timeKind == MotionTimeKind.Time)
                return CreateDefault(in builder, stateCount, action, state0, state1, state2);

            return CreateConfigured(in builder, stateCount, action, state0, state1, state2, timeKind);
        }

        // Let CoreCLR decide whether to inline this path. Forcing it can also
        // increase code size at call sites with non-default settings.
#if !ENABLE_CORECLR
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
#endif
        MotionHandle CreateDefault(in MotionBuilder<TValue, TOptions, TAdapter> builder,
            byte stateCount, object action, object state0, object state1, object state2)
        {
            if (action == null)
            {
                var unboundIndex = tail;
                EnsureCapacity(unboundIndex + 1);
                builder.ReadValues(out valuesArray[unboundIndex]);
                return RegisterDefault(unboundIndex, builder.Duration);
            }

            builder.ReadValues(out var values);
            var duration = builder.Duration;
            var options = default(TOptions);
            if (builder.ImmediateBind)
            {
                var value = default(TAdapter).Evaluate(ref values.Start, ref values.End, ref options, new MotionEvaluationContext());
                InvokeBinding(stateCount, action, state0, state1, state2, in value);
            }

            var index = tail;
            EnsureCapacity(index + 1);
            valuesArray[index] = values;
            optionsArray[index] = options;
            ref var binding = ref bindingArray[index];
            binding.UpdateAction = action;
            if (state0 != null) binding.State0 = state0;
            SetBindingExtra(index, stateCount, state1, state2);
            coreArray[index].Parameters.BindingMeta = (byte)(MotionBindingMeta.HasUpdateAction | stateCount);

            return RegisterDefault(index, duration);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        MotionHandle RegisterDefault(int index, float duration)
        {
            // Unoccupied slots are cleared by removal and reset.
            ref var data = ref coreArray[index];
            data.State.Status = MotionStatus.Scheduled;
            data.Parameters.PlaybackSpeed = 1f;
            data.Parameters.Duration = duration;
            data.Parameters.Loops = 1;
            return Register(index);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static void InvokeBinding(byte stateCount, object action, object state0, object state1, object state2, in TValue value)
        {
            switch (stateCount)
            {
                case 0: UnsafeUtility.As<object, Action<TValue>>(ref action).Invoke(value); break;
                case 1: UnsafeUtility.As<object, Action<TValue, object>>(ref action).Invoke(value, state0); break;
                case 2: UnsafeUtility.As<object, Action<TValue, object, object>>(ref action).Invoke(value, state0, state1); break;
                case 3: UnsafeUtility.As<object, Action<TValue, object, object, object>>(ref action).Invoke(value, state0, state1, state2); break;
            }
        }

#if ENABLE_CORECLR
        [MethodImpl(CoreJit.OptimizeOnFirstCall)]
#endif
        MotionHandle CreateConfigured(in MotionBuilder<TValue, TOptions, TAdapter> builder,
            byte stateCount, object action, object state0, object state1, object state2, MotionTimeKind timeKind)
        {
            var parameters = new MotionData.MotionParameters
            {
                TimeKind = timeKind,
                Duration = builder.Duration,
                Delay = builder.Delay,
                DelayType = builder.DelayType,
                Ease = builder.Ease,
                Loops = builder.Loops,
                LoopType = builder.LoopType,
                PlaybackSpeed = 1f,
            };
            builder.ReadValues(out var values);
            var options = builder.Options;
            // A setter can edit the original builder or reset/grow this storage. Snapshot all inputs
            // before calling it, and acquire the destination row only after it returns.
            bool hasCallbacks = HasCallbackData(in builder);
            var callbacks = hasCallbacks ? new MotionCallbackData
            {
                CancelOnError = builder.CancelOnError,
                OnLoopCompleteAction = builder.OnLoopCompleteAction,
                OnCancelAction = builder.OnCancelAction,
                OnCompleteAction = builder.OnCompleteAction,
#if LITMOTION_DEBUG
                DebugName = builder.DebugName,
#endif
            } : default;
            parameters.BindingMeta = action != null
                ? (byte)(MotionBindingMeta.HasUpdateAction | stateCount)
                : (byte)0;
            if (builder.SkipValuesDuringDelay) parameters.BindingMeta |= MotionBindingMeta.SkipValuesDuringDelay;
            var immediateBind = builder.ImmediateBind && action != null;
            var hasCustomEase = parameters.Ease == Ease.CustomAnimationCurve;
            if (hasCustomEase)
            {
                var curve = builder.AnimationCurve;
                if (immediateBind)
                {
                    parameters.AnimationCurve = BindCurve(curve, stateCount, action, state0, state1, state2, ref values, ref options);
                }
                else
                {
                    parameters.AnimationCurve = MotionCurve.Create(ref freeCurves, GetCurveAllocator(), curve);
                }
            }
            else if (immediateBind)
            {
                InvokeImmediate(stateCount, action, state0, state1, state2, ref values, ref options, EaseStartValues.Get(parameters.Ease));
            }

            var index = tail;
            EnsureCapacity(index + 1);
            coreArray[index].State.Status = MotionStatus.Scheduled;
            coreArray[index].Parameters = parameters;
            valuesArray[index] = values;
            optionsArray[index] = options;
            ref var binding = ref bindingArray[index];
            binding.UpdateAction = action;
            binding.State0 = state0;
            SetBindingExtra(index, stateCount, state1, state2);
            // As in CreateDefault, RemoveAt and Reset leave empty slots clear, even in a storage
            // which previously had callbacks. A nested creation can have allocated the column.
            if (hasCallbacks)
            {
                if (callbackArray == null) AllocateCallbacks();
                callbackArray[index] = callbacks;
            }
            if (hasCustomEase) customEaseCount++;
            return Register(index);
        }

        // Built-in property tweens can capture the complete numeric configuration
        // without copying a general-purpose builder through every fluent call.
#if ENABLE_CORECLR
        [MethodImpl(CoreJit.OptimizeOnFirstCall)]
#endif
        internal MotionHandle CreateProperty<TTarget, TWriter>(TTarget target, TValue from, TValue to,
            in TweenTiming timing, MotionTimeKind timeKind, Action onComplete)
            where TTarget : class
            where TWriter : struct, ITweenWriter<TTarget, TValue>
        {
            var parameters = new MotionData.MotionParameters
            {
                Duration = timing.Duration,
                Ease = timing.Ease,
                Delay = timing.Delay,
                Loops = timing.Loops,
                LoopType = timing.LoopType,
                DelayType = timing.DelayType,
                TimeKind = timeKind,
                PlaybackSpeed = 1f,
                BindingMeta = MotionBindingMeta.HasUpdateAction | 1
            };
            if (timing.SkipValuesDuringDelay) parameters.BindingMeta |= MotionBindingMeta.SkipValuesDuringDelay;
            var values = new MotionValues<TValue> { Start = from, End = to };
            var options = default(TOptions);
            if (timing.ImmediateBind)
            {
                var value = default(TAdapter).Evaluate(ref values.Start, ref values.End, ref options,
                    new MotionEvaluationContext { Progress = EaseStartValues.Get(parameters.Ease) });
                default(TWriter).Write(target, value);
            }

            // The initial write can reset storage or schedule other tweens.
            int index = tail;
            EnsureCapacity(index + 1);
            coreArray[index].State.Status = MotionStatus.Scheduled;
            coreArray[index].Parameters = parameters;
            valuesArray[index] = values;
            optionsArray[index] = options;
            bindingArray[index].UpdateAction = PropertyWriter<TTarget, TValue, TWriter>.Setter;
            bindingArray[index].State0 = target;
            if (onComplete != null)
            {
                if (callbackArray == null) AllocateCallbacks();
                callbackArray[index].OnCompleteAction = onComplete;
            }
            return Register(index, PropertyWriter<TTarget, TValue, TWriter>.Instance);
        }

        // Snapshot the keys before invoking user code, which can edit the curve or
        // reset the entire dispatcher. Small key sets fit in a bounded stack buffer.
        [MethodImpl(MethodImplOptions.NoInlining)]
        MotionCurve BindCurve(UnityEngine.AnimationCurve curve, byte stateCount, object action,
            object state0, object state1, object state2, ref MotionValues<TValue> values, ref TOptions options)
        {
            var count = curve.length;
            if (count > 16)
            {
                using var snapshot = new UnsafeAnimationCurve(curve, Allocator.Temp);
                InvokeImmediate(stateCount, action, state0, state1, state2, ref values, ref options, curve.Evaluate(0f));
                return MotionCurve.Create(ref freeCurves, GetCurveAllocator(), in snapshot);
            }

            Span<UnityEngine.Keyframe> keys = stackalloc UnityEngine.Keyframe[count];
            if (count > 0) curve.GetKeys(keys);
            var pre = curve.preWrapMode;
            var post = curve.postWrapMode;
            InvokeImmediate(stateCount, action, state0, state1, state2, ref values, ref options, curve.Evaluate(0f));
            return MotionCurve.Create(ref freeCurves, GetCurveAllocator(), keys, pre, post);
        }

        static void InvokeImmediate(byte stateCount, object action, object state0, object state1, object state2,
            ref MotionValues<TValue> values, ref TOptions options, float progress)
        {
            var value = default(TAdapter).Evaluate(ref values.Start, ref values.End, ref options,
                new MotionEvaluationContext { Progress = progress });
            InvokeBinding(stateCount, action, state0, state1, state2, in value);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        MotionHandle Register(int index, PropertyWriter<TValue> writer = null)
        {
            // One writer can handle the whole group only while every row agrees.
            // On a mix, fall back to ordinary per-row bindings until the group empties.
            if (index == 0)
            {
                UniformWriter = writer;
                if (writer == null && (coreArray[0].Parameters.BindingMeta & MotionDispatchFlags.SetterMask)
                    == (MotionDispatchFlags.InvokeSetter | 1))
                    UniformWriter = CommonSetter<TValue>.Instance;
            }
            else if (UniformWriter != null && UniformWriter != writer)
            {
                // A generated writer is identified by its closed generic type.
                // Ordinary one-state bindings may share only the same delegate object.
                if (writer != null || UniformWriter != CommonSetter<TValue>.Instance ||
                    !ReferenceEquals(bindingArray[index].UpdateAction, bindingArray[0].UpdateAction))
                    UniformWriter = null;
            }
            var sparseIndex = sparseSetCore.Alloc(index);
            tail = index + 1;
            return new MotionHandle
            {
                Index = sparseIndex.Index,
                Version = sparseIndex.Version,
                StorageId = Id,
            };
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        unsafe void RemoveAt(int denseIndex, TValue* outputPtr)
        {
            if (customEaseCount > 0 && coreArray[denseIndex].Parameters.Ease == Ease.CustomAnimationCurve)
            {
                coreArray[denseIndex].Parameters.AnimationCurve.Return(ref freeCurves);
                customEaseCount--;
            }
            tail--;

            // swap elements
            coreArray[denseIndex] = coreArray[tail];
            coreArray[tail] = default;
            valuesArray[denseIndex] = valuesArray[tail];
            valuesArray[tail] = default;
            optionsArray[denseIndex] = optionsArray[tail];
            optionsArray[tail] = default;
            bindingArray[denseIndex] = bindingArray[tail];
            bindingArray[tail] = default;
            if (bindingColumns.Second != null)
            {
                bindingColumns.Second[denseIndex] = bindingColumns.Second[tail];
                bindingColumns.Second[tail] = default;
            }
            if (bindingColumns.Third != null)
            {
                bindingColumns.Third[denseIndex] = bindingColumns.Third[tail];
                bindingColumns.Third[tail] = default;
            }
            if (callbackArray != null)
            {
                callbackArray[denseIndex] = callbackArray[tail];
                callbackArray[tail] = default;
            }
            var movedFlags = dispatchFlagsArray[tail];
            dispatchFlagsArray[denseIndex] = movedFlags;
            dispatchFlagsArray[tail] = 0;
            if (outputPtr != null && denseIndex != tail && (movedFlags & MotionDispatchFlags.InvokeSetter) != 0)
            {
                outputPtr[denseIndex] = outputPtr[tail];
            }

            sparseSetCore.RemoveAt(denseIndex, tail);
        }

        public unsafe void RemoveAll(NativeList<int> completedIndices)
        {
            layoutVersion++;
            dispatchVersion++;
            // A whole group often ends on the same frame. In that case there are no
            // survivors to move, and no output or dispatch flag needs to follow a swap.
            if (completedIndices.Length == tail)
            {
                ClearRows();
                return;
            }

            var indices = completedIndices.AsArray();
            // Translate every entry before swap removal changes the dense indices.
            for (int i = 0; i < indices.Length; i++)
            {
                indices[i] = sparseSetCore.GetSlotIndex(indices[i]);
            }

            var outputPtr = updateOutput.IsCreated ? (TValue*)updateOutput.GetUnsafePtr() : null;
            for (int i = 0; i < indices.Length; i++)
            {
                RemoveAt(sparseSetCore.GetSlotRefUnchecked(indices[i]).DenseIndex, outputPtr);
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool IsValid(MotionHandle handle)
        {
            ref var slot = ref sparseSetCore.GetSlotRefUnchecked(handle.Index);
            if (IsDenseIndexOutOfRange(slot.DenseIndex)) return false;
            if (IsInvalidVersion(slot.Version, handle)) return false;
            return true;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool IsActive(MotionHandle handle)
        {
            ref var slot = ref sparseSetCore.GetSlotRefUnchecked(handle.Index);
            if (IsDenseIndexOutOfRange(slot.DenseIndex)) return false;
            if (IsInvalidVersion(slot.Version, handle)) return false;

            ref var state = ref coreArray[slot.DenseIndex].State;
            return state.Status is MotionStatus.Scheduled or MotionStatus.Delayed or MotionStatus.Playing ||
                (state.Status is MotionStatus.Completed && state.IsPreserved);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool IsPlaying(MotionHandle handle)
        {
            ref var slot = ref sparseSetCore.GetSlotRefUnchecked(handle.Index);
            if (IsDenseIndexOutOfRange(slot.DenseIndex)) return false;
            if (IsInvalidVersion(slot.Version, handle)) return false;

            ref var state = ref coreArray[slot.DenseIndex].State;
            return state.Status is MotionStatus.Scheduled or MotionStatus.Delayed or MotionStatus.Playing;
        }

        public bool TryCancel(MotionHandle handle, bool checkIsInSequence = true)
        {
            return TryCancelCore(handle, checkIsInSequence) == 0;
        }

        public void Cancel(MotionHandle handle, bool checkIsInSequence = true)
        {
            switch (TryCancelCore(handle, checkIsInSequence))
            {
                case 1:
                    Error.MotionNotExists();
                    return;
                case 2:
                    Error.MotionHasBeenCanceledOrCompleted();
                    return;
                case 3:
                    Error.MotionIsInSequence();
                    return;
            }
        }

        int TryCancelCore(MotionHandle handle, bool checkIsInSequence)
        {
            ref var slot = ref sparseSetCore.GetSlotRefUnchecked(handle.Index);
            var denseIndex = slot.DenseIndex;
            if (IsDenseIndexOutOfRange(denseIndex) || IsInvalidVersion(slot.Version, handle))
            {
                return 1;
            }

            ref var state = ref coreArray[denseIndex].State;

            if (state.Status is MotionStatus.None or MotionStatus.Canceled ||
                (state.Status is MotionStatus.Completed && !state.IsPreserved))
            {
                return 2;
            }

            if (checkIsInSequence && state.IsInSequence)
            {
                return 3;
            }

            state.Status = MotionStatus.Canceled;
            dispatchFlagsArray[denseIndex] = 0;

            ref readonly var callbacks = ref CallbacksOrNone(denseIndex);
            callbacks.InvokeOnCancel();

            return 0;
        }

        public bool TryComplete(MotionHandle handle, bool checkIsInSequence = true)
        {
            return TryCompleteCore(handle, checkIsInSequence) == 0;
        }

        public void Complete(MotionHandle handle, bool checkIsInSequence = true)
        {
            switch (TryCompleteCore(handle, checkIsInSequence))
            {
                case 1:
                    Error.MotionNotExists();
                    return;
                case 2:
                    Error.MotionHasBeenCanceledOrCompleted();
                    return;
                case 3:
                    Error.MotionIsInSequence();
                    return;
                case 4:
                    throw new InvalidOperationException("Complete was ignored because it is not possible to complete a motion that loops infinitely. If you want to end the motion, call Cancel() instead.");
            }
        }

        int TryCompleteCore(MotionHandle handle, bool checkIsInSequence)
        {
            var slot = sparseSetCore.GetSlotRefUnchecked(handle.Index);
            var denseIndex = slot.DenseIndex;

            if (IsDenseIndexOutOfRange(denseIndex) || IsInvalidVersion(slot.Version, handle))
            {
                return 1;
            }

            ref var dataRef = ref coreArray[denseIndex];
            ref var state = ref dataRef.State;
            ref var parameters = ref dataRef.Parameters;

            if (state.Status is MotionStatus.None or MotionStatus.Canceled or MotionStatus.Completed)
            {
                return 2;
            }

            if (checkIsInSequence && state.IsInSequence)
            {
                return 3;
            }

            if (parameters.Loops < 0)
            {
                return 4;
            }

            dispatchFlagsArray[denseIndex] = 0;
            dataRef.Complete(out var progress);
            var result = Evaluate(denseIndex, state.Time, progress);
            var completedLoopsBeforeSetter = state.CompletedLoops;
            var prevCompletedLoopsBeforeSetter = state.PrevCompletedLoops;
            var versionBeforeCallbacks = resetVersion;
            // Keep the original callbacks available if user code removes this row.
            MotionCallbackData snapshot = default;
            ref readonly var callbacks = ref snapshot;
            callbacks = ref CallbacksOrNone(denseIndex);

            if ((parameters.BindingMeta & MotionBindingMeta.HasUpdateAction) != 0)
            {
                snapshot = callbacks;
                var layoutBeforeSetter = layoutVersion;
                try
                {
                    bindingArray[denseIndex].UpdateUnsafe((byte)(parameters.BindingMeta & MotionBindingMeta.StateCountMask), in result, bindingColumns, denseIndex);
                }
                catch (Exception ex)
                {
                    MotionDispatcher.GetUnhandledExceptionHandler()?.Invoke(ex);
                }

                if (layoutVersion != layoutBeforeSetter)
                {
                    denseIndex = GetCurrentDenseIndex(handle, versionBeforeCallbacks);
                    callbacks = ref (denseIndex < 0 ? ref snapshot : ref CallbacksOrNone(denseIndex));
                    if (denseIndex >= 0) state = ref coreArray[denseIndex].State;
                }
            }

            if (callbacks.OnLoopCompleteAction != null &&
                (denseIndex < 0 ? completedLoopsBeforeSetter > prevCompletedLoopsBeforeSetter : state.WasLoopCompleted))
            {
                snapshot = callbacks;
                var layoutBeforeLoop = layoutVersion;
                callbacks.InvokeOnLoopComplete(denseIndex < 0 ? completedLoopsBeforeSetter : state.CompletedLoops);
                if (layoutVersion != layoutBeforeLoop)
                {
                    denseIndex = GetCurrentDenseIndex(handle, versionBeforeCallbacks);
                    callbacks = ref (denseIndex < 0 ? ref snapshot : ref CallbacksOrNone(denseIndex));
                }
            }

            callbacks.InvokeOnComplete();

            return 0;
        }

        int GetCurrentDenseIndex(MotionHandle handle, int versionBeforeCallbacks)
        {
            if (versionBeforeCallbacks != resetVersion) return -1;

            var slot = sparseSetCore.GetSlotRefUnchecked(handle.Index);
            if (IsDenseIndexOutOfRange(slot.DenseIndex) || IsInvalidVersion(slot.Version, handle)) return -1;

            return slot.DenseIndex;
        }

        public void SetTime(MotionHandle handle, double time, bool checkIsInSequence = true)
        {
            ref var slot = ref sparseSetCore.GetSlotRefUnchecked(handle.Index);

            var denseIndex = slot.DenseIndex;
            if (IsDenseIndexOutOfRange(denseIndex) || IsInvalidVersion(slot.Version, handle))
            {
                if (checkIsInSequence) Error.MotionNotExists();
                return;
            }

            ref var data = ref coreArray[denseIndex];
            ref var state = ref data.State;

            if (checkIsInSequence && state.IsInSequence) Error.MotionIsInSequence();
            if (!checkIsInSequence && state.Status is MotionStatus.Canceled or MotionStatus.Disposed) return;

            dispatchFlagsArray[denseIndex] = 0;
            var previousTime = state.Time;
            float progress;
            if (state.IsInSequence) data.UpdateSequence(time, out progress);
            else data.Update(time, out progress);

            var status = state.Status;
            ref var binding = ref bindingArray[denseIndex];

            var evaluationTime = time;
            var applyValue = status is MotionStatus.Playing or MotionStatus.Completed;
            if (status == MotionStatus.Delayed)
            {
                // The core row's binding meta holds the flag too (a delay sets it by default, so the callback
                // column, which may not exist, is not read for it).
                applyValue = (coreArray[denseIndex].Parameters.BindingMeta & MotionBindingMeta.SkipValuesDuringDelay) == 0;
                if (!applyValue && (state.IsInSequence || binding.State0 is MotionSequenceSource))
                {
                    applyValue = time < data.Parameters.Delay && previousTime >= data.Parameters.Delay &&
                        state.PrevStatus is MotionStatus.Playing or MotionStatus.Completed or MotionStatus.Delayed;
                    if (data.TryGetPreviousLoopEnd(time, out var endTime, out var endProgress))
                    {
                        evaluationTime = endTime;
                        progress = endProgress;
                        applyValue = true;
                    }
                }
            }

            var result = applyValue || !state.IsInSequence || !CanSkipEvaluationDuringSequenceDelay
                ? Evaluate(denseIndex, evaluationTime, progress)
                : default;
            if (applyValue)
            {
                var versionBeforeCallback = resetVersion;
                var layoutBeforeCallback = layoutVersion;
                var bindingMeta = data.Parameters.BindingMeta;
                if ((bindingMeta & MotionBindingMeta.HasUpdateAction) != 0)
                {
                    try
                    {
                        binding.UpdateUnsafe((byte)(bindingMeta & MotionBindingMeta.StateCountMask), in result, bindingColumns, denseIndex);
                    }
                    catch (Exception ex)
                    {
                        MotionDispatcher.GetUnhandledExceptionHandler()?.Invoke(ex);
                        var currentIndex = GetCurrentDenseIndex(handle, versionBeforeCallback);
                        if (currentIndex < 0) return;

                        ref var currentState = ref coreArray[currentIndex].State;
                        if (currentState.Status is MotionStatus.Canceled or MotionStatus.Disposed) return;

                        ref readonly var currentCallbacks = ref CallbacksOrNone(currentIndex);
                        if (currentCallbacks.CancelOnError)
                        {
                            currentState.Status = MotionStatus.Canceled;
                            dispatchFlagsArray[currentIndex] = 0;
                            currentCallbacks.InvokeOnCancel();
                            return;
                        }
                    }
                }

                // A setter or loop callback may grow the arrays, move the motion, register its first
                // awaiter, or replace this seek with another one. Check the original motion's live row.
                if (layoutVersion != layoutBeforeCallback)
                {
                    denseIndex = GetCurrentDenseIndex(handle, versionBeforeCallback);
                    if (denseIndex < 0) return;
                    state = ref coreArray[denseIndex].State;
                }
                if (state.Status != status || !state.Time.Equals(time)) return;

                if (state.WasLoopCompleted)
                {
                    var layoutBeforeLoop = layoutVersion;
                    CallbacksOrNone(denseIndex).InvokeOnLoopComplete(state.CompletedLoops);
                    if (layoutVersion != layoutBeforeLoop)
                    {
                        denseIndex = GetCurrentDenseIndex(handle, versionBeforeCallback);
                        if (denseIndex < 0) return;
                        state = ref coreArray[denseIndex].State;
                    }
                }

                if (status is MotionStatus.Completed && state.Status == status &&
                    state.Time.Equals(time) && state.WasStatusChanged)
                {
                    CallbacksOrNone(denseIndex).InvokeOnComplete();
                }
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        TValue Evaluate(int index, double time, float progress)
        {
            ref var values = ref valuesArray[index];
            return default(TAdapter).Evaluate(ref values.Start, ref values.End, ref optionsArray[index],
                new MotionEvaluationContext { Time = time, Progress = progress });
        }

        public void AddToSequence(MotionHandle handle, out double motionDuration, out float initialDelay)
        {
            ref var slot = ref GetSlotWithVarify(handle, true);
            ref var dataRef = ref coreArray[slot.DenseIndex];

            if (dataRef.State.Status is not MotionStatus.Scheduled)
            {
                throw new ArgumentException("Cannot add a running motion to a sequence.");
            }

            ref var parameters = ref dataRef.Parameters;
            motionDuration = parameters.TotalDuration;
            initialDelay = (parameters.BindingMeta & MotionBindingMeta.SkipValuesDuringDelay) != 0 ? Math.Max(0f, parameters.Delay) : 0f;
            if (double.IsInfinity(motionDuration))
            {
                throw new ArgumentException("Cannot add an infinitely looping motion to a sequence.");
            }

            dataRef.State.IsPreserved = true;
            dataRef.State.IsInSequence = true;
            dispatchFlagsArray[slot.DenseIndex] = 0;
        }

        // State1 and State2 of the motion's binding (cleared when the storage has no extra column).
        public MotionBindingExtra GetBindingExtra(MotionHandle handle)
        {
            ref var slot = ref GetSlotWithVarify(handle, false);
            return new MotionBindingExtra
            {
                State1 = bindingColumns.Second == null ? null : bindingColumns.Second[slot.DenseIndex].Value,
                State2 = bindingColumns.Third == null ? null : bindingColumns.Third[slot.DenseIndex].Value,
            };
        }

        public ref MotionBinding GetBindingRef(MotionHandle handle, bool checkIsInSequence = true)
        {
            ref var slot = ref GetSlotWithVarify(handle, checkIsInSequence);
            return ref bindingArray[slot.DenseIndex];
        }

        public ref MotionCallbackData GetCallbackDataRef(MotionHandle handle, bool checkIsInSequence = true)
        {
            ref var slot = ref GetSlotWithVarify(handle, checkIsInSequence);
            if (callbackArray == null) AllocateCallbacks();
            return ref callbackArray[slot.DenseIndex];
        }

        public ref MotionData GetDataRef(MotionHandle handle, bool checkIsInSequence = true)
        {
            ref var slot = ref GetSlotWithVarify(handle, checkIsInSequence);
            return ref coreArray[slot.DenseIndex];
        }

        public MotionDebugInfo GetDebugInfo(MotionHandle handle)
        {
            ref var slot = ref GetSlotWithVarify(handle, false);
            var index = slot.DenseIndex;
            return new()
            {
                StartValue = valuesArray[index].Start,
                EndValue = valuesArray[index].End,
                Options = optionsArray[index],
            };
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        ref SparseSetCore.Slot GetSlotWithVarify(MotionHandle handle, bool checkIsInSequence = true)
        {
            ref var slot = ref sparseSetCore.GetSlotRefUnchecked(handle.Index);
            if (IsDenseIndexOutOfRange(slot.DenseIndex)) Error.MotionNotExists();

            ref var dataRef = ref coreArray[slot.DenseIndex];

            if (IsInvalidVersion(slot.Version, handle) || dataRef.State.Status == MotionStatus.None)
            {
                Error.MotionNotExists();
            }

            if (checkIsInSequence && dataRef.State.IsInSequence)
            {
                Error.MotionIsInSequence();
            }

            return ref slot;
        }

        public void Reset()
        {
            resetVersion++;
            layoutVersion++;
            dispatchVersion++;
            ReleaseUpdateBuffers();
            ClearRows();
        }

        void ClearRows()
        {
            // RemoveAt already clears the unused suffix, including the reference columns.
            sparseSetCore.Reset(tail);
            coreArray.AsSpan(0, tail).Clear();
            valuesArray.AsSpan(0, tail).Clear();
            optionsArray.AsSpan(0, tail).Clear();
            bindingArray.AsSpan(0, tail).Clear();
            bindingColumns.Second?.AsSpan(0, tail).Clear();
            bindingColumns.Third?.AsSpan(0, tail).Clear();
            callbackArray?.AsSpan(0, tail).Clear();
            dispatchFlagsArray.AsSpan(0, tail).Clear();
            tail = 0;
            UniformWriter = null;
            customEaseCount = 0;
            freeCurves = default;
            if (HasCurveAllocator) allocator.Allocator.Rewind();
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        bool IsDenseIndexOutOfRange(int denseIndex)
        {
            return denseIndex < 0 || denseIndex >= tail;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static bool IsInvalidVersion(int version, MotionHandle handle)
        {
            return version <= 0 || version != handle.Version;
        }
    }
}
