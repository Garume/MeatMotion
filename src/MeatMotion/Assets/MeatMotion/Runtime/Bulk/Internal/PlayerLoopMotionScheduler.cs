#if UNITY_EDITOR
using UnityEditor;
#endif

namespace MeatMotion.Bulk
{
    internal sealed class PlayerLoopMotionScheduler : IMotionScheduler
    {
        public readonly PlayerLoopTiming playerLoopTiming;
        public readonly MotionTimeKind timeKind;

        internal PlayerLoopMotionScheduler(PlayerLoopTiming playerLoopTiming, MotionTimeKind timeKind)
        {
            this.playerLoopTiming = playerLoopTiming;
            this.timeKind = timeKind;
        }

        public MotionHandle Schedule<TValue, TOptions, TAdapter>(ref MotionScheduleRequest<TValue, TOptions, TAdapter> request)
            where TValue : unmanaged
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<TValue, TOptions>
        {
            request.Builder.CheckInitialized();
            return GetStorage<TValue, TOptions, TAdapter>().Create(in request.Builder, in request.Binding, timeKind);
        }

        internal MotionStorage<TValue, TOptions, TAdapter> GetStorage<TValue, TOptions, TAdapter>()
            where TValue : unmanaged
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<TValue, TOptions>
        {
#if UNITY_EDITOR
            if (!EditorApplication.isPlaying)
                return EditorMotionDispatcher.GetStorage<TValue, TOptions, TAdapter>();
#endif
            if (playerLoopTiming == PlayerLoopTiming.Update)
                return MotionDispatcher.GetUpdateStorage<TValue, TOptions, TAdapter>();
            return MotionDispatcher.GetStorage<TValue, TOptions, TAdapter>(playerLoopTiming);
        }
    }
}
