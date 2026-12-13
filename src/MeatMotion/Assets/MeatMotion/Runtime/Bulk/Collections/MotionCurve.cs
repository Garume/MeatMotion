using System;
using System.Runtime.InteropServices;
using Unity.Collections;
using UnityEngine;

namespace MeatMotion.Bulk.Collections
{
    // One pointer in the hot row. Only custom eases need a key buffer and wrap modes.
    // Snapshots belong to the storage's rewindable allocator.
    internal unsafe struct MotionCurve
    {
        // A live curve belongs to one motion, evaluated by one thread at a time.
        // Only free nodes need a link. Live nodes use this space for their cache.
        [StructLayout(LayoutKind.Explicit)]
        struct Link
        {
            [FieldOffset(0)] public Node* Next;
            [FieldOffset(0)] public int HasEnd;
            [FieldOffset(4)] public float End;
        }

        // Store the Keyframe array directly after this header. A single allocation
        // avoids a second cache-line alignment and independent key list growth.
        struct Node
        {
            public int Length, Capacity;
            public WrapMode Pre, Post;
            public Link State;
            public NativeAnimationCurveHelper.Segment Segment;
        }

        Node* node;
        readonly Keyframe* Keys => (Keyframe*)(node + 1);

        public readonly float Evaluate(float time)
        {
            // Incremental loops sample the end point every tick. Keep that lookup
            // separate from the current segment.
            if (time == 1f)
            {
                if (node->State.HasEnd == 0)
                {
                    node->State.End = NativeAnimationCurveHelper.Evaluate(Keys, node->Length, node->Pre, node->Post, time);
                    node->State.HasEnd = 1;
                }
                return node->State.End;
            }

            return NativeAnimationCurveHelper.EvaluateCached(Keys, node->Length, node->Pre,
                node->Post, time, &node->Segment);
        }

        static int ByteCount(int capacity) => checked(sizeof(Node) + capacity * sizeof(Keyframe));

        // Rent and Return only run outside evaluation jobs. Grow a reused buffer
        // geometrically to avoid churn when successive curves add a key at a time.
        static MotionCurve Rent(ref MotionCurve free, AllocatorManager.AllocatorHandle allocator,
            int length, WrapMode pre, WrapMode post)
        {
            Node* entry = free.node;
            if (entry == null || entry->Capacity < length)
            {
                int capacity = length;
                if (entry != null)
                {
                    int limit = (int.MaxValue - sizeof(Node)) / sizeof(Keyframe);
                    capacity = Math.Max(length, Math.Min(limit, entry->Capacity * 2));
                }
                var next = (Node*)AllocatorManager.Allocate(allocator, ByteCount(capacity), sizeof(ulong));
                next->Capacity = capacity;
                if (entry != null)
                {
                    free.node = entry->State.Next;
                    AllocatorManager.Free(allocator, entry, ByteCount(entry->Capacity), sizeof(ulong));
                }
                entry = next;
            }
            else free.node = entry->State.Next;
            entry->Length = length;
            entry->Pre = pre;
            entry->Post = post;
            entry->State = default;
            entry->Segment = default;
            return new MotionCurve { node = entry };
        }

        readonly void SortIfNeeded()
        {
            if (!NativeAnimationCurveHelper.IsIncreasing(Keys, node->Length))
                NativeSortExtension.Sort(Keys, node->Length, default(KeyframeComparer));
        }

        public static MotionCurve Create(ref MotionCurve free, AllocatorManager.AllocatorHandle allocator,
            AnimationCurve source)
        {
            int length = source.length;
            var curve = Rent(ref free, allocator, length, source.preWrapMode, source.postWrapMode);
            if (length != 0) source.GetKeys(new Span<Keyframe>(curve.Keys, length));
            curve.SortIfNeeded();
            return curve;
        }

        public static MotionCurve Create(ref MotionCurve free, AllocatorManager.AllocatorHandle allocator,
            in UnsafeAnimationCurve snapshot)
        {
            int length = snapshot.keys.Length;
            var curve = Rent(ref free, allocator, length, snapshot.preWrapMode, snapshot.postWrapMode);
            // The snapshot is already sorted. Preserve the order even for ties.
            new ReadOnlySpan<Keyframe>(snapshot.keys.Ptr, length).CopyTo(new Span<Keyframe>(curve.Keys, length));
            return curve;
        }

        public static MotionCurve Create(ref MotionCurve free, AllocatorManager.AllocatorHandle allocator,
            ReadOnlySpan<Keyframe> source, WrapMode pre, WrapMode post)
        {
            var curve = Rent(ref free, allocator, source.Length, pre, post);
            source.CopyTo(new Span<Keyframe>(curve.Keys, source.Length));
            curve.SortIfNeeded();
            return curve;
        }

        public readonly void Return(ref MotionCurve free)
        {
            node->State.Next = free.node;
            free = this;
        }
    }
}
