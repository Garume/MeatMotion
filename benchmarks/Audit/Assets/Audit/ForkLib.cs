using System;
using MeatMotion.Bulk;
using MeatMotion.Bulk.Adapters;
using UnityEngine;
using UnityEngine.UI;

// AUDIT_LIB=fork: LitLib on MeatMotion's bulk engine (Runtime/Bulk, a fork of LitMotion 61a1992). The text is LitLib's with the
// namespaces changed; the five binders LitLib takes from LitMotion.Extensions are ForkBinders below, copied from
// LitMotion 61a1992 (MIT), as the fork has no extensions assembly.
namespace Audit
{
    public sealed class ForkLib : Lib
    {
        static readonly Action<float, Target> Set = (v, t) => t.Value = v;
        static readonly Ease[] Eases = { Ease.Linear, Ease.OutQuad, Ease.InOutCubic, Ease.OutBack, Ease.OutElastic, Ease.InOutSine };
        ManualMotionDispatcher dispatcher;
        MotionHandle[] handles = new MotionHandle[0];

        public override string Name => "fork";

        public override void Init(int capacity)
        {
            if (dispatcher == null) dispatcher = new ManualMotionDispatcher();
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
            var b = LMotion.Create(0f, 1f, duration).WithEase(Eases[ease]);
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
            var b = LMotion.Create(0f, 1f, duration).WithEase(Eases[ease]);
            if (!Loop) b = b.WithScheduler(Sched);
            if (delay > 0) b = b.WithDelay(delay);
            if (yoyo) b = b.WithLoops(-1, LoopType.Yoyo);
            handles[slot] = b.Bind(target, Set);
        }

        public override void Vector(int slot, Transform target, float duration)
        {
            var b = LMotion.Create(From3, To3, duration);
            if (!Loop) b = b.WithScheduler(Sched);
            handles[slot] = b.BindToPosition(target);
        }

        public override void BuildVec3(float duration, int ease, float delay, bool yoyo)
        {
            var b = LMotion.Create(From3, To3, duration).WithEase(Eases[ease]);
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
            var b = LMotion.Create(From3, To3, duration).WithEase(Eases[ease]);
            if (!Loop) b = b.WithScheduler(Sched);
            if (delay > 0) b = b.WithDelay(delay);
            if (yoyo) b = b.WithLoops(-1, LoopType.Yoyo);
            handles[slot] = b.Bind(target, SetV);
        }

        public override void Col(int slot, VTarget target, float duration, int ease, float delay, bool yoyo)
        {
            var b = LMotion.Create(FromC, ToC, duration).WithEase(Eases[ease]);
            if (!Loop) b = b.WithScheduler(Sched);
            if (delay > 0) b = b.WithDelay(delay);
            if (yoyo) b = b.WithLoops(-1, LoopType.Yoyo);
            handles[slot] = b.Bind(target, SetC);
        }

        public override void Pos(int slot, Transform target, float duration, int ease, float delay, bool yoyo)
        {
            var b = LMotion.Create(From3, To3, duration).WithEase(Eases[ease]);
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
                var child = LMotion.Create(0f, 1f, childDuration).WithEase(Eases[c % Eases.Length]);
                if (!Loop) child = child.WithScheduler(Sched);
                s = s.Append(child.Bind(targets[offset + c], Set));
            }
            // LitMotion a20496a (#343) removed Run(configure): the sequence's own settings are chained.
            s = s.WithLoops(-1);
            if (!Loop) s = s.WithScheduler(Sched);
            handles[slot] = s.Run();
        }

        public override void Seek(int slot, double time)
        {
            var h = handles[slot];
            h.Time = time;
        }

        public override void Speed(int slot, float speed) => handles[slot].PlaybackSpeed = speed;

        public override void Cancel(int slot) => handles[slot].TryCancel();

        public override bool Active(int slot) => handles[slot].IsActive();

        // ---------- mix set ----------
        static readonly Ease[] MixEases = Array.ConvertAll(MixEaseNames, n => (Ease)Enum.Parse(typeof(Ease), n));
        static readonly Action<float, MixTarget> MixF = (v, t) => t.F = v;
        static readonly Action<float, MixTarget, Target> Scale = (v, t, s) => t.F = v * s.Value;
        static readonly Action<float, MixTarget, Target, Target> ScaleOffset = (v, t, s, o) => t.F = v * s.Value + o.Value;

        public override void MixState(int slot, MixTarget t, Target scale, Target offset, in MixSpec s)
        {
            var b = LMotion.Create(s.From.x, s.To.x, s.Duration).WithEase(MixEases[s.Ease]);
            if (!Loop) b = b.WithScheduler(Sched);
            if (s.Delay > 0) b = b.WithDelay(s.Delay);
            if (s.Loops != 1) b = b.WithLoops(s.Loops, (LoopType)s.LoopType);
            handles[slot] = offset == null ? b.Bind(t, scale, Scale) : b.Bind(t, scale, offset, ScaleOffset);
        }

        static readonly Action<Vector2, MixTarget> MixV2 = (v, t) => t.V2 = v;
        static readonly Action<Vector3, MixTarget> MixV3 = (v, t) => t.V3 = v;
        static readonly Action<Vector4, MixTarget> MixV4 = (v, t) => t.V4 = v;
        static readonly Action<Color, MixTarget> MixC = (v, t) => t.C = v;
        static readonly Action<Quaternion, MixTarget> MixQ = (v, t) => t.Q = v;

        // Each type written out as user code does: Create, WithEase, WithDelay when there is one, WithLoops
        // when it loops, Bind. The same text in MeatLib and LitLib.
        public override void Mix(int slot, MixTarget t, in MixSpec s)
        {
            var e = MixEases[s.Ease];
            var lt = (LoopType)s.LoopType;
            switch (s.Type)
            {
                case 0:
                {
                    var b = LMotion.Create(s.From.x, s.To.x, s.Duration).WithEase(e);
                    if (!Loop) b = b.WithScheduler(Sched);
                    if (s.Delay > 0) b = b.WithDelay(s.Delay);
                    if (s.Loops != 1) b = b.WithLoops(s.Loops, lt);
                    handles[slot] = b.Bind(t, MixF);
                    break;
                }
                case 1:
                {
                    var b = LMotion.Create((Vector2)s.From, (Vector2)s.To, s.Duration).WithEase(e);
                    if (!Loop) b = b.WithScheduler(Sched);
                    if (s.Delay > 0) b = b.WithDelay(s.Delay);
                    if (s.Loops != 1) b = b.WithLoops(s.Loops, lt);
                    handles[slot] = b.Bind(t, MixV2);
                    break;
                }
                case 2:
                {
                    var b = LMotion.Create((Vector3)s.From, (Vector3)s.To, s.Duration).WithEase(e);
                    if (!Loop) b = b.WithScheduler(Sched);
                    if (s.Delay > 0) b = b.WithDelay(s.Delay);
                    if (s.Loops != 1) b = b.WithLoops(s.Loops, lt);
                    handles[slot] = b.Bind(t, MixV3);
                    break;
                }
                case 3:
                {
                    var b = LMotion.Create(s.From, s.To, s.Duration).WithEase(e);
                    if (!Loop) b = b.WithScheduler(Sched);
                    if (s.Delay > 0) b = b.WithDelay(s.Delay);
                    if (s.Loops != 1) b = b.WithLoops(s.Loops, lt);
                    handles[slot] = b.Bind(t, MixV4);
                    break;
                }
                case 4:
                {
                    var b = LMotion.Create((Color)s.From, (Color)s.To, s.Duration).WithEase(e);
                    if (!Loop) b = b.WithScheduler(Sched);
                    if (s.Delay > 0) b = b.WithDelay(s.Delay);
                    if (s.Loops != 1) b = b.WithLoops(s.Loops, lt);
                    handles[slot] = b.Bind(t, MixC);
                    break;
                }
                default:
                {
                    var b = LMotion.Create(new Quaternion(s.From.x, s.From.y, s.From.z, s.From.w), new Quaternion(s.To.x, s.To.y, s.To.z, s.To.w), s.Duration).WithEase(e);
                    if (!Loop) b = b.WithScheduler(Sched);
                    if (s.Delay > 0) b = b.WithDelay(s.Delay);
                    if (s.Loops != 1) b = b.WithLoops(s.Loops, lt);
                    handles[slot] = b.Bind(t, MixQ);
                    break;
                }
            }
        }

        // ---------- ui set: each library's own binding extensions ----------
        public override void UiFade(int slot, CanvasGroup group, float from, float to, float duration, int ease, Action onComplete)
        {
            var b = LMotion.Create(from, to, duration).WithEase(MixEases[ease]).WithOnComplete(onComplete);
            if (!Loop) b = b.WithScheduler(Sched);
            handles[slot] = b.BindToAlpha(group);
        }

        public override void UiMove(int slot, RectTransform rect, Vector2 from, Vector2 to, float duration, int ease, float delay, Action onDone)
        {
            var b = LMotion.Create(from, to, duration).WithEase(MixEases[ease]);
            if (!Loop) b = b.WithScheduler(Sched);
            if (delay > 0) b = b.WithDelay(delay);
            var h = b.BindToAnchoredPosition(rect);
            handles[slot] = h;
            AwaitThen(h, onDone);
        }

        // As a UI script awaits a move and then starts the next (the async method's state machine is the
        // compiler's, in both libraries).
        static async void AwaitThen(MotionHandle handle, Action onDone)
        {
            await handle;
            onDone();
        }

        static readonly Color PulseFrom = new Color(1f, 1f, 1f, 1f), PulseTo = new Color(1f, .8f, .4f, .7f);
        static readonly Vector3 ScaleFrom = Vector3.one, ScaleTo = new Vector3(1.1f, 1.1f, 1f);

        public override void UiPulse(int slot, Component target, int kind, float duration, int ease, float delay)
        {
            if (kind == 0)
            {
                var b = LMotion.Create(PulseFrom, PulseTo, duration).WithEase(MixEases[ease]).WithLoops(-1, LoopType.Yoyo);
                if (!Loop) b = b.WithScheduler(Sched);
                if (delay > 0) b = b.WithDelay(delay);
                handles[slot] = b.BindToColor((Image)target);
            }
            else
            {
                var b = LMotion.Create(ScaleFrom, ScaleTo, duration).WithEase(MixEases[ease]).WithLoops(-1, LoopType.Yoyo);
                if (!Loop) b = b.WithScheduler(Sched);
                if (delay > 0) b = b.WithDelay(delay);
                handles[slot] = b.BindToLocalScale((Transform)target);
            }
        }

        static readonly Vector2 ScreenHidden = new Vector2(0f, -40f), ScreenShown = Vector2.zero;
        static readonly Vector3 ScreenSmall = new Vector3(.9f, .9f, 1f);

        public override void UiScreen(int slot, Component target, int kind, bool show, float duration, int ease)
        {
            if (kind == 0)
            {
                var b = LMotion.Create(show ? 0f : 1f, show ? 1f : 0f, duration).WithEase(MixEases[ease]);
                if (!Loop) b = b.WithScheduler(Sched);
                handles[slot] = b.BindToAlpha((CanvasGroup)target);
            }
            else if (kind == 1)
            {
                var b = LMotion.Create(show ? ScreenHidden : ScreenShown, show ? ScreenShown : ScreenHidden, duration).WithEase(MixEases[ease]);
                if (!Loop) b = b.WithScheduler(Sched);
                handles[slot] = b.BindToAnchoredPosition((RectTransform)target);
            }
            else
            {
                var b = LMotion.Create(show ? ScreenSmall : ScaleFrom, show ? ScaleFrom : ScreenSmall, duration).WithEase(MixEases[ease]);
                if (!Loop) b = b.WithScheduler(Sched);
                handles[slot] = b.BindToLocalScale((Transform)target);
            }
        }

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

namespace Audit
{
    // LitMotion.Extensions' binders as LitLib uses them (LitMotionTransformExtensions, LitMotionUGUIExtensions and
    // LitMotionRectTransformExtensions at 61a1992). Error.IsNull is internal to the fork: a plain null check here.
    static class ForkBinders
    {
        public static MotionHandle BindToPosition<TOptions, TAdapter>(this MotionBuilder<Vector3, TOptions, TAdapter> builder, Transform transform)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<Vector3, TOptions>
        {
            if (transform == null) throw new ArgumentNullException(nameof(transform));
            return builder.Bind(transform, static (x, t) => { t.position = x; });
        }

        public static MotionHandle BindToLocalScale<TOptions, TAdapter>(this MotionBuilder<Vector3, TOptions, TAdapter> builder, Transform transform)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<Vector3, TOptions>
        {
            if (transform == null) throw new ArgumentNullException(nameof(transform));
            return builder.Bind(transform, static (x, t) => { t.localScale = x; });
        }

        public static MotionHandle BindToColor<TOptions, TAdapter>(this MotionBuilder<Color, TOptions, TAdapter> builder, Graphic graphic)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<Color, TOptions>
        {
            if (graphic == null) throw new ArgumentNullException(nameof(graphic));
            return builder.Bind(graphic, static (x, target) => { target.color = x; });
        }

        public static MotionHandle BindToAlpha<TOptions, TAdapter>(this MotionBuilder<float, TOptions, TAdapter> builder, CanvasGroup canvasGroup)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<float, TOptions>
        {
            if (canvasGroup == null) throw new ArgumentNullException(nameof(canvasGroup));
            return builder.Bind(canvasGroup, static (x, target) => { target.alpha = x; });
        }

        public static MotionHandle BindToAnchoredPosition<TOptions, TAdapter>(this MotionBuilder<Vector2, TOptions, TAdapter> builder, RectTransform rectTransform)
            where TOptions : unmanaged, IMotionOptions
            where TAdapter : unmanaged, IMotionAdapter<Vector2, TOptions>
        {
            if (rectTransform == null) throw new ArgumentNullException(nameof(rectTransform));
            return builder.Bind(rectTransform, static (x, target) => { target.anchoredPosition = x; });
        }
    }
}
