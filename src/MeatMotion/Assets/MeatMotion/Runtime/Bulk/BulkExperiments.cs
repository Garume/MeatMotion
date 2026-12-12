#if MEATMOTION_BULK_DIAGNOSTICS
namespace MeatMotion.Bulk
{
    /// <summary>
    /// Knobs for the bulk engine's experiments, read at the start of each update. Not part of the supported API:
    /// a knob is removed or its value made the default once its experiment is decided.
    /// </summary>
    public static class BulkExperiments
    {
        /// <summary>
        /// When 0 or more, a motion type is evaluated on the main thread up to this many rows and in a job above it,
        /// for every type. -1 (the default) selects the limit for the adapter and curve complexity.
        /// </summary>
        public static int RunThreshold = -1;

        /// <summary>
        /// Rows per job batch (IJobParallelFor innerloopBatchCount). 0 selects a size based on available parallelism.
        /// </summary>
        public static int JobBatchSize = 0;

        /// <summary>
        /// Combine scheduled numeric groups into one parallel job.
        /// </summary>
        public static bool GroupJobs = true;
    }
}
#endif
