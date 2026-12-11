using System.Runtime.CompilerServices;
#if UNITY_7000_0_OR_NEWER
using Unity.Scripting.LifecycleManagement;
#endif

namespace MeatMotion.Bulk
{
    internal interface IOverlapRunner
    {
        void SyncOverlap();
    }

    // While an overlapped update applies a finished chunk, workers may still be evaluating later chunks of any
    // motion type. Every storage entry point calls Guard first: if jobs are in flight it completes them and compacts
    // every storage (Sync), which leaves the storages as the ordinary update has them before its first setter. The
    // overlapped loop sees Pending turn false and hands the rest of the frame to the ordinary apply.
#if UNITY_7000_0_OR_NEWER
    [AutoStaticsCleanup]
#endif
    internal static class MotionOverlap
    {
        static IOverlapRunner[] active = new IOverlapRunner[8];
        static int activeCount;

        public static bool Pending => activeCount > 0;

        // Updates that applied overlapped (for the tests: the mode ran).
        internal static int Frames;

        public static void Add(IOverlapRunner runner)
        {
            if (activeCount == active.Length) System.Array.Resize(ref active, activeCount * 2);
            active[activeCount++] = runner;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void Guard()
        {
            if (activeCount > 0) Sync();
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        public static void Sync()
        {
            // Clear first: a runner's sync compacts its storage, which must not guard again.
            int n = activeCount;
            activeCount = 0;
            for (int i = 0; i < n; i++)
            {
                var runner = active[i];
                active[i] = null;
                runner.SyncOverlap();
            }
        }
    }
}
