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
    public sealed partial class AuditProbe : MonoBehaviour
    {
        const double Dt = 1d / 60;
        const float Long = 1e7f; // never ends inside a run, even for the cheapest workloads

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (Environment.GetEnvironmentVariable("AUDIT_CSV") == null) return;
            Application.logMessageReceivedThreaded += OnLog;
            // Process.StartTime is not supported by IL2CPP: the creation time from kernel32 instead.
            try { if (GetProcessTimes(GetCurrentProcess(), out long creation, out _, out _, out _)) startupMs = (DateTime.UtcNow.ToFileTimeUtc() - creation) / 1e4; }
            catch (Exception) { startupMs = -1; }
            var go = new GameObject("audit");
            DontDestroyOnLoad(go);
            go.AddComponent<AuditProbe>();
        }

        // Process start to AfterSceneLoad (includes Warmup's thread start, not its work, which runs alongside).
        static double startupMs;

        static float Hash(int i, int salt = 0)
        {
            uint x = (uint)(i * 747796405 + salt * 2891336453 + 1);
            x ^= x >> 17; x *= 0xed5ad4bb; x ^= x >> 11; x *= 0xac4c1b51; x ^= x >> 15;
            return (x & 0xffffff) / 16777216f;
        }

        // ---------- measurement helpers ----------
        static string allocMode;
        // total: every managed thread's allocations (GC.GetTotalAllocatedBytes, precise; CoreCLR). monoused: the heap
        // in use (Mono, IL2CPP; every thread), which moves in blocks (see SmallStepNow). There is no main-thread-only
        // counter: it would not see what a job or a worker allocates.
        // GC.GetTotalAllocatedBytes is not in Unity's API profile: found by reflection where the runtime has it (CoreCLR),
        // null elsewhere (the "total" mode then reads 0 and fails its check, so the next mode is used).
        static readonly Func<bool, long> totalAllocated = (Func<bool, long>)typeof(GC).GetMethod("GetTotalAllocatedBytes", new[] { typeof(bool) })
            ?.CreateDelegate(typeof(Func<bool, long>));
        static long AllocNow() => allocMode == "total" ? (totalAllocated != null ? totalAllocated(true) : 0) :
            allocMode == "monoused" ? Profiler.GetMonoUsedSizeLong() : 0;
        // How many small objects the counter needs to see before it moves, now (-1: it did not move within 65,536,
        // or nothing is counted). Run right after a counted window, it shows the counter still moves there. It does
        // not bound what the window hid: a heap counter (monoused) can hide up to one step (alloc_small_step bytes)
        // in a window, which summarize.py states with the gate; "total" counts every byte. The objects go into an
        // array made once beforehand (PickAllocMode), so the control allocates nothing else before its baseline.
        static long SmallStepNow()
        {
            if (allocMode == "none" || keepSmall == null) return -1;
            long s0 = AllocNow();
            for (int i = 0; i < keepSmall.Length; i++)
            {
                keepSmall[i] = new object();
                if (AllocNow() - s0 > 0) return i + 1;
            }
            return -1;
        }
        static byte[] keep;
        static object[] keepSmall;
        // Positive control: how many small objects (new object(), 16 B or more each) the chosen counter needs to see
        // before it moves (alloc_small_objects), and by how much it moves then (alloc_small_step). A heap-size counter
        // (monoused, Boehm) moves in whole blocks: a 0 B result over the 240 timed frames then means less than about
        // that block in all of them. -1: it did not move within 65,536 objects (summarize.py reports the rows n/a).
        static long smallObjects = -1, smallStep = -1;
        static void PickAllocMode()
        {
            foreach (var mode in new[] { "total", "monoused" })
            {
                allocMode = mode;
                try
                {
                    long a = AllocNow();
                    keep = new byte[65536];
                    long b = AllocNow();
                    if (b - a >= 65536 && b - a < 65536 * 4)
                    {
                        var junk = new object[65536];
                        long s0 = AllocNow();
                        for (int i = 0; i < junk.Length; i++)
                        {
                            junk[i] = new object();
                            long moved = AllocNow() - s0;
                            if (moved > 0) { smallObjects = i + 1; smallStep = moved; break; }
                        }
                        keepSmall = junk; // reused by SmallStepNow
                        return;
                    }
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
        // CPU cycles of every thread of the process (GetProcessTimes moves in 15.6 ms steps: too coarse for one frame).
        [System.Runtime.InteropServices.DllImport("kernel32.dll")]
        static extern bool QueryProcessCycleTime(IntPtr process, out ulong cycles);
        static long Cycles() => QueryProcessCycleTime(GetCurrentProcess(), out ulong c) ? (long)c : -1;
        static long CpuNow() { GetProcessTimes(GetCurrentProcess(), out _, out _, out long kernel, out long user); return kernel + user; }
        static long Managed() => GC.GetTotalMemory(true);

        // JIT compilation time and count (System.Runtime.JitInfo, CoreCLR only, -1 elsewhere).
        // Delegates, not MethodInfo.Invoke, so that reading them allocates nothing.
        static readonly Func<bool, TimeSpan> jitTime = JitDelegate<Func<bool, TimeSpan>>("GetCompilationTime");
        static readonly Func<bool, long> jitCount = JitDelegate<Func<bool, long>>("GetCompiledMethodCount");
        static T JitDelegate<T>(string name) where T : Delegate
        {
            var method = typeof(object).Assembly.GetType("System.Runtime.JitInfo")?.GetMethod(name, new[] { typeof(bool) });
            return method == null ? null : (T)Delegate.CreateDelegate(typeof(T), method, false);
        }
        static long JitTicks() => jitTime == null ? -1 : jitTime(true).Ticks;
        static long JitCount() => jitCount == null ? -1 : jitCount(true);

        // For the two timing windows, include tiered compilation on background threads.
        // Sample outside the frame and cycle timers. Keep the endpoints for offline checks.
        readonly struct ProcessJit
        {
            public readonly long Methods, Ticks;

            ProcessJit(long methods, long ticks) { Methods = methods; Ticks = ticks; }

            public static ProcessJit Read()
            {
                if (jitCount == null || jitTime == null) return new ProcessJit(-1, -1);
                return new ProcessJit(jitCount(false), jitTime(false).Ticks);
            }
        }

        void ReportJit(Work w, string phase, ProcessJit start, ProcessJit end)
        {
            Row(w.Name, w.N, phase + "_jit_start_n", start.Methods);
            Row(w.Name, w.N, phase + "_jit_start_100ns", start.Ticks);
            Row(w.Name, w.N, phase + "_jit_end_n", end.Methods);
            Row(w.Name, w.N, phase + "_jit_end_100ns", end.Ticks);
            Row(w.Name, w.N, phase + "_jit_n", start.Methods < 0 ? -1 : end.Methods - start.Methods);
            Row(w.Name, w.N, phase + "_jit_us", start.Ticks < 0 ? -1 : (end.Ticks - start.Ticks) / 10.0);
        }

        // Private committed memory for the process, including allocator reserves
        // that have been committed and retained. It can move independently of
        // live managed objects and Unity's internal allocator counters.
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
            if (K32GetProcessMemoryInfo(GetCurrentProcess(), ref counters, counters.cb)) return (long)counters.PrivateUsage.ToUInt64();
            privateFailed = true; // written as an #error at the end of the launch: every private-bytes row is then void
            return -1;
        }
        static bool privateFailed;
        static double Us(long ticks) => ticks * 1e6 / Stopwatch.Frequency;
        // MeatMotion's warm-up thread: the timestamp at which it finished, 0 while it runs, -1 when no thread ran (it
        // could not start, or the platform has none), long.MinValue if the field is not found.
        static readonly System.Reflection.FieldInfo warmupField = Type.GetType("MeatMotion.Warmup, MeatMotion")?.GetField("FinishedAt", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
        // (Read once per launch, after the timed part: GetValue boxes.)
        static long WarmupFinishedAt() => warmupField == null ? long.MinValue : (long)warmupField.GetValue(null);
        // 1 when MeatMotion's warm-up thread was still running at timestamp t (a window that began then may count
        // what the thread allocated: on CoreCLR the counter sees every thread), else 0. Read after the window (boxes).
        static long WarmOverlap(long t) { long at = WarmupFinishedAt(); return at == 0 || at > t ? 1 : 0; }
        static string WarmupState(long at) => at == long.MinValue ? "unavailable" : at < 0 ? "nothread" : at == 0 ? "timeout" : "finished";

        // ---------- workloads ----------
        abstract class Work
        {
            public string Name;
            public int N;
            public Target[] Targets;
            public Transform[] Transforms;
            protected GameObject parent;
            public virtual int Slots => N;
            // Workloads whose frame scans every slot for ended tweens (TimesCalls) time only their calls into the
            // library (CallTicks): in player-loop mode a sample is the library's system plus those calls, so the
            // harness's own scan, the same for both libraries, does not pull the ratio toward 1.
            public long CallTicks;
            public virtual bool TimesCalls => false;
            protected int[] due;
            // Slots recreated while their tween was still active in the library (an #error for meat and lit):
            // two tweens on one target. Counted outside the timers.
            public int Overlaps;
            // The slots whose tween has ended by now, with the overlaps among them. The harness's clock may be a
            // hair ahead of the library's, so an end within 1e-4 s of now waits a frame (for every library).
            protected int DueFor(Lib lib, double[] ends, double now)
            {
                int m = Due(ends, now - 1e-4);
                for (int j = 0; j < m; j++) if (lib.Active(due[j])) Overlaps++;
                return m;
            }
            // The library's update in a frame. In loop mode meat and lit update in the player loop (Update does
            // nothing); the setters-only floor has no player-loop system, so its Update is the work and is timed.
            // Without the player loop (manual mode) every library's Update is the work and is timed.
            protected void Advance(Lib lib)
            {
                if (lib is BaseLib || !Lib.Loop) { long u = Stopwatch.GetTimestamp(); lib.Update(Dt); CallTicks += Stopwatch.GetTimestamp() - u; }
                else lib.Update(Dt);
            }
            protected int Due(double[] ends, double now)
            {
                if (due == null || due.Length < ends.Length) due = new int[ends.Length];
                int m = 0;
                for (int i = 0; i < ends.Length; i++) if (ends[i] <= now) due[m++] = i;
                return m;
            }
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
            public override bool TimesCalls => true;
            public override void Frame(Lib lib, int frame)
            {
                Advance(lib); now += Dt; generation++;
                int m = DueFor(lib, ends, now);
                long t = Stopwatch.GetTimestamp();
                for (int j = 0; j < m; j++)
                {
                    int i = due[j];
                    float d = 0.2f + 1.8f * Hash(i, 3 + generation);
                    lib.Float(i, Targets[i], d, i % 6, 0, false);
                    ends[i] = now + d;
                }
                CallTicks += Stopwatch.GetTimestamp() - t;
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
            public override bool TimesCalls => true;
            public override void Frame(Lib lib, int frame)
            {
                Advance(lib); now += Dt; generation++;
                int m = DueFor(lib, ends, now);
                long t = Stopwatch.GetTimestamp();
                for (int j = 0; j < m; j++)
                {
                    int i = due[j];
                    float d = 0.2f + 1.8f * Hash(i, 3 + generation);
                    Make(lib, i, d, i % 6, 0, false);
                    ends[i] = now + d;
                }
                CallTicks += Stopwatch.GetTimestamp() - t;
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
            public override bool TimesCalls => true;
            public override void Frame(Lib lib, int frame)
            {
                Advance(lib); now += Dt; generation++;
                int m = DueFor(lib, ends, now);
                long t = Stopwatch.GetTimestamp();
                for (int j = 0; j < m; j++)
                {
                    int i = due[j];
                    float d = 0.2f + 1.8f * Hash(i, 3 + generation);
                    kinds[i] = (kinds[i] + 1) % 3;
                    Make1(lib, i, d);
                    ends[i] = now + d;
                }
                CallTicks += Stopwatch.GetTimestamp() - t;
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
            public override bool TimesCalls => true;
            public override void Frame(Lib lib, int frame)
            {
                Advance(lib); now += Dt; generation++;
                int m = DueFor(lib, ends, now);
                long t = Stopwatch.GetTimestamp();
                for (int j = 0; j < m; j++)
                {
                    int i = due[j];
                    float d = 0.2f + 1.8f * Hash(i, 3 + generation);
                    lib.FloatEx(i, Targets[i], d, i % 6, 0, false, Flags, cb);
                    ends[i] = now + d;
                }
                CallTicks += Stopwatch.GetTimestamp() - t;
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

        // ---------- mix set (AUDIT_SET=mix): shaped after the 50,000-tween mixed table the LitMotion author ----------
        // posted (12/2026). Only the count, the seeded mix of types and parameters, and the metrics are known;
        // everything else here is a guess, written down in plan-fable-2026-12-11 section 2.3 before any run.
        // One row per process (RunSeries). Types: 6 (float, Vector2, Vector3, Vector4, Color, Quaternion), 3 or 1.
        class MixSeeded : Work
        {
            public int Types = 6;
            public bool Recreate;
            public MixTarget[] M;
            protected MixSpec[] table;
            double[] ends;
            int[] picks;
            double now;
            int cursor;
            static readonly byte[][] TypeSets = { null, new byte[] { 0 }, null, new byte[] { 0, 2, 4 }, null, null, new byte[] { 0, 1, 2, 3, 4, 5 } };

            public override void Prepare()
            {
                Targets = new Target[0];
                M = new MixTarget[N];
                for (int i = 0; i < N; i++) M[i] = new MixTarget();
                table = Table(Recreate ? checked(4 * N) : N, DrawTypes ?? TypeSets[Types], Recreate);
                ends = new double[N];
                picks = new int[N]; // at most every slot ends in one frame
            }

            // In a warm manual comparison, all replacement types must start from the same clock.
            // The late-registration behavior itself is recorded separately by AuditPairs.
            public void PrepareReplacementTypes(Lib lib)
            {
                int seen = 0;
                var target = new MixTarget();
                foreach (ref readonly var spec in table.AsSpan())
                {
                    int bit = 1 << spec.Type;
                    if ((seen & bit) != 0) continue;
                    seen |= bit;
                    lib.Mix(spec.Type, target, in spec);
                    if (seen == 63) break;
                }
                lib.Reset();
            }

            // The input seed is independent of the driver's run order. Keep the historical table by default.
            public static readonly int InputSeed = int.Parse(Environment.GetEnvironmentVariable("AUDIT_MIX_SEED") ?? "12345", CultureInfo.InvariantCulture);
            public static readonly byte[] DrawTypes = ParseTypes(Environment.GetEnvironmentVariable("AUDIT_MIX_TYPES"));

            // Draw a digit uniformly by position. E.g. 00024 = 60% float, 20% Vector3 and 20% Color.
            static byte[] ParseTypes(string text)
            {
                if (text == null) return null;
                if (text.Length == 0 || text.Any(c => c < '0' || c > '5'))
                    throw new ArgumentException("AUDIT_MIX_TYPES must be a nonempty string of digits from 0 through 5.");
                return text.Select(c => (byte)(c - '0')).ToArray();
            }

            static MixSpec[] Table(int count, byte[] types, bool finite)
            {
                var rng = new System.Random(InputSeed);
                float Range(float a, float b) => a + (float)rng.NextDouble() * (b - a);
                var t = new MixSpec[count];
                for (int i = 0; i < count; i++)
                {
                    var s = new MixSpec();
                    s.Type = types[rng.Next(types.Length)];
                    s.Ease = (byte)rng.Next(Lib.MixEaseNames.Length);
                    s.LoopType = (byte)rng.Next(4);
                    s.Delay = rng.Next(2) == 0 ? 0f : Range(0f, 1f);
                    if (finite) { s.Duration = Range(0.5f, 3f); s.Loops = rng.Next(1, 4); }
                    else if (rng.Next(2) == 0) { s.Duration = Range(0.5f, 3f); s.Loops = -1; }
                    // 20-24 s: no finite tween of mix50k-run ends before the steady frames are over (frame 570), so these
                    // rows keep their active count. The recreate workload also pays for completed tweens.
                    else { s.Duration = Range(20f, 24f); s.Loops = 1; }
                    var a = new Vector4(Range(-1, 1), Range(-1, 1), Range(-1, 1), Range(-1, 1));
                    var b = new Vector4(Range(-1, 1), Range(-1, 1), Range(-1, 1), Range(-1, 1));
                    if (s.Type == 4) { a = (a + Vector4.one) * 0.5f; b = (b + Vector4.one) * 0.5f; }
                    if (s.Type == 5) { a = a.sqrMagnitude < 1e-4f ? new Vector4(0, 0, 0, 1) : a.normalized; b = b.sqrMagnitude < 1e-4f ? new Vector4(0, 0, 0, 1) : b.normalized; }
                    s.From = a; s.To = b;
                    t[i] = s;
                }
                return t;
            }

            public override void Create(Lib lib)
            {
                now = 0; cursor = N;
                for (int i = 0; i < N; i++) { lib.Mix(i, M[i], table[i]); ends[i] = table[i].Length; }
            }

            // mix50k-recreate: a tween that has ended comes back with the table's next row (type included), in the
            // frame after the one in which it ended (DueFor: overlaps are counted, an #error if any).
            public override bool TimesCalls => true;
            public override void Frame(Lib lib, int frame)
            {
                Advance(lib);
                now += Dt;
                if (!Recreate) return;
                int m = DueFor(lib, ends, now);
                // The next rows and end times are picked before the timer: only the library's calls are timed.
                for (int j = 0; j < m; j++)
                {
                    int i = due[j], row = cursor++ % table.Length;
                    picks[j] = row;
                    ends[i] = now + table[row].Length;
                }
                var targets = M;
                long t = Stopwatch.GetTimestamp();
                for (int j = 0; j < m; j++)
                {
                    int i = due[j];
                    lib.Mix(i, targets[i], in table[picks[j]]);
                }
                CallTicks += Stopwatch.GetTimestamp() - t;
            }

            public override double Check()
            {
                double s = 0;
                foreach (var t in M) s += t.F + t.V2.x + t.V2.y + t.V3.x + t.V3.y + t.V3.z + t.V4.x + t.V4.y + t.V4.z + t.V4.w + t.C.r + t.C.g + t.C.b + t.C.a + t.Q.x + t.Q.y + t.Q.z + t.Q.w;
                return s;
            }
            public override void Dump(BinaryWriter b)
            {
                foreach (var t in M)
                {
                    b.Write(t.F); b.Write(t.V2.x); b.Write(t.V2.y); b.Write(t.V3.x); b.Write(t.V3.y); b.Write(t.V3.z);
                    b.Write(t.V4.x); b.Write(t.V4.y); b.Write(t.V4.z); b.Write(t.V4.w);
                    b.Write(t.C.r); b.Write(t.C.g); b.Write(t.C.b); b.Write(t.C.a); b.Write(t.Q.x); b.Write(t.Q.y); b.Write(t.Q.z); b.Write(t.Q.w);
                }
            }
            public override void Restart() { foreach (var t in M) { t.F = 0; t.V2 = default; t.V3 = default; t.V4 = default; t.C = default; t.Q = default; } }
        }

        // Counterexamples to a single, uniform setter with 31 equally likely eases.
        // The normal mixed and churn workloads still use their original input table.
        sealed class Variation : MixSeeded
        {
            readonly Callbacks callbacks = new Callbacks();
            public int Completed => callbacks.Completed;

            public override void Prepare()
            {
                Types = Name == "mix-repeated-loops" ? 6 : 1;
                base.Prepare();
                if (DrawTypes != null) throw new ArgumentException("Variants have fixed type sets.");
                for (int i = 0; i < N; i++)
                {
                    ref var s = ref table[i];
                    if (Name == "mix-three-eases")
                        s.Ease = (byte)((s.Ease % 3) switch { 0 => 0, 1 => 6, _ => 8 }); // Linear, InOutQuad, OutCubic
                    if (Name == "mix-repeated-loops")
                    {
                        if (s.Loops == 1) s.Duration = 0.5f + (s.Duration - 20f) * 0.625f;
                        s.Loops = -1;
                    }
                    if (Name == "mix-sparse-completion" && i % 100 == 0)
                    {
                        // Every registered callback fires after the update timing window and
                        // before the allocation window. Count actual completions in RunSeries.
                        s.Loops = 1;
                        if (s.Duration < 20f) s.Duration += 20f;
                    }
                }
            }

            public override void Create(Lib lib)
            {
                callbacks.Clear();
                bool sparse = Name == "mix-sparse-completion", hybrid = Name == "mix-play-and-bind";
                bool two = Name == "mix-two-properties" || hybrid;
                if (!sparse && !two)
                {
                    base.Create(lib);
                    return;
                }
                for (int i = 0; i < N; i++)
                {
                    if (sparse && i % 100 == 0) lib.MixComplete(i, M[i], in table[i], callbacks.OnComplete);
                    else if (two && (i & 1) != 0) lib.MixSecond(i, M[i], in table[i], hybrid);
                    else lib.Mix(i, M[i], in table[i]);
                }
            }
        }

        sealed class CurveMix : MixSeeded
        {
            AnimationCurve[] curves;
            bool[] useCurve;
            public bool Sparse;
            public CurveMix() => Types = 1;

            public override void Prepare()
            {
                base.Prepare();
                // Take real managed curve snapshots when binding. Prepare the source assets
                // outside the timer, just as a component reuses curves set in the inspector.
                var rng = new System.Random(InputSeed);
                if (Sparse)
                {
                    // Generate the mask once, independently of the table and of the curve keys.
                    var mask = new System.Random(InputSeed ^ 0x57a13f);
                    useCurve = new bool[N];
                    for (int i = 0; i < N; ++i) useCurve[i] = mask.Next(8) == 0;
                }
                curves = new AnimationCurve[31];
                for (int i = 0; i < curves.Length; i++)
                {
                    var keys = new Keyframe[2 + rng.Next(10)];
                    for (int k = 0; k < keys.Length; k++)
                    {
                        float t = (float)k / (keys.Length - 1);
                        float v = k == 0 || k == keys.Length - 1 ? t : (float)rng.NextDouble();
                        keys[k] = new Keyframe(t, v, (float)rng.NextDouble(), (float)rng.NextDouble())
                        {
                            weightedMode = i % 2 == 0 ? WeightedMode.None : WeightedMode.Both,
                            inWeight = 0.2f, outWeight = 0.4f
                        };
                    }
                    curves[i] = new AnimationCurve(keys);
                }
            }

            public override void Create(Lib lib)
            {
                for (int i = 0; i < N; i++)
                {
                    if (useCurve == null || useCurve[i]) lib.MixCurve(i, M[i], curves[table[i].Ease % curves.Length], in table[i]);
                    else lib.Mix(i, M[i], in table[i]);
                }
            }
        }

        sealed class StateMix : MixSeeded
        {
            public int States;
            Target[] scales, offsets;

            public StateMix() => Types = 1;

            public override void Prepare()
            {
                if (DrawTypes != null || Recreate || (States != 2 && States != 3))
                    throw new InvalidOperationException("State workloads use float only, with two or three states.");
                base.Prepare();
                scales = new Target[N];
                offsets = new Target[N];
                for (int i = 0; i < N; i++)
                {
                    scales[i] = new Target { Value = 0.5f + Hash(i, 101) };
                    offsets[i] = new Target { Value = Hash(i, 102) };
                }
            }

            public override void Create(Lib lib)
            {
                for (int i = 0; i < N; i++)
                    lib.MixState(i, M[i], scales[i], States == 3 ? offsets[i] : null, in table[i]);
            }
        }

        // ---------- ui set (AUDIT_SET=ui): real uGUI components through each library's binding extensions ----------
        // Callbacks are made once per item, as a UI component makes its own. In -batchmode -nographics the canvas
        // is not rebuilt, so the absolute times are lower than in a game; both libraries write the same properties.
        static readonly int[] UiEases = { 8, 5, 3, 26, 11, 0 }; // OutCubic, OutQuad, InOutSine, OutBack, OutQuart, Linear (Lib.MixEaseNames)

        abstract class UiWork : Work
        {
            protected RectTransform[] Rects;
            protected CanvasGroup[] Groups;
            protected UnityEngine.UI.Image[] Images;
            protected bool stopped;
            protected Lib current;
            protected int[] cycle;
            public override void Prepare()
            {
                Targets = new Target[0];
                parent = new GameObject("canvas", typeof(RectTransform), typeof(Canvas));
                Rects = new RectTransform[N]; Groups = new CanvasGroup[N]; Images = new UnityEngine.UI.Image[N]; cycle = new int[N];
                for (int i = 0; i < N; i++)
                {
                    var go = new GameObject("item", typeof(RectTransform), typeof(CanvasGroup), typeof(UnityEngine.UI.Image));
                    go.transform.SetParent(parent.transform, false);
                    Rects[i] = (RectTransform)go.transform; Groups[i] = go.GetComponent<CanvasGroup>(); Images[i] = go.GetComponent<UnityEngine.UI.Image>();
                }
            }
            public override void Create(Lib lib) { stopped = false; current = lib; Array.Clear(cycle, 0, cycle.Length); Begin(lib); }
            protected abstract void Begin(Lib lib);
            public override void Teardown(Lib lib) { stopped = true; base.Teardown(lib); }
            public override double Check()
            {
                double s = 0;
                for (int i = 0; i < N; i++)
                {
                    var p = Rects[i].anchoredPosition; var k = Rects[i].localScale; var c = Images[i].color;
                    s += Groups[i].alpha + p.x + p.y + k.x + k.y + k.z + c.r + c.g + c.b + c.a; // cycle is in the dumps only: Create sets it before check30's reference
                }
                return s;
            }
            public override void Dump(BinaryWriter b)
            {
                for (int i = 0; i < N; i++)
                {
                    var p = Rects[i].anchoredPosition; var k = Rects[i].localScale; var c = Images[i].color;
                    b.Write(Groups[i].alpha); b.Write(p.x); b.Write(p.y); b.Write(k.x); b.Write(k.y); b.Write(k.z); b.Write(c.r); b.Write(c.g); b.Write(c.b); b.Write(c.a);
                    b.Write((float)cycle[i]); // tweens started on this item: the callbacks and awaits restarted it as often in both
                }
            }
            public override void Restart()
            {
                for (int i = 0; i < N; i++) { Groups[i].alpha = 1; Rects[i].anchoredPosition = Vector2.zero; Rects[i].localScale = Vector3.one; Images[i].color = Color.white; }
            }
            public override void Cleanup() { if (parent != null) Destroy(parent); }
        }

        // Panels that fade out and back in, over and over: each fade (0.15-0.4 s) starts the reverse from WithOnComplete.
        sealed class UiFade : UiWork
        {
            Action[] done;
            public override void Prepare() { base.Prepare(); done = new Action[N]; for (int i = 0; i < N; i++) { int k = i; done[i] = () => Next(k); } }
            protected override void Begin(Lib lib) { for (int i = 0; i < N; i++) Fade(lib, i); }
            void Fade(Lib lib, int i)
            {
                int c = cycle[i]++;
                bool hide = (c & 1) == 0;
                lib.UiFade(i, Groups[i], hide ? 1f : 0f, hide ? 0f : 1f, 0.15f + 0.25f * Hash(i, 20 + c), UiEases[(i + c) % UiEases.Length], done[i]);
            }
            void Next(int i) { if (!stopped) Fade(current, i); }
        }

        // Items that slide (start offsets 0-0.3 s); an async method awaits each move and starts the next.
        sealed class UiMove : UiWork
        {
            Action[] done;
            public override void Prepare() { base.Prepare(); done = new Action[N]; for (int i = 0; i < N; i++) { int k = i; done[i] = () => Next(k); } }
            protected override void Begin(Lib lib) { for (int i = 0; i < N; i++) Move(lib, i); }
            void Move(Lib lib, int i)
            {
                int c = cycle[i]++;
                var away = new Vector2(100f * Hash(i, 30), 50f);
                bool out_ = (c & 1) == 0;
                lib.UiMove(i, Rects[i], out_ ? Vector2.zero : away, out_ ? away : Vector2.zero, 0.2f + 0.3f * Hash(i, 31 + c), UiEases[(i + c) % UiEases.Length], 0.3f * Hash(i, 32 + c), done[i]);
            }
            void Next(int i) { if (!stopped) Move(current, i); }
        }

        // Endless yoyo pulses: half an Image's color, half a localScale (0.4-1.2 s, start offsets 0-0.5 s).
        sealed class UiPulse : UiWork
        {
            protected override void Begin(Lib lib)
            {
                for (int i = 0; i < N; i++)
                    lib.UiPulse(i, (i & 1) == 0 ? (Component)Images[i] : Rects[i], i & 1, 0.4f + 0.8f * Hash(i, 40), UiEases[i % UiEases.Length], 0.5f * Hash(i, 41));
            }
        }

        // Animate two different Vector3 properties on every item. This also
        // exercises interleaved property writers in a single numeric storage.
        sealed class UiMoveAndScale : UiWork
        {
            public override int Slots => 2 * N;
            protected override void Begin(Lib lib)
            {
                for (int i = 0; i < N; i++)
                {
                    lib.Pos(2 * i, Rects[i], 0.35f + Hash(i, 60), i % 6, 0.2f * Hash(i, 61), true);
                    lib.UiPulse(2 * i + 1, Rects[i], 1, 0.4f + 0.8f * Hash(i, 62),
                        UiEases[i % UiEases.Length], 0.3f * Hash(i, 63));
                }
            }

            public override void Dump(BinaryWriter b)
            {
                base.Dump(b);
                foreach (var rect in Rects)
                {
                    var p = rect.position;
                    b.Write(p.x); b.Write(p.y); b.Write(p.z);
                }
            }

            public override void Restart()
            {
                base.Restart();
                foreach (var rect in Rects) rect.anchoredPosition3D = Vector3.zero;
            }
        }

        // A screen transition: every item gets alpha, position and scale tweens at once (0.25-0.4 s); when all have
        // ended the screen stays still for 30 frames, then the reverse is created. Creation frames and idle
        // frames are both in the timed frames.
        sealed class UiScreen : UiWork
        {
            double now, next;
            bool show;
            public override int Slots => 3 * N;
            protected override void Begin(Lib lib) { now = 0; show = false; Transition(lib); } // hide first: after 30 frames the values differ from the start
            void Transition(Lib lib)
            {
                int c = cycle[0]++;
                float longest = 0;
                for (int i = 0; i < N; i++)
                {
                    float d = 0.25f + 0.15f * Hash(i, 50 + c);
                    longest = Math.Max(longest, d);
                    int e = UiEases[(i + c) % UiEases.Length];
                    lib.UiScreen(3 * i, Groups[i], 0, show, d, e);
                    lib.UiScreen(3 * i + 1, Rects[i], 1, show, d, e);
                    lib.UiScreen(3 * i + 2, Rects[i], 2, show, d, e);
                }
                // 30 still frames after the frame in which the transition's last tween ends.
                next = now + longest + 1e-4 + 30 * Dt;
            }
            public override void Frame(Lib lib, int frame)
            {
                lib.Update(Dt); now += Dt;
                if (now < next) return;
                show = !show;
                Transition(lib);
            }
        }

        // ---------- runner ----------
        // Sized so that it never grows during a run: its growth would be counted by the memory rows.
        readonly StringBuilder csv = new StringBuilder(1 << 20);
        string libName, backend;
        double warm, measure;
        int warmFrames, measureFrames;
        string dumpDir;

        // AUDIT_LOOP: Stopwatch ticks of the library's own player-loop system (Update phase) in the last frame,
        // read through two systems placed right before and right after it.
        static long loopBegin, loopLast, loopCalls;
        // With wantCycles (the cold creation's first update only): CPU cycles of the process over the same system.
        static bool wantCycles;
        static long loopCycBegin, loopCycLast;
        // The library's player-loop system in the frame that just ran. The setters-only floor has none: the
        // markers then surround MeatMotion's empty update, which is not part of the floor's work.
        static long TickSince(Lib lib, long calls) => lib is BaseLib || loopCalls <= calls ? 0 : loopLast;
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
                list.Insert(at + 1, new UnityEngine.LowLevel.PlayerLoopSystem { type = typeof(AuditLoopEnd), updateDelegate = () => { loopLast = Stopwatch.GetTimestamp() - loopBegin; if (wantCycles) { long e = Cycles(); loopCycLast = e < 0 || loopCycBegin < 0 ? -1 : e - loopCycBegin; } loopCalls++; } });
                list.Insert(at, new UnityEngine.LowLevel.PlayerLoopSystem { type = typeof(AuditLoopBegin), updateDelegate = () => { if (wantCycles) loopCycBegin = Cycles(); loopBegin = Stopwatch.GetTimestamp(); } });
                entries[i].subSystemList = list.ToArray();
            }
            UnityEngine.LowLevel.PlayerLoop.SetPlayerLoop(loop);
        }
        struct AuditLoopBegin { }
        struct AuditLoopEnd { }

        void ReportOverlaps(Lib lib, Work w, string metric = "overlaps")
        {
            Row(w.Name, w.N, metric, w.Overlaps);
            if (w.Overlaps > 0 && !(lib is BaseLib))
                csv.Append("#error,").Append(w.Name).Append(' ').Append(w.N).Append(": ").Append(w.Overlaps).Append(" slots were recreated while their tween was still active\n");
            w.Overlaps = 0;
        }

        void Row(string work, int n, string metric, double value)
        {
            csv.Append(libName).Append(',').Append(backend).Append(',').Append(work).Append(',').Append(n).Append(',')
               .Append(metric).Append(',').Append(value.ToString("R", CultureInfo.InvariantCulture)).Append('\n');
        }

        // Exceptions logged anywhere in the player (a library's update that throws in its player-loop system
        // writes nothing, and the timings then look fast): counted, and any makes the run an #error.
        static int exceptions;
        static string firstException;
        static void OnLog(string message, string stack, LogType type)
        {
            if (type != LogType.Exception && type != LogType.Error && type != LogType.Assert) return;
            if (exceptions++ == 0) firstException = message;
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
            if (exceptions > 0)
                csv.Append("#error,").Append(exceptions).Append(" exceptions logged; first: ").Append((firstException ?? "").Replace('\n', ' ').Replace(',', ';')).Append('\n');
            if (privateFailed) csv.Append("#error,the process's private bytes could not be read (K32GetProcessMemoryInfo failed)\n");
            File.WriteAllText(path, csv.ToString());
            Application.Quit(exceptions > 0 || csv.ToString().Contains("#error") ? 1 : 0);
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
            bool generated = Environment.GetEnvironmentVariable("AUDIT_BINDING") == "generated";
            Lib lib = libName == "lit" ? new LitLib() : libName == "fork" ? (generated ? new GeneratedLib() : new ForkLib()) : libName == "base" ? new BaseLib() : libName == "basew" ? new BaseLib(true) :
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
                loopRunner = libName == "lit" ? typeof(LitMotion.LitMotionLoopRunners.LitMotionUpdate)
                    : libName == "fork" ? typeof(MeatMotion.Bulk.LitMotionLoopRunners.LitMotionUpdate) : typeof(MeatMotion.MotionLoopRunners.Update);
                Time.captureDeltaTime = (float)Dt;
                HookPlayerLoop();
            }
            csv.Append("#config,warm_s=").Append(warm.ToString(CultureInfo.InvariantCulture)).Append(",warmframes=").Append(warmFrames)
               .Append(",frames=").Append(measureFrames).Append(",gc=").Append(UnityEngine.Scripting.GarbageCollector.GCMode)
               .Append(",loop=").Append(Lib.Loop ? 1 : 0).Append(",set=").Append(Environment.GetEnvironmentVariable("AUDIT_SET") ?? "main")
               .Append(",seed=").Append(Environment.GetEnvironmentVariable("AUDIT_SEED") ?? "1").Append('\n');
            if (generated) csv.Append("#binding,generated,").Append(lib is GeneratedLib ? "generated" : lib.Name).Append('\n');
            if (Environment.GetEnvironmentVariable("AUDIT_SOURCE") is string source) csv.Append("#source,").Append(source).Append('\n');
#if ENABLE_CORECLR
            csv.Append("#define,ENABLE_CORECLR\n");
#endif
            // Manual mode (no AUDIT_LOOP) times the workload's own per-frame work with the library's: summarize.py
            // takes no gate from it.
            csv.Append("#timing,").Append(Lib.Loop ? "loop" : "manual").Append('\n');
            csv.Append("#startup_ms,").Append(startupMs.ToString("F1", CultureInfo.InvariantCulture)).Append('\n');
            csv.Append("#runtime,").Append(System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription).Append(",alloc=").Append(allocMode).Append(",alloc_small_objects=").Append(smallObjects).Append(",alloc_small_step=").Append(smallStep).Append('\n');
            {
                long a = Native();
                var probe = new NativeArray<byte>(1 << 20, Allocator.Persistent);
                long b = Native();
                probe.Dispose();
                csv.Append("#nativeprobe,").Append(b - a).Append('\n');
            }
            // The backend this player was built with, against the one the run says (a build copied to the wrong
            // directory would otherwise write rows under the wrong backend).
            // IL2CPP from its define; otherwise the runtime names itself (Mono, or .NET for CoreCLR).
#if ENABLE_IL2CPP
            const string built = "IL2CPP";
#else
            string built = System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription.StartsWith("Mono") ? "Mono2x" : "CoreCLR";
#endif
            csv.Append("#built_backend,").Append(built).Append('\n');
            // A launch by hand without AUDIT_BACKEND only records it; run.sh always gives it.
            if (backend != "?" && backend != built) csv.Append("#error,the player was built for ").Append(built).Append(", the run says ").Append(backend).Append('\n');
            // MeatMotion's warm-up thread starts in every player (its package is in every build). LitMotion and the
            // floor wait for it to finish before anything is measured, so it does not compete with their work; so does
            // every memory launch (its JIT and metadata would count as the library's memory). MeatMotion's own timing
            // launches do not wait: the thread is part of its cold start. The state is written for summarize.py, which
            // requires "finished" where the wait applies.
            if (libName == "lit" || libName == "fork" || libName.StartsWith("base") || Environment.GetEnvironmentVariable("AUDIT_MEMORY") != null)
            {
                long wt = Stopwatch.GetTimestamp(); int waited = 0;
                while (WarmupFinishedAt() == 0 && Us(Stopwatch.GetTimestamp() - wt) < 10e6) { yield return null; waited++; }
                long at = WarmupFinishedAt();
                csv.Append("#warmup,").Append(WarmupState(at)).Append(",wait_frames=").Append(waited).Append('\n');
            }
            else csv.Append("#warmup,nowait,wait_frames=0\n");
            // Slots for the largest workload: 64,000, or the memory stage's N when it is larger (128,000). Made before
            // every baseline, so no row counts them.
            lib.Init(Environment.GetEnvironmentVariable("AUDIT_MEMORY") != null
                ? Math.Max(64000, int.Parse(Environment.GetEnvironmentVariable("AUDIT_N") ?? "64000", CultureInfo.InvariantCulture)) : 64000);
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
                // Prepare the input table and targets before taking the baseline.
                Work Make(int count)
                {
                    Work w = memoryWork switch
                    {
                        "ui-mixed" => new UiMixed(),
                        "v3-ui" => new ValueUi { Kind = 0 },
                        "uniform" => new Uniform(),
                        "run" => new MixSeeded { Types = 6 },
                        "t3" => new MixSeeded { Types = 3 },
                        "t1" => new MixSeeded { Types = 1 },
                        "s2" => new StateMix { States = 2 },
                        "s3" => new StateMix { States = 3 },
                        "curve" => new CurveMix(),
                        "partial" => new CurveMix { Sparse = true },
                        _ => throw new ArgumentException("Unsupported memory input: " + memoryWork)
                    };
                    w.Name = memoryWork;
                    w.N = count;
                    w.Prepare();
                    return w;
                }
                var warmup = Make(64);
                if (warmup is MixSeeded)
                    csv.Append("#mix,seed=").Append(MixSeeded.InputSeed).Append(",types=default\n");
                warmup.Create(lib);
                for (int f = 0; f < 30; f++) { warmup.Frame(lib, f); if (Lib.Loop) yield return null; }
                warmup.Teardown(lib);
                lib.Reset();
                for (int f = 0; f < 3; f++) { if (Lib.Loop) yield return null; else lib.Update(Dt); }
                var w = Make(n);
                double unmovedMem = w.Check();
                // Keep process private bytes, managed heap and the Unity allocator
                // counter separate. The native probe checks profiler availability.
                long n0 = Native(), m0 = Managed(), r0 = Profiler.GetTotalReservedMemoryLong(), p0 = Private();
                w.Create(lib);
                for (int f = 0; f < 30; f++) { if (Lib.Loop) yield return null; w.Frame(lib, f); }
                long n1 = Native(), m1 = Managed(), r1 = Profiler.GetTotalReservedMemoryLong(), p1 = Private();
                double check30 = w.Check();
                if (check30 == unmovedMem) csv.Append("#error,").Append(w.Name).Append(" did not move in 30 frames (memory run)").Append('\n');
                Row(w.Name, n, "mem_managed_per_tween_B", (double)(m1 - m0) / n);
                Row(w.Name, n, "mem_native_per_tween_B", (double)(n1 - n0) / n);
                Row(w.Name, n, "mem_reserved_per_tween_B", (double)(r1 - r0) / n);
                Row(w.Name, n, "mem_private_per_tween_B", (double)(p1 - p0) / n);
                w.Teardown(lib);
                lib.Reset();
                for (int f = 0; f < 3; f++) { if (Lib.Loop) yield return null; else lib.Update(Dt); }
                Row(w.Name, n, "retained_managed_B", Managed() - m0);
                Row(w.Name, n, "retained_native_B", Native() - n0);
                Row(w.Name, n, "retained_private_B", Private() - p0);
                Row(w.Name, n, "session_managed_B", Managed() - baseManaged);
                Row(w.Name, n, "session_native_B", Native() - baseNative);
                Row(w.Name, n, "check30", check30);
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
                    if (w is MixSeeded ms) { ((MixSeeded)copy).Types = ms.Types; ((MixSeeded)copy).Recreate = ms.Recreate; }
                    if (w is CurveMix cm) ((CurveMix)copy).Sparse = cm.Sparse;
                    if (w is StateMix sm) ((StateMix)copy).States = sm.States;
                    copy.Name = name; copy.N = n; plan.Add(copy);
                }
            }
            bool diag = Environment.GetEnvironmentVariable("AUDIT_DIAG") != null;
            if (Environment.GetEnvironmentVariable("AUDIT_WORKERS") is string workers)
                Unity.Jobs.LowLevel.Unsafe.JobsUtility.JobWorkerCount = int.Parse(workers, CultureInfo.InvariantCulture);
            csv.Append("#workers,").Append(Unity.Jobs.LowLevel.Unsafe.JobsUtility.JobWorkerCount).AppendLine();
            if (Environment.GetEnvironmentVariable("AUDIT_SET") == "agreement")
            {
                var checks = RunAgreement(lib);
                while (checks.MoveNext()) yield return null;
                yield break;
            }
            if (Environment.GetEnvironmentVariable("AUDIT_SET") == "pairs")
            {
                var pairs = RunPairs(lib);
                while (pairs.MoveNext()) yield return null;
                yield break;
            }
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
            // The sets of plan-fable-2026-12-11 (2.2): ui and mix (new), scale (gate rows kept from main), info.
            else if (Environment.GetEnvironmentVariable("AUDIT_SET") == "ui")
            {
                Add(new Idle(), "idle", 0);
                var counts = onlyN != null && onlyN != "0" ? new[] { int.Parse(onlyN, CultureInfo.InvariantCulture) } : new[] { 1, 4, 16, 64, 256 };
                Add(new UiFade(), "ui-fade", counts);
                Add(new UiMove(), "ui-move", counts);
                Add(new UiPulse(), "ui-pulse", counts);
                Add(new UiScreen(), "ui-screen", counts);
                if (only == "ui-move-scale") Add(new UiMoveAndScale(), "ui-move-scale", counts);
            }
            else if (Environment.GetEnvironmentVariable("AUDIT_SET") == "mix")
            {
                // Historical names are kept. Use N and the input metadata, not the row name, to identify a run.
                int n = int.Parse(onlyN ?? "50000", CultureInfo.InvariantCulture);
                if (n < 1) throw new ArgumentOutOfRangeException("AUDIT_N");
                int[] mixN = { n };
                csv.Append("#mix,seed=").Append(MixSeeded.InputSeed).Append(",types=")
                    .Append(Environment.GetEnvironmentVariable("AUDIT_MIX_TYPES") ?? "default").Append('\n');
                Add(new MixSeeded { Types = 6 }, "mix50k-run", mixN);
                Add(new MixSeeded { Types = 6, Recreate = true }, "mix50k-recreate", mixN);
                Add(new MixSeeded { Types = 3 }, "mix50k-run-t3", mixN);
                Add(new MixSeeded { Types = 1 }, "mix50k-run-t1", mixN);
                Add(new StateMix { States = 2 }, "mix-states-2", mixN);
                Add(new StateMix { States = 3 }, "mix-states-3", mixN);
                Add(new CurveMix(), "mix-curves", mixN);
                Add(new CurveMix { Sparse = true }, "mix-partial-curves", mixN);
                Add(new Variation(), "mix-three-eases", mixN);
                Add(new Variation(), "mix-repeated-loops", mixN);
                Add(new Variation(), "mix-sparse-completion", mixN);
                Add(new Variation(), "mix-two-properties", mixN);
                Add(new Variation(), "mix-play-and-bind", mixN);
                // Disclosed only (not in run.sh): the recreating row with one type (float) or three (float, Vector3,
                // Color), to tell which types a cost of the recreating row comes from.
                Add(new MixSeeded { Types = 3, Recreate = true }, "mix50k-recreate-t3", mixN);
                Add(new MixSeeded { Types = 1, Recreate = true }, "mix50k-recreate-t1", mixN);
            }
            else if (Environment.GetEnvironmentVariable("AUDIT_SET") == "scale")
            {
                Add(new UiMixed(), "ui-mixed", 4096, 64000);
                Add(new Natural(), "natural-end", 4096, 64000);
                Add(new ValueNatural { Kind = 0 }, "v3-natural", 4096, 64000);
                Add(new ValueMixed { Kind = 1 }, "color-mixed", 4096, 64000);
                Add(new TypeNatural(), "type-natural", 4096, 64000);
                Add(new Sequences(), "sequence", 2048, 32000);
                Add(new TransformMixed(), "transform-mixed", 4096, 16384);
            }
            else if (Environment.GetEnvironmentVariable("AUDIT_SET") == "info")
            {
                Add(new Uniform(), "first-uniform", 64000);
                Add(new Uniform(), "uniform", 16, 256, 4096, 64000);
                Add(new Churn(), "churn", 256, 4096, 64000);
                Add(new Mixed(), "delay-loop-cancel", 256, 4096, 64000);
                Add(new Interactive(), "interactive", 256, 4096, 64000);
                Add(new Sequences { SeekOnly = true }, "seek", 128, 2048, 32000);
                Add(new Transforms_(), "transform-roots", 256, 4096, 16384);
                Add(new Transforms_ { Shared = true }, "transform-shared", 256, 4096, 16384);
                Add(new ValueUi { Kind = 0 }, "v3-ui", 4096, 64000);
                Add(new NaturalEx { Flags = 1 }, "natural-oncomplete", 64000);
                Add(new NaturalEx { Flags = 2 }, "natural-closure", 64000);
                Add(new NaturalEx { Flags = 8 }, "natural-await", 64000);
                Add(new NaturalEx { Flags = 16 }, "natural-asyncawait", 64000);
                Add(new UiEx { Flags = 2 }, "ui-closure", 64000);
                Add(new UiEx { Flags = 4 }, "ui-loopcallback", 64000);
                Add(new UiMixed(), "ui-mixed", 1000, 5000);
                Add(new Natural(), "natural-end", 1000, 5000);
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

            // AUDIT_SET=mix and AUDIT_COLD: one workload (AUDIT_ONLY, AUDIT_N) in this process, timed frame by frame
            // from its creation (RunSeries), so that its first frames are those of a fresh process.
            if (Environment.GetEnvironmentVariable("AUDIT_SET") == "mix" || Environment.GetEnvironmentVariable("AUDIT_COLD") != null)
            {
                var one = plan.FirstOrDefault(x => (only == null || only.Split(';').Contains(x.Name)) && (onlyN == null || onlyN == x.N.ToString(CultureInfo.InvariantCulture)));
                if (one == null) { csv.Append("#error,no workload matches AUDIT_ONLY/AUDIT_N\n"); yield break; }
                if (!Lib.Loop) { csv.Append("#error,the single-workload run needs AUDIT_LOOP\n"); yield break; }
                var series = RunSeries(lib, one);
                while (series.MoveNext()) yield return series.Current;
                yield break;
            }

            // AUDIT_SEED: the workloads run in an order shuffled with this seed (the driver gives both libraries
            // the same seed in a round), so no workload always follows the same one, and any can be the first.
            if (Environment.GetEnvironmentVariable("AUDIT_SEED") is string seedText)
            {
                var rng = new System.Random(int.Parse(seedText, CultureInfo.InvariantCulture));
                int fixedHead = 0;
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
            // base has no ends (its tweens never finish), so the after-peak check means nothing for it.
            if (skipPeak || diag || lib is BaseLib) yield break;

            // After a peak: 64,000 short tweens end; then the idle frame cost and what stays allocated.
            {
                var targets = new Target[64000];
                for (int i = 0; i < targets.Length; i++) targets[i] = new Target();
                lib.Reset();
                if (Lib.Loop) yield return null;
                long peakNative = Native(), peakManaged = Managed();
                for (int i = 0; i < targets.Length; i++) lib.Float(i, targets[i], 0.1f, 1, 0, false);
                for (int f = 0; f < 30; f++) { if (Lib.Loop) yield return null; else lib.Update(Dt); }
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
            double unmoved = w.Check(); // the targets before creation, to catch a library whose update never ran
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
            if (Lib.Loop) { long c = loopCalls; yield return null; first = TickSince(lib, c); }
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
            // The setters-only floor has no player-loop system: its updates are the workload's frames (below).
            bool floor = lib is BaseLib && Lib.Loop;
            if (!floor)
            {
                Row(w.Name, w.N, "first_update_us", Us(first));
                Row(w.Name, w.N, "create_first_us", Us(t1 - t0 + first));
            }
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
                long c = loopCalls, s0 = Stopwatch.GetTimestamp(), k0 = w.CallTicks;
                w.Frame(lib, f);
                long frameTicks = w.TimesCalls ? w.CallTicks - k0 : Stopwatch.GetTimestamp() - s0;
                if (Lib.Loop) yield return null;
                // The update after the first one (loop mode: the library's update in the player loop; manual:
                // the workload's frame, which also creates the tweens that replace ended ones). A library
                // that defers work from the first update pays it here. The floor: its first and second frames.
                if (floor)
                {
                    if (f == 0) { Row(w.Name, w.N, "first_update_us", Us(frameTicks)); Row(w.Name, w.N, "create_first_us", Us(t1 - t0 + frameTicks)); }
                    if (f == 1) Row(w.Name, w.N, "second_update_us", Us(frameTicks));
                }
                else if (f == 0) Row(w.Name, w.N, "second_update_us", Us(Lib.Loop ? TickSince(lib, c) : frameTicks));
            }
            double check30 = w.Check();
            Row(w.Name, w.N, "check30", check30);
            if (w.N > 0 && check30 == unmoved) csv.Append("#error,").Append(w.Name).Append(' ').Append(w.N).Append(" did not move in 30 frames\n");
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
                // The same creation again, warm: the gate U1 judges this one (create_us is the first in the
                // process of its kind for whichever row the shuffle put first, so it carries JIT and setup).
                long r0 = Stopwatch.GetTimestamp();
                w.Create(lib);
                Row(w.Name, w.N, "create_warm_us", Us(Stopwatch.GetTimestamp() - r0));
            }
            var timed = TimeFrames(lib, w);
            while (timed.MoveNext()) yield return timed.Current;
            ReportOverlaps(lib, w);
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
                var library = Type.GetType(libName == "lit" ? "LitMotion.MotionHandle, LitMotion" : libName == "fork" ? "MeatMotion.Bulk.MotionHandle, MeatMotion.Bulk" : "MeatMotion.MotionWorld, MeatMotion")?.Assembly;
                if (library != null)
                    foreach (var (field, bytes, count) in HeapDiag.Walk(library))
                        if (bytes >= 4096) Row(w.Name, w.N, "heap:" + field.Replace(',', ';') + " x" + count, bytes);
            }
            w.Cleanup();
        }

        // Written after timing, allocation sampling and teardown. Keep all observations,
        // including stalls, so the reported medians and nearest ranks can be rechecked.
        void Samples(string field, double[] values)
        {
            csv.Append("#samples_").Append(field);
            foreach (var x in values) csv.Append(',').Append(x.ToString("R", CultureInfo.InvariantCulture));
            csv.Append('\n');
        }

        // Advance the actual workload, including replacements, for the same number of
        // nonzero-delta updates in both players. Restart before finite rows can drain.
        // Spacing the work gives the background compiler time during the repetitions.
        IEnumerator WarmSeries(Lib lib, Work w)
        {
            long start = Stopwatch.GetTimestamp(), active = 0, cleanup = 0;
            double simulated = 0, workUs = 0;
            const int Batches = 8;
            for (int batch = 0; batch < Batches; batch++)
            {
                w.Restart();
                w.Create(lib);
                for (int f = 0; f < 512; f++)
                {
                    if (f % 32 == 0) System.Threading.Thread.Sleep(10);
                    long before = loopCalls;
                    yield return null;
                    if (loopCalls != before + 1) throw new InvalidOperationException("Missed active warm update");
                    active += loopCalls - before;
                    double dt = Time.deltaTime;
                    if (!(Math.Abs(dt - Dt) <= 1e-6)) throw new InvalidOperationException("Unexpected warm delta");
                    simulated += dt;
                    // Use the same timer helpers as the timed series. Otherwise
                    // they can first reach optimized code during its last 240 updates.
                    long tick = TickSince(lib, before);
                    long calls = w.CallTicks;
                    long begin = Stopwatch.GetTimestamp();
                    w.Frame(lib, f);
                    long end = Stopwatch.GetTimestamp();
                    workUs += Us((w.TimesCalls ? w.CallTicks - calls : end - begin) + tick);
                }
                if (batch + 1 == Batches)
                {
                    Row(w.Name, w.N, "warm_check", w.Check());
                    Dump(w, "warm");
                }
                w.Teardown(lib);
                long after = loopCalls;
                yield return null;
                if (loopCalls != after + 1) throw new InvalidOperationException("Missed warm cleanup");
                cleanup += loopCalls - after;
            }
            Row(w.Name, w.N, "warm_ticks", active);
            Row(w.Name, w.N, "warm_cleanup_ticks", cleanup);
            Row(w.Name, w.N, "warm_simulated_s", simulated);
            Row(w.Name, w.N, "warm_work_us", workUs);
            Row(w.Name, w.N, "warm_wall_us", Us(Stopwatch.GetTimestamp() - start));
            ReportOverlaps(lib, w, "warm_overlaps");
        }

        // One workload in a fresh process (AUDIT_SET=mix, AUDIT_COLD), player loop only.
        //   create_cold_us, cold_create_first_us   the process's first creation, and that plus the first update
        // Mix rows (plan 2.3) then cancel everything, run one frame and create the same table again:
        //   create_warm_us                         that creation (after WarmSeries if requested)
        //   heap_per_tween_B                       managed heap growth across it per tween (GC.GetTotalMemory(false));
        //                                          create_warm_gc0 > 0 means a collection ran inside and the value is void
        // Then 300 frames are timed one by one (from the cold creation for ui rows, from the warm one for mix rows):
        // a sample is the library's player-loop system plus the workload's calls into the library in that frame.
        //   cold_frame_us        median of frames 0-59
        //   frame_med_us         median of frames 60-299 (p95 and max too); update_med_us: the player-loop system alone
        //   steady_after_frames  the first frame k from which every 10-frame window's median stays at or below 1.2x
        //                        the median of frames 240-299
        // AUDIT_SERIES=<path> writes every frame.
        IEnumerator RunSeries(Lib lib, Work w)
        {
            const int Frames = 300;
            string settle = Environment.GetEnvironmentVariable("AUDIT_SETTLE");
            bool observeJit = Environment.GetEnvironmentVariable("AUDIT_JIT") == "1";
            if (observeJit)
            {
                csv.Append("#jit,process\n");
                var initial = ProcessJit.Read();
                Row(w.Name, w.N, "process_jit_initial_n", initial.Methods);
                Row(w.Name, w.N, "process_jit_initial_100ns", initial.Ticks);
            }
            w.Prepare();
            lib.Init(Math.Max(w.Slots, 1));
            // The arrays of the series exist before the baseline, so running_managed_B leaves them out.
            var lib_ = new double[Frames];
            var upd = new double[Frames];
            var wall = new double[Frames];
            var steadyLib = new double[240];
            var steadyUpd = new double[240];
            var steadyWall = new double[240];
            long mBase = Managed(), pBase = Private();
            double unmoved = w.Check();
            long h0 = GC.GetTotalMemory(false); int c0 = GC.CollectionCount(0);
            long cyc0 = Cycles();
            long t0 = Stopwatch.GetTimestamp();
            w.Create(lib);
            long t1 = Stopwatch.GetTimestamp();
            long cyc1 = Cycles();
            long h1 = GC.GetTotalMemory(false); int c1 = GC.CollectionCount(0);
            long firstTick, firstUpdate, cycles = cyc0 < 0 || cyc1 < 0 ? -1 : cyc1 - cyc0;
            {
                long c = loopCalls;
                loopCycLast = -1; loopCycBegin = -1;
                wantCycles = true;
                yield return null;
                wantCycles = false;
                if (loopCalls != c + 1) missedMarkers++;
                firstTick = firstUpdate = TickSince(lib, c);
                // The floor has no system of its own (its update is the workload's frame, below).
                if (!(lib is BaseLib)) cycles = cycles < 0 || loopCycLast < 0 ? -1 : cycles + loopCycLast;
            }
            // Rows other than mix (which creates again below): the workload's first frame follows the first update, as
            // in every other phase, so the harness's clock does not fall a frame behind the library's. Its calls (and
            // the setters-only floor's update, which is that frame) count as part of the first update.
            int fo = 0;
            if (!(w is MixSeeded))
            {
                long k0 = w.CallTicks, q = Cycles(), s = Stopwatch.GetTimestamp();
                w.Frame(lib, 0);
                long e = Stopwatch.GetTimestamp(), q1 = Cycles();
                firstTick += w.TimesCalls ? w.CallTicks - k0 : e - s;
                cycles = cycles < 0 || q < 0 || q1 < 0 ? -1 : cycles + (q1 - q);
                fo = 1;
            }
            Row(w.Name, w.N, "create_cold_us", Us(t1 - t0));
            Row(w.Name, w.N, "heap_cold_per_tween_B", (double)(h1 - h0) / Math.Max(w.N, 1));
            Row(w.Name, w.N, "create_cold_gc0", c1 - c0);
            Row(w.Name, w.N, "first_update_us", Us(firstTick));
            Row(w.Name, w.N, "cold_create_first_us", Us(t1 - t0 + firstTick));
            // CPU cycles of every thread of the process during the creation and during the library's first update
            // (and the workload's first frame, as cold_create_first_us); MeatMotion's warm-up thread included if it was
            // still running (recorded at the end of the launch). -1: a reading failed (summarize.py: not measured).
            Row(w.Name, w.N, "cold_cpu_cycles", cycles);
            if (w is MixSeeded)
            {
                w.Teardown(lib);
                yield return null;
                if (settle == "warmed" || settle == "warmed-paced")
                {
                    var warmSeries = WarmSeries(lib, w);
                    while (warmSeries.MoveNext()) yield return null;
                }
                w.Restart();
                long g0 = GC.GetTotalMemory(false); int gc0 = GC.CollectionCount(0);
                long r0 = Stopwatch.GetTimestamp();
                w.Create(lib);
                long r1 = Stopwatch.GetTimestamp();
                long g1 = GC.GetTotalMemory(false); int gc1 = GC.CollectionCount(0);
                Row(w.Name, w.N, "create_warm_us", Us(r1 - r0));
                Row(w.Name, w.N, "heap_per_tween_B", (double)(g1 - g0) / w.N);
                Row(w.Name, w.N, "create_warm_gc0", gc1 - gc0);
            }
            long a0 = 0, a1, at0 = 0;
            long seriesStart = loopCalls - fo;
            long prev = Stopwatch.GetTimestamp();
            // A row that is not mix had its first update (and the workload's frame 0) above: that is frame 0 of the
            // series, so every row's frame f is its (f+1)th update and the dumps fall at the same updates.
            // Its wall time was not measured (the frame began before the creation): -1 in the series.
            if (fo == 1) { lib_[0] = Us(firstTick); upd[0] = Us(firstUpdate); wall[0] = -1; }
            for (int f = fo; f < Frames; f++)
            {
                if (f == 60) { a0 = AllocNow(); at0 = Stopwatch.GetTimestamp(); }
                long c = loopCalls;
                yield return null;
                if (loopCalls != c + 1) missedMarkers++;
                long tick = TickSince(lib, c);
                long k0 = w.CallTicks;
                long s = Stopwatch.GetTimestamp();
                w.Frame(lib, f);
                long e = Stopwatch.GetTimestamp();
                lib_[f] = Us((w.TimesCalls ? w.CallTicks - k0 : e - s) + tick);
                upd[f] = Us(tick);
                wall[f] = Us(e - prev);
                if (f == 29)
                {
                    double check30 = w.Check();
                    Row(w.Name, w.N, "check30", check30);
                    if (w.N > 0 && check30 == unmoved) csv.Append("#error,").Append(w.Name).Append(' ').Append(w.N).Append(" did not move in 30 frames\n");
                    Dump(w, "30");
                }
                prev = Stopwatch.GetTimestamp(); // the next frame's wall time leaves out the checks above
            }
            a1 = AllocNow();
            Row(w.Name, w.N, "alloc_step_objects", SmallStepNow());
            Row(w.Name, w.N, "alloc_warmup_overlap", WarmOverlap(at0));
            Row(w.Name, w.N, "check_end", w.Check());
            Dump(w, "end");
            // Keep the first 300 simulated frames as a separate timing window. Give background
            // compilation the same minimum elapsed time without doing extra zero-delta updates.
            // "continuous" runs straight through. Older launchers and the small-engine control
            // use the historical timeScale=0 loop, whose update count varies with performance.
            int fr = Frames, paused = 0;
            if (settle != null) csv.Append("#settle,").Append(settle).Append('\n');
            switch (settle)
            {
                case "continuous":
                    break;
                case "fixed":
                case "paced":
                case "warmed":
                case "warmed-paced":
                    double left;
                    while ((left = 2e6 - Us(Stopwatch.GetTimestamp() - t0)) > 0)
                        System.Threading.Thread.Sleep((int)Math.Ceiling(left / 1000));
                    break;
                case null:
                case "legacy":
                    float scale = Time.timeScale;
                    Time.timeScale = 0;
                    while (Us(Stopwatch.GetTimestamp() - t0) < 2e6) { yield return null; paused++; }
                    Time.timeScale = scale;
                    break;
                default:
                    throw new ArgumentException("Unknown AUDIT_SETTLE");
            }
            bool paced = settle == "paced" || settle == "warmed-paced";
            ProcessJit steadyJit = default;
            long ticksBefore = 0, wallBefore = 0, cycleStart = -1;
            for (int f = -30; f < 240; f++)
            {
                if (f == 0)
                {
                    ticksBefore = loopCalls - seriesStart;
                    wallBefore = Stopwatch.GetTimestamp() - t0;
                    if (observeJit) steadyJit = ProcessJit.Read();
                    cycleStart = Cycles();
                    prev = Stopwatch.GetTimestamp();
                }
                // Optional frame spacing. Sleep outside the Update markers and count
                // the gap only in the whole-player wall time. Simulation dt stays fixed.
                if (paced) System.Threading.Thread.Sleep(16);
                long c = loopCalls;
                yield return null;
                if (loopCalls != c + 1) missedMarkers++;
                long tick = TickSince(lib, c);
                long k0 = w.CallTicks;
                long s = Stopwatch.GetTimestamp();
                w.Frame(lib, fr++);
                if (f < 0) continue;
                long e = Stopwatch.GetTimestamp();
                steadyLib[f] = Us((w.TimesCalls ? w.CallTicks - k0 : e - s) + tick);
                steadyUpd[f] = Us(tick);
                steadyWall[f] = Us(e - prev);
                prev = e;
            }
            long cycleEnd = Cycles();
            if (observeJit) ReportJit(w, "steady", steadyJit, ProcessJit.Read());
            // These include the rest of the headless player and worker threads. Never attribute
            // their entire cost to a library, or subtract a separate process as a baseline.
            Row(w.Name, w.N, "steady_process_cycles", cycleStart < 0 || cycleEnd < cycleStart ? -1 : cycleEnd - cycleStart);
            Row(w.Name, w.N, "steady_ticks_before", ticksBefore);
            Row(w.Name, w.N, "steady_wall_before_us", Us(wallBefore));
            Row(w.Name, w.N, "steady_frames_before", fr - 240);
            Row(w.Name, w.N, "steady_paused_frames", paused);
            Dump(w, "steady"); // every library is at the same simulated frame (570): compared like the others
            ReportOverlaps(lib, w);
            if (missedMarkers > 0) { csv.Append("#error,").Append(w.Name).Append(": the player-loop markers did not run once per frame in ").Append(missedMarkers).Append(" frames\n"); missedMarkers = 0; }
            if (Environment.GetEnvironmentVariable("AUDIT_AB") != null)
                throw new InvalidOperationException("Scheduling overrides are unavailable in the standard player.");
            Row(w.Name, w.N, "running_managed_B", Managed() - mBase);
            Row(w.Name, w.N, "running_private_B", Private() - pBase);
            // Mix rows: one more creation of the same table after the steady window (JIT tiers may still change),
            // with its first update: create_first_steady_us, which gate U2 judges (create_warm_us above came one
            // frame after the first cancellation, or after WarmSeries).
            if (w is MixSeeded)
            {
                w.Teardown(lib);
                yield return null;
                w.Restart();
                // Collections during the steady creation (an earlier Managed() collected the heap fully, which favours
                // the library that allocates more: this row shows whether it mattered).
                int qg0 = GC.CollectionCount(0);
                long q0 = Stopwatch.GetTimestamp();
                w.Create(lib);
                long q1 = Stopwatch.GetTimestamp();
                Row(w.Name, w.N, "create_steady_gc0", GC.CollectionCount(0) - qg0);
                long c = loopCalls;
                yield return null;
                if (loopCalls != c + 1) csv.Append("#error,").Append(w.Name).Append(": the player-loop markers did not run in the frame after the steady creation\n");
                long first = TickSince(lib, c);
                Row(w.Name, w.N, "create_steady_us", Us(q1 - q0));
                Row(w.Name, w.N, "first_update_steady_us", Us(first));
                Row(w.Name, w.N, "create_first_steady_us", Us(q1 - q0 + first));
                // Allocation once the storage has stopped growing: alloc_late_per_frame_B, which the 0 B gate judges
                // for mix rows. Tweens that end and are created again (mix50k-recreate, up to 10 s each) leave holes
                // until they are compacted, so for some seconds the roots in use creep up and a library grows its
                // storage (MeatMotion: pages, their arrays, a node per slot; LitMotion: its buffers): memory it keeps,
                // which alloc_per_frame_B above (frames 60-299) counts too. 1,800 frames (30 s) after the steady
                // creation, count another 240 frames by default. Long allocation checks can extend the window.
                // The workload's frame 0 follows that first update, as in every other phase.
                w.Frame(lib, 0);
                string requested = Environment.GetEnvironmentVariable("AUDIT_ALLOC_FRAMES");
                int lateFrames = requested == null ? 240 : int.Parse(requested, CultureInfo.InvariantCulture);
                if (lateFrames < 1 || lateFrames > int.MaxValue - 1800)
                    throw new ArgumentOutOfRangeException("AUDIT_ALLOC_FRAMES");
                int lf = 1;
                for (; lf < 1800; lf++) { yield return null; w.Frame(lib, lf); }
                long startCalls = loopCalls;
                long la0 = AllocNow(), lt0 = Stopwatch.GetTimestamp();
                for (int f = 0; f < lateFrames; f++) { yield return null; w.Frame(lib, lf++); }
                long la1 = AllocNow();
                if (loopCalls - startCalls != lateFrames) throw new InvalidOperationException("Missed allocation frames");
                Row(w.Name, w.N, "alloc_late_step_objects", SmallStepNow());
                Row(w.Name, w.N, "alloc_late_frames", lateFrames);
                Row(w.Name, w.N, "alloc_late_per_frame_B", (double)(la1 - la0) / lateFrames);
                Row(w.Name, w.N, "alloc_late_warmup_overlap", WarmOverlap(lt0));
                // How many tweens were running at the end of the window (mix50k-run's finite ones have ended by then:
                // its 0 B gate is on frames 60-299, when all run; mix50k-recreate keeps them all running).
                int active = 0;
                for (int i = 0; i < w.N; i++) if (lib.Active(i)) active++;
                Row(w.Name, w.N, "late_active", active);
                if (w is Variation variant && w.Name == "mix-sparse-completion")
                {
                    Row(w.Name, w.N, "callback_count", variant.Completed);
                    if (variant.Completed != 1 + (w.N - 1) / 100)
                        throw new InvalidOperationException("Missing completion notification");
                }
                ReportOverlaps(lib, w, "overlaps_late");
            }
            double Median(double[] x, int from, int count) { var t = new double[count]; Array.Copy(x, from, t, 0, count); Array.Sort(t); return MedianOf(t); }
            double Rank(double[] x, int from, int count, double q) { var t = new double[count]; Array.Copy(x, from, t, 0, count); Array.Sort(t); return t[Math.Max(0, (int)Math.Ceiling(count * q) - 1)]; }
            Row(w.Name, w.N, "cold_frame_us", Median(lib_, 0, 60));
            Row(w.Name, w.N, "frame_med_us", Median(lib_, 60, Frames - 60));
            Row(w.Name, w.N, "update_med_us", Median(upd, 60, Frames - 60));
            Row(w.Name, w.N, "frame_p95_us", Rank(lib_, 60, Frames - 60, 0.95));
            Row(w.Name, w.N, "frame_max_us", Rank(lib_, 60, Frames - 60, 1.0));
            Row(w.Name, w.N, "wall_med_us", Median(wall, 60, Frames - 60));
            Row(w.Name, w.N, "steady_frame_med_us", Median(steadyLib, 0, 240));
            Row(w.Name, w.N, "steady_frame_p95_us", Rank(steadyLib, 0, 240, 0.95));
            Row(w.Name, w.N, "steady_update_med_us", Median(steadyUpd, 0, 240));
            Row(w.Name, w.N, "steady_wall_med_us", Median(steadyWall, 0, 240));
            Row(w.Name, w.N, "steady_wall_p95_us", Rank(steadyWall, 0, 240, 0.95));
            Row(w.Name, w.N, "alloc_per_frame_B", (double)(a1 - a0) / (Frames - 60));
            double steady = Median(lib_, Frames - 60, 60);
            int settled = 0;
            for (int k = Frames - 10; k >= 0; k--) if (Median(lib_, k, 10) > 1.2 * steady) { settled = k + 1; break; }
            Row(w.Name, w.N, "steady_after_frames", settled);
            if (Environment.GetEnvironmentVariable("AUDIT_SERIES") is string seriesPath)
            {
                var sb = new StringBuilder("frame,lib_us,update_us,wall_us\n");
                for (int f = 0; f < Frames; f++)
                    sb.Append(f).Append(',').Append(lib_[f].ToString("R", CultureInfo.InvariantCulture)).Append(',').Append(upd[f].ToString("R", CultureInfo.InvariantCulture))
                      .Append(',').Append(wall[f].ToString("R", CultureInfo.InvariantCulture)).Append('\n');
                File.WriteAllText(seriesPath, sb.ToString());
            }
            w.Teardown(lib);
            for (int f = 0; f < 3; f++) yield return null;
            Row(w.Name, w.N, "after_managed_B", Managed() - mBase);
            // MeatMotion's warm-up thread at the cold creation: 1 finished before it, 0 finished after it (by
            // warmup_after_create_us), 2 still running at the end of the launch, 3 no thread ran, -1 not found.
            long warmed = WarmupFinishedAt();
            Row(w.Name, w.N, "warmup_done_before_create", warmed == long.MinValue ? -1 : warmed < 0 ? 3 : warmed == 0 ? 2 : warmed <= t0 ? 1 : 0);
            Row(w.Name, w.N, "warmup_after_create_us", warmed > t0 ? Us(warmed - t0) : 0);
            // Keep the original single observations and memory windows. Optionally repeat the warm
            // creation on the real player loop to quantify run-to-run noise in the single sample.
            if (w is MixSeeded && Environment.GetEnvironmentVariable("AUDIT_CREATE_PASSES") is string passes)
            {
                int count = int.Parse(passes, CultureInfo.InvariantCulture);
                if (count < 1) throw new ArgumentOutOfRangeException("AUDIT_CREATE_PASSES");
                var create = new double[count];
                var update = new double[count];
                var total = new double[count];
                int collections = GC.CollectionCount(0);
                var repeatJit = observeJit ? ProcessJit.Read() : default;
                for (int pass = 0; pass < count; pass++)
                {
                    w.Restart();
                    long start = Stopwatch.GetTimestamp();
                    w.Create(lib);
                    long created = Stopwatch.GetTimestamp();
                    long marker = loopCalls;
                    yield return null;
                    if (loopCalls != marker + 1) throw new InvalidOperationException("Expected exactly one initial update.");
                    long tick = TickSince(lib, marker);
                    create[pass] = Us(created - start);
                    update[pass] = Us(tick);
                    total[pass] = Us(created - start + tick);
                    if (pass == count - 1) Row(w.Name, w.N, "check_repeat", w.Check());
                    w.Teardown(lib);
                    yield return null; // compact
                    yield return null; // idle
                }
                int repeatCollections = GC.CollectionCount(0) - collections;
                if (observeJit) ReportJit(w, "repeat", repeatJit, ProcessJit.Read());
                Row(w.Name, w.N, "repeat_gc0", repeatCollections);
                Row(w.Name, w.N, "repeat_passes", count);
                Row(w.Name, w.N, "create_repeat_med_us", Median(create, 0, count));
                Row(w.Name, w.N, "first_repeat_med_us", Median(update, 0, count));
                Row(w.Name, w.N, "create_first_repeat_med_us", Median(total, 0, count));
                Row(w.Name, w.N, "create_first_repeat_p95_us", Rank(total, 0, count, 0.95));
                if (Environment.GetEnvironmentVariable("AUDIT_SAMPLES") != null)
                {
                    Samples("create_us", create);
                    Samples("first_us", update);
                    Samples("create_first_us", total);
                }
            }
            if (Environment.GetEnvironmentVariable("AUDIT_SAMPLES") != null)
            {
                Samples("frame_us", lib_);
                Samples("update_us", upd);
                Samples("steady_frame_us", steadyLib);
                Samples("steady_update_us", steadyUpd);
                Samples("steady_wall_us", steadyWall);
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
            // Loop mode: the player loop updates the library before the workload's frame, as in every other phase, so
            // the harness's clock does not run a frame ahead of the library's after a creation.
            for (int f = 0; f < warmFrames * block; f++) { if (Lib.Loop) yield return null; w.Frame(lib, frame++); }
            var samples = new List<double>(measureFrames);
            if (lib is TimedLib t0) t0.UpdateTicks = t0.OtherTicks = 0;
            long f0 = 0, i0 = 0, s0 = 0;
            var phase = Type.GetType("MeatMotion.AuditTimers, MeatMotion")?.GetFields(System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public);
            var phase0 = phase?.Select(f => (long)f.GetValue(null)).ToArray();
            if (statsF != null) { f0 = (long)statsF.GetValue(null); i0 = (long)statsI.GetValue(null); s0 = (long)statsS.GetValue(null); }
            long a0 = AllocNow(), at0 = Stopwatch.GetTimestamp();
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
                    if (loopCalls != c + 1) missedMarkers++;
                    long tick = TickSince(lib, c);
                    long k0 = w.CallTicks;
                    long t = Stopwatch.GetTimestamp();
                    w.Frame(lib, frame++);
                    long d = (w.TimesCalls ? w.CallTicks - k0 : Stopwatch.GetTimestamp() - t) + tick;
                    busy += d;
                    samples.Add(Us(d));
                    continue;
                }
                // Workloads that time their calls (TimesCalls) count the library's update and calls only, as in loop
                // mode: not the harness's scan for ended tweens, nor its Active checks for overlaps.
                long t1 = Stopwatch.GetTimestamp(), kb = w.CallTicks;
                for (int b = 0; b < block; b++) w.Frame(lib, frame++);
                long d1 = w.TimesCalls ? w.CallTicks - kb : Stopwatch.GetTimestamp() - t1;
                busy += d1;
                samples.Add(Us(d1) / block);
            }
            // Without the player loop the frames run back to back, so the wall time is the busy time; a workload that
            // times its calls (TimesCalls) counts the library's work only there too. cpu_us_per_frame (manual mode
            // only, not in run.sh) is the whole process's: it includes the harness's own scan.
            long wall = Lib.Loop || w.TimesCalls ? busy : Stopwatch.GetTimestamp() - m0;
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
            Row(w.Name, w.N, "frame_med_us", MedianOf(sorted));
            Row(w.Name, w.N, "frame_p90_us", sorted[Math.Max(0, (int)Math.Ceiling(sorted.Length * 0.9) - 1)]);
            // Nearest rank: the smallest sample with at least 95% of samples at or below it.
            Row(w.Name, w.N, "frame_p95_us", sorted[Math.Max(0, (int)Math.Ceiling(sorted.Length * 0.95) - 1)]);
            Row(w.Name, w.N, "frame_max_us", sorted[sorted.Length - 1]);
            Row(w.Name, w.N, "frame_mean_us", mean);
            // The mean of the samples at or below the 95th percentile: a sub-microsecond frame is a few timer ticks
            // (100 ns on Windows), so its median moves in whole ticks; this mean resolves it and leaves out spikes.
            // Every sample at or below the p95 value, ties included.
            double p95 = sorted[Math.Max(0, (int)Math.Ceiling(sorted.Length * 0.95) - 1)];
            int kept = 0;
            double tmean = 0; while (kept < sorted.Length && sorted[kept] <= p95) tmean += sorted[kept++]; tmean /= kept;
            Row(w.Name, w.N, "frame_tmean_us", tmean);
            Row(w.Name, w.N, "alloc_per_frame_B", (double)(a1 - a0) / (samples.Count * block));
            Row(w.Name, w.N, "alloc_step_objects", SmallStepNow());
            Row(w.Name, w.N, "alloc_warmup_overlap", WarmOverlap(at0));
            Row(w.Name, w.N, "frames", samples.Count * block);
            Row(w.Name, w.N, "block", block);
            if (missedMarkers > 0) { csv.Append("#error,").Append(w.Name).Append(' ').Append(w.N).Append(": the player-loop markers did not run once per frame in ").Append(missedMarkers).Append(" frames\n"); missedMarkers = 0; }
        }
        static int missedMarkers;
        // The median of sorted samples: the mean of the two middle ones when there is an even number.
        static double MedianOf(double[] sorted) => sorted.Length % 2 == 1 ? sorted[sorted.Length / 2] : (sorted[sorted.Length / 2 - 1] + sorted[sorted.Length / 2]) / 2;

        // AUDIT_DUMP: every target value after the 30 check frames and after the timed frames, one file per
        // library, workload and count, for a value-by-value comparison of the two libraries.
        void Dump(Work w, string when)
        {
            if (dumpDir == null) return;
            Directory.CreateDirectory(dumpDir);
            long floats;
            using (var b = new BinaryWriter(File.Create(Path.Combine(dumpDir, libName + "_" + w.Name + "_" + w.N + "_" + when + ".bin"))))
            {
                w.Dump(b);
                b.Flush();
                floats = b.BaseStream.Length / 4;
            }
            // How many floats this dump holds: summarize.py checks the file against it (a cut file fails).
            csv.Append("#dump,").Append(w.Name).Append(',').Append(w.N).Append(',').Append(when).Append(',').Append(floats).Append('\n');
        }
    }
}
