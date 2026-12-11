using System;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading;
using MeatMotion.Adapters;
using Unity.Jobs;
using Color = UnityEngine.Color;
using Quaternion = UnityEngine.Quaternion;
using Vector2 = UnityEngine.Vector2;
using Vector3 = UnityEngine.Vector3;
using Vector4 = UnityEngine.Vector4;

namespace MeatMotion
{
    // Compiles the update and creation code on a background thread when the player starts (Mono and
    // CoreCLR players; IL2CPP compiles ahead of time and the editor reloads its domain too often). In
    // IL2CPP players the thread only looks up the Burst kernels and sets up the page workers' buffers (Touch).
    // Without it the main thread compiled them in the frames that first created and updated tweens:
    // on CoreCLR the first update of a process took 8.3 ms, 7.0 ms of it compiling 58 methods.
    // A method the main thread calls while this thread compiles it waits for that compilation.
    internal static class Warmup
    {
        static int started;

        // The Stopwatch timestamp at which the thread finished, 0 until then; also set when there is no thread
        // (the editor, Web players, a thread that could not start). Read by the audit harness (benchmarks/Audit),
        // which records whether a cold creation raced the thread.
        internal static long FinishedAt;

        internal static void Start()
        {
#if !UNITY_EDITOR && !UNITY_WEBGL // Web players have no managed threads.
            if (Interlocked.Exchange(ref started, 1) != 0) return;
            // Called before the update loop is installed (MotionUpdateDriver.Install), which must happen
            // even if no thread can be started.
            try
            {
#if ENABLE_IL2CPP
                var thread = new Thread(Touch) { IsBackground = true, Name = "MeatMotion warm-up", Priority = System.Threading.ThreadPriority.BelowNormal };
#else
                var thread = new Thread(Run) { IsBackground = true, Name = "MeatMotion warm-up", Priority = System.Threading.ThreadPriority.BelowNormal };
#endif
                thread.Start();
            }
            catch (Exception) // Everything is compiled and looked up on first use instead.
            {
                Volatile.Write(ref FinishedAt, System.Diagnostics.Stopwatch.GetTimestamp());
            }
#else
            Volatile.Write(ref FinishedAt, System.Diagnostics.Stopwatch.GetTimestamp());
#endif
        }

        // The types whose code every float or value tween runs, with their nested types. Their generic
        // methods are compiled for the instantiation every reference type shares and for the library's
        // own structs (see Arguments).
        static readonly Type[] Types =
        {
            typeof(MotionWorld), typeof(FloatPages), typeof(ValuePages), typeof(PagePrecompute), typeof(PageCarry),
            typeof(MotionNode), typeof(MotionPage), typeof(PageChannels), typeof(ValueChannelsBase), typeof(FloatChannels),
            typeof(MotionData), typeof(MotionTiming), typeof(TimelineMath), typeof(FloatMotionBuilder), typeof(MotionHandle), typeof(MotionUpdateDriver),
            typeof(MotionScheduler), typeof(WorldScheduler), typeof(MotionDebugger), typeof(EaseUtility), typeof(BitScan),
        };

        static readonly Type[] Resized =
        {
            typeof(MotionData), typeof(SlotState), typeof(MotionTiming), typeof(MotionPage), typeof(double), typeof(int), typeof(ulong),
            typeof(MotionWorld.LoopCallback), typeof(IntPtr),
        };

        // What Array.Resize and the arrays' first values call, compiled for each type above on first use
        // (PrepareMethod compiles a method, not what it calls): the first tweens of a process compiled
        // these on the main thread. Names a runtime does not have are skipped.
        static readonly (Type type, string name)[] ResizeCallees =
        {
            (typeof(Buffer), "Memmove"), (typeof(System.Runtime.InteropServices.MemoryMarshal), "GetArrayDataReference"),
            (typeof(Array), nameof(Array.Empty)),
        };

        // The value types of the built-in Transform, UI and material bindings, with their adapters: each
        // is compiled for values bound to an object (SinkObj), which every built-in binding uses. Other
        // types and sinks compile on their first use, as without the warm-up.
        static readonly (Type value, Type adapter)[] Values =
        {
            (typeof(Vector2), typeof(Vector2MotionAdapter)), (typeof(Vector3), typeof(Vector3MotionAdapter)),
            (typeof(Vector4), typeof(Vector4MotionAdapter)), (typeof(Quaternion), typeof(QuaternionMotionAdapter)),
            (typeof(Color), typeof(ColorMotionAdapter)),
        };

        // Burst-compiled methods are called through function pointers that each look themselves up, with
        // reflection, on their first call.
        static readonly Type[] Kernels = { typeof(FloatCurveKernel), typeof(PagePrecompute) };

        // The jobs of the page workers: the job system's generic code that schedules them.
        static readonly Type[] Jobs = { typeof(PagePrecompute.SampleJob) };

        // Methods of Unity and the runtime that the first page run with workers called and compiled on
        // the main thread (33 methods, about 0.8 ms on CoreCLR; found by comparing the methods compiled
        // for 1,000 and 5,000 tweens). A name that is not there is skipped.
        static readonly (Type type, string[] names)[] Callees =
        {
            (typeof(JobHandle), new[] { "Complete", "Complete_Injected", "ScheduleBatchedJobs", "ScheduleBatchedJobs_Injected",
                "ScheduleBatchedJobsAndComplete", "ScheduleBatchedJobsAndComplete_Injected" }),
            (typeof(Unity.Jobs.LowLevel.Unsafe.JobsUtility), new[] { "ScheduleParallelFor", "ScheduleParallelFor_Injected",
                "get_IsExecutingJob", "get_IsExecutingJob_Injected", "get_JobWorkerCount", "get_JobWorkerCount_Injected" }),
            (typeof(Unity.Jobs.LowLevel.Unsafe.JobsUtility.JobScheduleParameters), new[] { ".ctor" }),
            (typeof(Unity.Collections.LowLevel.Unsafe.UnsafeUtility), new[] { "PinGCArrayAndGetDataAddress", "PinGCArrayAndGetDataAddress_Injected",
                "ReleaseGCObject", "ReleaseGCObject_Injected" }),
            (typeof(System.Runtime.InteropServices.GCHandle), new[] { ".ctor", "Alloc", "Free", "AddrOfPinnedObject", "get_IsAllocated" }),
            (typeof(System.Runtime.InteropServices.Marshal), new[] { "IsPinnable" }),
            // Called by the first tweens of a process (creation, the first tick).
            (typeof(MMotion), new[] { nameof(MMotion.Create) }),
            (typeof(Delegate), new[] { nameof(Delegate.Combine), "CombineImpl" }),
            (typeof(Array), new[] { nameof(Array.Clear) }),
            (typeof(UnityEngine.Time), new[] { "get_realtimeSinceStartupAsDouble", "get_realtimeSinceStartupAsDouble_Injected" }),
            (typeof(Unity.Burst.BurstCompiler), new[] { "get_IsEnabled", "CheckPendingException" }),
        };

        // Generic methods of the runtime those page runs call, with their arguments.
        static readonly (Type type, string name, Type argument)[] GenericCallees =
        {
            // The loop callbacks' array: a struct, so this is not the shared code of reference types.
            (typeof(MotionWorld), "GrowCallbacks", typeof(MotionWorld.LoopCallback)),
            (typeof(Array), nameof(Array.Resize), typeof(long)), (typeof(Array), nameof(Array.Resize), typeof(IntPtr)),
            (typeof(Array), nameof(Array.Empty), typeof(PagePrecompute.Task)), (typeof(Array), nameof(Array.Empty), typeof(System.Runtime.InteropServices.GCHandle)),
            (typeof(Array), nameof(Array.Empty), typeof(float)), (typeof(Array), nameof(Array.Empty), typeof(IntPtr)),
            (typeof(Unity.Collections.LowLevel.Unsafe.UnsafeUtility), nameof(Unity.Collections.LowLevel.Unsafe.UnsafeUtility.AddressOf), typeof(PagePrecompute.SampleJob)),
            // Internal: null where Unity has no such type, then skipped.
            (typeof(Unity.Collections.LowLevel.Unsafe.UnsafeUtility).Assembly.GetType("Unity.Collections.LowLevel.Unsafe.UnsafeUtilityInternal"), "AddressOf", typeof(PagePrecompute.SampleJob)),
        };

        internal static int Run()
        {
            // Static constructors first: Mono compiles a method that reads a static field of a class not
            // initialized yet with a check of that class on every read, and keeps that code (v3-natural,
            // 64,000 tweens: 2.45 against 1.75 ms a frame). The constructors of these types only make
            // managed objects.
            try
            {
                foreach (var type in Types) Initialize(type);
            }
            catch (Exception) { return 0; } // Reflection itself failed: everything compiles on first use.
            int prepared = 0;
            var shared = new[] { typeof(object), typeof(MotionData) };
            foreach (var type in Types) prepared += Prepare(type, shared);
            foreach (var type in Resized)
                prepared += PrepareNamed(typeof(Array), nameof(Array.Resize), type);
            foreach (var type in Kernels)
                foreach (var nested in type.GetNestedTypes(BindingFlags.NonPublic | BindingFlags.Public))
                {
                    if (!nested.Name.EndsWith("$BurstDirectCall", StringComparison.Ordinal)) continue;
                    var pointer = nested.GetMethod("GetFunctionPointer", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic, null, Type.EmptyTypes, null);
                    try
                    {
                        pointer?.Invoke(null, null);
                        prepared++;
                    }
                    catch (Exception) { } // Looked up on its first call instead.
                }
            TouchKernels();
            // Not in the CoreCLR player (no Mono.Runtime type): there it saved 40-150 us once a process
            // and the first update of 64,000 Color tweens with the player loop's scheduler took 842 against
            // 1,223 us (median of 6 runs; 8 of 10 runs slower), with the same allocations and no
            // collection or compilation in it. The cause is not known.
            if (Type.GetType("Mono.Runtime") != null) TouchPrecompute();
            foreach (var job in Jobs)
            {
                try
                {
                    prepared += PrepareGeneric(typeof(IJobParallelForExtensions), job);
                    var jobStruct = typeof(IJobParallelForExtensions).GetNestedType("ParallelForJobStruct`1", BindingFlags.NonPublic);
                    if (jobStruct != null) prepared += Prepare(jobStruct.MakeGenericType(job), new[] { job });
                }
                catch (Exception) { } // Compiled at the first schedule instead.
            }
            const BindingFlags any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly;
            foreach (var (type, names) in Callees)
            {
                try
                {
                    foreach (var name in names)
                    {
                        if (name == ".ctor")
                        {
                            foreach (var constructor in type.GetConstructors(any))
                                if (!constructor.IsStatic) prepared += Prepare(constructor);
                            continue;
                        }
                        foreach (var method in type.GetMethods(any))
                            if (method.Name == name && !method.IsAbstract && !method.ContainsGenericParameters) prepared += Prepare(method);
                    }
                }
                catch (Exception) { } // Compiled on first use instead.
            }
            foreach (var (type, name, argument) in GenericCallees)
                prepared += PrepareNamed(type, name, argument);
            var empty = typeof(Array).GetMethod(nameof(Array.Empty), Type.EmptyTypes);
            foreach (var argument in Resized)
            {
                foreach (var (type, name) in ResizeCallees)
                    prepared += PrepareNamed(type, name, argument);
                // Runs the static constructor of the runtime's cached empty array of the type, which the
                // world's arrays start as.
                try { empty?.MakeGenericMethod(argument).Invoke(null, null); }
                catch (Exception) { }
            }
            foreach (var (value, adapter) in Values)
            {
                try
                {
                    var sink = typeof(SinkObj<>).MakeGenericType(value);
                    var arguments = new[] { typeof(object), sink, typeof(MotionData) };
                    var builder = typeof(MotionBuilder<,,>).MakeGenericType(value, typeof(NoOptions), adapter);
                    var store = typeof(ValueStore<,,,>).MakeGenericType(value, typeof(NoOptions), adapter, sink);
                    var track = typeof(ValueTrack<,,,>).MakeGenericType(value, typeof(NoOptions), adapter, sink);
                    foreach (var type in new[] { adapter, sink, builder, track, store }) Initialize(type);
                    foreach (var type in new[] { adapter, sink, builder, track, store }) prepared += Prepare(type, arguments);
                    prepared += Prepare(typeof(MotionWorld).GetMethod(nameof(MotionWorld.GetValueSamples), BindingFlags.Instance | BindingFlags.NonPublic).MakeGenericMethod(value));
                    prepared += Prepare(typeof(ValuePages).GetMethod(nameof(ValuePages.WriteTimeline), BindingFlags.Static | BindingFlags.NonPublic).MakeGenericMethod(value, sink));
                    // The page writers over the value itself (WriteObjectValues<TValue>), which the pass
                    // over ValuePages above compiled for object.
                    prepared += PrepareGeneric(typeof(ValuePages), value);
                }
                catch (Exception) { } // Compiled on first use instead.
            }
            return prepared;
        }

        // What runs the first time a world has enough bindings for the page workers, and the first page
        // of tweens with their own durations or easings: all the thread does in IL2CPP players.
        static void Touch()
        {
            try
            {
                TouchKernels();
                TouchPrecompute();
            }
            finally { Volatile.Write(ref FinishedAt, System.Diagnostics.Stopwatch.GetTimestamp()); }
        }

        // Makes the page workers' buffers once and drops them: the first tick with workers made them
        // on the main thread and paid for setting up their types (the arrays of tasks, pins and handles,
        // and on Mono the Array.Resize of each). natural-end with 5,000 tweens, the first tick with
        // workers of a process: new Buffers 140-280 us in every player, Ensure on Mono 110-130 us more.
        // Only managed arrays of an object no other thread sees: nothing is pinned or scheduled here.
        static void TouchPrecompute()
        {
            try
            {
                var buffers = new PagePrecompute.Buffers();
                buffers.Ensure(MotionPage.Size, 1);
                buffers.EnsureFloats(MotionPage.Size);
                buffers.EnsureComponents(MotionPage.Size);
            }
            catch (Exception) { } // Made on the first tick with workers instead.
        }

        // Calls each Burst kernel of the float and value pages once with nothing to do: the first call
        // looks the kernel up in the Burst library, and on Mono and CoreCLR compiles the managed method
        // that calls it. The first page of tweens with their own durations or easings otherwise paid this
        // in its first update (natural-end, 256 tweens, the first such row of a process: 1.4-1.5 ms, once
        // 20 ms, in IL2CPP; 250-290 us in Mono, against 20-130 us in LitMotion). Every loop runs count
        // times, so the null pointers are never read.
        static unsafe void TouchKernels()
        {
            try
            {
                FloatCurveKernel.Evaluate(null, null, 0, 0, float.NaN);
                FloatCurveKernel.EvaluateShared(null, null, null, 0, 0, 0f);
                FloatCurveKernel.EvaluateTimelinesAll(null, null, null, null, null, null, null, 0, 0);
                FloatCurveKernel.EvaluateTimelineComponents(null, null, null, null, null, null, null, null, 0, 0, 0, 0);
                FloatCurveKernel.EvaluateStaggeredAll(null, null, null, null, null, null, null, 0, 0);
                FloatCurveKernel.InterpolateComponentsStaggered(null, null, null, null, null, null, null, 0, 0, 0, 0);
                FloatCurveKernel.InterpolateComponents(null, null, null, 0, 0f);
                FloatCurveKernel.InterpolateComponentsGathered(null, null, null, null, 0, 0, 0f);
                FloatCurveKernel.InterpolateComponentsVaried(null, null, null, null, 0, 0, 0, null);
            }
            catch (Exception) { } // Looked up on its first call instead.
        }

        static void Initialize(Type type)
        {
            if (type.ContainsGenericParameters) return;
            try { RuntimeHelpers.RunClassConstructor(type.TypeHandle); }
            catch (Exception) { } // Runs on first use instead, as without the warm-up.
            foreach (var nested in type.GetNestedTypes(BindingFlags.Public | BindingFlags.NonPublic)) Initialize(Close(nested, type));
        }

        static int PrepareGeneric(Type type, Type argument)
        {
            int prepared = 0;
            foreach (var method in type.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.DeclaredOnly))
            {
                if (!method.IsGenericMethodDefinition || method.GetGenericArguments().Length != 1) continue;
                if (!Meets(method.GetGenericArguments()[0], argument)) continue;
                try { prepared += Prepare(method.MakeGenericMethod(argument)); }
                catch (ArgumentException) { }
            }
            return prepared;
        }

        // The generic methods of one type parameter named name, for argument.
        static int PrepareNamed(Type type, string name, Type argument)
        {
            if (type == null) return 0;
            int prepared = 0;
            const BindingFlags any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly;
            try
            {
                foreach (var method in type.GetMethods(any))
                    if (method.Name == name && method.IsGenericMethodDefinition && method.GetGenericArguments().Length == 1 &&
                        Meets(method.GetGenericArguments()[0], argument))
                        prepared += Prepare(method.MakeGenericMethod(argument));
            }
            catch (Exception) { } // Compiled on first use instead.
            return prepared;
        }

        static bool Meets(Type parameter, Type argument)
        {
            var flags = parameter.GenericParameterAttributes;
            if ((flags & GenericParameterAttributes.ReferenceTypeConstraint) != 0 && argument.IsValueType) return false;
            if ((flags & GenericParameterAttributes.NotNullableValueTypeConstraint) != 0 && !argument.IsValueType) return false;
            foreach (var constraint in parameter.GetGenericParameterConstraints())
            {
                if (constraint == typeof(ValueType)) continue;
                if (constraint.ContainsGenericParameters)
                {
                    // An interface over the parameter itself (IPageWriter<TValue, TSink>): the argument
                    // must implement that generic interface.
                    if (!constraint.IsGenericType) return false;
                    var definition = constraint.GetGenericTypeDefinition();
                    bool found = false;
                    foreach (var implemented in argument.GetInterfaces())
                        if (implemented.IsGenericType && implemented.GetGenericTypeDefinition() == definition) { found = true; break; }
                    if (!found) return false;
                }
                else if (!constraint.IsAssignableFrom(argument)) return false;
            }
            return true;
        }

        // A type nested in a generic type is itself generic over its parent's parameters: close it with
        // the parent's arguments.
        static Type Close(Type nested, Type parent)
        {
            if (!nested.IsGenericTypeDefinition || !parent.IsConstructedGenericType) return nested;
            var arguments = parent.GetGenericArguments();
            if (nested.GetGenericArguments().Length != arguments.Length) return nested;
            try { return nested.MakeGenericType(arguments); }
            catch (ArgumentException) { return nested; }
        }

        // A generic method of one type parameter is compiled for the first of arguments that meets its
        // constraints; other generic methods are left to their first call.
        static int Prepare(Type type, Type[] arguments)
        {
            const BindingFlags all = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly;
            int prepared = 0;
            if (type.ContainsGenericParameters) return 0;
            foreach (var method in type.GetMethods(all))
            {
                if (method.IsAbstract) continue;
                if (!method.ContainsGenericParameters) prepared += Prepare(method);
                else if (method.IsGenericMethodDefinition && method.GetGenericArguments().Length == 1)
                {
                    var parameter = method.GetGenericArguments()[0];
                    foreach (var argument in arguments)
                    {
                        // Checked first: a failed MakeGenericMethod throws, and the first exceptions of a
                        // process cost milliseconds.
                        if (!Meets(parameter, argument)) continue;
                        MethodInfo closed;
                        try { closed = method.MakeGenericMethod(argument); }
                        catch (ArgumentException) { continue; }
                        prepared += Prepare(closed);
                        break;
                    }
                }
            }
            foreach (var constructor in type.GetConstructors(all))
                if (!constructor.IsStatic) prepared += Prepare(constructor);
            foreach (var nested in type.GetNestedTypes(BindingFlags.Public | BindingFlags.NonPublic))
                prepared += Prepare(Close(nested, type), arguments);
            return prepared;
        }

        // Unity's Mono implements PrepareMethod as an empty method; there a method's function pointer
        // is its compiled code, so asking for it compiles the method. CoreCLR compiles in PrepareMethod.
        static readonly bool mono = Type.GetType("Mono.Runtime") != null;

        static int Prepare(MethodBase method)
        {
            try
            {
                if (mono) method.MethodHandle.GetFunctionPointer();
                else RuntimeHelpers.PrepareMethod(method.MethodHandle);
                return 1;
            }
            catch (Exception) { return 0; } // A method the runtime cannot compile now is compiled on its first call.
        }

        static void Run(object _)
        {
            // Nothing here may end the player: whatever is not compiled now is compiled on first use.
            try { Run(); }
            catch (Exception) { }
            Volatile.Write(ref FinishedAt, System.Diagnostics.Stopwatch.GetTimestamp());
        }
    }
}
