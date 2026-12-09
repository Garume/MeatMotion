using System;
using LitMotion;
using LitMotion.Adapters;
using LitMotion.Extensions;
using UnityEngine;

namespace Audit
{
    public sealed class LitLib : Lib
    {
        static readonly Action<float, Target> Set = (v, t) => t.Value = v;
        static readonly Ease[] Eases = { Ease.Linear, Ease.OutQuad, Ease.InOutCubic, Ease.OutBack, Ease.OutElastic, Ease.InOutSine };
        ManualMotionDispatcher dispatcher;
        MotionHandle[] handles = new MotionHandle[0];
        Action<MotionBuilder<double, NoOptions, DoubleMotionAdapter>> sequenceSettings;

        public override string Name => "lit";

        public override void Init(int capacity)
        {
            if (dispatcher == null)
            {
                dispatcher = new ManualMotionDispatcher();
                var scheduler = Sched;
                sequenceSettings = b => b.WithLoops(-1).WithScheduler(scheduler);
            }
            if (handles.Length < capacity) handles = new MotionHandle[capacity];
        }

        // The manual dispatcher, or with AUDIT_LOOP the default player-loop scheduler.
        IMotionScheduler Sched => Loop ? MotionScheduler.Update : dispatcher.Scheduler;

        public override void Update(double dt)
        {
            if (!Loop) dispatcher.Update(dt);
        }

        // Cancels everything and sets the clock back to 0, so every workload starts at the same time.
        public override void Reset()
        {
            if (!Loop) { dispatcher.Reset(); return; }
            // The player loop's clock cannot be set back: cancel what is left.
            foreach (var h in handles) h.TryCancel();
        }

        public override void FloatEx(int slot, Target target, float duration, int ease, float delay, bool yoyo, int flags, Action done)
        {
            var b = LMotion.Create(0f, 1f, duration).WithEase(Eases[ease]).WithScheduler(Sched);
            if (delay > 0) b = b.WithDelay(delay);
            if (yoyo) b = b.WithLoops(-1, LoopType.Yoyo);
            if ((flags & 1) != 0) b = b.WithOnComplete(done);
            if ((flags & 4) != 0) b = b.WithOnLoopComplete(_ => done());
            var h = (flags & 2) != 0 ? b.Bind(v => target.Value = v) : b.Bind(target, Set);
            if ((flags & 8) != 0) h.GetAwaiter().UnsafeOnCompleted(done);
            handles[slot] = h;
        }

        public override void Float(int slot, Target target, float duration, int ease, float delay, bool yoyo)
        {
            var b = LMotion.Create(0f, 1f, duration).WithEase(Eases[ease]).WithScheduler(Sched);
            if (delay > 0) b = b.WithDelay(delay);
            if (yoyo) b = b.WithLoops(-1, LoopType.Yoyo);
            handles[slot] = b.Bind(target, Set);
        }

        public override void Vector(int slot, Transform target, float duration)
        {
            handles[slot] = LMotion.Create(Vector3.zero, Vector3.one, duration).WithScheduler(Sched).BindToPosition(target);
        }

        public override void BuildVec3(float duration, int ease, float delay, bool yoyo)
        {
            var b = LMotion.Create(Vector3.zero, Vector3.one, duration).WithEase(Eases[ease]).WithScheduler(Sched);
            if (delay > 0) b = b.WithDelay(delay);
            if (yoyo) b = b.WithLoops(-1, LoopType.Yoyo);
            b.Dispose();
        }

        public override void Reserve(int kind, int capacity)
        {
            if (kind == 0) dispatcher.EnsureStorageCapacity<Vector3, NoOptions, Vector3MotionAdapter>(capacity);
            else dispatcher.EnsureStorageCapacity<Color, NoOptions, ColorMotionAdapter>(capacity);
        }

        static readonly Action<Vector3, VTarget> SetV = (v, t) => t.V = v;
        static readonly Action<Color, VTarget> SetC = (v, t) => t.C = v;

        public override void Vec3(int slot, VTarget target, float duration, int ease, float delay, bool yoyo)
        {
            var b = LMotion.Create(Vector3.zero, Vector3.one, duration).WithEase(Eases[ease]).WithScheduler(Sched);
            if (delay > 0) b = b.WithDelay(delay);
            if (yoyo) b = b.WithLoops(-1, LoopType.Yoyo);
            handles[slot] = b.Bind(target, SetV);
        }

        public override void Col(int slot, VTarget target, float duration, int ease, float delay, bool yoyo)
        {
            var b = LMotion.Create(Color.black, Color.white, duration).WithEase(Eases[ease]).WithScheduler(Sched);
            if (delay > 0) b = b.WithDelay(delay);
            if (yoyo) b = b.WithLoops(-1, LoopType.Yoyo);
            handles[slot] = b.Bind(target, SetC);
        }

        public override void Pos(int slot, Transform target, float duration, int ease, float delay, bool yoyo)
        {
            var b = LMotion.Create(Vector3.zero, Vector3.one, duration).WithEase(Eases[ease]).WithScheduler(Sched);
            if (delay > 0) b = b.WithDelay(delay);
            if (yoyo) b = b.WithLoops(-1, LoopType.Yoyo);
            handles[slot] = b.BindToPosition(target);
        }

        public override void Sequence(int slot, Target[] targets, int offset, int children, float childDuration)
        {
            var s = LSequence.Create();
            for (int c = 0; c < children; c++)
                s = s.Append(LMotion.Create(0f, 1f, childDuration).WithEase(Eases[c % Eases.Length]).WithScheduler(Sched).Bind(targets[offset + c], Set));
            handles[slot] = s.Run(sequenceSettings);
        }

        public override void Seek(int slot, double time)
        {
            var h = handles[slot];
            h.Time = time;
        }

        public override void Speed(int slot, float speed) => handles[slot].PlaybackSpeed = speed;

        public override void Cancel(int slot) => handles[slot].TryCancel();

        // AUDIT_SCHEDPROBE: creation through a ManualMotionDispatcher (what the workloads use; every
        // creation looks its runner up in a Dictionary<Type,...>) against MotionScheduler.Update (a
        // static generic cache). Returns the Stopwatch ticks for creating targets.Length float or Color
        // motions, then cancels them. The dispatcher is the workloads' own.
        public long SchedCreate(bool manual, bool color, Target[] targets, VTarget[] vtargets)
        {
            int n = targets.Length;
            var scheduler = manual ? dispatcher.Scheduler : MotionScheduler.Update;
            long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
            if (color) for (int i = 0; i < n; i++) handles[i] = LMotion.Create(Color.black, Color.white, 10f).WithEase(Ease.OutQuad).WithScheduler(scheduler).Bind(vtargets[i], SetC);
            else for (int i = 0; i < n; i++) handles[i] = LMotion.Create(0f, 1f, 10f).WithEase(Ease.OutQuad).WithScheduler(scheduler).Bind(targets[i], Set);
            long t1 = System.Diagnostics.Stopwatch.GetTimestamp();
            for (int i = 0; i < n; i++) handles[i].TryCancel();
            if (manual) dispatcher.Update(0);
            return t1 - t0;
        }
    }
}
