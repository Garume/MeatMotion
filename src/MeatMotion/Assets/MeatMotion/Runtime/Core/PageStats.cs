using System.Diagnostics;

namespace MeatMotion
{
    // Counts how Tick advanced float bindings, so tests can tell a page run from the
    // one-at-a-time path, which by design produce the same values. The calls compile only
    // with MEATMOTION_PAGE_STATS (set in the development project), so players pay nothing.
    internal static class PageStats
    {
        // Float: bindings that FloatPages.Advance moved, by page or one at a time.
        // Individual: those of them that took the one-at-a-time path. Seeks: roots Tick sought.
        internal static long Float, Individual, Seeks;

        internal static void Reset() => Float = Individual = Seeks = 0;

        [Conditional("MEATMOTION_PAGE_STATS")]
        internal static void CountFloat(int count) => Float += count;

        [Conditional("MEATMOTION_PAGE_STATS")]
        internal static void CountIndividual() => Individual++;

        [Conditional("MEATMOTION_PAGE_STATS")]
        internal static void CountSeek() => Seeks++;
    }
}
