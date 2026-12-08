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
            Epoch++;
            if (Compatible) Channels.ClearTargets();
            Checked = AcceptsHoles = Sparse = false;
            Compatible = HasExceptions = Scaled = false;
        }
    }

    // The per-root arrays of a page. A page keeps them when it is built again.
    internal abstract class PageChannels
    {
        public abstract void ClearTargets();
        public abstract void ClearTarget(int index);
    }

    // T is the closed value track type whose page stores the endpoints and sinks.
    internal sealed class ValueChannels<T> : PageChannels where T : class
    {
        public FloatCurve[] Curves;
        public ValuePage ValuePage;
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
