#if ENABLE_CORECLR
using MotionUnsafe = System.Runtime.CompilerServices.Unsafe;
#else
using MotionUnsafe = Unity.Collections.LowLevel.Unsafe.UnsafeUtility;
#endif
using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Jobs;

namespace MeatMotion.Bulk
{
    internal interface IUpdateRunner
    {
        double EstimatedWork { get; }
        unsafe JobHandle ScheduleUpdate(in MotionUpdateFrame frame, NumericGroups* groups);
        void FinalizeEvaluation();
        void ApplyUpdate(ulong order);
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
        public readonly int InlineLimit;

        public MotionUpdateFrame(ulong order, double time, double unscaledTime, double realtime, bool canOverlap, int inlineLimit)
        {
            Order = order;
            Time = time;
            UnscaledTime = unscaledTime;
            Realtime = realtime;
            CanOverlap = canOverlap;
            InlineLimit = inlineLimit;
        }
    }

    internal static class MotionUpdateBatch
    {
        // A single parallel job pays for waking workers and waiting for completion.
        // Concurrent jobs share that cost, so consider all active types in the same tick.
        const int SingleGroupLimit = 2048;
        const int CombinedLimit = 3072;
        const int SmallGroupLimit = 256;

        [ThreadStatic]
        static ulong updateOrder;

        static int GetInlineLimit(ReadOnlySpan<IUpdateRunner> runners, out bool canOverlap)
        {
            canOverlap = false;
            double total = 0;
            int groups = 0;
            foreach (var runner in runners)
            {
                double count = runner.EstimatedWork;
                if (count == 0) continue;
                if (total != 0) canOverlap = true;
                total += count;
                if (count > SmallGroupLimit) groups++;
                if (groups > 1 && total > CombinedLimit) return SmallGroupLimit;
            }
            // Waking a large worker pool has a higher fixed cost. Allow more work
            // to stay on this thread as the pool grows, up to the limits above.
            // Skip the native query when the outcome is independent of pool size.
            if (total <= 1024 || (runners.Length == 1 && total > SingleGroupLimit)) return SingleGroupLimit;
            int workers = Unity.Jobs.LowLevel.Unsafe.JobsUtility.JobWorkerCount;
            if (workers <= 0) return SingleGroupLimit;
            int allowance = workers * 128;
            if (groups > 1 && total > 1536 + allowance) return SmallGroupLimit;
            return Math.Min(SingleGroupLimit, 1024 + allowance);
        }

        public static unsafe void Update(ReadOnlySpan<IUpdateRunner> runners, double time, double unscaledTime, double realtime)
        {
            if (runners.IsEmpty) return;
            int inlineLimit = GetInlineLimit(runners, out bool overlap);
            var frame = new MotionUpdateFrame(++updateOrder, time, unscaledTime, realtime, overlap, inlineLimit);
            try
            {
                bool groupJobs = inlineLimit == SmallGroupLimit;
#if MEATMOTION_BULK_DIAGNOSTICS
                groupJobs &= BulkExperiments.GroupJobs;
#endif
                if (groupJobs)
                    EvaluateTogether(runners, in frame);
                else
                    Evaluate(runners, in frame, null);
                foreach (var runner in runners) runner.ApplyUpdate(frame.Order);
            }
            catch
            {
                foreach (var runner in runners) runner.DiscardUpdate(frame.Order);
                throw;
            }
        }

        // Do not keep the stack storage across callbacks, which may start a nested update.
        [MethodImpl(MethodImplOptions.NoInlining)]
        static unsafe void EvaluateTogether(ReadOnlySpan<IUpdateRunner> runners, in MotionUpdateFrame frame)
        {
            var entries = stackalloc NumericGroups.Entry[NumericGroups.Capacity];
            var jobs = stackalloc ulong[NumericGroups.Capacity * NumericGroups.Stride];
            var groups = new NumericGroups { Entries = entries, Payloads = jobs };
            Evaluate(runners, in frame, &groups);
        }

        static unsafe void Evaluate(ReadOnlySpan<IUpdateRunner> runners, in MotionUpdateFrame frame, NumericGroups* groups)
        {
            NativeList<JobHandle> jobs = default;
            try
            {
                foreach (var runner in runners)
                {
                    var job = runner.ScheduleUpdate(in frame, groups);
                    if (job.Equals(default(JobHandle))) continue;
                    if (!jobs.IsCreated) jobs = new NativeList<JobHandle>(runners.Length, Allocator.Temp);
                    jobs.AddNoResize(job);
                }

                bool grouped = groups != null && groups->Length > 0;
                // The pointers in the grouped job only live until EvaluateTogether returns.
                // All input arrays stay pinned until the last job has finished.
                if (grouped) groups->Schedule().Complete();
                if (jobs.IsCreated) JobHandle.CompleteAll(jobs.AsArray());
                if (grouped || jobs.IsCreated)
                {
                    foreach (var runner in runners) runner.FinalizeEvaluation();
                }
            }
            finally
            {
                if (jobs.IsCreated) jobs.Dispose();
            }
        }
    }

    internal sealed class UpdateRunner<TValue, TOptions, TAdapter> : IUpdateRunner
        where TValue : unmanaged
        where TOptions : unmanaged, IMotionOptions
        where TAdapter : unmanaged, IMotionAdapter<TValue, TOptions>
    {
        const int MinBatchSize = 16;
        static readonly InlineEvaluation.Kind Adapter = InlineEvaluation.Identify(typeof(MotionUpdateJob<TValue, TOptions, TAdapter>));

        readonly MotionStorage<TValue, TOptions, TAdapter> storage;

        double prevTime;
        double prevUnscaledTime;
        double prevRealtime;
        ulong currentUpdate;
        InlineEvaluation.EaseOrder evaluationOrder;

        NativeArray<TValue> batchOutput;
        NativeList<int> batchCompletedIndices;
        JobHandle batchJob;
        GCHandle corePin;
        GCHandle valuesPin;
        GCHandle optionsPin;
        GCHandle dispatchFlagsPin;

        public UpdateRunner(MotionStorage<TValue, TOptions, TAdapter> storage, double time, double unscaledTime, double realtime)
        {
            this.storage = storage;
            prevTime = time;
            prevUnscaledTime = unscaledTime;
            prevRealtime = realtime;
        }

        public MotionStorage<TValue, TOptions, TAdapter> Storage => storage;
        // A weighted curve can require a key search and iterative inversion of time.
        // A group of curves breaks even with jobs earlier (about 800 vs. 2,000 rows).
        // Estimate the cost of the mix instead of sending the group to jobs for one curve.
        public double EstimatedWork => storage.Count + 1.5 * storage.CustomEaseCount;

        bool RequiresScheduling(int count, int inlineLimit)
        {
            if (count <= MinBatchSize) return false;
#if MEATMOTION_BULK_DIAGNOSTICS
            if (BulkExperiments.RunThreshold >= 0) return count > BulkExperiments.RunThreshold;
#endif
            return Adapter == InlineEvaluation.Kind.Other || EstimatedWork > inlineLimit;
        }

        // With only one runner, allow two chunks per worker for load balancing before capping the batch size.
        // Concurrent runners already offer the workers independent jobs, so avoid splitting those jobs too finely.
        static int BatchSize(int count, bool canOverlap)
        {
#if MEATMOTION_BULK_DIAGNOSTICS
            int b = BulkExperiments.JobBatchSize;
            if (b > 0) return b;
#endif
            int workers = Unity.Jobs.LowLevel.Unsafe.JobsUtility.JobWorkerCount;
            int cap = workers <= 8 ? 64 : 256;
            if (canOverlap || workers <= 1) return cap;
            return Math.Max(MinBatchSize, Math.Min(cap, count / (2 * workers)));
        }

        public unsafe JobHandle ScheduleUpdate(in MotionUpdateFrame frame, NumericGroups* groups)
        {
            // A nested update replaces output from the outer update's finished jobs.
            DiscardPendingUpdate();
            var job = BeginUpdate(in frame);
            var count = storage.Count;
            if (count == 0)
            {
                evaluationOrder.Reset();
                storage.ReleaseUpdateBuffers();
                return default;
            }

            batchOutput = storage.GetUpdateOutput(count);
            job.Output = batchOutput;
            var completedIndices = storage.GetUpdateCompletedIndices();
            job.CompletedIndexList = completedIndices.AsParallelWriter();
            bool schedule = RequiresScheduling(count, frame.InlineLimit);
            if (!schedule || !frame.CanOverlap)
            {
                EvaluateImmediately(job, count, schedule, completedIndices);
                return default;
            }

            batchCompletedIndices = completedIndices;
            job.CorePtr = (MotionData*)PinArray(storage.CoreArray, out corePin);
            job.ValuesPtr = (MotionValues<TValue>*)PinArray(storage.ValuesArray, out valuesPin);
            job.OptionsPtr = (TOptions*)PinArray(storage.OptionsArray, out optionsPin);
            job.DispatchFlagsPtr = (byte*)PinArray(storage.DispatchFlagsArray, out dispatchFlagsPin);
            if (groups != null && groups->TryAdd(ref job, Adapter, count)) return default;
            batchJob = job.Schedule(count, BatchSize(count, true));
            return batchJob;
        }

        public void FinalizeEvaluation()
        {
            batchJob = default;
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
            var writer = storage.UniformWriter;
            if (writer != null) InvokePropertyWriter(writer, output, order);
            else InvokeDelegates(output, order);
        }

        public void DiscardUpdate(ulong order)
        {
            if (order == currentUpdate) DiscardPendingUpdate();
        }

        void DiscardPendingUpdate()
        {
            if (!batchOutput.IsCreated) return;
            batchJob.Complete();
            FinalizeEvaluation();
            batchOutput = default;
        }

        static unsafe void* PinArray<T>(T[] array, out GCHandle pin) where T : unmanaged
        {
            pin = GCHandle.Alloc(array, GCHandleType.Pinned);
            return (void*)pin.AddrOfPinnedObject();
        }

        static void ReleasePin(ref GCHandle pin)
        {
            if (!pin.IsAllocated) return;
            pin.Free();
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
                if (schedule) job.Schedule(count, BatchSize(count, false)).Complete();
                else if (Adapter != InlineEvaluation.Kind.Other)
                {
                    fixed (ushort* order = evaluationOrder.Get(corePtr, count, storage.LayoutVersion))
                    {
                        InlineEvaluation.Run(&job, count, Adapter, order);
                        // Swap removal changes the dense order. Preserve the old removal
                        // sequence when only a subset of the group was retired.
                        if (order != null && completedIndices.Length > 1 && completedIndices.Length < count)
                            completedIndices.AsArray().Sort();
                    }
                }
                else job.Run(count);
            }

            if (completedIndices.Length > 0) storage.RemoveAll(completedIndices);
        }

        unsafe void InvokePropertyWriter(PropertyWriter<TValue> writer, NativeArray<TValue> output, ulong order)
        {
            var values = (TValue*)output.GetUnsafePtr();
            int count = storage.Count;
            int index = 0;
            while (index < count && currentUpdate == order)
            {
                int version = storage.DispatchVersion;
                try
                {
                    writer.Write(storage.BindingArray, storage.DispatchFlagsArray, values,
                        ref index, count, in storage.DispatchVersion);
                }
                catch (Exception ex)
                {
                    HandleUpdateException(index, order, ex);
                    index++;
                    continue;
                }

                if (index == count || currentUpdate != order) return;
                if (storage.DispatchVersion != version) continue;
                InvokeWithEvents(index, storage.DispatchFlagsArray[index], values, order);
                index++;
            }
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
                // Made with a dispatch version change, so a nested creation that makes or grows it ends this pass.
                var extras = storage.BindingColumns;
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
                                MotionUnsafe.As<object, Action<TValue, object, object>>(ref binding.UpdateAction).Invoke(*valuePtr, binding.State0, extras.Second[i].Value);
                                break;
                            case MotionDispatchFlags.InvokeSetter | 3:
                                MotionUnsafe.As<object, Action<TValue, object, object, object>>(ref binding.UpdateAction).Invoke(
                                    *valuePtr, binding.State0, extras.Second[i].Value, extras.Third[i].Value);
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
                    storage.BindingArray[index].UpdateUnsafe((byte)(flags & MotionDispatchFlags.StateCountMask), in outputPtr[index], storage.BindingColumns, index);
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
            evaluationOrder.Reset();
            storage.Reset();
        }
    }
}
