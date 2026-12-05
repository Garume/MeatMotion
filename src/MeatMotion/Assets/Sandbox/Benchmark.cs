using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using LitMotion;
using ManualMotionDispatcher = LitMotion.ManualMotionDispatcher;
using LMotion = LitMotion.LMotion;
using Ease = LitMotion.Ease;
using LitMotion.Extensions;
using MeatMotion;
using Unity.Burst;
using UnityEngine;
using Object = UnityEngine.Object;

public static class Benchmark
{
    const double Dt = 1.0 / 60;
    const int Warmup = 20, Frames = 60, Samples = 9;
    static readonly Vector3 End = new Vector3(8, -4, 2);
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Run()
    {
        var args = Environment.GetCommandLineArgs();
        int index = Array.IndexOf(args, "-meatResults");
        if (index < 0) return;
        try
        {
            var directory = args[index + 1];
            Directory.CreateDirectory(directory);
            if (!BurstCompiler.IsEnabled) throw new Exception("Burst is disabled.");
            CheckSemantics();
            var rows = new List<string> { "hierarchy,count,engine,sample,us_per_tick,thread_gc_bytes" };
            var summary = new List<string> { "hierarchy,count,engine,median_us_per_tick" };
            foreach (bool siblings in new[] { false, true })
            foreach (int count in new[] { 16, 1024, 16384 })
                Compare(siblings, count, rows, summary);
            File.WriteAllLines(Path.Combine(directory, "samples.csv"), rows);
            File.WriteAllLines(Path.Combine(directory, "summary.csv"), summary);
            File.WriteAllText(Path.Combine(directory, "environment.txt"),
                $"Unity {Application.unityVersion}, Windows x64 Mono, Burst enabled, development={UnityEngine.Debug.isDebugBuild}\n" +
                $"{SystemInfo.operatingSystem}\n{SystemInfo.processorType}, {SystemInfo.processorCount} logical CPUs\n" +
                $"warmup={Warmup}, ticks/sample={Frames}, samples={Samples}, dt={Dt.ToString(Inv)}, semantic checks passed\n");
            Application.Quit(0);
        }
        catch (Exception ex)
        {
            UnityEngine.Debug.LogException(ex);
            Application.Quit(1);
        }
    }

    static void Compare(bool siblings, int count, List<string> rows, List<string> summary)
    {
        var parent = siblings ? new GameObject("parent").transform : null;
        var targets = new Transform[count];
        var dispatcher = new ManualMotionDispatcher();
        using var batch = new LocalPositionTweens(count);
        try
        {
            for (int i = 0; i < count; i++)
            {
                var tr = targets[i] = new GameObject().transform;
                if (parent) tr.SetParent(parent, false);
                float duration = 20 + i % 7;
                batch.Add(tr, End, duration);
                LMotion.Create(Vector3.zero, End, duration).WithEase(Ease.OutQuad)
                    .WithScheduler(dispatcher.Scheduler).BindToLocalPosition(tr);
            }
            Action[] tick = { () => batch.Tick(Dt), () => dispatcher.Update(Dt) };
            string[] names = { "MeatMotion", "LitMotion" };
            string layout = siblings ? "siblings" : "roots";
            var times = new[] { new List<double>(), new List<double>() };
            for (int i = 0; i < Warmup; i++) { tick[0](); tick[1](); }
            GC.Collect();
            for (int sample = 0; sample < Samples; sample++)
            for (int order = 0; order < 2; order++)
            {
                int engine = (order + sample) % 2;
                var update = tick[engine];
                long before = GC.GetAllocatedBytesForCurrentThread();
                long start = Stopwatch.GetTimestamp();
                for (int i = 0; i < Frames; i++) update();
                double us = (Stopwatch.GetTimestamp() - start) * 1e6 / (Stopwatch.Frequency * (double)Frames);
                long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
                times[engine].Add(us);
                rows.Add(FormattableString.Invariant($"{layout},{count},{names[engine]},{sample + 1},{us:F4},{bytes}"));
                for (int i = 0; i < count; i++)
                {
                    float t = (float)((Warmup + Frames * (sample + 1)) * Dt / (20 + i % 7));
                    Check(targets[i].localPosition, End * (t * (2 - t)));
                }
            }
            for (int engine = 0; engine < 2; engine++)
                summary.Add(FormattableString.Invariant($"{layout},{count},{names[engine]},{times[engine].OrderBy(x => x).ElementAt(Samples / 2):F4}"));
        }
        finally
        {
            dispatcher.Reset();
            foreach (var tr in targets) if (tr) Object.DestroyImmediate(tr.gameObject);
            if (parent) Object.DestroyImmediate(parent.gameObject);
        }
    }

    static void Check(Vector3 actual, Vector3 expected)
    {
        if (!((actual - expected).sqrMagnitude < 1e-8f))
            throw new Exception($"Expected {expected}, got {actual}.");
    }

    static void CheckSemantics()
    {
        using var batch = new LocalPositionTweens(1);
        var lost = new GameObject();
        var target = new GameObject();
        try
        {
            batch.Add(lost.transform, End, 1);
            Object.DestroyImmediate(lost);
            batch.Add(target.transform, End, 1, Easing.Linear);
            batch.Tick(0.5);
            Check(target.transform.localPosition, End * 0.5f);
            if (batch.Count != 1) throw new Exception("Destroyed target remained active.");
            batch.Tick(1);
            Check(target.transform.localPosition, End);
            if (batch.Count != 0) throw new Exception("Completed tween remained active.");
            batch.Add(target.transform, Vector3.zero, 0);
            Check(target.transform.localPosition, Vector3.zero);
        }
        finally
        {
            if (lost) Object.DestroyImmediate(lost);
            Object.DestroyImmediate(target);
        }
    }
}
