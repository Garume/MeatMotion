using System;
using Unity.Collections.LowLevel.Unsafe;

namespace MeatMotion
{
    // Advances a page of float bindings in one pass: a kernel samples every root, then one loop
    // calls the setters in root order. Anything a page cannot express goes back to the world,
    // which advances one binding at a time.
    internal static class FloatPages
    {
        // Every float binding stores its target as an object and its setter as Action<float, T>.
        // A page may mix target types, setters, endpoints, easing, start times, delays and loops.
        internal static unsafe void Advance(MotionWorld world, ref int index, int count, double dt)
        {
            int boundary = Math.Min(count, index - index % MotionPage.Size + MotionPage.Size);
            if (boundary - index < 16 || !(dt >= 0) || !Find(world, index, boundary))
            {
                MotionWorld.AdvanceIndividually(world, ref index, boundary, dt);
                return;
            }
            int origin = index - index % MotionPage.Size;
            ref var block = ref world.Pages[index / MotionPage.Size];
            var channels = (FloatChannels)block.Channels;
            // Stop before the next root that Tick advances on its own; the page resumes after it.
            if (block.HasExceptions) boundary = origin + channels.NextException(index - origin, boundary - origin);
            bool sharedSetter = block.SharedSetter, sparse = block.Sparse, timeline = block.Timeline;
            var order = world.Roots;
            var stamps = world.Times;
            ref var first = ref world.Data[order[index]];
            var setter = UnsafeUtility.As<Delegate, Action<float, object>>(ref first.Setter);
            var targets = channels.Targets;
            double time = 0;
            float t = float.NaN;
            if (!timeline && block.SharedClock)
            {
                time = stamps[order[index]] + dt;
                if (!(time < block.EarliestEnd))
                {
                    // Advance the bindings before the first one that ends; Tick ends that one in order.
                    int stop = world.FirstEnding(ref block, index, boundary, time);
                    if (stop == index)
                    {
                        MotionWorld.AdvanceIndividually(world, ref index, boundary, dt);
                        return;
                    }
                    boundary = stop;
                }
                if (first.Timed)
                {
                    var node = world.Slots[order[index]];
                    t = node.Timing.Sample(time, false, ref first, out int loops, out bool delayed, out bool ended);
                    // Ending fires user code in order. A new loop count is published per binding.
                    if (ended || (loops != node.CompletedLoops && !block.LoopKernel))
                    {
                        MotionWorld.AdvanceIndividually(world, ref index, boundary, dt);
                        return;
                    }
                    if (loops != node.CompletedLoops) timeline = true;
                    else if (delayed && node.Timing.SkipDelay)
                    {
                        while (index < boundary) stamps[order[index++]] = time;
                        return;
                    }
                }
                else if (block.SharedProgress)
                    t = first.EaseAt((float)(time / first.Duration));
                if (!timeline && sharedSetter && block.SharedProgress && block.SharedEndpoints)
                {
                    float value = t == 1f ? first.To : first.From + (first.To - first.From) * t;
                    if (sparse) WriteValueSparse(world, ref index, boundary, origin, setter, targets, value, time);
                    else WriteValue(world, ref index, boundary, origin, setter, targets, value, time);
                    return;
                }
            }
            var values = world.FloatSamples;
            int begin = index;
            if (!timeline && block.SharedClock && sharedSetter && !sparse)
            {
                fixed (FloatCurve* curves = channels.Curves)
                fixed (float* output = values)
                    FloatCurveKernel.Evaluate(curves + (begin - origin), output, boundary - begin, time, t);
                WriteValues(world, ref index, boundary, origin, setter, targets, values, time);
                return;
            }
            var clock = world.ClockSamples;
            var setters = channels.Setters;
            fixed (float* output = values)
            fixed (double* cursor = clock)
            fixed (int* slots = order)
            fixed (double* started = stamps)
            {
                if (timeline)
                {
                    var state = world.LoopSamples;
                    int usable;
                    fixed (TimelineCurve* curves = channels.Timelines)
                    fixed (int* loops = state)
                        usable = FloatCurveKernel.EvaluateTimelines(curves + (begin - origin), slots + begin, started, cursor, output,
                            loops, boundary - begin, dt);
                    if (usable == 0)
                    {
                        MotionWorld.AdvanceIndividually(world, ref index, boundary, dt);
                        return;
                    }
                    // The bindings after one that ends are sampled again once Tick has ended it.
                    int end = begin + usable;
                    if (sharedSetter) WriteTimeline(world, ref index, end, origin, setter, targets, values, clock, state, channels.Loops);
                    else WriteTimelineEach(world, ref index, end, origin, setters, targets, values, clock, state, channels.Loops);
                    return;
                }
                fixed (FloatCurve* curves = channels.Curves)
                {
                    // A shared progress comes from a timeline or an AnimationCurve; other pages
                    // sample each binding at its own time and stop at the first one that ends.
                    if (!float.IsNaN(t))
                        FloatCurveKernel.EvaluateShared(curves + (begin - origin), cursor, output, boundary - begin, time, t);
                    else
                    {
                        int usable = FloatCurveKernel.EvaluateStaggered(curves + (begin - origin), slots + begin, started, cursor,
                            output, boundary - begin, dt);
                        if (usable == 0)
                        {
                            MotionWorld.AdvanceIndividually(world, ref index, boundary, dt);
                            return;
                        }
                        boundary = begin + usable;
                    }
                }
            }
            if (sharedSetter) WriteTimed(world, ref index, boundary, origin, setter, targets, values, clock);
            else WriteTimedEach(world, ref index, boundary, origin, setters, targets, values, clock);
        }

        // The write loops are separate methods: each is compiled on its own, and a failing setter
        // leaves index at its binding. Every loop stops as soon as user code changes the world.
        static void WriteValue(MotionWorld world, ref int index, int end, int origin, Action<float, object> setter,
            object[] targets, float value, double time)
        {
            var order = world.Roots;
            var stamps = world.Times;
            long version = world.Revision;
            int i = index;
            try
            {
                do
                {
                    stamps[order[i]] = time;
                    setter(value, targets[i - origin]);
                    i++;
                } while (i < end && world.Revision == version);
            }
            finally { index = i; }
        }

        // Surviving targets retain their array offsets and callback order.
        static void WriteValueSparse(MotionWorld world, ref int index, int end, int origin, Action<float, object> setter,
            object[] targets, float value, double time)
        {
            var order = world.Roots;
            var stamps = world.Times;
            long version = world.Revision;
            int i = index;
            try
            {
                do
                {
                    int slot = order[i];
                    if (slot >= 0)
                    {
                        stamps[slot] = time;
                        setter(value, targets[i - origin]);
                    }
                    i++;
                } while (i < end && world.Revision == version);
            }
            finally { index = i; }
        }

        // values starts at the binding index names.
        static void WriteValues(MotionWorld world, ref int index, int end, int origin, Action<float, object> setter,
            object[] targets, float[] values, double time)
        {
            var order = world.Roots;
            var stamps = world.Times;
            long version = world.Revision;
            int begin = index, i = index;
            try
            {
                do
                {
                    stamps[order[i]] = time;
                    setter(values[i - begin], targets[i - origin]);
                    i++;
                } while (i < end && world.Revision == version);
            }
            finally { index = i; }
        }

        static void WriteTimed(MotionWorld world, ref int index, int end, int origin, Action<float, object> setter,
            object[] targets, float[] values, double[] clock)
        {
            var order = world.Roots;
            var stamps = world.Times;
            long version = world.Revision;
            int begin = index, i = index;
            try
            {
                do
                {
                    int slot = order[i];
                    if (slot >= 0)
                    {
                        stamps[slot] = clock[i - begin];
                        setter(values[i - begin], targets[i - origin]);
                    }
                    i++;
                } while (i < end && world.Revision == version);
            }
            finally { index = i; }
        }

        // samples holds each binding's completed loops, with the sign bit set while a skipped
        // delay withholds its value. A new loop count is published before the setter runs.
        static void WriteTimeline(MotionWorld world, ref int index, int end, int origin, Action<float, object> setter,
            object[] targets, float[] values, double[] clock, int[] samples, int[] published)
        {
            var order = world.Roots;
            var stamps = world.Times;
            long version = world.Revision;
            int begin = index, i = index;
            try
            {
                do
                {
                    int slot = order[i];
                    if (slot >= 0)
                    {
                        int sample = samples[i - begin];
                        int completed = sample & int.MaxValue;
                        stamps[slot] = clock[i - begin];
                        if (completed != published[i - origin])
                        {
                            published[i - origin] = completed;
                            world.Slots[slot].CompletedLoops = completed;
                        }
                        if (sample >= 0) setter(values[i - begin], targets[i - origin]);
                    }
                    i++;
                } while (i < end && world.Revision == version);
            }
            finally { index = i; }
        }

        static void WriteTimelineEach(MotionWorld world, ref int index, int end, int origin, Delegate[] setters,
            object[] targets, float[] values, double[] clock, int[] samples, int[] published)
        {
            var order = world.Roots;
            var stamps = world.Times;
            long version = world.Revision;
            int begin = index, i = index;
            try
            {
                do
                {
                    int slot = order[i];
                    if (slot >= 0)
                    {
                        int sample = samples[i - begin];
                        int completed = sample & int.MaxValue;
                        stamps[slot] = clock[i - begin];
                        if (completed != published[i - origin])
                        {
                            published[i - origin] = completed;
                            world.Slots[slot].CompletedLoops = completed;
                        }
                        if (sample >= 0)
                        {
                            var call = setters[i - origin];
                            UnsafeUtility.As<Delegate, Action<float, object>>(ref call)(values[i - begin], targets[i - origin]);
                        }
                    }
                    i++;
                } while (i < end && world.Revision == version);
            }
            finally { index = i; }
        }

        static void WriteTimedEach(MotionWorld world, ref int index, int end, int origin, Delegate[] setters,
            object[] targets, float[] values, double[] clock)
        {
            var order = world.Roots;
            var stamps = world.Times;
            long version = world.Revision;
            int begin = index, i = index;
            try
            {
                do
                {
                    int slot = order[i];
                    if (slot >= 0)
                    {
                        var call = setters[i - origin];
                        stamps[slot] = clock[i - begin];
                        UnsafeUtility.As<Delegate, Action<float, object>>(ref call)(values[i - begin], targets[i - origin]);
                    }
                    i++;
                } while (i < end && world.Revision == version);
            }
            finally { index = i; }
        }

        static bool Find(MotionWorld world, int index, int end)
        {
            int page = index / MotionPage.Size;
            if (page < world.Pages.Length)
            {
                ref var cached = ref world.Pages[page];
                // A cached page remains valid for every live binding after its head, except its exceptions.
                if (cached.Checked && cached.End == end)
                    return cached.Compatible && cached.Float && index >= cached.Head &&
                           !(cached.HasExceptions && ((FloatChannels)cached.Channels).IsException(index % MotionPage.Size));
            }
            return world.Data[world.Roots[index]].Started && (world.IsPageHead(index) || OnlyOthersBefore(world, index)) &&
                   Build(world, index, end);
        }

        // Whether every live root before index in its page is one that this page would leave to Tick.
        static bool OnlyOthersBefore(MotionWorld world, int index)
        {
            ref var head = ref world.Data[world.Roots[index]];
            for (int i = index - index % MotionPage.Size; i < index; i++)
            {
                int slot = world.Roots[i];
                if (slot >= 0 && !IsOther(ref world.Data[slot], ref head)) return false;
            }
            return true;
        }

        static bool IsOther(ref MotionData item, ref MotionData first) =>
            item.SpecialPlayback || item.TimeKind != first.TimeKind || item.Advance != MotionAdvance.Float;

        static bool Build(MotionWorld world, int begin, int end)
        {
            int page = begin / MotionPage.Size;
            if (page >= world.Pages.Length) Array.Resize(ref world.Pages, 1 + (world.RootCount - 1) / MotionPage.Size);
            ref var block = ref world.Pages[page];
            block.Reset();
            int origin = begin - begin % MotionPage.Size;
            bool sparse = begin != origin, sharedProgress = true, sharedEndpoints = true, sharedClock = true, sharedSetter = true;
            ref var first = ref world.Data[world.Roots[begin]];
            var firstNode = first.Timed ? world.Slots[world.Roots[begin]] : null;
            double start = world.Times[world.Roots[begin]];
            double earliest = first.Duration;
            bool anyTimed = first.Timed, allTimed = first.Timed, sameTimeline = true;
            bool sameCurve = true, curved = first.Curve != null;
            bool loopCallbacks = first.Timed && firstNode.Timing.OnLoop != null;
            Span<ulong> exceptions = stackalloc ulong[(MotionPage.Size + 63) / 64];
            bool anyException = false;
            for (int i = begin + 1; i < end; i++)
            {
                int slot = world.Roots[i];
                if (slot < 0) { sparse = true; continue; }
                ref var other = ref world.Data[slot];
                if (IsOther(ref other, ref first))
                {
                    // Tick advances this root on its own, between the page runs before and after it.
                    exceptions[(i - origin) >> 6] |= 1UL << ((i - origin) & 63);
                    anyException = true;
                    continue;
                }
                if (!other.Started) return false; // Retry after the newly scheduled bindings have advanced.
                if (other.Timed)
                {
                    var node = world.Slots[slot];
                    anyTimed = true;
                    loopCallbacks |= node.Timing.OnLoop != null;
                    sameTimeline &= first.Timed && first.Ease == other.Ease && firstNode.Timing.SameClock(in node.Timing) &&
                        firstNode.CompletedLoops == node.CompletedLoops;
                }
                else allTimed = false;
                sameCurve &= ReferenceEquals(first.Curve, other.Curve) && (first.Curve == null || first.Duration == other.Duration);
                curved |= other.Curve != null;
                sharedClock &= world.Times[slot] == start;
                sharedSetter &= ReferenceEquals(other.Setter, first.Setter);
                sharedProgress &= other.Duration == first.Duration && other.Ease == first.Ease;
                sharedEndpoints &= BitConverter.SingleToInt32Bits(other.From) == BitConverter.SingleToInt32Bits(first.From)
                    && BitConverter.SingleToInt32Bits(other.To) == BitConverter.SingleToInt32Bits(first.To);
                earliest = Math.Min(earliest, other.Duration);
            }
            block.Checked = true;
            block.Float = true;
            block.Head = begin;
            block.End = end;
            // One sample serves a page whose bindings share a timeline, or an AnimationCurve and duration.
            // A shared timeline does not take holes: once one is cancelled, each binding samples its own.
            bool sharedTimeline = allTimed && sameTimeline && sharedClock && sameCurve && !sparse;
            bool timeline = anyTimed && !sharedTimeline;
            // Loop callbacks and AnimationCurves are evaluated by the scheduler, not by the kernels.
            if (timeline && (loopCallbacks || curved)) return false;
            if (!anyTimed && (!sameCurve || (curved && !sharedClock))) return false;
            sharedProgress &= sharedClock;
            bool loopKernel = anyTimed && !loopCallbacks && !curved;
            var channels = block.Channels as FloatChannels ?? new FloatChannels(MotionPage.Size);
            var curves = timeline || (sharedSetter && sharedProgress && sharedEndpoints)
                ? null : (channels.Curves ??= new FloatCurve[MotionPage.Size]);
            var setters = sharedSetter ? null : (channels.Setters ??= new Delegate[MotionPage.Size]);
            var timelines = loopKernel ? (channels.Timelines ??= new TimelineCurve[MotionPage.Size]) : null;
            var loops = loopKernel ? (channels.Loops ??= new int[MotionPage.Size]) : null;
            var targets = channels.Targets;
            exceptions.CopyTo(channels.Exceptions);
            for (int i = begin; i < end; i++)
            {
                int slot = world.Roots[i];
                if (slot < 0 || (anyException && channels.IsException(i - origin))) continue;
                ref var item = ref world.Data[slot];
                targets[i - origin] = item.State;
                if (setters != null) setters[i - origin] = item.Setter;
                if (curves != null)
                    curves[i - origin] = new FloatCurve { From = item.From, To = item.To,
                        Duration = item.Duration, Ease = item.Ease };
                if (timelines != null)
                {
                    var curve = new TimelineCurve { Duration = item.Duration, From = item.From, To = item.To, Ease = item.Ease };
                    loops[i - origin] = 0;
                    if (item.Timed)
                    {
                        var node = world.Slots[slot];
                        curve.Timed = node.Timing.Loops == 1 && node.Timing.DelayType == DelayType.FirstLoop &&
                            node.Timing.LoopType == LoopType.Restart ? (byte)2 : (byte)1;
                        curve.Length = node.Timing.Length;
                        curve.Delay = node.Timing.Delay;
                        curve.Loops = node.Timing.Loops;
                        curve.DelayType = node.Timing.DelayType;
                        curve.LoopType = node.Timing.LoopType;
                        curve.SkipDelay = node.Timing.SkipDelay ? (byte)1 : (byte)0;
                        loops[i - origin] = node.CompletedLoops;
                    }
                    timelines[i - origin] = curve;
                }
            }
            block.Channels = channels;
            block.Sparse = sparse;
            block.AcceptsHoles = !sharedTimeline;
            block.SharedProgress = sharedProgress;
            block.SharedEndpoints = sharedEndpoints;
            block.SharedClock = sharedClock;
            block.SharedSetter = sharedSetter;
            block.Timeline = timeline;
            block.LoopKernel = loopKernel;
            block.HasExceptions = anyException;
            block.EarliestEnd = earliest;
            block.Compatible = true;
            return true;
        }
    }
}
