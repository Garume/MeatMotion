using UnityEngine;

namespace Audit
{
    public sealed class Target { public float Value; }
    // A Vector3 and a Color field; the value workloads write one of them.
    public sealed class VTarget { public Vector3 V; public Color C; }

    // What the validation workloads' callbacks saw. The delegates are made once, so passing them allocates nothing.
    public sealed class Callbacks
    {
        public int Completed, Continued, Loops;
        public long LoopArgs;
        public readonly System.Action OnComplete, OnContinue;
        public readonly System.Action<int> OnLoop;
        public Callbacks()
        {
            OnComplete = () => Completed++;
            OnContinue = () => Continued++;
            OnLoop = n => { Loops++; LoopArgs += n; };
        }
        public void Clear() { Completed = Continued = Loops = 0; LoopArgs = 0; }
    }

    // The operations every workload needs. Each library implements them with its normal public API:
    // no capacity reservation, no batch APIs, one shared ManualMotionDispatcher per launch.
    public abstract class Lib
    {
        // AUDIT_LOOP: both libraries use their default player-loop scheduler (MotionScheduler.Update)
        // and Unity's own frames advance them; Update(dt) does nothing then.
        public static bool Loop;
        public abstract string Name { get; }
        public abstract void Init(int capacity);
        public abstract void Update(double dt);
        public abstract void Float(int slot, Target target, float duration, int ease, float delay, bool yoyo);
        public abstract void Vector(int slot, Transform target, float duration);
        public abstract void Sequence(int slot, Target[] targets, int offset, int children, float childDuration);
        public abstract void Seek(int slot, double time);
        // Playback speed; 0 pauses.
        public abstract void Speed(int slot, float speed);
        public abstract void Cancel(int slot);
        public abstract void Reset();
        // Value tweens with varied shapes (Vector3 field, Color field, Transform position).
        // AUDIT_RESERVE only: both libraries reserve storage for the value type before creation (0 Vector3, 1 Color).
        public virtual void Reserve(int kind, int capacity) { }
        // AUDIT_RECREATE=build* only: configures a Vector3 builder as Vec3 does and disposes it without binding.
        public virtual void BuildVec3(float duration, int ease, float delay, bool yoyo) { }
        // Validation workloads: flags 1 WithOnComplete, 2 a closure Bind(Action<float>), 4 WithOnLoopComplete,
        // 8 an awaiter's continuation (handle.GetAwaiter().UnsafeOnCompleted), 16 an await in an async method.
        public virtual void FloatEx(int slot, Target target, float duration, int ease, float delay, bool yoyo, int flags, Callbacks cb) => throw new System.NotSupportedException();
        // Ends that differ in every component, so a component written to the wrong place shows in the dumps.
        public static readonly Vector3 From3 = new Vector3(0f, 1f, -2f), To3 = new Vector3(1f, -1f, 3f);
        public static readonly Color FromC = new Color(.1f, .2f, .3f, .4f), ToC = new Color(.9f, .6f, .5f, 1f);
        public virtual void Vec3(int slot, VTarget target, float duration, int ease, float delay, bool yoyo) => throw new System.NotSupportedException();
        public virtual void Col(int slot, VTarget target, float duration, int ease, float delay, bool yoyo) => throw new System.NotSupportedException();
        public virtual void Pos(int slot, Transform target, float duration, int ease, float delay, bool yoyo) => throw new System.NotSupportedException();

        // Whether the slot's tween is still active (a check of the harness, not timed).
        public virtual bool Active(int slot) => false;

        // ---------- mix set: one tween of a seeded type and shape (MixSpec), as a game mixes them ----------
        public virtual void Mix(int slot, MixTarget target, in MixSpec spec) => throw new System.NotSupportedException();
        public virtual void MixSecond(int slot, MixTarget target, in MixSpec spec, bool bind) => throw new System.NotSupportedException();
        public virtual void MixComplete(int slot, MixTarget target, in MixSpec spec, System.Action completed) => throw new System.NotSupportedException();
        public virtual void MixCurve(int slot, MixTarget target, AnimationCurve curve, in MixSpec spec) => throw new System.NotSupportedException();
        public virtual void MixState(int slot, MixTarget target, Target scale, Target offset, in MixSpec spec) => throw new System.NotSupportedException();

        // ---------- ui set: real uGUI components through each library's own binding extensions ----------
        // Eases by index into MixEaseNames. The callbacks are made once per slot by the workload, as a UI
        // component makes its own once, so passing them allocates nothing.
        // A CanvasGroup fade with WithOnComplete(onComplete).
        public virtual void UiFade(int slot, CanvasGroup group, float from, float to, float duration, int ease, System.Action onComplete) => throw new System.NotSupportedException();
        // An anchoredPosition move awaited by an async method, which then calls onDone (not when it was cancelled).
        public virtual void UiMove(int slot, RectTransform rect, Vector2 from, Vector2 to, float duration, int ease, float delay, System.Action onDone) => throw new System.NotSupportedException();
        // An endless yoyo of an Image's color (kind 0) or a Transform's localScale (kind 1).
        public virtual void UiPulse(int slot, Component target, int kind, float duration, int ease, float delay) => throw new System.NotSupportedException();
        // One of a screen transition's three tweens: alpha (kind 0), anchoredPosition (1) or localScale (2).
        public virtual void UiScreen(int slot, Component target, int kind, bool show, float duration, int ease) => throw new System.NotSupportedException();

        // The eases of the mix set by name: both libraries' Ease enums have these members.
        public static readonly string[] MixEaseNames =
        {
            "Linear", "InSine", "OutSine", "InOutSine", "InQuad", "OutQuad", "InOutQuad", "InCubic", "OutCubic", "InOutCubic",
            "InQuart", "OutQuart", "InOutQuart", "InQuint", "OutQuint", "InOutQuint", "InExpo", "OutExpo", "InOutExpo",
            "InCirc", "OutCirc", "InOutCirc", "InElastic", "OutElastic", "InOutElastic", "InBack", "OutBack", "InOutBack",
            "InBounce", "OutBounce", "InOutBounce",
        };
    }

    // Every value type of the mix set has its own field; a tween writes the field of its type.
    public sealed class MixTarget
    {
        public float F;
        public Vector2 V2;
        public Vector3 V3;
        public Vector4 V4;
        public Color C;
        public Quaternion Q;

        // The two-property float comparisons have no Vector2 tweens. Keep the other
        // scalar in the existing snapshot so every store is verified bit-for-bit.
        public float Second { get => V2.x; set => V2.x = value; }
    }

    // One row of the mix set's seeded table. Type: 0 float, 1 Vector2, 2 Vector3, 3 Vector4, 4 Color, 5 Quaternion.
    // Loops -1 is endless. LoopType: 0 Restart, 1 Flip, 2 Incremental, 3 Yoyo. From and To hold the components
    // (a Quaternion's are normalized, a Color's are 0-1).
    public struct MixSpec
    {
        public byte Type, Ease, LoopType;
        public int Loops;
        public float Duration, Delay;
        public Vector4 From, To;
        // Seconds until the tween ends (endless: +infinity).
        public double Length => Loops < 0 ? double.PositiveInfinity : Delay + (double)Duration * Loops;
    }
}
