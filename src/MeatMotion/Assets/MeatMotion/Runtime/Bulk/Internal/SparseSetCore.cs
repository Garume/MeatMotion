using System;
using System.Runtime.CompilerServices;

namespace MeatMotion.Bulk
{
    // denseToSlot is a permutation of all slot indices. The live prefix follows the dense rows,
    // and its unused suffix is the free list. Swap removal returns a slot to the front of that
    // suffix. A handle's generation lives only in its slot, never in a second dense copy.
    internal sealed class SparseSetCore
    {
        public struct Slot
        {
            public int DenseIndex;
            public int Version;
        }

        Slot[] slots = Array.Empty<Slot>();
        int[] denseToSlot = Array.Empty<int>();

        public int Capacity => slots.Length;

        public SparseSetCore(int initialCapacity = 32)
        {
            EnsureCapacity(initialCapacity);
        }

        public void EnsureCapacity(int capacity)
        {
            int previous = slots.Length;
            if (previous >= capacity) return;
            int length = previous == 0 ? capacity : previous;
            while (length < capacity) length = checked(length * 2);
            Array.Resize(ref slots, length);
            Array.Resize(ref denseToSlot, length);
            for (int i = previous; i < length; i++)
            {
                slots[i].DenseIndex = -1;
                slots[i].Version = 1;
                denseToSlot[i] = i;
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public SparseIndex Alloc(int denseIndex)
        {
            if (denseIndex >= denseToSlot.Length) EnsureCapacity(denseIndex + 1);
            int index = denseToSlot[denseIndex];
            ref var slot = ref slots[index];
            slot.DenseIndex = denseIndex;
            return new SparseIndex(index, slot.Version);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public int GetSlotIndex(int denseIndex) => denseToSlot[denseIndex];

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void RemoveAt(int denseIndex, int last)
        {
            int removed = denseToSlot[denseIndex];
            if (denseIndex != last)
            {
                int moved = denseToSlot[last];
                denseToSlot[denseIndex] = moved;
                slots[moved].DenseIndex = denseIndex;
                denseToSlot[last] = removed;
            }
            Invalidate(ref slots[removed]);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static void Invalidate(ref Slot slot)
        {
            slot.DenseIndex = -1;
            slot.Version = slot.Version == int.MaxValue ? 1 : slot.Version + 1;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public ref Slot GetSlotRefUnchecked(int index) => ref slots[index];

        public void Reset(int count)
        {
            // Don't reset generations to one: a handle kept across Reset could then target another motion.
            for (int i = 0; i < count; i++) Invalidate(ref slots[denseToSlot[i]]);
        }
    }
}
