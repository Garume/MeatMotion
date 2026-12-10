using System;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading;

namespace MeatMotion
{
    // Compiles the update and creation code on a background thread when the player starts (Mono and
    // CoreCLR players; IL2CPP compiles ahead of time and the editor reloads its domain too often).
    // Without it the main thread compiled them in the frames that first created and updated tweens:
    // on CoreCLR the first update of a process took 8.3 ms, 7.0 ms of it compiling 58 methods.
    // A method the main thread calls while this thread compiles it waits for that compilation.
    internal static class Warmup
    {
        static int started;

        internal static void Start()
        {
#if !UNITY_EDITOR && !ENABLE_IL2CPP
            if (Interlocked.Exchange(ref started, 1) != 0) return;
            var thread = new Thread(Run) { IsBackground = true, Name = "MeatMotion warm-up", Priority = ThreadPriority.BelowNormal };
            thread.Start();
#endif
        }

        // The types whose code every float or value tween runs, with their nested types; their generic
        // methods are left to the first call (their instantiations depend on the user's types), except
        // the array resizes of the world's own arrays.
        static readonly Type[] Types =
        {
            typeof(MotionWorld), typeof(FloatPages), typeof(ValuePages), typeof(PagePrecompute), typeof(PageCarry),
            typeof(MotionNode), typeof(MotionPage), typeof(PageChannels), typeof(ValueChannelsBase), typeof(FloatChannels),
            typeof(MotionData), typeof(MotionTiming), typeof(FloatMotionBuilder), typeof(MotionHandle), typeof(MotionUpdateDriver),
            typeof(MotionScheduler), typeof(WorldScheduler), typeof(MotionDebugger), typeof(EaseUtility),
        };

        static readonly Type[] Resized =
        {
            typeof(MotionData), typeof(SlotState), typeof(MotionTiming), typeof(MotionPage), typeof(double), typeof(int), typeof(ulong),
        };

        // Burst-compiled methods are called through function pointers that each look themselves up, with
        // reflection, on their first call.
        static readonly Type[] Kernels = { typeof(FloatCurveKernel) };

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
            foreach (var type in Types) prepared += Prepare(type);
            var resize = typeof(Array).GetMethod(nameof(Array.Resize));
            foreach (var type in Resized)
                prepared += Prepare(resize.MakeGenericMethod(type));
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
            return prepared;
        }

        static void Initialize(Type type)
        {
            if (type.ContainsGenericParameters) return;
            try { RuntimeHelpers.RunClassConstructor(type.TypeHandle); }
            catch (Exception) { } // Runs on first use instead, as without the warm-up.
            foreach (var nested in type.GetNestedTypes(BindingFlags.Public | BindingFlags.NonPublic)) Initialize(nested);
        }

        static int Prepare(Type type)
        {
            const BindingFlags all = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly;
            int prepared = 0;
            if (type.ContainsGenericParameters) return 0;
            foreach (var method in type.GetMethods(all))
                if (!method.IsAbstract && !method.ContainsGenericParameters) prepared += Prepare(method);
            foreach (var constructor in type.GetConstructors(all))
                if (!constructor.IsStatic) prepared += Prepare(constructor);
            foreach (var nested in type.GetNestedTypes(BindingFlags.Public | BindingFlags.NonPublic)) prepared += Prepare(nested);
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

        static void Run(object _) => Run();
    }
}
