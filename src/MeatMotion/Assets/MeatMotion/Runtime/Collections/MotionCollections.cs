using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace MeatMotion.Collections
{
    [StructLayout(LayoutKind.Auto)]
#if UNITY_6000_7_OR_NEWER
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup] // Immutable.
#endif
    public struct FastListCore<T>
    {
        public static readonly FastListCore<T> Empty = default;
        T[] items;
        int count;
        public readonly int Length => count;
        public readonly T this[int index] { get => items[index]; set => items[index] = value; }
        public readonly Span<T> AsSpan() => items.AsSpan(0, count);
        public readonly T[] AsArray() => items;

        public void EnsureCapacity(int capacity)
        {
            if (items != null && items.Length >= capacity) return;
            int length = items?.Length ?? 8;
            while (length < capacity) length = checked(length * 2);
            Array.Resize(ref items, length);
        }

        public void Add(T element)
        {
            if (items == null || count == items.Length) EnsureCapacity(checked(count + 1));
            items[count++] = element;
        }

        public void RemoveAtSwapback(int index)
        {
            if ((uint)index >= (uint)count) throw new IndexOutOfRangeException();
            items[index] = items[--count];
            items[count] = default;
        }

        public void Clear(bool removeArray = false)
        {
            if (items != null) Array.Clear(items, 0, items.Length);
            if (removeArray) items = null;
            count = 0;
        }
    }

    public interface ILinkedPoolNode<T> where T : class
    {
        ref T NextNode { get; }
    }

    [StructLayout(LayoutKind.Auto)]
    public struct LinkedPool<T> where T : class, ILinkedPoolNode<T>
    {
        T first, last;
        int gate, count;
        public readonly int Size => count;

        public bool TryPush(T item)
        {
            if (item == null || Interlocked.CompareExchange(ref gate, 1, 0) != 0) return false;
            try
            {
                ref var link = ref item.NextNode;
                if (link != null || ReferenceEquals(item, last) || count == int.MaxValue) return false;
                if (first == null) last = item;
                link = first;
                first = item;
                count++;
                return true;
            }
            finally { Volatile.Write(ref gate, 0); }
        }

        public bool TryPop(out T result)
        {
            result = null;
            if (Interlocked.CompareExchange(ref gate, 1, 0) != 0) return false;
            try
            {
                if (first == null) return false;
                ref var link = ref first.NextNode;
                result = first;
                first = link;
                link = null;
                if (first == null) last = null;
                count--;
                return true;
            }
            finally { Volatile.Write(ref gate, 0); }
        }
    }
}

