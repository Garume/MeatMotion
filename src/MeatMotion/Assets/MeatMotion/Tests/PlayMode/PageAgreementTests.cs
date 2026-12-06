using System;
using System.Collections.Generic;
using MeatMotion;
using NUnit.Framework;

namespace MeatMotion.Tests.PlayMode
{
    // One world runs every motion, so float pages form. The same motions also run in worlds of six,
    // which are too small for pages and advance one binding at a time. Both must agree after every tick.
#if UNITY_6000_7_OR_NEWER
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup] // Immutable.
#endif
    public sealed class PageAgreementTests
    {
        const int Count = 1500, Group = 6, Ticks = 150, SeedsPerProfile = 12;

        sealed class Cell
        {
            public float Value;
            public int Writes, Completed, Cancelled, LoopCalls;
            public MotionHandle[] Handles;
            public int Victim = -1;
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
        static readonly Easing[] Eases = { Easing.Linear, Easing.OutQuad, Easing.InOutSine, Easing.OutBack, Easing.InExpo };

        struct Plan
        {
            public int Start;
            public float From, To, Duration, Delay;
            public Easing Ease;
            public int Loops;
            public LoopType LoopType;
            public DelayType DelayType;
            public bool SkipDelay, SetterB, OnComplete, OnLoop, OnCancel, Immediate;
            public int Victim;
        }

        static MotionHandle Create(in Plan plan, MotionWorld world, Cell cell)
        {
            var builder = MMotion.Create(plan.From, plan.To, plan.Duration).WithScheduler(world).WithEase(plan.Ease)
                .WithImmediateBind(plan.Immediate);
            if (plan.Delay > 0) builder = builder.WithDelay(plan.Delay, plan.DelayType, plan.SkipDelay);
            if (plan.Loops != 1) builder = builder.WithLoops(plan.Loops, plan.LoopType);
            if (plan.OnComplete) builder = builder.WithOnComplete(() => cell.Completed++);
            if (plan.OnLoop) builder = builder.WithOnLoopComplete(n => cell.LoopCalls += n + 1);
            if (plan.OnCancel) builder = builder.WithOnCancel(() => cell.Cancelled++);
            return builder.Bind(cell, plan.SetterB ? SetB : SetA);
        }

        // Profiles: 0 same start, shared endpoints and duration. 1 the same with a shared delay and loops.
        // 2 as 1 with starts spread over 50 ticks. 3 everything random. 4 random without timelines.
        // 5 three start ticks. 6 and 7 end in the order they started, which vacates whole pages.
        // 8 one pass after a random delay. 9 random timelines without loop callbacks.
        // 10 same start and endpoints with random durations, so bindings end one by one.
        static Plan[] MakePlans(Random random, int profile)
        {
            var plans = new Plan[Count];
            float sharedDuration = .2f + (float)random.NextDouble();
            float sharedDelay = profile == 1 || profile == 2 ? .1f : 0f;
            int sharedLoops = profile == 1 || profile == 2 ? (random.Next(2) == 0 ? -1 : 3) : 1;
            var sharedLoopType = (LoopType)random.Next(4);
            bool sharedSkip = random.Next(2) == 0;
            for (int i = 0; i < Count; i++)
            {
                ref var plan = ref plans[i];
                bool uniform = profile <= 2 || profile == 6 || profile == 7;
                plan.Start = profile <= 1 || profile == 10 ? 0 : profile == 5 ? random.Next(3) * 20 : profile == 6 || profile == 7 ? i * 100 / Count : i * 50 / Count;
                plan.From = uniform || profile == 10 ? 0f : (float)random.NextDouble() * 10 - 5;
                plan.To = uniform || profile == 10 ? 10f : (float)random.NextDouble() * 10 + 5;
                plan.Duration = profile == 6 ? .5f : profile == 7 ? .3f + .2f * (i / 256 * 7 % 3) :
                    uniform ? sharedDuration : .05f + (float)random.NextDouble() * 1.5f;
                plan.Ease = uniform || profile == 10 ? Easing.OutQuad : Eases[random.Next(Eases.Length)];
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
                else if (profile != 4 && profile != 10 && random.Next(3) != 0)
                {
                    plan.Delay = random.Next(2) == 0 ? 0f : (float)random.NextDouble() * .3f;
                    plan.DelayType = (DelayType)random.Next(2);
                    plan.SkipDelay = random.Next(2) == 0;
                    plan.Loops = random.Next(4) switch { 0 => 1, 1 => 2, 2 => 3, _ => -1 };
                    plan.LoopType = (LoopType)random.Next(4);
                }
                plan.SetterB = profile >= 3 && profile != 10 && random.Next(2) == 0;
                plan.OnComplete = random.Next(4) == 0;
                // A loop callback keeps its page off the kernels, so profiles 8 and 9 have none.
                plan.OnLoop = profile >= 3 && profile < 8 && random.Next(25) == 0;
                plan.OnCancel = random.Next(10) == 0;
                plan.Victim = random.Next(60) == 0 ? random.Next(Count) : -1;
            }
            return plans;
        }

        static void Scenario(int seed, int profile, List<string> failures)
        {
            var random = new Random(seed);
            var plans = MakePlans(random, profile);
            var big = new MotionWorld();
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
                        a[i] = new Cell { Handles = ha, Victim = plans[i].Victim, Threshold = (plans[i].From + plans[i].To) * .5f };
                        b[i] = new Cell { Handles = hb, Victim = plans[i].Victim, Threshold = a[i].Threshold };
                        ha[i] = Create(plans[i], big, a[i]);
                        hb[i] = Create(plans[i], small[i / Group], b[i]);
                    }
                    int actions = random.Next(6);
                    for (int n = 0; n < actions && created > 0; n++)
                    {
                        int i = random.Next(created);
                        bool active = ha[i].IsActive();
                        if (active != hb[i].IsActive()) { Fail(tick, i, "active state differs before an action"); continue; }
                        if (!active) continue;
                        switch (random.Next(5))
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
                                float speed = random.Next(3) * .75f;
                                ha[i].PlaybackSpeed = speed; hb[i].PlaybackSpeed = speed;
                                break;
                            default:
                                ha[i].PlaybackSpeed = 1f; hb[i].PlaybackSpeed = 1f;
                                break;
                        }
                    }
                    double dt = random.Next(12) switch { 0 => 0, 1 => .21, 2 => 1d / 600, _ => 1d / 60 };
                    big.Tick(dt);
                    foreach (var world in small) world.Tick(dt);
                    for (int i = 0; i < created; i++)
                    {
                        float x = a[i].Value, y = b[i].Value;
                        if (!(Math.Abs(x - y) <= 1e-4f * Math.Max(1f, Math.Abs(y))))
                            Fail(tick, i, FormattableString.Invariant($"value {x:R} expected {y:R}"));
                        if (a[i].Writes != b[i].Writes) Fail(tick, i, $"writes {a[i].Writes} expected {b[i].Writes}");
                        if (a[i].Completed != b[i].Completed) Fail(tick, i, $"completions {a[i].Completed} expected {b[i].Completed}");
                        if (a[i].Cancelled != b[i].Cancelled) Fail(tick, i, $"cancellations {a[i].Cancelled} expected {b[i].Cancelled}");
                        if (a[i].LoopCalls != b[i].LoopCalls) Fail(tick, i, $"loop callbacks {a[i].LoopCalls} expected {b[i].LoopCalls}");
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
                big.Dispose();
                foreach (var world in small) world.Dispose();
            }
        }

        [Test]
        public void PagesMatchWorldsOfSix([Range(0, 10)] int profile)
        {
            bool tracked = MotionDebugger.Enabled;
            MotionDebugger.Enabled = false;
            try
            {
                var failures = new List<string>();
                for (int n = 0; n < SeedsPerProfile && failures.Count == 0; n++)
                    Scenario(profile == 0 ? (n + 1) * 10 : n * 10 + profile, profile, failures);
                if (failures.Count > 0) Assert.Fail(string.Join("\n", failures));
            }
            finally { MotionDebugger.Enabled = tracked; }
        }
    }
}
