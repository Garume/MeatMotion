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
        /// for every type. -1 (the default) keeps LitMotion's rule: jobs above 16 rows, or above 1,024 for float and
        /// Vector4 without a custom ease.
        /// </summary>
        public static int RunThreshold = -1;

        /// <summary>
        /// Rows per job batch (IJobParallelFor innerloopBatchCount): 256 (LitMotion uses 16; q143). A negative value
        /// -d splits the rows into d batches for each worker and the main thread (at least 16 rows each).
        /// </summary>
        public static int JobBatchSize = 256;
    }
}
