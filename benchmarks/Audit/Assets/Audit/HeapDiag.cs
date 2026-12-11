using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using Unity.Collections.LowLevel.Unsafe;

namespace Audit
{
    // AUDIT_HEAPDIAG (diagnostics only): the arrays reachable from the static fields of a library's
    // assembly, summed by the field that holds them, so that retained memory can be attributed.
    static class HeapDiag
    {
        sealed class RefEq : IEqualityComparer<object>
        {
            public new bool Equals(object a, object b) => ReferenceEquals(a, b);
            public int GetHashCode(object o) => RuntimeHelpers.GetHashCode(o);
        }

        internal static List<(string Field, long Bytes, long Count)> Walk(Assembly assembly)
        {
            var seen = new HashSet<object>(new RefEq());
            var bytes = new Dictionary<string, (long, long)>();
            var stack = new Stack<(object, string)>();
            const BindingFlags all = BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            foreach (var type in assembly.GetTypes())
            {
                if (type.ContainsGenericParameters) continue;
                foreach (var f in type.GetFields(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic))
                {
                    if (f.FieldType.IsValueType && !f.FieldType.IsGenericType) continue;
                    object v;
                    try { v = f.GetValue(null); } catch { continue; }
                    if (v != null) stack.Push((v, type.Name + "." + f.Name));
                }
            }
            int visited = 0;
            while (stack.Count > 0 && visited < 5_000_000)
            {
                var (o, name) = stack.Pop();
                if (o == null || o is Type || o is Delegate || o is UnityEngine.Object || !seen.Add(o)) continue;
                visited++;
                var t = o.GetType();
                if (t.Assembly != assembly && !(o is Array) && !t.IsGenericType && t.Namespace != null && t.Namespace.StartsWith("System")) continue;
                if (o is Array array)
                {
                    var et = t.GetElementType();
                    long size = et.IsValueType ? SafeSize(et) : IntPtr.Size;
                    string key = name + " [" + et.Name + "]";
                    bytes.TryGetValue(key, out var acc);
                    bytes[key] = (acc.Item1 + size * array.LongLength, acc.Item2 + 1);
                    if (!et.IsValueType)
                        foreach (var e in array) if (e != null) stack.Push((e, name));
                    else if (!et.IsPrimitive && !et.IsEnum && !UnsafeUtility.IsUnmanaged(et))
                    {
                        // Structs with references (MotionPage, MotionData): follow their reference fields.
                        var fields = new List<FieldInfo>();
                        foreach (var f in et.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
                            if (!f.FieldType.IsValueType) fields.Add(f);
                        foreach (var item in array)
                            if (item != null)
                            foreach (var f in fields)
                            {
                                var v = f.GetValue(item);
                                if (v != null) stack.Push((v, Short(et) + "." + f.Name));
                            }
                    }
                    continue;
                }
                {
                    // Objects are counted by type, at a rough 8 bytes per field plus a 16-byte header.
                    int fieldCount = 0;
                    for (var c = t; c != null && c != typeof(object); c = c.BaseType)
                        fieldCount += c.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly).Length;
                    string key = "obj " + Short(t);
                    bytes.TryGetValue(key, out var acc);
                    bytes[key] = (acc.Item1 + 16 + 8 * fieldCount, acc.Item2 + 1);
                }
                for (var c = t; c != null && c != typeof(object); c = c.BaseType)
                    foreach (var f in c.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                    {
                        if (f.FieldType.IsValueType && f.FieldType.IsPrimitive) continue;
                        object v;
                        try { v = f.GetValue(o); } catch { continue; }
                        if (v == null || v.GetType().IsPrimitive || v.GetType().IsEnum) continue;
                        stack.Push((v, Short(c) + "." + f.Name));
                    }
            }
            var list = new List<(string, long, long)>();
            foreach (var kv in bytes) list.Add((kv.Key, kv.Value.Item1, kv.Value.Item2));
            list.Sort((a, b) => b.Item2.CompareTo(a.Item2));
            return list;
        }

        static string Short(Type t) => t.IsGenericType ? t.Name.Split('`')[0] : t.Name;

        static long SafeSize(Type t)
        {
            try { return UnsafeUtility.SizeOf(t); } catch { return 0; }
        }
    }
}
