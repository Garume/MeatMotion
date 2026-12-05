using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using LitMotion;
using ManualMotionDispatcher = LitMotion.ManualMotionDispatcher;
using LMotion = LitMotion.LMotion;
using Ease = LitMotion.Ease;
using LitMotion.Extensions;
using MeatMotion;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using UnityEngine;
using UnityEngine.Jobs;

public sealed class FrameComparison : MonoBehaviour
{
    const double Dt = 1d / 60;
    const int Warmup = 30, Frames = 120;
    static readonly Vector3 End = new Vector3(8, -4, 2);

    // Fixed population experiment. Every target is alive and every tween stays in progress.
    struct Motion
    {
        public Vector3 From, To;
        public double Elapsed, Duration;
    }

    [BurstCompile(CompileSynchronously = true)]
    struct PositionJob : IJobParallelForTransform
    {
        public NativeArray<Motion> Motions;
        public void Execute(int index, TransformAccess target)
        {
            var m = Motions[index];
            m.Elapsed += Dt;
            float t = (float)(m.Elapsed / m.Duration);
            target.localPosition = Vector3.LerpUnclamped(m.From, m.To, t * (2 - t));
            Motions[index] = m;
        }
    }

    readonly List<string> rows = new List<string> { "layout,count,engine,repeat,frame,tick_us,frame_interval_us" };
    readonly double[] ticks = new double[Frames], intervals = new double[Frames];
    string output;
    Transform[] targets;
    GameObject parent;
    TransformAccessArray access;
    NativeArray<Motion> motion;
    LocalPositionTweens batch;
    ManualMotionDispatcher dispatcher;
    Action tick;
    int scenario, step;
    long previous;
    int Repeat => scenario / 18;
    int Engine => (scenario % 3 + Repeat) % 3;
    int Count => new[] {16, 1024, 16384}[(scenario / 3) % 3];
    bool Siblings => (scenario / 9) % 2 == 1;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        var args = Environment.GetCommandLineArgs();
        int i = Array.IndexOf(args, "-meatFrames");
        string path = i >= 0 ? args[i + 1] : null;
#if UNITY_EDITOR
        if (path == null)
        {
            path = UnityEditor.SessionState.GetString("MeatMotion.FrameOutput", "");
            UnityEditor.SessionState.EraseString("MeatMotion.FrameOutput");
        }
#endif
        if (string.IsNullOrEmpty(path)) return;
        var runner = new GameObject("Frame benchmark").AddComponent<FrameComparison>();
        runner.output = path;
        QualitySettings.vSyncCount = 0;
        Application.targetFrameRate = -1;
        Application.runInBackground = true;
    }

    void Prepare()
    {
        int n = Count;
        targets = new Transform[n];
        if (Siblings) parent = new GameObject("parent");
        if (Engine == 0) batch = new LocalPositionTweens(n);
        if (Engine == 1) dispatcher = new ManualMotionDispatcher();
        if (Engine == 2) motion = new NativeArray<Motion>(n, Allocator.Persistent);
        for (int i = 0; i < n; i++)
        {
            var tr = targets[i] = new GameObject().transform;
            if (parent) tr.SetParent(parent.transform, false);
            float duration = 20 + i % 7;
            if (batch != null) batch.Add(tr, End, duration);
            else if (dispatcher != null)
                LMotion.Create(Vector3.zero, End, duration).WithScheduler(dispatcher.Scheduler)
                    .WithEase(Ease.OutQuad).BindToLocalPosition(tr);
            else motion[i] = new Motion { From = tr.localPosition, To = End, Duration = duration };
        }
        if (batch != null) tick = () => batch.Tick(Dt);
        else if (dispatcher != null) tick = () => dispatcher.Update(Dt);
        else
        {
            access = new TransformAccessArray(targets);
            var job = new PositionJob { Motions = motion };
            tick = () => job.Schedule(access).Complete();
        }
        step = 0;
        previous = Stopwatch.GetTimestamp();
    }

    void Update()
    {
        try
        {
            if (tick == null) { Prepare(); return; }
            long start = Stopwatch.GetTimestamp();
            // The interval ending now belongs to the preceding tick.
            if (step > Warmup) intervals[step - Warmup - 1] = Microseconds(start - previous);
            previous = start;
            if (step < Frames + Warmup)
            {
                tick();
                long end = Stopwatch.GetTimestamp();
                if (step >= Warmup) ticks[step - Warmup] = Microseconds(end - start);
                step++;
                return;
            }

            for (int i = 0; i < targets.Length; i++)
            {
                float t = (float)(Dt * step / (20 + i % 7));
                if (!((targets[i].localPosition - End * (t * (2 - t))).sqrMagnitude < 1e-8f))
                    throw new Exception($"Incorrect position at {scenario}/{i}");
            }
            string layout = Siblings ? "siblings" : "roots";
            string engine = new[] {"MeatMotion", "LitMotion", "TransformJob"}[Engine];
            int n = targets.Length;
            for (int i = 0; i < Frames; i++)
                rows.Add(FormattableString.Invariant($"{layout},{n},{engine},{Repeat + 1},{i + 1},{ticks[i]:F3},{intervals[i]:F3}"));
            Release();
            if (++scenario == 54)
            {
                File.WriteAllLines(output, rows);
                enabled = false;
                Finish(0);
            }
        }
        catch (Exception ex)
        {
            enabled = false;
            UnityEngine.Debug.LogException(ex);
            Finish(1);
        }
    }

    static void Finish(int code)
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit(code);
#endif
    }

    static double Microseconds(long ticks) => ticks * (1e6 / Stopwatch.Frequency);

    void Release()
    {
        tick = null;
        batch?.Dispose();
        batch = null;
        dispatcher?.Reset();
        dispatcher = null;
        if (access.isCreated) access.Dispose();
        if (motion.IsCreated) motion.Dispose();
        foreach (var target in targets) Destroy(target.gameObject);
        if (parent) Destroy(parent);
        parent = null;
    }
}
