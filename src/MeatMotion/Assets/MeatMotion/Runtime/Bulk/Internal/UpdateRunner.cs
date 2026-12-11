#if ENABLE_CORECLR
using MotionUnsafe = System.Runtime.CompilerServices.Unsafe;
using MotionArrayPin = System.Runtime.InteropServices.GCHandle;
#else
using MotionUnsafe = Unity.Collections.LowLevel.Unsafe.UnsafeUtility;
using MotionArrayPin = System.UInt64;
#endif
using System;
using System.Runtime.CompilerServices;
using MeatMotion.Bulk.Adapters;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Jobs;

namespace MeatMotion.Bulk
{
    internal interface IUpdateRunner
    {
        JobHandle ScheduleUpdate(in MotionUpdateFrame frame);
        void FinalizeEvaluation();
        void ApplyUpdate(ulong order);
        void ApplyOverlapped(ulong order);
        void DiscardUpdate(ulong order);
        void Reset(double time, double unscaledTime, double realtime);
    }

    internal readonly struct MotionUpdateFrame
    {
        public readonly ulong Order;
        public readonly double Time;
        public readonly double UnscaledTime;
        public readonly double Realtime;
        public readonly bool CanOverlap;

        public MotionUpdateFrame(ulong order, double time, double unscaledTime, double realtime, bool canOverlap)
        {
            Order = order;
            Time = time;
            UnscaledTime = unscaledTime;
            Realtime = realtime;
            CanOverlap = canOverlap;
        }
    }

    internal static class MotionUpdateBatch
    {
        [ThreadStatic]
        static ulong updateOrder;

        public static void Update(ReadOnlySpan<IUpdateRunner> runners, double time, double unscaledTime, double realtime)
        {
            if (runners.IsEmpty) return;
            // A nested update (from a setter or callback during an overlapped apply) first finishes the outer one's jobs.
            MotionOverlap.Guard();
            var frame = new MotionUpdateFrame(++updateOrder, time, unscaledTime, realtime, runners.Length > 1);
            NativeList<JobHandle> jobs = default;
            try
            {
                foreach (var runner in runners)
                {
                    var job = runner.ScheduleUpdate(in frame);
                    if (job.Equals(default(JobHandle))) continue;
                    if (!jobs.IsCreated) jobs = new NativeList<JobHandle>(runners.Length, Allocator.Temp);
                    jobs.AddNoResize(job);
                }

                if (jobs.IsCreated)
                {
                    JobHandle.CompleteAll(jobs.AsArray());
                    // Compact all storages before a callback can reset or update another runner.
                    foreach (var runner in runners) runner.FinalizeEvaluation();
                }
                if (MotionOverlap.Pending)
                {
                    // Overlapped apply: each runner applies its chunks as they finish, in runner order; the storages
                    // are compacted after the last setter (or at the first storage call from a setter or callback).
                    MotionOverlap.Frames++;
                    foreach (var runner in runners) runner.ApplyOverlapped(frame.Order);
                    MotionOverlap.Sync();
                }
                foreach (var runner in runners) runner.ApplyUpdate(frame.Order);
            }
            catch
            {
                MotionOverlap.Sync();
                foreach (var runner in runners) runner.DiscardUpdate(frame.Order);
                throw;
            }
            finally
            {
                if (jobs.IsCreated) jobs.Dispose();
            }
        }
    }

    internal sealed class UpdateRunner<TValue, TOptions, TAdapter> : IUpdateRunner, IOverlapRunner
        where TValue : unmanaged
        where TOptions : unmanaged, IMotionOptions
        where TAdapter : unmanaged, IMotionAdapter<TValue, TOptions>
    {
        const int JobBatchSize = 16;
        const int FloatAndVector4RunThreshold = 1024;
        static readonly bool IsFloatOrVector4Adapter =
            typeof(TAdapter) == typeof(FloatMotionAdapter) || typeof(TAdapter) == typeof(Vector4MotionAdapter);

        readonly MotionStorage<TValue, TOptions, TAdapter> storage;

        double prevTime;
        double prevUnscaledTime;
        double prevRealtime;
        ulong currentUpdate;

        NativeArray<TValue> batchOutput;
        NativeList<int> batchCompletedIndices;
        JobHandle batchJob;
        MotionArrayPin corePin;
        MotionArrayPin valuesPin;
        MotionArrayPin optionsPin;
        MotionArrayPin dispatchFlagsPin;

        // Overlapped apply (BulkExperiments.OverlappedApply): [0] the chunk claim counter, [1 + c] chunk c done.
        int[] overlapCounters = new int[0];
        MotionArrayPin overlapCountersPin;
        unsafe int* overlapCountersPtr;
        unsafe TValue* overlapOutputPtr;
        bool overlapping;
        int overlapChunkSize;
        int overlapChunkCount;

        public UpdateRunner(MotionStorage<TValue, TOptions, TAdapter> storage, double time, double unscaledTime, double realtime)
        {
            this.storage = storage;
            prevTime = time;
            prevUnscaledTime = unscaledTime;
            prevRealtime = realtime;
        }

        public MotionStorage<TValue, TOptions, TAdapter> Storage => storage;
        bool RequiresScheduling(int count) => count > JobBatchSize &&
            (!IsFloatOrVector4Adapter || count > FloatAndVector4RunThreshold || storage.HasCustomEase);

        public unsafe JobHandle ScheduleUpdate(in MotionUpdateFrame frame)
        {
            // A nested update replaces output from the outer update's finished jobs.
            DiscardPendingUpdate();
            var job = BeginUpdate(in frame);
            var count = storage.Count;
            if (count == 0)
            {
                storage.ReleaseUpdateBuffers();
                return default;
            }

            batchOutput = storage.GetUpdateOutput(count);
            job.Output = batchOutput;
            var completedIndices = storage.GetUpdateCompletedIndices();
            job.CompletedIndexList = completedIndices.AsParallelWriter();
            bool schedule = RequiresScheduling(count);
            bool overlap = schedule && BulkExperiments.OverlappedApply;
            if (!schedule || (!frame.CanOverlap && !overlap))
            {
                EvaluateImmediately(job, count, schedule, completedIndices);
                return default;
            }

            batchCompletedIndices = completedIndices;
            job.CorePtr = (MotionData*)PinArray(storage.CoreArray, out corePin);
            job.ValuesPtr = (MotionValues<TValue>*)PinArray(storage.ValuesArray, out valuesPin);
            job.OptionsPtr = (TOptions*)PinArray(storage.OptionsArray, out optionsPin);
            job.DispatchFlagsPtr = (byte*)PinArray(storage.DispatchFlagsArray, out dispatchFlagsPin);
            if (overlap)
            {
                int size = Math.Max(JobBatchSize, BulkExperiments.OverlapChunkSize);
                int chunks = (count + size - 1) / size;
                if (overlapCounters.Length < chunks + 1) overlapCounters = new int[Math.Max(chunks + 1, overlapCounters.Length * 2)];
                else Array.Clear(overlapCounters, 0, chunks + 1);
                overlapCountersPtr = (int*)PinArray(overlapCounters, out overlapCountersPin);
                overlapChunkSize = size;
                overlapChunkCount = chunks;
                job.ClaimPtr = overlapCountersPtr;
                job.DonePtr = overlapCountersPtr + 1;
                job.ChunkSize = size;
                job.ChunkCount = chunks;
                job.RowCount = count;
                // Taken before scheduling: the safety checks refuse it while the job may write the array.
                overlapOutputPtr = (TValue*)batchOutput.GetUnsafePtr();
                int slots = Math.Min(chunks, Math.Max(1, Unity.Jobs.LowLevel.Unsafe.JobsUtility.JobWorkerCount));
                batchJob = job.Schedule(slots, 1);
                overlapping = true;
                MotionOverlap.Add(this);
                return default;
            }
            batchJob = job.Schedule(count, JobBatchSize);
            return batchJob;
        }

        public void FinalizeEvaluation()
        {
            // An overlapped update's jobs may still run: MotionOverlap.Sync finalizes it.
            if (overlapping) return;
            batchJob = default;
            ReleasePin(ref overlapCountersPin);
            ReleasePin(ref corePin);
            ReleasePin(ref valuesPin);
            ReleasePin(ref optionsPin);
            ReleasePin(ref dispatchFlagsPin);
            if (!batchCompletedIndices.IsCreated) return;
            var completedIndices = batchCompletedIndices;
            batchCompletedIndices = default;
            if (completedIndices.Length > 0) storage.RemoveAll(completedIndices);
        }

        public void ApplyUpdate(ulong order)
        {
            if (order != currentUpdate || !batchOutput.IsCreated) return;
            var output = batchOutput;
            batchOutput = default;
            InvokeDelegates(output, order);
        }

        public void DiscardUpdate(ulong order)
        {
            if (order == currentUpdate) DiscardPendingUpdate();
        }

        public void SyncOverlap()
        {
            overlapping = false;
            batchJob.Complete();
            FinalizeEvaluation();
        }

        void DiscardPendingUpdate()
        {
            if (overlapping) MotionOverlap.Sync();
            if (!batchOutput.IsCreated) return;
            batchJob.Complete();
            FinalizeEvaluation();
            batchOutput = default;
        }

        static unsafe void* PinArray<T>(T[] array, out MotionArrayPin pin) where T : unmanaged
        {
#if ENABLE_CORECLR
            // CoreCLR does not support Unity's GC unsafe embedding API.
            pin = MotionArrayPin.Alloc(array, System.Runtime.InteropServices.GCHandleType.Pinned);
            return (void*)pin.AddrOfPinnedObject();
#else
            return UnsafeUtility.PinGCArrayAndGetDataAddress(array, out pin);
#endif
        }

        static void ReleasePin(ref MotionArrayPin pin)
        {
#if ENABLE_CORECLR
            if (!pin.IsAllocated) return;
            pin.Free();
#else
            if (pin == 0) return;
            UnsafeUtility.ReleaseGCObject(pin);
#endif
            pin = default;
        }

        MotionUpdateJob<TValue, TOptions, TAdapter> BeginUpdate(in MotionUpdateFrame frame)
        {
            var job = new MotionUpdateJob<TValue, TOptions, TAdapter>
            {
                DeltaTime = frame.Time - prevTime,
                UnscaledDeltaTime = frame.UnscaledTime - prevUnscaledTime,
                RealDeltaTime = frame.Realtime - prevRealtime,
            };
            prevTime = frame.Time;
            prevUnscaledTime = frame.UnscaledTime;
            prevRealtime = frame.Realtime;
            currentUpdate = frame.Order;
            storage.IncrementDispatchVersion();
            return job;
        }

        unsafe void EvaluateImmediately(MotionUpdateJob<TValue, TOptions, TAdapter> job, int count,
            bool schedule, NativeList<int> completedIndices)
        {
            fixed (MotionData* corePtr = storage.GetCoreSpan())
            fixed (MotionValues<TValue>* valuesPtr = storage.GetValuesSpan())
            fixed (TOptions* optionsPtr = storage.GetOptionsSpan())
            fixed (byte* dispatchFlagsPtr = storage.GetDispatchFlagsSpan())
            {
                job.CorePtr = corePtr;
                job.ValuesPtr = valuesPtr;
                job.OptionsPtr = optionsPtr;
                job.DispatchFlagsPtr = dispatchFlagsPtr;
                if (schedule) job.Schedule(count, JobBatchSize).Complete();
                else job.Run(count);
            }

            if (completedIndices.Length > 0) storage.RemoveAll(completedIndices);
        }

        public unsafe void ApplyOverlapped(ulong order)
        {
            if (!overlapping || order != currentUpdate || !batchOutput.IsCreated)
            {
                ApplyUpdate(order);
                return;
            }

            var outputPtr = overlapOutputPtr;
            // Growth and compaction wait for a sync, so the arrays stay put while overlapping.
            var flagsArray = storage.DispatchFlagsArray;
            var bindings = storage.BindingArray;
            int* claim = overlapCountersPtr;
            int* done = overlapCountersPtr + 1;
            int count = storage.Count;
            bool allDone = false;
            int i = 0;
            for (int c = 0; c < overlapChunkCount; c++)
            {
                if (!allDone && System.Threading.Volatile.Read(ref done[c]) == 0)
                {
                    while (true)
                    {
                        // Nobody has claimed the chunk (the workers are busy): finish the job on this thread.
                        if (System.Threading.Volatile.Read(ref *claim) <= c)
                        {
                            batchJob.Complete();
                            allDone = true;
                            break;
                        }
                        if (System.Threading.Volatile.Read(ref done[c]) != 0) break;
                        System.Threading.Thread.SpinWait(8);
                    }
                }

                int end = Math.Min(count, (c + 1) * overlapChunkSize);
                for (; i < end; i++)
                {
                    byte flags = flagsArray[i];
                    if (flags == 0) continue;
                    int slot = storage.SlotAt(i);
                    if ((flags & MotionDispatchFlags.InvokeSetter) != 0)
                    {
                        try
                        {
                            ref var binding = ref bindings[i];
                            switch (flags & ~MotionDispatchFlags.EventMask)
                            {
                                case MotionDispatchFlags.InvokeSetter | 1:
                                    MotionUnsafe.As<object, Action<TValue, object>>(ref binding.UpdateAction).Invoke(outputPtr[i], binding.State0);
                                    break;
                                case MotionDispatchFlags.InvokeSetter | 0:
                                    MotionUnsafe.As<object, Action<TValue>>(ref binding.UpdateAction).Invoke(outputPtr[i]);
                                    break;
                                case MotionDispatchFlags.InvokeSetter | 2:
                                    MotionUnsafe.As<object, Action<TValue, object, object>>(ref binding.UpdateAction).Invoke(outputPtr[i], binding.State0, binding.State1);
                                    break;
                                case MotionDispatchFlags.InvokeSetter | 3:
                                    MotionUnsafe.As<object, Action<TValue, object, object, object>>(ref binding.UpdateAction).Invoke(outputPtr[i], binding.State0, binding.State1, binding.State2);
                                    break;
                            }
                        }
                        catch (Exception ex)
                        {
                            // The handler may call into the storages: sync first, then report at the row's place.
                            if (currentUpdate == order)
                            {
                                MotionOverlap.Sync();
                                int at = storage.DenseIndexOfSlot(slot);
                                // As the ordinary update: the row is still pending, so CancelOnError cancels it.
                                HandleUpdateException(at, order, ex);
                                if (currentUpdate == order) StripSetter(at);
                            }
                            else HandleUpdateException(i, order, ex);
                            ApplyUpdate(order);
                            return;
                        }
                        if (LeftOverlap(order))
                        {
                            if (currentUpdate == order) StripSetter(storage.DenseIndexOfSlot(slot));
                            ApplyUpdate(order);
                            return;
                        }
                        flags &= MotionDispatchFlags.EventMask;
                        flagsArray[i] = flags;
                        if (flags == 0) continue;
                    }

                    // Loop and completion callbacks, as InvokeWithEvents.
                    if ((flags & MotionDispatchFlags.NotifyLoop) != 0)
                    {
                        flagsArray[i] = (byte)(flags & ~MotionDispatchFlags.NotifyLoop);
                        storage.GetCallbackDataAt(i).InvokeOnLoopComplete(storage.GetStateAt(i).CompletedLoops);
                        if (LeftOverlap(order)) { ApplyUpdate(order); return; }
                        if (flagsArray[i] == 0) continue;
                    }
                    if ((flags & MotionDispatchFlags.NotifyComplete) != 0)
                    {
                        flagsArray[i] = 0;
                        storage.GetCallbackDataAt(i).InvokeOnComplete();
                        if (LeftOverlap(order)) { ApplyUpdate(order); return; }
                    }
                    flagsArray[i] = 0;
                }
            }

            // Every row is applied; the sync after the last runner compacts the storage.
            batchOutput = default;
        }

        // A setter or callback called into a storage (which synced the overlapped update) or ran a nested update or
        // reset (which superseded it).
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        bool LeftOverlap(ulong order) => !overlapping || currentUpdate != order;

        void StripSetter(int denseIndex)
        {
            if ((uint)denseIndex < (uint)storage.Count)
                storage.DispatchFlagsArray[denseIndex] &= MotionDispatchFlags.EventMask;
        }

        unsafe void InvokeDelegates(NativeArray<TValue> output, ulong order)
        {
            // A nested update or reset supersedes the remaining outputs for this runner.
            var outputPtr = (TValue*)output.GetUnsafePtr();
            var storage = this.storage;
            int count = storage.Count;
            int i = 0;

            while (i < count && currentUpdate == order)
            {
                var flagsArray = storage.DispatchFlagsArray;
                var bindings = storage.BindingArray;
                int dispatchVersion = storage.DispatchVersion;
                byte flags = 0;

#if ENABLE_CORECLR
                if ((uint)count > (uint)flagsArray.Length || (uint)count > (uint)bindings.Length)
                    ThrowIndexOutOfRange();

                ref byte flagRef = ref Unsafe.Add(ref GetArrayStart(flagsArray), (nint)(uint)i);
                ref MotionBinding binding = ref Unsafe.Add(ref GetArrayStart(bindings), (nint)(uint)i);
#endif

                try
                {
                    var valuePtr = outputPtr + i;
                    for (; i < count; i++, valuePtr++
#if ENABLE_CORECLR
                        , flagRef = ref Unsafe.Add(ref flagRef, 1), binding = ref Unsafe.Add(ref binding, 1)
#endif
                    )
                    {
#if ENABLE_CORECLR
                        flags = flagRef;
#else
                        flags = flagsArray[i];
#endif
                        if (flags == 0) continue;
                        if ((flags & MotionDispatchFlags.EventMask) != 0) break;

#if !ENABLE_CORECLR
                        ref var binding = ref bindings[i];
#endif
                        switch (flags)
                        {
                            case MotionDispatchFlags.InvokeSetter | 1:
                                MotionUnsafe.As<object, Action<TValue, object>>(ref binding.UpdateAction).Invoke(*valuePtr, binding.State0);
                                break;
                            case MotionDispatchFlags.InvokeSetter | 0:
                                MotionUnsafe.As<object, Action<TValue>>(ref binding.UpdateAction).Invoke(*valuePtr);
                                break;
                            case MotionDispatchFlags.InvokeSetter | 2:
                                MotionUnsafe.As<object, Action<TValue, object, object>>(ref binding.UpdateAction).Invoke(*valuePtr, binding.State0, binding.State1);
                                break;
                            case MotionDispatchFlags.InvokeSetter | 3:
                                MotionUnsafe.As<object, Action<TValue, object, object, object>>(ref binding.UpdateAction).Invoke(*valuePtr, binding.State0, binding.State1, binding.State2);
                                break;
                        }

                        // Resume with fresh array references unless a nested update superseded this one.
                        if (storage.DispatchVersion != dispatchVersion) break;
                    }
                }
                catch (Exception ex)
                {
                    HandleUpdateException(i, order, ex);
                    i++;
                    continue;
                }

                if (i == count) return;

                // Event dispatch handles callback exceptions, so let handler failures propagate.
                if ((flags & MotionDispatchFlags.EventMask) != 0) InvokeWithEvents(i, flags, outputPtr, order);
                i++;
            }
        }

#if ENABLE_CORECLR
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static ref T GetArrayStart<T>(T[] array)
        {
#if NET5_0_OR_GREATER
            return ref System.Runtime.InteropServices.MemoryMarshal.GetArrayDataReference(array);
#else
            // CoreCLR projects can still compile against .NET Standard 2.1.
            return ref array[0];
#endif
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        static void ThrowIndexOutOfRange() => throw new IndexOutOfRangeException();
#endif

        [MethodImpl(MethodImplOptions.NoInlining)]
        unsafe void InvokeWithEvents(int index, byte flags, TValue* outputPtr, ulong order)
        {
            if ((flags & MotionDispatchFlags.InvokeSetter) != 0)
            {
                try
                {
                    storage.BindingArray[index].UpdateUnsafe((byte)(flags & MotionDispatchFlags.StateCountMask), in outputPtr[index]);
                }
                catch (Exception ex)
                {
                    HandleUpdateException(index, order, ex);
                }
            }

            if (!IsPending(index, order)) return;
            bool notifyLoop = (flags & MotionDispatchFlags.NotifyLoop) != 0;
            bool notifyComplete = (flags & MotionDispatchFlags.NotifyComplete) != 0;
            if (notifyLoop)
                storage.GetCallbackDataAt(index).InvokeOnLoopComplete(storage.GetStateAt(index).CompletedLoops);
            if (notifyComplete && (!notifyLoop || IsPending(index, order)))
                storage.GetCallbackDataAt(index).InvokeOnComplete();
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        void HandleUpdateException(int index, ulong order, Exception ex)
        {
            MotionDispatcher.GetUnhandledExceptionHandler()?.Invoke(ex);
            if (IsPending(index, order) && storage.GetCallbackDataAt(index).CancelOnError)
            {
                storage.ClearDispatchFlag(index);
                storage.GetStateAt(index).Status = MotionStatus.Canceled;
                storage.GetCallbackDataAt(index).InvokeOnCancel();
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        bool IsPending(int index, ulong order) =>
            currentUpdate == order && storage.DispatchFlagsArray[index] != 0;

        public void Reset(double time, double unscaledTime, double realtime)
        {
            DiscardPendingUpdate();
            currentUpdate = 0;
            prevTime = time;
            prevUnscaledTime = unscaledTime;
            prevRealtime = realtime;
            storage.Reset();
        }
    }
}
