using System;
using Unity.Collections.LowLevel.Unsafe;

namespace MeatMotion
{
    internal sealed class MotionNode
    {
        internal readonly MotionWorld World;
        internal readonly int Slot;
        // -1 when this node is owned by a sequence or is in the free pool.
        internal int RootIndex { get => World.RootOf(Slot); set => World.RootOf(Slot) = value; }
        internal int Version => World.States[Slot].Version;
        internal bool Valid { get => Has(SlotFlags.Valid); set => Set(SlotFlags.Valid, value); }
        string debugName;
        internal string DebugName
        {
            get => debugName;
            set { debugName = value; Set(SlotFlags.Named, value != null); }
        }
        internal int TrackingIndex = -1;
        internal MotionDebugger.TrackingState Tracking;
        internal MotionObserver Observers, LastObserver;
        // The continuation of the first await on the motion while no other observer is attached: most
        // awaited tweens have one, and keeping it apart spares an observer object and a virtual call.
        // It runs after the completion callback and before the observers attached after it.
        // It and the callbacks below live in the world's arrays (MotionWorld.Completions and the
        // others), so a motion with only
        // these needs no node until something else does.
        internal Action Awaiting
        {
            get => MotionWorld.CallbackOf(World.Awaits, Slot);
            set => World.SetCallback(ref World.Awaits, Slot, value);
        }
        // The motion's state lives in its slot (MotionWorld.States), which creation and pages reach
        // without reading the node.
        internal bool Active { get => Has(SlotFlags.Active); set => Set(SlotFlags.Active, value); }
        internal bool Owned { get => Has(SlotFlags.Owned); set => Set(SlotFlags.Owned, value); }
        internal bool Ended { get => Has(SlotFlags.Ended); set => Set(SlotFlags.Ended, value); }
        internal bool Preserved { get => Has(SlotFlags.Preserved); set => Set(SlotFlags.Preserved, value); }
        bool statusChanged { get => Has(SlotFlags.StatusChanged); set => Set(SlotFlags.StatusChanged, value); }
        bool advancedLoop { get => Has(SlotFlags.AdvancedLoop); set => Set(SlotFlags.AdvancedLoop, value); }
        bool lastSeekDelayed { get => Has(SlotFlags.LastSeekDelayed); set => Set(SlotFlags.LastSeekDelayed, value); }
        bool Has(SlotFlags flag) => (World.States[Slot].Flags & flag) != 0;
        void Set(SlotFlags flag, bool on)
        {
            ref var flags = ref World.States[Slot].Flags;
            flags = on ? flags | flag : flags & ~flag;
        }
        // 1 until PlaybackSpeed sets it; MotionWorld.Free sets it back to 1 for the slot's next motion.
        internal float Speed = 1f;
        internal ref MotionData Data => ref World.GetData(Slot);
        internal double Duration => Data.Duration;
        internal double Time => World.Elapsed(Slot);
        internal bool Started => World.StartedForUser(Slot);
        internal Action OnComplete
        {
            get => MotionWorld.CallbackOf(World.Completions, Slot);
            set => World.SetCallback(ref World.Completions, Slot, value);
        }
        internal Action OnCancel
        {
            get => MotionWorld.CallbackOf(World.Cancellations, Slot);
            set => World.SetCallback(ref World.Cancellations, Slot, value);
        }
        // The loop callback of a timed motion, with the other callbacks (MotionWorld.LoopCallbacks) rather
        // than in its timing (MotionWorld.Timings). SlotFlags.LoopCallback says the motion has one.
        internal Action<int> OnLoop
        {
            get => World.LoopCallbackOf(Slot);
            set => World.SetLoopCallback(Slot, value);
        }
        internal ref MotionTiming Timing => ref World.Timings[Slot];
        // Read and written through CompletedLoops: while a value timeline page holds the root, the
        // page's count is the current one (MotionWorld.PageLoops, ValueChannelsBase.Ahead).
        internal int LoopsField { get => World.States[Slot].Loops; set => World.States[Slot].Loops = value; }
        internal int CompletedLoops
        {
            get => World.CompletedLoops(Slot);
            set
            {
                LoopsField = value;
                var loops = World.PageLoops(Slot, out int at);
                if (loops != null) loops[at] = value;
            }
        }
        internal SequenceItem[] Children;
        internal bool CancelChildrenOnComplete;

        internal MotionNode(MotionWorld world, int slot) { World = world; Slot = slot; }

        internal void Abandon()
        {
            Active = false;
            if (TrackingIndex >= 0) MotionDebugger.Detach(this);
            World.DetachRoot(this);
            if (Children != null)
                foreach (var item in Children)
                    if (item.Handle.IsActive()) item.Handle.Node.Abandon();
            MotionObserver.Forget(this);
            Awaiting = null;
            ClearTrack();
            Data.Clear();
            OnLoop = null;
            OnComplete = null;
            OnCancel = null;
            Children = null;
            CancelChildrenOnComplete = false;
            World.Free(this);
        }

        internal void Seek(double time, bool ticking = false, bool force = false)
        {
            int generation = Version;
            ref var data = ref Data;
            data.Started = true;
            if (!ticking) World.ConfirmStart(Slot);
            // A tick seeks to the time it read from the slot (its start and the clock). Writing that back
            // as time minus the clock moved the start by a rounding error, so that a loop end falling on a
            // tick ended on another tick, or wrote another value, than on a page, which keeps the start.
            // Every tick computes the time as Elapsed does; the comparison only guards against one that
            // would not.
            if (!ticking || World.Elapsed(Slot) != time) World.SetTime(Slot, time);
            if (!data.Timed && !Ended && time >= 0 && time < data.Duration)
            {
                // An in-progress seek cannot cross a loop or terminal boundary.
                statusChanged = advancedLoop = lastSeekDelayed = false;
                if (data.Setter != null)
                    ApplySample(data.EaseAt((float)(time / data.Duration)), true, force, generation);
                else if (Children != null) SeekChildren(time);
                return;
            }
            bool wasEnded = Ended;
            double cursor = Math.Max(0, Math.Min(time, data.Duration));
            int previous = CompletedLoops;
            float progress = 0f;
            bool delayed = false;
            if (data.Timed)
            {
                progress = Timing.Sample(time, force, ref data, out int loops, out delayed, out bool ended);
                Ended = ended;
                CompletedLoops = loops;
            }
            else
            {
                Ended = time >= data.Duration;
                CompletedLoops = Ended ? 1 : 0;
            }
            // A setter may seek this very handle. Match the runner's sampled status and
            // the most recent seek's transition flags when dispatching its callbacks.
            bool sampledEnd = Ended;
            statusChanged = sampledEnd != wasEnded || delayed != lastSeekDelayed;
            lastSeekDelayed = delayed;
            bool sampledLoop = advancedLoop = CompletedLoops > previous;
            if (data.Timed)
            {
                bool write = !delayed || !Timing.SkipDelay;
                if (!data.ClockOnly) ApplySample(progress, write, force, generation);
                if (!Active || Version != generation) return;
                if ((ticking ? sampledLoop : advancedLoop) && (write || ticking))
                {
                    try { OnLoop?.Invoke(CompletedLoops); }
                    catch (Exception ex) { MotionDispatcher.Report(ex); }
                }
            }
            else if (data.Setter != null)
            {
                float t = data.Duration == 0 ? (Ended ? 1f : 0f) : (float)(cursor / data.Duration);
                ApplySample(data.EaseAt(t), true, force, generation);
            }
            else if (Children != null) SeekChildren(cursor);
            if (!Active || Version != generation || !sampledEnd) return;
            if (Ended && !Owned && !Preserved) Release(true);
            else if (statusChanged) NotifyTerminal(Tracking == null ? OnComplete : Tracking.OriginalOnCompleteCallback, true);
        }

        // A page ends a motion that has nothing hooked to it (MotionWorld.EndsPlain) in two steps
        // around its last write: MotionWorld.BeginPlainEnd sets what Seek sets for a motion that
        // reaches its end, without reaching the node unless the write ran user code that changed the
        // world. The rest of Seek after a last write that failed or changed the world. generation is the
        // motion's version before the write: user code there may have reset the world and reused the
        // slot for another motion, which this must not end.
        internal void FinishPlainEnd(bool failed, int generation)
        {
            if (Version != generation) return;
            if (failed && Active && Data.CancelOnError) Release(false);
            if (!Active || !Ended) return;
            if (!Owned && !Preserved) Release(true);
            else if (statusChanged) NotifyTerminal(Tracking == null ? OnComplete : Tracking.OriginalOnCompleteCallback, true);
        }

        // What Release calls after a page ended the motion itself (MotionWorld.EndPlain) when the only
        // things hooked to it are callbacks and observers (MotionWorld.HookCallbacks).
        internal void NotifyPlainEnd()
        {
            var action = OnComplete;
            OnComplete = null;
            OnCancel = null;
            OnLoop = null;
            NotifyTerminal(action, true);
        }

        // A sequence resamples every child, including clips already at their endpoint.
        // Keep repeat samples on the short path while still invoking every setter in order.
        internal void SeekChild(double time)
        {
            ref var data = ref Data;
            bool ended = time >= data.Duration;
            if (data.Timed || data.Setter == null || ended != Ended || double.IsNaN(time))
            {
                Seek(time);
                return;
            }

            int generation = Version;
            data.Started = true;
            World.SetTime(Slot, time);
            statusChanged = advancedLoop = lastSeekDelayed = false;
            float t = ended ? 1f : time <= 0 ? 0f : (float)(time / data.Duration);
            try
            {
                if (data.Ease != Easing.Linear || data.Curve != null) t = data.EaseAt(t);
                data.ApplyProgress(t, Slot);
            }
            catch (Exception ex)
            {
                MotionDispatcher.Report(ex);
                if (Active && Version == generation && Data.CancelOnError) Release(false);
            }
            // A setter can seek its own handle again and change the terminal transition.
            if (ended && Active && Version == generation && statusChanged)
                NotifyTerminal(Tracking == null ? OnComplete : Tracking.OriginalOnCompleteCallback, true);
        }

        internal void SeekChildren(double cursor)
        {
            int generation = Version;
            var items = Children;
            int i = items.Length - 1;
            // Unwind future clips before active clips write their values.
            while (i >= 0 && items[i].Start >= cursor)
            {
                items[i--].Seek(cursor);
                if (!Active || Version != generation) return;
            }
            for (int j = 0; j <= i; j++)
            {
                items[j].Seek(cursor);
                if (!Active || Version != generation) return;
            }
        }

        void ApplySample(float progress, bool write, bool force, int generation)
        {
            try
            {
                if (write) Data.ApplyProgress(progress, Slot);
                else if (Data.State is ValueTrack track) track.SampleSkipped(Slot, progress);
            }
            catch (Exception ex)
            {
                MotionDispatcher.Report(ex);
                if (!force && Active && Version == generation && Data.CancelOnError) Release(false);
            }
        }

        // Drops the target of the slot's value binding.
        void ClearTrack()
        {
            ref var data = ref Data;
            if (data.Stored) UnsafeUtility.As<object, ValueTrack>(ref data.State).Clear(Slot);
            else World.TrackOrNull(Slot)?.Clear(Slot);
        }

        internal void Release(bool completed)
        {
            if (!Active) return;
            Active = false;
            if (TrackingIndex >= 0) MotionDebugger.Detach(this);
            World.DetachRoot(this);
            var children = Children;
            var action = completed ? OnComplete : OnCancel;
            ClearTrack();
            Data.Retire();
            OnLoop = null;
            if (children == null && action == null && Observers == null && Awaiting == null)
            {
                // Nothing observes this motion: no user code runs.
                OnComplete = null; OnCancel = null; CancelChildrenOnComplete = false;
                World.Retire(this);
                return;
            }
            try
            {
                if (children != null)
                    foreach (var child in children)
                        if (child.Handle.IsActive()) child.Handle.Node.ReleaseChild(completed && !CancelChildrenOnComplete);
                NotifyTerminal(action, completed);
            }
            finally
            {
                OnComplete = null; OnCancel = null; Children = null; CancelChildrenOnComplete = false;
                World.Retire(this);
            }
        }

        void ReleaseChild(bool parentCompleted)
        {
            if (parentCompleted)
            {
                // Child endpoints have already been evaluated.
                if (TrackingIndex >= 0) MotionDebugger.Detach(this);
                OnComplete = null;
            }
            Release(parentCompleted);
        }

        void NotifyTerminal(Action callback, bool completed)
        {
            // Observers are one-shot: all of them are taken before user code runs.
            var awaiting = Awaiting;
            Awaiting = null;
            if (Observers == null)
            {
                if (callback != null) ManagedMotionData.Invoke(callback);
                if (awaiting != null) ManagedMotionData.Invoke(awaiting);
                return;
            }
            var pending = MotionObserver.Detach(this);
            try
            {
                ManagedMotionData.Invoke(callback);
                if (awaiting != null) ManagedMotionData.Invoke(awaiting);
            }
            finally { MotionObserver.Finish(pending, completed); }
        }

    }
}
