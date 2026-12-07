using System;

namespace MeatMotion
{
    // Advances a page of typed value tracks: vectors, colors, strings and vibration. The track's
    // ValuePage samples the values; the loops here commit each time and call the sinks in root order.
    internal static class ValuePages
    {
        // Value tracks with a page record this typed entry point. Consecutive tracks of one
        // closed type advance together; sequences, other bindings and endpoints return to Tick.
        internal static void Advance<T>(MotionWorld world, ref int index, int count, double dt) where T : class
        {
            int boundary = Math.Min(count, index - index % MotionPage.Size + MotionPage.Size);
            if (boundary - index >= 16 && dt >= 0 && Find<T>(world, index, boundary))
            {
                int origin = index - index % MotionPage.Size;
                ref var block = ref world.Pages[index / MotionPage.Size];
                var channels = (ValueChannels<T>)block.Channels;
                var page = channels.ValuePage;
                var order = world.Roots;
                var stamps = world.Times;
                ref var first = ref world.Data[order[index]];
                if (!block.SharedClock)
                {
                    if (page.AdvanceFlexible(world, ref index, boundary, origin, 0, float.NaN, channels.Curves, dt)) return;
                }
                else
                {
                    double time = stamps[order[index]] + dt;
                    // Advance the tracks before the first one that ends; Tick ends that one in order.
                    if (!(time < block.EarliestEnd)) boundary = world.FirstEnding(ref block, index, boundary, time);
                    if (boundary > index)
                    {
                        float t = float.NaN;
                        bool usable = true, skip = false;
                        if (first.Timed)
                        {
                            var node = world.Slots[order[index]];
                            t = node.Timing.Sample(time, false, ref first, out int loops, out bool delayed, out bool ended);
                            // Crossing a boundary publishes the loop count and fires user code in order.
                            usable = !ended && loops == node.CompletedLoops;
                            skip = delayed && node.Timing.SkipDelay;
                        }
                        else if (block.SharedProgress)
                            t = first.EaseAt((float)(time / first.Duration));
                        var curves = block.SharedProgress ? null : channels.Curves;
                        if (usable && skip)
                        {
                            while (index < boundary) stamps[order[index++]] = time;
                            return;
                        }
                        if (usable && (block.Sparse || index != origin))
                        {
                            if (page.AdvanceFlexible(world, ref index, boundary, origin, time, t, curves, dt)) return;
                        }
                        else if (usable)
                        {
                            page.Advance(world, ref index, boundary, time, t, curves);
                            return;
                        }
                    }
                }
            }
            MotionWorld.AdvanceIndividually(world, ref index, boundary, dt);
        }

        static bool Find<T>(MotionWorld world, int index, int end) where T : class
        {
            int page = index / MotionPage.Size;
            if (page < world.Pages.Length)
            {
                ref var cached = ref world.Pages[page];
                // Only pages that accept holes can resume after their head.
                if (cached.Checked && cached.End == end)
                    return cached.Compatible && !cached.Float && (index == cached.Head || (cached.AcceptsHoles && index > cached.Head));
            }
            return world.Data[world.Roots[index]].Started && world.IsPageHead(index) && Build<T>(world, index, end);
        }

        static bool Build<T>(MotionWorld world, int begin, int end) where T : class
        {
            int page = begin / MotionPage.Size;
            if (page >= world.Pages.Length) Array.Resize(ref world.Pages, 1 + (world.RootCount - 1) / MotionPage.Size);
            ref var block = ref world.Pages[page];
            block.Reset();
            int origin = begin - begin % MotionPage.Size;
            ref var first = ref world.Data[world.Roots[begin]];
            var firstTrack = (ValueTrack)first.State;
            // Timelines publish loop state per track; strings and vibration sample one clock per page.
            bool flexible = firstTrack.Flexible && !first.Timed;
            bool sparse = begin != origin, sharedProgress = true, sharedClock = true, compatible = true;
            var firstNode = first.Timed ? world.Slots[world.Roots[begin]] : null;
            double start = world.Times[world.Roots[begin]];
            double earliest = first.Duration;
            for (int i = begin + 1; i < end; i++)
            {
                int slot = world.Roots[i];
                if (slot < 0) { sparse = true; continue; }
                ref var other = ref world.Data[slot];
                if (!other.Started) return false; // Retry after the newly scheduled bindings have advanced.
                if (other.SpecialPlayback || other.Timed != first.Timed || other.TimeKind != first.TimeKind ||
                    other.Advance != MotionAdvance.Page || !ReferenceEquals(other.Setter, first.Setter) || !ReferenceEquals(first.Curve, other.Curve) ||
                    (first.Curve != null && first.Duration != other.Duration) ||
                    (first.Timed && (first.Ease != other.Ease || !firstNode.Timing.SameClock(in world.Slots[slot].Timing) ||
                        firstNode.CompletedLoops != world.Slots[slot].CompletedLoops)))
                {
                    compatible = false;
                    break;
                }
                if (world.Times[slot] != start)
                {
                    if (!flexible || first.Curve != null) { compatible = false; break; }
                    sharedClock = false;
                }
                sharedProgress &= other.Duration == first.Duration && other.Ease == first.Ease;
                earliest = Math.Min(earliest, other.Duration);
            }
            block.Checked = true;
            block.Float = false;
            block.Head = begin;
            block.End = end;
            if (!compatible || (sparse && !flexible)) return false;
            sharedProgress &= sharedClock;
            var channels = block.Channels as ValueChannels<T> ?? new ValueChannels<T>();
            var valuePage = channels.ValuePage ??= firstTrack.CreatePage(MotionPage.Size);
            var curves = sharedProgress ? null : (channels.Curves ??= new FloatCurve[MotionPage.Size]);
            for (int i = begin; i < end; i++)
            {
                int slot = world.Roots[i];
                if (slot < 0) continue;
                ref var item = ref world.Data[slot];
                valuePage.Copy(i - origin, (ValueTrack)item.State);
                if (curves != null)
                    curves[i - origin] = new FloatCurve { From = item.From, To = item.To,
                        Duration = item.Duration, Ease = item.Ease };
            }
            block.Channels = channels;
            block.Sparse = sparse;
            block.AcceptsHoles = flexible;
            block.SharedProgress = sharedProgress;
            block.SharedEndpoints = false;
            block.SharedClock = sharedClock;
            block.SharedSetter = true;
            block.EarliestEnd = earliest;
            block.Compatible = true;
            return true;
        }

        internal static void WriteValues<TValue, TSink>(MotionWorld world, ref int index, int end, double time, TValue[] values, TSink[] sinks)
            where TSink : struct, IValueSink<TValue>
        {
            int begin = index;
            long version = world.Revision;
            var stamps = world.Times;
            var order = world.Roots;
            // Commit each time immediately before its setter. Other handles may be read or changed there.
            int i = index;
            try
            {
                do
                {
                    int offset = i - begin;
                    stamps[order[i]] = time;
                    sinks[offset].Write(values[offset]);
                    i++;
                } while (i < end && world.Revision == version);
            }
            finally { index = i; }
        }

        internal static void WriteStateValues<TValue, TState>(MotionWorld world, ref int index, int end, double time, TValue[] values, Sink1<TValue, TState>[] sinks)
        {
            var order = world.Roots;
            var stamps = world.Times;
            long version = world.Revision;
            int begin = index;
            int i = index;
            try
            {
                do
                {
                    int offset = i - begin;
                    stamps[order[i]] = time;
                    ref var sink = ref sinks[offset];
                    sink.Setter(values[offset], sink.State1);
                    i++;
                } while (i < end && world.Revision == version);
            }
            finally { index = i; }
        }

        internal static void WriteObjectValues<TValue>(MotionWorld world, ref int index, int end, double time, TValue[] values, SinkObj<TValue>[] sinks)
        {
            var order = world.Roots;
            var stamps = world.Times;
            long version = world.Revision;
            int begin = index;
            int i = index;
            try
            {
                do
                {
                    int offset = i - begin;
                    stamps[order[i]] = time;
                    ref var sink = ref sinks[offset];
                    sink.Setter(values[offset], sink.State);
                    i++;
                } while (i < end && world.Revision == version);
            }
            finally { index = i; }
        }

        internal static void WriteObjectValuesAt<TValue>(MotionWorld world, ref int index, int end, int origin, double[] clock, TValue[] values,
            SinkObj<TValue>[] sinks)
        {
            int begin = index;
            long version = world.Revision;
            var stamps = world.Times;
            var order = world.Roots;
            int i = index;
            try
            {
                do
                {
                    int slot = order[i];
                    if (slot >= 0)
                    {
                        stamps[slot] = clock[i - begin];
                        ref var sink = ref sinks[i - origin];
                        sink.Setter(values[i - begin], sink.State);
                    }
                    i++;
                } while (i < end && world.Revision == version);
            }
            finally { index = i; }
        }

        // Pages with removed roots or differing start times: values and clock start at index,
        // sinks keep their page offsets.
        internal static void WriteValuesAt<TValue, TSink>(MotionWorld world, ref int index, int end, int origin, double[] clock, TValue[] values, TSink[] sinks)
            where TSink : struct, IValueSink<TValue>
        {
            int begin = index;
            long version = world.Revision;
            var stamps = world.Times;
            var order = world.Roots;
            int i = index;
            try
            {
                do
                {
                    int slot = order[i];
                    if (slot >= 0)
                    {
                        stamps[slot] = clock[i - begin];
                        sinks[i - origin].Write(values[i - begin]);
                    }
                    i++;
                } while (i < end && world.Revision == version);
            }
            finally { index = i; }
        }

        internal static void WriteStateValuesAt<TValue, TState>(MotionWorld world, ref int index, int end, int origin, double[] clock, TValue[] values,
            Sink1<TValue, TState>[] sinks)
        {
            int begin = index;
            long version = world.Revision;
            var stamps = world.Times;
            var order = world.Roots;
            int i = index;
            try
            {
                do
                {
                    int slot = order[i];
                    if (slot >= 0)
                    {
                        stamps[slot] = clock[i - begin];
                        ref var sink = ref sinks[i - origin];
                        sink.Setter(values[i - begin], sink.State1);
                    }
                    i++;
                } while (i < end && world.Revision == version);
            }
            finally { index = i; }
        }

        // Samples count roots from index at their own times. Returns how many precede the first one that ends.
        internal static unsafe int SampleStaggered(MotionWorld world, float* from, float* to, float* values, FloatCurve* curves, double* clock,
            int index, int count, int components, double dt)
        {
            fixed (int* order = world.Roots)
            fixed (double* stamps = world.Times)
                return FloatCurveKernel.InterpolateComponentsStaggered(from, to, values, curves, order + index, stamps, clock,
                    dt, count, components);
        }
    }
}
