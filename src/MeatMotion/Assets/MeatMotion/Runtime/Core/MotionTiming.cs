using System;

namespace MeatMotion
{
    public enum DelayType : byte { FirstLoop, EveryLoop }
    public enum LoopType : byte { Restart, Flip, Incremental, Yoyo }

    internal interface IMotionEase
    {
        float EaseAt(float t);
    }

    internal struct MotionTiming
    {
        internal float Length, Delay;
        internal int Loops;
        internal DelayType DelayType;
        internal LoopType LoopType;
        internal bool SkipDelay;

        // The loop callback is not here (MotionWorld.LoopCallbacks): the world's Timings hold no
        // references, which the collector need not scan, and 16 bytes per slot rather than 24.
        internal bool NeedsTimeline => Delay != 0 || SkipDelay || Loops != 1 || LoopType != LoopType.Restart;
        internal bool SameClock(in MotionTiming other) =>
            Length == other.Length && Delay == other.Delay && Loops == other.Loops &&
            LoopType == other.LoopType && DelayType == other.DelayType && SkipDelay == other.SkipDelay;
        internal double Total => Loops < 0 ? double.PositiveInfinity :
            Length * Loops + Delay * (DelayType == DelayType.FirstLoop ? 1 : Loops);

        internal float Sample(double time, bool force, ref MotionData data, out int completed, out bool delayed, out bool ended)
            => TimelineMath.Sample(time, force, Length, Delay, Loops, DelayType, LoopType, ref data, out completed, out delayed, out ended);
    }

    // Shared by the scheduler and the Burst kernels, so both produce the same samples.
    internal static class TimelineMath
    {
        internal static float Sample<T>(double time, bool force, float length, float delay, int loops,
            DelayType delayType, LoopType loopType, ref T data, out int completed, out bool delayed, out bool ended)
            where T : struct, IMotionEase
        {
            double period = delayType == DelayType.EveryLoop ? (double)(length + delay) : length;
            double elapsed = delayType == DelayType.EveryLoop ? Math.Max(0, time) : time - delay;
            double cycle = period > 0 ? Math.Max(0, Math.Floor(elapsed / period)) : 0;
            ended = force || (loops >= 0 && (period > 0 ? cycle >= loops : elapsed > 0));
            completed = ended ? loops : (int)Math.Min(int.MaxValue, cycle);
            double local = elapsed - cycle * period - (delayType == DelayType.EveryLoop ? delay : 0);
            delayed = !ended && (time < 0 || local < 0 || (length == 0 && delayType == DelayType.EveryLoop && delay > 0));
            if (force)
            {
                float end = loopType == LoopType.Incremental ? loops :
                    (loopType == LoopType.Flip || loopType == LoopType.Yoyo) ? loops % 2 : 1;
                return data.EaseAt(end);
            }

            float t = ended ? 1 : length > 0 ? (float)Math.Max(0, Math.Min(1, local / length)) : 0;
            bool reverse = ((completed + (int)t) & 1) != 0;
            switch (loopType)
            {
                case LoopType.Flip: return reverse ? 1f - data.EaseAt(t) : data.EaseAt(t);
                case LoopType.Yoyo: return data.EaseAt(reverse ? 1f - t : t);
                case LoopType.Incremental: return completed * data.EaseAt(1f) + data.EaseAt(t == 1f ? 0f : t);
                default: return data.EaseAt(t);
            }
        }
    }
}
