using System;
using MeatMotion.Collections;
using Unity.Collections.LowLevel.Unsafe;
using UnityEngine;

namespace MeatMotion
{
    // How Tick advances an in-progress root without calling Seek.
    internal enum MotionAdvance : byte
    {
        // Sequences, and timelines that publish events per binding.
        None,
        // Setter(float, State): float bindings and value tracks without a page.
        Float,
        // Unbound motions only keep time.
        Clock,
        // Value tracks whose closed type owns a page of endpoints and sinks.
        Page
    }

    // Slot indices stay stable when the array grows. Never retain a ref across a user callback.
    internal struct MotionData : IMotionEase
    {
        internal double Duration;
        internal float From, To;
        internal CurveSnapshot Curve;
        internal object State;
        // Action<float, T> whose T accepts State. A value track stores its typed Write here,
        // which also identifies the closed track type.
        internal Delegate Setter;
        byte ease;
        internal MotionTimeKind TimeKind;
        internal MotionAdvance Advance;
        internal bool Started, Timed, SpecialPlayback, CancelOnError, ClockOnly;
        // Set with SpecialPlayback when the only special thing is a non-negative speed other than 1:
        // a float page then still advances the binding, at its own speed (FloatChannels.Speeds).
        internal bool Scaled;

        internal Easing Ease { readonly get => (Easing)ease; set => ease = (byte)value; }
        public readonly float EaseAt(float t) => Curve == null ? EaseUtility.Evaluate(t, (Easing)ease) : Curve.Evaluate(t);
        internal void Apply(float t) => ApplyProgress(EaseAt(t));
        internal void ApplyProgress(float t)
        {
            UnsafeUtility.As<Delegate, Action<float, object>>(ref Setter)(t == 1f ? To : Mathf.LerpUnclamped(From, To, t), State);
        }

        // A handle to a motion that ended still exposes Duration and Timed until its slot is reclaimed:
        // at the end of the tick it ended in (MotionWorld.Tick), or at the start of the next tick for
        // a motion that ended outside a tick. As in LitMotion, which removes ended motions at the end
        // of its update, the handle no longer resolves after that.
        internal void Retire()
        {
            State = null;
            Setter = null;
            Curve = null;
            From = To = 0;
            ease = 0;
            TimeKind = MotionTimeKind.Time;
            Advance = MotionAdvance.None;
            Started = SpecialPlayback = CancelOnError = ClockOnly = Scaled = false;
        }

        // After Retire, only what a handle may still read is left.
        internal void Reclaim()
        {
            Duration = 0;
            Timed = false;
        }

        internal void Clear()
        {
            Retire();
            Duration = 0;
            Timed = false;
        }
    }
}
