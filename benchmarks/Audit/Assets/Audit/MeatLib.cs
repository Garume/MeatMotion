using System;
using MeatMotion;
using MeatMotion.Adapters;
using MeatMotion.Extensions;
using Unity.Collections.LowLevel.Unsafe;
using UnityEngine;

namespace Audit
{
    // What a source generator would write for Target.Value (plan 3, Binding): a page calls WriteAll once
    // for a run of bindings instead of one delegate call each. Only used by the "meatw" variant.
#if AUDIT_WRITER
    public sealed class TargetWriter : FloatWriter
    {
        public static readonly TargetWriter Instance = new TargetWriter();
        public override void Write(float value, object target) => UnsafeUtility.As<object, Target>(ref target).Value = value;
        public override void WriteAll(object[] targets, int targetStart, float[] values, int valueStart, int count)
        {
            for (int k = 0; k < count; k++)
                UnsafeUtility.As<object, Target>(ref targets[targetStart + k]).Value = values[valueStart + k];
        }
        public override void WriteAll(object[] targets, int targetStart, float value, int count)
        {
            for (int k = 0; k < count; k++)
                UnsafeUtility.As<object, Target>(ref targets[targetStart + k]).Value = value;
        }
    }
#endif

    public sealed class MeatLib : Lib
    {
        static readonly Action<float, Target> Set = (v, t) => t.Value = v;
        readonly bool writer;
        public MeatLib(bool writer = false) { this.writer = writer; }
        static readonly Ease[] Eases = { Ease.Linear, Ease.OutQuad, Ease.InOutCubic, Ease.OutBack, Ease.OutElastic, Ease.InOutSine };
        ManualMotionDispatcher dispatcher;
        MotionHandle[] handles = new MotionHandle[0];
        Action<MotionBuilder<double, NoOptions, DoubleMotionAdapter>> sequenceSettings;

        public override string Name => writer ? "meatw" : "meat";

        public override void Init(int capacity)
        {
            if (dispatcher == null)
            {
                dispatcher = new ManualMotionDispatcher();
                var scheduler = dispatcher.Scheduler;
                if (Loop) sequenceSettings = b => b.WithLoops(-1);
                else sequenceSettings = b => b.WithLoops(-1).WithScheduler(scheduler);
            }
            if (handles.Length < capacity) handles = new MotionHandle[capacity];
        }

        // The manual dispatcher. With AUDIT_LOOP no scheduler is set, so each library takes the path of
        // its default scheduler (MotionScheduler.Update), as user code that sets none does.
        IMotionScheduler Sched => dispatcher.Scheduler;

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

        public override void FloatEx(int slot, Target target, float duration, int ease, float delay, bool yoyo, int flags, Callbacks cb)
        {
            var b = MMotion.Create(0f, 1f, duration).WithEase(Eases[ease]);
            if (!Loop) b = b.WithScheduler(Sched);
            if (delay > 0) b = b.WithDelay(delay);
            if (yoyo) b = b.WithLoops(-1, LoopType.Yoyo);
            if ((flags & 1) != 0) b = b.WithOnComplete(cb.OnComplete);
            if ((flags & 4) != 0) b = b.WithOnLoopComplete(cb.OnLoop);
            var h = (flags & 2) != 0 ? b.Bind(Closure(target)) : b.Bind(target, Set);
            if ((flags & 8) != 0) h.GetAwaiter().UnsafeOnCompleted(cb.OnContinue);
            if ((flags & 16) != 0) Await(h, cb);
            handles[slot] = h;
        }

        // Kept out of FloatEx: a lambda there that captures a parameter makes C# allocate its closure on
        // every call, whether or not the flag uses it.
        static Action<float> Closure(Target target) => v => target.Value = v;

        // An await in an async method, as user code writes it (the method's state machine is allocated by
        // the compiler's builder in both libraries).
        static async void Await(MotionHandle handle, Callbacks cb)
        {
            await handle;
            cb.Continued++;
        }

        public override void Float(int slot, Target target, float duration, int ease, float delay, bool yoyo)
        {
            var b = MMotion.Create(0f, 1f, duration).WithEase(Eases[ease]);
            if (!Loop) b = b.WithScheduler(Sched);
            if (delay > 0) b = b.WithDelay(delay);
            if (yoyo) b = b.WithLoops(-1, LoopType.Yoyo);
#if AUDIT_WRITER
            if (writer) { handles[slot] = b.Bind(target, TargetWriter.Instance); return; }
#endif
            handles[slot] = b.Bind(target, Set);
        }

        public override void Vector(int slot, Transform target, float duration)
        {
            var b = MMotion.Create(From3, To3, duration);
            if (!Loop) b = b.WithScheduler(Sched);
            handles[slot] = b.BindToPosition(target);
        }

        public override void BuildVec3(float duration, int ease, float delay, bool yoyo)
        {
            var b = MMotion.Create(From3, To3, duration).WithEase(Eases[ease]);
            if (!Loop) b = b.WithScheduler(Sched);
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
            var b = MMotion.Create(From3, To3, duration).WithEase(Eases[ease]);
            if (!Loop) b = b.WithScheduler(Sched);
            if (delay > 0) b = b.WithDelay(delay);
            if (yoyo) b = b.WithLoops(-1, LoopType.Yoyo);
            handles[slot] = b.Bind(target, SetV);
        }

        public override void Col(int slot, VTarget target, float duration, int ease, float delay, bool yoyo)
        {
            var b = MMotion.Create(FromC, ToC, duration).WithEase(Eases[ease]);
            if (!Loop) b = b.WithScheduler(Sched);
            if (delay > 0) b = b.WithDelay(delay);
            if (yoyo) b = b.WithLoops(-1, LoopType.Yoyo);
            handles[slot] = b.Bind(target, SetC);
        }

        public override void Pos(int slot, Transform target, float duration, int ease, float delay, bool yoyo)
        {
            var b = MMotion.Create(From3, To3, duration).WithEase(Eases[ease]);
            if (!Loop) b = b.WithScheduler(Sched);
            if (delay > 0) b = b.WithDelay(delay);
            if (yoyo) b = b.WithLoops(-1, LoopType.Yoyo);
            handles[slot] = b.BindToPosition(target);
        }

        public override void Sequence(int slot, Target[] targets, int offset, int children, float childDuration)
        {
            var s = LSequence.Create();
            for (int c = 0; c < children; c++)
            {
                var child = MMotion.Create(0f, 1f, childDuration).WithEase(Eases[c % Eases.Length]);
                if (!Loop) child = child.WithScheduler(Sched);
#if AUDIT_WRITER
                if (writer) { s = s.Append(child.Bind(targets[offset + c], TargetWriter.Instance)); continue; }
#endif
                s = s.Append(child.Bind(targets[offset + c], Set));
            }
            handles[slot] = s.Run(sequenceSettings);
        }

        public override void Seek(int slot, double time) => handles[slot].Time = time;

        public override void Speed(int slot, float speed) => handles[slot].PlaybackSpeed = speed;

        public override void Cancel(int slot) => handles[slot].TryCancel();
    }
}
