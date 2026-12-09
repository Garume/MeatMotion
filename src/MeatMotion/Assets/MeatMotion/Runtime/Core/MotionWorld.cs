using System;
using System.Runtime.CompilerServices;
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
        // Each slot's time base. A root's elapsed time is its base plus its time kind's clock times its
        // speed (Elapsed): a tick advances every root by adding the step to three clocks, and a page
        // reads its bindings' times without writing them back. A slot that is not a root (a sequence
        // child, or a root that ended) holds its elapsed time itself (Detach freezes it).
        internal double[] Times = Array.Empty<double>();
        // Scaled time, unscaled time and real time since the world was created, by MotionTimeKind.
        internal readonly double[] Clocks = new double[3];
        // During a tick, the roots in [AdvancedTo, tickEnd) have not been reached yet: their times are
        // still the ones before this step (Previous), as the handles and user code saw them before
        // the tick. A seek from a setter then advances such a root by the step when Tick reaches it,
        // as it would have if the seek had come before the tick. Outside a tick every root is advanced.
        internal int AdvancedTo = int.MaxValue;
        int tickEnd;
        readonly double[] previous = new double[3];
        // Roots that a value page marked Started before this tick reached them, as [begin, end) pairs:
        // the page advances the tweens created since the last tick from this tick on (ValuePages).
        // Until the tick reaches them, user code sees them as not started (MotionNode.Started), as it
        // would if Tick advanced them one at a time.
        int[] earlyStarts = Array.Empty<int>();
        int earlyStartCount;
        // What has been hooked to a slot's motion since it was created. 0: nothing; a page ends the
        // motion itself without reading its node (FloatPages.EndPlain). 4: only completion or cancel
        // callbacks and observers (await, waits); a float page also ends it itself, then calls them.
        // 2: a value track; a value page ends it itself (ValuePages.EndPlain), 3 once it has.
        // 1: anything else (a debugger record, a sequence, children, or callbacks on a value track);
        // the motion ends through Seek.
        internal byte[] Hooked = Array.Empty<byte>();
        // Each slot's version: MotionNode.Version while a motion holds the slot, one more once Free
        // has given the slot back, so that handles to the motion stop resolving without a write to
        // its node.
        internal int[] Versions = Array.Empty<int>();
        // Each slot's ValueTrack, kept for the next motion in the slot. Creation reads it instead of
        // the slot's node.
        internal ValueTrack[] Tracks = Array.Empty<ValueTrack>();
        int slotCount, liveSlots;
        // RootCount at the end of the last tick: later roots were created since (PrepareCreated).
        int settledRoots;
        // Free slots as a bit set, handed out lowest first. A last-in-first-out list would return
        // them in the order motions happened to end or be cancelled; after a while of natural
        // completion that order is random, and every later Rent and Tick touches the slot arrays
        // and nodes at random places (64,000 creations took about 3x longer on Mono).
        ulong[] freeBits = Array.Empty<ulong>();
        int freeCount, freeWord;
        // Slots of the motions that ended since the last tick, freed at the next tick.
        int[] retired = new int[16];
        int retiredCount;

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
        byte[] stopSamples;
        Dictionary<Type, Array> valueSamples;

        // A handle finds its world by StorageId. Only worlds that hold a motion are registered.
        static readonly Dictionary<int, MotionWorld> liveWorlds = new();
        static int lastStorageId;
        static MotionWorld lastResolved;
        internal readonly int StorageId = checked(++lastStorageId);

        bool updating, disposed;
        // Counts ticks; a page records the tick it last scanned for ends in (FirstEnding).
        internal long TickNumber;
        PageCarry pageCarry;
        // Samples taken on worker threads during a tick (PagePrecompute).
        internal PagePrecompute.Buffers Precomputed;
        internal PagePrecompute.Tuner PrecomputeTuner;
        internal bool IsDisposed => disposed;
        internal int SlotCount => slotCount;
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
            return world.Versions[handle.Index] == handle.Version && node.Valid ? node : null;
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

        // Marks the root at index Started for a page (see earlyStarts).
        internal void StartEarly(ref MotionData data, int index)
        {
            data.Started = true;
            if (!updating) return;
            if (earlyStartCount > 0 && earlyStarts[earlyStartCount - 1] == index)
            {
                earlyStarts[earlyStartCount - 1] = index + 1;
                return;
            }
            if (earlyStartCount + 2 > earlyStarts.Length) Array.Resize(ref earlyStarts, Math.Max(8, earlyStarts.Length * 2));
            earlyStarts[earlyStartCount++] = index;
            earlyStarts[earlyStartCount++] = index + 1;
        }

        // A seek from user code starts the motion in slot for real: it no longer counts as one a page
        // marked Started ahead of the update (see earlyStarts).
        internal void ConfirmStart(int slot)
        {
            if (earlyStartCount == 0) return;
            int root = rootOf[slot];
            if (root < AdvancedTo || root >= tickEnd) return;
            for (int i = 0; i < earlyStartCount; i += 2)
            {
                int first = earlyStarts[i], last = earlyStarts[i + 1];
                if (root < first || root >= last) continue;
                // Split [first, last) around root.
                if (earlyStartCount + 2 > earlyStarts.Length) Array.Resize(ref earlyStarts, earlyStarts.Length * 2);
                Array.Copy(earlyStarts, i + 2, earlyStarts, i + 4, earlyStartCount - i - 2);
                earlyStarts[i + 1] = root;
                earlyStarts[i + 2] = root + 1;
                earlyStarts[i + 3] = last;
                earlyStartCount += 2;
                return;
            }
        }

        // Whether the motion in slot has started, as user code sees it (see earlyStarts).
        internal bool StartedForUser(int slot)
        {
            if (!Data[slot].Started) return false;
            if (earlyStartCount == 0) return true;
            int root = rootOf[slot];
            if (root < AdvancedTo || root >= tickEnd) return true;
            for (int i = 0; i < earlyStartCount; i += 2)
                if (root >= earlyStarts[i] && root < earlyStarts[i + 1]) return false;
            return true;
        }

        // The loop counts of the value timeline page that holds this slot's root, and its place in
        // them, or null: there the page's count is the node's (ValueChannelsBase.Ahead).
        internal int[] PageLoops(int slot, out int at)
        {
            at = 0;
            int index = rootOf[slot];
            if (index < 0) return null;
            int page = index / MotionPage.Size;
            if (page >= Pages.Length) return null;
            ref var block = ref Pages[page];
            // A page that failed to build again (Compatible false) keeps the counts of its last build.
            if (!block.Checked || !block.Compatible || !block.Timeline || block.Float || index < block.Head || index >= block.End ||
                block.Channels is not ValueChannelsBase values || values.Loops == null || values.Owners == null)
                return null;
            at = index % MotionPage.Size;
            return values.Owners[at] == ValueChannelsBase.Owner(slot, Versions[slot]) ? values.Loops : null;
        }

        // Before roots move to other indices, the pages hand their loop counts back to the nodes.
        void FlushLoops(int firstPage, int lastPage)
        {
            for (int page = firstPage; page <= lastPage && page < Pages.Length; page++)
                Pages[page].Channels?.FlushLoops();
        }
        internal ref MotionData GetData(int slot) => ref Data[slot];
        internal double Elapsed(int slot)
        {
            int root = rootOf[slot];
            return root >= 0 ? Times[slot] + ClockFor(slot, root) * Rate(slot) : Times[slot];
        }
        internal void SetTime(int slot, double time)
        {
            int root = rootOf[slot];
            Times[slot] = root >= 0 ? time - ClockFor(slot, root) * Rate(slot) : time;
        }
        double ClockFor(int slot, int root)
        {
            int kind = (int)Data[slot].TimeKind;
            return root >= AdvancedTo && root < tickEnd ? previous[kind] : Clocks[kind];
        }
        // A root plays at 1 unless its playback is special (MotionHandle.PlaybackSpeed).
        double Rate(int slot) => Data[slot].SpecialPlayback ? Slots[slot].Speed : 1.0;
        internal float[] FloatSamples => floatSamples ??= new float[MotionPage.Size];
        internal double[] ClockSamples => clockSamples ??= new double[MotionPage.Size];
        internal int[] LoopSamples => loopSamples ??= new int[MotionPage.Size];
        // Per binding of a page run: set for one that leaves its range in this step.
        internal byte[] StopSamples => stopSamples ??= new byte[MotionPage.Size];
        internal static readonly byte[] NoStops = new byte[MotionPage.Size];
        int[] endSamples;
        internal int[] EndSamples => endSamples ??= new int[MotionPage.Size];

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
        // The first look in a tick scans the whole page and records the earliest end, which then
        // still counts the bindings that end in this tick. When Tick has ended one and comes back
        // to the page, the bindings before index have advanced, so only the rest is scanned.
        // A float page reads the durations from its own copy, in page order.
        internal int FirstEnding(ref MotionPage block, int index, int boundary, double time)
        {
            bool whole = block.ScanTick != TickNumber;
            block.ScanTick = TickNumber;
            double earliest = double.PositiveInfinity;
            int stop = boundary;
            var exceptions = block.HasExceptions ? (FloatChannels)block.Channels : null;
            var curves = (block.Channels as FloatChannels)?.Curves;
            int origin = block.Head - block.Head % MotionPage.Size;
            int end = whole ? block.End : boundary;
            for (int i = whole ? block.Head : index; i < end; i++)
            {
                int slot = Roots[i];
                if (slot < 0 || (exceptions != null && exceptions.IsException(i - origin))) continue;
                double duration = curves != null ? curves[i - origin].Duration : Data[slot].Duration;
                if (duration < earliest) earliest = duration;
                if (i >= index && i < stop && !(time < duration))
                {
                    stop = i;
                    if (!whole) break;
                }
            }
            if (whole) block.EarliestEnd = earliest;
            return stop;
        }

        // A quarter: carrying the pages through Compact (PageCarry) costs about as much as a quarter
        // more holes in the page runs, measured with tweens that end and are created again.
        bool ShouldCompact => holes > 0 && (holes == RootCount || holes >= Math.Max(MotionPage.Size, RootCount / 4));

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
            for (int i = 0; i < slotCount; i++)
                if (Tracks[i] == null) Tracks[i] = create();
        }

        MotionNode NewNode()
        {
            if (slotCount == Data.Length)
                ResizeSlots(Math.Max(16, checked(Data.Length * 2)));
            var node = new MotionNode(this, slotCount);
            if (trackFactory != null) Tracks[slotCount] = trackFactory();
            rootOf[slotCount] = -1;
            Slots[slotCount++] = node;
            return node;
        }

        void ResizeSlots(int capacity)
        {
            Array.Resize(ref Data, capacity);
            Array.Resize(ref Times, capacity);
            Array.Resize(ref freeBits, (capacity + 63) >> 6);
            Array.Resize(ref Slots, capacity);
            Array.Resize(ref rootOf, capacity);
            Array.Resize(ref Hooked, capacity);
            Array.Resize(ref Versions, capacity);
            Array.Resize(ref Tracks, capacity);
        }

        void ResizeRoots(int capacity)
        {
            Array.Resize(ref Roots, capacity);
            Array.Resize(ref pageLive, (capacity + MotionPage.Size - 1) / MotionPage.Size);
        }

        internal MotionNode Rent(double duration) => Rent(duration, out _);

        // Writes the node but reads nothing from it: a slot freed a tick or more ago rarely has its
        // node in the cache, and a world that keeps creating motions would wait for it on every one.
        // The caller reaches the slot's data and version through slot (Versions).
        internal MotionNode Rent(double duration, out int slot)
        {
            if (disposed) throw new ObjectDisposedException(nameof(MotionWorld));
            if (RootCount == Roots.Length)
            {
                if (ShouldCompact && !updating) Compact();
                if (RootCount == Roots.Length) ResizeRoots(Math.Max(16, checked(RootCount * 2)));
            }
            MotionNode node;
            if (freeCount == 0)
            {
                node = NewNode();
                slot = slotCount - 1;
            }
            else
            {
                // The lowest free slot. Written here rather than in a method of its own: the first
                // tweens of a world take new slots, so a method only called for a freed slot was
                // compiled when the first tween was created after others had ended, which took
                // about 0.3 ms under Mono and CoreCLR. freeWord never passes a word with a free slot.
                while (freeBits[freeWord] == 0) freeWord++;
                ulong bits = freeBits[freeWord];
                slot = (freeWord << 6) + BitScan.TrailingZeros(bits);
                freeBits[freeWord] = bits & (bits - 1);
                freeCount--;
                node = Slots[slot];
            }
            // The new root lies after the end of any page built so far: the page takes it later
            // (FloatPages.Extend) or is built again.
            Revision++;
            if (liveSlots++ == 0) liveWorlds.Add(StorageId, this);
            int version = checked(Versions[slot] + 1);
            Versions[slot] = version;
            node.Version = version;
            node.Valid = true;
            node.Owned = node.Ended = node.Preserved = false;
            node.Speed = 1f;
            // A new root lies after every page (PageLoops does not apply).
            node.LoopsField = 0;
            node.Active = true;
            Hooked[slot] = 0;
            Data[slot].Duration = duration;
            // Elapsed 0 in scaled time; a builder that picks another time kind sets it again (SetTime).
            Times[slot] = -Clocks[0];
            // A page of ended roots becomes live again when the last page is appended to.
            if (pageLive[RootCount / MotionPage.Size]++ == 0 && RootCount % MotionPage.Size != 0) emptyPages--;
            rootOf[slot] = RootCount;
            Roots[RootCount++] = slot;
            return node;
        }

        internal void Retire(MotionNode node)
        {
            if (disposed || !node.Valid) { Free(node, node.Slot); return; }
            if (retiredCount == retired.Length) Array.Resize(ref retired, retiredCount * 2);
            retired[retiredCount++] = node.Slot;
        }

        void ReturnToPool(MotionNode node) => ReturnToPool(node.Slot);

        void ReturnToPool(int slot)
        {
            int word = slot >> 6;
            freeBits[word] |= 1UL << (slot & 63);
            freeCount++;
            if (word < freeWord) freeWord = word;
        }

        internal void Free(MotionNode node) => Free(node, node.Slot);

        // Takes the slot from the caller: a node that ended in a page run is only written here.
        // Versions makes the motion's handles stale. Writing the node here is not needed for that,
        // but it brings the node into the cache in a short loop (ReclaimRetired), where the
        // processor fetches several nodes at once; Rent, which reuses the slot later in the frame,
        // would otherwise wait for each node on its own.
        void Free(MotionNode node, int slot)
        {
            node.Valid = false;
            node.DebugName = null;
            Versions[slot] = checked(Versions[slot] + 1);
            if (--liveSlots == 0)
            {
                liveWorlds.Remove(StorageId);
                if (lastResolved == this) lastResolved = null;
            }
            if (!disposed)
            {
                // A node released by Release cleared its bindings when it ended; one that a page
                // ended (EndPlain) clears them here.
                Data[slot].Clear();
                // So does its value track, which holds the target. Clearing it here, in the short loop
                // of ReclaimRetired, also brings it into the cache for Rent, which reuses the slot
                // later in the frame and writes the track again (MotionBuilder.ScheduleIn).
                if (Hooked[slot] == 3) Tracks[slot]?.Clear();
                ReturnToPool(slot);
            }
        }

        void ReclaimRetired()
        {
            // An array rather than a list through the nodes: the nodes are not read one after another,
            // so the processor can fetch several at once when many motions ended in the same tick.
            for (int i = 0; i < retiredCount; i++)
            {
                int slot = retired[i];
                Free(Slots[slot], slot);
            }
            retiredCount = 0;
        }

        // 1: user code observes the motion's end. 2: a value track that its end must clear (HookTrack).
        // 3: a value track that a page ended (EndPlainTrack), which Free clears.
        internal void Hook(MotionNode node) => Hooked[node.Slot] = 1;
        internal void Hook(int slot) => Hooked[slot] = 1;
        // A completion or cancel callback, or an observer (MotionObserver).
        internal void HookCallbacks(int slot)
        {
            byte hooked = Hooked[slot];
            if (hooked == 0) Hooked[slot] = 4;
            else if (hooked == 2) Hooked[slot] = 1;
        }
        internal void HookTrack(int slot)
        {
            if (Hooked[slot] == 0) Hooked[slot] = 2;
        }

        // Whether a float page may end the motion in slot itself (FloatPages.EndPlain), and whether it
        // then calls its callbacks and observers.
        internal bool EndsPlain(int slot) => (Hooked[slot] & 3) == 0 && trackFactory == null;
        internal bool EndsWithCallbacks(int slot) => Hooked[slot] == 4;
        // The same for a value track's motion on a value page (ValuePages.EndPlain), which clears the
        // track as Release does.
        internal bool EndsPlainValue(int slot) => Hooked[slot] == 2;

        // Ends the root at index, which a page run found in progress with nothing hooked to it, as
        // MotionNode.Release does after Seek: only writes reach the node. Its bindings are cleared
        // when the next tick frees the slot (Free), which writes the same data then anyway.
        // time is the elapsed time the binding ended at, which the slot keeps from here on.
        // EndPlain for a motion with a value track (ValuePages.EndPlain): Free clears the track.
        internal void EndPlainTrack(MotionNode node, int slot, int index, double time)
        {
            Hooked[slot] = 3;
            EndPlain(node, slot, index, time);
        }

        internal void EndPlain(MotionNode node, int slot, int index, double time)
        {
            node.Active = false;
            Detach(slot, index, time);
            if (retiredCount == retired.Length) Array.Resize(ref retired, retiredCount * 2);
            retired[retiredCount++] = slot;
        }

        internal void DetachRoot(MotionNode node)
        {
            int index = rootOf[node.Slot];
            if (index < 0) return;
            Detach(node.Slot, index, Elapsed(node.Slot));
        }

        // From here on the slot keeps time, the elapsed time it left the roots at.
        void Detach(int slot, int index, double time)
        {
            int page = index / MotionPage.Size;
            if (--pageLive[page] == 0) emptyPages++;
            Revision++;
            firstHole = Math.Min(firstHole, index);
            if (page < Pages.Length && Pages[page].Channels is ValueChannelsBase held)
                held.FlushLoop(index % MotionPage.Size, Slots[slot]);
            Roots[index] = -1;
            if (page < Pages.Length)
            {
                ref var block = ref Pages[page];
                // A root after the end of a built page is not part of it yet.
                if (block.Checked && index >= block.End) { }
                else if (block.AcceptsHoles && index < block.End)
                {
                    block.Channels.ClearTarget(index % MotionPage.Size);
                    block.Sparse = true;
                    while (block.Head < block.End && Roots[block.Head] < 0) block.Head++;
                    if (block.Head == block.End) block.Reset();
                }
                else block.Reset();
            }
            Times[slot] = time;
            rootOf[slot] = -1;
            holes++;
        }

        // Moves the live roots left over the holes, in order. The pages from the first hole on take
        // their new roots from the pages they come from (PageCarry) or are built again later.
        void Compact()
        {
            int firstPage = firstHole / MotionPage.Size;
            int lastPage = (RootCount - 1) / MotionPage.Size;
            FlushLoops(firstPage, lastPage);
            var carry = pageCarry ??= new PageCarry();
            carry.Begin(this, firstPage, lastPage);
            int write = firstPage * MotionPage.Size;
            // Locals: Mono reads a field again at every use.
            var roots = Roots;
            var places = rootOf;
            int count = RootCount;
            for (int read = write; read < count;)
            {
                if (roots[read] < 0)
                {
                    read++;
                    continue;
                }
                // A run of live roots that stays in one old page and one new page moves together.
                int limit = Math.Min(count, read + Math.Min(MotionPage.Size - read % MotionPage.Size,
                    MotionPage.Size - write % MotionPage.Size));
                int end = read + 1;
                while (end < limit && roots[end] >= 0) end++;
                for (int i = read; i < end; i++)
                {
                    int slot = roots[i];
                    int to = write + (i - read);
                    places[slot] = to;
                    roots[to] = slot;
                }
                carry.Move(this, read, write, end - read);
                write += end - read;
                read = end;
            }
            RootCount = write;
            settledRoots = 0; // Roots moved: PrepareCreated looks at every page.
            carry.End(this, lastPage);
            for (int page = firstPage; page <= lastPage; page++)
                pageLive[page] = Math.Max(0, Math.Min(MotionPage.Size, RootCount - page * MotionPage.Size));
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
            FlushLoops(0, pages - 1);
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
            settledRoots = 0; // Roots moved: PrepareCreated looks at every page.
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
        [MethodImpl(Jit.Optimized)]
        internal static void AdvanceIndividually(MotionWorld world, ref int index, int boundary, double dt)
        {
            var order = world.Roots;
            var all = world.Data;
            var stamps = world.Times;
            long version = world.Revision;
            var kind = all[order[index]].TimeKind;
            double clock = world.Clocks[(int)kind];
            do
            {
                world.AdvancedTo = index + 1;
                int slot = order[index];
                if (slot < 0) return;
                ref var item = ref all[slot];
                if (item.Advance < MotionAdvance.Float || item.Advance == MotionAdvance.Clock || item.TimeKind != kind ||
                    (item.SpecialPlayback && !(item.Scaled && item.Advance == MotionAdvance.Float))) return;
                double time = stamps[slot] + (item.Scaled ? clock * world.Slots[slot].Speed : clock);
                if (time >= item.Duration || time < 0) return;
                if (item.Timed) world.Slots[slot].Seek(time, ticking: true);
                else
                {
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
        [MethodImpl(Jit.Optimized)]
        static void AdvanceClocks(MotionWorld world, ref int index, int count, double dt)
        {
            var order = world.Roots;
            var all = world.Data;
            var stamps = world.Times;
            var kind = all[order[index]].TimeKind;
            double clock = world.Clocks[(int)kind];
            int i = index;
            do
            {
                int slot = order[i];
                if (slot >= 0)
                {
                    ref var item = ref all[slot];
                    if (item.Advance != MotionAdvance.Clock || item.SpecialPlayback || item.TimeKind != kind) break;
                    double time = stamps[slot] + clock;
                    if (!(time >= 0 && time < item.Duration)) break;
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

        [MethodImpl(Jit.Optimized)]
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
            TickNumber++;
            if (RootCount == 0)
            {
                // Nothing plays: only the clocks move, which a root created later measures from (Rent).
                Clocks[0] += scaled;
                Clocks[1] += unscaled;
                Clocks[2] += realtime;
                PagePrecompute.LetGo(this);
                return;
            }
            updating = true;
            // Every root advances here (Elapsed); the passes below read the new times.
            previous[0] = Clocks[0];
            previous[1] = Clocks[1];
            previous[2] = Clocks[2];
            Clocks[0] += scaled;
            Clocks[1] += unscaled;
            Clocks[2] += realtime;
            try
            {
                if (settledRoots < RootCount) PrepareCreated(scaled, unscaled, realtime);
                PagePrecompute.Start(this, scaled, unscaled, realtime);
                int count = RootCount;
                tickEnd = count;
                for (int i = 0; i < count && !disposed;)
                {
                    AdvancedTo = i;
                    int slot = Roots[i];
                    if (slot < 0) { i++; continue; }
                    ref var current = ref Data[slot];
                    try
                    {
                        double dt = current.TimeKind == MotionTimeKind.Time ? scaled :
                            current.TimeKind == MotionTimeKind.UnscaledTime ? unscaled : realtime;
                        double clock = Clocks[(int)current.TimeKind];
                        double time = Times[slot] + (current.SpecialPlayback ? clock * Slots[slot].Speed : clock);
                        // A float binding at its own non-negative speed still advances with its page.
                        if ((!current.SpecialPlayback || (current.Scaled && current.Advance == MotionAdvance.Float)) &&
                            (current.Setter != null || current.ClockOnly) && time >= 0 && time < current.Duration &&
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
                            current.Started = true;
                            AdvancedTo = i + 1;
                            if (!current.ClockOnly) current.Apply((float)(time / current.Duration));
                        }
                        else
                        {
                            PageStats.CountSeek();
                            AdvancedTo = i + 1;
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
                AdvancedTo = int.MaxValue;
                tickEnd = 0;
                PagePrecompute.Finish(this);
                if (ShouldCompact)
                {
                    // Motions that started together tend to end together and vacate whole pages.
                    if (emptyPages > 0 && (long)emptyPages * MotionPage.Size * 2 >= holes) DropEmptyPages();
                    if (ShouldCompact) Compact();
                }
                // Motions that ended this tick keep their slots until the next tick, as LitMotion keeps a
                // completed motion until its next update: their handles still resolve until then.
                settledRoots = RootCount;
            }
            finally
            {
                AdvancedTo = int.MaxValue;
                tickEnd = 0;
                earlyStartCount = 0;
                PagePrecompute.Finish(this);
                updating = false;
            }
        }

        // Value pages for the roots created since the last tick, before the update loop (ValuePages.Prepare).
        void PrepareCreated(double scaled, double unscaled, double realtime)
        {
            int count = RootCount;
            for (int i = settledRoots; i < count;)
            {
                int boundary = Math.Min(count, i - i % MotionPage.Size + MotionPage.Size);
                int slot = Roots[i];
                if (slot >= 0)
                {
                    ref var item = ref Data[slot];
                    double dt = item.TimeKind == MotionTimeKind.Time ? scaled :
                        item.TimeKind == MotionTimeKind.UnscaledTime ? unscaled : realtime;
                    if (item.Advance == MotionAdvance.Page && !item.SpecialPlayback && item.Setter != null && dt >= 0)
                        ((ValueTrack)item.State).Prepare(this, i, boundary);
                }
                i = boundary;
            }
        }

        public void Dispose()
        {
            if (disposed) return;
            Revision++;
            disposed = true;
            PagePrecompute.Dispose(this);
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
            freeBits = Array.Empty<ulong>();
            freeCount = freeWord = 0;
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
