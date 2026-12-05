using System;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using UnityEngine;

namespace MeatMotion.Collections
{
    public unsafe struct NativeAnimationCurve : IDisposable
    {
        NativeList<CurveSegment> segments;
        WrapMode before, after;
        public readonly bool IsCreated => segments.IsCreated;

        public NativeAnimationCurve(AllocatorManager.AllocatorHandle allocator)
        {
            segments = new NativeList<CurveSegment>(0, allocator);
            before = after = default;
        }

        public NativeAnimationCurve(AnimationCurve animationCurve, AllocatorManager.AllocatorHandle allocator)
        {
            if (animationCurve == null) throw new ArgumentNullException(nameof(animationCurve));
            segments = new NativeList<CurveSegment>(animationCurve.length, allocator);
            before = after = default;
            CopyFrom(animationCurve);
        }

        public void CopyFrom(AnimationCurve animationCurve)
        {
            if (animationCurve == null) throw new ArgumentNullException(nameof(animationCurve));
            int count = animationCurve.length;
            segments.Resize(count, NativeArrayOptions.UninitializedMemory);
            CurveSegment.Bake(animationCurve, (CurveSegment*)segments.GetUnsafePtr(), count);
            before = animationCurve.preWrapMode;
            after = animationCurve.postWrapMode;
        }

        public void CopyFrom(in NativeAnimationCurve animationCurve)
        {
            if (segments.GetUnsafeList() != animationCurve.segments.GetUnsafeList()) segments.CopyFrom(animationCurve.segments);
            before = animationCurve.before;
            after = animationCurve.after;
        }

        public float Evaluate(float time) => CurveLookup.Evaluate((CurveSegment*)segments.GetUnsafeReadOnlyPtr(), segments.Length, before, after, time);
        public void Dispose() => segments.Dispose();
    }

    public unsafe struct UnsafeAnimationCurve : IDisposable
    {
        UnsafeList<CurveSegment> segments;
        WrapMode before, after;
        public readonly bool IsCreated => segments.IsCreated;

        public UnsafeAnimationCurve(AllocatorManager.AllocatorHandle allocator)
        {
            segments = new UnsafeList<CurveSegment>(0, allocator);
            before = after = default;
        }

        public UnsafeAnimationCurve(AnimationCurve animationCurve, AllocatorManager.AllocatorHandle allocator)
        {
            if (animationCurve == null) throw new ArgumentNullException(nameof(animationCurve));
            segments = new UnsafeList<CurveSegment>(animationCurve.length, allocator);
            before = after = default;
            CopyFrom(animationCurve);
        }

        public void CopyFrom(AnimationCurve animationCurve)
        {
            if (animationCurve == null) throw new ArgumentNullException(nameof(animationCurve));
            int count = animationCurve.length;
            segments.Resize(count, NativeArrayOptions.UninitializedMemory);
            CurveSegment.Bake(animationCurve, segments.Ptr, count);
            before = animationCurve.preWrapMode;
            after = animationCurve.postWrapMode;
        }

        public void CopyFrom(in UnsafeAnimationCurve animationCurve)
        {
            if (segments.Ptr != animationCurve.segments.Ptr) segments.CopyFrom(animationCurve.segments);
            before = animationCurve.before;
            after = animationCurve.after;
        }

        public float Evaluate(float time) => CurveLookup.Evaluate(segments.Ptr, segments.Length, before, after, time);
        public void Dispose() => segments.Dispose();
    }
}
