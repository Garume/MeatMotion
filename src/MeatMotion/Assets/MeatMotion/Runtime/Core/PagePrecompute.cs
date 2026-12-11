using System;
using System.Runtime.InteropServices;
using System.Threading;
using Unity.Burst;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Jobs;
using Unity.Jobs.LowLevel.Unsafe;
using UnityEngine;

namespace MeatMotion
{
    // With many float bindings, sampling the curves is most of a tick. When Tick starts, the job
    // workers begin sampling the pages that a kernel would sample (bindings with their own start
    // times or their own timelines), in root order, while the main thread walks the roots and calls
    // the setters as it always does. When the main thread reaches a page:
    // - sampled: it takes the samples;
    // - being sampled: it waits for that page (a few microseconds);
    // - not yet claimed: it claims the page and samples it itself, as without workers.
    // A page takes these samples only while it is exactly the page that was sampled (same epoch,
    // same tick, same step). Anything that changes a page during the tick (a seek, a new or cancelled
    // motion, a rebuilt cache) resets it, and it samples itself again.
    // The workers read the root order, start times and page curves. During the loop the main thread
    // only turns roots into holes, writes start times of pages it has taken, and rebuilds pages after
    // waiting for their workers; compaction, which moves roots, runs after Finish.
    [BurstCompile]
    internal static unsafe class PagePrecompute
    {
        // Below this many sampled bindings, the main thread samples everything itself (measured: see
        // records/2026-12-08-goal-beat-litmotion).
        internal static int MinBindings = 2048;
        // From this many sampled bindings on, the workers always run (see Tuner).
        internal static int MaxTuned = 16384;
        // The main thread calls the setters at roughly half the rate one worker samples, so a few
        // workers stay ahead of it. More only spin beside the main thread and slow it down (measured:
        // see records/2026-12-08-goal-beat-litmotion).
        internal static int MaxWorkers = 2;
        const int MaxPagedWorkers = 8;
        // One more worker for each PagesPerWorker pages past the first (Workers).
        internal static int PagesPerWorker = 48;
        const int StateStride = 16;
        // Set once when the runtime refuses UnsafeUtility's pinning (Buffers.PinArray).
        static bool pinByHandle;
        // How many page runs took samples from the workers (read by tests).
        internal static long Taken;

        internal const byte Staggered = 1, Timeline = 2;
        const int Free = 0, Claimed = 1, Done = 2;

        static int mainThread = -1;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void CaptureMainThread() => mainThread = Environment.CurrentManagedThreadId;

        internal struct Task
        {
            public void* Curves;
            public float* Speeds;
            public int Origin, Count;
            public double Dt;
            public byte Kind;
        }

        [BurstCompile(FloatMode = FloatMode.Strict, CompileSynchronously = true)]
        struct SampleJob : IJobParallelFor
        {
            [NativeDisableUnsafePtrRestriction] public Task* Tasks;
            [NativeDisableUnsafePtrRestriction] public int* States;
            [NativeDisableUnsafePtrRestriction] public int* Next;
            public int TaskCount;
            [NativeDisableUnsafePtrRestriction] public int* Roots;
            [NativeDisableUnsafePtrRestriction] public double* Stamps;
            [NativeDisableUnsafePtrRestriction] public float* Values;
            [NativeDisableUnsafePtrRestriction] public int* Loops;
            [NativeDisableUnsafePtrRestriction] public byte* Stop;
            [NativeDisableUnsafePtrRestriction] public int* Ends;

            public void Execute(int worker)
            {
                while (true)
                {
                    int index = Interlocked.Increment(ref *Next) - 1;
                    if (index >= TaskCount) return;
                    if (Interlocked.CompareExchange(ref States[index * StateStride], Claimed, Free) != Free) continue;
                    States[index * StateStride + 1] = Sample(Tasks[index], Roots, Stamps, Values, Loops, Stop, Ends);
                    Interlocked.Exchange(ref States[index * StateStride], Done);
                }
            }
        }

        // The main thread reads only the values and loop counts: it advances each start time by the
        // same step itself (stamps[slot] + dt, the time these samples were taken at).
        // The main thread samples a page this way while it waits for a worker.
        [BurstCompile(FloatMode = FloatMode.Strict, CompileSynchronously = true)]
        static int SampleTask(Task* task, int* roots, double* stamps, float* values, int* loops, byte* stop, int* ends) =>
            Sample(*task, roots, stamps, values, loops, stop, ends);

        // Returns how many bindings of a staggered page end, listed in ends from the page's origin.
        static int Sample(in Task task, int* roots, double* stamps, float* values, int* loops, byte* stop, int* ends)
        {
            int o = task.Origin;
            if (task.Kind == Timeline)
            {
                FloatCurveKernel.EvaluateTimelinesAll((TimelineCurve*)task.Curves, roots + o, stamps, task.Speeds, values + o,
                    loops + o, stop + o, task.Count, task.Dt);
                return 0;
            }
            return FloatCurveKernel.EvaluateStaggeredAll((FloatCurve*)task.Curves, roots + o, stamps, task.Speeds, values + o,
                stop + o, ends + o, task.Count, task.Dt);
        }

        // Samples, per root index, for the pages listed in this tick, and what the workers hold pinned.
        internal sealed class Buffers
        {
            public float[] Values = Array.Empty<float>();
            public int[] Loops = Array.Empty<int>();
            public byte[] Stop = Array.Empty<byte>();
            // The bindings that end, per page from its origin; States holds how many after the state.
            public int[] Ends = Array.Empty<int>();
            // A copy of MotionWorld.Times taken when the tick starts, which the workers read instead.
            // The main thread writes the times of the page it has reached; workers that read Times
            // for the pages ahead would hold those lines, and each write would wait for its line
            // to come back (most of all when the threads run on cores that share no cache). Once
            // tweens have ended and been created again, one line of Times also holds the times of
            // motions from many pages. Copying 64,000 times takes 30-40 us and makes the main
            // thread's page writes 70-130 us faster under Mono, IL2CPP and CoreCLR alike, also
            // while the slots are still in order (ui-mixed at 64,000).
            public Task[] Tasks = Array.Empty<Task>();
            // One cache line per page: the main thread reads a page's state while workers change
            // the states of the pages after it.
            public int[] States = Array.Empty<int>();
            // Next[0]: the workers claim pages from the front. Next[1]: a waiting main thread claims
            // them from the back.
            public readonly int[] Next = new int[2];
            public ulong[] Pins = Array.Empty<ulong>();
            public GCHandle[] Handles = Array.Empty<GCHandle>();
            public int PinCount, TaskCount;
            // The pages the main thread sampled itself this tick while it waited for the workers (WaitFor).
            // How many workers the next tick starts (Adapt), and the pages the main thread sampled itself
            // this tick while it waited for the workers (WaitFor).
            public int Workers = MaxWorkers, Helped, Calm;
            public long Tick;
            public JobHandle Handle;
            public bool Running;
            // The pinned addresses, valid while Running.
            public int* StatesPtr;
            public byte* StopPtr;
            public int* EndsPtr;
            public int* RootsPtr, LoopsPtr, NextPtr;
            public Task* TasksPtr;
            public double* StampsPtr;
            public float* ValuesPtr;

            public void Ensure(int roots, int pages)
            {
                if (Values.Length < roots)
                {
                    Values = new float[roots];
                    Loops = new int[roots];
                    Stop = new byte[roots];
                    Ends = new int[roots];
                }
                if (Tasks.Length < pages)
                {
                    Tasks = new Task[pages];
                    States = new int[pages * StateStride];
                    // Two per page for its curves and speeds, and the arrays every tick pins (Start).
                    Pins = new ulong[2 * pages + 16];
                    Handles = new GCHandle[2 * pages + 16];
                }
            }

            public void* PinArray(Array array)
            {
                if (!pinByHandle)
                {
                    try { return UnsafeUtility.PinGCArrayAndGetDataAddress(array, out Pins[PinCount++]); }
                    catch (NotSupportedException)
                    {
                        // The CoreCLR player does not pin arrays this way; a pinned GCHandle works
                        // everywhere but costs more on Mono and IL2CPP, where the GC never moves arrays.
                        PinCount--;
                        pinByHandle = true;
                    }
                }
                var handle = GCHandle.Alloc(array, GCHandleType.Pinned);
                Handles[PinCount++] = handle;
                return (void*)handle.AddrOfPinnedObject();
            }
        }

        static double StepFor(MotionTimeKind kind, double scaled, double unscaled, double realtime) =>
            kind == MotionTimeKind.Time ? scaled : kind == MotionTimeKind.UnscaledTime ? unscaled : realtime;

        // Kind of kernel that FloatPages.Advance would run for this page, or 0.
        static byte KindOf(ref MotionPage block)
        {
            if (!block.Checked || !block.Float || !block.Compatible || block.Channels is not FloatChannels channels) return 0;
            if (block.Timeline) return channels.Timelines != null ? Timeline : (byte)0;
            // A page with one clock samples each binding too once it has holes; one with a shared
            // progress never does.
            return !block.SharedProgress && channels.Curves != null ? Staggered : (byte)0;
        }

        // Starts the workers for this tick. True when they run; Finish must follow.
        internal static bool Start(MotionWorld world, double scaled, double unscaled, double realtime)
        {
            int count = world.RootCount;
            if (count < MinBindings || Environment.CurrentManagedThreadId != mainThread || JobsUtility.IsExecutingJob ||
                JobsUtility.JobWorkerCount <= 0)
                return false;
            var pages = world.Pages;
            int pageCount = Math.Min(pages.Length, (count + MotionPage.Size - 1) / MotionPage.Size);
            int bindings = 0;
            for (int p = 0; p < pageCount; p++)
                if (KindOf(ref pages[p]) != 0) bindings += Math.Min(MotionPage.Size, count - p * MotionPage.Size);
            if (bindings < MinBindings) return false;
            if (bindings < MaxTuned && !(world.PrecomputeTuner ??= new Tuner()).Begin(bindings)) return false;

            var buffers = world.Precomputed ??= new Buffers();
            buffers.Ensure(world.Roots.Length, pageCount);
            long tick = ++buffers.Tick;
            var tasks = buffers.Tasks;
            var states = buffers.States;
            var data = world.Data;
            var roots = world.Roots;
            int used = 0;
            buffers.PinCount = 0;
            for (int p = 0; p < pageCount; p++)
            {
                ref var block = ref pages[p];
                byte kind = KindOf(ref block);
                if (kind == 0) continue;
                int head = roots[block.Head];
                if (head < 0) continue;
                double dt = StepFor(data[head].TimeKind, scaled, unscaled, realtime);
                if (!(dt >= 0)) continue;
                var channels = (FloatChannels)block.Channels;
                int origin = p * MotionPage.Size;
                tasks[used] = new Task
                {
                    Curves = buffers.PinArray(kind == Timeline ? channels.Timelines : channels.Curves),
                    Speeds = block.Scaled ? (float*)buffers.PinArray(channels.Speeds) : null,
                    Origin = origin,
                    Count = Math.Min(block.End, count) - origin,
                    // The kernels add this to each time base (MotionWorld.Elapsed).
                    Dt = world.Clocks[(int)data[head].TimeKind],
                    Kind = kind
                };
                states[used * StateStride] = Free;
                block.PreTick = tick;
                block.PreEpoch = block.Epoch;
                block.PreDt = dt;
                block.PreKind = kind;
                block.PreTask = used;
                used++;
            }
            if (used == 0)
            {
                Release(buffers);
                return false;
            }
            buffers.TaskCount = used;
            buffers.Next[0] = 0;
            buffers.Next[1] = used;
            buffers.StatesPtr = (int*)buffers.PinArray(states);
            buffers.StopPtr = (byte*)buffers.PinArray(buffers.Stop);
            buffers.EndsPtr = (int*)buffers.PinArray(buffers.Ends);
            buffers.RootsPtr = (int*)buffers.PinArray(roots);
            // The workers read the time bases in place: a tick writes a base only for a binding that ends
            // or is seeked, and a page whose bases change is sampled again (Epoch) or ends that binding itself.
            buffers.StampsPtr = (double*)buffers.PinArray(world.Times);
            buffers.ValuesPtr = (float*)buffers.PinArray(buffers.Values);
            buffers.LoopsPtr = (int*)buffers.PinArray(buffers.Loops);
            var job = new SampleJob
            {
                Tasks = buffers.TasksPtr = (Task*)buffers.PinArray(tasks),
                States = buffers.StatesPtr,
                Next = buffers.NextPtr = (int*)buffers.PinArray(buffers.Next),
                TaskCount = used,
                Roots = buffers.RootsPtr,
                Stamps = buffers.StampsPtr,
                Values = buffers.ValuesPtr,
                Loops = buffers.LoopsPtr,
                Stop = buffers.StopPtr,
                Ends = buffers.EndsPtr
            };
            buffers.Helped = 0;
            int workers = Math.Min(used, Math.Min(Math.Min(buffers.Workers, Workers(used)), JobsUtility.JobWorkerCount));
            buffers.Handle = job.Schedule(workers, 1);
            buffers.Running = true;
            JobHandle.ScheduleBatchedJobs();
            return true;
        }

        // Waits for the workers and lets go of what they read. Safe to call when nothing runs.
        internal static void Finish(MotionWorld world)
        {
            world.PrecomputeTuner?.End();
            var buffers = world.Precomputed;
            if (buffers == null || !buffers.Running) return;
            buffers.Running = false;
            // Nothing claimed after this point is sampled by a worker.
            buffers.Next[0] = int.MaxValue / 2;
            buffers.Handle.Complete();
            Release(buffers);
            Adapt(buffers);
        }

        // Whether the workers pay for a world of MinBindings to MaxTuned bindings depends on the work per
        // binding and on the machine. At 4,096 bindings they made a UI-like workload (six easings,
        // delays, endless yoyo loops) about 25% faster under Mono, IL2CPP and CoreCLR, and tweens that
        // end and are created again, or a mix of delays, loops and cancels, 10-40% slower: starting
        // the workers, copying the start times and waiting for the first pages cost about 20 us a tick.
        // From 16,384 on they made all three faster under every runtime.
        // So the world times its ticks both ways and keeps the faster: now and then it runs a few ticks
        // the other way (a probe). The first tick of a probe is not counted (the workers' buffers may
        // grow); its other ticks are compared with the ticks just before it, the lowest of each, so a
        // tick that a compaction or the collector made long does not decide. Two probes in a row must
        // agree before the world changes its way. Each probe that keeps the way doubles the time to
        // the next, up to MaxProbeInterval ticks; a change of way or a world twice as large or small
        // starts again from FirstProbe.
        internal sealed class Tuner
        {
            const int ProbeTicks = 3, FirstProbe = 8, MaxProbeInterval = 1024;
            bool prefer = true, current, timing;
            int countdown = FirstProbe, interval = FirstProbe, probing, votes, bindings, probedBindings;
            long started;
            // The lowest time per binding of the last ticks run the preferred way and of this probe.
            double recent = double.MaxValue, previous = double.MaxValue, probe = double.MaxValue;

            internal bool Begin(int count)
            {
                if (probedBindings > 0 && (count > probedBindings * 2 || count * 2 < probedBindings))
                {
                    interval = FirstProbe;
                    if (countdown > FirstProbe) countdown = FirstProbe;
                    probedBindings = 0;
                }
                if (probing > 0)
                {
                    probing--;
                    current = !prefer;
                    timing = probing < ProbeTicks - 1;
                }
                else if (--countdown <= 0)
                {
                    probing = ProbeTicks - 1;
                    probe = double.MaxValue;
                    current = !prefer;
                    timing = false;
                }
                else
                {
                    current = prefer;
                    timing = true;
                }
                bindings = count;
                started = System.Diagnostics.Stopwatch.GetTimestamp();
                return current;
            }

            internal void End()
            {
                if (bindings == 0) return;
                Record((double)(System.Diagnostics.Stopwatch.GetTimestamp() - started) / bindings);
            }

            // Whether this world runs the workers when no probe is on.
            internal bool Prefers => prefer;

            // The time per binding of the tick that Begin started.
            internal void Record(double cost)
            {
                int count = bindings;
                if (count == 0) return;
                bindings = 0;
                if (!timing) return;
                if (current == prefer)
                {
                    // The lowest of the last two ticks run the preferred way.
                    recent = Math.Min(previous, cost);
                    previous = cost;
                    return;
                }
                probe = Math.Min(probe, cost);
                if (probing > 0) return;
                // The probe ended.
                probedBindings = count;
                if (probe < recent * 0.95)
                {
                    if (++votes >= 2)
                    {
                        prefer = !prefer;
                        votes = 0;
                        interval = FirstProbe;
                        recent = previous = double.MaxValue;
                    }
                    else interval = FirstProbe;
                }
                else
                {
                    votes = 0;
                    interval = Math.Min(MaxProbeInterval, interval * 2);
                }
                countdown = interval;
            }
        }

        // How many workers sample this many pages. Workers that run while the main thread calls setters
        // slow those calls down, and each one costs a wake-up, so the fewer the better as long as they
        // stay ahead of the main thread. MaxWorkers while the pages fit PagesPerWorker each, then one
        // more for each PagesPerWorker pages, up to MaxPagedWorkers.
        // This replaced a rule that added a worker whenever the main thread caught up and sampled pages
        // itself (WaitFor): it rose to about 8 workers at 4,096 bindings, where the main thread catches
        // up because the workers start late, not because they are few. Measured under CoreCLR, frame
        // median in us, fixed counts (records/2026-12-08-goal-beat-litmotion, section 18):
        //   4,096 bindings, UI-like / ending / delays-loops-cancels: 2 workers 42 / 47 / 39,
        //     4 workers 43-46 / 53-65 / 41-43, 8 workers 57-72 / 67-68 / 54-58, the old rule 54-56 / 67 / 54-59.
        //   64,000 bindings: 2 workers 727 / 962 / 494, 4 workers 485 / 971 / 478, 8 workers 475 / 893 / 506.
        // PagesPerWorker at 64,000 bindings (250 pages), two runs each, CoreCLR and IL2CPP:
        //   48 (5 workers) 398-452 / 878-1506 / 409-498, 64 (3 workers) 450-547 / 840-1265 / 399-496,
        //   32 (7 workers) and 16 (8 workers) slower under every runtime, Mono included.
        internal static int Workers(int pages) => Math.Max(MaxWorkers, Math.Min(MaxPagedWorkers, pages / PagesPerWorker));

        // Under that cap, the fewest workers that keep ahead of the main thread. When the main thread
        // spends its tick on ending and creating tweens rather than on setters, fewer workers are enough
        // and the others only get in its way: with 64,000 tweens that end and are created again, IL2CPP
        // took about 1,000 us a frame with this rule alone (it went down to 2 workers) and about
        // 1,270 us with 5 workers, against LitMotion's 1,050 (section 19). One more worker when the main
        // thread sampled more than an eighth of the pages, up to Workers(pages); one fewer, down to
        // MaxWorkers, after 60 ticks in a row where it sampled at most a 32nd. A tick with few pages says
        // little either way.
        static void Adapt(Buffers buffers)
        {
            int pages = buffers.TaskCount;
            int limit = Math.Min(Workers(pages), JobsUtility.JobWorkerCount);
            if (buffers.Workers > limit) buffers.Workers = Math.Max(1, limit);
            if (pages < 16) return;
            if (buffers.Helped * 8 > pages)
            {
                if (buffers.Workers < limit) buffers.Workers++;
                buffers.Calm = 0;
            }
            else if (buffers.Helped * 32 <= pages && ++buffers.Calm >= 60)
            {
                if (buffers.Workers > MaxWorkers) buffers.Workers--;
                buffers.Calm = 0;
            }
        }

        static void Release(Buffers buffers)
        {
            if (pinByHandle)
                for (int i = 0; i < buffers.PinCount; i++) buffers.Handles[i].Free();
            else
                for (int i = 0; i < buffers.PinCount; i++) UnsafeUtility.ReleaseGCObject(buffers.Pins[i]);
            buffers.PinCount = 0;
        }

        // The main thread is about to change or sample this page itself: keeps the workers off it.
        internal static void Leave(MotionWorld world, ref MotionPage block)
        {
            var buffers = world.Precomputed;
            if (buffers == null || !buffers.Running || block.PreTick != buffers.Tick) return;
            int* state = buffers.StatesPtr + block.PreTask * StateStride;
            if (Interlocked.CompareExchange(ref *state, Claimed, Free) == Free)
            {
                // Claimed for the main thread: no worker will sample it this tick.
                block.PreTick = 0;
                return;
            }
            WaitFor(buffers, block.PreTask);
        }

        // Waits for a worker to finish task. Meanwhile the main thread samples the last pages that no
        // worker has claimed, so the workers and the main thread meet in the middle.
        static void WaitFor(Buffers buffers, int task)
        {
            int* state = buffers.StatesPtr + task * StateStride;
            // Spin without giving up the thread: the worker is running and the wait is a few
            // microseconds. SpinWait.SpinOnce yields the thread after 10 spins and sleeps a whole
            // millisecond after 20.
            int spins = 0;
            while (Volatile.Read(ref *state) != Done)
            {
                int last = Volatile.Read(ref buffers.NextPtr[1]) - 1;
                if (last > task && Interlocked.CompareExchange(ref buffers.NextPtr[1], last, last + 1) == last + 1)
                {
                    if (Interlocked.CompareExchange(ref buffers.StatesPtr[last * StateStride], Claimed, Free) == Free)
                    {
                        buffers.Helped++;
                        buffers.StatesPtr[last * StateStride + 1] = SampleTask(buffers.TasksPtr + last, buffers.RootsPtr,
                            buffers.StampsPtr, buffers.ValuesPtr, buffers.LoopsPtr, buffers.StopPtr, buffers.EndsPtr);
                        Interlocked.Exchange(ref buffers.StatesPtr[last * StateStride], Done);
                    }
                    continue;
                }
                Thread.SpinWait(spins < 6 ? 1 << spins++ : 64);
            }
        }

        // Whether this page's samples come from the workers: Values, Loops and Stop, indexed by root index.
        // How many bindings of a page that TryTake gave the workers' samples for end this tick; they
        // are listed in Buffers.Ends from the page's origin.
        internal static int EndsOf(MotionWorld world, ref MotionPage block) =>
            world.Precomputed.StatesPtr[block.PreTask * StateStride + 1];

        internal static bool TryTake(MotionWorld world, ref MotionPage block, byte kind, double dt)
        {
            var buffers = world.Precomputed;
            if (buffers == null || !buffers.Running || block.PreTick != buffers.Tick || block.PreEpoch != block.Epoch ||
                block.PreKind != kind || block.PreDt != dt)
                return false;
            int* state = buffers.StatesPtr + block.PreTask * StateStride;
            int seen = Volatile.Read(ref *state);
            if (seen == Free && Interlocked.CompareExchange(ref *state, Claimed, Free) == Free)
            {
                // The workers have not reached this page yet: sample it here as before.
                block.PreTick = 0;
                return false;
            }
            if (seen != Done) WaitFor(buffers, block.PreTask);
            Taken++;
            return true;
        }
    }
}
