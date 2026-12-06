using System;
using UnityEngine;

namespace MeatMotion
{
#if UNITY_6000_7_OR_NEWER
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup] // The exception handler is a setting and stays registered.
#endif
    public static class MotionDispatcher
    {
        static Action<Exception> handler = Debug.LogException;
        public static void RegisterUnhandledExceptionHandler(Action<Exception> unhandledExceptionHandler) => handler = unhandledExceptionHandler;
        public static Action<Exception> GetUnhandledExceptionHandler() => handler;
        internal static void Report(Exception error) => handler?.Invoke(error);
        public static void Clear() => MotionUpdateDriver.Clear();
        public static void EnsureStorageCapacity<TValue, TOptions, TAdapter>(int capacity)
            where TValue : unmanaged where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<TValue, TOptions>
            => MotionUpdateDriver.EnsureCapacity(typeof(MotionBuilder<TValue, TOptions, TAdapter>), capacity,
                MotionBuilder<TValue, TOptions, TAdapter>.ReservedTrack);
    }
}
