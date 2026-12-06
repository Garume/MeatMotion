using System;

namespace MeatMotion
{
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
        public double EarliestEnd;
        public PageChannels Channels;

        public void Reset()
        {
            if (Compatible) Channels.ClearTargets();
            Checked = AcceptsHoles = Sparse = false;
            Compatible = HasExceptions = false;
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
                if (bits != 0) return Math.Min(to, (word << 6) + Unity.Mathematics.math.tzcnt(bits));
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
