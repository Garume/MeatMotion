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
    }
}
