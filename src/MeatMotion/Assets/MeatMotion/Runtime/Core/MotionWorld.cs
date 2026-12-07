using System;
using System.Collections.Generic;
using Unity.Collections.LowLevel.Unsafe;
using UnityEngine;

namespace MeatMotion
{
    /// <summary>Main-thread float and sequence scheduler. Explicit worlds advance only when Tick is called.</summary>
#if UNITY_6000_7_OR_NEWER
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup] // The worlds that hold motions. MotionUpdateDriver.EndSession resets them.
#endif
    public sealed class MotionWorld : IDisposable, IMotionScheduler
    {
        // A motion lives in a slot: a node, its MotionData and its time. Ended slots are reused.
        // FloatPages and ValuePages read the internal arrays of this class directly.
        internal MotionNode[] Slots = Array.Empty<MotionNode>();
        internal MotionData[] Data = Array.Empty<MotionData>();
        internal double[] Times = Array.Empty<double>();
        int slotCount, liveSlots;
        int[] freeSlots = Array.Empty<int>();
        int freeCount;
        int retiredSlot = -1;

        // The slots that Tick advances, in the order they were scheduled. A removed root leaves -1.
        // Root order is observable when bindings mutate other motions during a tick.
        internal int[] Roots = Array.Empty<int>();
        internal int RootCount;
        // Position of each slot in Roots, or -1. Kept beside the nodes so that moving roots stays in one array.
        int[] rootOf = Array.Empty<int>();
        int holes, firstHole = int.MaxValue;
        // Live roots per page, and how many pages hold only ended roots.
        int[] pageLive = Array.Empty<int>();
        int emptyPages;

        // What the page runners have learned about each run of MotionPage.Size roots.
        internal MotionPage[] Pages = Array.Empty<MotionPage>();
        // Any mutation interrupts a setter loop. Only the affected page loses its cached bindings.
        internal long Revision;
        // Scratch buffers for one page, allocated when a page first needs them.
        float[] floatSamples;
        double[] clockSamples;
        int[] loopSamples;
        Dictionary<Type, Array> valueSamples;

        // A handle finds its world by StorageId. Only worlds that hold a motion are registered.
        static readonly Dictionary<int, MotionWorld> liveWorlds = new();
        static int lastStorageId;
        static MotionWorld lastResolved;
        internal readonly int StorageId = checked(++lastStorageId);

        bool updating, disposed;
        internal bool IsDisposed => disposed;
        internal object AutomaticPhase;
        // The public default world also controls typed motions scheduled for its phase.
        internal MotionWorld[] ScheduledWorlds;

        internal static MotionNode Resolve(MotionHandle handle)
        {
            var world = lastResolved;
            if (world == null || world.StorageId != handle.StorageId)
            {
                if (!liveWorlds.TryGetValue(handle.StorageId, out world)) return null;
                lastResolved = world;
            }
            if ((uint)handle.Index >= (uint)world.slotCount) return null;
            var node = world.Slots[handle.Index];
            return node.Valid && node.Version == handle.Version ? node : null;
        }

        // Ends every motion of every world without callbacks.
        internal static void ResetAll()
        {
            if (liveWorlds.Count == 0) return;
            // A world leaves the registry when its last motion ends.
            var worlds = new MotionWorld[liveWorlds.Count];
            liveWorlds.Values.CopyTo(worlds, 0);
            foreach (var world in worlds) world.ResetWithoutCallbacks();
        }

        internal ref int RootOf(int slot) => ref rootOf[slot];
        internal ref MotionData GetData(int slot) => ref Data[slot];
        internal ref double GetTime(int slot) => ref Times[slot];
        internal float[] FloatSamples => floatSamples ??= new float[MotionPage.Size];
        internal double[] ClockSamples => clockSamples ??= new double[MotionPage.Size];
        internal int[] LoopSamples => loopSamples ??= new int[MotionPage.Size];

        internal TValue[] GetValueSamples<TValue>()
        {
            valueSamples ??= new Dictionary<Type, Array>();
            if (!valueSamples.TryGetValue(typeof(TValue), out var buffer))
                valueSamples[typeof(TValue)] = buffer = new TValue[MotionPage.Size];
            return (TValue[])buffer;
        }

        internal void InvalidatePage(int rootIndex)
        {
            Revision++;
            int page = rootIndex / MotionPage.Size;
            if (rootIndex >= 0 && page < Pages.Length && Pages[page].Checked) Pages[page].Reset();
        }

        // A page that shares one clock records the shortest duration when it is built. A binding
        // that ended since then may still hold it, so this recomputes it over the live bindings
        // and returns the first root in [index, boundary) that ends at time, or boundary.
        internal int FirstEnding(ref MotionPage block, int index, int boundary, double time)
        {
            double earliest = double.PositiveInfinity;
            int stop = boundary;
            var exceptions = block.HasExceptions ? (FloatChannels)block.Channels : null;
            for (int i = block.Head; i < block.End; i++)
            {
                int slot = Roots[i];
                if (slot < 0 || (exceptions != null && exceptions.IsException(i % MotionPage.Size))) continue;
                double duration = Data[slot].Duration;
                if (duration < earliest) earliest = duration;
                if (i >= index && i < stop && !(time < duration)) stop = i;
            }
            block.EarliestEnd = earliest;
            return stop;
        }

        bool ShouldCompact => holes > 0 && (holes == RootCount || holes >= Math.Max(MotionPage.Size, RootCount / 8));

        public static MotionWorld Default => MotionUpdateDriver.World;

        public MotionWorld(int capacity = 0) => EnsureCapacity(capacity);

        public MotionHandle Schedule<TValue, TOptions, TAdapter>(ref MotionBuilder<TValue, TOptions, TAdapter> builder)
            where TValue : unmanaged
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<TValue, TOptions>
            => builder.SchedulePending(this, MotionTimeKind.Time);

        public void EnsureCapacity(int capacity)
        {
            if (disposed) throw new ObjectDisposedException(nameof(MotionWorld));
            if (capacity < 0) throw new ArgumentOutOfRangeException(nameof(capacity));
            if (Data.Length < capacity || Roots.Length < capacity) Revision++;
            if (Roots.Length < capacity) ResizeRoots(capacity);
            if (Data.Length < capacity) ResizeSlots(capacity);
            while (slotCount < capacity) ReturnToPool(NewNode());
        }

        // Reserved storage of one value type also makes its tracks, so scheduling into a fresh slot
        // allocates nothing. Slots added later, as the world grows, get one too.
        Func<ValueTrack> trackFactory;

        internal void PrepareTracks(Func<ValueTrack> create)
        {
            if (create == null) return;
            trackFactory = create;
            for (int i = 0; i < slotCount; i++) Slots[i].CachedTrack ??= create();
        }

        MotionNode NewNode()
        {
            if (slotCount == Data.Length)
                ResizeSlots(Math.Max(16, checked(Data.Length * 2)));
            var node = new MotionNode(this, slotCount);
            if (trackFactory != null) node.CachedTrack = trackFactory();
            rootOf[slotCount] = -1;
            Slots[slotCount++] = node;
            return node;
        }

        void ResizeSlots(int capacity)
        {
            Array.Resize(ref Data, capacity);
            Array.Resize(ref Times, capacity);
            Array.Resize(ref freeSlots, capacity);
            Array.Resize(ref Slots, capacity);
            Array.Resize(ref rootOf, capacity);
        }

        void ResizeRoots(int capacity)
        {
            Array.Resize(ref Roots, capacity);
            Array.Resize(ref pageLive, (capacity + MotionPage.Size - 1) / MotionPage.Size);
        }

        internal MotionNode Rent(double duration)
        {
            if (disposed) throw new ObjectDisposedException(nameof(MotionWorld));
            if (RootCount == Roots.Length)
            {
                if (ShouldCompact && !updating) Compact();
                if (RootCount == Roots.Length) ResizeRoots(Math.Max(16, checked(RootCount * 2)));
            }
            var node = freeCount == 0 ? NewNode() : Slots[freeSlots[--freeCount]];
            InvalidatePage(RootCount);
            if (liveSlots++ == 0) liveWorlds.Add(StorageId, this);
            node.Version = checked(node.Version + 1);
            node.Valid = true;
            node.Owned = node.Ended = node.Preserved = false;
            node.Speed = 1f;
            node.CompletedLoops = 0;
            node.Active = true;
            Data[node.Slot].Duration = duration;
            Times[node.Slot] = 0;
            // A page of ended roots becomes live again when the last page is appended to.
            if (pageLive[RootCount / MotionPage.Size]++ == 0 && RootCount % MotionPage.Size != 0) emptyPages--;
            rootOf[node.Slot] = RootCount;
            Roots[RootCount++] = node.Slot;
            return node;
        }

        internal void Retire(MotionNode node)
        {
            if (disposed || !node.Valid) { Free(node); return; }
            node.NextRetiredSlot = retiredSlot;
            retiredSlot = node.Slot;
        }

        void ReturnToPool(MotionNode node)
        {
            freeSlots[freeCount++] = node.Slot;
        }

        internal void Free(MotionNode node)
        {
            node.Valid = false;
            node.DebugName = null;
            if (--liveSlots == 0)
            {
                liveWorlds.Remove(StorageId);
                if (lastResolved == this) lastResolved = null;
            }
            if (!disposed)
            {
                // The node cleared its bindings when it ended.
                Data[node.Slot].Reclaim();
                ReturnToPool(node);
            }
        }

        void ReclaimRetired()
        {
            while (retiredSlot >= 0)
            {
                var node = Slots[retiredSlot];
                retiredSlot = node.NextRetiredSlot;
                Free(node);
            }
        }

        internal void DetachRoot(MotionNode node)
        {
            int index = rootOf[node.Slot];
            if (index < 0) return;
            int page = index / MotionPage.Size;
            if (--pageLive[page] == 0) emptyPages++;
            Revision++;
            firstHole = Math.Min(firstHole, index);
            Roots[index] = -1;
            if (page < Pages.Length)
            {
                ref var block = ref Pages[page];
                if (block.AcceptsHoles && index < block.End)
                {
                    block.Channels.ClearTarget(index % MotionPage.Size);
                    block.Sparse = true;
                    while (block.Head < block.End && Roots[block.Head] < 0) block.Head++;
                    if (block.Head == block.End) block.Reset();
                }
                else block.Reset();
            }
            rootOf[node.Slot] = -1;
            holes++;
        }

        void Compact()
        {
            int write = firstHole;
            int lastPage = (RootCount - 1) / MotionPage.Size;
            for (int read = firstHole; read < RootCount; read++)
            {
                int slot = Roots[read];
                if (slot < 0) continue;
                rootOf[slot] = write;
                Roots[write++] = slot;
            }
            RootCount = write;
            for (int page = firstHole / MotionPage.Size; page <= lastPage; page++)
            {
                if (page < Pages.Length) Pages[page].Reset();
                pageLive[page] = Math.Max(0, Math.Min(MotionPage.Size, RootCount - page * MotionPage.Size));
            }
            firstHole = int.MaxValue;
            holes = 0;
            emptyPages = 0;
        }

        // Removes the pages whose roots have all ended. Later pages move down whole, keeping
        // their order, their holes and their cached bindings.
        void DropEmptyPages()
        {
            int pages = (RootCount + MotionPage.Size - 1) / MotionPage.Size;
            int write = 0, kept = 0;
            Revision++;
            for (int page = 0; page < pages; page++)
            {
                int from = page * MotionPage.Size;
                int length = Math.Min(RootCount, from + MotionPage.Size) - from;
                if (pageLive[page] == 0)
                {
                    holes -= length;
                    if (page < Pages.Length) Pages[page].Reset();
                    continue;
                }
                kept = write * MotionPage.Size + length;
                if (write != page)
                {
                    int to = write * MotionPage.Size;
                    Array.Copy(Roots, from, Roots, to, length);
                    for (int i = to; i < to + length; i++)
                    {
                        int slot = Roots[i];
                        if (slot >= 0) rootOf[slot] = i;
                    }
                    pageLive[write] = pageLive[page];
                    pageLive[page] = 0;
                    if (page < Pages.Length)
                    {
                        // The vacated page takes over the storage of the page it replaces.
                        var moved = Pages[page];
                        var spare = Pages[write].Channels;
                        moved.Head += to - from;
                        moved.End += to - from;
                        Pages[write] = moved;
                        Pages[page] = new MotionPage { Channels = spare };
                    }
                    else if (write < Pages.Length) Pages[write].Reset();
                }
                write++;
            }
            RootCount = kept;
            emptyPages = 0;
            firstHole = int.MaxValue;
            if (holes > 0)
                for (int i = 0; i < RootCount; i++)
                    if (Roots[i] < 0) { firstHole = i; break; }
        }

        internal static void CheckTime(double value, string name)
        {
            if (!(value >= 0 && value <= double.MaxValue)) throw new ArgumentOutOfRangeException(name);
        }

        // Reference path for one binding at a time. It stops at the first root that needs Tick:
        // another kind of motion, special playback, or a binding that reaches its end.
        internal static void AdvanceIndividually(MotionWorld world, ref int index, int boundary, double dt)
        {
            var order = world.Roots;
            var all = world.Data;
            var stamps = world.Times;
            long version = world.Revision;
            var kind = all[order[index]].TimeKind;
            do
            {
                int slot = order[index];
                if (slot < 0) return;
                ref var item = ref all[slot];
                if (item.Advance < MotionAdvance.Float || item.Advance == MotionAdvance.Clock || item.SpecialPlayback || item.TimeKind != kind) return;
                double time = stamps[slot] + dt;
                if (time >= item.Duration || time < 0) return;
                if (item.Timed) world.Slots[slot].Seek(time, ticking: true);
                else
                {
                    stamps[slot] = time;
                    item.Started = true;
                    float t = item.EaseAt((float)(time / item.Duration));
                    float value = t == 1f ? item.To : item.From + (item.To - item.From) * t;
                    UnsafeUtility.As<Delegate, Action<float, object>>(ref item.Setter)(value, item.State);
                }
                index++;
                PageStats.CountIndividual();
                // User code may have replaced the arrays captured above.
            } while (index < boundary && world.Revision == version);
        }

        // Unbound motions only keep time. No user code runs, so the arrays cannot change.
        static void AdvanceClocks(MotionWorld world, ref int index, int count, double dt)
        {
            var order = world.Roots;
            var all = world.Data;
            var stamps = world.Times;
            var kind = all[order[index]].TimeKind;
            int i = index;
            do
            {
                int slot = order[i];
                if (slot >= 0)
                {
                    ref var item = ref all[slot];
                    if (item.Advance != MotionAdvance.Clock || item.SpecialPlayback || item.TimeKind != kind) break;
                    double time = stamps[slot] + dt;
                    if (!(time >= 0 && time < item.Duration)) break;
                    stamps[slot] = time;
                    item.Started = true;
                }
                i++;
            } while (i < count);
            index = i;
        }

        internal bool IsPageHead(int index)
        {
            int offset = index % MotionPage.Size;
            if (offset == 0) return true;
            int page = index / MotionPage.Size;
            if (page < Pages.Length && Pages[page].Compatible) return Pages[page].Head == index;
            int origin = index - offset;
            if (Roots[origin] >= 0 || Roots[index - 1] >= 0) return false;
            for (int i = origin + 1; i < index - 1; i++)
                if (Roots[i] >= 0) return false;
            return true;
        }

        public void Tick(double deltaTime)
        {
            CheckTime(deltaTime, nameof(deltaTime));
            TickScheduled(deltaTime);
            MotionUpdateDriver.NotifyAfterTick();
        }

        void TickScheduled(double deltaTime)
        {
            // A setter can dispose a typed world and schedule a replacement during this call.
            var scheduled = ScheduledWorlds;
            TickClocks(deltaTime, deltaTime, deltaTime);
            if (scheduled != null)
                foreach (var world in scheduled)
                    if (!world.IsDisposed) world.TickScheduled(deltaTime);
        }

        internal void TickClocks(double scaled, double unscaled, double realtime)
        {
            if (disposed) throw new ObjectDisposedException(nameof(MotionWorld));
            if (updating) throw new InvalidOperationException("Recursive Tick.");
            ReclaimRetired();
            updating = true;
            try
            {
                int count = RootCount;
                for (int i = 0; i < count && !disposed;)
                {
                    int slot = Roots[i];
                    if (slot < 0) { i++; continue; }
                    ref var current = ref Data[slot];
                    try
                    {
                        double dt = current.TimeKind == MotionTimeKind.Time ? scaled :
                            current.TimeKind == MotionTimeKind.UnscaledTime ? unscaled : realtime;
                        double time = Times[slot] + (current.SpecialPlayback ? dt * Slots[slot].Speed : dt);
                        if (!current.SpecialPlayback && (current.Setter != null || current.ClockOnly) && time >= 0 && time < current.Duration &&
                            (current.Advance != MotionAdvance.None || !current.Timed))
                        {
                            switch (current.Advance)
                            {
                                case MotionAdvance.Float:
                                    int first = i;
                                    FloatPages.Advance(this, ref i, count, dt);
                                    PageStats.CountFloat(i - first);
                                    continue;
                                case MotionAdvance.Clock: AdvanceClocks(this, ref i, count, dt); continue;
                                case MotionAdvance.Page: ((ValueTrack)current.State).Advance(this, ref i, count, dt); continue;
                            }
                            Times[slot] = time;
                            current.Started = true;
                            if (!current.ClockOnly) current.Apply((float)(time / current.Duration));
                        }
                        else
                        {
                            PageStats.CountSeek();
                            Slots[slot].Seek(time, ticking: true);
                        }
                    }
                    catch (Exception ex)
                    {
                        MotionDispatcher.Report(ex);
                        if (!disposed && Roots[i] >= 0 && Data[Roots[i]].CancelOnError) Slots[Roots[i]].Release(false);
                    }
                    i++;
                }
                if (ShouldCompact)
                {
                    // Motions that started together tend to end together and vacate whole pages.
                    if (emptyPages > 0 && (long)emptyPages * MotionPage.Size * 2 >= holes) DropEmptyPages();
                    if (ShouldCompact) Compact();
                }
            }
            finally { updating = false; }
        }

        public void Dispose()
        {
            if (disposed) return;
            Revision++;
            disposed = true;
            ReclaimRetired();
            if (ScheduledWorlds != null)
                foreach (var world in ScheduledWorlds) world.Dispose();
            for (int i = 0; i < slotCount; i++)
                if (Slots[i].Active && !Slots[i].Owned) Slots[i].Release(false);
            // Includes children of sequence builders which have never been run.
            for (int i = 0; i < slotCount; i++)
                if (Slots[i].Active) Slots[i].Release(false);
            RootCount = 0;
            Roots = Array.Empty<int>();
            Data = Array.Empty<MotionData>();
            Times = Array.Empty<double>();
            Pages = Array.Empty<MotionPage>();
            valueSamples = null;
            Slots = Array.Empty<MotionNode>();
            slotCount = 0;
            freeSlots = Array.Empty<int>();
            freeCount = 0;
        }

        public void CancelAll()
        {
            // Callbacks may create new motions and reuse slots during cancellation.
            var snapshot = new List<MotionHandle>(RootCount);
            CollectRoots(snapshot);
            if (ScheduledWorlds != null)
                foreach (var world in ScheduledWorlds) world.CollectRoots(snapshot);
            foreach (var handle in snapshot)
                if (handle.IsActive() && !handle.Node.Owned) handle.Cancel();
            if (!updating && holes > 0) Compact();
        }

        void CollectRoots(List<MotionHandle> snapshot)
        {
            for (int i = 0; i < RootCount; i++)
                if (Roots[i] >= 0) snapshot.Add(new MotionHandle(Slots[Roots[i]]));
        }

        internal void ResetWithoutCallbacks()
        {
            ReclaimRetired();
            for (int i = 0; i < slotCount; i++)
            {
                var node = Slots[i];
                if (node.Active) node.Abandon();
                else node.Valid = false; // A terminal callback can reset this world before Retire.
            }
            if (!updating && holes > 0) Compact();
        }
    }
}
