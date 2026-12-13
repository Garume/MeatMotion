namespace MeatMotion.Bulk
{
    /// <summary>
    /// The builder and target binding for one synchronous scheduling call.
    /// Forward the complete request to preserve the target and its arguments.
    /// </summary>
    public struct MotionScheduleRequest<TValue, TOptions, TAdapter>
        where TValue : unmanaged
        where TOptions : unmanaged, IMotionOptions
        where TAdapter : unmanaged, IMotionAdapter<TValue, TOptions>
    {
        /// <summary>The motion settings for this request. Custom schedulers may adjust them before forwarding.</summary>
        public MotionBuilder<TValue, TOptions, TAdapter> Builder;

        internal MotionBindData Binding;
    }

    /// <summary>
    /// Provides the function to schedule the execution of a motion.
    /// </summary>
    public interface IMotionScheduler
    {
        /// <summary>
        /// Schedule the motion.
        /// </summary>
        /// <typeparam name="TValue">The type of value to animate</typeparam>
        /// <typeparam name="TOptions">The type of special parameters given to the motion data</typeparam>
        /// <typeparam name="TAdapter">The type of adapter that support value animation</typeparam>
        /// <param name="request">Pass this request by reference to the destination scheduler.</param>
        /// <returns>Motion handle</returns>
        MotionHandle Schedule<TValue, TOptions, TAdapter>(ref MotionScheduleRequest<TValue, TOptions, TAdapter> request)
            where TValue : unmanaged
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<TValue, TOptions>;
    }

    /// <summary>
    /// Type of time used to play the motion
    /// </summary>
    public enum MotionTimeKind : byte
    {
        Time = 0,
        UnscaledTime = 1,
        Realtime = 2
    }
}