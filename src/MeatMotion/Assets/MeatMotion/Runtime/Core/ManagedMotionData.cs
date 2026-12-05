// Unity 6.7 reports DEVELOPMENT_BUILD even in a branch it does not compile. Earlier versions
// have no other symbol for a development build, so only this guard is exempt.
#pragma warning disable UAC0009
#if UNITY_7000_0_OR_NEWER
#if UNITY_ENABLE_CHECKS || UNITY_EDITOR
#define MEATMOTION_DEBUG_NAMES
#endif
#elif DEVELOPMENT_BUILD || UNITY_EDITOR
#define MEATMOTION_DEBUG_NAMES
#endif
#pragma warning restore UAC0009
using System;
using System.Runtime.InteropServices;
using Unity.Collections.LowLevel.Unsafe;

namespace MeatMotion
{
    [StructLayout(LayoutKind.Auto)]
    public struct ManagedMotionData
    {
        public bool CancelOnError, SkipValuesDuringDelay;
        public byte StateCount;
        public object State0, State1, State2, UpdateAction;
        public Action<int> OnLoopCompleteAction;
        public Action OnCompleteAction, OnCancelAction;
#if MEATMOTION_DEBUG_NAMES
        public string DebugName;
#endif

        // The binder guarantees that the delegate argument types match the supplied states.
        public void UpdateUnsafe<TValue>(in TValue value) where TValue : unmanaged
        {
            if (UpdateAction == null) return;
            switch (StateCount)
            {
                case 0: ((Action<TValue>)UpdateAction)(value); break;
                case 1: UnsafeUtility.As<object, Action<TValue, object>>(ref UpdateAction)(value, State0); break;
                case 2: UnsafeUtility.As<object, Action<TValue, object, object>>(ref UpdateAction)(value, State0, State1); break;
                case 3: UnsafeUtility.As<object, Action<TValue, object, object, object>>(ref UpdateAction)(value, State0, State1, State2); break;
            }
        }

        internal static void Invoke(Action callback)
        {
            try { callback?.Invoke(); }
            catch (Exception error) { MotionDispatcher.Report(error); }
        }

        public readonly void InvokeOnCancel() => Invoke(OnCancelAction);
        public readonly void InvokeOnComplete() => Invoke(OnCompleteAction);
        public readonly void InvokeOnLoopComplete(int completedLoops)
        {
            try { OnLoopCompleteAction?.Invoke(completedLoops); }
            catch (Exception error) { MotionDispatcher.Report(error); }
        }
    }
}
