using System;

namespace MeatMotion.Editor
{
#if UNITY_6000_7_OR_NEWER
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup] // The scheduler holds no state.
#endif
    public static class EditorMotionScheduler
    {
        sealed class Scheduler : WorldScheduler
        {
            internal override MotionWorld Resolve(Type motionType) => MotionUpdateDriver.EditorWorld(motionType);
        }

        public static readonly IMotionScheduler Update = new Scheduler();
    }
}
