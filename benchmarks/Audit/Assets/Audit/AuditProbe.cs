using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Profiling;

namespace Audit
{
    // Runs every workload once for the library named in AUDIT_LIB (meat or lit), writes AUDIT_CSV and quits.
    // Each workload: create (timed, with the first update and frame), 30 deterministic frames (check value,
    // AUDIT_DUMP), a wall-clock warm-up (AUDIT_WARM s, for CoreCLR tier-up), then the workload is torn down
    // and created again so that both libraries run the same operations from the same state: AUDIT_WARMFRAMES
    // frames, then AUDIT_FRAMES frames each timed on its own (median, mean, p95 of single frames).
    // Automatic GC stays on unless AUDIT_ALLOC is set (allocation diagnostics on Mono and IL2CPP read the heap
    // size, which needs collections off).
    public sealed class AuditProbe : MonoBehaviour
    {
        const double Dt = 1d / 60;
        const float Long = 1e7f; // never ends inside a run, even for the cheapest workloads

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (Environment.GetEnvironmentVariable("AUDIT_CSV") == null) return;
            var go = new GameObject("audit");
            DontDestroyOnLoad(go);
            go.AddComponent<AuditProbe>();
        }

        static float Hash(int i, int salt = 0)
        {
            uint x = (uint)(i * 747796405 + salt * 2891336453 + 1);
            x ^= x >> 17; x *= 0xed5ad4bb; x ^= x >> 11; x *= 0xac4c1b51; x ^= x >> 15;
            return (x & 0xffffff) / 16777216f;
        }

        // ---------- measurement helpers ----------
        static string allocMode;
        static long AllocNow() => allocMode == "thread" ? GC.GetAllocatedBytesForCurrentThread() :
            allocMode == "monoused" ? Profiler.GetMonoUsedSizeLong() : 0;
        static byte[] keep;
        static void PickAllocMode()
        {
            foreach (var mode in new[] { "thread", "monoused" })
            {
                allocMode = mode;
                try
                {
                    long a = AllocNow();
                    keep = new byte[65536];
                    long b = AllocNow();
                    if (b - a >= 65536 && b - a < 65536 * 4) return;
                }
                catch (Exception) { }
            }
            allocMode = "none";
        }
        static long Native() => Profiler.GetTotalAllocatedMemoryLong();

        // CPU time of every thread of the process, in 100 ns units. IL2CPP does not implement
        // Process.TotalProcessorTime, so this asks Windows directly (the same numbers).
        [System.Runtime.InteropServices.DllImport("kernel32.dll")]
        static extern IntPtr GetCurrentProcess();
        [System.Runtime.InteropServices.DllImport("kernel32.dll")]
        static extern bool GetProcessTimes(IntPtr process, out long creation, out long exit, out long kernel, out long user);
        static long CpuNow() { GetProcessTimes(GetCurrentProcess(), out _, out _, out long kernel, out long user); return kernel + user; }
        static long Managed() => GC.GetTotalMemory(true);

        // JIT compilation time and count of the main thread (System.Runtime.JitInfo, CoreCLR only; -1 elsewhere).
        // Delegates, not MethodInfo.Invoke, so that reading them allocates nothing.
        static readonly Func<bool, TimeSpan> jitTime = JitDelegate<Func<bool, TimeSpan>>("GetCompilationTime");
        static readonly Func<bool, long> jitCount = JitDelegate<Func<bool, long>>("GetCompiledMethodCount");
        static T JitDelegate<T>(string name) where T : Delegate
        {
            var method = Type.GetType("System.Runtime.JitInfo")?.GetMethod(name, new[] { typeof(bool) });
            return method == null ? null : (T)Delegate.CreateDelegate(typeof(T), method, false);
        }
        static long JitTicks() => jitTime == null ? -1 : jitTime(true).Ticks;
        static long JitCount() => jitCount == null ? -1 : jitCount(true);

        // The process's private bytes (committed memory of its own), after Managed() has collected: unlike
        // Managed(), it includes native allocations (LitMotion keeps its motion data in native arrays,
        // and Native() is 0 in a Release player). It also includes memory an allocator keeps after freeing
        // it, so deltas are an upper bound for both libraries.
        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
        struct MemoryCounters
        {
            public uint cb, PageFaultCount;
            public UIntPtr PeakWorkingSetSize, WorkingSetSize, QuotaPeakPagedPoolUsage, QuotaPagedPoolUsage,
                QuotaPeakNonPagedPoolUsage, QuotaNonPagedPoolUsage, PagefileUsage, PeakPagefileUsage, PrivateUsage;
        }
        [System.Runtime.InteropServices.DllImport("kernel32.dll")]
        static extern bool K32GetProcessMemoryInfo(IntPtr process, ref MemoryCounters counters, uint size);
        static long Private()
        {
            var counters = new MemoryCounters { cb = (uint)System.Runtime.InteropServices.Marshal.SizeOf<MemoryCounters>() };
            return K32GetProcessMemoryInfo(GetCurrentProcess(), ref counters, counters.cb) ? (long)counters.PrivateUsage.ToUInt64() : 0;
        }
        static double Us(long ticks) => ticks * 1e6 / Stopwatch.Frequency;

        // ---------- workloads ----------
        abstract class Work
        {
            public string Name;
            public int N;
            public Target[] Targets;
            public Transform[] Transforms;
            protected GameObject parent;
            public virtual int Slots => N;
            public virtual void Prepare()
            {
                Targets = new Target[Math.Max(N, 1)];
                for (int i = 0; i < Targets.Length; i++) Targets[i] = new Target();
            }
            public abstract void Create(Lib lib);
            public virtual void Frame(Lib lib, int frame) => lib.Update(Dt);
            public virtual void Teardown(Lib lib) { for (int i = 0; i < Slots; i++) lib.Cancel(i); }
            public virtual double Check() { double s = 0; foreach (var t in Targets) s += t.Value; return s; }
            // Every value a target holds, for AUDIT_DUMP (compared target by target between the libraries).
            public virtual void Dump(BinaryWriter b) { foreach (var t in Targets) b.Write(t.Value); }
            // Puts the targets back to their state before Create (values and workload counters), for the timed run.
            public virtual void Restart()
            {
                if (Targets != null) foreach (var t in Targets) t.Value = 0;
                if (Transforms != null) foreach (var t in Transforms) t.position = Vector3.zero;
            }
            public virtual void Cleanup() { if (parent != null) Destroy(parent); if (Transforms != null) foreach (var t in Transforms) if (t != null) Destroy(t.gameObject); }
        }

        // Same start, same duration, same ease: the shape the old comparison rows used.
        sealed class Uniform : Work
        {
            public override void Create(Lib lib)
            {
                // AUDIT_TRACE: the time of each of the first 16 creations (diagnostics only).
                if (Trace != null && N <= 16)
                {
                    for (int i = 0; i < N; i++)
                    {
                        long t = System.Diagnostics.Stopwatch.GetTimestamp();
                        lib.Float(i, Targets[i], Long, 1, 0, false);
                        Trace[i] = System.Diagnostics.Stopwatch.GetTimestamp() - t;
                    }
                    return;
                }
                for (int i = 0; i < N; i++) lib.Float(i, Targets[i], Long, 1, 0, false);
            }
            public static long[] Trace = Environment.GetEnvironmentVariable("AUDIT_TRACE") != null ? new long[16] : null;
        }

        // UI-like: durations 0.3-1.5 s, six eases, start offsets 0-0.5 s, endless yoyo.
        sealed class UiMixed : Work
        {
            public override void Create(Lib lib)
            {
                for (int i = 0; i < N; i++) lib.Float(i, Targets[i], 0.3f + 1.2f * Hash(i, 1), i % 6, 0.5f * Hash(i, 2), true);
            }
        }

        // Durations 0.2-2 s; every tween that ends is replaced at once, so about N/66 end each frame.
        sealed class Natural : Work
        {
            double[] ends; double now; int generation;
            public override void Create(Lib lib)
            {
                ends = new double[N]; now = 0; generation = 0;
                for (int i = 0; i < N; i++) { float d = 0.2f + 1.8f * Hash(i, 3); lib.Float(i, Targets[i], d, i % 6, 0, false); ends[i] = d; }
            }
            public override void Frame(Lib lib, int frame)
            {
                lib.Update(Dt); now += Dt; generation++;
                for (int i = 0; i < N; i++)
                {
                    if (ends[i] > now) continue;
                    float d = 0.2f + 1.8f * Hash(i, 3 + generation);
                    lib.Float(i, Targets[i], d, i % 6, 0, false);
                    ends[i] = now + d;
                }
            }
        }

        // Long uniform tweens; each frame 1% are cancelled and created again.
        sealed class Churn : Work
        {
            int next;
            public override void Create(Lib lib) { for (int i = 0; i < N; i++) lib.Float(i, Targets[i], Long, 1, 0, false); next = 0; }
            public override void Frame(Lib lib, int frame)
            {
                int k = Math.Max(1, N / 100);
                for (int j = 0; j < k; j++) { lib.Cancel(next); lib.Float(next, Targets[next], Long, 1, 0, false); next = (next + 1) % N; }
                lib.Update(Dt);
            }
        }

        // A third delayed (0-1 s), a third yoyo loops, a third plain; 0.5% are cancelled and recreated per frame.
        sealed class Mixed : Work
        {
            int next;
            void Make(Lib lib, int i, int salt)
            {
                switch (i % 3)
                {
                    case 0: lib.Float(i, Targets[i], Long, i % 6, Hash(i, salt), false); break;
                    case 1: lib.Float(i, Targets[i], 0.5f + 0.5f * Hash(i, salt), i % 6, 0, true); break;
                    default: lib.Float(i, Targets[i], Long, i % 6, 0, false); break;
                }
            }
            public override void Create(Lib lib) { for (int i = 0; i < N; i++) Make(lib, i, 4); next = 0; }
            public override void Frame(Lib lib, int frame)
            {
                int k = Math.Max(1, N / 200);
                for (int j = 0; j < k; j++) { lib.Cancel(next); Make(lib, next, 5 + frame); next = (next + 1) % N; }
                lib.Update(Dt);
            }
        }

        // UI-like tweens that the game also drives: each frame 1% are seeked, paused (speed 0),
        // resumed (speed 1) or set to half speed, in turn. Over time about a quarter are paused and a
        // quarter run at half speed.
        sealed class Interactive : Work
        {
            int next;
            public override void Create(Lib lib)
            {
                for (int i = 0; i < N; i++) lib.Float(i, Targets[i], 0.3f + 1.2f * Hash(i, 1), i % 6, 0.5f * Hash(i, 2), true);
                next = 0;
            }
            public override void Frame(Lib lib, int frame)
            {
                int k = Math.Max(1, N / 100);
                for (int j = 0; j < k; j++)
                {
                    int i = next;
                    switch ((int)(Hash(i, frame) * 4))
                    {
                        case 0: lib.Seek(i, Hash(i, frame + 7) * 1.5); break;
                        case 1: lib.Speed(i, 0f); break;
                        case 2: lib.Speed(i, 1f); break;
                        default: lib.Speed(i, 0.5f); break;
                    }
                    next = (next + 1) % N;
                }
                lib.Update(Dt);
            }
        }

        // N/8 looping sequences of 8 children of 0.25 s each.
        sealed class Sequences : Work
        {
            public bool SeekOnly;
            public override int Slots => N / 8;
            public override void Create(Lib lib) { for (int s = 0; s < Slots; s++) lib.Sequence(s, Targets, s * 8, 8, 0.25f); }
            public override void Frame(Lib lib, int frame)
            {
                if (!SeekOnly) { lib.Update(Dt); return; }
                for (int s = 0; s < Slots; s++) lib.Seek(s, (frame * 0.0371 + s * 0.013) % 2.0);
            }
        }

        // Vector3 position tweens through the normal BindToPosition, on separate roots or under one parent.
        sealed class Transforms_ : Work
        {
            public bool Shared;
            public override void Prepare()
            {
                Transforms = new Transform[N];
                if (Shared) parent = new GameObject("parent");
                for (int i = 0; i < N; i++)
                {
                    var go = new GameObject();
                    if (Shared) go.transform.SetParent(parent.transform, false);
                    Transforms[i] = go.transform;
                }
                Targets = new Target[0];
            }
            public override void Create(Lib lib) { for (int i = 0; i < N; i++) lib.Vector(i, Transforms[i], Long); }
            public override double Check() { double s = 0; foreach (var t in Transforms) { var p = t.position; s += p.x + p.y + p.z; } return s; }
            public override void Dump(BinaryWriter b) { foreach (var t in Transforms) { var p = t.position; b.Write(p.x); b.Write(p.y); b.Write(p.z); } }
            public override void Cleanup() { if (Shared) { Destroy(parent); return; } base.Cleanup(); }
        }

        // Value tweens with the float workloads' varied shapes. Kind 0: Vector3 field, 1: Color field.
        abstract class ValueWork : Work
        {
            public int Kind;
            public VTarget[] V;
            public override void Prepare() { base.Prepare(); V = new VTarget[Math.Max(N, 1)]; for (int i = 0; i < V.Length; i++) V[i] = new VTarget(); }
            protected void Make(Lib lib, int i, float d, int ease, float delay, bool yoyo)
            {
                if (Kind == 0) lib.Vec3(i, V[i], d, ease, delay, yoyo); else lib.Col(i, V[i], d, ease, delay, yoyo);
            }
            public override double Check() { double s = 0; foreach (var t in V) s += t.V.x + t.V.y + t.V.z + t.C.r + t.C.g + t.C.b + t.C.a; return s; }
            public override void Restart() { base.Restart(); foreach (var t in V) { t.V = default; t.C = default; } }
            public override void Dump(BinaryWriter b)
            {
                base.Dump(b);
                foreach (var t in V) { b.Write(t.V.x); b.Write(t.V.y); b.Write(t.V.z); b.Write(t.C.r); b.Write(t.C.g); b.Write(t.C.b); b.Write(t.C.a); }
            }
        }

        // ui-mixed with values.
        sealed class ValueUi : ValueWork
        {
            public override void Create(Lib lib) { for (int i = 0; i < N; i++) Make(lib, i, 0.3f + 1.2f * Hash(i, 1), i % 6, 0.5f * Hash(i, 2), true); }
        }

        // natural-end with values.
        sealed class ValueNatural : ValueWork
        {
            double[] ends; double now; int generation;
            public override void Create(Lib lib)
            {
                ends = new double[N]; now = 0; generation = 0;
                for (int i = 0; i < N; i++) { float d = 0.2f + 1.8f * Hash(i, 3); Make(lib, i, d, i % 6, 0, false); ends[i] = d; }
            }
            public override void Frame(Lib lib, int frame)
            {
                lib.Update(Dt); now += Dt; generation++;
                for (int i = 0; i < N; i++)
                {
                    if (ends[i] > now) continue;
                    float d = 0.2f + 1.8f * Hash(i, 3 + generation);
                    Make(lib, i, d, i % 6, 0, false);
                    ends[i] = now + d;
                }
            }
        }

        // natural-end where a tween that ends comes back as the next of float, Vector3, Color (AUDIT_TYPEMIX only):
        // the slots a library frees are taken by tweens of another value type.
        sealed class TypeNatural : ValueWork
        {
            double[] ends; int[] kinds; double now; int generation;
            void Make1(Lib lib, int i, float d)
            {
                switch (kinds[i])
                {
                    case 0: lib.Float(i, Targets[i], d, i % 6, 0, false); break;
                    case 1: lib.Vec3(i, V[i], d, i % 6, 0, false); break;
                    default: lib.Col(i, V[i], d, i % 6, 0, false); break;
                }
            }
            public override void Create(Lib lib)
            {
                ends = new double[N]; kinds = new int[N]; now = 0; generation = 0;
                for (int i = 0; i < N; i++) { float d = 0.2f + 1.8f * Hash(i, 3); kinds[i] = i % 3; Make1(lib, i, d); ends[i] = d; }
            }
            public override void Frame(Lib lib, int frame)
            {
                lib.Update(Dt); now += Dt; generation++;
                for (int i = 0; i < N; i++)
                {
                    if (ends[i] > now) continue;
                    float d = 0.2f + 1.8f * Hash(i, 3 + generation);
                    kinds[i] = (kinds[i] + 1) % 3;
                    Make1(lib, i, d);
                    ends[i] = now + d;
                }
            }
            public override double Check() { double s = base.Check(); foreach (var t in Targets) s += t.Value; return s; }
        }

        // delay-loop-cancel with values.
        sealed class ValueMixed : ValueWork
        {
            int next;
            void Make3(Lib lib, int i, int salt)
            {
                switch (i % 3)
                {
                    case 0: Make(lib, i, Long, i % 6, Hash(i, salt), false); break;
                    case 1: Make(lib, i, 0.5f + 0.5f * Hash(i, salt), i % 6, 0, true); break;
                    default: Make(lib, i, Long, i % 6, 0, false); break;
                }
            }
            public override void Create(Lib lib) { for (int i = 0; i < N; i++) Make3(lib, i, 4); next = 0; }
            public override void Frame(Lib lib, int frame)
            {
                int k = Math.Max(1, N / 200);
                for (int j = 0; j < k; j++) { lib.Cancel(next); Make3(lib, next, 5 + frame); next = (next + 1) % N; }
                lib.Update(Dt);
            }
        }

        // Transform positions with ui-mixed shapes (varied duration, ease, delay, yoyo), separate roots.
        sealed class TransformMixed : Work
        {
            public override void Prepare()
            {
                Transforms = new Transform[N];
                for (int i = 0; i < N; i++) Transforms[i] = new GameObject().transform;
                Targets = new Target[0];
            }
            public override void Create(Lib lib) { for (int i = 0; i < N; i++) lib.Pos(i, Transforms[i], 0.3f + 1.2f * Hash(i, 1), i % 6, 0.5f * Hash(i, 2), true); }
            public override double Check() { double s = 0; foreach (var t in Transforms) { var p = t.position; s += p.x + p.y + p.z; } return s; }
            public override void Dump(BinaryWriter b) { foreach (var t in Transforms) { var p = t.position; b.Write(p.x); b.Write(p.y); b.Write(p.z); } }
        }

        // ---------- validation set (AUDIT_SET=validation): callbacks, awaits and closures ----------
        // These workloads were added after the main set had been used for tuning. They are not held out:
        // when ui-loopcallback first ran, MeatMotion was 5.8x slower at 4,096 tweens on Mono, and loop
        // callbacks were then moved onto pages (eb68b07) before the published runs.
        // What the callbacks saw goes into the dumps, so both libraries must make the same calls.
        abstract class CallbackWork : Work
        {
            public int Flags;
            protected readonly Callbacks cb = new Callbacks();
            public override double Check() => base.Check() + cb.Completed + cb.Continued + cb.Loops;
            public override void Restart() { base.Restart(); cb.Clear(); }
            public override void Dump(BinaryWriter b)
            {
                base.Dump(b);
                b.Write((float)cb.Completed); b.Write((float)cb.Continued); b.Write((float)cb.Loops);
                b.Write((float)(cb.LoopArgs & 0xFFFFFF)); b.Write((float)(cb.LoopArgs >> 24));
            }
        }

        // natural-end where every tween also has a completion callback (1), a closure Bind (2), an awaiter's
        // continuation (8) or an await in an async method (16).
        sealed class NaturalEx : CallbackWork
        {
            double[] ends; double now; int generation;
            public override void Create(Lib lib)
            {
                cb.Clear();
                ends = new double[N]; now = 0; generation = 0;
                for (int i = 0; i < N; i++) { float d = 0.2f + 1.8f * Hash(i, 3); lib.FloatEx(i, Targets[i], d, i % 6, 0, false, Flags, cb); ends[i] = d; }
            }
            public override void Frame(Lib lib, int frame)
            {
                lib.Update(Dt); now += Dt; generation++;
                for (int i = 0; i < N; i++)
                {
                    if (ends[i] > now) continue;
                    float d = 0.2f + 1.8f * Hash(i, 3 + generation);
                    lib.FloatEx(i, Targets[i], d, i % 6, 0, false, Flags, cb);
                    ends[i] = now + d;
                }
            }
        }

        // ui-mixed with a closure Bind (2) or a loop callback (4).
        sealed class UiEx : CallbackWork
        {
            public override void Create(Lib lib)
            {
                cb.Clear();
                for (int i = 0; i < N; i++) lib.FloatEx(i, Targets[i], 0.3f + 1.2f * Hash(i, 1), i % 6, 0.5f * Hash(i, 2), true, Flags, cb);
            }
        }

        sealed class Idle : Work
        {
            public override void Create(Lib lib) { }
        }

        // ---------- runner ----------
        readonly StringBuilder csv = new StringBuilder();
        string libName, backend;
        double warm, measure;
        int warmFrames, measureFrames;
        string dumpDir;

        // AUDIT_LOOP: Stopwatch ticks of the library's own player-loop system (Update phase) in the last frame,
        // read through two systems placed right before and right after it.
        static long loopBegin, loopLast, loopCalls;
        static Type loopRunner;
        static void HookPlayerLoop()
        {
            var loop = UnityEngine.LowLevel.PlayerLoop.GetCurrentPlayerLoop();
            var entries = loop.subSystemList;
            for (int i = 0; i < entries.Length; i++)
            {
                if (entries[i].type != typeof(UnityEngine.PlayerLoop.Update)) continue;
                var list = new List<UnityEngine.LowLevel.PlayerLoopSystem>(entries[i].subSystemList);
                int at = list.FindIndex(x => x.type == loopRunner);
                if (at < 0) throw new InvalidOperationException("player-loop runner not found: " + loopRunner);
                list.Insert(at + 1, new UnityEngine.LowLevel.PlayerLoopSystem { type = typeof(AuditLoopEnd), updateDelegate = () => { loopLast = Stopwatch.GetTimestamp() - loopBegin; loopCalls++; } });
                list.Insert(at, new UnityEngine.LowLevel.PlayerLoopSystem { type = typeof(AuditLoopBegin), updateDelegate = () => loopBegin = Stopwatch.GetTimestamp() });
                entries[i].subSystemList = list.ToArray();
            }
            UnityEngine.LowLevel.PlayerLoop.SetPlayerLoop(loop);
        }
        struct AuditLoopBegin { }
        struct AuditLoopEnd { }

        void Row(string work, int n, string metric, double value)
        {
            csv.Append(libName).Append(',').Append(backend).Append(',').Append(work).Append(',').Append(n).Append(',')
               .Append(metric).Append(',').Append(value.ToString("R", CultureInfo.InvariantCulture)).Append('\n');
        }

        IEnumerator Start()
        {
            yield return null;
            string path = Environment.GetEnvironmentVariable("AUDIT_CSV");
            var steps = Run();
            while (true)
            {
                bool more;
                try { more = steps.MoveNext(); }
                catch (Exception e) { csv.Append("#error,").Append(e.ToString().Replace('\n', ' ')).Append('\n'); break; }
                if (!more) break;
                yield return null; // lets deferred Destroy run between workloads
            }
            File.WriteAllText(path, csv.ToString());
            Application.Quit();
        }

        IEnumerator Run()
        {
            libName = Environment.GetEnvironmentVariable("AUDIT_LIB") ?? "meat";
            backend = Environment.GetEnvironmentVariable("AUDIT_BACKEND") ?? "?";
            warm = double.Parse(Environment.GetEnvironmentVariable("AUDIT_WARM") ?? "1", CultureInfo.InvariantCulture);
            measure = double.Parse(Environment.GetEnvironmentVariable("AUDIT_MEASURE") ?? "1", CultureInfo.InvariantCulture);
            string only = Environment.GetEnvironmentVariable("AUDIT_ONLY");
            string onlyN = Environment.GetEnvironmentVariable("AUDIT_N");
            bool skipPeak = Environment.GetEnvironmentVariable("AUDIT_NOPEAK") != null;
            Lib lib = libName == "lit" ? new LitLib() : libName == "base" ? new BaseLib() : libName == "basew" ? new BaseLib(true) :
                libName == "meatw" ? new MeatLib(true) : libName == "tjob" ? new TransformJobLib(true) :
                libName == "tmain" ? new TransformJobLib(false) : (Lib)new MeatLib();
            PickAllocMode();
            // Without a per-thread counter, allocations are read from the heap size, so automatic collections must not
            // run: only in an allocation run (AUDIT_ALLOC). Timing runs keep automatic GC on every runtime and
            // record no allocations there.
            if (allocMode == "monoused")
            {
                if (Environment.GetEnvironmentVariable("AUDIT_ALLOC") != null)
                    UnityEngine.Scripting.GarbageCollector.GCMode = UnityEngine.Scripting.GarbageCollector.Mode.Manual;
                else allocMode = "none";
            }
            warmFrames = int.Parse(Environment.GetEnvironmentVariable("AUDIT_WARMFRAMES") ?? "30", CultureInfo.InvariantCulture);
            measureFrames = int.Parse(Environment.GetEnvironmentVariable("AUDIT_FRAMES") ?? "240", CultureInfo.InvariantCulture);
            dumpDir = Environment.GetEnvironmentVariable("AUDIT_DUMP");
            Lib.Loop = Environment.GetEnvironmentVariable("AUDIT_LOOP") != null;
            if (Lib.Loop)
            {
                skipPeak = true; // the precision and peak checks set the clock, which the player loop owns
                loopRunner = libName == "lit" ? typeof(LitMotion.LitMotionLoopRunners.LitMotionUpdate) : typeof(MeatMotion.MotionLoopRunners.Update);
                Time.captureDeltaTime = (float)Dt;
                HookPlayerLoop();
            }
            csv.Append("#config,warm_s=").Append(warm.ToString(CultureInfo.InvariantCulture)).Append(",warmframes=").Append(warmFrames)
               .Append(",frames=").Append(measureFrames).Append(",gc=").Append(UnityEngine.Scripting.GarbageCollector.GCMode)
               .Append(",loop=").Append(Lib.Loop ? 1 : 0).Append(",set=").Append(Environment.GetEnvironmentVariable("AUDIT_SET") ?? "main").Append('\n');
            if (Environment.GetEnvironmentVariable("AUDIT_SOURCE") is string source) csv.Append("#source,").Append(source).Append('\n');
            csv.Append("#runtime,").Append(System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription).Append(",alloc=").Append(allocMode).Append('\n');
            {
                long a = Native();
                var probe = new NativeArray<byte>(1 << 20, Allocator.Persistent);
                long b = Native();
                probe.Dispose();
                csv.Append("#nativeprobe,").Append(b - a).Append('\n');
            }
            lib.Init(64000);
            long baseNative = Native(), baseManaged = Managed();
            if (Environment.GetEnvironmentVariable("AUDIT_RECREATE") is string recreate)
            {
                // Creation of N motions in a fresh world (rep 0) and again after all were cancelled and
                // removed (reps 1..): the second case reuses each library's storage (MeatMotion: slots,
                // nodes, tracks; LitMotion: its arrays), so the difference is what first creation costs.
                int n = int.Parse(Environment.GetEnvironmentVariable("AUDIT_N") ?? "64000", CultureInfo.InvariantCulture);
                var ts = new Target[n]; var vs = new VTarget[n];
                for (int i = 0; i < n; i++) { ts[i] = new Target(); vs[i] = new VTarget(); }
                if (recreate.StartsWith("ex") && Lib.Loop)
                {
                    // Diagnostic: creation with callback flags (ex1 OnComplete, ex8 await, ...) and the first
                    // update after it in the player loop, repeated (AUDIT_REPS) to profile that update.
                    int flags = int.Parse(recreate.Substring(2), CultureInfo.InvariantCulture);
                    var cbs = new Callbacks();
                    int reps = int.Parse(Environment.GetEnvironmentVariable("AUDIT_REPS") ?? "9", CultureInfo.InvariantCulture);
                    for (int rep = 0; rep < reps; rep++)
                    {
                        for (int i = 0; i < n; i++) lib.FloatEx(i, ts[i], 0.2f + 1.8f * Hash(i, 3), i % 6, 0, false, flags, cbs);
                        long c = loopCalls;
                        yield return null;
                        Row("recreate-" + recreate, n, "first_update_us", loopCalls > c ? Us(loopLast) : 0);
                        c = loopCalls;
                        yield return null;
                        Row("recreate-" + recreate, n, "second_update_us", loopCalls > c ? Us(loopLast) : 0);
                        for (int i = 0; i < n; i++) lib.Cancel(i);
                        yield return null;
                        yield return null;
                    }
                    yield break;
                }
                for (int rep = 0; rep < 9; rep++)
                {
                    long t0 = Stopwatch.GetTimestamp();
                    if (recreate == "col") for (int i = 0; i < n; i++) lib.Col(i, vs[i], 10f, i % 6, 0, false);
                    else if (recreate == "vec3") for (int i = 0; i < n; i++) lib.Vec3(i, vs[i], 10f, i % 6, 0, false);
                    // As v3-ui creates them: a delay on most and yoyo loops; build* only configures the builder.
                    else if (recreate == "vec3ui") for (int i = 0; i < n; i++) lib.Vec3(i, vs[i], 0.3f + 1.2f * Hash(i, 1), i % 6, 0.5f * Hash(i, 2), true);
                    else if (recreate == "buildvec3ui") for (int i = 0; i < n; i++) lib.BuildVec3(0.3f + 1.2f * Hash(i, 1), i % 6, 0.5f * Hash(i, 2), true);
                    else if (recreate == "buildvec3") for (int i = 0; i < n; i++) lib.BuildVec3(10f, i % 6, 0, false);
                    else for (int i = 0; i < n; i++) lib.Float(i, ts[i], 10f, i % 6, 0, false);
                    long t1 = Stopwatch.GetTimestamp();
                    Row("recreate-" + recreate, n, rep == 0 ? "first_ns" : "again_ns", (t1 - t0) * 1e9 / Stopwatch.Frequency / n);
                    for (int i = 0; i < n; i++) lib.Cancel(i);
                    lib.Update(0);
                    lib.Update(Dt);
                    yield return null;
                }
                yield break;
            }
            if (Environment.GetEnvironmentVariable("AUDIT_SCHEDPROBE") != null && lib is LitLib litProbe)
            {
                // Rep 0 grows both storages to N; reps 1.. alternate which scheduler goes first.
                // A frame between passes lets the player loop remove the cancelled motions.
                int n = int.Parse(Environment.GetEnvironmentVariable("AUDIT_N") ?? "64000", CultureInfo.InvariantCulture);
                var ts = new Target[n]; var vs = new VTarget[n];
                for (int i = 0; i < n; i++) { ts[i] = new Target(); vs[i] = new VTarget(); }
                for (int c = 0; c < 2; c++)
                    for (int rep = 0; rep < 13; rep++)
                        for (int pass = 0; pass < 2; pass++)
                        {
                            bool manual = (pass == 0) == (rep % 2 == 0);
                            long ticks = litProbe.SchedCreate(manual, c == 1, ts, vs);
                            if (rep > 0) Row(c == 1 ? "sched-color" : "sched-float", n, manual ? "manual_ns" : "playerloop_ns", ticks * 1e9 / Stopwatch.Frequency / n);
                            yield return null;
                        }
                yield break;
            }
            if (Environment.GetEnvironmentVariable("AUDIT_MEMORY") is string memoryWork)
            {
                // Memory only, in a fresh process: first a few tweens of the same kind run, end and are
                // reset, so that what a library allocates once (job setup, static tables, first pages)
                // is not counted per tween. Then N tweens are created and run for 30 frames.
                int n = int.Parse(Environment.GetEnvironmentVariable("AUDIT_N") ?? "64000", CultureInfo.InvariantCulture);
                Work Make(int count) { Work w = memoryWork == "ui-mixed" ? new UiMixed() : (Work)new Uniform(); w.Name = memoryWork; w.N = count; w.Prepare(); return w; }
                var warmup = Make(64);
                warmup.Create(lib);
                for (int f = 0; f < 30; f++) warmup.Frame(lib, f);
                warmup.Teardown(lib);
                lib.Reset();
                for (int f = 0; f < 3; f++) lib.Update(Dt);
                var w = Make(n);
                long n0 = Native(), m0 = Managed(), r0 = Profiler.GetTotalReservedMemoryLong();
                w.Create(lib);
                for (int f = 0; f < 30; f++) w.Frame(lib, f);
                long n1 = Native(), m1 = Managed(), r1 = Profiler.GetTotalReservedMemoryLong();
                Row(w.Name, n, "mem_managed_per_tween_B", (double)(m1 - m0) / n);
                Row(w.Name, n, "mem_native_per_tween_B", (double)(n1 - n0) / n);
                Row(w.Name, n, "mem_reserved_per_tween_B", (double)(r1 - r0) / n);
                w.Teardown(lib);
                lib.Reset();
                for (int f = 0; f < 3; f++) lib.Update(Dt);
                Row(w.Name, n, "retained_managed_B", Managed() - m0);
                Row(w.Name, n, "retained_native_B", Native() - n0);
                Row(w.Name, n, "session_managed_B", Managed() - baseManaged);
                Row(w.Name, n, "session_native_B", Native() - baseNative);
                yield break;
            }

            var plan = new List<Work>();
            void Add(Work w, string name, params int[] counts)
            {
                foreach (int n in counts)
                {
                    var copy = (Work)Activator.CreateInstance(w.GetType());
                    if (w is Sequences sq) ((Sequences)copy).SeekOnly = sq.SeekOnly;
                    if (w is Transforms_ tr) ((Transforms_)copy).Shared = tr.Shared;
                    if (w is ValueWork vw) ((ValueWork)copy).Kind = vw.Kind;
                    if (w is NaturalEx ne) ((NaturalEx)copy).Flags = ne.Flags;
                    if (w is UiEx ue) ((UiEx)copy).Flags = ue.Flags;
                    copy.Name = name; copy.N = n; plan.Add(copy);
                }
            }
            bool diag = Environment.GetEnvironmentVariable("AUDIT_DIAG") != null;
            if (Environment.GetEnvironmentVariable("AUDIT_WORKERS") is string workers)
                Unity.Jobs.LowLevel.Unsafe.JobsUtility.JobWorkerCount = int.Parse(workers, CultureInfo.InvariantCulture);
            csv.Append("#workers,").Append(Unity.Jobs.LowLevel.Unsafe.JobsUtility.JobWorkerCount).AppendLine();
            if (diag)
            {
                lib = new TimedLib(lib);
                Add(new UiMixed(), "ui-mixed", 4096, 16384, 64000);
                Add(new Natural(), "natural-end", 4096, 16384, 64000);
                Add(new ValueNatural(), "v3-natural", 4096, 64000);
                Add(new ValueUi(), "v3-ui", 64000);
                Add(new Interactive(), "interactive", 4096, 16384, 64000);
                Add(new Mixed(), "delay-loop-cancel", 4096, 16384, 64000);
                Add(new Churn(), "churn", 64000);
                // creation right after churn, then the same creation in a world that was only reset
                Add(new Uniform(), "uniform-after-churn", 64000);
                Add(new Uniform(), "uniform-again", 64000);
                Add(new Sequences(), "sequence", 2048, 8192, 16384, 32000);
                Add(new Sequences { SeekOnly = true }, "seek", 2048, 8192, 16384, 32000);
            }
            else if (Environment.GetEnvironmentVariable("AUDIT_SET") == "validation")
            {
                // Added after the main set was used for tuning; ui-loopcallback was then tuned on (see CallbackWork).
                Add(new Uniform(), "first-uniform", 64000);
                Add(new Idle(), "idle", 0);
                Add(new NaturalEx { Flags = 1 }, "natural-oncomplete", 256, 4096, 64000);
                Add(new NaturalEx { Flags = 2 }, "natural-closure", 256, 4096, 64000);
                Add(new NaturalEx { Flags = 8 }, "natural-await", 256, 4096, 64000);
                Add(new NaturalEx { Flags = 16 }, "natural-asyncawait", 256, 4096, 64000);
                Add(new UiEx { Flags = 2 }, "ui-closure", 256, 4096, 64000);
                Add(new UiEx { Flags = 4 }, "ui-loopcallback", 256, 4096, 64000);
            }
            else if (Environment.GetEnvironmentVariable("AUDIT_SET") == "odd")
            {
                // Counts that do not match the page size (256) or the page threshold (16), added after the tuning (log 72).
                Add(new Uniform(), "first-uniform", 64000);
                Add(new Idle(), "idle", 0);
                Add(new UiMixed(), "ui-mixed", 15, 100, 1000, 5000);
                Add(new Natural(), "natural-end", 15, 100, 1000, 5000);
                Add(new ValueUi { Kind = 0 }, "v3-ui", 15, 100, 1000, 5000);
                Add(new ValueNatural { Kind = 0 }, "v3-natural", 15, 100, 1000, 5000);
            }
            else if (Environment.GetEnvironmentVariable("AUDIT_SET") == "small")
            {
                // Counts below and around the page threshold, added to choose that threshold (log 75): this set
                // and the odd set's 15 rows were used for tuning from then on.
                Add(new Uniform(), "first-uniform", 64000);
                Add(new Idle(), "idle", 0);
                Add(new Uniform(), "uniform", 2, 4, 8, 12, 15, 24, 48);
                Add(new UiMixed(), "ui-mixed", 2, 4, 8, 12, 15, 24, 48);
                Add(new Natural(), "natural-end", 2, 4, 8, 12, 15, 24, 48);
                Add(new Mixed(), "delay-loop-cancel", 4, 8, 15, 48);
                Add(new ValueUi { Kind = 0 }, "v3-ui", 2, 4, 8, 12, 15, 24, 48);
                Add(new ValueNatural { Kind = 0 }, "v3-natural", 2, 4, 8, 12, 15, 24, 48);
            }
            else
            {
            // First: 64,000 uniform floats in a fresh process (cold creation and per-tween memory with empty pools).
            Add(new Uniform(), "first-uniform", 64000);
            Add(new Idle(), "idle", 0);
            Add(new Uniform(), "uniform", 16, 256, 4096, 64000);
            Add(new UiMixed(), "ui-mixed", 16, 256, 4096, 64000);
            Add(new Natural(), "natural-end", 16, 256, 4096, 64000);
            Add(new Interactive(), "interactive", 256, 4096, 64000);
            Add(new Churn(), "churn", 256, 4096, 64000);
            Add(new Mixed(), "delay-loop-cancel", 256, 4096, 64000);
            Add(new Sequences(), "sequence", 128, 2048, 32000);
            Add(new Sequences { SeekOnly = true }, "seek", 128, 2048, 32000);
            Add(new Transforms_(), "transform-roots", 16, 256, 4096, 16384);
            Add(new Transforms_ { Shared = true }, "transform-shared", 16, 256, 4096, 16384);
            Add(new ValueUi { Kind = 0 }, "v3-ui", 16, 256, 4096, 64000);
            Add(new ValueNatural { Kind = 0 }, "v3-natural", 256, 4096, 64000);
            Add(new ValueMixed { Kind = 1 }, "color-mixed", 256, 4096, 64000);
            Add(new TransformMixed(), "transform-mixed", 256, 4096, 16384);
            if (Environment.GetEnvironmentVariable("AUDIT_TYPEMIX") != null) Add(new TypeNatural(), "type-natural", 4096, 64000);
            }

            // AUDIT_SEED: the workloads after the first two run in an order shuffled with this seed (the driver
            // gives both libraries the same seed in a round), so no workload always follows the same one.
            if (Environment.GetEnvironmentVariable("AUDIT_SEED") is string seedText)
            {
                var rng = new System.Random(int.Parse(seedText, CultureInfo.InvariantCulture));
                int fixedHead = Math.Min(2, plan.Count);
                for (int i = plan.Count - 1; i > fixedHead; i--)
                {
                    int j = fixedHead + rng.Next(i - fixedHead + 1);
                    (plan[i], plan[j]) = (plan[j], plan[i]);
                }
                csv.Append("#seed,").Append(seedText).Append('\n');
            }
            foreach (var w in plan)
            {
                if (only != null && !only.Split(';').Contains(w.Name)) continue;
                if (onlyN != null && onlyN != w.N.ToString(CultureInfo.InvariantCulture)) continue;
                var steps = RunWork(lib, w);
                while (steps.MoveNext()) yield return steps.Current;
                yield return null;
            }
            if (Lib.Loop && loopCalls == 0) csv.Append("#error,the player-loop markers never ran\n");
            // Precision after a long session: the clock is moved to T, then a linear 0->1 tween of 1 s is read after 0.5 s.
            if (!Lib.Loop) foreach (double T in new[] { 0d, 3600d, 86400d, 864000d })
            {
                var t = new Target();
                lib.Reset();
                lib.Update(T);
                lib.Float(0, t, 1f, 0, 0, false);
                for (int f = 0; f < 30; f++) lib.Update(Dt);
                Row("precision", (int)T, "abs_error", Math.Abs(t.Value - 0.5));
                lib.Cancel(0);
            }
            lib.Reset();
            if (skipPeak || diag) yield break;

            // After a peak: 64,000 short tweens end; then the idle frame cost and what stays allocated.
            {
                                var targets = new Target[64000];
                for (int i = 0; i < targets.Length; i++) targets[i] = new Target();
                lib.Reset();
                long peakNative = Native(), peakManaged = Managed();
                for (int i = 0; i < targets.Length; i++) lib.Float(i, targets[i], 0.1f, 1, 0, false);
                for (int f = 0; f < 30; f++) lib.Update(Dt);
                var idle = new Idle { Name = "idle-after-peak", N = 0 };
                idle.Prepare();
                var tf = TimeFrames(lib, idle);
                while (tf.MoveNext()) yield return tf.Current;
                Row("idle-after-peak", 0, "retained_native_B", Native() - peakNative);
                Row("idle-after-peak", 0, "retained_managed_B", Managed() - peakManaged);
                Row("idle-after-peak", 0, "session_native_B", Native() - baseNative);
                Row("idle-after-peak", 0, "session_managed_B", Managed() - baseManaged);
            }
        }

        IEnumerator RunWork(Lib lib, Work w)
        {
            w.Prepare();
            lib.Init(Math.Max(w.Slots, 1));
            lib.Reset();
            long n0 = Native(), m0 = Managed(), p0 = Private();
            var timers = Type.GetType("MeatMotion.AuditTimers, MeatMotion")?.GetFields(System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public);
            var before = timers?.Select(f => (long)f.GetValue(null)).ToArray();
            long a0 = AllocNow();
            int g0 = GC.CollectionCount(0), h0 = GC.CollectionCount(2);
            if (Environment.GetEnvironmentVariable("AUDIT_RESERVE") != null && w is ValueWork vw && !(w is TypeNatural)) lib.Reserve(vw.Kind, Math.Max(w.Slots, 1));
            // AUDIT_NOGC: creation inside a no-GC region (diagnostic only: shows how much of create_us is a collection).
            bool noGc = Environment.GetEnvironmentVariable("AUDIT_NOGC") != null && GC.TryStartNoGCRegion(200L << 20);
            long j0 = JitTicks(), jc0 = JitCount();
            long t0 = Stopwatch.GetTimestamp();
            w.Create(lib);
            long t1 = Stopwatch.GetTimestamp();
            long j1 = JitTicks(), jc1 = JitCount();
            if (noGc && System.Runtime.GCSettings.LatencyMode == System.Runtime.GCLatencyMode.NoGCRegion) GC.EndNoGCRegion();
            if (Environment.GetEnvironmentVariable("AUDIT_NOGC") != null) Row(w.Name, w.N, "nogc_region", noGc ? 1 : 0);
            int g1 = GC.CollectionCount(0), h1 = GC.CollectionCount(2);
            if (timers != null)
                for (int k = 0; k < timers.Length; k++)
                {
                    long d = (long)timers[k].GetValue(null) - before[k];
                    bool count = timers[k].Name == "Compacts" || timers[k].Name == "NewNodes" || timers[k].Name.EndsWith("Pops") || timers[k].Name == "LastSlot" || timers[k].Name.EndsWith("Len");
                    Row(w.Name, w.N, "t_" + timers[k].Name, count ? (timers[k].Name.EndsWith("Len") ? (long)timers[k].GetValue(null) : d) : Us(d));
                }
            long a1 = AllocNow();
            // The first update after creation: what a game pays in the frame it creates them.
            int fg0 = GC.CollectionCount(0), fg2 = GC.CollectionCount(2);
            long fa0 = GC.GetAllocatedBytesForCurrentThread();
            long j2 = JitTicks(), jc2 = JitCount();
            long u0 = Stopwatch.GetTimestamp();
            long first;
            if (Lib.Loop) { long c = loopCalls; yield return null; first = loopCalls > c ? loopLast : 0; }
            else { lib.Update(0); first = Stopwatch.GetTimestamp() - u0; }
            // Collections during the first update (loop mode: during the frame that contains it).
            long j3 = JitTicks(), jc3 = JitCount();
            Row(w.Name, w.N, "first_gc0", GC.CollectionCount(0) - fg0);
            Row(w.Name, w.N, "first_gc2", GC.CollectionCount(2) - fg2);
            // Bytes the main thread allocated in it (0 where the runtime does not count them).
            Row(w.Name, w.N, "first_alloc_B", GC.GetAllocatedBytesForCurrentThread() - fa0);
            // Time the main thread spent compiling methods during creation and the first update (CoreCLR).
            if (j0 >= 0)
            {
                Row(w.Name, w.N, "create_jit_us", (j1 - j0) / 10.0);
                Row(w.Name, w.N, "first_jit_us", (j3 - j2) / 10.0);
                Row(w.Name, w.N, "create_jit_n", jc1 - jc0);
                Row(w.Name, w.N, "first_jit_n", jc3 - jc2);
            }
            Row(w.Name, w.N, "create_us", Us(t1 - t0));
            Row(w.Name, w.N, "first_update_us", Us(first));
            Row(w.Name, w.N, "create_first_us", Us(t1 - t0 + first));
            if (Uniform.Trace != null && w is Uniform && w.N <= 16)
                for (int i = 0; i < w.N; i++) Row(w.Name, w.N, "create_" + i + "_us", Us(Uniform.Trace[i]));
            Row(w.Name, w.N, "create_alloc_B", a1 - a0);
            Row(w.Name, w.N, "create_gc0", g1 - g0);
            Row(w.Name, w.N, "create_gc2", h1 - h0);
            Row(w.Name, w.N, "mem_native_B", Native() - n0);
            Row(w.Name, w.N, "mem_managed_B", Managed() - m0);
            Row(w.Name, w.N, "mem_private_B", Private() - p0);

            for (int f = 0; f < 30; f++)
            {
                long c = loopCalls, s0 = Stopwatch.GetTimestamp();
                w.Frame(lib, f);
                if (Lib.Loop) yield return null;
                // The update after the first one (loop mode: the library's update in the player loop; manual:
                // the workload's frame, which also creates the tweens that replace ended ones). A library
                // that defers work from the first update pays it here.
                if (f == 0) Row(w.Name, w.N, "second_update_us", Us(Lib.Loop ? (loopCalls > c ? loopLast : 0) : Stopwatch.GetTimestamp() - s0));
            }
            Row(w.Name, w.N, "check30", w.Check());
            Dump(w, "30");

            // Warm-up by wall clock (CoreCLR tiers code up on a background thread), then the workload starts
            // again from creation so that both libraries time the same frames from the same state.
            {
                int frame = 30;
                long s0 = Stopwatch.GetTimestamp();
                while (Us(Stopwatch.GetTimestamp() - s0) < warm * 1e6) { w.Frame(lib, frame++); if (Lib.Loop) yield return null; }
                w.Teardown(lib);
                lib.Reset();
                if (Lib.Loop) yield return null; else lib.Update(Dt);
                w.Restart();
                w.Create(lib);
            }
            var timed = TimeFrames(lib, w);
            while (timed.MoveNext()) yield return timed.Current;
            Row(w.Name, w.N, "check_end", w.Check());
            Dump(w, "end");

            w.Teardown(lib);
            lib.Reset();
            for (int f = 0; f < 3; f++) { if (Lib.Loop) yield return null; else lib.Update(Dt); }
            Row(w.Name, w.N, "after_native_B", Native() - n0);
            Row(w.Name, w.N, "after_managed_B", Managed() - m0);
            Row(w.Name, w.N, "after_private_B", Private() - p0);
            if (Environment.GetEnvironmentVariable("AUDIT_HEAPDIAG") != null)
            {
                var library = Type.GetType(libName == "lit" ? "LitMotion.MotionHandle, LitMotion" : "MeatMotion.MotionWorld, MeatMotion")?.Assembly;
                if (library != null)
                    foreach (var (field, bytes, count) in HeapDiag.Walk(library))
                        if (bytes >= 4096) Row(w.Name, w.N, "heap:" + field.Replace(',', ';') + " x" + count, bytes);
            }
            w.Cleanup();
        }

        // MeatMotion's internal path counters; non-zero only in a build with MEATMOTION_PAGE_STATS.
        static readonly Type statsType = Type.GetType("MeatMotion.PageStats, MeatMotion");
        static readonly System.Reflection.FieldInfo statsF = statsType?.GetField("Float", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
        static readonly System.Reflection.FieldInfo statsI = statsType?.GetField("Individual", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
        static readonly System.Reflection.FieldInfo statsS = statsType?.GetField("Seeks", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);

        // Splits a frame into the library's Update and everything else the workload calls (create, cancel, seek).
        sealed class TimedLib : Lib
        {
            readonly Lib inner;
            public long UpdateTicks, OtherTicks;
            public TimedLib(Lib inner) { this.inner = inner; }
            public override string Name => inner.Name;
            public override void Init(int capacity) => inner.Init(capacity);
            public override void Reset() => inner.Reset();
            public override void Update(double dt) { long t = Stopwatch.GetTimestamp(); inner.Update(dt); UpdateTicks += Stopwatch.GetTimestamp() - t; }
            public override void Float(int slot, Target target, float duration, int ease, float delay, bool yoyo) { long t = Stopwatch.GetTimestamp(); inner.Float(slot, target, duration, ease, delay, yoyo); OtherTicks += Stopwatch.GetTimestamp() - t; }
            public override void Vector(int slot, Transform target, float duration) { long t = Stopwatch.GetTimestamp(); inner.Vector(slot, target, duration); OtherTicks += Stopwatch.GetTimestamp() - t; }
            public override void Sequence(int slot, Target[] targets, int offset, int children, float childDuration) { long t = Stopwatch.GetTimestamp(); inner.Sequence(slot, targets, offset, children, childDuration); OtherTicks += Stopwatch.GetTimestamp() - t; }
            public override void Seek(int slot, double time) { long t = Stopwatch.GetTimestamp(); inner.Seek(slot, time); OtherTicks += Stopwatch.GetTimestamp() - t; }
            public override void Cancel(int slot) { long t = Stopwatch.GetTimestamp(); inner.Cancel(slot); OtherTicks += Stopwatch.GetTimestamp() - t; }
            public override void Speed(int slot, float speed) { long t = Stopwatch.GetTimestamp(); inner.Speed(slot, speed); OtherTicks += Stopwatch.GetTimestamp() - t; }
            public override void Vec3(int slot, VTarget target, float duration, int ease, float delay, bool yoyo) { long t = Stopwatch.GetTimestamp(); inner.Vec3(slot, target, duration, ease, delay, yoyo); OtherTicks += Stopwatch.GetTimestamp() - t; }
            public override void Col(int slot, VTarget target, float duration, int ease, float delay, bool yoyo) { long t = Stopwatch.GetTimestamp(); inner.Col(slot, target, duration, ease, delay, yoyo); OtherTicks += Stopwatch.GetTimestamp() - t; }
            public override void Pos(int slot, Transform target, float duration, int ease, float delay, bool yoyo) { long t = Stopwatch.GetTimestamp(); inner.Pos(slot, target, duration, ease, delay, yoyo); OtherTicks += Stopwatch.GetTimestamp() - t; }
        }

        // A fixed number of frames, the same for both libraries: AUDIT_WARMFRAMES untimed, then AUDIT_FRAMES
        // samples. A sample is one frame, or for small workloads a fixed block of frames (by N only, so that the
        // two libraries run the same frames), timed with Stopwatch. With AUDIT_LOOP a sample is the library's
        // own player-loop system plus the workload's calls in that frame.
        IEnumerator TimeFrames(Lib lib, Work w)
        {
            int block = Lib.Loop ? 1 : w.N >= 4096 ? 1 : w.N >= 256 ? 8 : 64;
            int frame = 30;
            for (int f = 0; f < warmFrames * block; f++) { w.Frame(lib, frame++); if (Lib.Loop) yield return null; }
            var samples = new List<double>(measureFrames);
            if (lib is TimedLib t0) t0.UpdateTicks = t0.OtherTicks = 0;
            long f0 = 0, i0 = 0, s0 = 0;
            var phase = Type.GetType("MeatMotion.AuditTimers, MeatMotion")?.GetFields(System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public);
            var phase0 = phase?.Select(f => (long)f.GetValue(null)).ToArray();
            if (statsF != null) { f0 = (long)statsF.GetValue(null); i0 = (long)statsI.GetValue(null); s0 = (long)statsS.GetValue(null); }
            long a0 = AllocNow();
            long cpu0 = CpuNow();
            int mg0 = GC.CollectionCount(0), mg2 = GC.CollectionCount(2);
            long m0 = Stopwatch.GetTimestamp();
            long busy = 0;
            while (samples.Count < measureFrames)
            {
                if (Lib.Loop)
                {
                    long c = loopCalls;
                    yield return null;
                    long tick = loopCalls > c ? loopLast : 0;
                    long t = Stopwatch.GetTimestamp();
                    w.Frame(lib, frame++);
                    long d = Stopwatch.GetTimestamp() - t + tick;
                    busy += d;
                    samples.Add(Us(d));
                    continue;
                }
                long t1 = Stopwatch.GetTimestamp();
                for (int b = 0; b < block; b++) w.Frame(lib, frame++);
                long d1 = Stopwatch.GetTimestamp() - t1;
                busy += d1;
                samples.Add(Us(d1) / block);
            }
            // Without the player loop the frames run back to back, so the wall time is the busy time.
            long wall = Lib.Loop ? busy : Stopwatch.GetTimestamp() - m0;
            long cpu1 = CpuNow();
            long a1 = AllocNow();
            int measured = samples.Count * block;
            // CPU time of every thread of the process (main, job workers, and Unity's own), per frame.
            if (!Lib.Loop) Row(w.Name, w.N, "cpu_us_per_frame", (cpu1 - cpu0) / 10.0 / measured);
            Row(w.Name, w.N, "wall_us_per_frame", Us(wall) / measured);
            Row(w.Name, w.N, "gc0_per_kframe", (GC.CollectionCount(0) - mg0) * 1000.0 / measured);
            Row(w.Name, w.N, "gc2_per_kframe", (GC.CollectionCount(2) - mg2) * 1000.0 / measured);
            if (lib is TimedLib timed)
            {
                Row(w.Name, w.N, "update_us_per_frame", Us(timed.UpdateTicks) / measured);
                Row(w.Name, w.N, "other_us_per_frame", Us(timed.OtherTicks) / measured);
                timed.UpdateTicks = timed.OtherTicks = 0;
            }
            if (phase != null)
                foreach (var k in Enumerable.Range(0, phase.Length).Where(k => !phase[k].Name.EndsWith("Len") && phase[k].Name != "LastSlot"))
                {
                    long d = (long)phase[k].GetValue(null) - phase0[k];
                    bool count = phase[k].Name.StartsWith("N") || phase[k].Name == "Compacts" || phase[k].Name.EndsWith("Pops");
                    Row(w.Name, w.N, "ph_" + phase[k].Name, count ? (double)d / measured : Us(d) / measured);
                }
            if (statsF != null)
            {
                long f1 = (long)statsF.GetValue(null), i1 = (long)statsI.GetValue(null), s1 = (long)statsS.GetValue(null);
                Row(w.Name, w.N, "page_float_per_frame", (double)(f1 - f0) / measured);
                Row(w.Name, w.N, "individual_per_frame", (double)(i1 - i0) / measured);
                Row(w.Name, w.N, "seeks_per_frame", (double)(s1 - s0) / measured);
            }
            var sorted = samples.ToArray();
            Array.Sort(sorted);
            double mean = 0; foreach (var s in sorted) mean += s; mean /= sorted.Length;
            Row(w.Name, w.N, "frame_med_us", sorted[sorted.Length / 2]);
            Row(w.Name, w.N, "frame_p90_us", sorted[Math.Max(0, (int)Math.Ceiling(sorted.Length * 0.9) - 1)]);
            // Nearest rank: the smallest sample with at least 95% of samples at or below it.
            Row(w.Name, w.N, "frame_p95_us", sorted[Math.Max(0, (int)Math.Ceiling(sorted.Length * 0.95) - 1)]);
            Row(w.Name, w.N, "frame_max_us", sorted[sorted.Length - 1]);
            Row(w.Name, w.N, "frame_mean_us", mean);
            Row(w.Name, w.N, "alloc_per_frame_B", (double)(a1 - a0) / (samples.Count * block));
            Row(w.Name, w.N, "frames", samples.Count * block);
            Row(w.Name, w.N, "block", block);
        }

        // AUDIT_DUMP: every target value after the 30 check frames and after the timed frames, one file per
        // library, workload and count, for a value-by-value comparison of the two libraries.
        void Dump(Work w, string when)
        {
            if (dumpDir == null) return;
            Directory.CreateDirectory(dumpDir);
            using var b = new BinaryWriter(File.Create(Path.Combine(dumpDir, libName + "_" + w.Name + "_" + w.N + "_" + when + ".bin")));
            w.Dump(b);
        }
    }
}
