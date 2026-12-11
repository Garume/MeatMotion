using System;
using System.Collections.Generic;
using MeatMotion;
using NUnit.Framework;
using Color = UnityEngine.Color;
using Vector3 = UnityEngine.Vector3;

namespace MeatMotion.Tests.PlayMode
{
    // One world runs every motion, so float pages form. The same motions also run in worlds of three,
    // which are too small for pages (MotionPage.MinSmall) and advance one binding at a time. Both must
    // agree after every tick.
#if UNITY_6000_7_OR_NEWER
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup] // Immutable.
#endif
    public sealed class PageAgreementTests
    {
        const int Count = 1500, Group = 3, Ticks = 150, SeedsPerProfile = 12;

        sealed class Cell
        {
            public float Value;
            public Vector3 V;
            public Color C;
            public int Writes, Completed, Cancelled, LoopCalls, Continued;
            public int EndVictim = -1, EndAction;
            public bool Seeked;
            public readonly List<int> LoopArgs = new List<int>();
            public MotionHandle[] Handles;
            public int Victim = -1, LoopVictim = -1;
            public float Threshold;
        }

        // A write may cancel another motion of its own world, in the middle of a page.
        static void Write(float value, Cell cell)
        {
            cell.Value = value;
            cell.Writes++;
            if (cell.Victim >= 0 && value > cell.Threshold)
            {
                var handle = cell.Handles[cell.Victim];
                cell.Victim = -1;
                if (handle.IsActive()) handle.Cancel();
            }
        }

        static readonly Action<float, Cell> SetA = (v, c) => Write(v, c);
        static readonly Action<float, Cell> SetB = (v, c) => Write(v, c);
        // Value tracks (kind 1: Vector3, kind 2: Color) keep their value and count the write through its x / r.
        static readonly Action<Vector3, Cell> SetVA = (v, c) => { c.V = v; Write(v.x, c); };
        static readonly Action<Vector3, Cell> SetVB = (v, c) => { c.V = v; Write(v.x, c); };
        static readonly Action<Color, Cell> SetCA = (v, c) => { c.C = v; Write(v.r, c); };
        static readonly Action<Color, Cell> SetCB = (v, c) => { c.C = v; Write(v.r, c); };
        static readonly Easing[] Eases = { Easing.Linear, Easing.OutQuad, Easing.InOutSine, Easing.OutBack, Easing.InExpo };

        struct Plan
        {
            public int Start;
            public float From, To, Duration, Delay;
            public Easing Ease;
            public int Loops;
            public LoopType LoopType;
            public DelayType DelayType;
            public bool SkipDelay, SetterB, OnComplete, OnLoop, OnCancel, Immediate, Await;
            public int Victim, LoopVictim, EndVictim, EndAction;
        }

        // A completion callback may cancel, seek or pause another motion of its own world, in the middle
        // of a page that ends the motion itself (MotionWorld.HookCallbacks).
        static void Ended(Cell cell)
        {
            cell.Completed++;
            if (cell.EndVictim < 0) return;
            var handle = cell.Handles[cell.EndVictim];
            cell.EndVictim = -1;
            if (!handle.IsActive()) return;
            if (cell.EndAction == 0) handle.Cancel();
            else if (cell.EndAction == 1) handle.Time = .05;
            else handle.PlaybackSpeed = 0f;
        }

        // A loop callback may cancel another motion of its own world, in the middle of a page.
        static void Looped(int completed, Cell cell)
        {
            cell.LoopCalls += completed + 1;
            if (cell.LoopVictim < 0) return;
            var handle = cell.Handles[cell.LoopVictim];
            cell.LoopVictim = -1;
            if (handle.IsActive()) handle.Cancel();
        }

        static MotionHandle Create(in Plan plan, MotionWorld world, Cell cell, int kind = 0)
        {
            if (kind == 1)
            {
                var vector = MMotion.Create(new Vector3(plan.From, -plan.From, plan.From * .5f), new Vector3(plan.To, plan.To * .25f, -plan.To),
                    plan.Duration).WithScheduler(world).WithEase(plan.Ease).WithImmediateBind(plan.Immediate);
                if (plan.Delay > 0) vector = vector.WithDelay(plan.Delay, plan.DelayType, plan.SkipDelay);
                if (plan.Loops != 1) vector = vector.WithLoops(plan.Loops, plan.LoopType);
                if (plan.OnComplete) vector = vector.WithOnComplete(() => Ended(cell));
                if (plan.OnLoop) vector = vector.WithOnLoopComplete(n => Looped(n, cell));
                if (plan.OnCancel) vector = vector.WithOnCancel(() => cell.Cancelled++);
                return vector.Bind(cell, plan.SetterB ? SetVB : SetVA);
            }
            if (kind == 2)
            {
                var color = MMotion.Create(new Color(plan.From, 0f, -plan.From, 1f), new Color(plan.To, plan.To * .5f, 1f, 0f),
                    plan.Duration).WithScheduler(world).WithEase(plan.Ease).WithImmediateBind(plan.Immediate);
                if (plan.Delay > 0) color = color.WithDelay(plan.Delay, plan.DelayType, plan.SkipDelay);
                if (plan.Loops != 1) color = color.WithLoops(plan.Loops, plan.LoopType);
                if (plan.OnComplete) color = color.WithOnComplete(() => Ended(cell));
                if (plan.OnLoop) color = color.WithOnLoopComplete(n => Looped(n, cell));
                if (plan.OnCancel) color = color.WithOnCancel(() => cell.Cancelled++);
                return color.Bind(cell, plan.SetterB ? SetCB : SetCA);
            }
            var builder = MMotion.Create(plan.From, plan.To, plan.Duration).WithScheduler(world).WithEase(plan.Ease)
                .WithImmediateBind(plan.Immediate);
            if (plan.Delay > 0) builder = builder.WithDelay(plan.Delay, plan.DelayType, plan.SkipDelay);
            if (plan.Loops != 1) builder = builder.WithLoops(plan.Loops, plan.LoopType);
            if (plan.OnComplete) builder = builder.WithOnComplete(() => Ended(cell));
            if (plan.OnLoop) builder = builder.WithOnLoopComplete(n => Looped(n, cell));
            if (plan.OnCancel) builder = builder.WithOnCancel(() => cell.Cancelled++);
            return builder.Bind(cell, plan.SetterB ? SetB : SetA);
        }

        // Profiles: 0 same start, shared endpoints and duration. 1 the same with a shared delay and loops.
        // 2 as 1 with starts spread over 50 ticks. 3 everything random. 4 random without timelines.
        // 5 three start ticks. 6 and 7 end in the order they started, which vacates whole pages.
        // 8 one pass after a random delay. 9 random timelines without loop callbacks.
        // 10 same start and endpoints with random durations, so bindings end one by one.
        // 11 as 3 without loop callbacks, driven like UI: many seeks and speed changes every tick,
        //    including pauses (speed 0) and reverse play, so pages keep per-binding speeds.
        // 12 as 3 with a loop callback on every binding, some of which cancel another motion.
        // 13 as 1 (shared timeline, endless or three loops) with a loop callback on every binding.
        // 14 as 10 with a completion callback on every binding and an await on half of them; some
        //    completion callbacks cancel, seek or pause another motion.
        static Plan[] MakePlans(Random random, int profile)
        {
            var plans = new Plan[Count];
            float sharedDuration = .2f + (float)random.NextDouble();
            bool sharedTimeline = profile == 1 || profile == 2 || profile == 13;
            float sharedDelay = sharedTimeline ? .1f : 0f;
            int sharedLoops = sharedTimeline ? (random.Next(2) == 0 ? -1 : 3) : 1;
            var sharedLoopType = (LoopType)random.Next(4);
            bool sharedSkip = random.Next(2) == 0;
            for (int i = 0; i < Count; i++)
            {
                ref var plan = ref plans[i];
                bool uniform = profile <= 2 || profile == 6 || profile == 7 || profile == 13;
                plan.Start = profile <= 1 || profile == 10 || profile == 13 || profile == 14 ? 0 : profile == 5 ? random.Next(3) * 20 : profile == 6 || profile == 7 ? i * 100 / Count : i * 50 / Count;
                plan.From = uniform || profile >= 14 || profile == 10 ? 0f : (float)random.NextDouble() * 10 - 5;
                plan.To = uniform || profile >= 14 || profile == 10 ? 10f : (float)random.NextDouble() * 10 + 5;
                plan.Duration = profile == 6 ? .5f : profile == 7 ? .3f + .2f * (i / 256 * 7 % 3) :
                    uniform ? sharedDuration : .05f + (float)random.NextDouble() * 1.5f;
                plan.Ease = uniform || profile >= 14 || profile == 10 ? Easing.OutQuad : Eases[random.Next(Eases.Length)];
                plan.Immediate = random.Next(8) != 0;
                plan.Loops = 1;
                if (uniform)
                {
                    plan.Delay = sharedDelay;
                    plan.Loops = sharedLoops;
                    plan.LoopType = sharedLoopType;
                    plan.SkipDelay = sharedSkip;
                }
                else if (profile == 8)
                {
                    plan.Delay = random.Next(4) == 0 ? 0f : (float)random.NextDouble() * .4f;
                    plan.SkipDelay = random.Next(2) == 0;
                }
                else if (profile != 4 && profile != 10 && profile != 14 && random.Next(3) != 0)
                {
                    plan.Delay = random.Next(2) == 0 ? 0f : (float)random.NextDouble() * .3f;
                    plan.DelayType = (DelayType)random.Next(2);
                    plan.SkipDelay = random.Next(2) == 0;
                    plan.Loops = random.Next(4) switch { 0 => 1, 1 => 2, 2 => 3, _ => -1 };
                    plan.LoopType = (LoopType)random.Next(4);
                }
                plan.SetterB = profile >= 3 && profile != 10 && profile != 13 && profile != 14 && random.Next(2) == 0;
                plan.OnComplete = profile == 14 || random.Next(4) == 0;
                plan.Await = profile == 14 && random.Next(2) == 0;
                plan.EndVictim = profile == 14 && random.Next(8) == 0 ? random.Next(Count) : -1;
                plan.EndAction = random.Next(3);
                // Profiles 8 and 9 have no loop callbacks; 12 and 13 have one on every binding.
                plan.OnLoop = profile >= 12 || (profile >= 3 && profile < 8 && random.Next(25) == 0);
                plan.LoopVictim = profile == 12 && random.Next(40) == 0 ? random.Next(Count) : -1;
                plan.OnCancel = random.Next(10) == 0;
                plan.Victim = random.Next(60) == 0 ? random.Next(Count) : -1;
            }
            return plans;
        }

        static bool Near(float x, float y) => Math.Abs(x - y) <= 1e-4f * Math.Max(1f, Math.Abs(y));

        // bigGroup: the motions run in worlds of that many instead of one world (small worlds whose
        // runs still form pages, MotionPage.Runs).
        static void Scenario(int seed, int profile, List<string> failures, int kind = 0, int bigGroup = Count)
        {
            var random = new Random(seed);
            var plans = MakePlans(random, profile);
            var bigs = new MotionWorld[(Count + bigGroup - 1) / bigGroup];
            for (int i = 0; i < bigs.Length; i++) bigs[i] = new MotionWorld();
            var small = new MotionWorld[(Count + Group - 1) / Group];
            for (int i = 0; i < small.Length; i++) small[i] = new MotionWorld();
            var a = new Cell[Count];
            var b = new Cell[Count];
            var ha = new MotionHandle[Count];
            var hb = new MotionHandle[Count];
            int created = 0;
            void Fail(int tick, int index, string what)
            {
                if (failures.Count < 6) failures.Add($"seed {seed} tick {tick} index {index}: {what}");
            }
            try
            {
                for (int tick = 0; tick < Ticks && failures.Count == 0; tick++)
                {
                    while (created < Count && plans[created].Start <= tick)
                    {
                        int i = created++;
                        a[i] = new Cell { Handles = ha, Victim = plans[i].Victim, LoopVictim = plans[i].LoopVictim, Threshold = (plans[i].From + plans[i].To) * .5f,
                            EndVictim = plans[i].EndVictim, EndAction = plans[i].EndAction };
                        b[i] = new Cell { Handles = hb, Victim = plans[i].Victim, LoopVictim = plans[i].LoopVictim, Threshold = a[i].Threshold,
                            EndVictim = plans[i].EndVictim, EndAction = plans[i].EndAction };
                        ha[i] = Create(plans[i], bigs[i / bigGroup], a[i], kind);
                        hb[i] = Create(plans[i], small[i / Group], b[i], kind);
                        if (plans[i].Await)
                        {
                            var ca = a[i]; var cb = b[i];
                            new MotionAwaiter(ha[i]).UnsafeOnCompleted(() => ca.Continued++);
                            new MotionAwaiter(hb[i]).UnsafeOnCompleted(() => cb.Continued++);
                        }
                    }
                    int actions = profile == 11 ? 20 + random.Next(40) : random.Next(6);
                    for (int n = 0; n < actions && created > 0; n++)
                    {
                        int i = random.Next(created);
                        bool active = ha[i].IsActive();
                        if (active != hb[i].IsActive()) { Fail(tick, i, "active state differs before an action"); continue; }
                        if (!active) continue;
                        switch (profile == 11 ? 2 + random.Next(4) : random.Next(5))
                        {
                            case 0: ha[i].Cancel(); hb[i].Cancel(); break;
                            case 1:
                                // Completing an endless motion is refused the same way in both worlds.
                                bool refusedA = false, refusedB = false;
                                try { ha[i].Complete(); } catch (InvalidOperationException) { refusedA = true; }
                                try { hb[i].Complete(); } catch (InvalidOperationException) { refusedB = true; }
                                if (refusedA != refusedB) Fail(tick, i, "completion refused in one world only");
                                break;
                            case 2:
                                double time = random.NextDouble() * ha[i].TotalDuration;
                                if (double.IsInfinity(time) || double.IsNaN(time)) time = random.NextDouble();
                                ha[i].Time = time; hb[i].Time = time;
                                break;
                            case 3:
                                float speed = profile == 11 ? (random.Next(6) - 1) * .5f : random.Next(3) * .75f;
                                ha[i].PlaybackSpeed = speed; hb[i].PlaybackSpeed = speed;
                                break;
                            default:
                                ha[i].PlaybackSpeed = 1f; hb[i].PlaybackSpeed = 1f;
                                break;
                        }
                    }
                    double dt = random.Next(12) switch { 0 => 0, 1 => .21, 2 => 1d / 600, _ => 1d / 60 };
                    foreach (var world in bigs) world.Tick(dt);
                    foreach (var world in small) world.Tick(dt);
                    for (int i = 0; i < created; i++)
                    {
                        float x = a[i].Value, y = b[i].Value;
                        if (!(Math.Abs(x - y) <= 1e-4f * Math.Max(1f, Math.Abs(y))))
                            Fail(tick, i, FormattableString.Invariant($"value {x:R} expected {y:R}"));
                        if (!Near(a[i].V.x, b[i].V.x) || !Near(a[i].V.y, b[i].V.y) || !Near(a[i].V.z, b[i].V.z) ||
                            !Near(a[i].C.r, b[i].C.r) || !Near(a[i].C.g, b[i].C.g) || !Near(a[i].C.b, b[i].C.b) || !Near(a[i].C.a, b[i].C.a))
                            Fail(tick, i, FormattableString.Invariant($"value {a[i].V} {a[i].C} expected {b[i].V} {b[i].C}"));
                        if (a[i].Writes != b[i].Writes) Fail(tick, i, $"writes {a[i].Writes} expected {b[i].Writes}");
                        if (a[i].Completed != b[i].Completed) Fail(tick, i, $"completions {a[i].Completed} expected {b[i].Completed}");
                        if (a[i].Cancelled != b[i].Cancelled) Fail(tick, i, $"cancellations {a[i].Cancelled} expected {b[i].Cancelled}");
                        if (a[i].LoopCalls != b[i].LoopCalls) Fail(tick, i, $"loop callbacks {a[i].LoopCalls} expected {b[i].LoopCalls}");
                        if (a[i].Continued != b[i].Continued) Fail(tick, i, $"continuations {a[i].Continued} expected {b[i].Continued}");
                        bool active = ha[i].IsActive();
                        if (active != hb[i].IsActive()) { Fail(tick, i, $"active {active} expected {!active}"); continue; }
                        if (!active) continue;
                        double ta = ha[i].Time, tb = hb[i].Time;
                        if (!(Math.Abs(ta - tb) <= 1e-9 * Math.Max(1, Math.Abs(tb))))
                            Fail(tick, i, FormattableString.Invariant($"time {ta:R} expected {tb:R}"));
                        if (ha[i].CompletedLoops != hb[i].CompletedLoops)
                            Fail(tick, i, $"completed loops {ha[i].CompletedLoops} expected {hb[i].CompletedLoops}");
                    }
                }
            }
            finally
            {
                foreach (var world in bigs) world.Dispose();
                foreach (var world in small) world.Dispose();
            }
        }

        // Worlds of one page or less run short runs as pages too (MotionPage.MinSmall): float (kind 0),
        // Vector3 and Color tracks in worlds of 4 to 15 must agree with worlds of three.
        [Test]
        public void SmallWorldPagesMatchWorldsOfThree([Values(4, 7, 12, 15)] int size, [Values(0, 1, 2)] int kind,
            [Values(3, 10, 11, 14)] int profile)
        {
            bool tracked = MotionDebugger.Enabled;
            MotionDebugger.Enabled = false;
            try
            {
                var failures = new List<string>();
                long paged = PageStats.Float;
                for (int n = 0; n < 4 && failures.Count == 0; n++)
                    Scenario(n * 10 + profile, profile, failures, kind, size);
                if (failures.Count > 0) Assert.Fail(string.Join("\n", failures));
                // Float pages count what they advance (MEATMOTION_PAGE_STATS, set in this project).
                if (kind == 0) Assert.That(PageStats.Float, Is.GreaterThan(paged), "no small world ran a page");
            }
            finally { MotionDebugger.Enabled = tracked; }
        }

        [Test]
        public void PagesMatchWorldsOfThree([Range(0, 14)] int profile)
        {
            bool tracked = MotionDebugger.Enabled;
            MotionDebugger.Enabled = false;
            long carried = PageCarry.Carried;
            try
            {
                var failures = new List<string>();
                for (int n = 0; n < SeedsPerProfile && failures.Count == 0; n++)
                    Scenario(profile == 0 ? (n + 1) * 10 : n * 10 + profile, profile, failures);
                if (failures.Count > 0) Assert.Fail(string.Join("\n", failures));
            }
            finally { MotionDebugger.Enabled = tracked; }
            TestContext.WriteLine($"profile {profile}: {PageCarry.Carried - carried} pages carried through compaction");
        }

        // The same plans with Vector3 (kind 1) and Color (kind 2) tracks: value pages, including pages
        // whose bindings each sample their own timeline, must agree with worlds of three.
        [Test]
        public void ValuePagesMatchWorldsOfThree([Values(1, 2)] int kind, [Range(0, 14)] int profile)
        {
            bool tracked = MotionDebugger.Enabled;
            MotionDebugger.Enabled = false;
            try
            {
                var failures = new List<string>();
                for (int n = 0; n < SeedsPerProfile && failures.Count == 0; n++)
                    Scenario(profile == 0 ? (n + 1) * 10 : n * 10 + profile, profile, failures, kind);
                if (failures.Count > 0) Assert.Fail(string.Join("\n", failures));
            }
            finally { MotionDebugger.Enabled = tracked; }
        }

        // Motions that end on their own at different times and are created again at once, as UI and
        // effects do: their holes keep starting Compact, which carries the pages (PageCarry). Kind 0
        // is plain, 1 adds delays and loops (timeline pages), 2 mixes two setters. Both worlds must
        // agree after every tick, with and without samples from the job workers.
        [Test]
        public void RecreatedPagesMatchWorldsOfThree([Values(0, 1, 2)] int kind, [Values(false, true)] bool precompute,
            [Values(0, 1, 2)] int track)
        {
            bool tracked = MotionDebugger.Enabled;
            int min = PagePrecompute.MinBindings, tuned = PagePrecompute.MaxTuned;
            long carried = PageCarry.Carried;
            MotionDebugger.Enabled = false;
            // Every tick samples ahead: no timing decides it (PagePrecompute.Tuner).
            if (precompute) PagePrecompute.MinBindings = PagePrecompute.MaxTuned = 1;
            var failures = new List<string>();
            var random = new Random(7 + kind);
            var big = new MotionWorld();
            var small = new MotionWorld[(Count + Group - 1) / Group];
            for (int i = 0; i < small.Length; i++) small[i] = new MotionWorld();
            var a = new Cell[Count];
            var b = new Cell[Count];
            var ha = new MotionHandle[Count];
            var hb = new MotionHandle[Count];
            void Start(int i)
            {
                var plan = new Plan
                {
                    From = (float)random.NextDouble() * 10 - 5,
                    To = (float)random.NextDouble() * 10 + 5,
                    Duration = .05f + (float)random.NextDouble() * .6f,
                    Ease = Eases[random.Next(Eases.Length)],
                    Immediate = random.Next(4) != 0,
                    Loops = kind == 1 && random.Next(3) == 0 ? 2 : 1,
                    LoopType = (LoopType)random.Next(4),
                    Delay = kind == 1 && random.Next(3) == 0 ? (float)random.NextDouble() * .2f : 0f,
                    SetterB = kind == 2 && random.Next(2) == 0,
                    Victim = -1,
                };
                a[i] = new Cell { Handles = ha };
                b[i] = new Cell { Handles = hb };
                ha[i] = Create(plan, big, a[i], track);
                hb[i] = Create(plan, small[i / Group], b[i], track);
            }
            try
            {
                for (int i = 0; i < Count; i++) Start(i);
                for (int tick = 0; tick < Ticks && failures.Count == 0; tick++)
                {
                    double dt = random.Next(10) == 0 ? .1 : 1d / 60;
                    big.Tick(dt);
                    foreach (var world in small) world.Tick(dt);
                    for (int i = 0; i < Count && failures.Count < 6; i++)
                    {
                        if (!(Math.Abs(a[i].Value - b[i].Value) <= 1e-4f * Math.Max(1f, Math.Abs(b[i].Value))))
                            failures.Add(FormattableString.Invariant($"kind {kind} tick {tick} index {i}: value {a[i].Value:R} expected {b[i].Value:R}"));
                        if (a[i].Writes != b[i].Writes)
                            failures.Add($"kind {kind} tick {tick} index {i}: writes {a[i].Writes} expected {b[i].Writes}");
                        if (!Near(a[i].V.x, b[i].V.x) || !Near(a[i].V.y, b[i].V.y) || !Near(a[i].V.z, b[i].V.z) ||
                            !Near(a[i].C.r, b[i].C.r) || !Near(a[i].C.g, b[i].C.g) || !Near(a[i].C.b, b[i].C.b) || !Near(a[i].C.a, b[i].C.a))
                            failures.Add($"kind {kind} track {track} tick {tick} index {i}: value {a[i].V} {a[i].C} expected {b[i].V} {b[i].C}");
                        bool active = ha[i].IsActive();
                        if (active != hb[i].IsActive())
                            failures.Add($"kind {kind} tick {tick} index {i}: active {active} expected {!active}");
                        else if (active && !(Math.Abs(ha[i].Time - hb[i].Time) <= 1e-9 * Math.Max(1, Math.Abs(hb[i].Time))))
                            failures.Add(FormattableString.Invariant($"kind {kind} tick {tick} index {i}: time {ha[i].Time:R} expected {hb[i].Time:R}"));
                        else if (!active) Start(i);
                    }
                }
            }
            finally
            {
                big.Dispose();
                foreach (var world in small) world.Dispose();
                MotionDebugger.Enabled = tracked;
                PagePrecompute.MinBindings = min;
                PagePrecompute.MaxTuned = tuned;
            }
            if (failures.Count > 0) Assert.Fail(string.Join("\n", failures));
            TestContext.WriteLine($"kind {kind} track {track}: {PageCarry.Carried - carried} pages carried through compaction");
            Assert.That(PageCarry.Carried - carried, Is.GreaterThan(0), "no page was carried through compaction");
        }

        // A page ends motions with nothing hooked to them itself (FloatPages.EndPlain). The last write
        // may throw, with or without cancelOnError, or cancel or seek another motion of the world;
        // every world must report the same errors and end the same motions as worlds of three.
        [Test]
        public void PlainEndsMatchWorldsOfThree([Values(false, true)] bool cancelOnError)
        {
            const int count = 1200;
            var handler = MotionDispatcher.GetUnhandledExceptionHandler();
            int errorsA = 0, errorsB = 0;
            bool inA = false;
            MotionDispatcher.RegisterUnhandledExceptionHandler(_ => { if (inA) errorsA++; else errorsB++; });
            var big = new MotionWorld();
            var small = new MotionWorld[(count + Group - 1) / Group];
            for (int i = 0; i < small.Length; i++) small[i] = new MotionWorld();
            var a = new Cell[count];
            var b = new Cell[count];
            var ha = new MotionHandle[count];
            var hb = new MotionHandle[count];
            var random = new Random(3);
            var failures = new List<string>();
            try
            {
                for (int i = 0; i < count; i++)
                {
                    float duration = .05f + (float)random.NextDouble() * .5f;
                    int behaviour = random.Next(12);
                    int victim = random.Next(count);
                    MotionHandle Make(MotionWorld world, Cell cell, MotionHandle[] handles) =>
                        MMotion.Create(0f, 10f, duration).WithScheduler(world).WithEase(Eases[i % Eases.Length])
                            .WithCancelOnError(cancelOnError).Bind(cell, (v, c) =>
                            {
                                c.Value = v;
                                c.Writes++;
                                if (v != 10f) return;
                                if (behaviour == 0) throw new InvalidOperationException("last write");
                                if (behaviour == 1 && handles[victim].IsActive()) handles[victim].Cancel();
                                if (behaviour == 2 && handles[victim].IsActive()) handles[victim].Time = 0;
                            });
                    a[i] = new Cell();
                    b[i] = new Cell();
                    ha[i] = Make(big, a[i], ha);
                    hb[i] = Make(small[i / Group], b[i], hb);
                }
                for (int tick = 0; tick < 50 && failures.Count < 6; tick++)
                {
                    inA = true;
                    big.Tick(1d / 60);
                    inA = false;
                    foreach (var world in small) world.Tick(1d / 60);
                    if (errorsA != errorsB) failures.Add($"tick {tick}: {errorsA} errors expected {errorsB}");
                    for (int i = 0; i < count && failures.Count < 6; i++)
                    {
                        if (!(Math.Abs(a[i].Value - b[i].Value) <= 1e-4f * Math.Max(1f, Math.Abs(b[i].Value))) || a[i].Writes != b[i].Writes)
                            failures.Add(FormattableString.Invariant($"tick {tick} index {i}: value {a[i].Value:R} ({a[i].Writes}) expected {b[i].Value:R} ({b[i].Writes})"));
                        if (ha[i].IsActive() != hb[i].IsActive())
                            failures.Add($"tick {tick} index {i}: active {ha[i].IsActive()} expected {hb[i].IsActive()}");
                    }
                }
            }
            finally
            {
                MotionDispatcher.RegisterUnhandledExceptionHandler(handler);
                big.Dispose();
                foreach (var world in small) world.Dispose();
            }
            if (failures.Count > 0) Assert.Fail(string.Join("\n", failures));
            Assert.That(errorsA, Is.GreaterThan(0));
        }

        // A world between PagePrecompute.MinBindings and MaxTuned bindings keeps whichever way its
        // ticks were faster, with or without the workers, and runs few ticks the other way.
        [Test]
        public void TunerKeepsTheFasterWay([Values(false, true)] bool workersFaster)
        {
            var tuner = new PagePrecompute.Tuner();
            int other = 0;
            for (int tick = 0; tick < 4000; tick++)
            {
                bool on = tuner.Begin(4096);
                tuner.Record(on == workersFaster ? 1.0 : 1.5);
                if (tick >= 2000 && on != workersFaster) other++;
            }
            Assert.AreEqual(workersFaster, tuner.Prefers);
            // Once settled, a probe of three ticks every 1,024.
            Assert.LessOrEqual(other, 8, "ticks run the slower way after settling");

            // Noise within 5% does not change the way.
            tuner = new PagePrecompute.Tuner();
            var random = new Random(3);
            for (int tick = 0; tick < 2000; tick++)
            {
                tuner.Begin(4096);
                tuner.Record(1.0 + 0.04 * random.NextDouble());
            }
            Assert.IsTrue(tuner.Prefers);
        }

        // The same scenarios with every kernel page sampled ahead on the job workers (PagePrecompute),
        // which a real world does only from PagePrecompute.MinBindings bindings.
        [Test]
        public void PrecomputedPagesMatchWorldsOfThree([Range(0, 13)] int profile)
        {
            int min = PagePrecompute.MinBindings, tuned = PagePrecompute.MaxTuned;
            long taken = PagePrecompute.Taken;
            PagePrecompute.MinBindings = PagePrecompute.MaxTuned = 1;
            try { PagesMatchWorldsOfThree(profile); }
            finally
            {
                PagePrecompute.MinBindings = min;
                PagePrecompute.MaxTuned = tuned;
            }
            TestContext.WriteLine($"profile {profile}: {PagePrecompute.Taken - taken} page runs used precomputed samples");
        }

        // Vector3 tweens that a value page ends on its own (ValuePages.EndPlain) write their last value,
        // complete their handles and let go of their targets, as Seek and Release do. The ones with an
        // OnComplete callback end through Seek and still call it.
        [Test]
        public void ValuePagesEndPlainTweensLikeSeek()
        {
            var world = new MotionWorld();
            const int count = 600;
            var handles = new MotionHandle[count];
            var cells = new Cell[count];
            var targets = Bind(world, handles, cells, count);
            for (int i = 0; i < 40; i++) world.Tick(1d / 30);
            for (int i = 0; i < count; i++)
            {
                Assert.IsFalse(handles[i].IsActive(), $"motion {i} is still active");
                var expected = new Vector3(1f, -2f, 3f + i);
                Assert.AreEqual(expected, cells[i].V, $"motion {i} ended at {cells[i].V}");
                Assert.AreEqual(i % 3 == 0 ? 1 : 0, cells[i].Completed, $"motion {i}");
            }
            world.Tick(1d / 30);
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            int alive = 0;
            foreach (var target in targets) if (target.IsAlive) alive++;
            Assert.AreEqual(0, alive, "targets still referenced after their tweens ended");
            GC.KeepAlive(cells);
        }

        // One world with a page of one kind (float, Vector3 or Color) and a tween of another kind appended
        // after it in a later tick: preparing the new tween's page must leave the other page alone, and
        // every binding is written once per tick.
        [Test]
        public void TweensOfAnotherKindAppendedToAPage([Values(0, 1, 2)] int pageKind, [Values(0, 1, 2)] int addedKind)
        {
            var world = new MotionWorld();
            var cells = new List<Cell>();
            MotionHandle Add(int kind)
            {
                var cell = new Cell();
                cells.Add(cell);
                switch (kind)
                {
                    case 0: return MMotion.Create(0f, 1f, 10f).WithScheduler(world).Bind(cell, static (v, c) => { c.Value = v; c.Writes++; });
                    case 1: return MMotion.Create(Vector3.zero, Vector3.one, 10f).WithScheduler(world).Bind(cell, static (v, c) => { c.V = v; c.Writes++; });
                    default: return MMotion.Create(Color.black, Color.white, 10f).WithScheduler(world).Bind(cell, static (v, c) => { c.C = v; c.Writes++; });
                }
            }
            for (int i = 0; i < 40; i++) Add(pageKind);
            world.Tick(1d / 60);
            world.Tick(1d / 60);
            var added = new[] { Add(addedKind), Add(addedKind) };
            var before = new int[cells.Count];
            for (int i = 0; i < cells.Count; i++) before[i] = cells[i].Writes;
            for (int t = 0; t < 3; t++) world.Tick(1d / 60);
            for (int i = 0; i < cells.Count; i++)
                Assert.AreEqual(3, cells[i].Writes - before[i], $"binding {i} (page kind {pageKind}, added kind {addedKind})");
            foreach (var handle in added) Assert.IsTrue(handle.IsActive());
        }

        // A continuation awaited from the last write of a tween (the value at its end) completes once,
        // whether the tween ends on a page (40 in a world) or on its own (3 in a world).
        [Test]
        public void AwaitFromTheLastWriteCompletes([Values(0, 1)] int kind, [Values(3, 40)] int count)
        {
            var world = new MotionWorld();
            var handles = new MotionHandle[count];
            var cells = new Cell[count];
            for (int i = 0; i < count; i++)
            {
                int index = i;
                var cell = cells[i] = new Cell { Handles = handles, Victim = -1 };
                void Last(Cell c)
                {
                    c.Writes++;
                    if (c.Victim != -1) return;
                    c.Victim = 0;
                    new MotionAwaiter(handles[index]).UnsafeOnCompleted(() => c.Completed++);
                }
                handles[i] = kind == 0
                    ? MMotion.Create(0f, 1f, .2f + i % 5 * .05f).WithScheduler(world).Bind(cell, (v, c) => { c.Value = v; if (v == 1f) Last(c); })
                    : MMotion.Create(Vector3.zero, Vector3.one, .2f + i % 5 * .05f).WithScheduler(world).Bind(cell, (v, c) => { c.V = v; if (v == Vector3.one) Last(c); });
            }
            for (int t = 0; t < 30; t++) world.Tick(1d / 30);
            for (int i = 0; i < count; i++)
            {
                Assert.IsFalse(handles[i].IsActive(), $"motion {i} is still active");
                Assert.AreEqual(1, cells[i].Completed, $"motion {i}: continuation awaited from its last write");
            }
        }

        // The first await on a tween is kept on its node, later ones as observers. On a page (40 in a
        // world) or not (3), the completion callback runs first, then the awaits in the order they were
        // made; a cancel runs them too; a reset drops them.
        [Test]
        public void AwaitsRunInOrderAfterTheCompletionCallback([Values(3, 40)] int count, [Values(0, 1, 2)] int end)
        {
            var world = new MotionWorld();
            var order = new List<string>[count];
            var handles = new MotionHandle[count];
            for (int i = 0; i < count; i++)
            {
                var calls = order[i] = new List<string>();
                handles[i] = MMotion.Create(0f, 1f, .1f + i % 4 * .05f).WithScheduler(world).WithOnComplete(() => calls.Add("complete"))
                    .WithOnCancel(() => calls.Add("cancel")).Bind(new Cell(), (v, c) => c.Value = v);
                for (int k = 0; k < 3; k++)
                {
                    string name = "await" + k;
                    new MotionAwaiter(handles[i]).UnsafeOnCompleted(() => calls.Add(name));
                }
            }
            if (end == 1) foreach (var h in handles) h.Cancel();
            if (end == 2) world.ResetWithoutCallbacks();
            for (int t = 0; t < 20; t++) world.Tick(1d / 30);
            string expected = end == 0 ? "complete await0 await1 await2" : end == 1 ? "cancel await0 await1 await2" : "";
            for (int i = 0; i < count; i++) Assert.AreEqual(expected, string.Join(" ", order[i]), $"tween {i}");
            world.Dispose();
        }

        // Await continuations come from a pool. One that awaits another tween when it runs takes the
        // object it just gave back; continuations discarded by a reset go back too and must not run.
        [Test]
        public void PooledContinuationsAwaitAgainAndSurviveReset([Values(3, 40)] int count)
        {
            var world = new MotionWorld();
            var first = new int[count];
            var second = new int[count];
            for (int i = 0; i < count; i++)
            {
                int index = i;
                var handle = MMotion.Create(0f, 1f, .1f + i % 4 * .05f).WithScheduler(world).Bind(new Cell(), (v, c) => c.Value = v);
                new MotionAwaiter(handle).UnsafeOnCompleted(() =>
                {
                    first[index]++;
                    var next = MMotion.Create(0f, 1f, .1f).WithScheduler(world).Bind(new Cell(), (v, c) => c.Value = v);
                    new MotionAwaiter(next).UnsafeOnCompleted(() => second[index]++);
                });
            }
            for (int t = 0; t < 20; t++) world.Tick(1d / 30);
            for (int i = 0; i < count; i++)
            {
                Assert.AreEqual(1, first[i], $"first continuation {i}");
                Assert.AreEqual(1, second[i], $"continuation {i} awaited from a continuation");
            }

            int discarded = 0;
            for (int i = 0; i < count; i++)
                new MotionAwaiter(MMotion.Create(0f, 1f, .1f).WithScheduler(world).Bind(new Cell(), (v, c) => c.Value = v))
                    .UnsafeOnCompleted(() => discarded++);
            world.ResetWithoutCallbacks();
            var after = new int[count];
            for (int i = 0; i < count; i++)
            {
                int index = i;
                new MotionAwaiter(MMotion.Create(0f, 1f, .1f).WithScheduler(world).Bind(new Cell(), (v, c) => c.Value = v))
                    .UnsafeOnCompleted(() => after[index]++);
            }
            for (int t = 0; t < 10; t++) world.Tick(1d / 30);
            Assert.AreEqual(0, discarded, "a continuation discarded by the reset ran");
            for (int i = 0; i < count; i++) Assert.AreEqual(1, after[i], $"continuation {i} after the reset");
            world.Dispose();
        }

        // The first tween's setter puts the last tween, created in the same tick and not reached yet, in a
        // sequence. A page that already took the new tweens (40 in a world) must allow it, as Tick
        // advancing them one at a time (3 in a world) does.
        [Test]
        public void SequenceTakesATweenThePageHasNotReached([Values(3, 40)] int count)
        {
            var world = new MotionWorld();
            var handles = new MotionHandle[count];
            Exception error = null;
            bool appended = false;
            for (int i = 0; i < count; i++)
            {
                int index = i;
                var cell = new Cell();
                handles[i] = MMotion.Create(Vector3.zero, Vector3.one, .5f + i % 5 * .1f).WithScheduler(world).WithImmediateBind(false)
                    .Bind(cell, (v, c) =>
                    {
                        c.V = v;
                        if (index != 0 || appended) return;
                        appended = true;
                        try { MSequence.Create(world).Append(handles[count - 1]).Run(); }
                        catch (Exception e) { error = e; }
                    });
            }
            world.Tick(1d / 30);
            Assert.IsTrue(appended);
            Assert.IsNull(error, error?.Message);
        }

        // A handle to a tween that ended in a tick still resolves until the next tick, as LitMotion keeps a
        // completed motion until its next update, whether a page (40 in a world) or Tick (3) ended it.
        [Test]
        public void HandlesOfEndedTweensResolveUntilTheNextTick([Values(0, 1)] int kind, [Values(3, 40)] int count)
        {
            var world = new MotionWorld();
            var handles = new MotionHandle[count];
            for (int i = 0; i < count; i++)
            {
                var cell = new Cell();
                handles[i] = kind == 0
                    ? MMotion.Create(0f, 1f, .05f).WithScheduler(world).Bind(cell, static (v, c) => c.Value = v)
                    : MMotion.Create(Vector3.zero, Vector3.one, .05f).WithScheduler(world).Bind(cell, static (v, c) => c.V = v);
            }
            world.Tick(.1);
            for (int i = 0; i < count; i++)
            {
                Assert.IsFalse(handles[i].IsActive(), $"motion {i}");
                Assert.DoesNotThrow(() => _ = handles[i].TotalDuration, $"motion {i} right after the tick it ended in");
            }
            // A creation before the next tick does not take their slots.
            var other = MMotion.Create(0f, 1f, 1f).WithScheduler(world).Bind(new Cell(), static (v, c) => c.Value = v);
            for (int i = 0; i < count; i++)
                Assert.DoesNotThrow(() => _ = handles[i].TotalDuration, $"motion {i} after another creation");
            world.Tick(.1);
            for (int i = 0; i < count; i++)
            {
                Assert.IsFalse(handles[i].IsActive(), $"motion {i}");
                Assert.Throws<InvalidOperationException>(() => _ = handles[i].TotalDuration, $"motion {i} after the next tick");
            }
            Assert.IsTrue(other.IsActive());
        }

        // The last write of a tween resets the world, creates as many tweens as there were (one of them
        // takes the same slot) and throws. Ending the first tween must not cancel any new one.
        [Test]
        public void LastWriteThatResetsTheWorldLeavesTheNewTween([Values(0, 1)] int kind, [Values(3, 40)] int count)
        {
            var handler = MotionDispatcher.GetUnhandledExceptionHandler();
            int errors = 0;
            MotionDispatcher.RegisterUnhandledExceptionHandler(_ => errors++);
            // The debugger observes every tween, which keeps pages from ending them on their own.
            bool tracked = MotionDebugger.Enabled;
            MotionDebugger.Enabled = false;
            var world = new MotionWorld();
            try
            {
                var fresh = new MotionHandle[count];
                bool reset = false;
                MotionHandle Make(float duration, Cell cell, bool first) => kind == 0
                    ? MMotion.Create(0f, 1f, duration).WithScheduler(world).WithCancelOnError(true).Bind(cell, (v, c) =>
                    {
                        c.Value = v;
                        if (first && v == 1f && !reset) Last();
                    })
                    : MMotion.Create(Vector3.zero, Vector3.one, duration).WithScheduler(world).WithCancelOnError(true).Bind(cell, (v, c) =>
                    {
                        c.V = v;
                        if (first && v == Vector3.one && !reset) Last();
                    });
                void Last()
                {
                    reset = true;
                    world.ResetWithoutCallbacks();
                    for (int i = 0; i < count; i++) fresh[i] = Make(1f, new Cell(), false);
                    throw new InvalidOperationException("last write");
                }
                // The first tween ends in the third tick, when a page holds it.
                for (int i = 0; i < count; i++) Make(i == 0 ? .25f : 1f, new Cell(), i == 0);
                for (int t = 0; t < 3; t++) world.Tick(.1);
                Assert.IsTrue(reset);
                Assert.AreEqual(1, errors);
                for (int i = 0; i < count; i++) Assert.IsTrue(fresh[i].IsActive(), $"tween {i} created in the last write was ended");
                world.Tick(.1);
                for (int i = 0; i < count; i++) Assert.IsTrue(fresh[i].IsActive(), $"tween {i}");
            }
            finally
            {
                MotionDispatcher.RegisterUnhandledExceptionHandler(handler);
                MotionDebugger.Enabled = tracked;
                world.Dispose();
            }
        }

        // Runs the same looping tweens in one world (pages) and in worlds of four (one at a time) and
        // compares what each tween's setter and loop callback saw.
        static List<string> LoopsAgree(int kind, Func<MotionWorld, Cell, int, MotionHandle[], MotionHandle> make, int count = 40, int ticks = 40)
        {
            var big = new MotionWorld();
            var small = new MotionWorld[count / 4];
            for (int i = 0; i < small.Length; i++) small[i] = new MotionWorld();
            var a = new Cell[count];
            var b = new Cell[count];
            var ha = new MotionHandle[count];
            var hb = new MotionHandle[count];
            var failures = new List<string>();
            try
            {
                for (int i = 0; i < count; i++)
                {
                    a[i] = new Cell();
                    b[i] = new Cell();
                    ha[i] = make(big, a[i], i, ha);
                    hb[i] = make(small[i / 4], b[i], i, hb);
                }
                for (int tick = 0; tick < ticks && failures.Count < 6; tick++)
                {
                    big.Tick(1d / 30);
                    foreach (var world in small) world.Tick(1d / 30);
                    for (int i = 0; i < count && failures.Count < 6; i++)
                    {
                        if (a[i].Writes != b[i].Writes || a[i].LoopCalls != b[i].LoopCalls || string.Join(",", a[i].LoopArgs) != string.Join(",", b[i].LoopArgs))
                            failures.Add($"tick {tick} index {i}: writes {a[i].Writes}, loops [{string.Join(",", a[i].LoopArgs)}] expected {b[i].Writes}, [{string.Join(",", b[i].LoopArgs)}]");
                        if (ha[i].IsActive() != hb[i].IsActive())
                            failures.Add($"tick {tick} index {i}: active {ha[i].IsActive()} expected {hb[i].IsActive()}");
                    }
                }
            }
            finally
            {
                big.Dispose();
                foreach (var world in small) world.Dispose();
            }
            return failures;
        }

        // Every write throws, also the ones at loop boundaries: the loop callback still runs unless the
        // error cancelled the tween, on a page as for a tween advanced on its own.
        [Test]
        public void LoopCallbacksAfterThrowingWrites([Values(0, 1)] int kind, [Values(false, true)] bool cancelOnError)
        {
            var handler = MotionDispatcher.GetUnhandledExceptionHandler();
            MotionDispatcher.RegisterUnhandledExceptionHandler(_ => { });
            List<string> failures;
            try
            {
                failures = LoopsAgree(kind, (world, cell, i, handles) =>
                {
                    float duration = .1f + i % 5 * .03f;
                    if (kind == 0)
                        return MMotion.Create(0f, 1f, duration).WithScheduler(world).WithLoops(-1).WithCancelOnError(cancelOnError).WithImmediateBind(false)
                            .WithOnLoopComplete(n => { cell.LoopCalls++; cell.LoopArgs.Add(n); })
                            .Bind(cell, (v, c) => { c.Value = v; c.Writes++; throw new InvalidOperationException("write"); });
                    return MMotion.Create(Vector3.zero, Vector3.one, duration).WithScheduler(world).WithLoops(-1).WithCancelOnError(cancelOnError).WithImmediateBind(false)
                        .WithOnLoopComplete(n => { cell.LoopCalls++; cell.LoopArgs.Add(n); })
                        .Bind(cell, (v, c) => { c.V = v; c.Writes++; throw new InvalidOperationException("write"); });
                });
            }
            finally { MotionDispatcher.RegisterUnhandledExceptionHandler(handler); }
            if (failures.Count > 0) Assert.Fail(string.Join("\n", failures));
        }

        // At its first loop boundary a tween's setter seeks the tween back into its first loop. The loop
        // callback gets the count the tween has after the write, on a page as on its own.
        [Test]
        public void LoopCallbackAfterASelfSeek([Values(0, 1)] int kind)
        {
            var failures = LoopsAgree(kind, (world, cell, i, handles) =>
            {
                float duration = .2f + i % 5 * .05f;
                void Seen(float x, Cell c)
                {
                    c.Writes++;
                    // A restarted loop shows a smaller value than the last write.
                    if (x < c.Value && !c.Seeked)
                    {
                        c.Seeked = true;
                        handles[i].Time = .01;
                    }
                    c.Value = x;
                }
                if (kind == 0)
                    return MMotion.Create(0f, 1f, duration).WithScheduler(world).WithLoops(-1)
                        .WithOnLoopComplete(n => { cell.LoopCalls++; cell.LoopArgs.Add(n); })
                        .Bind(cell, (v, c) => Seen(v, c));
                return MMotion.Create(Vector3.zero, Vector3.one, duration).WithScheduler(world).WithLoops(-1)
                    .WithOnLoopComplete(n => { cell.LoopCalls++; cell.LoopArgs.Add(n); })
                    .Bind(cell, (v, c) => Seen(v.x, c));
            });
            if (failures.Count > 0) Assert.Fail(string.Join("\n", failures));
        }

        // The first tween's setter seeks the last tween, created in the same tick and not reached yet, and
        // then puts it in a sequence. The seek started it, so the sequence must refuse it, on a page (40 in
        // a world) as with Tick advancing the tweens one at a time (3 in a world).
        [Test]
        public void SequenceRefusesATweenStartedByASeek([Values(3, 40)] int count)
        {
            var world = new MotionWorld();
            var handles = new MotionHandle[count];
            Exception error = null;
            bool appended = false;
            for (int i = 0; i < count; i++)
            {
                int index = i;
                var cell = new Cell();
                handles[i] = MMotion.Create(Vector3.zero, Vector3.one, .5f + i % 5 * .1f).WithScheduler(world).WithImmediateBind(false)
                    .Bind(cell, (v, c) =>
                    {
                        c.V = v;
                        if (index != 0 || appended) return;
                        appended = true;
                        handles[count - 1].Time = .1;
                        try { MSequence.Create(world).Append(handles[count - 1]).Run(); }
                        catch (Exception e) { error = e; }
                    });
            }
            world.Tick(1d / 30);
            Assert.IsTrue(appended);
            Assert.IsInstanceOf<ArgumentException>(error, "a sequence took a tween that a seek had started");
        }

        // A world that ran its pages on the workers and then shrinks lets go of the arrays it kept pinned.
        [Test]
        public void PinsAreLetGoWhenWorkersStop()
        {
            if (Unity.Jobs.LowLevel.Unsafe.JobsUtility.JobWorkerCount <= 0) Assert.Ignore("No job workers.");
            var world = new MotionWorld();
            const int count = 20000;
            var handles = new MotionHandle[count];
            for (int i = 0; i < count; i++)
                handles[i] = MMotion.Create(0f, 1f, 1f + i % 7 * .1f).WithScheduler(world).WithDelay(i % 3 * .01f)
                    .Bind(new Cell(), static (v, c) => c.Value = v);
            for (int t = 0; t < 4; t++) world.Tick(1d / 60);
            Assert.IsNotNull(world.Precomputed, "the workers never ran");
            Assert.Greater(world.Precomputed.HeldCount, 0, "no arrays kept pinned");
            for (int i = 10; i < count; i++) handles[i].Cancel();
            for (int t = 0; t < 3; t++) world.Tick(1d / 60);
            Assert.AreEqual(0, world.Precomputed.HeldCount, "pinned while 10 tweens play");
            for (int i = 0; i < 10; i++) handles[i].Cancel();
            for (int t = 0; t < 3; t++) world.Tick(1d / 60);
            Assert.AreEqual(0, world.Precomputed.HeldCount, "pinned in an empty world");
        }

        sealed class Box
        {
            public Cell Cell;
        }

        static WeakReference[] Bind(MotionWorld world, MotionHandle[] handles, Cell[] cells, int count)
        {
            var targets = new WeakReference[count];
            for (int i = 0; i < count; i++)
            {
                var cell = cells[i] = new Cell { Handles = handles };
                var box = new Box { Cell = cell };
                targets[i] = new WeakReference(box);
                var builder = MMotion.Create(Vector3.zero, new Vector3(1f, -2f, 3f + i), .2f + i % 7 * .1f)
                    .WithScheduler(world).WithEase(Eases[i % Eases.Length]);
                if (i % 3 == 0) builder = builder.WithOnComplete(() => cell.Completed++);
                handles[i] = builder.Bind(box, static (v, b) => b.Cell.V = v);
            }
            return targets;
        }

        // Value pages sampled ahead on the job workers.
        [Test]
        public void PrecomputedValuePagesMatchWorldsOfThree([Values(1, 2)] int kind, [Range(0, 13)] int profile)
        {
            int min = PagePrecompute.MinBindings, tuned = PagePrecompute.MaxTuned;
            long taken = PagePrecompute.Taken;
            PagePrecompute.MinBindings = PagePrecompute.MaxTuned = 1;
            try { ValuePagesMatchWorldsOfThree(kind, profile); }
            finally
            {
                PagePrecompute.MinBindings = min;
                PagePrecompute.MaxTuned = tuned;
            }
            long used = PagePrecompute.Taken - taken;
            TestContext.WriteLine($"kind {kind} profile {profile}: {used} page runs used precomputed samples");
            if (profile == 0) Assert.Greater(used, 0, "no value page took the workers' samples");
        }

        // Ticks nominally on loop ends: the world clock is at 0.09 when the tweens (two or three loops of
        // 0.75 s) are created, then advances by 0.75 three times. In doubles the second tick lands one
        // representable value short of the end. A tick that advanced a tween by seeking it wrote its
        // start back as time minus the clock, which moved it by a rounding error: worlds advanced one at
        // a time (fewer than MotionPage.MinSmall) and worlds on pages (a page sharing one clock, or a
        // timeline page) disagreed on the tick the tween completed and on the value written. Every size
        // must match a world of one.
        [Test]
        public void TicksOnLoopEndsMatchAWorldOfOne([Values(0, 1)] int kind, [Values(2, 3)] int loops)
        {
            bool tracked = MotionDebugger.Enabled;
            MotionDebugger.Enabled = false;
            try
            {
                string reference = null;
                foreach (int size in new[] { 1, MotionPage.MinSmall - 1, MotionPage.MinSmall, 8 })
                {
#if MEATMOTION_PAGE_STATS
                    long individual = PageStats.Individual;
#endif
                    string run = LoopEndRun(kind, loops, size);
#if MEATMOTION_PAGE_STATS
                    // Both paths must still be taken, or the comparison proves nothing.
                    long taken = PageStats.Individual - individual;
                    if (size < MotionPage.MinSmall) Assert.That(taken, Is.GreaterThan(0), $"a world of {size} did not go one at a time");
                    else Assert.That(taken, Is.EqualTo(0), $"a world of {size} went one at a time instead of on a page");
#endif
                    if (reference == null) reference = run;
                    else Assert.AreEqual(reference, run, $"a world of {size} against a world of one");
                }
            }
            finally { MotionDebugger.Enabled = tracked; }
        }

        static string LoopEndRun(int kind, int loops, int size)
        {
            using var world = new MotionWorld(16);
            world.Tick(.09);
            var cells = new Cell[size];
            for (int i = 0; i < size; i++)
            {
                var cell = cells[i] = new Cell();
                if (kind == 0)
                    MMotion.Create(0f, 1f, .75f).WithScheduler(world).WithLoops(loops)
                        .WithOnComplete(() => cell.Completed++).Bind(cell, static (v, c) => c.Value = v);
                else
                    MMotion.Create(Vector3.zero, Vector3.one, .75f).WithScheduler(world).WithLoops(loops)
                        .WithOnComplete(() => cell.Completed++).Bind(cell, static (v, c) => c.Value = v.x);
            }
            var log = new System.Text.StringBuilder();
            for (int tick = 0; tick < 3; tick++)
            {
                world.Tick(.75);
                // The first cell stands for all of them: each must agree with it within the world.
                for (int i = 1; i < size; i++)
                    Assert.That(cells[i].Value == cells[0].Value && cells[i].Completed == cells[0].Completed,
                        $"a world of {size}: cell {i} differs from cell 0 after tick {tick}");
                log.Append(tick).Append(':').Append(cells[0].Value.ToString("R")).Append('/').Append(cells[0].Completed).Append(' ');
            }
            return log.ToString();
        }
    }
}
