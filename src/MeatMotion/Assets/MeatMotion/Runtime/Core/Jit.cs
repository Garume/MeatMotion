using System.Runtime.CompilerServices;

namespace MeatMotion
{
    internal static class Jit
    {
        // MethodImplOptions.AggressiveOptimization, which the .NET Standard profile of Mono players does
        // not name. CoreCLR compiles a method with it fully optimized on its first call instead of
        // starting with unoptimized code and tiering it up later: the per-tick loops otherwise ran at
        // tier 0 for the first second or more of a player loop, about 8x slower (64,000 float tweens:
        // 661 us against 84 us a frame with tiering turned off). Mono and IL2CPP ignore it.
        internal const MethodImplOptions Optimized = (MethodImplOptions)512;
    }
}
