using Unity.Collections;
using UnityEngine;

namespace MeatMotion.Bulk.Collections
{
    // One pointer in the hot row. Only custom eases need a key buffer and wrap modes.
    // Nodes and their key buffers belong to the storage's rewindable allocator.
    internal unsafe struct MotionCurve
    {
        struct Node
        {
            public UnsafeAnimationCurve Value;
            public Node* Next;
        }

        Node* node;

        public readonly float Evaluate(float time) => node->Value.Evaluate(time);

        // The free list is only touched on the main thread, outside evaluation jobs.
        // Reuse the key buffer as well as the node during continuous create/remove cycles.
        public static MotionCurve Rent(ref MotionCurve free, AllocatorManager.AllocatorHandle allocator)
        {
            var entry = free.node;
            if (entry == null)
            {
                entry = AllocatorManager.Allocate<Node>(allocator, 1);
                entry->Value = new UnsafeAnimationCurve(allocator);
            }
            else free.node = entry->Next;
            entry->Next = null;
            return new MotionCurve { node = entry };
        }

        public readonly void CopyFrom(AnimationCurve curve) => node->Value.CopyFrom(curve);
        public readonly void CopyFrom(in UnsafeAnimationCurve other) => node->Value.CopyFrom(in other);

        public readonly void Return(ref MotionCurve free)
        {
            node->Next = free.node;
            free = this;
        }
    }
}
