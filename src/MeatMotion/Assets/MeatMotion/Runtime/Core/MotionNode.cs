using System;

namespace MeatMotion
{
    internal sealed class MotionNode
    {
        internal readonly MotionWorld World;
        internal readonly int Slot;
        // -1 when this node is owned by a sequence or is in the free pool.
        internal int RootIndex { get => World.RootOf(Slot); set => World.RootOf(Slot) = value; }
        internal int Version;
        internal bool Valid;
        internal string DebugName;
        internal int TrackingIndex = -1;
        internal MotionDebugger.TrackingState Tracking;
        internal MotionObserver Observers, LastObserver;
        // The continuation of the first await on the motion while no other observer is attached: most
        // awaited tweens have one, and keeping it here spares an observer object and a virtual call.
        // It runs after the completion callback and before the observers attached after it.
        internal Action Awaiting;
        internal bool Active, Owned, Ended, Preserved;
        internal float Speed;
        internal ref MotionData Data => ref World.GetData(Slot);
        internal double Duration => Data.Duration;
        internal double Time => World.Elapsed(Slot);
        internal bool Started => World.StartedForUser(Slot);
        internal Action OnComplete, OnCancel;
        internal MotionTiming Timing;
        // Read and written through CompletedLoops: while a value timeline page holds the root, the
        // page's count is the current one (MotionWorld.PageLoops, ValueChannelsBase.Ahead).
        internal int LoopsField;
        internal int CompletedLoops
        {
            get
            {
                var loops = World.PageLoops(Slot, out int at);
                return loops != null ? loops[at] : LoopsField;
            }
            set
            {
                LoopsField = value;
                var loops = World.PageLoops(Slot, out int at);
                if (loops != null) loops[at] = value;
            }
        }
        bool statusChanged, advancedLoop, lastSeekDelayed;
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
            Data.Clear();
            Timing = default;
            World.Tracks[Slot]?.Clear();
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
            World.SetTime(Slot, time);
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
                progress = Timing.Sample(time, force, ref data, out int loops, out delayed, out Ended);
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
                    try { Timing.OnLoop?.Invoke(CompletedLoops); }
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
        // around its last write, setting what Seek sets for a motion that reaches its end. Only
        // writes reach the node unless the write ran user code that changed the world.
        internal void BeginPlainEnd()
        {
            Ended = true;
            // A value page also sets its own count (ValuePages.EndPlain); a float page holds none.
            LoopsField = 1;
            statusChanged = advancedLoop = true;
            lastSeekDelayed = false;
        }

        // The rest of Seek after a last write that failed or changed the world. generation is the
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
            Timing.OnLoop = null;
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
                data.ApplyProgress(t);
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
                if (write) Data.ApplyProgress(progress);
                else if (Data.State is ValueTrack track) track.SampleSkipped(progress);
            }
            catch (Exception ex)
            {
                MotionDispatcher.Report(ex);
                if (!force && Active && Version == generation && Data.CancelOnError) Release(false);
            }
        }

        internal void Release(bool completed)
        {
            if (!Active) return;
            Active = false;
            if (TrackingIndex >= 0) MotionDebugger.Detach(this);
            World.DetachRoot(this);
            var children = Children;
            var action = completed ? OnComplete : OnCancel;
            Data.Retire();
            World.Tracks[Slot]?.Clear();
            Timing.OnLoop = null;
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
