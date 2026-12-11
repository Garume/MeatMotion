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
        /// Rows per job batch (IJobParallelFor innerloopBatchCount). 0 (the default): 64 with up to 8 job workers,
        /// 256 with more (q143, q145; LitMotion uses 16). Above 0: that size.
        /// </summary>
        public static int JobBatchSize = 0;
    }
}
