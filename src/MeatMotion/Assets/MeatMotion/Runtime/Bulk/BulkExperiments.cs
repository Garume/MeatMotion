namespace MeatMotion.Bulk
{
    /// <summary>
    /// Switches for the bulk engine's experiments, read at the start of each update. Not part of the supported API:
    /// a switch is removed or made the default once its experiment is decided.
    /// </summary>
    public static class BulkExperiments
    {
        /// <summary>
        /// Overlapped apply: evaluate each motion type in chunks on the job workers and call the setters of every
        /// finished chunk on the main thread while later chunks are still being evaluated, instead of waiting for
        /// every job before the first setter.
        /// </summary>
        public static bool OverlappedApply;

        /// <summary>Rows per chunk for <see cref="OverlappedApply"/>.</summary>
        public static int OverlapChunkSize = 256;

        /// <summary>Updates that ran overlapped since the process started (for measurements).</summary>
        public static int OverlappedFrames => MotionOverlap.Frames;
    }
}
