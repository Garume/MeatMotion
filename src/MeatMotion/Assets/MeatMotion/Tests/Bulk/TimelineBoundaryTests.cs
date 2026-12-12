using System;
using NUnit.Framework;

namespace MeatMotion.Bulk.Tests.Runtime
{
    public class TimelineBoundaryTests
    {
        [Test]
        public void ContinuingALoopPreservesBoundaryRoundingAndWrappedLoopCounts()
        {
            var durations = new[] { 0.0125f, 0.33333f, 0.7f, 1f, 1.75f, 4e-17f, 1e24f };
            var indices = new[] { 0, 1, 2, 11, 127, 1024, 8191, 65534, 65535, 65536, 100000 };
            foreach (float duration in durations)
            foreach (int index in indices)
            {
                double start = (double)duration * index;
                double end = start + duration;
                long bits = BitConverter.DoubleToInt64Bits(end);
                var times = new[]
                {
                    start, BitConverter.Int64BitsToDouble(BitConverter.DoubleToInt64Bits(start) + 1),
                    start + 0.375 * duration, start + 0.89 * duration,
                    BitConverter.Int64BitsToDouble(bits - 1), end, BitConverter.Int64BitsToDouble(bits + 1)
                };
                foreach (var time in times)
                foreach (LoopType kind in Enum.GetValues(typeof(LoopType)))
                for (var ease = Ease.Linear; ease < Ease.CustomAnimationCurve; ++ease)
                {
                    var data = new MotionData();
                    data.State.CompletedLoops = (ushort)index;
                    data.State.Status = MotionStatus.Playing;
                    data.Parameters.Duration = duration;
                    data.Parameters.LoopType = kind;
                    data.Parameters.Loops = -1;
                    data.Parameters.Ease = ease;

                    int completed = (int)Math.Floor(time / duration);
                    double t = Math.Max(0.0, Math.Min(1.0, (time - duration * completed) / duration));
                    bool odd = (completed + (int)t) % 2 != 0;
                    float expected = EaseUtility.Evaluate((float)(odd && kind == LoopType.Yoyo ? 1.0 - t : t), ease);
                    if (kind == LoopType.Flip && odd) expected = 1f - expected;
                    if (kind == LoopType.Incremental)
                        expected = EaseUtility.Evaluate(1f, ease) * completed + EaseUtility.Evaluate((float)(t % 1.0), ease);
                    var events = (ushort)completed > (ushort)index ? MotionDispatchFlags.NotifyLoop : 0;
                    var flags = data.Update(time, out float actual);
                    if (flags != events || data.State.Status != MotionStatus.Playing ||
                        data.State.CompletedLoops != (ushort)completed || data.State.PrevCompletedLoops != (ushort)index ||
                        BitConverter.SingleToInt32Bits(expected) != BitConverter.SingleToInt32Bits(actual))
                        Assert.Fail($"duration={duration:R}, loop={index}, t={time:R} {kind} {ease}, " +
                            $"expected {expected:R} {events}, got {actual:R} {flags}");
                }
            }
        }

        // Independent scalar reference for a first-loop delay. Exercise both sides of loop
        // boundaries, including the float product used to reconstruct the current loop time.
        [TestCase(1f, 0f)]
        [TestCase(0.375f, 0.125f)]
        [TestCase(0.37f, 0.3f)]
        public void FirstDelayMatchesReferenceAcrossLoopBoundaries(float duration, float delay)
        {
            var data = new MotionData();
            data.Parameters.Duration = duration;
            data.Parameters.Delay = delay;
            data.Parameters.DelayType = DelayType.FirstLoop;
            var loopCounts = new[] { -1, 0, 1, 2, 7 };
            var times = new[]
            {
                -1.0, 0.0, delay - 1e-10, delay, delay + 1e-10,
                delay + 0.25 * duration, delay + 0.63 * duration,
                delay + (double)duration - 1e-10, delay + (double)duration, delay + (double)duration + 1e-10,
                delay + 1.5 * duration, delay + 2.0 * duration, delay + 6.99 * duration,
                delay + 7.0 * duration, delay + 9.2 * duration, delay + 123.0 * duration
            };
            foreach (var loops in loopCounts)
            foreach (LoopType kind in Enum.GetValues(typeof(LoopType)))
            for (var ease = Ease.Linear; ease < Ease.CustomAnimationCurve; ease++)
            {
                data.Parameters.Loops = loops;
                data.Parameters.LoopType = kind;
                data.Parameters.Ease = ease;
                int states = (int)ease % 4;
                bool bound = (int)ease % 5 != 0;
                bool skip = (int)ease % 3 == 0;
                data.Parameters.BindingMeta = (byte)((bound ? MotionBindingMeta.HasUpdateAction | states : 0) |
                    (skip ? MotionBindingMeta.SkipValuesDuringDelay : 0));
                foreach (double time in times)
                {
                    var elapsed = time - delay;
                    int completed = Math.Max(0, (int)Math.Floor(elapsed / duration));
                    bool done = loops >= 0 && completed >= loops;
                    if (done) completed = loops;
                    var status = done ? MotionStatus.Completed :
                        elapsed < 0 ? MotionStatus.Delayed : MotionStatus.Playing;
                    double t = done ? 1.0 : Math.Max(0.0, Math.Min(1.0, (elapsed - duration * completed) / duration));
                    bool odd = (completed + (int)t) % 2 != 0;
                    float expected = EaseUtility.Evaluate((float)(odd && kind == LoopType.Yoyo ? 1.0 - t : t), ease);
                    if (kind == LoopType.Flip && odd) expected = 1f - expected;
                    if (kind == LoopType.Incremental)
                    {
                        expected = EaseUtility.Evaluate(1f, ease) * completed +
                                   EaseUtility.Evaluate((float)(t % 1.0), ease);
                    }

                    var previous = data.State;
                    bool write = bound && (!skip || status != MotionStatus.Delayed);
                    int events = write ? MotionDispatchFlags.InvokeSetter | states : 0;
                    if (completed > previous.CompletedLoops) events |= MotionDispatchFlags.NotifyLoop;
                    if (done && status != previous.Status) events |= MotionDispatchFlags.NotifyComplete;
                    var flags = data.Update(time, out float actual);
                    if (flags != events)
                        Assert.Fail($"t={time:R}, {loops} {kind} {ease}: expected flags {events}, got {flags}");
                    if (BitConverter.SingleToInt32Bits(actual) != BitConverter.SingleToInt32Bits(expected) ||
                        data.State.Status != status || data.State.CompletedLoops != completed ||
                        data.State.Time != time || data.State.PrevStatus != previous.Status ||
                        data.State.PrevCompletedLoops != previous.CompletedLoops)
                        Assert.Fail($"t={time:R}, {loops} {kind} {ease}: expected {expected:R} {status} {completed}, " +
                            $"got {actual:R} {data.State.Status} {data.State.CompletedLoops}");
                }
            }
        }
    }
}
