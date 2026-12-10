using System;

namespace MeatMotion
{
    internal static class BitScan
    {
        // The index of the lowest set bit; bits must not be 0: the bits below it, counted.
        // Unity.Mathematics.math.tzcnt is no instruction outside Burst either. No table, so no
        // static constructor, and short enough to be compiled into its caller.
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        internal static int TrailingZeros(ulong bits)
        {
            ulong x = (bits & (ulong)-(long)bits) - 1;
            x -= (x >> 1) & 0x5555555555555555UL;
            x = (x & 0x3333333333333333UL) + ((x >> 2) & 0x3333333333333333UL);
            x = (x + (x >> 4)) & 0x0F0F0F0F0F0F0F0FUL;
            return (int)((x * 0x0101010101010101UL) >> 56);
        }
    }

    // What a world has learned about one run of Size consecutive roots: whether they can advance
    // in one pass, and the copies of their bindings which that pass reads.
    internal struct MotionPage
    {
        internal const int Size = 256;
        // The fewest bindings in a row that a page run takes; shorter runs advance one at a time.
        // In a world of one page (Size roots or fewer) a run of MinSmall is enough: under Mono one at a
        // time cost about 130 ns per looping or delayed tween, so 4-15 of them took up to 1.7 times
        // LitMotion's frame. In larger worlds a short run (after a root that Tick advanced on its own)
        // still goes one at a time: with 5,000 tweens, finding its page again made some frames 25-40%
        // longer (records 2026-12-08, log 75).
        internal const int MinRun = 16, MinSmall = 4;

        internal static bool Runs(int index, int boundary, int count) =>
            boundary - index >= MinRun || (boundary - index >= MinSmall && count <= Size);

        public bool Checked, AcceptsHoles, Sparse;
        public int Head, End;
        public bool Compatible, SharedProgress, SharedEndpoints;
        // Float pages also accept differing start times and setters.
        public bool Float, SharedClock, SharedSetter;
        // Timeline: every binding samples its own delay and loops.
        // LoopKernel: a shared timeline can cross a loop boundary without leaving the page.
        public bool Timeline, LoopKernel;
        // Exceptions: roots the page skips and Tick advances on its own (FloatChannels.Exceptions).
        public bool HasExceptions;
        // Scaled: some binding plays at its own speed; the page reads FloatChannels.Speeds.
        public bool Scaled;
        // Fresh: the page may hold roots appended when they were created (ValuePages.Append), which
        // have not started yet; the next tick that finds the page starts them (ValuePages.StartFresh).
        public bool Fresh;
        public double EarliestEnd;
        public PageChannels Channels;
        // Epoch changes whenever the page is reset or built again. PagePrecompute records the
        // epoch, tick and step it sampled the page for; a page uses those samples only if all match.
        public int Epoch, PreEpoch, PreTask;
        public long PreTick, ScanTick;
        public double PreDt;
        public byte PreKind;

        public void Reset()
        {
            Channels?.FlushLoops();
            Epoch++;
            if (Compatible) Channels.ClearTargets();
            Checked = AcceptsHoles = Sparse = Fresh = false;
            Compatible = HasExceptions = Scaled = false;
        }
    }

    // The per-root arrays of a page. A page keeps them when it is built again.
    internal abstract class PageChannels
    {
        public abstract void ClearTargets();
        public abstract void ClearTarget(int index);
        // Hands back to the nodes what the page holds for them before it lets go of its roots.
        public virtual void FlushLoops() { }
    }

    // T is the closed value track type whose page stores the endpoints and sinks.
    // What PagePrecompute reads of a value page, whatever its track type.
    internal abstract class ValueChannelsBase : PageChannels
    {
        public FloatCurve[] Curves;
        public ValuePage ValuePage;
        // Timeline pages (MotionPage.Timeline): each binding's timing, and the loop counts already published.
        public TimelineCurve[] Timelines;
        public int[] Loops;
        // While a timeline page holds a root, Loops holds its completed loops (MotionNode.CompletedLoops):
        // a binding that crosses a loop boundary updates only Loops and its bit here, so the page does
        // not write its node, which in a large world is rarely in the cache. FlushLoops writes the
        // marked counts back before the roots leave the page.
        // Owners holds the motion each count belongs to (its slot and version, Owner): a count is the
        // node's only while the root it was copied for is still the same motion.
        public readonly ulong[] Ahead = new ulong[(MotionPage.Size + 63) / 64];
        public long[] Owners;
        public MotionWorld World;
        // An empty page of the same track type, for PageCarry.
        public abstract ValueChannelsBase CreateEmpty();

        internal static long Owner(int slot, int version) => ((long)slot << 32) | (uint)version;

        public override void FlushLoops()
        {
            for (int word = 0; word < Ahead.Length; word++)
            {
                ulong bits = Ahead[word];
                if (bits == 0) continue;
                Ahead[word] = 0;
                for (; bits != 0; bits &= bits - 1)
                {
                    int k = (word << 6) + Unity.Mathematics.math.tzcnt(bits);
                    long owner = Owners[k];
                    int slot = (int)(owner >> 32);
                    ref var state = ref World.States[slot];
                    if (state.Version == (int)owner) state.Loops = Loops[k];
                }
            }
        }

        // FlushLoops for one root, before it leaves the page on its own (MotionWorld.Detach).
        public void FlushLoop(int k, int slot)
        {
            ulong bit = 1UL << (k & 63);
            if ((Ahead[k >> 6] & bit) == 0) return;
            Ahead[k >> 6] &= ~bit;
            ref var state = ref World.States[slot];
            if (Owners[k] == Owner(slot, state.Version)) state.Loops = Loops[k];
        }
    }

    internal sealed class ValueChannels<T> : ValueChannelsBase where T : class
    {
        public override ValueChannelsBase CreateEmpty() => new ValueChannels<T> { ValuePage = ValuePage?.CreateEmpty() };
        public override void ClearTarget(int index) => ValuePage?.ClearAt(index);
        public override void ClearTargets() => ValuePage?.Clear();
    }

    internal sealed class FloatChannels : PageChannels
    {
        public readonly object[] Targets;
        // Allocated only for pages whose bindings use different setters.
        public Delegate[] Setters;
        public FloatCurve[] Curves;
        public TimelineCurve[] Timelines;
        // Loop counts already published to the nodes.
        public int[] Loops;
        // Each binding's playback speed, read only while the page is Scaled. Kept when the page is built again.
        public float[] Speeds;
        // One bit per root that the page leaves to Tick: special playback, another time kind or another kind of motion.
        public readonly ulong[] Exceptions = new ulong[(MotionPage.Size + 63) / 64];
        public FloatChannels(int length) { Targets = new object[length]; }
        public override void ClearTarget(int index)
        {
            Targets[index] = null;
            if (Setters != null) Setters[index] = null;
            Exceptions[index >> 6] &= ~(1UL << (index & 63));
        }

        public bool IsException(int index) => (Exceptions[index >> 6] & (1UL << (index & 63))) != 0;

        // The first exception in [from, to), or to.
        public int NextException(int from, int to)
        {
            for (int word = from >> 6; word < Exceptions.Length && word << 6 < to; word++)
            {
                ulong bits = Exceptions[word];
                if (word == from >> 6) bits &= ~0UL << (from & 63);
                if (bits != 0) return Math.Min(to, (word << 6) + BitScan.TrailingZeros(bits));
            }
            return to;
        }
        public override void ClearTargets()
        {
            Array.Clear(Targets, 0, Targets.Length);
            if (Setters != null) Array.Clear(Setters, 0, Setters.Length);
        }
    }
}
